using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using JsonEditor.Core;

namespace JsonEditor.Desktop;

public partial class MainWindowViewModel
{
    private readonly JsonPrimitiveEditingService primitiveEditor = new();
    private readonly JsonObjectEditingService objectEditor = new();
    private readonly JsonArrayEditingService arrayEditor = new();
    private readonly JsonNodeConversionService conversion = new();
    private readonly IJsonValidationService validationService;
    [ObservableProperty] private string editorValue = string.Empty;
    public string SelectedName => selectedTreeItem?.Name ?? "";
    public string SelectedPath => selectedTreeItem?.Node.Path ?? "";
    public string SelectedType => selectedTreeItem?.TypeLabel ?? "";
    public bool HasSelection => selectedTreeItem is not null;
    public bool IsTextValue => SelectedType is "String" or "Number";
    public bool IsBooleanValue => SelectedType == "Boolean";
    public bool IsNullValue => SelectedType == "Null";
    public bool IsContainerValue => SelectedType is "Object" or "Array";

    private void UpdatePropertyEditor()
    {
        EditorValue = selectedTreeItem?.Node.DisplayValue ?? string.Empty;
        OnPropertyChanged(nameof(SelectedName)); OnPropertyChanged(nameof(SelectedPath));
        OnPropertyChanged(nameof(SelectedType)); OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(IsTextValue)); OnPropertyChanged(nameof(IsBooleanValue));
        OnPropertyChanged(nameof(IsNullValue)); OnPropertyChanged(nameof(IsContainerValue));
        RefreshEditingCommands();
    }

    private bool CanEditNode() => !isBusy && !IsSourceValidationPending && !HasUnsynchronizedSource && document?.Validation.Status == JsonValidationStatus.Valid && selectedTreeItem is not null;
    private bool CanEditPrimitive() => CanEditNode() && selectedTreeItem!.Node.DataType is not (JsonValueKind.Object or JsonValueKind.Array);
    private bool CanEditObject() => CanEditNode() && selectedTreeItem!.Node.Value is JsonObject;
    private bool CanEditProperty() => CanEditNode() && selectedTreeItem!.Node.Name is not null && selectedTreeItem.Node.Parent?.Value is JsonObject;
    private bool CanEditArray() => CanEditNode() && selectedTreeItem!.Node.Value is JsonArray;
    private bool CanEditItem() => CanEditNode() && selectedTreeItem!.Node.ArrayIndex.HasValue && selectedTreeItem.Node.Parent?.Value is JsonArray;
    private bool CanMoveUp() => CanEditItem() && selectedTreeItem!.Node.ArrayIndex > 0;
    private bool CanMoveDown() => CanEditItem() && selectedTreeItem!.Node.Parent!.Value is JsonArray array && selectedTreeItem.Node.ArrayIndex < array.Count - 1;
    private bool CanConvertNode(JsonNodeType target)
    {
        if (!CanEditNode()) return false;
        try { _ = conversion.Prepare(document!, selectedTreeItem!.Node, target); return true; }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    private void RefreshEditingCommands()
    {
        ApplyValueCommand.NotifyCanExecuteChanged(); AddPropertyCommand.NotifyCanExecuteChanged();
        RenamePropertyCommand.NotifyCanExecuteChanged(); DeletePropertyCommand.NotifyCanExecuteChanged();
        DuplicatePropertyCommand.NotifyCanExecuteChanged(); ReplacePropertyCommand.NotifyCanExecuteChanged();
        AppendItemCommand.NotifyCanExecuteChanged(); InsertItemCommand.NotifyCanExecuteChanged();
        DeleteItemCommand.NotifyCanExecuteChanged(); DuplicateItemCommand.NotifyCanExecuteChanged();
        MoveItemUpCommand.NotifyCanExecuteChanged(); MoveItemDownCommand.NotifyCanExecuteChanged();
        ConvertNodeCommand.NotifyCanExecuteChanged();
        FormatCommand.NotifyCanExecuteChanged(); MinifyCommand.NotifyCanExecuteChanged();
        RefreshClipboardCommands();
    }

    private void RunEdit(Action action)
    {
        try
        {
            var before = documentRevision;
            action();
            if (document is not null && documentRevision != before)
            {
                EndSourceHistoryGroup();
                RecordHistory(false);
            }
        }
        catch (Exception exception) { dialogs.ShowError(UserErrorMessages.Edit(exception)); }
    }

    private bool CanFormat() => !isBusy && !IsSourceValidationPending && !HasUnsynchronizedSource && document?.Validation.Status == JsonValidationStatus.Valid;
    [RelayCommand(CanExecute = nameof(CanFormat))]
    private void Format() => FormatSource(false);
    [RelayCommand(CanExecute = nameof(CanFormat))]
    private void Minify() => FormatSource(true);
    private void FormatSource(bool minify) => RunEdit(() =>
    {
        var formatter = new JsonFormattingService(validationService);
        var source = minify ? formatter.Minify(document!.SourceText) : formatter.Format(document!.SourceText, IndentationSize);
        if (source == document.SourceText) return;
        var root = JsonNode.Parse(source, documentOptions: new JsonDocumentOptions { MaxDepth = JsonValidationService.MaximumNestingDepth });
        document.SetValidDocument(root, source, isModified: true);
    });

    [RelayCommand(CanExecute = nameof(CanEditPrimitive))]
    private void ApplyValue() => RunEdit(() =>
    {
        var type = SelectedType switch
        {
            "String" => JsonPrimitiveType.String, "Number" => JsonPrimitiveType.Number,
            "Boolean" => JsonPrimitiveType.Boolean, _ => JsonPrimitiveType.Null
        };
        primitiveEditor.Edit(document!, selectedTreeItem!.Node, type, type == JsonPrimitiveType.Null ? "null" : EditorValue);
    });

    private JsonNode? PromptValue(string title, out bool accepted)
    {
        var text = editingDialogs.Prompt(title, "JSON value:", "null");
        accepted = text is not null;
        if (text is null) return null;
        var result = validationService.Validate(text);
        if (result.Status != JsonValidationStatus.Valid) throw new ArgumentException(result.ErrorMessage);
        return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { MaxDepth = JsonValidationService.MaximumNestingDepth });
    }

    [RelayCommand(CanExecute = nameof(CanEditObject))]
    private void AddProperty() => RunEdit(() =>
    {
        var name = editingDialogs.Prompt("Add property", "Property name:", "");
        if (name is null) return;
        var value = PromptValue("Add property", out var accepted);
        if (accepted) objectEditor.AddProperty(document!, selectedTreeItem!.Node, name, value);
    });

    [RelayCommand(CanExecute = nameof(CanEditProperty))]
    private void RenameProperty() => RunEdit(() =>
    {
        var node = selectedTreeItem!.Node;
        var name = editingDialogs.Prompt("Rename property", "New name:", node.Name!);
        if (name is not null) objectEditor.RenameProperty(document!, node.Parent!, node.Name!, name);
    });

    [RelayCommand(CanExecute = nameof(CanEditProperty))]
    private void DeleteProperty() => RunEdit(() =>
    {
        var node = selectedTreeItem!.Node;
        if (editingDialogs.Confirm($"Delete property '{node.Name}' and its contents?")) objectEditor.DeleteProperty(document!, node.Parent!, node.Name!);
    });

    [RelayCommand(CanExecute = nameof(CanEditProperty))]
    private void DuplicateProperty() => RunEdit(() =>
    {
        var node = selectedTreeItem!.Node;
        objectEditor.DuplicateProperty(document!, node.Parent!, node.Name!);
    });

    [RelayCommand(CanExecute = nameof(CanEditProperty))]
    private void ReplaceProperty() => RunEdit(() =>
    {
        var node = selectedTreeItem!.Node;
        var value = PromptValue("Replace property value", out var accepted);
        if (!accepted) return;
        if (node.Value is JsonObject { Count: > 0 } or JsonArray { Count: > 0 } && !editingDialogs.Confirm("Replace this value and discard its contents?")) return;
        objectEditor.ReplacePropertyValue(document!, node.Parent!, node.Name!, value);
    });

    [RelayCommand(CanExecute = nameof(CanEditArray))]
    private void AppendItem() => RunEdit(() =>
    {
        var value = PromptValue("Append item", out var accepted);
        if (accepted) arrayEditor.AppendItem(document!, selectedTreeItem!.Node, value);
    });

    [RelayCommand(CanExecute = nameof(CanEditItem))]
    private void InsertItem() => RunEdit(() =>
    {
        var node = selectedTreeItem!.Node;
        var value = PromptValue("Insert item", out var accepted);
        if (accepted) arrayEditor.InsertItem(document!, node.Parent!, node.ArrayIndex!.Value, value);
    });

    [RelayCommand(CanExecute = nameof(CanEditItem))]
    private void DeleteItem() => RunEdit(() =>
    {
        var node = selectedTreeItem!.Node;
        if (editingDialogs.Confirm("Delete this array item and its contents?")) arrayEditor.DeleteItem(document!, node.Parent!, node.ArrayIndex!.Value);
    });

    [RelayCommand(CanExecute = nameof(CanEditItem))]
    private void DuplicateItem() => RunEdit(() => { var node = selectedTreeItem!.Node; arrayEditor.DuplicateItem(document!, node.Parent!, node.ArrayIndex!.Value); });
    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveItemUp() => RunEdit(() => { var node = selectedTreeItem!.Node; arrayEditor.MoveItemUp(document!, node.Parent!, node.ArrayIndex!.Value); });
    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveItemDown() => RunEdit(() => { var node = selectedTreeItem!.Node; arrayEditor.MoveItemDown(document!, node.Parent!, node.ArrayIndex!.Value); });

    [RelayCommand(CanExecute = nameof(CanConvertNode))]
    private void ConvertNode(JsonNodeType target) => RunEdit(() =>
    {
        var plan = conversion.Prepare(document!, selectedTreeItem!.Node, target);
        var confirmed = !plan.RequiresConfirmation || editingDialogs.Confirm("This conversion discards nested contents. Continue?");
        if (confirmed) conversion.Apply(plan, confirmed);
    });
}
