using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;

namespace TourV.Application.Lookups;

public sealed record ProvinceDto(int Id, string Name, string Code);
public sealed record CategoryDto(int Id, string Name, string Code);

public interface ILookupService
{
    Task<IReadOnlyList<ProvinceDto>> GetProvincesAsync(CancellationToken ct);
    /// <summary>Tourist categories; emergency facility categories only when asked (admin site).</summary>
    Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken ct, bool includeEmergency = false);
}

public sealed class LookupService(IAppDbContext db) : ILookupService
{
    public async Task<IReadOnlyList<ProvinceDto>> GetProvincesAsync(CancellationToken ct) =>
        await db.Provinces.AsNoTracking().OrderBy(p => p.Name)
            .Select(p => new ProvinceDto(p.Id, p.Name, p.Code)).ToListAsync(ct);

    public async Task<IReadOnlyList<CategoryDto>> GetCategoriesAsync(CancellationToken ct, bool includeEmergency = false) =>
        await db.Categories.AsNoTracking().Where(c => includeEmergency || !c.IsEmergency).OrderBy(c => c.DisplayOrder)
            .Select(c => new CategoryDto(c.Id, c.Name, c.Code)).ToListAsync(ct);
}
