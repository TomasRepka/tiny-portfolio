namespace QrLicenseGenerator.Modules.WirePayment.Services;

public sealed class WirePayloadBuildResult
{
    public bool Success => Errors.Count == 0;

    public string PayloadType { get; init; } = string.Empty;

    public string Payload { get; init; } = string.Empty;

    public IReadOnlyList<string> Errors { get; init; } = [];

    public static WirePayloadBuildResult Failure(IEnumerable<string> errors) =>
        new() { Errors = errors.Distinct(StringComparer.Ordinal).ToArray() };
}
