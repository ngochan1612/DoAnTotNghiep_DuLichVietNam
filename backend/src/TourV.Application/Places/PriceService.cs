using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Users;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Prices;
using TourV.Domain.Safety;

namespace TourV.Application.Places;

public sealed record HotlineRefDto(int Id, string Name, string Number);

/// <summary>Stats of one item type: only when ≥ 5 approved reports in the last 6 months (median and P10-P90).</summary>
public sealed record PriceStatDto(PriceItemType ItemType, int Count, bool EnoughData, double? Median, double? P10, double? P90);
public sealed record PriceReportDto(Guid Id, PriceItemType ItemType, string ItemName, long Price, DateOnly PaidAt, bool HasReceipt,
    bool VerifiedByLocation, PriceReportStatus Status, DateTime CreatedAt, bool Simulated = false);
/// <summary>
/// Area estimate for an item type the place has fewer than 5 reports for: median of same-category places within
/// <see cref="RadiusKm"/> (Nearby) or in the province (Province). Count reports from PlaceCount places.
/// </summary>
public sealed record PriceEstimateDto(PriceItemType ItemType, PriceEstimateScope Scope, int Count, int PlaceCount, double Median, double P10,
    double P90, double RadiusKm)
{
    public static PriceEstimateDto From(PriceItemType itemType, PriceEstimate e) =>
        new(itemType, e.Scope, e.Summary.Count, e.PlaceCount, e.Summary.Median, e.Summary.P10, e.Summary.P90, PriceEstimator.NearbyRadiusKm);
}

public sealed record PriceBoardDto(IReadOnlyList<PriceStatDto> Stats, IReadOnlyList<PriceReportDto> Recent, HotlineRefDto? TourismHotline,
    int MinReports, int WindowMonths, IReadOnlyList<PriceEstimateDto> Estimates, DefaultPriceRange? CatalogPrice = null);

/// <summary>OcrPrice: what on-device OCR read from the receipt before the user checked it (only for the OCR accuracy metric).</summary>
public sealed record CreatePriceReportRequest(PriceItemType ItemType, string ItemName, long Price, DateOnly PaidAt, double? Latitude,
    double? Longitude, string? ReceiptImageUrl, long? OcrPrice = null);

/// <summary>A place where many approved reports are above 1.5 × the reference median (see <see cref="PriceHotspots"/>).</summary>
public sealed record PriceHotspotDto(Guid PlaceId, string Name, string? Address, double Latitude, double Longitude, int? ProvinceId,
    string? ProvinceName, int Reports, int Unusual, double Rate, IReadOnlyList<PriceItemType> ItemTypes, HotlineRefDto? TourismHotline);

public sealed record PriceHotspotsDto(IReadOnlyList<PriceHotspotDto> Places, int MinUnusual, double MinRate, double UnusualFactor, int WindowMonths);
public sealed record PriceCheckDto(double? Median, bool Unusual, HotlineRefDto? TourismHotline);
public sealed record CreatePriceReportResult(PriceReportDto Report, bool Unusual, bool PendingModeration, double? Median, HotlineRefDto? TourismHotline);

/// <summary>PR: community price board. TI: ideal time to visit.</summary>
public interface IPlaceInsightsService
{
    Task<PriceBoardDto> PricesAsync(Guid placeId, CancellationToken ct);
    Task<PriceCheckDto> CheckAsync(Guid placeId, PriceItemType itemType, long price, CancellationToken ct);
    Task<CreatePriceReportResult> ReportPriceAsync(Guid userId, Guid placeId, CreatePriceReportRequest request, CancellationToken ct);
    Task<IdealTimeDto> IdealTimeAsync(Guid placeId, CancellationToken ct);
    Task<PriceHotspotsDto> HotspotsAsync(int? provinceId, CancellationToken ct);
}

public sealed class PlaceInsightsService(IAppDbContext db, IMediaStorage media, TimeProvider clock, IDefaultPriceTable catalog) : IPlaceInsightsService
{
    private DateOnly Today => VietnamTime.Today(clock);

    /// <summary>Approved reports paid in the last 6 months: the only ones used by the statistics.</summary>
    private IQueryable<PriceReport> InWindow(Guid placeId)
    {
        var since = PriceRules.WindowStart(Today);
        return CommunityPrices.Reports(db)
            .Where(r => r.PlaceId == placeId && r.Status == PriceReportStatus.Approved && r.PaidAt >= since);
    }

    public async Task<PriceBoardDto> PricesAsync(Guid placeId, CancellationToken ct)
    {
        var place = await db.Places.AsNoTracking().Where(p => p.Id == placeId && p.Status == PlaceStatus.Approved && !p.Category.IsEmergency)
            .Select(p => new { p.Name, p.Category.Code, p.ProvinceId, p.CategoryId, Lat = p.Location.Y, Lng = p.Location.X }).FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound(Messages.PlaceNotFound);
        var provinceId = place.ProvinceId;
        var rows = await InWindow(placeId).Select(r => new { r.ItemType, r.Price }).ToListAsync(ct);
        var stats = rows.GroupBy(r => r.ItemType).OrderBy(g => g.Key).Select(g =>
        {
            var s = PriceStatistics.Compute(g.Select(x => x.Price).ToList());
            return new PriceStatDto(g.Key, g.Count(), s is not null, s?.Median, s?.P10, s?.P90);
        }).ToList();
        // Area estimate only for the item types this place has no statistics for yet.
        var ready = stats.Where(s => s.EnoughData).Select(s => s.ItemType).ToHashSet();
        var estimates = (await AreaPrices.EstimateAsync(db, [new AreaPriceTarget(placeId, place.CategoryId, provinceId, place.Lat, place.Lng)],
                null, Today, ct))
            .Where(e => !ready.Contains(e.Key.ItemType)).OrderBy(e => e.Key.ItemType)
            .Select(e => PriceEstimateDto.From(e.Key.ItemType, e.Value)).ToList();
        var recent = await db.PriceReports.AsNoTracking().Where(r => r.PlaceId == placeId && r.Status == PriceReportStatus.Approved)
            .OrderByDescending(r => r.PaidAt).ThenByDescending(r => r.CreatedAt).Take(10)
            .Select(r => new PriceReportDto(r.Id, r.ItemType, r.ItemName, r.Price, r.PaidAt, r.ReceiptImageUrl != null, r.DistanceMeters != null,
                r.Status, r.CreatedAt, db.Users.Any(u => u.Id == r.UserId && u.Email != null && u.Email.EndsWith(CommunityPrices.DemoSuffix))))
            .ToListAsync(ct);
        return new PriceBoardDto(stats, recent, await HotlineAsync(provinceId, ct), PriceRules.MinReportsForStats, PriceRules.WindowMonths,
            estimates, ready.Contains(Ai.TripBudget.MainItemType(place.Code)) || estimates.Any(e => e.ItemType == Ai.TripBudget.MainItemType(place.Code))
                ? null : DefaultPriceRules.Find(catalog.Items, DefaultPriceRules.GroupFor(place.Code, place.Name)));
    }

    public async Task<PriceHotspotsDto> HotspotsAsync(int? provinceId, CancellationToken ct)
    {
        const int maxPlaces = 200;
        var rows = await AreaPrices.LoadAsync(db, provinceId, Today, ct);

        // Reference median per (place, item type): the place's own median (≥ 5 reports), else the area estimate.
        var own = rows.GroupBy(r => (r.PlaceId, r.ItemType))
            .Select(g => (g.Key, Summary: PriceStatistics.Compute(g.Select(x => x.Price).ToList())))
            .Where(x => x.Summary is not null).ToDictionary(x => x.Key, x => x.Summary!.Median);
        var targets = rows.GroupBy(r => r.PlaceId).Select(g => g.First())
            .Select(r => new AreaPriceTarget(r.PlaceId, r.CategoryId, r.ProvinceId, r.Lat, r.Lng)).ToList();
        var area = AreaPrices.Estimate(targets, rows);
        var samples = rows.Select(r =>
        {
            double? reference = own.TryGetValue((r.PlaceId, r.ItemType), out var m) ? m
                : area.TryGetValue((r.PlaceId, r.ItemType), out var e) ? e.Summary.Median : null;
            return reference is null ? null : new HotspotSample(r.PlaceId, r.ItemType, r.Price, reference.Value);
        }).OfType<HotspotSample>();
        var hotspots = PriceHotspots.Find(samples).Take(maxPlaces).ToList();

        var ids = hotspots.Select(h => h.PlaceId).ToList();
        var places = await db.Places.AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.Address, Lat = p.Location.Y, Lng = p.Location.X, p.ProvinceId, Province = p.Province!.Name })
            .ToDictionaryAsync(p => p.Id, ct);
        var provinceIds = places.Values.Where(p => p.ProvinceId is not null).Select(p => p.ProvinceId!.Value).Distinct().ToList();
        var hotlines = (await db.Hotlines.AsNoTracking()
                .Where(h => h.IsActive && h.Type == HotlineType.ProvinceTourism && h.ProvinceId != null && provinceIds.Contains(h.ProvinceId.Value))
                .OrderBy(h => h.DisplayOrder).Select(h => new { ProvinceId = h.ProvinceId!.Value, Ref = new HotlineRefDto(h.Id, h.Name, h.Number) })
                .ToListAsync(ct))
            .GroupBy(h => h.ProvinceId).ToDictionary(g => g.Key, g => g.First().Ref);

        var list = hotspots.Where(h => places.ContainsKey(h.PlaceId)).Select(h =>
        {
            var p = places[h.PlaceId];
            return new PriceHotspotDto(p.Id, p.Name, p.Address, p.Lat, p.Lng, p.ProvinceId, p.Province, h.Reports, h.Unusual,
                Math.Round(h.Rate, 3), h.ItemTypes, p.ProvinceId is { } pid ? hotlines.GetValueOrDefault(pid) : null);
        }).ToList();
        return new PriceHotspotsDto(list, PriceHotspots.MinUnusual, PriceHotspots.MinRate, PriceRules.UnusualFactor, PriceRules.WindowMonths);
    }

    public async Task<PriceCheckDto> CheckAsync(Guid placeId, PriceItemType itemType, long price, CancellationToken ct)
    {
        var provinceId = await VisiblePlaceProvinceAsync(placeId, ct);
        if (!Enum.IsDefined(itemType) || price <= 0 || price > PriceRules.MaxPrice)
            throw AppException.Validation(new Dictionary<string, string[]> { ["price"] = [Messages.PriceInvalid] });
        var median = await MedianAsync(placeId, itemType, ct);
        var unusual = PriceRules.IsUnusual(price, median);
        return new PriceCheckDto(median, unusual, unusual ? await HotlineAsync(provinceId, ct) : null);
    }

    public async Task<CreatePriceReportResult> ReportPriceAsync(Guid userId, Guid placeId, CreatePriceReportRequest request, CancellationToken ct)
    {
        var place = await db.Places.AsNoTracking().Where(p => p.Id == placeId && p.Status == PlaceStatus.Approved && !p.Category.IsEmergency)
            .Select(p => new { p.ProvinceId, Lat = p.Location.Y, Lng = p.Location.X }).FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound(Messages.PlaceNotFound);

        double? distance = request.Latitude is { } lat && request.Longitude is { } lng
            ? Math.Round(Geo.HaversineMeters(place.Lat, place.Lng, lat, lng), 1)
            : null;
        var receipt = string.IsNullOrWhiteSpace(request.ReceiptImageUrl) ? null : request.ReceiptImageUrl.Trim();
        if (receipt is not null && !media.IsOwnUrl(receipt))
            throw AppException.Validation(new Dictionary<string, string[]> { ["receiptImageUrl"] = [Messages.PostImageInvalid] });
        // Business rule: GPS within 300 m of the place OR a receipt photo.
        if (!PriceRules.HasProof(distance, receipt is not null))
            throw AppException.BadRequest("price_needs_proof", Messages.PriceNeedsProof(PriceRules.MaxDistanceMeters));

        var median = await MedianAsync(placeId, request.ItemType, ct);
        var moderation = PriceRules.NeedsModeration(request.Price, median);
        var report = new PriceReport
        {
            PlaceId = placeId, UserId = userId, ItemType = request.ItemType, ItemName = request.ItemName.Trim(), Price = request.Price,
            PaidAt = request.PaidAt, ReceiptImageUrl = receipt, DistanceMeters = distance,
            // Location is kept only when it proves the price (within 300 m).
            Location = distance is <= PriceRules.MaxDistanceMeters ? Geo.Point(request.Latitude!.Value, request.Longitude!.Value) : null,
            Status = moderation ? PriceReportStatus.Pending : PriceReportStatus.Approved,
            FlagReason = moderation ? Messages.PriceFlagReason(PriceRules.ModerationFactor) : null,
            // OCR value only makes sense with a receipt photo.
            OcrPrice = receipt is null ? null : request.OcrPrice,
        };
        if (report.Location is null) report.DistanceMeters = null;
        db.PriceReports.Add(report);
        await db.SaveChangesAsync(ct);

        var unusual = PriceRules.IsUnusual(request.Price, median);
        return new CreatePriceReportResult(
            new PriceReportDto(report.Id, report.ItemType, report.ItemName, report.Price, report.PaidAt, receipt is not null,
                report.DistanceMeters is not null, report.Status, report.CreatedAt),
            unusual, moderation, median, unusual ? await HotlineAsync(place.ProvinceId, ct) : null);
    }

    public async Task<IdealTimeDto> IdealTimeAsync(Guid placeId, CancellationToken ct)
    {
        await VisiblePlaceProvinceAsync(placeId, ct);
        var checkIns = await db.CheckIns.AsNoTracking().Where(c => c.PlaceId == placeId).Select(c => c.CheckedInAt).ToListAsync(ct);
        var reviews = await db.Reviews.AsNoTracking().Where(r => r.PlaceId == placeId).Select(r => new { r.CreatedAt, r.Rating }).ToListAsync(ct);
        return IdealTimeCalculator.Compute(
            checkIns.Select(VietnamTime.ToLocal).ToList(),
            reviews.Select(r => (VietnamTime.ToLocal(r.CreatedAt).Month, r.Rating)).ToList());
    }

    private async Task<double?> MedianAsync(Guid placeId, PriceItemType itemType, CancellationToken ct)
    {
        var prices = await InWindow(placeId).Where(r => r.ItemType == itemType).Select(r => r.Price).ToListAsync(ct);
        return PriceStatistics.Compute(prices)?.Median;
    }

    private async Task<int?> VisiblePlaceProvinceAsync(Guid placeId, CancellationToken ct)
    {
        var place = await db.Places.AsNoTracking().Where(p => p.Id == placeId && p.Status == PlaceStatus.Approved && !p.Category.IsEmergency)
            .Select(p => new { p.ProvinceId }).FirstOrDefaultAsync(ct) ?? throw AppException.NotFound(Messages.PlaceNotFound);
        return place.ProvinceId;
    }

    /// <summary>Tourism hotline of the province, from the Hotlines table (never hard-coded).</summary>
    private async Task<HotlineRefDto?> HotlineAsync(int? provinceId, CancellationToken ct) =>
        provinceId is null
            ? null
            : await db.Hotlines.AsNoTracking()
                .Where(h => h.IsActive && h.ProvinceId == provinceId && h.Type == HotlineType.ProvinceTourism)
                .OrderBy(h => h.DisplayOrder).Select(h => new HotlineRefDto(h.Id, h.Name, h.Number)).FirstOrDefaultAsync(ct);
}

/// <summary>TK06: the location attached to price reports is personal data; the prices stay (anonymous).</summary>
public sealed class PriceDataEraser(IAppDbContext db) : IAccountDataEraser
{
    public async Task EraseAsync(Guid userId, CancellationToken ct) =>
        await db.PriceReports.Where(r => r.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Location, (NetTopologySuite.Geometries.Point?)null), ct);
}

internal sealed class CreatePriceReportRequestValidator : AbstractValidator<CreatePriceReportRequest>
{
    public CreatePriceReportRequestValidator(TimeProvider clock)
    {
        RuleFor(x => x.ItemType).IsInEnum();
        RuleFor(x => x.ItemName).NotEmpty().WithMessage(Messages.PriceItemNameRequired).MaximumLength(PriceReport.ItemNameMaxLength);
        RuleFor(x => x.Price).GreaterThan(0).WithMessage(Messages.PriceInvalid).LessThanOrEqualTo(PriceRules.MaxPrice);
        RuleFor(x => x.PaidAt).Must(d => d <= VietnamTime.Today(clock) && d >= PriceRules.WindowStart(VietnamTime.Today(clock)))
            .WithMessage(Messages.PriceDateInvalid);
        RuleFor(x => x).Must(x => x.Latitude.HasValue == x.Longitude.HasValue).WithName("latitude").WithMessage(Messages.CoordinatesPair);
        RuleFor(x => x.OcrPrice).InclusiveBetween(0, PriceRules.MaxPrice).When(x => x.OcrPrice.HasValue);
    }
}
