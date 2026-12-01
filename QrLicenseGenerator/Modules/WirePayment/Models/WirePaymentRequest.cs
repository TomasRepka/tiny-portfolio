using System.ComponentModel.DataAnnotations;

namespace QrLicenseGenerator.Modules.WirePayment.Models;

public sealed class WirePaymentRequest
{
    [Required(ErrorMessage = "Beneficiary name is required.")]
    public string BeneficiaryName { get; set; } = string.Empty;

    public string Iban { get; set; } = string.Empty;

    public string Bic { get; set; } = string.Empty;

    public string BankName { get; set; } = string.Empty;

    public string BankAddress { get; set; } = string.Empty;

    public decimal? Amount { get; set; }

    [RegularExpression("^[A-Za-z]{3}$", ErrorMessage = "Currency must be a three-letter code.")]
    public string Currency { get; set; } = "EUR";

    public string Reference { get; set; } = string.Empty;

    public string RemittanceInformation { get; set; } = string.Empty;

    public string RecipientAddress { get; set; } = string.Empty;

    public string PaymentPurpose { get; set; } = string.Empty;

    public WireQrFormat Format { get; set; } = WireQrFormat.Auto;

    [Range(4, 50, ErrorMessage = "QR density must be between 4 and 50 pixels per module.")]
    public int PixelsPerModule { get; set; } = 15;

    [RegularExpression("^[LMQH]$", ErrorMessage = "Choose a valid QR error-correction level.")]
    public string ErrorCorrectionLevel { get; set; } = "M";

    public bool ShowFullBankDetails { get; set; }
}
