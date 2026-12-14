using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Places;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Seasons;

namespace TourV.Application.Admin;

/// <summary>Create/edit form of a season (QT07).</summary>
public sealed class SeasonEditModel
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public SeasonKind Kind { get; set; } = SeasonKind.Nature;
    public int? ProvinceId { get; set; }
    public int StartMonth { get; set; } = 1;
    public int EndMonth { get; set; } = 1;
    public string? Description { get; set; }
    public string? Tips { get; set; }
    public string? CoverImageUrl { get; set; }
    public string? SourceUrl { get; set; }
    public string? SourceNote { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>The admin has just checked the season against its source: VerifiedAt = now.</summary>
    public bool MarkVerified { get; set; }
    public DateTime? VerifiedAt { get; set; }
}

public sealed record AdminSeasonQuery
{
    public int? ProvinceId { get; init; }
    public SeasonKind? Kind { get; init; }
    public int? Month { get; init; }
    public bool UnverifiedOnly { get; init; }
}

public sealed record AdminSeasonRow(Guid Id, string Name, SeasonKind Kind, string ProvinceName, int StartMonth, int EndMonth, int PlaceCount,
    int FollowerCount, int ReportCount, bool IsActive, DateTime? VerifiedAt);

public sealed record AdminSeasonPlace(Guid Id, string Name, string CategoryName);

public sealed record AdminSeasonReport(Guid Id, string UserName, SeasonStatus Status, string? Note, string? ImageUrl, DateOnly ObservedOn, bool IsHidden);

public sealed record AdminSeasonDetail(SeasonEditModel Form, IReadOnlyList<AdminSeasonPlace> Places, IReadOnlyList<AdminSeasonReport> Reports);

/// <summary>QT07: seasons (months, places, sources) and moderation of the visitors' season reports (MU04).</summary>
public interface ISeasonAdminService
{
    Task<IReadOnlyList<AdminSeasonRow>> ListAsync(AdminSeasonQuery query, CancellationToken ct);
    Task<AdminSeasonDetail> GetAsync(Guid id, CancellationToken ct);
    Task<Guid> SaveAsync(SeasonEditModel model, CancellationToken ct);
    Task SetActiveAsync(Guid id, bool active, CancellationToken ct);
    Task<IReadOnlyList<AdminSeasonPlace>> SearchPlacesAsync(int provinceId, string? q, CancellationToken ct);
    Task AddPlaceAsync(Guid seasonId, Guid placeId, CancellationToken ct);
    Task RemovePlaceAsync(Guid seasonId, Guid placeId, CancellationToken ct);
    Task SetReportHiddenAsync(Guid reportId, bool hidden, CancellationToken ct);
}

public sealed class SeasonAdminService(IAppDbContext db, IValidator<SeasonEditModel> validator, TimeProvider clock) : ISeasonAdminService
{
    public async Task<IReadOnlyList<AdminSeasonRow>> ListAsync(AdminSeasonQuery query, CancellationToken ct)
    {
        var q = db.Seasons.AsNoTracking();
        if (query.ProvinceId is { } p) q = q.Where(s => s.ProvinceId == p);
        if (query.Kind is { } k) q = q.Where(s => s.Kind == k);
        if (query.UnverifiedOnly) q = q.Where(s => s.VerifiedAt == null);
        var rows = await q.OrderBy(s => s.Province!.Name).ThenBy(s => s.StartMonth).ThenBy(s => s.Name)
            .Select(s => new AdminSeasonRow(s.Id, s.Name, s.Kind, s.Province!.Name, s.StartMonth, s.EndMonth, s.Places.Count,
                db.SeasonSubscriptions.Count(f => f.SeasonId == s.Id), db.SeasonReports.Count(r => r.SeasonId == s.Id), s.IsActive, s.VerifiedAt))
            .ToListAsync(ct);
        return query.Month is { } m ? rows.Where(r => SeasonCalendar.Covers(r.StartMonth, r.EndMonth, m)).ToList() : rows;
    }

    public async Task<AdminSeasonDetail> GetAsync(Guid id, CancellationToken ct)
    {
        var s = await db.Seasons.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound(Messages.SeasonNotFound);
        var places = await (from sp in db.SeasonPlaces.AsNoTracking()
                            join p in db.Places.IgnoreQueryFilters().AsNoTracking() on sp.PlaceId equals p.Id
                            where sp.SeasonId == id
                            orderby p.Name
                            select new AdminSeasonPlace(p.Id, p.Name, p.Category.Name)).ToListAsync(ct);
        var reports = await (from r in db.SeasonReports.AsNoTracking()
                             join u in db.Users.AsNoTracking() on r.UserId equals u.Id
                             where r.SeasonId == id
                             orderby r.ObservedOn descending, r.CreatedAt descending
                             select new AdminSeasonReport(r.Id, u.FullName, r.Status, r.Note, r.ImageUrl, r.ObservedOn, r.IsHidden))
            .Take(50).ToListAsync(ct);
        var form = new SeasonEditModel
        {
            Id = s.Id, Name = s.Name, Kind = s.Kind, ProvinceId = s.ProvinceId, StartMonth = s.StartMonth, EndMonth = s.EndMonth,
            Description = s.Description, Tips = s.Tips, CoverImageUrl = s.CoverImageUrl, SourceUrl = s.SourceUrl, SourceNote = s.SourceNote,
            IsActive = s.IsActive, VerifiedAt = s.VerifiedAt,
        };
        return new AdminSeasonDetail(form, places, reports);
    }

    public async Task<Guid> SaveAsync(SeasonEditModel model, CancellationToken ct)
    {
        static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        model.Name = model.Name?.Trim() ?? string.Empty;
        model.Description = Clean(model.Description);
        model.Tips = Clean(model.Tips);
        model.CoverImageUrl = Clean(model.CoverImageUrl);
        model.SourceUrl = Clean(model.SourceUrl);
        model.SourceNote = Clean(model.SourceNote);
        await validator.ValidateAndThrowAppAsync(model, ct);

        Season season;
        var provinceChanged = false;
        if (model.Id is { } id)
        {
            season = await db.Seasons.FirstOrDefaultAsync(s => s.Id == id, ct) ?? throw AppException.NotFound(Messages.SeasonNotFound);
            provinceChanged = season.ProvinceId != model.ProvinceId!.Value;
        }
        else
            db.Seasons.Add(season = new Season());
        season.Name = model.Name;
        season.Kind = model.Kind;
        season.ProvinceId = model.ProvinceId!.Value;
        season.StartMonth = model.StartMonth;
        season.EndMonth = model.EndMonth;
        season.Description = model.Description;
        season.Tips = model.Tips;
        season.CoverImageUrl = model.CoverImageUrl;
        season.SourceUrl = model.SourceUrl;
        season.SourceNote = model.SourceNote;
        season.IsActive = model.IsActive;
        if (model.MarkVerified) season.VerifiedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        if (provinceChanged)
            await db.SeasonPlaces.Where(sp => sp.SeasonId == season.Id).ExecuteDeleteAsync(ct);
        return season.Id;
    }

    public async Task SetActiveAsync(Guid id, bool active, CancellationToken ct)
    {
        if (await db.Seasons.Where(s => s.Id == id).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsActive, active), ct) == 0)
            throw AppException.NotFound(Messages.SeasonNotFound);
    }

    public async Task<IReadOnlyList<AdminSeasonPlace>> SearchPlacesAsync(int provinceId, string? q, CancellationToken ct)
    {
        var key = TextNormalizer.ForSearch(q);
        var places = db.Places.AsNoTracking()
            .Where(p => p.ProvinceId == provinceId && p.Status == PlaceStatus.Approved && !p.Category.IsEmergency);
        if (key.Length > 0) places = places.Where(p => p.SearchName.Contains(key));
        return await places.OrderByDescending(p => p.RatingCount).ThenBy(p => p.Name).Take(20)
            .Select(p => new AdminSeasonPlace(p.Id, p.Name, p.Category.Name)).ToListAsync(ct);
    }

    public async Task AddPlaceAsync(Guid seasonId, Guid placeId, CancellationToken ct)
    {
        if (!await db.Seasons.AnyAsync(s => s.Id == seasonId, ct)) throw AppException.NotFound(Messages.SeasonNotFound);
        if (!await db.Places.AnyAsync(p => p.Id == placeId && p.Status == PlaceStatus.Approved, ct)) throw AppException.NotFound(Messages.PlaceNotFound);
        if (await db.SeasonPlaces.AnyAsync(sp => sp.SeasonId == seasonId && sp.PlaceId == placeId, ct)) return;
        db.SeasonPlaces.Add(new SeasonPlace { SeasonId = seasonId, PlaceId = placeId });
        await db.SaveChangesAsync(ct);
    }

    public Task RemovePlaceAsync(Guid seasonId, Guid placeId, CancellationToken ct) =>
        db.SeasonPlaces.Where(sp => sp.SeasonId == seasonId && sp.PlaceId == placeId).ExecuteDeleteAsync(ct);

    public async Task SetReportHiddenAsync(Guid reportId, bool hidden, CancellationToken ct)
    {
        if (await db.SeasonReports.Where(r => r.Id == reportId).ExecuteUpdateAsync(s => s.SetProperty(x => x.IsHidden, hidden), ct) == 0)
            throw AppException.NotFound(Messages.SeasonNotFound);
    }
}

internal sealed class SeasonEditModelValidator : AbstractValidator<SeasonEditModel>
{
    public SeasonEditModelValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage(Messages.SeasonNameRequired).MaximumLength(Season.NameMaxLength);
        RuleFor(x => x.ProvinceId).NotNull().WithMessage(Messages.SeasonProvinceRequired);
        RuleFor(x => x.StartMonth).InclusiveBetween(1, 12).WithMessage(Messages.SeasonMonths);
        RuleFor(x => x.EndMonth).InclusiveBetween(1, 12).WithMessage(Messages.SeasonMonths);
        RuleFor(x => x.Kind).IsInEnum();
        RuleFor(x => x.Description).MaximumLength(Season.DescriptionMaxLength);
        RuleFor(x => x.Tips).MaximumLength(Season.TipsMaxLength);
        RuleFor(x => x.SourceNote).MaximumLength(300);
        RuleFor(x => x.SourceUrl).Must(BeHttpUrl).WithMessage(Messages.SeasonUrl).MaximumLength(500);
        RuleFor(x => x.CoverImageUrl).Must(BeHttpUrl).WithMessage(Messages.SeasonUrl).MaximumLength(500);
    }

    private static bool BeHttpUrl(string? url) =>
        url is null || (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "https" or "http");
}
