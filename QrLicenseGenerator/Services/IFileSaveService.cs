using QrLicenseGenerator.Models;

namespace QrLicenseGenerator.Services;

public interface IFileSaveService
{
    Task<FileSaveResult> SavePngAsync(
        byte[] pngBytes,
        string suggestedFilename,
        CancellationToken cancellationToken = default);
}
