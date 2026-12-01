using System.Text;

namespace QrLicenseGenerator.Modules.WirePayment.Services;

public sealed class IbanValidator
{
    private static readonly IReadOnlyDictionary<string, int> CountryLengths =
        new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["AD"] = 24, ["AL"] = 28, ["AT"] = 20, ["AZ"] = 28,
            ["BA"] = 20, ["BE"] = 16, ["BG"] = 22, ["CH"] = 21,
            ["CY"] = 28, ["CZ"] = 24, ["DE"] = 22, ["DK"] = 18,
            ["EE"] = 20, ["ES"] = 24, ["FI"] = 18, ["FR"] = 27,
            ["GB"] = 22, ["GE"] = 22, ["GI"] = 23, ["GR"] = 27,
            ["HR"] = 21, ["HU"] = 28, ["IE"] = 22, ["IL"] = 23,
            ["IS"] = 26, ["IT"] = 27, ["LI"] = 21, ["LT"] = 20,
            ["LU"] = 20, ["LV"] = 21, ["MC"] = 27, ["MD"] = 24,
            ["ME"] = 22, ["MK"] = 19, ["MT"] = 31, ["NL"] = 18,
            ["NO"] = 15, ["PL"] = 28, ["PT"] = 25, ["RO"] = 24,
            ["RS"] = 22, ["SE"] = 24, ["SI"] = 19, ["SK"] = 24,
            ["SM"] = 27, ["TR"] = 26, ["UA"] = 29, ["VA"] = 22,
            ["XK"] = 20
        };

    public bool IsValid(string? iban, out string error)
    {
        var normalized = Normalize(iban);
        if (normalized.Length is < 15 or > 34)
        {
            error = "The supplied IBAN has an invalid length.";
            return false;
        }

        if (!char.IsLetter(normalized[0]) || !char.IsLetter(normalized[1]) ||
            !char.IsDigit(normalized[2]) || !char.IsDigit(normalized[3]) ||
            normalized.Any(character => !char.IsAsciiLetterOrDigit(character)))
        {
            error = "The supplied IBAN has an invalid format.";
            return false;
        }

        var country = normalized[..2];
        if (CountryLengths.TryGetValue(country, out var requiredLength) &&
            normalized.Length != requiredLength)
        {
            error = $"The supplied IBAN must contain {requiredLength} characters for country {country}.";
            return false;
        }

        var remainder = 0;
        foreach (var character in normalized[4..].Concat(normalized[..4]))
        {
            if (char.IsDigit(character))
            {
                remainder = ((remainder * 10) + (character - '0')) % 97;
            }
            else
            {
                remainder = ((remainder * 100) + (character - 'A' + 10)) % 97;
            }
        }

        if (remainder != 1)
        {
            error = "The supplied IBAN is invalid.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public static string Normalize(string? iban) =>
        string.Concat((iban ?? string.Empty).Where(character => !char.IsWhiteSpace(character)))
            .ToUpperInvariant();

    public static string Mask(string? iban)
    {
        var normalized = Normalize(iban);
        if (normalized.Length <= 8)
        {
            return string.IsNullOrEmpty(normalized) ? string.Empty : "****";
        }

        return $"{normalized[..4]}{new string('*', normalized.Length - 8)}{normalized[^4..]}";
    }

    public static string FormatForDisplay(string? iban, bool showFullDetails)
    {
        var normalized = Normalize(iban);
        if (!showFullDetails && normalized.Length > 8)
        {
            var maskedMiddle = GroupCharacters(new string('*', normalized.Length - 8));
            return $"{normalized[..4]} {maskedMiddle} {normalized[^4..]}";
        }

        var value = showFullDetails ? normalized : Mask(normalized);
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return GroupCharacters(value);
    }

    private static string GroupCharacters(string value)
    {
        var result = new StringBuilder(value.Length + (value.Length / 4));
        for (var index = 0; index < value.Length; index++)
        {
            if (index > 0 && index % 4 == 0)
            {
                result.Append(' ');
            }

            result.Append(value[index]);
        }

        return result.ToString();
    }
}
