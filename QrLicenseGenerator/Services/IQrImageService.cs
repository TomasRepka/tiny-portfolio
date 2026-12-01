using QrLicenseGenerator.Models;

namespace QrLicenseGenerator.Services;

public interface IQrImageService
{
    QrImageResult Generate(QrLicenseRequest request);
}
