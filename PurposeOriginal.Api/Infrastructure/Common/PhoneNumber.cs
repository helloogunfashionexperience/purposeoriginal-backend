namespace PurposeOriginal.Api.Infrastructure.Common;

/// <summary>
/// Normalises phone numbers to E.164 (+2348031234567) so "0803 123 4567" and "+234 803 123 4567" are the same number.
/// Numbers starting with + or 00 are accepted for any country; other numbers are read as Nigerian (P1 forms are NG only).
/// </summary>
public static class PhoneNumber
{
    public static bool TryNormalize(string? input, out string e164)
    {
        e164 = "";
        if (string.IsNullOrWhiteSpace(input)) return false;

        var raw = input.Trim();
        var international = raw.StartsWith('+');
        var digits = new string(raw.Where(char.IsAsciiDigit).ToArray());

        // Anything other than digits and common separators means it isn't a phone number.
        if (raw.Any(c => !char.IsAsciiDigit(c) && c is not (' ' or '-' or '(' or ')' or '.' or '+'))) return false;
        if (raw.LastIndexOf('+') > 0) return false;

        if (!international && digits.StartsWith("00"))
        {
            international = true;
            digits = digits[2..];
        }

        if (!international)
        {
            // Nigerian local forms: 08031234567, 8031234567, 2348031234567.
            if (digits.Length == 11 && digits[0] == '0') digits = "234" + digits[1..];
            else if (digits.Length == 10 && digits[0] is '7' or '8' or '9') digits = "234" + digits;
            else if (!(digits.Length == 13 && digits.StartsWith("234"))) return false;
        }

        if (digits.StartsWith("234"))
        {
            // Nigeria: 234 + 10-digit national number; mobiles start with 7, 8 or 9. A trunk 0 after +234 is dropped.
            var national = digits[3..];
            if (national.Length == 11 && national[0] == '0') national = national[1..];
            if (national.Length != 10 || national[0] is not ('7' or '8' or '9')) return false;
            digits = "234" + national;
        }

        // E.164: at most 15 digits, no leading zero in the country code.
        if (digits.Length is < 8 or > 15 || digits[0] == '0') return false;

        e164 = "+" + digits;
        return true;
    }
}
