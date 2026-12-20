using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Places;
using TourV.Domain.Safety;

namespace TourV.Application.Admin;

/// <summary>Create/edit form of a hotline (QT05).</summary>
public sealed class HotlineEditModel
{
    public int? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Number { get; set; } = string.Empty;
    public HotlineType Type { get; set; } = HotlineType.ProvinceTourism;
    public int? ProvinceId { get; set; }
    public string? SourceUrl { get; set; }
    public int DisplayOrder { get; set; }
    public bool IsActive { get; set; } = true;
    /// <summary>The admin has just checked the number against its source: VerifiedAt = now.</summary>
    public bool MarkVerified { get; set; }
    public DateTime? VerifiedAt { get; set; }
}

public sealed record AdminHotlineQuery
{
    public HotlineType? Type { get; init; }
    public int? ProvinceId { get; init; }
    public bool NeedsReviewOnly { get; init; }
    public bool IncludeInactive { get; init; } = true;
}

public sealed record AdminHotlineRow(
    int Id, string Name, string Number, HotlineType Type, int? ProvinceId, string? ProvinceName, string? SourceUrl, DateTime? VerifiedAt,
    bool NeedsReview, int DisplayOrder, bool IsActive, int PendingReports);

public sealed record HotlineReportRow(Guid Id, int HotlineId, string HotlineName, string Number, string? ProvinceName, string? Note,
    string ReporterName, DateTime CreatedAt);

public sealed record HotlineAdminOverview(int Version, DateTime? VersionUpdatedAt, IReadOnlyList<AdminHotlineRow> Items, int NeedsReview,
    int PendingReports);

/// <summary>
/// QT05: the emergency directory. Every change increases <see cref="HotlineVersion"/> so the apps download the new
/// directory (AT03 sync by version). Numbers not checked for 6 months are flagged.
/// </summary>
public interface IHotlineAdminService
{
    Task<HotlineAdminOverview> ListAsync(AdminHotlineQuery query, CancellationToken ct);
    Task<HotlineEditModel> GetAsync(int id, CancellationToken ct);
    Task<int> SaveAsync(HotlineEditModel model, CancellationToken ct);
    Task MarkVerifiedAsync(int id, CancellationToken ct);
    Task SetActiveAsync(int id, bool active, CancellationToken ct);
    Task<IReadOnlyList<HotlineReportRow>> PendingReportsAsync(CancellationToken ct);
    /// <summary>fixedIt: the number was corrected (or confirmed wrong); otherwise the report is dismissed.</summary>
    Task ResolveReportAsync(Guid reportId, bool fixedIt, CancellationToken ct);
}

public sealed class HotlineAdminService(IAppDbContext db, IValidator<HotlineEditModel> validator, TimeProvider clock) : IHotlineAdminService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<HotlineAdminOverview> ListAsync(AdminHotlineQuery query, CancellationToken ct)
    {
        var reviewBefore = Now - Hotline.ReviewAfter;
        var q = db.Hotlines.AsNoTracking();
        if (query.Type is { } type) q = q.Where(h => h.Type == type);
        if (query.ProvinceId is { } province) q = q.Where(h => h.ProvinceId == province);
        if (!query.IncludeInactive) q = q.Where(h => h.IsActive);
        if (query.NeedsReviewOnly) q = q.Where(h => h.IsActive && (h.VerifiedAt == null || h.VerifiedAt < reviewBefore)); // same count as the dashboard banner

        var rows = await q
            .OrderBy(h => h.Type).ThenBy(h => h.ProvinceId).ThenBy(h => h.DisplayOrder).ThenBy(h => h.Name)
            .Select(h => new
            {
                h,
                ProvinceName = db.Provinces.Where(p => p.Id == h.ProvinceId).Select(p => p.Name).FirstOrDefault(),
                Reports = db.HotlineReports.Count(r => r.HotlineId == h.Id && r.Status == HotlineReportStatus.Pending),
            })
            .ToListAsync(ct);
        var items = rows.Select(r => new AdminHotlineRow(r.h.Id, r.h.Name, r.h.Number, r.h.Type, r.h.ProvinceId, r.ProvinceName, r.h.SourceUrl,
            r.h.VerifiedAt, r.h.IsActive && r.h.NeedsReview(Now), r.h.DisplayOrder, r.h.IsActive, r.Reports)).ToList();

        var version = await db.HotlineVersions.AsNoTracking().FirstOrDefaultAsync(ct);
        return new HotlineAdminOverview(
            version?.Version ?? 1, version?.UpdatedAt, items,
            await db.Hotlines.CountAsync(h => h.IsActive && (h.VerifiedAt == null || h.VerifiedAt < reviewBefore), ct),
            await db.HotlineReports.CountAsync(r => r.Status == HotlineReportStatus.Pending, ct));
    }

    public async Task<HotlineEditModel> GetAsync(int id, CancellationToken ct)
    {
        var h = await db.Hotlines.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound(Messages.HotlineNotFound);
        return new HotlineEditModel
        {
            Id = h.Id, Name = h.Name, Number = h.Number, Type = h.Type, ProvinceId = h.ProvinceId, SourceUrl = h.SourceUrl,
            DisplayOrder = h.DisplayOrder, IsActive = h.IsActive, VerifiedAt = h.VerifiedAt,
        };
    }

    public async Task<int> SaveAsync(HotlineEditModel model, CancellationToken ct)
    {
        model.Name = model.Name?.Trim() ?? string.Empty;
        model.Number = Regex.Replace(model.Number?.Trim() ?? string.Empty, @"\s+", " ");
        model.SourceUrl = string.IsNullOrWhiteSpace(model.SourceUrl) ? null : model.SourceUrl.Trim();
        if (model.Type == HotlineType.National) model.ProvinceId = null;
        await validator.ValidateAndThrowAppAsync(model, ct);
        if (model.Type == HotlineType.National && !model.IsActive && model.Number.Trim() == Hotline.GeneralEmergencyNumber)
            throw AppException.BadRequest("hotline_112_required", Messages.Hotline112Required);
        var duplicate = await db.Hotlines.AnyAsync(h => h.Id != model.Id && h.Type == model.Type && h.ProvinceId == model.ProvinceId && h.Number == model.Number, ct);
        if (duplicate)
            throw AppException.Validation(new Dictionary<string, string[]> { [nameof(model.Number)] = [Messages.HotlineDuplicate] });

        Hotline hotline;
        if (model.Id is { } id)
        {
            hotline = await db.Hotlines.FirstOrDefaultAsync(h => h.Id == id, ct) ?? throw AppException.NotFound(Messages.HotlineNotFound);
            // A different number must be checked again.
            if (!model.MarkVerified && (hotline.Number != model.Number || hotline.ProvinceId != model.ProvinceId ||
                hotline.Type != model.Type || hotline.Name != model.Name || hotline.SourceUrl != model.SourceUrl)) hotline.VerifiedAt = null;
        }
        else
        {
            hotline = new Hotline();
            db.Hotlines.Add(hotline);
        }
        hotline.Name = model.Name;
        hotline.Number = model.Number;
        hotline.Type = model.Type;
        hotline.ProvinceId = model.ProvinceId;
        hotline.SourceUrl = model.SourceUrl;
        hotline.DisplayOrder = model.DisplayOrder;
        hotline.IsActive = model.IsActive;
        if (model.MarkVerified) hotline.VerifiedAt = Now;
        await BumpVersionAsync(ct);
        await db.SaveChangesAsync(ct);
        return hotline.Id;
    }

    public async Task MarkVerifiedAsync(int id, CancellationToken ct)
    {
        var h = await db.Hotlines.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound(Messages.HotlineNotFound);
        h.VerifiedAt = Now;
        await BumpVersionAsync(ct); // VerifiedAt is part of the directory sent to the apps
        await db.SaveChangesAsync(ct);
    }

    public async Task SetActiveAsync(int id, bool active, CancellationToken ct)
    {
        var h = await db.Hotlines.FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound(Messages.HotlineNotFound);
        if (!active && h.Type == HotlineType.National && h.Number.Trim() == Hotline.GeneralEmergencyNumber)
            throw AppException.BadRequest("hotline_112_required", Messages.Hotline112Required);
        if (h.IsActive == active) return;
        h.IsActive = active;
        await BumpVersionAsync(ct);
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<HotlineReportRow>> PendingReportsAsync(CancellationToken ct) =>
        await (from r in db.HotlineReports.AsNoTracking()
               join h in db.Hotlines on r.HotlineId equals h.Id
               where r.Status == HotlineReportStatus.Pending
               orderby r.CreatedAt
               select new HotlineReportRow(r.Id, h.Id, h.Name, h.Number,
                   db.Provinces.Where(p => p.Id == h.ProvinceId).Select(p => p.Name).FirstOrDefault(), r.Note,
                   db.Users.Where(u => u.Id == r.UserId).Select(u => u.IsDeleted ? Domain.Users.User.DeletedDisplayName : u.FullName)
                       .FirstOrDefault() ?? Domain.Users.User.DeletedDisplayName,
                   r.CreatedAt))
            .ToListAsync(ct);

    public async Task ResolveReportAsync(Guid reportId, bool fixedIt, CancellationToken ct)
    {
        var report = await db.HotlineReports.FirstOrDefaultAsync(r => r.Id == reportId, ct)
                     ?? throw AppException.NotFound(Messages.HotlineReportNotFound);
        report.Status = fixedIt ? HotlineReportStatus.Fixed : HotlineReportStatus.Dismissed;
        await db.SaveChangesAsync(ct);
    }

    private async Task BumpVersionAsync(CancellationToken ct)
    {
        var row = await db.HotlineVersions.FirstOrDefaultAsync(ct);
        if (row is null)
        {
            db.HotlineVersions.Add(new HotlineVersion { Id = 1, Version = 2, UpdatedAt = Now });
            return;
        }
        row.Version++;
        row.UpdatedAt = Now;
    }
}

internal sealed partial class HotlineEditModelValidator : AbstractValidator<HotlineEditModel>
{
    [GeneratedRegex(@"^\+?[0-9][0-9 .\-]{1,18}[0-9]$")]
    private static partial Regex NumberPattern();

    public HotlineEditModelValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage(Messages.HotlineNameRequired).MaximumLength(200);
        RuleFor(x => x.Number).Must(n => NumberPattern().IsMatch(n ?? string.Empty)).WithMessage(Messages.HotlineNumberInvalid);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.ProvinceId).NotNull().When(x => x.Type == HotlineType.ProvinceTourism).WithMessage(Messages.HotlineProvinceRequired);
        RuleFor(x => x.ProvinceId).Null().When(x => x.Type == HotlineType.National).WithMessage(Messages.HotlineNationalNoProvince);
        RuleFor(x => x.SourceUrl)
            .Must(u => Uri.TryCreate(u, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .When(x => x.SourceUrl is not null).WithMessage(Messages.HotlineSourceInvalid)
            .MaximumLength(500);
        RuleFor(x => x.DisplayOrder).InclusiveBetween(0, 1000);
    }
}
