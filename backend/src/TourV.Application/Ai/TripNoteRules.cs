using System.Text.RegularExpressions;
using TourV.Domain.Common;

namespace TourV.Application.Ai;

/// <summary>
/// AI02 note preferences used as hard filters (chốt 13/12/2026): "không ăn hải sản", "tránh bảo tàng", "kiêng cay" remove
/// the places whose name holds those words (and the kind of place, for "không uống cà phê") before the candidates are
/// chosen. Places the note names explicitly are kept. Pure, unit tested.
/// </summary>
public static partial class TripAvoid
{
    /// <summary>What the user does not want, in search form (no diacritics): "hai san", "bao tang". At most 5 phrases.</summary>
    public static IReadOnlyList<string> Phrases(string? note)
    {
        if (string.IsNullOrWhiteSpace(note)) return [];
        var result = new List<string>();
        foreach (Match m in AvoidRegex().Matches(note))
            foreach (var part in SplitRegex().Split(m.Groups["what"].Value))
            {
                var words = TextNormalizer.ForSearch(part).Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .SkipWhile(w => Fillers.Contains(w)).Take(4).ToList();
                while (words.Count > 0 && Fillers.Contains(words[^1])) words.RemoveAt(words.Count - 1);
                var phrase = string.Join(' ', words);
                if (phrase.Length >= 3 && !Generic.Contains(phrase) && !result.Contains(phrase)) result.Add(phrase);
            }
        return result.Take(5).ToList();
    }

    /// <summary>True when a place name (search form) holds one of the phrases as whole words.</summary>
    public static bool Excludes(string searchName, IEnumerable<string> phrases)
    {
        var padded = " " + searchName + " ";
        return phrases.Any(p => padded.Contains(" " + p + " ", StringComparison.Ordinal));
    }

    /// <summary>Kinds of place the note rules out ("không uống cà phê" → cafe).</summary>
    public static IReadOnlySet<string> Categories(IEnumerable<string> phrases) =>
        phrases.SelectMany(p => ChatContextDetector.DetectCategories(p)).ToHashSet();

    // "không ăn hải sản", "không thích bảo tàng", "tránh chỗ đông", "kiêng cay", "trừ chợ", "bỏ qua bảo tàng", "không muốn đi chùa"
    [GeneratedRegex(@"(?:không|ko|k|chẳng|chả)\s+(?:muốn\s+|thích\s+|cần\s+)?(?:ăn|uống|đi|ghé|vào|thích|muốn)\s+(?<what>[^.,;!?\n]+)|(?:tránh|kiêng|trừ|bỏ qua|né)\s+(?<what>[^.,;!?\n]+)",
        RegexOptions.IgnoreCase)]
    private static partial Regex AvoidRegex();

    [GeneratedRegex(@"\s+(?:và|hoặc|hay|với|cũng như)\s+|/", RegexOptions.IgnoreCase)]
    private static partial Regex SplitRegex();

    private static readonly HashSet<string> Fillers = ["cac", "nhung", "do", "mon", "noi", "quan", "nhieu", "qua", "lam", "nhe", "a", "nha", "ngay", "nao"];

    /// <summary>Objects too vague to filter by ("không đi xa", "không đi sớm", "tránh đông").</summary>
    private static readonly HashSet<string> Generic =
        ["xa", "som", "muon", "dong", "nhieu", "lau", "dau", "duoc", "nong", "mua", "toi", "dem", "ngay", "lai", "bo", "di bo", "het", "ca"];
}

/// <summary>
/// AI02 summary after the backend changed the model's plan (chốt 13/12/2026): when the final days differ from what the model
/// picked (places added by Fill, moved by the map, trimmed by the mix), the model's summary may name places that are gone,
/// so a short summary is rebuilt from the final days. Pure, unit tested.
/// </summary>
public static class TripSummary
{
    /// <summary>True when the final (code, day) pairs are not exactly the model's.</summary>
    public static bool Changed(IEnumerable<(string Code, int Day)> model, IEnumerable<(string Code, int Day)> final) =>
        !model.Select(x => (x.Code.ToLowerInvariant(), x.Day)).ToHashSet().SetEquals(final.Select(x => (x.Code.ToLowerInvariant(), x.Day)));

    /// <summary>"Lịch trình 2 ngày ở Huế. Ngày 1: Hoàng thành, Chùa Thiên Mụ, …. Ngày 2: …."</summary>
    public static string Build(string province, IReadOnlyList<IReadOnlyList<string>> dayNames)
    {
        var parts = dayNames.Select((names, i) => names.Count == 0 ? null : $"Ngày {i + 1}: {string.Join(", ", names)}.").Where(p => p is not null);
        return $"Lịch trình {dayNames.Count} ngày ở {province}. {string.Join(' ', parts)}".Trim();
    }
}

/// <summary>When the trip is, for the AI02 prompt (chốt 13/12/2026): dates, months and the seasons of the province then.</summary>
public static class TripWhen
{
    /// <summary>Months covered by the trip, in order, without repeats.</summary>
    public static IReadOnlyList<int> Months(DateOnly start, int days) =>
        Enumerable.Range(0, Math.Max(1, days)).Select(d => start.AddDays(d).Month).Distinct().ToList();

    /// <summary>"20/12/2026 – 22/12/2026 (tháng 12)".</summary>
    public static string Dates(DateOnly start, int days)
    {
        var end = start.AddDays(Math.Max(1, days) - 1);
        var months = string.Join(", ", Months(start, days));
        return days <= 1 ? $"{start:dd/MM/yyyy} (tháng {months})" : $"{start:dd/MM/yyyy} – {end:dd/MM/yyyy} (tháng {months})";
    }
}
