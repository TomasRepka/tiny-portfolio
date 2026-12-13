using System.Windows;
using System.Windows.Controls;

namespace JsonEditor.Desktop;

public partial class JsonTreeView : UserControl
{
    public JsonTreeView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is MainWindowViewModel old) old.TreeNavigationRequested -= Navigate;
            if (e.NewValue is MainWindowViewModel current) current.TreeNavigationRequested += Navigate;
        };
    }

    public void FocusTree() => Tree.Focus();

    private void Navigate(string pointer)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (!Tree.IsVisible || DataContext is not MainWindowViewModel vm || vm.TreeRoots.Count == 0) return;
            var target = vm.FindItem(pointer);
            if (target is null) return;
            var path = new Stack<JsonTreeItemViewModel>();
            for (var node = target.Node; node is not null; node = node.Parent)
            {
                var part = vm.FindItem(node.JsonPointer);
                if (part is null) return;
                path.Push(part);
            }
            ItemsControl container = Tree;
            while (path.TryPop(out var item))
            {
                container.ApplyTemplate(); container.UpdateLayout();
                var index = container.Items.IndexOf(item);
                if (index < 0) return;
                FindPanel(container)?.RealizeIndex(index);
                container.UpdateLayout();
                if (container.ItemContainerGenerator.ContainerFromIndex(index) is not TreeViewItem realized) return;
                if (path.Count == 0) { realized.IsSelected = true; realized.BringIntoView(); return; }
                realized.IsExpanded = true;
                realized.ApplyTemplate(); realized.UpdateLayout();
                container = realized;
            }
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static NavigableVirtualizingStackPanel? FindPanel(DependencyObject parent)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is NavigableVirtualizingStackPanel panel) return panel;
            if (child is TreeViewItem) continue;
            if (FindPanel(child) is { } nested) return nested;
        }
        return null;
    }

    private void Tree_SelectionChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is MainWindowViewModel viewModel && e.NewValue is JsonTreeItemViewModel selected)
            viewModel.SelectTreeItem(selected);
    }

    private void Item_RightButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var source = e.OriginalSource as DependencyObject;
        while (source is not null && source is not TreeViewItem) source = System.Windows.Media.VisualTreeHelper.GetParent(source);
        if (ReferenceEquals(sender, source) && source is TreeViewItem item) { item.IsSelected = true; item.Focus(); }
    }
}
