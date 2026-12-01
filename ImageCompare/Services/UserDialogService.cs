using Microsoft.Win32;
using System.Windows;

namespace ImageCompare.Services;

public sealed class UserDialogService : IUserDialogService
{
    private const string InputFilter = "Image files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|PNG Image (*.png)|*.png|JPEG Image (*.jpg;*.jpeg)|*.jpg;*.jpeg|Bitmap Image (*.bmp)|*.bmp";

    public string? SelectImageFile(string title)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = InputFilter,
            CheckFileExists = true,
            Multiselect = false
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public string? SelectExportFile()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export comparison",
            Filter = "PNG Image (*.png)|*.png|JPEG Image (*.jpg)|*.jpg",
            FilterIndex = 1,
            DefaultExt = ".png",
            AddExtension = true,
            OverwritePrompt = true,
            FileName = "comparison.png"
        };

        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public void ShowError(string message) =>
        MessageBox.Show(message, "Image Compare", MessageBoxButton.OK, MessageBoxImage.Warning);
}
