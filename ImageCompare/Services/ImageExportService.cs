using ImageCompare.Models;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ImageCompare.Services;

public sealed class ImageExportService
{
    private const int JpegQuality = 93;

    public async Task ExportAsync(
        string filePath,
        ImageDocument imageA,
        ImageDocument imageB,
        ComparisonMode mode,
        double splitPosition,
        double fadeValue,
        double zoom,
        double panX,
        double panY)
    {
        try
        {
            var pixels = await Application.Current.Dispatcher.InvokeAsync(() =>
                Render(imageA, imageB, mode, splitPosition, fadeValue, zoom, panX, panY));

            await Task.Run(() => Encode(filePath, pixels));
        }
        catch (Exception exception)
        {
            Debug.WriteLine(exception);
            throw new ImageExportException("The comparison image could not be saved.", exception);
        }
    }

    private static BitmapSource Render(
        ImageDocument imageA,
        ImageDocument imageB,
        ComparisonMode mode,
        double splitPosition,
        double fadeValue,
        double zoom,
        double panX,
        double panY)
    {
        // Image A defines the deterministic comparison coordinate space.
        var panelWidth = imageA.PixelWidth;
        var width = mode == ComparisonMode.SideBySide ? checked(panelWidth * 2) : panelWidth;
        var height = imageA.PixelHeight;
        var canvas = new Rect(0, 0, width, height);

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(245, 245, 245)), null, canvas);

            if (mode == ComparisonMode.Split)
            {
                var transform = CreateTransform(new Rect(0, 0, panelWidth, height), zoom, panX, panY);
                var splitX = Math.Clamp(splitPosition, 0, 1) * width;
                DrawClipped(context, imageA.Bitmap, canvas, new Rect(0, 0, splitX, height), transform);
                DrawClipped(context, imageB.Bitmap, GetUniformRect(imageB, canvas), new Rect(splitX, 0, width - splitX, height), transform);
            }
            else if (mode == ComparisonMode.Fade)
            {
                var transform = CreateTransform(new Rect(0, 0, panelWidth, height), zoom, panX, panY);
                var blend = Math.Clamp(fadeValue, 0, 1);
                context.PushTransform(new MatrixTransform(transform));
                context.PushOpacity(1 - blend);
                context.DrawImage(imageA.Bitmap, canvas);
                context.Pop();
                context.PushOpacity(blend);
                context.DrawImage(imageB.Bitmap, GetUniformRect(imageB, canvas));
                context.Pop();
                context.Pop();
            }
            else
            {
                var leftPanel = new Rect(0, 0, panelWidth, height);
                var rightPanel = new Rect(panelWidth, 0, panelWidth, height);
                DrawClipped(context, imageA.Bitmap, leftPanel, leftPanel,
                    CreateTransform(leftPanel, zoom, panX, panY));
                DrawClipped(context, imageB.Bitmap, GetUniformRect(imageB, rightPanel), rightPanel,
                    CreateTransform(rightPanel, zoom, panX, panY));
            }
        }

        var result = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }

    private static void DrawClipped(DrawingContext context, BitmapSource bitmap, Rect destination, Rect clip, Matrix transform)
    {
        context.PushClip(new RectangleGeometry(clip));
        context.PushTransform(new MatrixTransform(transform));
        context.DrawImage(bitmap, destination);
        context.Pop();
        context.Pop();
    }

    private static Matrix CreateTransform(Rect panel, double zoom, double panX, double panY)
    {
        var transform = Matrix.Identity;
        transform.ScaleAt(zoom, zoom, panel.X + panel.Width / 2, panel.Y + panel.Height / 2);
        transform.Translate(panX * panel.Width, panY * panel.Height);
        return transform;
    }

    private static Rect GetUniformRect(ImageDocument image, Rect canvas)
    {
        var scale = Math.Min(canvas.Width / image.PixelWidth, canvas.Height / image.PixelHeight);
        var width = image.PixelWidth * scale;
        var height = image.PixelHeight * scale;
        return new Rect(
            canvas.X + (canvas.Width - width) / 2,
            canvas.Y + (canvas.Height - height) / 2,
            width,
            height);
    }

    private static void Encode(string filePath, BitmapSource bitmap)
    {
        var extension = Path.GetExtension(filePath);
        BitmapEncoder encoder = extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase)
            ? new JpegBitmapEncoder { QualityLevel = JpegQuality }
            : new PngBitmapEncoder();

        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        encoder.Save(stream);
    }
}

public sealed class ImageExportException(string message, Exception innerException)
    : Exception(message, innerException);
