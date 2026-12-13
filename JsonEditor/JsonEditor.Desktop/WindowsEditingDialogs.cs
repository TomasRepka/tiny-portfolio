using System.Windows;
using System.Windows.Controls;

namespace JsonEditor.Desktop;

public sealed class WindowsEditingDialogs : IEditingDialogs
{
    public bool Confirm(string message) => MessageBox.Show(message, "JsonEditor", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    public string? Prompt(string title, string label, string initialValue)
    {
        var window = new Window { Title = title, Width = 440, Height = 190, MinWidth = 340, MinHeight = 170, WindowStartupLocation = WindowStartupLocation.CenterOwner, Owner = Application.Current?.MainWindow, ShowInTaskbar = false };
        var panel = new DockPanel { Margin = new Thickness(12) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 75, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 75 };
        ok.Click += (_, _) => window.DialogResult = true;
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
        var caption = new TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 6) };
        DockPanel.SetDock(caption, Dock.Top); panel.Children.Add(caption);
        var input = new TextBox { Text = initialValue, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        panel.Children.Add(input);
        window.Content = panel;
        window.Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
        return window.ShowDialog() == true ? input.Text : null;
    }
}
