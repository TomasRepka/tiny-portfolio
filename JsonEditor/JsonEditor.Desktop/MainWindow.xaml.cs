using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;

namespace JsonEditor.Desktop;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    private readonly string[] startupArguments;

    public MainWindow() : this(Array.Empty<string>()) { }

    public MainWindow(string[] startupArguments)
    {
        this.startupArguments = startupArguments ?? throw new ArgumentNullException(nameof(startupArguments));
        InitializeComponent();
        if (DataContext is MainWindowViewModel viewModel)
        {
            viewModel.ExitRequested += (_, _) => Close();
            viewModel.SearchFocusRequested += (_, _) =>
            {
                if (!SearchInput.IsKeyboardFocusWithin) previousSearchFocus = Keyboard.FocusedElement;
                Dispatcher.BeginInvoke(() => { SearchInput.Focus(); SearchInput.SelectAll(); }, System.Windows.Threading.DispatcherPriority.Input);
            };
            viewModel.SearchClosed += (_, _) => Dispatcher.BeginInvoke(RestoreSearchFocus, System.Windows.Threading.DispatcherPriority.Input);
            viewModel.WorkspaceFocusRequested += (_, _) => Dispatcher.BeginInvoke(FocusWorkspace, System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    private bool closeApproved;
    private bool closing;
    private IInputElement? previousSearchFocus;

    private void SearchInput_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (DataContext is MainWindowViewModel viewModel)
        {
            previousSearchFocus ??= e.OldFocus;
            viewModel.IsSearchVisible = true;
        }
    }

    private void RestoreSearchFocus()
    {
        if (previousSearchFocus is UIElement { IsVisible: true, IsEnabled: true, Focusable: true } element && Keyboard.Focus(element) is not null)
        {
            previousSearchFocus = null;
            return;
        }
        previousSearchFocus = null;
        FocusWorkspace();
    }

    private void FocusWorkspace()
    {
        if (DataContext is not MainWindowViewModel viewModel || !viewModel.HasDocument) return;
        if (viewModel.ViewMode == EditorViewMode.Tree) TreeView.FocusTree();
        else SourceView.FocusEditor();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        // Text boxes keep their local draft undo; AvalonEdit handles unified document undo itself.
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && e.Key is Key.Z or Key.Y) return;
        foreach (var binding in InputBindings.OfType<KeyBinding>())
        {
            if (binding.Gesture is not KeyGesture gesture || !gesture.Matches(null, e)) continue;
            if (binding.Command?.CanExecute(binding.CommandParameter) == true)
            {
                binding.Command.Execute(binding.CommandParameter);
                e.Handled = true;
            }
            return;
        }
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel viewModel) return;
        IsEnabled = false;
        try
        {
            var settings = await viewModel.LoadSettingsAsync();
            if (!IsLoaded) return;
            Width = settings.WindowWidth;
            Height = settings.WindowHeight;
            if (settings.WindowLeft is double left && settings.WindowTop is double top &&
                left + Width > SystemParameters.VirtualScreenLeft + 64 &&
                left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 64 &&
                top >= SystemParameters.VirtualScreenTop &&
                top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 64)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = left; Top = top;
            }
            await viewModel.OpenStartupArgumentsAsync(startupArguments);
        }
        finally { if (IsLoaded) IsEnabled = true; }
    }

    private async void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (closeApproved) return;
        e.Cancel = true;
        if (closing) return;
        closing = true;
        if (DataContext is MainWindowViewModel viewModel && await viewModel.CanCloseWindowAsync())
        {
            IsEnabled = false;
            var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
            await viewModel.SaveSettingsAsync(bounds.Width, bounds.Height, bounds.Left, bounds.Top);
            closeApproved = true;
            Close();
        }
        else closing = false;
    }

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        var paths = e.Data.GetData(DataFormats.FileDrop) as string[];
        e.Effects = paths is { Length: 1 } && string.Equals(System.IO.Path.GetExtension(paths[0]), ".json", StringComparison.OrdinalIgnoreCase)
            ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } paths && DataContext is MainWindowViewModel viewModel)
            await viewModel.OpenDroppedFileAsync(paths[0]);
        e.Handled = true;
    }
}
