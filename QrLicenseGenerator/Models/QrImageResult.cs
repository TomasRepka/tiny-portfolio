namespace QrLicenseGenerator.Models;

public sealed class QrImageResult
{
    public byte[] PngBytes { get; init; } = [];

    public string Base64Preview { get; init; } = string.Empty;

    public string SuggestedFilename { get; init; } = string.Empty;

    public string? ErrorMessage { get; init; }

    public bool IsSuccess => PngBytes.Length > 0 && string.IsNullOrWhiteSpace(ErrorMessage);

    public static QrImageResult Failure(string errorMessage) =>
        new() { ErrorMessage = errorMessage };
}
