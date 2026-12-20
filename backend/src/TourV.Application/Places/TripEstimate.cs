using System.ComponentModel.DataAnnotations;
using TourV.Domain.Prices;

namespace TourV.Application.Places;

public sealed class TripEstimateRequest
{
    [Range(1, 20)] public int People { get; init; } = 1;
    [Range(0, 20)] public int Rooms { get; init; }
    [Range(0, 365)] public int Nights { get; init; }
    [Range(0, 1000)] public int Meals { get; init; }
    [Range(0, 1000)] public int Tickets { get; init; }
    [Range(0, 1000)] public int Services { get; init; }
    [Range(1, PriceRules.MaxPrice)] public long? ServicePrice { get; init; }
    [Range(1, PriceRules.MaxPrice)] public long? Budget { get; init; }
}

public sealed record EstimateLine(string Label, string Unit, int Quantity, long? Min, long? Max,
    string? Source, DateOnly? VerifiedAt, string? SourceUrl);

public sealed record TripEstimate(long KnownMin, long KnownMax, int MissingLines, IReadOnlyList<EstimateLine> Lines,
    long PerPersonMin, long PerPersonMax, string? BudgetStatus)
{
    public static TripEstimate Calculate(TripEstimateRequest request, IDefaultPriceTable catalog)
    {
        var lines = new List<EstimateLine>();
        void Add(DefaultPriceGroup group, string label, string unit, int quantity)
        {
            if (quantity == 0) return;
            var price = DefaultPriceRules.Find(catalog.Items, group);
            lines.Add(new(label, unit, quantity, price?.Min, price?.Max, price?.Source, price?.VerifiedAt, price?.SourceUrl));
        }
        Add(DefaultPriceGroup.Restaurant, "Nhà hàng", "suất", request.People * request.Meals);
        Add(DefaultPriceGroup.Attraction, "Tham quan", "vé", request.People * request.Tickets);
        Add(DefaultPriceGroup.LodgingNight, "Khách sạn", "phòng-đêm", request.Rooms * request.Nights);
        if (request.Services > 0)
            lines.Add(new("Dịch vụ", "lượt", request.Services, request.ServicePrice, request.ServicePrice,
                request.ServicePrice.HasValue ? "Người lập dự toán" : null, null, null));
        var min = lines.Sum(l => l.Quantity * (l.Min ?? 0));
        var max = lines.Sum(l => l.Quantity * (l.Max ?? 0));
        var missing = lines.Count(l => l.Min is null || l.Max is null);
        var status = request.Budget is not { } budget ? null : min > budget ? "over"
            : missing > 0 || lines.Count == 0 ? "unknown" : max <= budget ? "within" : "mayExceed";
        long Share(long amount) => (long)Math.Round((decimal)amount / request.People, MidpointRounding.AwayFromZero);
        return new(min, max, missing, lines, Share(min), Share(max), status);
    }
}
