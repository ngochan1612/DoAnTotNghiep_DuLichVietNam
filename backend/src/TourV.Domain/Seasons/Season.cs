using TourV.Domain.Common;
using TourV.Domain.Places;

namespace TourV.Domain.Seasons;

/// <summary>What a season is about. Hazard seasons (storms, floods...) are warnings (MU06), not invitations.</summary>
public enum SeasonKind : byte { Nature = 0, Flower = 1, Harvest = 2, Festival = 3, Food = 4, Hazard = 9 }

/// <summary>
/// P2 tourism season (MU01, MU03, QT07): a period of the year when a province (and some of its places) is at its best,
/// or a hazard period to warn about (MU06). Months are 1-12; a season can wrap around the new year (November -> February).
/// Managed by the admin; drafted data stays unverified (VerifiedAt null) until the admin checks it against its source.
/// </summary>
public class Season : Entity
{
    public const int NameMaxLength = 150;
    public const int DescriptionMaxLength = 2000;
    public const int TipsMaxLength = 1000;

    public string Name { get; set; } = string.Empty;
    public SeasonKind Kind { get; set; }
    public int ProvinceId { get; set; }
    public Province? Province { get; set; }
    public int StartMonth { get; set; }
    public int EndMonth { get; set; }
    public string? Description { get; set; }
    /// <summary>Practical advice (what to bring, when in the day...).</summary>
    public string? Tips { get; set; }
    public string? CoverImageUrl { get; set; }
    public string? SourceUrl { get; set; }
    public string? SourceNote { get; set; }
    public DateTime? VerifiedAt { get; set; }
    public bool IsActive { get; set; } = true;
    public List<SeasonPlace> Places { get; set; } = [];

    public bool Covers(int month) => SeasonCalendar.Covers(StartMonth, EndMonth, month);
}

public class SeasonPlace
{
    public Guid SeasonId { get; set; }
    public Guid PlaceId { get; set; }
}

/// <summary>MU04: what a visitor saw on a given day.</summary>
public enum SeasonStatus : byte { NotYet = 0, Starting = 1, Peak = 2, Ending = 3, Over = 4 }

/// <summary>MU04: a visitor's report on the current state of a season (optional photo, location removed like every image).</summary>
public class SeasonReport : Entity
{
    public const int NoteMaxLength = 500;
    /// <summary>Reports older than this are not used for the current state.</summary>
    public const int RecentDays = 14;

    public Guid SeasonId { get; set; }
    public Guid UserId { get; set; }
    public SeasonStatus Status { get; set; }
    public string? Note { get; set; }
    public string? ImageUrl { get; set; }
    public DateOnly ObservedOn { get; set; }
    /// <summary>Hidden by an admin (QT07).</summary>
    public bool IsHidden { get; set; }
}

/// <summary>MU05: a user following a season is notified when it starts and when it peaks.</summary>
public class SeasonSubscription : IAuditable
{
    public Guid UserId { get; set; }
    public Guid SeasonId { get; set; }
    /// <summary>Year of the last "season started" notification, so it is sent once a year.</summary>
    public int? LastStartNotifiedYear { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Month arithmetic of seasons (pure, unit tested).</summary>
public static class SeasonCalendar
{
    public static bool IsValidMonth(int month) => month is >= 1 and <= 12;

    /// <summary>True when the month is inside start..end, wrapping around December (11..2 covers 11, 12, 1, 2).</summary>
    public static bool Covers(int start, int end, int month) =>
        start <= end ? month >= start && month <= end : month >= start || month <= end;

    /// <summary>Months of the season in order: 11..2 -> [11, 12, 1, 2].</summary>
    public static IReadOnlyList<int> Months(int start, int end)
    {
        var months = new List<int> { start };
        for (var m = start; m != end; ) { m = m % 12 + 1; months.Add(m); }
        return months;
    }

    /// <summary>0 when the season starts this month, otherwise how many months until it starts.</summary>
    public static int MonthsUntilStart(int start, int month) => (start - month + 12) % 12;

    /// <summary>
    /// Current state from recent reports (MU04): the most reported status of the last <see cref="SeasonReport.RecentDays"/> days,
    /// the most recent report winning a tie; null without recent reports.
    /// </summary>
    public static SeasonStatus? CurrentStatus(IEnumerable<(SeasonStatus Status, DateOnly ObservedOn)> reports, DateOnly today)
    {
        var recent = reports.Where(r => r.ObservedOn <= today && r.ObservedOn > today.AddDays(-SeasonReport.RecentDays)).ToList();
        if (recent.Count == 0) return null;
        return recent.GroupBy(r => r.Status)
            .OrderByDescending(g => g.Count())
            .ThenByDescending(g => g.Max(r => r.ObservedOn))
            .First().Key;
    }
}
