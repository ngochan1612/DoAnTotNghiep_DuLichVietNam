using System.Text.RegularExpressions;
using TourV.Domain.Common;

namespace TourV.Application.Ai;

/// <summary>A place of the province that the trip note names, with the day the user asked for (null = any day).</summary>
public sealed record NotePlaceDto(Guid PlaceId, string Name, int? Day);

/// <summary>A place name the note may contain: the official name and other names, in search form (see TextNormalizer).</summary>
public sealed record NoteCandidate(Guid Id, string Name, IReadOnlyList<string> SearchNames, int RatingCount);

/// <summary>
/// AI02 "Ghi chú" (chốt 04/12/2026): free text such as "Ngày 1 đi Chợ Bến Thành, ngày 2 đi Địa đạo Củ Chi".
/// The note goes to the LLM without e-mails or phone numbers; the places it names are found in TourV and pinned to their
/// day by the backend, so a small model cannot forget them. Pure, unit tested.
/// </summary>
public static partial class TripNote
{
    public const int MaxLength = 300;
    public const int MaxPins = 5;
    /// <summary>Shorter names ("chua", "ho") are too vague to be read as a place.</summary>
    public const int MinNameLength = 5;
    public const string Hidden = "[đã ẩn]";

    [GeneratedRegex(@"[\w.+-]+@[\w-]+(\.[\w-]+)+")]
    private static partial Regex Email();

    /// <summary>Nine digits or more, with optional spaces, dots or dashes: phone, ID or account numbers.</summary>
    [GeneratedRegex(@"(?<!\d)\+?\d(?:[\s.-]?\d){8,}(?!\d)")]
    private static partial Regex LongNumber();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    /// <summary>Removes e-mails and phone/account numbers (9+ digits) while keeping line breaks.</summary>
    public static string? RedactPii(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var cleaned = Email().Replace(text, Hidden);
        cleaned = LongNumber().Replace(cleaned, Hidden);
        cleaned = cleaned.Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    /// <summary>The note as sent to the LLM: one line, without e-mails or phone numbers (no personal data).</summary>
    public static string? Clean(string? note)
    {
        var text = RedactPii(note);
        if (text is null) return null;
        text = Spaces().Replace(text, " ").Trim();
        if (text.Length > MaxLength) text = text[..MaxLength];
        return text.Length == 0 ? null : text;
    }

    // Day markers, on the search form of the note (lower case, no diacritics).
    [GeneratedRegex(@"\b(?:ngay|day)\s*(?:thu\s*)?(\d{1,2})\b(?!/)")]
    private static partial Regex DayNumber();

    [GeneratedRegex(@"\bngay\s+dau(?:\s+tien)?\b")]
    private static partial Regex FirstDay();

    [GeneratedRegex(@"\bngay\s+cuoi(?:\s+cung)?\b")]
    private static partial Regex LastDay();

    /// <summary>"11/12" or "11/12/2026" (the year is not needed: a trip is at most 7 days).</summary>
    [GeneratedRegex(@"(?<![\d/])(\d{1,2})/(\d{1,2})(?!\d)")]
    private static partial Regex DayMonth();

    [GeneratedRegex(@"[.;!?\n]")]
    private static partial Regex SentenceEnd();

    /// <summary>
    /// Places named in the note, in the order they appear, at most <see cref="MaxPins"/>. A place takes the day of the
    /// nearest "ngày N" / "ngày đầu" / "ngày cuối" / "dd/mm" before it in the same sentence, else the first one after it.
    /// </summary>
    public static IReadOnlyList<NotePlaceDto> FindPlaces(string? note, IEnumerable<NoteCandidate> candidates, DateOnly start, int days)
    {
        // Normalise line by line so '\n' survives for SentenceEnd() (TextNormalizer.ForSearch collapses all whitespace to spaces).
        var text = string.IsNullOrWhiteSpace(note)
            ? string.Empty
            : string.Join('\n', note.ReplaceLineEndings("\n").Split('\n').Select(TextNormalizer.ForSearch));
        if (text.Length == 0) return [];

        // Every occurrence of every name, longest first so "cho ben thanh" wins over "ben thanh" at the same spot.
        var hits = new List<(int Start, int End, NoteCandidate Place)>();
        foreach (var c in candidates)
            foreach (var name in c.SearchNames.Where(n => n.Length >= MinNameLength).Distinct())
                for (var i = text.IndexOf(name, StringComparison.Ordinal); i >= 0; i = text.IndexOf(name, i + 1, StringComparison.Ordinal))
                    if (IsWordAt(text, i, name.Length)) hits.Add((i, i + name.Length, c));

        var chosen = new List<(int Start, int End, NoteCandidate Place)>();
        foreach (var h in hits.OrderByDescending(h => h.End - h.Start).ThenByDescending(h => h.Place.RatingCount))
            if (!chosen.Any(c => h.Start < c.End && c.Start < h.End) && chosen.All(c => c.Place.Id != h.Place.Id))
                chosen.Add(h);

        var markers = DayMarkers(text, start, days);
        var ends = SentenceEnd().Matches(text).Select(m => m.Index).ToList();
        int Sentence(int position) => ends.Count(e => e < position);

        return chosen.OrderBy(h => h.Start).Take(MaxPins).Select(h =>
        {
            var same = markers.Where(m => Sentence(m.Position) == Sentence(h.Start)).ToList();
            var day = same.Where(m => m.Position < h.Start).Select(m => (int?)m.Day).LastOrDefault()
                      ?? same.Where(m => m.Position >= h.End).Select(m => (int?)m.Day).FirstOrDefault();
            return new NotePlaceDto(h.Place.Id, h.Place.Name, day);
        }).ToList();
    }

    /// <summary>Day markers in the note with their position; days outside the trip are ignored.</summary>
    public static IReadOnlyList<(int Position, int Day)> DayMarkers(string searchText, DateOnly start, int days)
    {
        var found = new List<(int Position, int Day)>();
        foreach (Match m in DayNumber().Matches(searchText)) found.Add((m.Index, int.Parse(m.Groups[1].Value)));
        foreach (Match m in FirstDay().Matches(searchText)) found.Add((m.Index, 1));
        foreach (Match m in LastDay().Matches(searchText)) found.Add((m.Index, days));
        foreach (Match m in DayMonth().Matches(searchText))
        {
            var day = int.Parse(m.Groups[1].Value);
            var month = int.Parse(m.Groups[2].Value);
            if (month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(start.Year, month)) continue;
            var year = month < start.Month ? start.Year + 1 : start.Year; // a trip over the new year
            if (day > DateTime.DaysInMonth(year, month)) continue;
            found.Add((m.Index, new DateOnly(year, month, day).DayNumber - start.DayNumber + 1));
        }
        return found.Where(f => f.Day >= 1 && f.Day <= days).OrderBy(f => f.Position).ToList();
    }

    private static bool IsWordAt(string text, int index, int length) =>
        (index == 0 || !char.IsLetterOrDigit(text[index - 1]))
        && (index + length == text.Length || !char.IsLetterOrDigit(text[index + length]));
}
