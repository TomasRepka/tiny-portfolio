using System.Windows;
using Microsoft.Win32;

namespace JsonEditor.Desktop;

public sealed class WindowsFileDialogs : IFileDialogs
{
    public string? OpenFile()
    {
        var dialog = new OpenFileDialog { Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*", CheckFileExists = true };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? SaveFile(string? currentPath)
    {
        var dialog = new SaveFileDialog
        {
            Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
            DefaultExt = ".json", AddExtension = true,
            FileName = currentPath is null ? "Untitled.json" : System.IO.Path.GetFileName(currentPath),
            InitialDirectory = currentPath is null ? null : System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(currentPath)),
            // The file service deliberately refuses unrelated existing targets.
            OverwritePrompt = false
        };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public UnsavedChoice ConfirmUnsavedChanges() => MessageBox.Show(
        "Save changes to the current document?", "JsonEditor", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning) switch
    {
        MessageBoxResult.Yes => UnsavedChoice.Save,
        MessageBoxResult.No => UnsavedChoice.Discard,
        _ => UnsavedChoice.Cancel
    };

    public void ShowError(string message) => MessageBox.Show(message, "JsonEditor", MessageBoxButton.OK, MessageBoxImage.Error);
}
