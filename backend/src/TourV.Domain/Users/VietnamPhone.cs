namespace TourV.Domain.Users;

/// <summary>
/// Account phone number (optional, private; decided 2026-12-04). Only Vietnamese mobile numbers: 10 digits starting with
/// 03, 05, 07, 08 or 09, typed as 0xxxxxxxxx, +84xxxxxxxxx or 84xxxxxxxxx, spaces, dots and dashes allowed.
/// Stored as 0xxxxxxxxx. The number is not verified (no SMS code, no VNeID check) and not unique: the user changes it
/// in "Sửa hồ sơ" whenever they stop using it.
/// </summary>
public static class VietnamPhone
{
    /// <summary>Canonical 0xxxxxxxxx, or null when the input is empty or not a Vietnamese mobile number.</summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var s = input.Trim();
        if (s.Any(c => !(char.IsAsciiDigit(c) || c is ' ' or '.' or '-' or '+'))) return null;
        if (s.LastIndexOf('+') > 0) return null; // "+" only in front

        var digits = new string(s.Where(char.IsAsciiDigit).ToArray());
        if (s.StartsWith('+'))
        {
            if (!digits.StartsWith("84")) return null;
            digits = "0" + digits[2..];
        }
        else if (digits.Length == 11 && digits.StartsWith("84"))
        {
            digits = "0" + digits[2..];
        }

        return digits.Length == 10 && digits[0] == '0' && digits[1] is '3' or '5' or '7' or '8' or '9' ? digits : null;
    }

    /// <summary>Empty means "no number" and is allowed; anything typed must be a valid mobile number.</summary>
    public static bool IsEmptyOrValid(string? input) => string.IsNullOrWhiteSpace(input) || Normalize(input) is not null;
}
