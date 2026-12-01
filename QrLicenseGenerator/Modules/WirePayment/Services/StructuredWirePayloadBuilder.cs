using System.Globalization;
using System.Text;
using QrLicenseGenerator.Modules.WirePayment.Models;

namespace QrLicenseGenerator.Modules.WirePayment.Services;

public sealed class StructuredWirePayloadBuilder
{
    public WirePayloadBuildResult Build(WirePaymentRequest request)
    {
        var lines = new List<string> { "WIRE PAYMENT" };
        Add(lines, "Beneficiary", request.BeneficiaryName);
        Add(lines, "Recipient Address", request.RecipientAddress);
        Add(lines, "IBAN", IbanValidator.Normalize(request.Iban));
        Add(lines, "BIC/SWIFT", NormalizeCode(request.Bic));
        Add(lines, "Bank", request.BankName);
        Add(lines, "Bank Address", request.BankAddress);

        if (request.Amount is not null)
        {
            lines.Add(
                $"Amount: {request.Amount.Value.ToString("0.00", CultureInfo.InvariantCulture)} " +
                request.Currency.Trim().ToUpperInvariant());
        }

        Add(lines, "Reference", request.Reference);
        Add(lines, "Remittance", request.RemittanceInformation);
        Add(lines, "Purpose", request.PaymentPurpose);

        return new WirePayloadBuildResult
        {
            PayloadType = "Structured text",
            Payload = string.Join('\n', lines)
        };
    }

    internal static string CleanLine(string? value) =>
        string.Join(
            ' ',
            (value ?? string.Empty)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string NormalizeCode(string? value) =>
        string.Concat((value ?? string.Empty).Where(character => !char.IsWhiteSpace(character)))
            .ToUpperInvariant();

    private static void Add(ICollection<string> lines, string label, string? value)
    {
        var clean = CleanLine(value);
        if (!string.IsNullOrEmpty(clean))
        {
            lines.Add($"{label}: {clean}");
        }
    }
}
