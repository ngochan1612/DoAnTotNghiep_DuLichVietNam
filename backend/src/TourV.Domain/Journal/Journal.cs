using NetTopologySuite.Geometries;
using TourV.Domain.Common;

namespace TourV.Domain.Journal;

/// <summary>ST01: a user's collection of places with a private note per place.</summary>
public class Collection : Entity
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 500;

    public Guid OwnerId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public List<CollectionPlace> Places { get; set; } = [];
}

public class CollectionPlace : IAuditable
{
    public const int NoteMaxLength = 2000;

    public Guid CollectionId { get; set; }
    public Guid PlaceId { get; set; }
    /// <summary>Private note, only visible to the owner of the collection.</summary>
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// ST02: proof of a visit. Business rules: the user's GPS position is at most 300 m from the place,
/// and one check-in per user per place per day (Vietnam time, UTC+7).
/// Statistics (ST04) and the footprint map (ST03) only use check-ins.
/// </summary>
public class CheckIn : Entity
{
    public const int NoteMaxLength = 500;

    public Guid UserId { get; set; }
    public Guid PlaceId { get; set; }
    public DateTime CheckedInAt { get; set; }
    /// <summary>Calendar day in Vietnam time; unique with (UserId, PlaceId).</summary>
    public DateOnly LocalDate { get; set; }
    /// <summary>User position at check-in time (collected only because the user pressed "Check-in").</summary>
    public Point Location { get; set; } = null!;
    public double DistanceMeters { get; set; }
    public Visibility Visibility { get; set; }
    public string? Note { get; set; }
}

public enum CheckInError { None, TooFar, AlreadyToday }

public static class CheckInRules
{
    public const double MaxDistanceMeters = 300;

    public static double Distance(double placeLat, double placeLng, double userLat, double userLng) =>
        Geo.HaversineMeters(placeLat, placeLng, userLat, userLng);

    /// <summary>Checks both rules. alreadyCheckedInToday comes from the database (same LocalDate).</summary>
    public static CheckInError Validate(double distanceMeters, bool alreadyCheckedInToday) =>
        distanceMeters > MaxDistanceMeters ? CheckInError.TooFar
        : alreadyCheckedInToday ? CheckInError.AlreadyToday
        : CheckInError.None;

    public static DateOnly LocalDate(DateTime utc) => DateOnly.FromDateTime(VietnamTime.ToLocal(utc));
}
