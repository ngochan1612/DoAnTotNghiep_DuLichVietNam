namespace TourV.Application.Places;

public enum PlaceSort { Relevance = 0, Distance = 1, Rating = 2, Name = 3 }

/// <summary>DD01: search and filter. Radius needs a position (lat/lng), which the app sends only when the user asks for it.</summary>
public sealed record PlaceSearchQuery
{
    public string? Q { get; init; }
    public int? ProvinceId { get; init; }
    public int? CategoryId { get; init; }
    public int? TagId { get; init; }
    public double? Lat { get; init; }
    public double? Lng { get; init; }
    public double? RadiusKm { get; init; }
    public PlaceSort Sort { get; init; } = PlaceSort.Relevance;
    public int Page { get; init; } = 1;
    public int Size { get; init; } = 20;
}

/// <summary>
/// DD02: places inside the visible map area. Clustering is done by the map widget. Keyword, province and category are
/// the same filters as the list search (DD01), so searching in map view shows the matching places.
/// </summary>
public sealed record PlaceMapQuery
{
    public double MinLat { get; init; }
    public double MinLng { get; init; }
    public double MaxLat { get; init; }
    public double MaxLng { get; init; }
    public string? Q { get; init; }
    public int? ProvinceId { get; init; }
    public int? CategoryId { get; init; }
    public int Limit { get; init; } = 500;
}

public sealed record PlaceSummaryDto(
    Guid Id,
    string Name,
    int CategoryId,
    string CategoryName,
    int? ProvinceId,
    string? ProvinceName,
    string? Address,
    double Latitude,
    double Longitude,
    double Rating,
    int RatingCount,
    /// <summary>The cover photo: official, from a public post, or an illustration (see ThumbnailKind).</summary>
    string? ThumbnailUrl,
    double? DistanceKm,
    /// <summary>"illustration" and "post" are labelled in the app ("Ảnh minh họa", "Ảnh từ bài viết").</summary>
    TourV.Domain.Places.PlaceCoverKind ThumbnailKind = TourV.Domain.Places.PlaceCoverKind.None);

public sealed record PlaceMarkerDto(Guid Id, string Name, int CategoryId, double Latitude, double Longitude, double Rating);

public sealed record PlaceImageDto(Guid Id, string Url, string? Attribution, string? SourceUrl);

/// <summary>Cover of a place (chốt 04/12/2026). The app shows it when the place has no official photo yet, with its label and credit.</summary>
public sealed record PlaceCoverDto(string Url, TourV.Domain.Places.PlaceCoverKind Kind, string? Attribution, string? SourceUrl);

public sealed record TagDto(int Id, string Code, string Name);

/// <summary>DayOfWeek: 1 = Monday ... 7 = Sunday. Ranges as "08:00-17:00"; "00:00-24:00" means all day.</summary>
public sealed record OpeningDayDto(int DayOfWeek, IReadOnlyList<string> Ranges, bool IsToday);

public sealed record OpeningHoursDto(string? Text, bool AlwaysOpen, IReadOnlyList<OpeningDayDto> Days, bool? IsOpenNow);

public sealed record ReviewDto(
    Guid Id,
    Guid UserId,
    string UserName,
    string? UserAvatarUrl,
    int Rating,
    string? Content,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    bool IsMine,
    /// <summary>"Đã đến": the author has checked in at this place (ST02).</summary>
    bool HasVisited);

/// <summary>DD03. Posts (step 3) and the province hotline (step 6) are separate endpoints added later.</summary>
public sealed record PlaceDetailDto(
    Guid Id,
    string Name,
    string? Description,
    string? Address,
    double Latitude,
    double Longitude,
    int CategoryId,
    string CategoryName,
    int? ProvinceId,
    string? ProvinceName,
    bool IsOutdoor,
    OpeningHoursDto? OpeningHours,
    IReadOnlyList<PlaceImageDto> Images,
    IReadOnlyList<TagDto> Tags,
    double Rating,
    double RatingAverage,
    int RatingCount,
    /// <summary>Number of 1..5 star reviews, index 0 = 1 star.</summary>
    IReadOnlyList<int> RatingDistribution,
    ReviewDto? MyReview,
    IReadOnlyList<ReviewDto> LatestReviews,
    string Source,
    /// <summary>Signed-in user already checked in today (ST02: once per day).</summary>
    bool CheckedInToday,
    int MyVisits,
    PlaceCoverDto? Cover);

public sealed record UpsertReviewRequest(int Rating, string? Content);

/// <summary>DD05: a user proposes a new place. It stays Pending until an admin approves it.</summary>
public sealed record ProposePlaceRequest(
    string Name,
    int CategoryId,
    double Latitude,
    double Longitude,
    int? ProvinceId,
    string? Address,
    string? Description,
    string? OpeningHoursText);

public sealed record ProposalDto(
    Guid Id,
    string Name,
    string CategoryName,
    string? ProvinceName,
    string? Address,
    double Latitude,
    double Longitude,
    string Status,
    string? ModerationNote,
    DateTime CreatedAt,
    DateTime? ModeratedAt);

public sealed record WeatherSlotDto(DateTime Time, double Temperature, string Description, string Icon, double RainChance, double Humidity);

/// <summary>Humidity: average of the day's slots (%). RainMm: total rain forecast for the day's slots (mm).</summary>
public sealed record WeatherDayDto(DateOnly Date, double MinTemperature, double MaxTemperature, string Description, string Icon,
    double RainChance, double Humidity, double RainMm);

/// <summary>OpenWeather 5 day / 3 hour forecast, summarised per day in Vietnam time.</summary>
public sealed record WeatherDto(WeatherSlotDto Now, IReadOnlyList<WeatherDayDto> Days, DateTime FetchedAt);
