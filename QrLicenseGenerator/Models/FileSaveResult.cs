namespace QrLicenseGenerator.Models;

public sealed class FileSaveResult
{
    public bool Saved { get; init; }

    public bool Canceled { get; init; }

    public string? FilePath { get; init; }

    public string? ErrorMessage { get; init; }
}
