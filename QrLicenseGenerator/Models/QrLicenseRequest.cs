using System.ComponentModel.DataAnnotations;

namespace QrLicenseGenerator.Models;

public sealed class QrLicenseRequest : IValidatableObject
{
    [Required(ErrorMessage = "App download URL is required.")]
    public string DownloadUrl { get; set; } = string.Empty;

    [StringLength(80, ErrorMessage = "Platform name must be 80 characters or fewer.")]
    public string? Platform { get; set; } = "Android";

    [StringLength(160, ErrorMessage = "Activation/license key must be 160 characters or fewer.")]
    public string? ActivationKey { get; set; } = "ATT-08D-3K2";

    [StringLength(240, ErrorMessage = "Custom caption must be 240 characters or fewer.")]
    public string? CustomCaption { get; set; } = string.Empty;

    [Range(500, 4000, ErrorMessage = "Output width must be between 500 and 4000 pixels.")]
    public int OutputWidth { get; set; } = 1080;

    [Range(700, 5000, ErrorMessage = "Output height must be between 700 and 5000 pixels.")]
    public int OutputHeight { get; set; } = 1440;

    [Range(20, 250, ErrorMessage = "Caption font size must be between 20 and 250 pixels.")]
    public int CaptionFontSize { get; set; } = 78;

    [Range(4, 50, ErrorMessage = "QR density must be between 4 and 50 pixels per module.")]
    public int PixelsPerModule { get; set; } = 20;

    [RegularExpression("^[LMQH]$", ErrorMessage = "Choose a valid QR error-correction level.")]
    public string ErrorCorrectionLevel { get; set; } = "Q";

    [Range(1, 200, ErrorMessage = "Frame width must be between 1 and 200 pixels.")]
    public int FrameWidth { get; set; } = 20;

    [Range(0, 300, ErrorMessage = "Corner radius must be between 0 and 300 pixels.")]
    public int FrameCornerRadius { get; set; }

    [Required(ErrorMessage = "Frame colour is required.")]
    [RegularExpression(
        "^#[0-9A-Fa-f]{6}$",
        ErrorMessage = "Frame colour must be a six-digit hex colour such as #000000.")]
    public string FrameColor { get; set; } = "#000000";

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (!Uri.TryCreate(DownloadUrl?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            yield return new ValidationResult(
                "Enter a valid absolute HTTP or HTTPS URL.",
                [nameof(DownloadUrl)]);
        }
    }
}
