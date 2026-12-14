using System.Globalization;
using System.Text.Json;

namespace TourV.Application.Ai;

public sealed record ParsedItem(string PlaceCode, TimeOnly? Time, string? Note);
public sealed record ParsedDay(int Day, IReadOnlyList<ParsedItem> Items);

public sealed record ParsedItinerary(bool Success, string? Error, IReadOnlyList<ParsedDay> Days, string? Summary, int Returned, int Removed);

/// <summary>
/// Post-check of the model answer: must be JSON with the fixed schema
/// {"days":[{"day":1,"items":[{"placeId":"p1","time":"08:00","note":"..."}]}],"summary":"..."}.
/// Every placeId not in the list sent to the model is removed, as are duplicates and days outside the request.
/// </summary>
public static class ItineraryJsonParser
{
    public const int MaxNoteLength = 300;

    public static ParsedItinerary Parse(string? text, IReadOnlySet<string> validCodes, int dayCount)
    {
        if (string.IsNullOrWhiteSpace(text)) return Fail("Phản hồi rỗng.");
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start) return Fail("Không tìm thấy đối tượng JSON.");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(text[start..(end + 1)], new JsonDocumentOptions { AllowTrailingCommas = true });
        }
        catch (JsonException ex)
        {
            return Fail($"JSON không hợp lệ ({ex.Message.Split('.')[0]}).");
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("days", out var daysEl) || daysEl.ValueKind != JsonValueKind.Array)
                return Fail("Thiếu mảng \"days\".");

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var days = new List<ParsedDay>();
            int returned = 0, removed = 0;
            var index = 0;
            foreach (var dayEl in daysEl.EnumerateArray())
            {
                index++;
                if (dayEl.ValueKind != JsonValueKind.Object) return Fail($"Phần tử thứ {index} của \"days\" không phải đối tượng.");
                var dayNumber = dayEl.TryGetProperty("day", out var d) && d.TryGetInt32(out var n) ? n : index;
                if (!dayEl.TryGetProperty("items", out var itemsEl) || itemsEl.ValueKind != JsonValueKind.Array)
                    return Fail($"Ngày {dayNumber} thiếu mảng \"items\".");
                if (dayNumber < 1 || dayNumber > dayCount || days.Any(x => x.Day == dayNumber))
                {
                    var extra = itemsEl.GetArrayLength();
                    returned += extra;
                    removed += extra;
                    continue;
                }

                var items = new List<ParsedItem>();
                foreach (var it in itemsEl.EnumerateArray())
                {
                    returned++;
                    var code = it.ValueKind == JsonValueKind.Object && it.TryGetProperty("placeId", out var p) ? p.ToString().Trim() : null;
                    // Business rule: drop every placeId that was not in the list we sent (hallucinated places).
                    if (string.IsNullOrEmpty(code) || !validCodes.Contains(code) || !seen.Add(code))
                    {
                        removed++;
                        continue;
                    }
                    TimeOnly? time = it.TryGetProperty("time", out var t) && TimeOnly.TryParseExact(t.ToString().Trim(), ["HH:mm", "H:mm"],
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : null;
                    var note = it.TryGetProperty("note", out var nt) && nt.ValueKind == JsonValueKind.String ? nt.GetString()?.Trim() : null;
                    if (note is { Length: > MaxNoteLength }) note = note[..MaxNoteLength];
                    items.Add(new ParsedItem(validCodes.First(v => string.Equals(v, code, StringComparison.OrdinalIgnoreCase)), time,
                        string.IsNullOrEmpty(note) ? null : note));
                }
                days.Add(new ParsedDay(dayNumber, items));
            }

            if (days.Sum(x => x.Items.Count) == 0) return Fail("Không có địa điểm hợp lệ nào (chỉ được dùng mã trong danh sách).", returned, removed);
            var summary = root.TryGetProperty("summary", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString()?.Trim() : null;
            return new ParsedItinerary(true, null, days.OrderBy(x => x.Day).ToList(), summary, returned, removed);
        }
    }

    private static ParsedItinerary Fail(string error, int returned = 0, int removed = 0) => new(false, error, [], null, returned, removed);
}
