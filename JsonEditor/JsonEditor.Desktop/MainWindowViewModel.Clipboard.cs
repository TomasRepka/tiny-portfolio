using CommunityToolkit.Mvvm.Input;

namespace JsonEditor.Desktop;

public partial class MainWindowViewModel
{
    private bool CanCopyNode() => !isBusy && document is not null && selectedTreeItem is not null;
    private bool CanCopyName() => CanCopyNode() && selectedTreeItem!.Node.Name is not null;
    private bool CanCopyDocument() => !isBusy && document is not null;

    private void RefreshClipboardCommands()
    {
        CopyPropertyNameCommand.NotifyCanExecuteChanged(); CopyValueCommand.NotifyCanExecuteChanged();
        CopySubtreeCommand.NotifyCanExecuteChanged(); CopyPathCommand.NotifyCanExecuteChanged();
        CopyPointerCommand.NotifyCanExecuteChanged(); CopyDocumentCommand.NotifyCanExecuteChanged();
    }

    private void Copy(Func<string> getText)
    {
        try { clipboard.SetText(getText()); }
        catch (Exception) { dialogs.ShowError("Unable to copy to the clipboard. Try again."); }
    }

    [RelayCommand(CanExecute = nameof(CanCopyName))]
    private void CopyPropertyName() => Copy(() => selectedTreeItem!.Node.Name!);

    /// <summary>Copies scalar values as displayed; objects and arrays are copied as JSON.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyNode))]
    private void CopyValue() => Copy(() => selectedTreeItem!.IsContainer
        ? selectedTreeItem.Node.Value!.ToJsonString() : selectedTreeItem.Node.DisplayValue);

    [RelayCommand(CanExecute = nameof(CanCopyNode))]
    private void CopySubtree() => Copy(() => selectedTreeItem!.Node.Value?.ToJsonString() ?? "null");

    [RelayCommand(CanExecute = nameof(CanCopyNode))]
    private void CopyPath() => Copy(() => selectedTreeItem!.Node.Path);

    [RelayCommand(CanExecute = nameof(CanCopyNode))]
    private void CopyPointer() => Copy(() => selectedTreeItem!.Node.JsonPointer);

    /// <summary>Copies the current editor buffer, including any invalid or pending text.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyDocument))]
    private void CopyDocument() => Copy(() => SourceBuffer);
}
