using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Common;
using TourV.Domain.Places;

namespace TourV.Application.Places;

/// <summary>DD05: proposals are saved as Pending (Source = User) and shown only after an admin approves them.</summary>
public interface IProposalService
{
    Task<ProposalDto> ProposeAsync(Guid userId, ProposePlaceRequest request, CancellationToken ct);
    Task<IReadOnlyList<ProposalDto>> ListMineAsync(Guid userId, CancellationToken ct);
}

public sealed class ProposalService(IAppDbContext db, IProvinceLocator locator, IPlaceCoverService covers) : IProposalService
{
    public async Task<ProposalDto> ProposeAsync(Guid userId, ProposePlaceRequest request, CancellationToken ct)
    {
        var pending = await db.Places.CountAsync(p => p.CreatedByUserId == userId && p.Status == PlaceStatus.Pending, ct);
        if (pending >= PlaceLimits.MaxPendingProposalsPerUser)
            throw AppException.TooManyRequests("too_many_proposals", Messages.TooManyPendingProposals(PlaceLimits.MaxPendingProposalsPerUser));

        if (!await db.Categories.AnyAsync(c => c.Id == request.CategoryId && !c.IsEmergency, ct)) // emergency facilities come from OSM only
            throw AppException.Validation(new Dictionary<string, string[]> { ["categoryId"] = [Messages.CategoryNotFound] });

        var provinceId = await ResolveProvinceAsync(db, locator, request.Latitude, request.Longitude, request.ProvinceId, ct);

        var place = new Place
        {
            Location = Geo.Point(request.Latitude, request.Longitude),
            CategoryId = request.CategoryId,
            ProvinceId = provinceId,
            Address = PlaceMapping.Trimmed(request.Address),
            Description = PlaceMapping.Trimmed(request.Description),
            Status = PlaceStatus.Pending,
            Source = PlaceSource.User,
            CreatedByUserId = userId,
        };
        place.SetName(request.Name);
        place.OpeningHoursText = PlaceMapping.Trimmed(PlaceMapping.NormalizeOpeningHours(request.OpeningHoursText, out var json));
        place.OpeningHours = json;

        await EnsureNotDuplicateAsync(db, place, ct);

        db.Places.Add(place);
        await db.SaveChangesAsync(ct);
        await covers.RefreshAsync([place.Id], ct);
        return (await ListAsync(db.Places.Where(p => p.Id == place.Id), ct))[0];
    }

    public Task<IReadOnlyList<ProposalDto>> ListMineAsync(Guid userId, CancellationToken ct) =>
        ListAsync(db.Places.Where(p => p.CreatedByUserId == userId && p.Source == PlaceSource.User), ct);

    private static async Task<IReadOnlyList<ProposalDto>> ListAsync(IQueryable<Place> query, CancellationToken ct)
    {
        var rows = await query.AsNoTracking().OrderByDescending(p => p.CreatedAt)
            .Select(p => new
            {
                p.Id, p.Name, CategoryName = p.Category.Name, ProvinceName = p.Province != null ? p.Province.Name : null,
                p.Address, Lat = p.Location.Y, Lng = p.Location.X, p.Status, p.ModerationNote, p.CreatedAt, p.ModeratedAt,
            })
            .ToListAsync(ct);
        return rows.Select(p => new ProposalDto(p.Id, p.Name, p.CategoryName, p.ProvinceName, p.Address, p.Lat, p.Lng,
            PlaceMapping.StatusName(p.Status), p.ModerationNote, p.CreatedAt, p.ModeratedAt)).ToList();
    }

    /// <summary>
    /// Business rule: the province comes from Provinces.Boundary.Contains(point). When no province contains the
    /// point, the user must choose one.
    /// </summary>
    internal static async Task<int> ResolveProvinceAsync(IAppDbContext db, IProvinceLocator locator,
        double lat, double lng, int? chosenProvinceId, CancellationToken ct)
    {
        var located = await locator.LocateAsync(lat, lng, ct);
        if (located is not null) return located.Id;
        if (chosenProvinceId is null)
            throw AppException.BadRequest("province_required", Messages.ProvinceRequired);
        if (!await db.Provinces.AnyAsync(p => p.Id == chosenProvinceId, ct))
            throw AppException.Validation(new Dictionary<string, string[]> { ["provinceId"] = [Messages.ProvinceNotFound] });
        return chosenProvinceId.Value;
    }

    /// <summary>Same normalised name within 100 m of an approved or pending place.</summary>
    internal static async Task EnsureNotDuplicateAsync(IAppDbContext db, Place place, CancellationToken ct)
    {
        var exists = await db.Places.AnyAsync(p =>
            p.Id != place.Id && p.Status != PlaceStatus.Rejected && p.SearchName == place.SearchName &&
            p.Location.IsWithinDistance(place.Location, PlaceLimits.DuplicateDistanceMeters), ct);
        if (exists) throw AppException.Conflict("place_duplicate", Messages.PlaceDuplicate);
    }
}
