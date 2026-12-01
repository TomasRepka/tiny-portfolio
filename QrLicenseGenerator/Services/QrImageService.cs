using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using QRCoder;
using QrLicenseGenerator.Models;
using SkiaSharp;

namespace QrLicenseGenerator.Services;

public sealed partial class QrImageService(ILogger<QrImageService> logger) : IQrImageService
{
    private const float HorizontalCanvasMarginRatio = 0.085f;
    private const float TopCanvasMarginRatio = 0.075f;
    private const float MaximumQrHeightRatio = 0.66f;
    private const float CaptionFrameWidthRatio = 0.90f;

    public QrImageResult Generate(QrLicenseRequest request)
    {
        try
        {
            var validationError = Validate(request);
            if (validationError is not null)
            {
                return QrImageResult.Failure(validationError);
            }

            var caption = BuildCaption(request);
            using var generator = new QRCodeGenerator();
            using var qrData = generator.CreateQrCode(
                request.DownloadUrl.Trim(),
                ParseErrorCorrectionLevel(request.ErrorCorrectionLevel));

            var pngBytes = ComposePng(request, caption, qrData);
            return new QrImageResult
            {
                PngBytes = pngBytes,
                Base64Preview = $"data:image/png;base64,{Convert.ToBase64String(pngBytes)}",
                SuggestedFilename = BuildSuggestedFilename(request)
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to generate the QR license image.");
            return QrImageResult.Failure(
                "The image could not be generated. Check the values and try again.");
        }
    }

    private static byte[] ComposePng(
        QrLicenseRequest request,
        string? caption,
        QRCodeData qrData)
    {
        using var bitmap = new SKBitmap(
            request.OutputWidth,
            request.OutputHeight,
            SKColorType.Rgba8888,
            SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);

        var matrix = qrData.ModuleMatrix;
        var moduleCount = matrix.Count;
        var frameWidth = request.FrameWidth;
        var frameColor = SKColor.Parse(request.FrameColor);
        var horizontalMargin = (int)MathF.Round(
            request.OutputWidth * HorizontalCanvasMarginRatio);
        var maximumFramedQrSide = Math.Min(
            request.OutputWidth - (horizontalMargin * 2),
            (int)MathF.Floor(request.OutputHeight * MaximumQrHeightRatio));
        var moduleSize = Math.Min(
            request.PixelsPerModule,
            (maximumFramedQrSide - (frameWidth * 2)) / moduleCount);

        if (moduleSize < 1)
        {
            throw new InvalidOperationException(
                "The selected canvas is too small for this URL's QR code.");
        }

        var qrSide = moduleCount * moduleSize;
        var framedQrSide = qrSide + (frameWidth * 2);
        var qrLeft = (request.OutputWidth - qrSide) / 2;
        var frameLeft = qrLeft - frameWidth;
        var frameTop = Math.Max(
            frameWidth,
            (int)MathF.Round(request.OutputHeight * TopCanvasMarginRatio));
        var qrTop = frameTop + frameWidth;

        using var whitePaint = new SKPaint
        {
            Color = SKColors.White,
            IsAntialias = false
        };
        using var blackPaint = new SKPaint
        {
            Color = SKColors.Black,
            IsAntialias = false
        };
        using var framePaint = new SKPaint
        {
            Color = frameColor,
            IsAntialias = request.FrameCornerRadius > 0
        };

        // QR rounding stays within the quiet zone so no finder or data modules are clipped.
        var qrCornerRadius = Math.Min(
            request.FrameCornerRadius,
            frameWidth + (moduleSize * 3));
        canvas.DrawRoundRect(
            frameLeft,
            frameTop,
            framedQrSide,
            framedQrSide,
            qrCornerRadius,
            qrCornerRadius,
            framePaint);
        var innerCornerRadius = Math.Max(0, qrCornerRadius - frameWidth);
        canvas.DrawRoundRect(
            qrLeft,
            qrTop,
            qrSide,
            qrSide,
            innerCornerRadius,
            innerCornerRadius,
            whitePaint);

        for (var row = 0; row < moduleCount; row++)
        {
            for (var column = 0; column < moduleCount; column++)
            {
                if (!matrix[row][column])
                {
                    continue;
                }

                canvas.DrawRect(
                    qrLeft + (column * moduleSize),
                    qrTop + (row * moduleSize),
                    moduleSize,
                    moduleSize,
                    blackPaint);
            }
        }

        if (!string.IsNullOrWhiteSpace(caption))
        {
            DrawCaption(
                canvas,
                request,
                caption,
                frameTop + framedQrSide,
                frameColor);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    private static void DrawCaption(
        SKCanvas canvas,
        QrLicenseRequest request,
        string caption,
        int qrBottom,
        SKColor frameColor)
    {
        using var typeface = SKTypeface.FromFamilyName(
            "Segoe UI",
            SKFontStyle.Bold);
        using var paint = new SKPaint
        {
            Color = SKColors.White,
            IsAntialias = true
        };

        var fontSize = (float)request.CaptionFontSize;
        using var font = new SKFont(typeface, fontSize);
        var maximumFrameWidth = request.OutputWidth * CaptionFrameWidthRatio;
        var horizontalPadding = (float)request.FrameWidth;
        var maximumCaptionWidth = Math.Max(1, maximumFrameWidth - (horizontalPadding * 2));
        var availableTop = qrBottom + Math.Max(16, request.OutputHeight * 0.018f);
        var availableBottom = request.OutputHeight - Math.Max(
            28,
            request.OutputHeight * 0.06f);

        var measuredWidth = font.MeasureText(caption, paint);
        if (measuredWidth > maximumCaptionWidth)
        {
            fontSize *= (maximumCaptionWidth / measuredWidth) * 0.98f;
            font.Size = Math.Max(1, fontSize);
        }

        measuredWidth = font.MeasureText(caption, paint);
        horizontalPadding = request.FrameWidth;
        var metrics = font.Metrics;
        var captionHeight = metrics.Descent - metrics.Ascent;
        var verticalPadding = (float)request.FrameWidth;
        var frameHeight = captionHeight + (verticalPadding * 2);
        var availableHeight = Math.Max(1, availableBottom - availableTop);
        if (frameHeight > availableHeight)
        {
            fontSize *= (availableHeight / frameHeight) * 0.95f;
            font.Size = Math.Max(1, fontSize);
            metrics = font.Metrics;
            captionHeight = metrics.Descent - metrics.Ascent;
            measuredWidth = font.MeasureText(caption, paint);
            horizontalPadding = request.FrameWidth;
            verticalPadding = request.FrameWidth;
            frameHeight = captionHeight + (verticalPadding * 2);
        }

        var frameWidth = Math.Min(
            maximumFrameWidth,
            measuredWidth + (horizontalPadding * 2));
        var desiredCenter = availableTop + (frameHeight / 2);
        var minimumCenter = availableTop + (frameHeight / 2);
        var maximumCenter = availableBottom - (frameHeight / 2);
        var centerY = minimumCenter <= maximumCenter
            ? Math.Clamp(desiredCenter, minimumCenter, maximumCenter)
            : (availableTop + availableBottom) / 2;
        var baseline = centerY - ((metrics.Ascent + metrics.Descent) / 2);

        using var framePaint = new SKPaint
        {
            Color = frameColor,
            IsAntialias = request.FrameCornerRadius > 0
        };
        canvas.DrawRoundRect(
            (request.OutputWidth - frameWidth) / 2,
            centerY - (frameHeight / 2),
            frameWidth,
            frameHeight,
            request.FrameCornerRadius,
            request.FrameCornerRadius,
            framePaint);
        canvas.DrawText(
            caption,
            request.OutputWidth / 2f,
            baseline,
            SKTextAlign.Center,
            font,
            paint);
    }

    private static string? Validate(QrLicenseRequest request)
    {
        var context = new ValidationContext(request);
        var results = new List<ValidationResult>();
        return Validator.TryValidateObject(request, context, results, true)
            ? null
            : results.FirstOrDefault()?.ErrorMessage ?? "Check the entered values.";
    }

    private static string? BuildCaption(QrLicenseRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.CustomCaption))
        {
            return request.CustomCaption.Trim();
        }

        var platform = request.Platform?.Trim();
        var activationKey = request.ActivationKey?.Trim();

        if (string.IsNullOrWhiteSpace(platform) && string.IsNullOrWhiteSpace(activationKey))
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(platform))
        {
            return activationKey;
        }

        return string.IsNullOrWhiteSpace(activationKey)
            ? platform
            : $"{platform}: {activationKey}";
    }

    private static QRCodeGenerator.ECCLevel ParseErrorCorrectionLevel(string value) =>
        value.Trim().ToUpperInvariant() switch
        {
            "L" => QRCodeGenerator.ECCLevel.L,
            "M" => QRCodeGenerator.ECCLevel.M,
            "Q" => QRCodeGenerator.ECCLevel.Q,
            "H" => QRCodeGenerator.ECCLevel.H,
            _ => throw new ArgumentOutOfRangeException(
                nameof(value),
                "Unsupported QR error-correction level.")
        };

    private static string BuildSuggestedFilename(QrLicenseRequest request)
    {
        var source = $"{request.Platform}-{request.ActivationKey}".ToLowerInvariant();
        var stem = InvalidFilenameCharacters().Replace(source, "-").Trim('-');
        stem = DuplicateHyphens().Replace(stem, "-");
        return $"qr-{(string.IsNullOrWhiteSpace(stem) ? "license" : stem)}.png";
    }

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex InvalidFilenameCharacters();

    [GeneratedRegex("-{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex DuplicateHyphens();
}
