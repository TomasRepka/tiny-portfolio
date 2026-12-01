using ImageCompare.ViewModels;
using System.IO;
using System.Windows;

namespace ImageCompare;

public partial class MainWindow : Window
{
    private static readonly HashSet<string> SupportedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp" };

    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
    }

    private void ImagePanel_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = TryGetSingleFile(e.Data, out var filePath) &&
                    SupportedExtensions.Contains(Path.GetExtension(filePath))
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async void ImageAPanel_Drop(object sender, DragEventArgs e) => await LoadDroppedFileAsync(e, true);
    private async void ImageBPanel_Drop(object sender, DragEventArgs e) => await LoadDroppedFileAsync(e, false);

    private async Task LoadDroppedFileAsync(DragEventArgs e, bool isImageA)
    {
        if (DataContext is MainViewModel viewModel && TryGetSingleFile(e.Data, out var filePath))
        {
            await viewModel.LoadImageFromPathAsync(isImageA, filePath);
        }
        else
        {
            MessageBox.Show("Drop a single PNG, JPEG, or BMP image file.", "Image Compare",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private static bool TryGetSingleFile(IDataObject data, out string filePath)
    {
        filePath = string.Empty;
        if (!data.GetDataPresent(DataFormats.FileDrop) || data.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } files)
        {
            return false;
        }

        filePath = files[0];
        return true;
    }
}
