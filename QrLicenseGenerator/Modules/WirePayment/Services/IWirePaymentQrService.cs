using QrLicenseGenerator.Modules.WirePayment.Models;

namespace QrLicenseGenerator.Modules.WirePayment.Services;

public interface IWirePaymentQrService
{
    WireQrResult Generate(WirePaymentRequest request);
}
