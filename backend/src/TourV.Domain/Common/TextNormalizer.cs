using System.Globalization;
using System.Text;

namespace TourV.Domain.Common;

/// <summary>
/// Search key for Vietnamese text: lower case, no diacritics, "đ" -> "d", single spaces.
/// "Chợ Bến Thành" and "cho ben thanh" both become "cho ben thanh".
/// </summary>
public static class TextNormalizer
{
    public static string ForSearch(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        var lastWasSpace = false;
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            var c = ch == 'đ' ? 'd' : ch;
            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace) sb.Append(' ');
                lastWasSpace = true;
                continue;
            }
            sb.Append(c);
            lastWasSpace = false;
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
