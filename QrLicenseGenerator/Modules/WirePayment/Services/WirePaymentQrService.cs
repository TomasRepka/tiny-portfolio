using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using QRCoder;
using QrLicenseGenerator.Modules.WirePayment.Models;
using SkiaSharp;

namespace QrLicenseGenerator.Modules.WirePayment.Services;

public sealed partial class WirePaymentQrService(
    EpcQrPayloadBuilder epcBuilder,
    StructuredWirePayloadBuilder structuredBuilder,
    IbanValidator ibanValidator,
    ILogger<WirePaymentQrService> logger) : IWirePaymentQrService
{
    private const int CardWidth = 1200;
    private const int CardHeight = 2000;

    public WireQrResult Generate(WirePaymentRequest request)
    {
        try
        {
            var errors = ValidateCommon(request);
            if (errors.Count > 0)
            {
                return WireQrResult.Failure(errors);
            }

            var payload = SelectPayload(request);
            if (!payload.Success)
            {
                return WireQrResult.Failure(payload.Errors);
            }

            var eccLevel = payload.PayloadType == "EPC / SEPA"
                ? QRCodeGenerator.ECCLevel.M
                : ParseErrorCorrectionLevel(request.ErrorCorrectionLevel);

            using var generator = new QRCodeGenerator();
            using var qrData = generator.CreateQrCode(
                payload.Payload,
                eccLevel,
                forceUtf8: true,
                utf8BOM: false,
                eciMode: QRCodeGenerator.EciMode.Utf8,
                requestedVersion: -1);

            if (payload.PayloadType == "EPC / SEPA" && qrData.ModuleMatrix.Count > 69)
            {
                return WireQrResult.Failure(
                    ["The EPC payment data requires a QR version above the permitted version 13."]);
            }

            var qrPng = RenderQrPng(qrData, request.PixelsPerModule);
            var cardPng = RenderPaymentCard(qrData, request);

            return new WireQrResult
            {
                Success = true,
                PayloadType = payload.PayloadType,
                Payload = payload.Payload,
                QrPngBytes = qrPng,
                PaymentCardPngBytes = cardPng,
                PreviewBase64 = $"data:image/png;base64,{Convert.ToBase64String(cardPng)}",
                SuggestedFilename = BuildSuggestedFilename(request.BeneficiaryName)
            };
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Wire payment QR generation failed. IBAN: {MaskedIban}",
                IbanValidator.Mask(request?.Iban));
            return WireQrResult.Failure(
                ["The wire payment QR could not be generated. Check the supplied values and try again."]);
        }
    }

    private WirePayloadBuildResult SelectPayload(WirePaymentRequest request) =>
        request.Format switch
        {
            WireQrFormat.EpcSepa => epcBuilder.Build(request),
            WireQrFormat.StructuredText => structuredBuilder.Build(request),
            WireQrFormat.Auto => SelectAutomaticPayload(request),
            _ => WirePayloadBuildResult.Failure(["Choose a valid wire QR format."])
        };

    private WirePayloadBuildResult SelectAutomaticPayload(WirePaymentRequest request)
    {
        var epcPayload = epcBuilder.Build(request);
        return epcPayload.Success ? epcPayload : structuredBuilder.Build(request);
    }

    private List<string> ValidateCommon(WirePaymentRequest request)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(request.BeneficiaryName))
        {
            errors.Add("Beneficiary name is required.");
        }

        var currency = request.Currency?.Trim() ?? string.Empty;
        if (!CurrencyCode().IsMatch(currency))
        {
            errors.Add("Currency must be a three-letter ISO 4217-style code.");
        }

        if (request.Amount is <= 0)
        {
            errors.Add("Amount must be greater than zero when supplied.");
        }

        if (!string.IsNullOrWhiteSpace(request.Iban) &&
            !ibanValidator.IsValid(request.Iban, out var ibanError))
        {
            errors.Add(ibanError);
        }

        var bic = NormalizeCode(request.Bic);
        if (!string.IsNullOrEmpty(bic) && !BicCode().IsMatch(bic))
        {
            errors.Add("The supplied BIC/SWIFT code is invalid.");
        }

        if (request.PixelsPerModule is < 4 or > 50)
        {
            errors.Add("QR density must be between 4 and 50 pixels per module.");
        }

        if (!ErrorCorrectionCode().IsMatch(request.ErrorCorrectionLevel ?? string.Empty))
        {
            errors.Add("Choose QR error correction level L, M, Q, or H.");
        }

        return errors;
    }

    private static byte[] RenderQrPng(QRCodeData qrData, int pixelsPerModule)
    {
        var moduleCount = qrData.ModuleMatrix.Count;
        var side = moduleCount * pixelsPerModule;
        using var bitmap = new SKBitmap(
            side,
            side,
            SKColorType.Rgba8888,
            SKAlphaType.Opaque);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        DrawQrModules(canvas, qrData, 0, 0, pixelsPerModule);
        return EncodePng(bitmap);
    }

    private static byte[] RenderPaymentCard(QRCodeData qrData, WirePaymentRequest request)
    {
        using var bitmap = new SKBitmap(
            CardWidth,
            CardHeight,
            SKColorType.Rgba8888,
            SKAlphaType.Opaque);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);

        using var borderPaint = new SKPaint
        {
            Color = new SKColor(31, 41, 55),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 5,
            IsAntialias = true
        };
        canvas.DrawRoundRect(24, 24, CardWidth - 48, CardHeight - 48, 24, 24, borderPaint);

        using var boldTypeface = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Bold);
        using var regularTypeface = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Normal);
        using var darkPaint = new SKPaint
        {
            Color = new SKColor(22, 32, 42),
            IsAntialias = true
        };
        using var mutedPaint = new SKPaint
        {
            Color = new SKColor(71, 84, 103),
            IsAntialias = true
        };
        using var titleFont = new SKFont(boldTypeface, 66);
        using var detailFont = new SKFont(regularTypeface, 34);
        using var warningFont = new SKFont(boldTypeface, 30);

        canvas.DrawText(
            "WIRE PAYMENT",
            CardWidth / 2f,
            115,
            SKTextAlign.Center,
            titleFont,
            darkPaint);

        var moduleCount = qrData.ModuleMatrix.Count;
        var moduleSize = Math.Max(1, Math.Min(15, 720 / moduleCount));
        var qrSide = moduleCount * moduleSize;
        var qrLeft = (CardWidth - qrSide) / 2;
        const int qrTop = 165;
        using var qrBackground = new SKPaint { Color = SKColors.White, IsAntialias = false };
        canvas.DrawRect(qrLeft, qrTop, qrSide, qrSide, qrBackground);
        DrawQrModules(canvas, qrData, qrLeft, qrTop, moduleSize);

        var details = BuildCardDetails(request);
        var y = (float)(qrTop + qrSide + 74);
        foreach (var detail in details)
        {
            y = DrawWrappedText(
                canvas,
                detail,
                90,
                y,
                CardWidth - 180,
                detailFont,
                darkPaint,
                47);
            y += 17;
        }

        canvas.DrawText(
            "Always verify beneficiary and bank details before submitting the transfer.",
            CardWidth / 2f,
            CardHeight - 92,
            SKTextAlign.Center,
            warningFont,
            mutedPaint);

        return EncodePng(bitmap);
    }

    private static IReadOnlyList<string> BuildCardDetails(WirePaymentRequest request)
    {
        var details = new List<string>();
        AddDetail(details, "Beneficiary", request.BeneficiaryName);
        AddDetail(details, "Recipient Address", request.RecipientAddress);
        AddDetail(
            details,
            "IBAN",
            IbanValidator.FormatForDisplay(request.Iban, request.ShowFullBankDetails));
        AddDetail(details, "BIC/SWIFT", NormalizeCode(request.Bic));
        AddDetail(details, "Bank", request.BankName);
        AddDetail(details, "Bank Address", request.BankAddress);
        if (request.Amount is not null)
        {
            details.Add(
                $"Amount: {request.Amount.Value.ToString("N2", CultureInfo.InvariantCulture)} " +
                request.Currency.Trim().ToUpperInvariant());
        }

        AddDetail(details, "Reference", request.Reference);
        AddDetail(details, "Remittance", request.RemittanceInformation);
        AddDetail(details, "Purpose", request.PaymentPurpose);
        return details;
    }

    private static float DrawWrappedText(
        SKCanvas canvas,
        string text,
        float x,
        float y,
        float maximumWidth,
        SKFont font,
        SKPaint paint,
        float lineHeight)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var line = string.Empty;
        foreach (var word in words)
        {
            var candidate = string.IsNullOrEmpty(line) ? word : $"{line} {word}";
            if (!string.IsNullOrEmpty(line) && font.MeasureText(candidate, paint) > maximumWidth)
            {
                canvas.DrawText(line, x, y, SKTextAlign.Left, font, paint);
                y += lineHeight;
                line = word;
            }
            else
            {
                line = candidate;
            }
        }

        if (!string.IsNullOrEmpty(line))
        {
            canvas.DrawText(line, x, y, SKTextAlign.Left, font, paint);
            y += lineHeight;
        }

        return y;
    }

    private static void DrawQrModules(
        SKCanvas canvas,
        QRCodeData qrData,
        int left,
        int top,
        int moduleSize)
    {
        using var modulePaint = new SKPaint { Color = SKColors.Black, IsAntialias = false };
        var matrix = qrData.ModuleMatrix;
        for (var row = 0; row < matrix.Count; row++)
        {
            for (var column = 0; column < matrix.Count; column++)
            {
                if (matrix[row][column])
                {
                    canvas.DrawRect(
                        left + (column * moduleSize),
                        top + (row * moduleSize),
                        moduleSize,
                        moduleSize,
                        modulePaint);
                }
            }
        }
    }

    private static byte[] EncodePng(SKBitmap bitmap)
    {
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static QRCodeGenerator.ECCLevel ParseErrorCorrectionLevel(string value) =>
        value.Trim().ToUpperInvariant() switch
        {
            "L" => QRCodeGenerator.ECCLevel.L,
            "M" => QRCodeGenerator.ECCLevel.M,
            "Q" => QRCodeGenerator.ECCLevel.Q,
            "H" => QRCodeGenerator.ECCLevel.H,
            _ => throw new ArgumentOutOfRangeException(nameof(value))
        };

    private static string NormalizeCode(string? value) =>
        string.Concat((value ?? string.Empty).Where(character => !char.IsWhiteSpace(character)))
            .ToUpperInvariant();

    private static void AddDetail(ICollection<string> details, string label, string? value)
    {
        var clean = StructuredWirePayloadBuilder.CleanLine(value);
        if (!string.IsNullOrEmpty(clean))
        {
            details.Add($"{label}: {clean}");
        }
    }

    private static string BuildSuggestedFilename(string beneficiaryName)
    {
        var stem = InvalidFilenameCharacters()
            .Replace(beneficiaryName.Trim().ToLowerInvariant(), "-")
            .Trim('-');
        stem = DuplicateHyphens().Replace(stem, "-");
        return $"wire-payment-{(string.IsNullOrEmpty(stem) ? "instructions" : stem)}.png";
    }

    [GeneratedRegex("^[A-Za-z]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyCode();

    [GeneratedRegex("^[A-Z]{4}[A-Z]{2}[A-Z0-9]{2}([A-Z0-9]{3})?$", RegexOptions.CultureInvariant)]
    private static partial Regex BicCode();

    [GeneratedRegex("^[LMQH]$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ErrorCorrectionCode();

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex InvalidFilenameCharacters();

    [GeneratedRegex("-{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex DuplicateHyphens();
}
