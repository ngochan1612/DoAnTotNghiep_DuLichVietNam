using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Places;
using TourV.Application.Recommendations;
using TourV.Domain.Ai;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Seasons;

namespace TourV.Application.Ai;

/// <summary>Role: "user" or "assistant". The conversation is kept on the phone; the app sends the last messages.</summary>
public sealed record ChatMessageDto(string Role, string Content);

/// <summary>CB01: the last messages (the last one from the user). ProvinceId: optional context chosen in the app.</summary>
public sealed record ChatRequest(IReadOnlyList<ChatMessageDto> Messages, int? ProvinceId = null);

public sealed record ChatPlaceDto(Guid Id, string Name, string CategoryName, string? ProvinceName, string? ThumbnailUrl);

/// <summary>The answer (place codes replaced by nothing: the place name is already in the text) and the places it mentions.</summary>
public sealed record ChatReplyDto(string Answer, IReadOnlyList<ChatPlaceDto> Places, string Model, int LatencyMs);

/// <summary>
/// CB01: the place a question is about. Name: shown to the user ("Lục Ngạn (Bắc Ninh)"); Label: the name typed ("Lục Ngạn").
/// Lat/Lng/RadiusKm: centre of a destination or former province, so the answer stays near it (null for a whole province).
/// </summary>
public sealed record ChatArea(int ProvinceId, string Name, string Label, double? Lat = null, double? Lng = null, double RadiusKm = 0, bool Former = false);

/// <summary>
/// CB01: what the user is asking about, read from the Vietnamese text (pure, unit tested).
/// Names are matched with diacritics first. Without diacritics many words collide ("hỏi an" / "Hội An", "chưa" / "chùa"),
/// so the plain form is only matched against the words the user typed without any diacritic ("di da lat").
/// </summary>
public static class ChatContextDetector
{
    private sealed record Term(string Accented, string Plain, bool Ambiguous);

    private static Term T(string text, bool ambiguous = false) => new(Words(text, true).Trim(), Words(text, false).Trim(), ambiguous);

    /// <summary>Other spellings of the current provinces (the whole province is meant).</summary>
    private static readonly (string Name, int Id)[] Spellings =
    [
        ("Sài Gòn", 79), ("TPHCM", 79), ("TP HCM", 79), ("HCM", 79), ("Thanh Hoá", 38), ("Thừa Thiên Huế", 46), ("Khánh Hoà", 56),
    ];

    /// <summary>Well-known districts, towns, islands and destinations -> current province, with their centre.</summary>
    private static readonly (string Name, int Id, double Lat, double Lng)[] Destinations =
    [
        ("Vũng Tàu", 79, 10.35, 107.08), ("Côn Đảo", 79, 8.68, 106.61), ("Cần Giờ", 79, 10.41, 106.95), ("Củ Chi", 79, 11.05, 106.50),
        ("Long Hải", 79, 10.39, 107.24), ("Hồ Tràm", 79, 10.48, 107.42),
        ("Ba Vì", 1, 21.07, 105.37),
        ("Đồng Văn", 8, 23.28, 105.36), ("Mèo Vạc", 8, 23.16, 105.41),
        ("Sa Pa", 15, 22.34, 103.84), ("Sapa", 15, 22.34, 103.84), ("Bắc Hà", 15, 22.54, 104.29), ("Mù Cang Chải", 15, 21.85, 104.09),
        ("Ba Bể", 19, 22.41, 105.62), ("Mẫu Sơn", 20, 21.85, 106.95), ("Bản Giốc", 4, 22.85, 106.72),
        ("Điện Biên Phủ", 11, 21.39, 103.02), ("Mộc Châu", 14, 20.85, 104.63), ("Tà Xùa", 14, 21.33, 104.47),
        ("Tam Đảo", 25, 21.46, 105.65), ("Mai Châu", 25, 20.66, 105.08),
        ("Lục Ngạn", 24, 21.37, 106.55),
        ("Hạ Long", 22, 20.95, 107.08), ("Yên Tử", 22, 21.16, 106.72), ("Vân Đồn", 22, 21.07, 107.42), ("Cô Tô", 22, 20.98, 107.77),
        ("Cát Bà", 31, 20.73, 107.05), ("Đồ Sơn", 31, 20.71, 106.79),
        ("Tràng An", 37, 20.25, 105.90), ("Tam Cốc", 37, 20.22, 105.93), ("Bái Đính", 37, 20.27, 105.86), ("Cúc Phương", 37, 20.32, 105.62),
        ("Sầm Sơn", 38, 19.74, 105.90), ("Pù Luông", 38, 20.43, 105.15), ("Cửa Lò", 40, 18.82, 105.72), ("Thiên Cầm", 42, 18.24, 106.11),
        ("Phong Nha", 44, 17.59, 106.28), ("Đồng Hới", 44, 17.47, 106.62),
        ("Lăng Cô", 46, 16.25, 108.07), ("Bạch Mã", 46, 16.19, 107.85),
        ("Hội An", 48, 15.88, 108.33), ("Mỹ Sơn", 48, 15.76, 108.12), ("Bà Nà", 48, 15.99, 107.99), ("Sơn Trà", 48, 16.12, 108.27),
        ("Lý Sơn", 51, 15.38, 109.12), ("Măng Đen", 51, 14.60, 108.28),
        ("Quy Nhơn", 52, 13.78, 109.22), ("Pleiku", 52, 13.98, 108.00),
        ("Nha Trang", 56, 12.24, 109.19), ("Cam Ranh", 56, 11.92, 109.16), ("Phan Rang", 56, 11.57, 108.99), ("Vĩnh Hy", 56, 11.72, 109.19),
        ("Tuy Hòa", 66, 13.09, 109.30), ("Buôn Ma Thuột", 66, 12.67, 108.04), ("Ghềnh Đá Đĩa", 66, 13.36, 109.29),
        ("Đà Lạt", 68, 11.94, 108.44), ("Dalat", 68, 11.94, 108.44), ("Bảo Lộc", 68, 11.55, 107.81), ("Mũi Né", 68, 10.93, 108.29),
        ("Phan Thiết", 68, 10.93, 108.10),
        ("Núi Bà Đen", 80, 11.37, 106.17), ("Mỹ Tho", 82, 10.36, 106.36), ("Cái Bè", 82, 10.34, 106.03),
        ("Phú Quốc", 91, 10.23, 103.96), ("Hà Tiên", 91, 10.38, 104.49), ("Châu Đốc", 91, 10.70, 105.12), ("Rạch Giá", 91, 10.01, 105.08),
        ("Nam Du", 91, 9.68, 104.35), ("Mũi Cà Mau", 96, 8.62, 104.72),
    ];

    private const double DestinationRadiusKm = 25;

    /// <summary>Specificity: a destination beats a former province, which beats a province named in full.</summary>
    private static readonly (Term Name, ChatArea Area, int Rank)[] Aliases =
    [
        .. Spellings.Select(a => (T(a.Name), new ChatArea(a.Id, "", ""), 0)),
        .. FormerProvinces.All.Select(a => (T(a.Name), new ChatArea(a.ProvinceId, a.Name, a.Name, a.Lat, a.Lng, FormerProvinces.RadiusKm, true), 1)),
        .. Destinations.Select(a => (T(a.Name), new ChatArea(a.Id, a.Name, a.Name, a.Lat, a.Lng, DestinationRadiusKm), 2)),
    ];

    /// <summary>Keyword -> category code. Ambiguous ones count only when typed with diacritics ("chùa", not "chua").</summary>
    private static readonly (Term Keyword, string Category)[] CategoryKeywords =
    [
        (T("cà phê"), "cafe"), (T("cafe"), "cafe"), (T("coffee"), "cafe"),
        (T("quán ăn"), "food"), (T("ăn gì"), "food"), (T("ăn uống"), "food"), (T("món ăn"), "food"), (T("món ngon"), "food"),
        (T("đồ ăn"), "food"), (T("nhà hàng"), "food"), (T("ẩm thực"), "food"), (T("đặc sản"), "food"), (T("ăn sáng"), "food"),
        (T("ăn trưa"), "food"), (T("ăn tối"), "food"), (T("quán ngon"), "food"),
        (T("khách sạn"), "lodging"), (T("homestay"), "lodging"), (T("resort"), "lodging"), (T("nhà nghỉ"), "lodging"),
        (T("lưu trú"), "lodging"), (T("chỗ ở"), "lodging"), (T("chỗ nghỉ"), "lodging"), (T("hostel"), "lodging"), (T("nghỉ đêm"), "lodging"),
        (T("bảo tàng"), "culture-history"), (T("lịch sử"), "culture-history"), (T("di tích"), "culture-history"),
        (T("văn hóa"), "culture-history"), (T("văn hoá"), "culture-history"), (T("nhà thờ"), "culture-history"),
        (T("cố đô"), "culture-history"), (T("chùa", true), "culture-history"), (T("đền", true), "culture-history"),
        (T("thiên nhiên"), "nature"), (T("thác", true), "nature"), (T("núi", true), "nature"), (T("leo núi"), "nature"),
        (T("biển", true), "nature"), (T("bãi biển"), "nature"), (T("rừng", true), "nature"), (T("cắm trại"), "nature"),
        (T("trekking"), "nature"), (T("hang động"), "nature"), (T("vườn quốc gia"), "nature"), (T("hồ", true), "nature"),
        (T("tham quan"), "sightseeing"), (T("check in"), "sightseeing"), (T("sống ảo"), "sightseeing"), (T("cảnh đẹp"), "sightseeing"),
    ];

    /// <summary>
    /// " đi đà lạt " (keepAccents) or " di da lat ": lower case, punctuation turned into spaces, padded so whole words match.
    /// </summary>
    private static string Words(string text, bool keepAccents)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormC)) sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        var words = sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return " " + (keepAccents ? string.Join(' ', words) : TextNormalizer.ForSearch(string.Join(' ', words))) + " ";
    }

    /// <summary>The words typed without any diacritic, in plain form; the others become "_" so they cannot be part of a match.</summary>
    private static string PlainWordsOnly(string text)
    {
        var words = Words(text, true).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return " " + string.Join(' ', words.Select(w => w.All(c => c < 128) ? w : "_")) + " ";
    }

    /// <summary>Search key of a question for place names (no diacritics, as Place.SearchName).</summary>
    public static string Key(string text) => Words(text, false);

    /// <summary>The province named in the text, or null.</summary>
    public static int? DetectProvince(string text, IEnumerable<(int Id, string Name)> provinces) => DetectArea(text, provinces)?.ProvinceId;

    /// <summary>
    /// The place the text is about: a well-known destination or district ("Lục Ngạn", "Mộc Châu"), a former province or a
    /// province; the most specific wins, then the longest name. Null when the text names none.
    /// </summary>
    public static ChatArea? DetectArea(string text, IEnumerable<(int Id, string Name)> provinces)
    {
        var names = provinces.ToDictionary(p => p.Id, p => p.Name);
        var terms = names.Select(p => (Name: T(p.Value.Replace("TP.", "", StringComparison.OrdinalIgnoreCase)), Area: new ChatArea(p.Key, p.Value, p.Value), Rank: 0))
            .Concat(Aliases.Where(a => names.ContainsKey(a.Area.ProvinceId)))
            .Select(t => (t.Name, Value: (t.Area, t.Rank)));
        var termList = terms.ToList();
        var best = Match(text, termList).OrderByDescending(m => m.Value.Rank).ThenByDescending(m => m.Length).Select(m => m.Value.Area).FirstOrDefault()
                   ?? NearMatch(text, termList).OrderByDescending(m => m.Value.Rank).ThenByDescending(m => m.Length).Select(m => m.Value.Area).FirstOrDefault();
        if (best is null) return null;
        var province = names[best.ProvinceId];
        if (best.Lat is null) return best with { Name = province, Label = province }; // the whole province
        return best with { Name = best.Former ? $"{best.Label} (nay thuộc {province})" : $"{best.Label} ({province})" };
    }

    /// <summary>
    /// Typo fallback (chốt 13/12/2026), used only when nothing matched exactly: a name of 2+ words where the first word is
    /// typed exactly and the rest differs by one letter ("Đà Lạc" → Đà Lạt, "Nha Trag" → Nha Trang). The first word must
    /// match so a question word cannot turn into a place ("hỏi an" is not Hội An).
    /// </summary>
    private static IEnumerable<(int Length, TValue Value)> NearMatch<TValue>(string text, IEnumerable<(Term Term, TValue Value)> terms)
    {
        var words = Words(text, true).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var (term, value) in terms)
        {
            var parts = term.Accented.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || term.Accented.Length < 5) continue;
            for (var i = 0; i + parts.Length <= words.Length; i++)
            {
                if (words[i] != parts[0]) continue;
                var typed = string.Join(' ', words.Skip(i).Take(parts.Length));
                if (typed != term.Accented && Distance(typed, term.Accented) <= 1) { yield return (term.Accented.Length, value); break; }
            }
        }
    }

    /// <summary>Levenshtein distance (small strings).</summary>
    internal static int Distance(string a, string b)
    {
        var prev = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var cur = new int[b.Length + 1];
            cur[0] = i;
            for (var j = 1; j <= b.Length; j++)
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            prev = cur;
        }
        return prev[b.Length];
    }

    /// <summary>Words that start a follow-up question ("còn quán cà phê thì sao?", "ở đó ăn gì?").</summary>
    private static readonly Term[] FollowUpTerms =
    [
        T("còn", true), T("thế còn"), T("vậy còn"), T("thì sao"), T("ở đó"), T("ở đấy"), T("chỗ đó"), T("gần đó"), T("nữa", true),
        T("thêm", true), T("tiếp", true), T("khác", true),
    ];

    /// <summary>
    /// CB01: the question continues the previous one, so it may keep its kind of place ("Hà Nội có quán cà phê nào?" →
    /// "còn Đà Lạt thì sao?"). A new question that names no kind starts afresh (chốt 13/12/2026).
    /// </summary>
    public static bool IsFollowUp(string text) => Match(text, FollowUpTerms.Select(t => (t, true))).Any();

    /// <summary>Question words and fillers that never name a dish or a need ("có gì", "bao nhiêu", "nên"…), in search form.</summary>
    private static readonly HashSet<string> QuestionWords =
    [
        "co", "gi", "nao", "dau", "khong", "nen", "di", "choi", "an", "uong", "o", "tai", "gan", "quan", "khu", "vuc", "dep", "ngon",
        "hay", "re", "bao", "nhieu", "tien", "het", "gia", "ve", "vao", "cua", "mo", "may", "gio", "minh", "toi", "ban", "cho", "voi",
        "va", "hoac", "la", "mot", "cac", "nhung", "the", "thi", "sao", "con", "nua", "them", "goi", "y", "tim", "muon", "can", "duoc",
        "nhat", "lam", "rat", "it", "nhe", "a", "oi", "nhi", "ha", "vay", "day", "do", "dang", "sap", "se", "da", "ngay", "toi", "sang",
        "trua", "chieu", "dem", "cuoi", "tuan", "thang", "nam", "lich", "trinh", "du", "chuyen", "ghe", "qua", "ve", "xem", "biet",
        "hoi", "giup", "ke", "nghe", "co", "nao", "view", "song", "ao", "check", "diem", "noi", "cho", "nguoi", "gia", "dinh",
        "tam", "ngam", "chup", "tham",
    ];

    /// <summary>
    /// CB01: the specific thing asked for after removing the area, the kind of place and question words, in search form
    /// ("Ăn bánh mì ở Sài Gòn hết bao nhiêu tiền?" → "banh mi"; "Đà Lạt có gì chơi?" → ""). Matched against place names
    /// so a dish or a need typed in the question comes first (chốt 13/12/2026).
    /// </summary>
    public static string Keywords(string text, IEnumerable<(int Id, string Name)> provinces)
    {
        var words = Leftover(text, provinces).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !QuestionWords.Contains(w) && !w.All(char.IsDigit)).ToList();
        var phrase = string.Join(' ', words);
        return phrase.Length >= 3 ? phrase : "";
    }

    /// <summary>
    /// DD01: the words of the text that name neither an area (province, other spelling, former province, destination) nor a
    /// category, in search form ("cà phê ở Đà Lạt" -> "o"; "phở Hà Nội" -> "pho"). Used to search "kind + place" queries.
    /// </summary>
    public static string Leftover(string text, IEnumerable<(int Id, string Name)> provinces)
    {
        var areaTerms = provinces.Select(p => T(p.Name.Replace("TP.", "", StringComparison.OrdinalIgnoreCase))).Concat(Aliases.Select(a => a.Name));
        var terms = areaTerms.Select(t => (t, 0)).Concat(CategoryKeywords.Select(k => (k.Keyword, 0))).ToList();
        var accented = Words(text, true);
        var plain = PlainWordsOnly(text);
        var left = Words(text, false);
        foreach (var (term, _) in terms.OrderByDescending(t => t.Item1.Plain.Length))
        {
            var hit = (term.Accented.Length > 0 && accented.Contains(" " + term.Accented + " ", StringComparison.Ordinal))
                      || (!term.Ambiguous && term.Plain.Length > 0 && plain.Contains(" " + term.Plain + " ", StringComparison.Ordinal));
            if (hit && term.Plain.Length > 0) left = left.Replace(" " + term.Plain + " ", " ", StringComparison.Ordinal);
        }
        // Small linking words carry no meaning on their own.
        var words = left.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w is not ("o" or "tai" or "gan" or "quan" or "khu" or "vuc")).ToList();
        return string.Join(' ', words);
    }

    /// <summary>Category codes the text asks about; empty when it does not say (then lodging is left out).</summary>
    public static IReadOnlySet<string> DetectCategories(string text) =>
        Match(text, CategoryKeywords.Select(k => (k.Keyword, k.Category))).Select(m => m.Value).ToHashSet();

    private static IEnumerable<(int Length, TValue Value)> Match<TValue>(string text, IEnumerable<(Term Term, TValue Value)> terms)
    {
        var accented = Words(text, true);
        var plain = PlainWordsOnly(text);
        foreach (var (term, value) in terms)
        {
            if (term.Accented.Length > 0 && accented.Contains(" " + term.Accented + " ", StringComparison.Ordinal))
                yield return (term.Accented.Length, value);
            else if (!term.Ambiguous && term.Plain.Length > 0 && plain.Contains(" " + term.Plain + " ", StringComparison.Ordinal))
                yield return (term.Plain.Length, value);
        }
    }

    private static readonly Term[] OpenDiscoveryTerms =
    [
        T("đi đâu"), T("nên đi"), T("gợi ý"), T("hiện tại"), T("bây giờ"),
        T("tháng này"), T("mùa này"), T("cuối tuần"), T("nghỉ dưỡng"), T("tránh nóng"),
    ];

    private static readonly Term[] CoolTerms =
    [
        T("mát", true), T("mát mẻ"), T("tránh nóng"), T("se lạnh"), T("cao nguyên"), T("săn mây"),
    ];

    private static readonly Term[] BeachTerms =
    [
        T("biển", true), T("bãi biển"), T("tắm biển"), T("đảo", true),
    ];

    /// <summary>CB01: nhận diện câu hỏi gợi ý mở theo mùa/khí hậu khi người dùng không nêu tên tỉnh cụ thể.</summary>
    public static (bool IsOpen, string? Theme) DetectOpenIntent(string text)
    {
        if (Match(text, CoolTerms.Select(t => (t, "cool"))).Any()) return (true, "cool");
        if (Match(text, BeachTerms.Select(t => (t, "beach"))).Any()) return (true, "beach");
        if (Match(text, OpenDiscoveryTerms.Select(t => (t, "season"))).Any()) return (true, "season");
        return (false, null);
    }
}

/// <summary>CB01: keeps only place codes that were sent to the model and collects them in order (pure, unit tested).</summary>
/// <summary>CB01: which suggested places have a name a traveller can use (pure, unit tested).</summary>
public static class ChatPlaceFilter
{
    /// <summary>
    /// False for names that tell nothing without a review or a photo: one bare word ("Thanh", "Enjoy", "Lyn"), a name in
    /// lower case ("bình thường"), or just the name of the area ("Da Lat"). Reviewed or photographed places always pass.
    /// </summary>
    public static bool IsClearName(string name, int ratingCount, bool hasPhoto, IEnumerable<string> areaNames)
    {
        if (ratingCount > 0 || hasPhoto) return true;
        var trimmed = name.Trim();
        if (trimmed.Length == 0 || char.IsLower(trimmed[0])) return false;
        var key = ChatContextDetector.Key(trimmed).Trim();
        if (!key.Contains(' ')) return false;
        return !areaNames.Any(a => a.Length > 0 && ChatContextDetector.Key(a.Replace("TP.", "", StringComparison.OrdinalIgnoreCase)).Trim() == key);
    }
}

public static partial class ChatAnswerFormatter
{
    public sealed record Formatted(string Text, IReadOnlyList<Guid> PlaceIds, int Removed);

    [GeneratedRegex(@"\s*[\[\(]\s*(p\d{1,3})\s*[\]\)]", RegexOptions.IgnoreCase)]
    private static partial Regex CodeRegex();

    [GeneratedRegex(@"[ \t]+([,.;:!?])")]
    private static partial Regex SpaceBeforePunctuation();

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex DoubleSpaces();

    [GeneratedRegex(@"(?<!\b(?:TP|Q|P)|\b\d{1,2})(?<=[.!?])[ \t]+", RegexOptions.IgnoreCase)]
    private static partial Regex SentenceSplit();

    /// <param name="answer">The model's answer.</param>
    /// <param name="codes">Codes sent to the model ("p1" -> place).</param>
    /// <param name="names">Names of the places sent: a place named without its code (small models forget it) is still listed.</param>
    public static Formatted Format(string answer, IReadOnlyDictionary<string, Guid> codes, IReadOnlyDictionary<Guid, string>? names = null)
    {
        var ids = new List<Guid>();
        var removed = 0;
        var keptLines = new List<string>();
        foreach (var rawLine in answer.ReplaceLineEndings("\n").Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(rawLine))
            {
                if (keptLines.Count > 0 && keptLines[^1].Length > 0) keptLines.Add("");
                continue;
            }
            var keptSentences = new List<string>();
            foreach (var sentence in SentenceSplit().Split(rawLine.Trim()))
            {
                var matches = CodeRegex().Matches(sentence);
                var validCount = 0;
                var invalidCount = 0;
                foreach (Match m in matches)
                {
                    if (codes.ContainsKey(m.Groups[1].Value.ToLowerInvariant())) validCount++;
                    else invalidCount++;
                }
                // Drop sentences that cite only hallucinated codes so invented place names do not reach the user.
                if (invalidCount > 0 && validCount == 0)
                {
                    removed += invalidCount;
                    continue;
                }
                var cleaned = CodeRegex().Replace(sentence, m =>
                {
                    if (codes.TryGetValue(m.Groups[1].Value.ToLowerInvariant(), out var id))
                    {
                        if (!ids.Contains(id)) ids.Add(id);
                    }
                    else removed++;
                    return "";
                });
                cleaned = DoubleSpaces().Replace(SpaceBeforePunctuation().Replace(cleaned, "$1"), " ").Trim();
                if (cleaned.Length > 0) keptSentences.Add(cleaned);
            }
            if (keptSentences.Count > 0) keptLines.Add(string.Join(' ', keptSentences));
        }
        while (keptLines.Count > 0 && keptLines[^1].Length == 0) keptLines.RemoveAt(keptLines.Count - 1);
        var text = string.Join('\n', keptLines);
        if (names is not null)
            ids.AddRange(names
                .Where(n => !ids.Contains(n.Key) && n.Value.Length >= 4)
                .Select(n => (n.Key, Pos: FindWholeName(text, n.Value)))
                .Where(x => x.Pos >= 0)
                .OrderBy(x => x.Pos)
                .Select(x => x.Key));
        return new Formatted(text, ids, removed);
    }

    private static int FindWholeName(string text, string name)
    {
        for (var i = text.IndexOf(name, StringComparison.OrdinalIgnoreCase); i >= 0; i = text.IndexOf(name, i + 1, StringComparison.OrdinalIgnoreCase))
        {
            var beforeOk = i == 0 || !char.IsLetterOrDigit(text[i - 1]);
            var afterOk = i + name.Length == text.Length || !char.IsLetterOrDigit(text[i + name.Length]);
            if (beforeOk && afterOk) return i;
        }
        return -1;
    }

    /// <summary>
    /// The answer opens by declining the question (out of scope: abroad, personal data, not travel): no place cards then,
    /// even if the model goes on to suggest some (chốt 13/12/2026). Only the first sentence counts, so "không chỉ đường…
    /// Tuy nhiên, bạn có thể ghé…" and "chưa có dữ liệu chi tiết…" answers keep their places.
    /// </summary>
    public static bool IsRefusal(string answer)
    {
        var first = SentenceSplit().Split(answer.Trim()).FirstOrDefault() ?? "";
        var key = " " + ChatContextDetector.Key(first) + " ";
        // "không hỗ trợ chỉ đường… Tuy nhiên, bạn có thể ghé…" declines only the directions, the places stay.
        if (key.Contains(" chi duong ", StringComparison.Ordinal) || key.Contains(" duong di ", StringComparison.Ordinal)) return false;
        return RefusalTerms.Any(t => key.Contains(" " + t + " ", StringComparison.Ordinal));
    }

    private static readonly string[] RefusalTerms =
    [
        "chi ho tro", "khong ho tro", "khong the ho tro", "ngoai pham vi", "chuyen ve viet nam", "chi ve viet nam", "nuoc ngoai", "khong the giup", "chi tu van", "chi co the tu van",
        "khong cung cap thong tin ve nuoc ngoai", "khong cung cap thong tin ca nhan", "khong cung cap so dien thoai",
    ];

    /// <summary>The model answered with JSON or code instead of plain text (seen with small models).</summary>
    public static bool LooksLikeData(string answer)
    {
        var t = answer.TrimStart('`', ' ', '\n', '\r', '\t');
        return t.StartsWith('{') || t.StartsWith('[') || t.StartsWith("json", StringComparison.OrdinalIgnoreCase) || answer.Contains("\":", StringComparison.Ordinal);
    }
}

public interface ITravelChatService
{
    Task<ChatReplyDto> ReplyAsync(Guid userId, ChatRequest request, CancellationToken ct);
}

/// <summary>
/// CB01 travel chatbot (Llama through the backend). Simple RAG: the places named in the question and the best places of
/// the province asked about (AI01 ranking, filtered by the kind of place asked for) are sent with their rating, opening
/// hours and community reference price. The model must cite places by code; unknown codes are dropped. Only the
/// conversation text goes to the model, never the user's name, e-mail or phone.
/// </summary>
public sealed class TravelChatService(
    IAppDbContext db,
    ILlmClient llm,
    IPromptStore prompts,
    IRecommendationService recommendations,
    IGlobalRatingProvider ratings,
    TimeProvider clock,
    ILogger<TravelChatService> logger) : ITravelChatService
{
    public const int MaxMessages = 10;
    public const int MaxMessageLength = 1000;
    public const int MaxCandidates = 15;
    /// <summary>How far "nearby" places are looked for when TourV has no data on the area asked about.</summary>
    public const double NearbyMaxKm = 150;
    public const int NearbyCount = 3;

    private sealed record Row(Guid Id, string Name, string Category, string CategoryCode, string? Province, int RatingCount, double RatingAverage,
        string? Hours, string? Thumb, double Lat, double Lng, bool HasPhoto = false, PlaceCoverKind Cover = PlaceCoverKind.None,
        bool HasDescription = false, bool HasHoursJson = false);

    private static double Quality(Row r, IEnumerable<string> areaNames) =>
        PlaceQuality.Score(r.Cover, r.HasDescription, r.HasHoursJson || r.Hours is not null, r.RatingCount, r.RatingAverage,
            ChatPlaceFilter.IsClearName(r.Name, 0, false, areaNames));

    /// <summary>Approved places of the area (around a destination, else the province) whose kind fits the question.</summary>
    private IQueryable<Place> AreaPlaces(ChatArea area, IReadOnlySet<string> categories)
    {
        var query = db.Places.AsNoTracking().Where(p => p.Status == PlaceStatus.Approved && !p.IsDeleted && !p.Category.IsEmergency
                                                        && p.ProvinceId == area.ProvinceId);
        if (area.Lat is { } lat) query = query.Where(p => p.Location.IsWithinDistance(Geo.Point(lat, area.Lng!.Value), area.RadiusKm * 1000));
        return categories.Count == 0 ? query.Where(p => p.Category.Code != "lodging") : query.Where(p => categories.Contains(p.Category.Code));
    }

    /// <summary>Best documented places of the area: per kind for a general question (sights 30, food 15, café 10), else 40.</summary>
    private async Task<List<Guid>> NotableAsync(ChatArea area, IReadOnlySet<string> categories, CancellationToken ct)
    {
        IReadOnlyList<(IReadOnlySet<string> Codes, int Take)> groups = categories.Count > 0
            ? [(categories, 40)]
            : [(new HashSet<string> { "sightseeing", "culture-history", "nature" }, 30), (new HashSet<string> { "food" }, 15), (new HashSet<string> { "cafe" }, 10)];
        var ids = new List<Guid>();
        foreach (var (codes, take) in groups)
            ids.AddRange(await AreaPlaces(area, codes).OrderByDescending(PlaceQuality.Sql).ThenByDescending(p => p.RatingCount).ThenBy(p => p.Name)
                .Take(take).Select(p => p.Id).ToListAsync(ct));
        return ids;
    }

    /// <summary>Places of the area whose name holds the words asked for ("banh mi", "pho bo"), best documented first.</summary>
    private Task<List<Guid>> KeywordPlacesAsync(ChatArea area, IReadOnlySet<string> categories, string keywords, CancellationToken ct)
    {
        var padded = " " + keywords + " ";
        return AreaPlaces(area, categories)
            .Where(p => (" " + p.SearchName + " ").Contains(padded) || (p.SearchAliases != null && p.SearchAliases.Contains(keywords)))
            .OrderByDescending(PlaceQuality.Sql).ThenByDescending(p => p.RatingCount).ThenBy(p => p.Name)
            .Take(6).Select(p => p.Id).ToListAsync(ct);
    }

    public async Task<ChatReplyDto> ReplyAsync(Guid userId, ChatRequest request, CancellationToken ct)
    {
        using var rateLease = await AiRateLimit.AcquireAsync(db, userId, AiKinds.Chat, clock, ct);
        var messages = request.Messages.TakeLast(MaxMessages).ToList();
        var question = messages[^1].Content;
        // context: the question first, then the earlier user messages (for "còn quán cà phê thì sao?")
        var userTexts = messages.Where(m => m.Role == "user").Select(m => m.Content).Reverse().ToList();

        // The area is inferred, never asked for: a destination or district named in the question ("Lục Ngạn" -> Bắc Ninh),
        // else the province chosen in the app, else the area of the earlier questions ("còn quán cà phê thì sao?").
        var provinces = await db.Provinces.AsNoTracking().Select(p => new { p.Id, p.Name }).ToListAsync(ct);
        var provinceList = provinces.Select(p => (p.Id, p.Name)).ToList();
        ChatArea? Detect(string text) => ChatContextDetector.DetectArea(text, provinceList);
        var area = Detect(question)
                   ?? provinces.Where(p => p.Id == request.ProvinceId).Select(p => new ChatArea(p.Id, p.Name, p.Name)).FirstOrDefault()
                   ?? userTexts.Skip(1).Select(Detect).FirstOrDefault(a => a is not null);
        var categories = ChatContextDetector.DetectCategories(question);
        // The previous kind of place is kept only for a follow-up ("còn Đà Lạt thì sao?"), not for a new question.
        var inherited = false;
        if (categories.Count == 0 && userTexts.Count > 1 && ChatContextDetector.IsFollowUp(question))
        {
            categories = ChatContextDetector.DetectCategories(userTexts[1]);
            inherited = categories.Count > 0;
        }

        // 1) places named in the question (name or alias without accents, 5+ characters, inside the province when one is known)
        var key = ChatContextDetector.Key(question);
        var areaProvince = area?.ProvinceId;
        var namedRaw = await db.Places.AsNoTracking()
            .Where(p => p.Status == PlaceStatus.Approved && !p.IsDeleted && !p.Category.IsEmergency
                        && (areaProvince == null || p.ProvinceId == areaProvince)
                        && ((p.SearchName.Length >= TripNote.MinNameLength && key.Contains(" " + p.SearchName + " "))
                            || p.SearchAliases != null))
            .OrderByDescending(p => p.RatingCount)
            .Select(p => new { p.Id, p.ProvinceId, p.SearchName, p.SearchAliases })
            .ToListAsync(ct);
        // Without a known area a one-word name ("Paris", a café in Quảng Ninh) is not taken as the place asked about.
        var areaKnown = area is not null;
        var named = namedRaw
            .Where(p => (p.SearchName.Length >= TripNote.MinNameLength && key.Contains(" " + p.SearchName + " ", StringComparison.Ordinal)
                         && (areaKnown || p.SearchName.Contains(' ')))
                        || (p.SearchAliases != null && p.SearchAliases.Split(" | ", StringSplitOptions.RemoveEmptyEntries)
                            .Select(ChatContextDetector.Key)
                            .Any(a => a.Length >= TripNote.MinNameLength + 2 && key.Contains(a, StringComparison.Ordinal) && (areaKnown || a.Trim().Contains(' ')))))
            .Take(5)
            .ToList();
        // a place of TourV named on its own also tells the province
        if (area is null && named.Count > 0)
            area = provinces.Where(p => p.Id == named[0].ProvinceId).Select(p => new ChatArea(p.Id, p.Name, p.Name)).FirstOrDefault();

        // 2) the best places of the area for this user (around a destination, or in the whole province)
        var ranked = new List<Guid>();
        string? openAreaLabel = null;
        if (area is not null)
        {
            ranked = (await recommendations.RankAsync(userId, area.Lat is { } lat
                    ? new RecommendationQuery { Lat = lat, Lng = area.Lng, RadiusKm = area.RadiusKm, Limit = 50 }
                    : new RecommendationQuery { ProvinceId = area.ProvinceId, Limit = 50 }, 120, ct, excludeOverride: []))
                .Select(r => r.PlaceId).ToList();
        }
        else if (named.Count == 0)
        {
            var (isOpen, theme) = ChatContextDetector.DetectOpenIntent(question);
            if (isOpen)
            {
                var month = VietnamTime.Today(clock).Month;
                var activeSeasons = await db.Seasons.AsNoTracking()
                    .Where(s => s.IsActive)
                    .Select(s => new { s.ProvinceId, s.Kind, s.StartMonth, s.EndMonth })
                    .ToListAsync(ct);

                var hazardProvinces = activeSeasons
                    .Where(s => s.Kind == SeasonKind.Hazard && SeasonCalendar.Covers(s.StartMonth, s.EndMonth, month))
                    .Select(s => s.ProvinceId).ToHashSet();

                var goodSeasonProvinces = activeSeasons
                    .Where(s => s.Kind != SeasonKind.Hazard && SeasonCalendar.Covers(s.StartMonth, s.EndMonth, month)
                                && !hazardProvinces.Contains(s.ProvinceId))
                    .Select(s => s.ProvinceId).Distinct().ToList();

                int[] preferredProvinces = theme switch
                {
                    "cool" => [68, 15, 14, 25, 51, 4, 8],
                    "beach" => [56, 48, 91, 22, 79, 52],
                    _ => goodSeasonProvinces.Count > 0 ? [.. goodSeasonProvinces] : [68, 48, 15, 56, 91],
                };

                var targetProvinces = preferredProvinces
                    .Where(id => !hazardProvinces.Contains(id))
                    .Take(5)
                    .ToList();
                if (targetProvinces.Count == 0) targetProvinces = [.. preferredProvinces.Take(5)];

                var rawOpen = await db.Places.AsNoTracking()
                    .Where(p => p.Status == PlaceStatus.Approved && !p.IsDeleted && !p.Category.IsEmergency
                                && p.ProvinceId != null && targetProvinces.Contains(p.ProvinceId.Value)
                                && (categories.Count == 0 ? p.Category.Code != "lodging" : categories.Contains(p.Category.Code)))
                    .OrderByDescending(p => p.RatingCount)
                    .ThenByDescending(p => p.RatingAverage)
                    .Select(p => new { p.Id, p.ProvinceId })
                    .Take(120)
                    .ToListAsync(ct);

                ranked = rawOpen
                    .GroupBy(p => p.ProvinceId)
                    .SelectMany(g => g.Take(4))
                    .Select(p => p.Id)
                    .ToList();

                openAreaLabel = theme switch
                {
                    "cool" => $"Gợi ý toàn quốc tháng {month} – ưu tiên điểm khí hậu mát mẻ (đã loại vùng cảnh báo thiên tai)",
                    "beach" => $"Gợi ý toàn quốc tháng {month} – ưu tiên điểm biển/đảo (đã loại vùng cảnh báo thiên tai)",
                    _ => $"Gợi ý toàn quốc theo mùa du lịch đẹp tháng {month}",
                };
            }
        }
        // 3) notable places of the area by data quality (photo, description, hours, reviews), per kind, so a famous sight is
        //    not crowded out of the AI01 list by busy restaurants; and places whose name holds the dish or need asked for.
        var notable = new List<Guid>();
        var keywordIds = new List<Guid>();
        var keywords = ChatContextDetector.Keywords(question, provinceList);
        if (area is not null)
        {
            notable = await NotableAsync(area, categories, ct);
            if (keywords.Length > 0) keywordIds = await KeywordPlacesAsync(area, categories, keywords, ct);
        }
        var ids = named.Select(n => n.Id).Concat(keywordIds).Concat(ranked).Concat(notable).Distinct().ToList();
        var rows = await db.Places.AsNoTracking().Where(p => ids.Contains(p.Id)).Select(RowOf).ToDictionaryAsync(p => p.Id, ct);
        bool OfKind(Row r) => categories.Count == 0 ? r.CategoryCode != "lodging" : categories.Contains(r.CategoryCode);
        // Suggested places (not the ones the user named) skip bare OSM names nobody could find ("Thanh", "Lyn", "Da Lat")
        // and repeat names, so the answer lists real, distinct places.
        var areaNames = provinces.Select(p => p.Name).Append(area?.Label ?? "").ToList();
        var seenNames = new HashSet<string>();
        bool Clear(Row r) => ChatPlaceFilter.IsClearName(r.Name, r.RatingCount, r.HasPhoto, areaNames) && seenNames.Add(ChatContextDetector.Key(r.Name));
        var namedIds = named.Select(n => n.Id).Where(rows.ContainsKey).ToList();
        foreach (var id in namedIds) seenNames.Add(ChatContextDetector.Key(rows[id].Name));
        var first = namedIds.Concat(keywordIds.Where(id => rows.TryGetValue(id, out var r) && !namedIds.Contains(id) && Clear(r))).Distinct().ToList();
        var rankIndex = ranked.Select((id, i) => (id, i)).GroupBy(x => x.id).ToDictionary(g => g.Key, g => g.First().i);
        var pool = ranked.Concat(notable).Distinct()
            .Where(id => rows.TryGetValue(id, out var r) && OfKind(r) && !first.Contains(id) && Clear(r))
            .Select(id => (id, rows[id].CategoryCode, PlaceQuality.Blend(Quality(rows[id], areaNames), rankIndex.TryGetValue(id, out var i) ? i : null, ranked.Count)))
            .ToList();
        // Open questions without an area keep the season-based order; an area gets the mix by kind and quality.
        var composed = area is null ? pool.Select(p => p.id).ToList() : ChatCandidateMix.Compose(pool, categories, MaxCandidates);
        var candidates = first.Concat(composed).Distinct().Take(MaxCandidates).Select(id => rows[id]).ToList();

        // No TourV place of the kind asked for (or none at all) in the area: a fixed answer, the model is not called.
        // Keep answering when the user specifically named a TourV place in the question, even if a secondary category has no match.
        // Technical metadata only (never the question or the answer): how the question was understood and what was sent.
        void LogRetrieval(bool modelCalled) => logger.LogInformation(
            "CB01 retrieval: area {AreaKind} {Area}, categories [{Categories}] inherited {Inherited}, named {Named}, keyword {Keyword} ({KeywordPlaces} places), candidates {Count} [{Kinds}], model {ModelCalled}",
            area is null ? (openAreaLabel is null ? "none" : "open") : area.Lat is null ? "province" : area.Former ? "former-province" : "destination",
            area?.Label, string.Join(",", categories), inherited, named.Count, keywords.Length > 0, keywordIds.Count, candidates.Count,
            string.Join(",", candidates.GroupBy(c => ChatCandidateMix.Group(c.CategoryCode)).Select(g => $"{g.Key} {g.Count()}")), modelCalled);
        var noData = candidates.Count == 0 || (named.Count == 0 && categories.Count > 0 && !candidates.Any(c => categories.Contains(c.CategoryCode)));
        LogRetrieval(!noData);
        if (noData)
            return await NoDataAsync(area, categories, ranked.Where(id => rows.TryGetValue(id, out var r) && r.CategoryCode != "lodging")
                .Take(NearbyCount).Select(id => rows[id]).ToList(), ct);

        var prices = await ReferencePrices.ForPlacesAsync(db, candidates.ToDictionary(c => c.Id, c => c.CategoryCode), VietnamTime.Today(clock), ct);
        var mean = await ratings.GetMeanAsync(ct);
        if (AiTrace.Current is { } trace)
        {
            trace.Candidates.AddRange(candidates.Select(c => c.Id));
            foreach (var (id, price) in prices) trace.Prices[id] = price;
            trace.Area = area?.Name ?? openAreaLabel;
            trace.ModelCalled = true;
        }
        var codes = candidates.Select((c, i) => (Code: $"p{i + 1}", c.Id)).ToDictionary(x => x.Code, x => x.Id);
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        var system = PromptTemplate.Fill(prompts.Get("chat-system"), new Dictionary<string, string>
        {
            ["today"] = VietnamTime.Today(clock).ToString("dd/MM/yyyy", vi),
            ["area"] = area?.Name ?? openAreaLabel ?? "chưa rõ",
            // "[p1] Hồ Xuân Hương – Thiên nhiên, Lâm Đồng; cách Đà Lạt 1 km; đánh giá 4,5/5; giờ mở cửa: ...; giá tham khảo: Chưa có dữ liệu"
            ["places"] = string.Join('\n', candidates.Select((c, i) =>
                $"[p{i + 1}] {c.Name} – {c.Category}, {c.Province ?? PromptTemplate.NoData}; " +
                (area?.Lat is { } alat ? $"cách {area.Label} {Km(alat, area.Lng!.Value, c)} km; " : "") +
                $"đánh giá: {(c.RatingCount > 0 ? BayesianRating.Score(c.RatingCount, c.RatingAverage, mean).ToString("0.0", vi) + "/5" : PromptTemplate.NoData)}; " +
                $"giờ mở cửa: {c.Hours ?? PromptTemplate.NoData}; " +
                $"giá tham khảo: {(prices.TryGetValue(c.Id, out var price) ? price.ToString("N0", vi) + " đ" : PromptTemplate.NoData)}")),
        });
        var history = messages.Select(m =>
        {
            var content = TripNote.RedactPii(m.Content) ?? m.Content;
            return m.Role == "assistant" ? LlmMessage.Assistant(content) : LlmMessage.User(content);
        }).ToList();

        var watch = Stopwatch.StartNew();
        var log = new AiRequestLog { UserId = userId, Kind = AiKinds.Chat };
        LlmReply reply = null!;
        try
        {
            // one retry when the answer is JSON or code instead of plain text
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                log.Attempts = attempt;
                reply = await llm.CompleteAsync(system, history, ct, json: false);
                var dataShaped = ChatAnswerFormatter.LooksLikeData(reply.Text);
                if (attempt == 1) log.JsonValidFirstTry = !dataShaped; // here: "answered in the expected format"
                if (!dataShaped) break;
                history.Add(LlmMessage.Assistant(reply.Text.Length > 2000 ? reply.Text[..2000] : reply.Text));
                history.Add(LlmMessage.User(prompts.Get("chat-retry")));
            }
        }
        catch (OperationCanceledException)
        {
            log.Error = "cancelled";
            await SaveLogAsync(log, watch);
            throw;
        }
        catch (Exception ex) when (ex is not AppException)
        {
            logger.LogWarning(ex, "LLM call failed (CB01)");
            log.Error = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
            await SaveLogAsync(log, watch);
            throw new AppException(503, "ai_unavailable", Messages.AiUnavailable);
        }

        var formatted = ChatAnswerFormatter.Format(reply.Text, codes, candidates.ToDictionary(c => c.Id, c => c.Name));
        log.Model = reply.Model;
        log.Success = formatted.Text.Length > 0 && !ChatAnswerFormatter.LooksLikeData(formatted.Text);
        log.ItemsReturned = formatted.PlaceIds.Count;
        log.ItemsRemoved = formatted.Removed;
        if (!log.Success) log.Error = "empty or data-shaped answer";
        await SaveLogAsync(log, watch);
        if (!log.Success) throw new AppException(502, "ai_empty_answer", Messages.AiEmptyAnswer);
        logger.LogInformation("CB01 answer: {Candidates} candidates, {Cited} cited, {Removed} removed, {Attempts} attempts, {Ms} ms",
            candidates.Count, formatted.PlaceIds.Count, formatted.Removed, log.Attempts, log.LatencyMs);

        var byId = candidates.ToDictionary(c => c.Id);
        // A declined question gets no place cards.
        var cited = ChatAnswerFormatter.IsRefusal(formatted.Text) ? [] : formatted.PlaceIds;
        return new ChatReplyDto(formatted.Text,
            cited.Select(id => byId[id]).Select(c => new ChatPlaceDto(c.Id, c.Name, c.Category, c.Province, c.Thumb)).ToList(),
            log.Model, log.LatencyMs);
    }

    private static readonly System.Linq.Expressions.Expression<Func<Place, Row>> RowOf = p => new Row(p.Id, p.Name, p.Category.Name, p.Category.Code,
        p.Province != null ? p.Province.Name : null, p.RatingCount, p.RatingAverage, p.OpeningHoursText, p.CoverImageUrl, p.Location.Y, p.Location.X,
        p.CoverKind >= PlaceCoverKind.Post, p.CoverKind, p.Description != null && p.Description != "", p.OpeningHours != null);

    private static int Km(double lat, double lng, Row r) => (int)Math.Round(Geo.HaversineMeters(lat, lng, r.Lat, r.Lng) / 1000);

    private static ChatReplyDto Fixed(string answer, IEnumerable<Row> places) =>
        new(answer, places.Select(c => new ChatPlaceDto(c.Id, c.Name, c.Category, c.Province, c.Thumb)).ToList(), "tourv", 0);

    /// <summary>
    /// TourV has no place (of the kind asked for) in the area: say so plainly and suggest the nearest TourV places of that
    /// kind (up to 150 km from the destination, or from the middle of the province), else other places of the area.
    /// </summary>
    private async Task<ChatReplyDto> NoDataAsync(ChatArea? area, IReadOnlySet<string> categories, List<Row> others, CancellationToken ct)
    {
        if (area is null) return Fixed(Messages.ChatNoArea, []);
        var kinds = categories.Count == 0
            ? null
            : string.Join(", ", await db.Categories.AsNoTracking().Where(c => categories.Contains(c.Code)).OrderBy(c => c.DisplayOrder)
                .Select(c => c.Name).ToListAsync(ct)).ToLowerInvariant();

        (double Lat, double Lng)? center = area.Lat is { } lat ? (lat, area.Lng!.Value) : await ProvinceCenterAsync(area.ProvinceId, ct);
        if (center is { } around)
        {
            var (clat, clng) = around;
            var point = Geo.Point(clat, clng);
            var query = db.Places.AsNoTracking().Where(p => p.Status == PlaceStatus.Approved && !p.IsDeleted && !p.Category.IsEmergency
                                                            && p.Location.IsWithinDistance(point, NearbyMaxKm * 1000));
            query = categories.Count == 0 ? query.Where(p => p.Category.Code != "lodging") : query.Where(p => categories.Contains(p.Category.Code));
            var near = await query.OrderBy(p => p.Location.Distance(point)).Take(NearbyCount).Select(RowOf).ToListAsync(ct);
            if (near.Count > 0)
                return Fixed(Messages.ChatNoDataNearby(area.Name, kinds, string.Join(", ", near.Select(n => $"{n.Name} (cách khoảng {Km(clat, clng, n)} km)"))), near);
        }
        if (kinds is not null && others.Count > 0)
            return Fixed(Messages.ChatNoPlacesOfKind(kinds, area.Name, string.Join(", ", others.Select(o => o.Name))), others);
        return Fixed(Messages.ChatNoPlacesInProvince(area.Name), []);
    }

    /// <summary>A point inside the province boundary (null before the boundaries are imported).</summary>
    private async Task<(double Lat, double Lng)?> ProvinceCenterAsync(int provinceId, CancellationToken ct)
    {
        var boundary = await db.Provinces.AsNoTracking().Where(p => p.Id == provinceId).Select(p => p.Boundary).FirstOrDefaultAsync(ct);
        if (boundary is null || boundary.IsEmpty) return null;
        var inside = boundary.InteriorPoint;
        return (inside.Y, inside.X);
    }

    private async Task SaveLogAsync(AiRequestLog log, Stopwatch watch)
    {
        log.LatencyMs = (int)watch.ElapsedMilliseconds;
        db.AiRequestLogs.Add(log);
        await db.SaveChangesAsync(CancellationToken.None);
    }
}

internal sealed class ChatRequestValidator : AbstractValidator<ChatRequest>
{
    public ChatRequestValidator()
    {
        RuleFor(x => x.Messages).NotNull().Must(m => m.Count is >= 1 and <= 20).WithMessage(Messages.ChatMessagesRange)
            .Must(m => m.Count > 0 && m[^1].Role == "user").WithMessage(Messages.ChatLastMessageFromUser);
        RuleForEach(x => x.Messages).ChildRules(m =>
        {
            m.RuleFor(x => x.Role).Must(r => r is "user" or "assistant").WithMessage(Messages.ChatRole);
            m.RuleFor(x => x.Content).NotEmpty().MaximumLength(TravelChatService.MaxMessageLength)
                .WithMessage(Messages.ChatMessageLength(TravelChatService.MaxMessageLength));
        });
    }
}
