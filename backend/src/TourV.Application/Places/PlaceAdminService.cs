using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Domain.Common;
using TourV.Domain.Places;

namespace TourV.Application.Places;

public sealed record AdminPlaceQuery
{
    public string? Q { get; init; }
    public PlaceStatus? Status { get; init; }
    public PlaceSource? Source { get; init; }
    public int? ProvinceId { get; init; }
    public int? CategoryId { get; init; }
    public bool IncludeDeleted { get; init; }
    public int Page { get; init; } = 1;
    public int Size { get; init; } = 20;
}

public sealed record AdminPlaceRow(
    Guid Id, string Name, string CategoryName, string? ProvinceName, PlaceStatus Status, PlaceSource Source,
    int RatingCount, double RatingAverage, int ImageCount, bool IsDeleted, string? CreatedByEmail, DateTime CreatedAt, DateTime UpdatedAt);

/// <summary>Create/edit form of the admin site.</summary>
public sealed class PlaceEditModel
{
    public Guid? Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? Address { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    /// <summary>Empty = locate from coordinates.</summary>
    public int? ProvinceId { get; set; }
    public int CategoryId { get; set; }
    public string? OpeningHoursText { get; set; }
    public bool IsOutdoor { get; set; }
    public List<int> TagIds { get; set; } = [];
    public PlaceStatus Status { get; set; } = PlaceStatus.Approved;
}

public sealed record AdminPlaceDetail(
    PlaceEditModel Form, PlaceSource Source, string? OsmId, bool IsManuallyEdited, bool IsDeleted,
    string? CreatedByEmail, string? ModerationNote, DateTime? ModeratedAt, int RatingCount, double RatingAverage,
    IReadOnlyList<PlaceImageDto> Images, DateTime CreatedAt, DateTime UpdatedAt);

public sealed record AddImageRequest(string Url, string? Attribution, string? SourceUrl);

public sealed class CategoryEditModel
{
    public int? Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int DisplayOrder { get; set; }
}

public sealed record AdminCategoryRow(int Id, string Code, string Name, int DisplayOrder, int PlaceCount);

public sealed record PlaceCounts(int Total, int Approved, int Pending, int Rejected, int Deleted, int WithoutProvince, int Reviews);

/// <summary>QT04: places, categories and the approval of user proposals.</summary>
public interface IPlaceAdminService
{
    Task<PagedResult<AdminPlaceRow>> ListAsync(AdminPlaceQuery query, CancellationToken ct);
    Task<AdminPlaceDetail> GetAsync(Guid id, CancellationToken ct);
    Task<Guid> CreateAsync(PlaceEditModel model, CancellationToken ct);
    Task UpdateAsync(PlaceEditModel model, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
    Task RestoreAsync(Guid id, CancellationToken ct);
    Task ApproveAsync(Guid id, CancellationToken ct);
    Task RejectAsync(Guid id, string note, CancellationToken ct);
    Task AddImageAsync(Guid placeId, AddImageRequest request, CancellationToken ct);
    /// <summary>QT04: a photo uploaded from the admin's computer (check it with <see cref="ImageUpload.Validate"/> first).</summary>
    Task AddUploadedImageAsync(Guid placeId, Stream content, string? attribution, CancellationToken ct);
    Task RemoveImageAsync(Guid placeId, Guid imageId, CancellationToken ct);
    Task<PlaceCounts> CountAsync(CancellationToken ct);

    Task<IReadOnlyList<AdminCategoryRow>> ListCategoriesAsync(CancellationToken ct);
    Task SaveCategoryAsync(CategoryEditModel model, CancellationToken ct);
    Task DeleteCategoryAsync(int id, CancellationToken ct);
}

public sealed class PlaceAdminService(
    IAppDbContext db,
    IProvinceLocator locator,
    IGlobalRatingProvider ratings,
    IValidator<PlaceEditModel> placeValidator,
    IValidator<CategoryEditModel> categoryValidator,
    TimeProvider clock,
    TourV.Application.Social.INotificationService notifications,
    IMediaStorage media,
    IPlaceCoverService covers) : IPlaceAdminService
{
    private IQueryable<Place> All => db.Places.IgnoreQueryFilters();

    public async Task<PagedResult<AdminPlaceRow>> ListAsync(AdminPlaceQuery q, CancellationToken ct)
    {
        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.Size, 1, 100);
        var query = All.AsNoTracking();
        if (!q.IncludeDeleted) query = query.Where(p => !p.IsDeleted);
        var keyword = TextNormalizer.ForSearch(q.Q);
        if (keyword.Length > 0) query = query.Where(p => p.SearchName.Contains(keyword) || (p.SearchAliases != null && p.SearchAliases.Contains(keyword)) || p.OsmId == q.Q);
        if (q.Status is { } status) query = query.Where(p => p.Status == status);
        if (q.Source is { } source) query = query.Where(p => p.Source == source);
        if (q.ProvinceId is { } provinceId) query = query.Where(p => p.ProvinceId == provinceId);
        if (q.CategoryId is { } categoryId) query = query.Where(p => p.CategoryId == categoryId);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(p => p.Status == PlaceStatus.Pending).ThenByDescending(p => p.UpdatedAt)
            .Skip((page - 1) * size).Take(size)
            .Select(p => new AdminPlaceRow(p.Id, p.Name, p.Category.Name, p.Province != null ? p.Province.Name : null,
                p.Status, p.Source, p.RatingCount, p.RatingAverage, p.Images.Count, p.IsDeleted,
                db.Users.Where(u => u.Id == p.CreatedByUserId).Select(u => u.Email).FirstOrDefault(),
                p.CreatedAt, p.UpdatedAt))
            .ToListAsync(ct);
        return new PagedResult<AdminPlaceRow>(items, page, size, total);
    }

    public async Task<AdminPlaceDetail> GetAsync(Guid id, CancellationToken ct)
    {
        var p = await All.AsNoTracking().Include(x => x.Images).Include(x => x.Tags)
            .FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw AppException.NotFound(Messages.PlaceNotFound);
        var email = p.CreatedByUserId is null ? null
            : await db.Users.Where(u => u.Id == p.CreatedByUserId).Select(u => u.Email).FirstOrDefaultAsync(ct);
        var form = new PlaceEditModel
        {
            Id = p.Id, Name = p.Name, Description = p.Description, Address = p.Address,
            Latitude = p.Location.Y, Longitude = p.Location.X, ProvinceId = p.ProvinceId, CategoryId = p.CategoryId,
            OpeningHoursText = p.OpeningHoursText, IsOutdoor = p.IsOutdoor, TagIds = p.Tags.Select(t => t.TagId).ToList(),
            Status = p.Status,
        };
        var images = p.Images.OrderBy(i => i.DisplayOrder).Select(i => new PlaceImageDto(i.Id, i.Url, i.Attribution, i.SourceUrl)).ToList();
        return new AdminPlaceDetail(form, p.Source, p.OsmId, p.IsManuallyEdited, p.IsDeleted, email, p.ModerationNote,
            p.ModeratedAt, p.RatingCount, p.RatingAverage, images, p.CreatedAt, p.UpdatedAt);
    }

    public async Task<Guid> CreateAsync(PlaceEditModel model, CancellationToken ct)
    {
        await placeValidator.ValidateAndThrowAppAsync(model, ct);
        var place = new Place { Source = PlaceSource.Manual };
        await ApplyAsync(place, model, ct);
        db.Places.Add(place);
        await db.SaveChangesAsync(ct);
        await covers.RefreshAsync([place.Id], ct);
        return place.Id;
    }

    public async Task UpdateAsync(PlaceEditModel model, CancellationToken ct)
    {
        await placeValidator.ValidateAndThrowAppAsync(model, ct);
        var place = await All.Include(p => p.Tags).FirstOrDefaultAsync(p => p.Id == model.Id, ct)
            ?? throw AppException.NotFound(Messages.PlaceNotFound);
        var wasApproved = place.Status == PlaceStatus.Approved;
        await ApplyAsync(place, model, ct);
        if (place.Source == PlaceSource.Osm) place.IsManuallyEdited = true;
        if (place.Status != PlaceStatus.Pending && (wasApproved != (place.Status == PlaceStatus.Approved)))
            place.ModeratedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        ratings.Invalidate();
        await covers.RefreshAsync([place.Id], ct); // name or category may pick another illustration
    }

    private async Task ApplyAsync(Place place, PlaceEditModel m, CancellationToken ct)
    {
        if (!await db.Categories.AnyAsync(c => c.Id == m.CategoryId, ct))
            throw AppException.Validation(new Dictionary<string, string[]> { [nameof(m.CategoryId)] = [Messages.CategoryNotFound] });

        place.SetName(m.Name);
        place.Description = PlaceMapping.Trimmed(m.Description);
        place.Address = PlaceMapping.Trimmed(m.Address);
        place.Location = Geo.Point(m.Latitude, m.Longitude);
        place.CategoryId = m.CategoryId;
        place.ProvinceId = await ProposalService.ResolveProvinceAsync(db, locator, m.Latitude, m.Longitude, m.ProvinceId, ct);
        place.OpeningHoursText = PlaceMapping.Trimmed(PlaceMapping.NormalizeOpeningHours(m.OpeningHoursText, out var json));
        place.OpeningHours = json;
        place.IsOutdoor = m.IsOutdoor;
        place.Status = m.Status;

        var validTags = await db.Tags.Where(t => m.TagIds.Contains(t.Id)).Select(t => t.Id).ToListAsync(ct);
        place.Tags.RemoveAll(t => !validTags.Contains(t.TagId));
        foreach (var tagId in validTags.Where(id => place.Tags.All(t => t.TagId != id)))
            place.Tags.Add(new PlaceTag { PlaceId = place.Id, TagId = tagId });

        await ProposalService.EnsureNotDuplicateAsync(db, place, ct);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var place = await FindAsync(id, ct);
        place.IsDeleted = true;
        await db.SaveChangesAsync(ct);
        ratings.Invalidate();
    }

    public async Task RestoreAsync(Guid id, CancellationToken ct)
    {
        var place = await FindAsync(id, ct);
        place.IsDeleted = false;
        await db.SaveChangesAsync(ct);
        ratings.Invalidate();
        await covers.RefreshAsync([place.Id], ct);
    }

    public async Task ApproveAsync(Guid id, CancellationToken ct)
    {
        var place = await FindAsync(id, ct);
        place.Status = PlaceStatus.Approved;
        place.ModerationNote = null;
        place.ModeratedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        ratings.Invalidate(); // the newly visible place joins the system-wide average
        await covers.RefreshAsync([place.Id], ct); // picks its illustration now, not at the nightly job
        if (place.CreatedByUserId is { } proposer && place.Source == PlaceSource.User)
            await notifications.NotifyAsync(new TourV.Application.Social.NotifyCommand(proposer, TourV.Domain.Social.NotificationType.ProposalApproved,
                Messages.NotifyProposalApproved(place.Name), TargetId: place.Id), ct);
    }

    public async Task RejectAsync(Guid id, string note, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(note))
            throw AppException.Validation(new Dictionary<string, string[]> { ["note"] = [Messages.RejectNoteRequired] });
        var place = await FindAsync(id, ct);
        place.Status = PlaceStatus.Rejected;
        place.ModerationNote = note.Trim()[..Math.Min(note.Trim().Length, 500)];
        place.ModeratedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        ratings.Invalidate();
        if (place.CreatedByUserId is { } proposer && place.Source == PlaceSource.User)
            await notifications.NotifyAsync(new TourV.Application.Social.NotifyCommand(proposer, TourV.Domain.Social.NotificationType.ProposalRejected,
                Messages.NotifyProposalRejected(place.Name), TargetId: place.Id), ct);
    }

    public async Task AddImageAsync(Guid placeId, AddImageRequest request, CancellationToken ct)
    {
        if (!Uri.TryCreate(request.Url?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw AppException.Validation(new Dictionary<string, string[]> { ["url"] = [Messages.ImageUrlInvalid] });
        var place = await FindAsync(placeId, ct);
        var order = await db.PlaceImages.Where(i => i.PlaceId == placeId).Select(i => (int?)i.DisplayOrder).MaxAsync(ct) ?? -1;
        db.PlaceImages.Add(new PlaceImage
        {
            PlaceId = place.Id, Url = uri.ToString(), DisplayOrder = order + 1,
            Attribution = PlaceMapping.Trimmed(request.Attribution), SourceUrl = PlaceMapping.Trimmed(request.SourceUrl),
        });
        if (place.Source == PlaceSource.Osm) place.IsManuallyEdited = true;
        await db.SaveChangesAsync(ct);
        await covers.RefreshAsync([place.Id], ct);
    }

    public async Task AddUploadedImageAsync(Guid placeId, Stream content, string? attribution, CancellationToken ct)
    {
        var place = await FindAsync(placeId, ct); // before storing, so an unknown place leaves no file behind
        // Same storage as every upload: re-encoded without EXIF (GPS), Cloudinary or the local media folder.
        var stored = await media.SaveImageAsync(content, "places", ct);
        var order = await db.PlaceImages.Where(i => i.PlaceId == placeId).Select(i => (int?)i.DisplayOrder).MaxAsync(ct) ?? -1;
        db.PlaceImages.Add(new PlaceImage
        {
            PlaceId = place.Id, Url = stored.Url, DisplayOrder = order + 1, Attribution = PlaceMapping.Trimmed(attribution),
        });
        if (place.Source == PlaceSource.Osm) place.IsManuallyEdited = true;
        await db.SaveChangesAsync(ct);
        await covers.RefreshAsync([place.Id], ct);
    }

    public async Task RemoveImageAsync(Guid placeId, Guid imageId, CancellationToken ct)
    {
        var image = await db.PlaceImages.FirstOrDefaultAsync(i => i.Id == imageId && i.PlaceId == placeId, ct)
            ?? throw AppException.NotFound(Messages.PlaceNotFound);
        db.PlaceImages.Remove(image);
        await db.SaveChangesAsync(ct);
        await covers.RefreshAsync([placeId], ct);
    }

    public async Task<PlaceCounts> CountAsync(CancellationToken ct)
    {
        var groups = await All.AsNoTracking().GroupBy(p => new { p.Status, p.IsDeleted })
            .Select(g => new { g.Key.Status, g.Key.IsDeleted, Count = g.Count() }).ToListAsync(ct);
        int Of(PlaceStatus s) => groups.Where(g => g.Status == s && !g.IsDeleted).Sum(g => g.Count);
        var withoutProvince = await db.Places.CountAsync(p => p.ProvinceId == null, ct);
        var reviews = await db.Reviews.CountAsync(ct);
        return new PlaceCounts(groups.Where(g => !g.IsDeleted).Sum(g => g.Count), Of(PlaceStatus.Approved), Of(PlaceStatus.Pending),
            Of(PlaceStatus.Rejected), groups.Where(g => g.IsDeleted).Sum(g => g.Count), withoutProvince, reviews);
    }

    public async Task<IReadOnlyList<AdminCategoryRow>> ListCategoriesAsync(CancellationToken ct) =>
        await db.Categories.AsNoTracking().OrderBy(c => c.DisplayOrder)
            .Select(c => new AdminCategoryRow(c.Id, c.Code, c.Name, c.DisplayOrder,
                db.Places.IgnoreQueryFilters().Count(p => p.CategoryId == c.Id)))
            .ToListAsync(ct);

    public async Task SaveCategoryAsync(CategoryEditModel model, CancellationToken ct)
    {
        await categoryValidator.ValidateAndThrowAppAsync(model, ct);
        var code = model.Code.Trim().ToLowerInvariant();
        if (await db.Categories.AnyAsync(c => c.Code == code && c.Id != model.Id, ct))
            throw AppException.Validation(new Dictionary<string, string[]> { [nameof(model.Code)] = [Messages.CategoryCodeTaken] });

        Category category;
        if (model.Id is { } id)
        {
            category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw AppException.NotFound(Messages.CategoryNotFound);
            var protectedCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "lodging", "food", "cafe", "nature", "culture-history", "sightseeing" };
            if ((category.IsEmergency || protectedCodes.Contains(category.Code)) && !string.Equals(category.Code, code, StringComparison.OrdinalIgnoreCase))
                throw AppException.Validation(new Dictionary<string, string[]> { [nameof(model.Code)] = [Messages.SystemCategoryCode] });
        }
        else
        {
            // Lookup tables use int ids chosen by the application (seed files keep theirs).
            var next = (await db.Categories.Select(c => (int?)c.Id).MaxAsync(ct) ?? 0) + 1;
            category = new Category { Id = next };
            db.Categories.Add(category);
        }
        category.Code = code;
        category.Name = model.Name.Trim();
        category.DisplayOrder = model.DisplayOrder;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeleteCategoryAsync(int id, CancellationToken ct)
    {
        if (await db.Places.IgnoreQueryFilters().AnyAsync(p => p.CategoryId == id, ct))
            throw AppException.Conflict("category_in_use", Messages.CategoryInUse);
        var category = await db.Categories.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw AppException.NotFound(Messages.CategoryNotFound);
        db.Categories.Remove(category);
        await db.SaveChangesAsync(ct);
    }

    private async Task<Place> FindAsync(Guid id, CancellationToken ct) =>
        await All.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw AppException.NotFound(Messages.PlaceNotFound);
}

internal sealed class PlaceEditModelValidator : AbstractValidator<PlaceEditModel>
{
    public PlaceEditModelValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage(Messages.PlaceNameRequired)
            .MaximumLength(Place.NameMaxLength).WithMessage(Messages.PlaceNameTooLong(Place.NameMaxLength));
        RuleFor(x => x.CategoryId).GreaterThan(0).WithMessage(Messages.CategoryRequired);
        RuleFor(x => x.Latitude).InclusiveBetween(-90, 90).WithMessage(Messages.CoordinatesInvalid);
        RuleFor(x => x.Longitude).InclusiveBetween(-180, 180).WithMessage(Messages.CoordinatesInvalid);
        RuleFor(x => x.Address).MaximumLength(Place.AddressMaxLength).WithMessage(Messages.TextTooLong("Địa chỉ", Place.AddressMaxLength));
        RuleFor(x => x.Description).MaximumLength(Place.DescriptionMaxLength).WithMessage(Messages.TextTooLong("Mô tả", Place.DescriptionMaxLength));
        RuleFor(x => x.OpeningHoursText)
            .Must(t => string.IsNullOrWhiteSpace(t) || OpeningHoursParser.TryParse(t, out _))
            .WithMessage(Messages.OpeningHoursInvalid);
        RuleFor(x => x.Status).IsInEnum();
    }
}

internal sealed class CategoryEditModelValidator : AbstractValidator<CategoryEditModel>
{
    public CategoryEditModelValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage(Messages.CategoryNameRequired).MaximumLength(100);
        RuleFor(x => x.Code).NotEmpty().WithMessage(Messages.CategoryCodeRequired)
            .Matches("^[a-z0-9-]{2,50}$").WithMessage(Messages.CategoryCodeFormat);
    }
}

public static class ValidatorExtensions
{
    /// <summary>Validate and throw an AppException with field errors (property names kept in PascalCase for MVC forms).</summary>
    public static async Task ValidateAndThrowAppAsync<T>(this IValidator<T> validator, T model, CancellationToken ct)
    {
        var result = await validator.ValidateAsync(model, ct);
        if (result.IsValid) return;
        throw AppException.Validation(result.Errors.GroupBy(e => e.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray()));
    }
}
