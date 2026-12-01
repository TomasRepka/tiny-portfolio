namespace QrLicenseGenerator.Modules.WirePayment.Models;

public sealed class WireQrResult
{
    public bool Success { get; init; }

    public string PayloadType { get; init; } = string.Empty;

    public string Payload { get; init; } = string.Empty;

    public byte[] QrPngBytes { get; init; } = [];

    public byte[] PaymentCardPngBytes { get; init; } = [];

    public string PreviewBase64 { get; init; } = string.Empty;

    public string SuggestedFilename { get; init; } = string.Empty;

    public IReadOnlyList<string> Errors { get; init; } = [];

    public static WireQrResult Failure(IEnumerable<string> errors) =>
        new() { Errors = errors.Distinct(StringComparer.Ordinal).ToArray() };
}
