using CommunityToolkit.Mvvm.Input;
using JsonEditor.Core;

namespace JsonEditor.Desktop;

public partial class MainWindowViewModel
{
    private readonly HashSet<string> expandedPointers = new(StringComparer.Ordinal);
    private IReadOnlyList<JsonTreeItemViewModel> treeRoots = Array.Empty<JsonTreeItemViewModel>();
    private JsonTreeItemViewModel? selectedTreeItem;
    private string? selectedPointer;
    private int treeGeneration;

    public IReadOnlyList<JsonTreeItemViewModel> TreeRoots => treeRoots;
    public JsonTreeItemViewModel? SelectedTreeItem => selectedTreeItem;

    public void SelectTreeItem(JsonTreeItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        // Ignore selection events from containers belonging to a replaced tree.
        if (!ReferenceEquals(FindItem(item.Node.JsonPointer), item)) return;
        selectedTreeItem = item;
        selectedPointer = item.Node.JsonPointer;
        OnPropertyChanged(nameof(SelectedTreeItem));
        UpdatePropertyEditor();
    }

    private void ResetTree()
    {
        expandedPointers.Clear();
        selectedPointer = null;
        if (document?.HasDocument == true) expandedPointers.Add("");
        RefreshTree();
    }

    private void RefreshTree()
    {
        var generation = ++treeGeneration;
        if (document?.HasDocument != true)
        {
            treeRoots = Array.Empty<JsonTreeItemViewModel>();
            selectedTreeItem = null;
            selectedPointer = null;
            expandedPointers.Clear();
        }
        else
        {
            var root = new JsonTreeItemViewModel(new JsonTreeService().BuildTree(document.Root), (item, expanded) =>
            {
                if (generation != treeGeneration) return;
                if (expanded) expandedPointers.Add(item.Node.JsonPointer);
                else expandedPointers.Remove(item.Node.JsonPointer);
            });
            treeRoots = new[] { root };
            foreach (var pointer in expandedPointers.ToArray())
            {
                var item = FindItem(pointer);
                if (item is null || !item.IsContainer) expandedPointers.Remove(pointer);
                else item.IsExpanded = true;
            }
            selectedTreeItem = selectedPointer is null ? null : FindItem(selectedPointer);
            if (selectedTreeItem is null) selectedPointer = null;
            else selectedTreeItem.IsSelected = true;
        }
        OnPropertyChanged(nameof(TreeRoots));
        OnPropertyChanged(nameof(SelectedTreeItem));
        UpdatePropertyEditor();
        ExpandAllCommand.NotifyCanExecuteChanged();
        CollapseAllCommand.NotifyCanExecuteChanged();
    }

    internal JsonTreeItemViewModel? FindItem(string pointer)
    {
        if (treeRoots.Count == 0) return null;
        var current = treeRoots[0];
        if (pointer.Length == 0) return current;
        if (!pointer.StartsWith('/')) return null;
        foreach (var encoded in pointer[1..].Split('/'))
        {
            var segment = encoded.Replace("~1", "/").Replace("~0", "~");
            int index;
            if (current.Node.Value is System.Text.Json.Nodes.JsonArray array)
            {
                if (!int.TryParse(segment, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out index) || index < 0 || index >= array.Count) return null;
            }
            else if (current.Node.Value is System.Text.Json.Nodes.JsonObject obj)
            {
                index = obj.IndexOf(segment);
                if (index < 0) return null;
            }
            else return null;
            current = current.Children[index];
        }
        return current;
    }

    private bool HasTree() => treeRoots.Count != 0;

    [RelayCommand(CanExecute = nameof(HasTree))]
    private void ExpandAll()
    {
        if (treeRoots.Count != 0) Expand(treeRoots[0]);
        static void Expand(JsonTreeItemViewModel item)
        {
            if (!item.IsContainer) return;
            item.IsExpanded = true;
            foreach (var child in item.Children) Expand(child);
        }
    }

    [RelayCommand(CanExecute = nameof(HasTree))]
    private void CollapseAll()
    {
        if (treeRoots.Count != 0) Collapse(treeRoots[0]);
        expandedPointers.Clear();
        static void Collapse(JsonTreeItemViewModel item)
        {
            foreach (var child in item.CreatedChildren) Collapse(child);
            item.IsExpanded = false;
        }
    }
}
