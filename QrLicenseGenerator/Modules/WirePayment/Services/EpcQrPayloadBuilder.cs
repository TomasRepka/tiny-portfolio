using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using QrLicenseGenerator.Modules.WirePayment.Models;

namespace QrLicenseGenerator.Modules.WirePayment.Services;

public sealed partial class EpcQrPayloadBuilder(IbanValidator ibanValidator)
{
    private const int MaximumPayloadBytes = 331;

    public WirePayloadBuildResult Build(WirePaymentRequest request)
    {
        var errors = ValidateCompatibility(request);
        if (errors.Count > 0)
        {
            return WirePayloadBuildResult.Failure(errors);
        }

        var beneficiary = StructuredWirePayloadBuilder.CleanLine(request.BeneficiaryName);
        var iban = IbanValidator.Normalize(request.Iban);
        var bic = NormalizeCode(request.Bic);
        var purpose = NormalizeCode(request.PaymentPurpose);
        var reference = StructuredWirePayloadBuilder.CleanLine(request.Reference);
        var remittance = StructuredWirePayloadBuilder.CleanLine(request.RemittanceInformation);
        var structuredReference = string.Empty;
        var unstructuredRemittance = string.Empty;

        if (IsValidCreditorReference(reference))
        {
            structuredReference = NormalizeCode(reference);
        }
        else
        {
            unstructuredRemittance = CombineUnstructured(reference, remittance);
        }

        var fields = new List<string>
        {
            "BCD",
            "002",
            "1",
            "SCT",
            bic,
            beneficiary,
            iban,
            FormatAmount(request.Amount),
            purpose,
            structuredReference,
            unstructuredRemittance,
            string.Empty
        };

        while (fields.Count > 0 && string.IsNullOrEmpty(fields[^1]))
        {
            fields.RemoveAt(fields.Count - 1);
        }

        var payload = string.Join('\n', fields);
        if (Encoding.UTF8.GetByteCount(payload) > MaximumPayloadBytes)
        {
            return WirePayloadBuildResult.Failure(
                ["The EPC payment data exceeds the 331-byte EPC QR payload limit."]);
        }

        return new WirePayloadBuildResult
        {
            PayloadType = "EPC / SEPA",
            Payload = payload
        };
    }

    public IReadOnlyList<string> ValidateCompatibility(WirePaymentRequest request)
    {
        var errors = new List<string>();
        var currency = request.Currency.Trim().ToUpperInvariant();
        var beneficiary = StructuredWirePayloadBuilder.CleanLine(request.BeneficiaryName);
        var reference = StructuredWirePayloadBuilder.CleanLine(request.Reference);
        var remittance = StructuredWirePayloadBuilder.CleanLine(request.RemittanceInformation);
        var purpose = NormalizeCode(request.PaymentPurpose);

        if (currency != "EUR")
        {
            errors.Add(
                $"This payment cannot be encoded as an EPC SEPA QR because the currency is {currency}.");
        }

        if (string.IsNullOrWhiteSpace(beneficiary))
        {
            errors.Add("Beneficiary name is required for an EPC SEPA QR.");
        }
        else if (beneficiary.Length > 70)
        {
            errors.Add("Beneficiary name cannot exceed 70 characters in an EPC SEPA QR.");
        }

        if (string.IsNullOrWhiteSpace(request.Iban))
        {
            errors.Add("IBAN is required for an EPC SEPA QR.");
        }
        else if (!ibanValidator.IsValid(request.Iban, out var ibanError))
        {
            errors.Add(ibanError);
        }

        if (request.Amount is < 0.01m or > 999999999.99m)
        {
            errors.Add("EPC amount must be between 0.01 and 999999999.99 EUR.");
        }

        if (!string.IsNullOrEmpty(purpose) &&
            (purpose.Length > 4 || !AlphaNumeric().IsMatch(purpose)))
        {
            errors.Add("EPC purpose must be an alphanumeric code of no more than 4 characters.");
        }

        if (IsValidCreditorReference(reference) && !string.IsNullOrEmpty(remittance))
        {
            errors.Add(
                "EPC QR supports either a structured creditor reference or unstructured remittance text, not both.");
        }
        else
        {
            var unstructured = CombineUnstructured(reference, remittance);
            if (unstructured.Length > 140)
            {
                errors.Add("EPC unstructured remittance information cannot exceed 140 characters.");
            }
        }

        AddUnsupportedFieldError(errors, request.BankName, "bank name");
        AddUnsupportedFieldError(errors, request.BankAddress, "bank address");
        AddUnsupportedFieldError(errors, request.RecipientAddress, "recipient address");

        return errors;
    }

    private static string FormatAmount(decimal? amount) =>
        amount is null
            ? string.Empty
            : $"EUR{amount.Value.ToString("0.00", CultureInfo.InvariantCulture)}";

    private static string CombineUnstructured(string reference, string remittance)
    {
        if (string.IsNullOrEmpty(reference))
        {
            return remittance;
        }

        return string.IsNullOrEmpty(remittance)
            ? reference
            : $"Reference: {reference}; {remittance}";
    }

    private static bool IsValidCreditorReference(string? value)
    {
        var normalized = NormalizeCode(value);
        if (!CreditorReference().IsMatch(normalized))
        {
            return false;
        }

        var remainder = 0;
        foreach (var character in normalized[4..].Concat(normalized[..4]))
        {
            remainder = char.IsDigit(character)
                ? ((remainder * 10) + (character - '0')) % 97
                : ((remainder * 100) + (character - 'A' + 10)) % 97;
        }

        return remainder == 1;
    }

    private static string NormalizeCode(string? value) =>
        string.Concat((value ?? string.Empty).Where(character => !char.IsWhiteSpace(character)))
            .ToUpperInvariant();

    private static void AddUnsupportedFieldError(
        ICollection<string> errors,
        string? value,
        string fieldName)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"EPC QR cannot represent {fieldName}; use generic wire text instead.");
        }
    }

    [GeneratedRegex("^[A-Z0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex AlphaNumeric();

    [GeneratedRegex("^RF[0-9]{2}[A-Z0-9]{1,21}$", RegexOptions.CultureInvariant)]
    private static partial Regex CreditorReference();
}
