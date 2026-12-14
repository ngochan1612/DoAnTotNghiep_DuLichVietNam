using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Seasons;

namespace TourV.Api.Controllers;

/// <summary>P2 tourism seasons: MU01 calendar, MU02 map, MU03 details, MU04 reports, MU05 follow, MU06 hazard warnings.</summary>
[ApiController]
[Route("api/v1")]
public sealed class SeasonsController(ISeasonService seasons) : ControllerBase
{
    /// <summary>MU01: seasons of a month (default: this month), then the ones starting within 2 months.</summary>
    [HttpGet("seasons")]
    [AllowAnonymous]
    public Task<IReadOnlyList<SeasonSummaryDto>> Calendar([FromQuery] SeasonQuery query, CancellationToken ct) =>
        seasons.CalendarAsync(User.GetUserIdOrNull(), query, ct);

    /// <summary>AI01 tab strip: 3-5 provinces in a good (non-hazard) season this month, verified seasons first.</summary>
    [HttpGet("seasons/in-season-provinces")]
    [AllowAnonymous]
    public Task<IReadOnlyList<InSeasonProvinceDto>> InSeasonProvinces([FromQuery] int? limit, CancellationToken ct) =>
        seasons.InSeasonProvincesAsync(limit, ct);

    [HttpGet("seasons/map")]
    [AllowAnonymous]
    public Task<IReadOnlyList<SeasonMapPointDto>> Map([FromQuery] int? month, CancellationToken ct) => seasons.MapAsync(month, ct);

    [HttpGet("seasons/{id:guid}")]
    [AllowAnonymous]
    public Task<SeasonDetailDto> Get(Guid id, CancellationToken ct) => seasons.GetAsync(User.GetUserIdOrNull(), id, ct);

    [HttpGet("places/{placeId:guid}/seasons")]
    [AllowAnonymous]
    public Task<IReadOnlyList<SeasonSummaryDto>> OfPlace(Guid placeId, CancellationToken ct) => seasons.OfPlaceAsync(User.GetUserIdOrNull(), placeId, ct);

    /// <summary>MU06: hazard seasons for these provinces in these months (e.g. the months of an itinerary).</summary>
    [HttpGet("seasons/hazards")]
    [AllowAnonymous]
    public Task<IReadOnlyList<SeasonSummaryDto>> Hazards([FromQuery] int[] provinceIds, [FromQuery] int[] months, CancellationToken ct) =>
        seasons.HazardsAsync(provinceIds, months, ct);

    [HttpPost("seasons/{id:guid}/reports")]
    public async Task<ActionResult<SeasonReportDto>> Report(Guid id, CreateSeasonReportRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await seasons.ReportAsync(User.GetUserId(), id, request, ct));

    [HttpDelete("season-reports/{id:guid}")]
    public async Task<IActionResult> DeleteReport(Guid id, CancellationToken ct)
    {
        await seasons.DeleteReportAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    [HttpPut("seasons/{id:guid}/follow")]
    public Task<SeasonSummaryDto> Follow(Guid id, CancellationToken ct) => seasons.FollowAsync(User.GetUserId(), id, true, ct);

    [HttpDelete("seasons/{id:guid}/follow")]
    public Task<SeasonSummaryDto> Unfollow(Guid id, CancellationToken ct) => seasons.FollowAsync(User.GetUserId(), id, false, ct);
}
