using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using JsonEditor.Desktop;

namespace JsonEditor.Desktop.Tests;

public class WindowInteractionTests
{
    [Fact]
    public void WindowDeclaresAllRequestedKeyboardBindings()
    {
        RunSta(() =>
        {
            var window = new MainWindow();
            var bindings = window.InputBindings.OfType<KeyBinding>().ToArray();
            AssertBinding(Key.N, ModifierKeys.Control, "NewCommand");
            AssertBinding(Key.O, ModifierKeys.Control, "OpenCommand");
            AssertBinding(Key.S, ModifierKeys.Control, "SaveCommand");
            AssertBinding(Key.S, ModifierKeys.Control | ModifierKeys.Shift, "SaveAsCommand");
            AssertBinding(Key.W, ModifierKeys.Control, "CloseCommand");
            AssertBinding(Key.F, ModifierKeys.Control, "ShowSearchCommand");
            AssertBinding(Key.F, ModifierKeys.Control | ModifierKeys.Shift, "FormatCommand");
            AssertBinding(Key.Z, ModifierKeys.Control, "UndoCommand");
            AssertBinding(Key.Y, ModifierKeys.Control, "RedoCommand");
            AssertBinding(Key.Z, ModifierKeys.Control | ModifierKeys.Shift, "RedoCommand");
            AssertBinding(Key.F7, ModifierKeys.None, "ValidateCommand");
            AssertBinding(Key.Escape, ModifierKeys.None, "CloseSearchCommand");

            void AssertBinding(Key key, ModifierKeys modifiers, string command)
            {
                var match = Assert.Single(bindings, b => b.Key == key && b.Modifiers == modifiers);
                Assert.Equal(command, BindingOperations.GetBinding(match, InputBinding.CommandProperty)?.Path.Path);
            }
        });
    }

    [Fact]
    public void LayoutContainsFocusableControlsResizablePanesAndKeyboardContextMenu()
    {
        RunSta(() =>
        {
            var window = new MainWindow();
            Assert.True(window.MinWidth >= 660);
            Assert.True(window.MinHeight >= 420);
            Assert.NotEqual(ResizeMode.NoResize, window.ResizeMode);
            var search = Assert.IsType<TextBox>(window.FindName("SearchInput"));
            Assert.True(search.Focusable);
            Assert.True(search.IsTabStop);
            var treeView = Assert.IsType<JsonTreeView>(window.FindName("TreeView"));
            var tree = Assert.IsType<TreeView>(treeView.FindName("Tree"));
            Assert.True(tree.Focusable);
            Assert.True(VirtualizingPanel.GetIsVirtualizing(tree));
            Assert.Contains(tree.ItemContainerStyle.Setters.OfType<Setter>(), setter => setter.Property == FrameworkElement.ContextMenuProperty);
            Assert.Contains(tree.ItemContainerStyle.Setters.OfType<EventSetter>(), setter => setter.Event == UIElement.PreviewMouseRightButtonDownEvent);
            var source = Assert.IsType<JsonSourceView>(window.FindName("SourceView"));
            Assert.True(((ICSharpCode.AvalonEdit.TextEditor)source.FindName("Editor")).TextArea.Focusable);

            // Exercise WPF layout at minimum dimensions and with a 150% layout transform.
            var content = Assert.IsAssignableFrom<FrameworkElement>(window.Content);
            content.Measure(new Size(660, 420));
            content.Arrange(new Rect(0, 0, 660, 420));
            Assert.True(content.ActualWidth > 0);
            content.LayoutTransform = new ScaleTransform(1.5, 1.5);
            content.Measure(new Size(990, 630));
            content.Arrange(new Rect(0, 0, 990, 630));
            Assert.True(content.ActualWidth > 0);
        });
    }

    [Fact]
    public void ReadOnlyPropertyPathUsesOneWayBinding()
    {
        RunSta(() =>
        {
            var view = new PropertyEditorView();
            var field = Assert.IsType<TextBox>(view.FindName("PathText"));
            Assert.True(field.IsReadOnly);
            Assert.Equal(BindingMode.OneWay, BindingOperations.GetBinding(field, TextBox.TextProperty)!.Mode);
        });
    }

    private static void RunSta(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { action(); } catch (Exception exception) { error = exception; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start(); thread.Join();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
