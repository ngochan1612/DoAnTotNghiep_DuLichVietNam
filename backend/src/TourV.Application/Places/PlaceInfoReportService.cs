using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Places;

namespace TourV.Application.Places;

public sealed record CreatePlaceInfoReportRequest(PlaceInfoField Field, string? Details);

public sealed record PlaceInfoReportDto(Guid Id, Guid PlaceId, PlaceInfoField Field, string? Details, PlaceInfoReportStatus Status, DateTime CreatedAt);

/// <summary>Admin queue row: the place, what is wrong and who said so.</summary>
public sealed record PlaceInfoQueueRow(Guid Id, Guid PlaceId, string PlaceName, string? ProvinceName, PlaceInfoField Field, string? Details,
    string ReporterName, DateTime CreatedAt, int SamePlaceReports);

/// <summary>DD06: users report wrong place information; the admin fixes the place (QT04) and closes the reports.</summary>
public interface IPlaceInfoReportService
{
    Task<PlaceInfoReportDto> CreateAsync(Guid userId, Guid placeId, CreatePlaceInfoReportRequest request, CancellationToken ct);
    Task<PagedResult<PlaceInfoQueueRow>> PendingAsync(int page, int size, CancellationToken ct);
    /// <summary>Fixed: the admin corrected the place; dismissed: the information was right. Closes every pending report of the same place and field.</summary>
    Task ResolveAsync(Guid reportId, bool fixedIt, CancellationToken ct);
}

public sealed class PlaceInfoReportService(IAppDbContext db, TimeProvider clock) : IPlaceInfoReportService
{
    public async Task<PlaceInfoReportDto> CreateAsync(Guid userId, Guid placeId, CreatePlaceInfoReportRequest request, CancellationToken ct)
    {
        if (!await db.Places.AnyAsync(p => p.Id == placeId && p.Status == PlaceStatus.Approved, ct)) throw AppException.NotFound(Messages.PlaceNotFound);
        if (await db.PlaceInfoReports.AnyAsync(r => r.PlaceId == placeId && r.UserId == userId && r.Field == request.Field
                                                   && r.Status == PlaceInfoReportStatus.Pending, ct))
            throw AppException.BadRequest("place_info_reported", Messages.PlaceInfoAlreadyReported);
        var report = new PlaceInfoReport
        {
            PlaceId = placeId, UserId = userId, Field = request.Field,
            Details = string.IsNullOrWhiteSpace(request.Details) ? null : request.Details.Trim(),
        };
        db.PlaceInfoReports.Add(report);
        await db.SaveChangesAsync(ct);
        return new PlaceInfoReportDto(report.Id, placeId, report.Field, report.Details, report.Status, report.CreatedAt);
    }

    public async Task<PagedResult<PlaceInfoQueueRow>> PendingAsync(int page, int size, CancellationToken ct)
    {
        page = Math.Max(1, page);
        var pending = db.PlaceInfoReports.AsNoTracking().Where(r => r.Status == PlaceInfoReportStatus.Pending);
        var total = await pending.CountAsync(ct);
        var items = await (from r in pending
                           join p in db.Places.IgnoreQueryFilters() on r.PlaceId equals p.Id
                           join u in db.Users on r.UserId equals u.Id
                           orderby r.CreatedAt
                           select new PlaceInfoQueueRow(r.Id, p.Id, p.Name, p.Province != null ? p.Province.Name : null, r.Field, r.Details, u.FullName,
                               r.CreatedAt, db.PlaceInfoReports.Count(x => x.PlaceId == r.PlaceId && x.Status == PlaceInfoReportStatus.Pending)))
            .Skip((page - 1) * size).Take(size).ToListAsync(ct);
        return new PagedResult<PlaceInfoQueueRow>(items, page, size, total);
    }

    public async Task ResolveAsync(Guid reportId, bool fixedIt, CancellationToken ct)
    {
        var report = await db.PlaceInfoReports.AsNoTracking().FirstOrDefaultAsync(r => r.Id == reportId, ct)
                     ?? throw AppException.NotFound(Messages.PlaceInfoReportNotFound);
        var now = clock.GetUtcNow().UtcDateTime;
        var status = fixedIt ? PlaceInfoReportStatus.Fixed : PlaceInfoReportStatus.Dismissed;
        await db.PlaceInfoReports
            .Where(r => r.PlaceId == report.PlaceId && r.Field == report.Field && r.Status == PlaceInfoReportStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, status).SetProperty(r => r.ResolvedAt, now), ct);
    }
}

internal sealed class CreatePlaceInfoReportRequestValidator : AbstractValidator<CreatePlaceInfoReportRequest>
{
    public CreatePlaceInfoReportRequestValidator()
    {
        RuleFor(x => x.Field).IsInEnum();
        RuleFor(x => x.Details).MaximumLength(PlaceInfoReport.DetailsMaxLength);
        // "other" needs a description: otherwise the admin cannot know what to check
        RuleFor(x => x.Details).NotEmpty().When(x => x.Field == PlaceInfoField.Other).WithMessage(Messages.PlaceInfoDetailsRequired);
    }
}
