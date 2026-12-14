using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TourV.Application.Common;
using TourV.Application.Lookups;
using TourV.Application.Places;
using TourV.Domain.Common;

namespace TourV.Api.Controllers;

[ApiController]
[Route("api/v1")]
[AllowAnonymous]
public sealed class LookupsController(ILookupService lookups, IPlaceService places, IProvinceLocator locator) : ControllerBase
{
    [HttpGet("provinces")]
    public Task<IReadOnlyList<ProvinceDto>> Provinces(CancellationToken ct) => lookups.GetProvincesAsync(ct);

    /// <summary>Province containing the point (Provinces.Boundary.Contains). 404 means "let the user choose".</summary>
    [HttpGet("provinces/locate")]
    public async Task<ProvinceDto> Locate([FromQuery] double lat, [FromQuery] double lng, CancellationToken ct)
    {
        if (!Geo.IsValidCoordinate(lat, lng))
            throw AppException.Validation(new Dictionary<string, string[]> { ["lat"] = [Messages.CoordinatesInvalid] });
        return await locator.LocateAsync(lat, lng, ct)
               ?? throw new AppException(404, "province_not_found", Messages.ProvinceNotLocated);
    }

    [HttpGet("categories")]
    public Task<IReadOnlyList<CategoryDto>> Categories(CancellationToken ct) => lookups.GetCategoriesAsync(ct);

    [HttpGet("tags")]
    public Task<IReadOnlyList<TagDto>> Tags(CancellationToken ct) => places.GetTagsAsync(ct);
}
