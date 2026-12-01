using ImageCompare.Models;
using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;

namespace ImageCompare.Services;

public sealed class ImageLoaderService
{
    private static readonly HashSet<string> SupportedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp" };

    public bool IsSupportedFile(string filePath) =>
        SupportedExtensions.Contains(Path.GetExtension(filePath));

    public async Task<ImageDocument> LoadAsync(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            throw new ImageLoadException("The selected image file does not exist.");
        }

        if (!IsSupportedFile(filePath))
        {
            throw new ImageLoadException("This file type is not supported. Choose a PNG, JPEG, or BMP image.");
        }

        try
        {
            return await Task.Run(() => LoadCore(filePath));
        }
        catch (ImageLoadException)
        {
            throw;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            Debug.WriteLine(exception);
            throw new ImageLoadException("The selected file could not be opened as an image.", exception);
        }
        catch (Exception exception)
        {
            Debug.WriteLine(exception);
            throw new ImageLoadException("The selected file could not be opened as an image.", exception);
        }
    }

    private static ImageDocument LoadCore(string filePath)
    {
        using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();

        if (bitmap.PixelWidth <= 0 || bitmap.PixelHeight <= 0)
        {
            throw new ImageLoadException("The selected file does not contain a usable image.");
        }

        return new ImageDocument
        {
            FilePath = Path.GetFullPath(filePath),
            FileName = Path.GetFileName(filePath),
            Bitmap = bitmap,
            PixelWidth = bitmap.PixelWidth,
            PixelHeight = bitmap.PixelHeight
        };
    }
}

public sealed class ImageLoadException(string message, Exception? innerException = null)
    : Exception(message, innerException);
