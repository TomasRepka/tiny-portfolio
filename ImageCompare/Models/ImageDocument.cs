using System.Windows.Media.Imaging;

namespace ImageCompare.Models;

public sealed class ImageDocument
{
    public required string FilePath { get; init; }
    public required string FileName { get; init; }
    public required BitmapSource Bitmap { get; init; }
    public required int PixelWidth { get; init; }
    public required int PixelHeight { get; init; }

    public string Dimensions => $"{PixelWidth:N0} × {PixelHeight:N0}";
}
