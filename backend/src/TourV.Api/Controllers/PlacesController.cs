using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Common;
using TourV.Application.Places;

namespace TourV.Api.Controllers;

/// <summary>DD01-DD05. Guests can browse places and reviews; writing needs an account.</summary>
[ApiController]
[Route("api/v1/places")]
public sealed class PlacesController(
    IPlaceService places,
    IReviewService reviews,
    IProposalService proposals,
    IWeatherService weather,
    IPlaceInfoReportService infoReports) : ControllerBase
{
    /// <summary>DD01: search by name, province, category, tag and radius (needs lat/lng).</summary>
    [HttpGet]
    [AllowAnonymous]
    public Task<PagedResult<PlaceSummaryDto>> Search([FromQuery] PlaceSearchQuery query, CancellationToken ct) =>
        places.SearchAsync(query, ct);

    /// <summary>DD02: markers inside the visible map bounds (the app clusters them).</summary>
    [HttpGet("map")]
    [AllowAnonymous]
    public Task<IReadOnlyList<PlaceMarkerDto>> Map([FromQuery] PlaceMapQuery query, CancellationToken ct) =>
        places.MapAsync(query, ct);

    /// <summary>DD03: detail with images, opening hours, rating and the latest reviews.</summary>
    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public Task<PlaceDetailDto> Get(Guid id, CancellationToken ct) => places.GetAsync(id, User.GetUserIdOrNull(), ct);

    /// <summary>
    /// DD03: 5-day forecast (OpenWeather free plan): temperature, condition, rain chance, rain volume and humidity per day.
    /// 503 when the weather service is not available.
    /// </summary>
    [HttpGet("{id:guid}/weather")]
    [AllowAnonymous]
    public Task<WeatherDto> Weather(Guid id, CancellationToken ct) => weather.GetForPlaceAsync(id, ct);

    [HttpGet("{id:guid}/reviews")]
    [AllowAnonymous]
    public Task<CursorPage<ReviewDto>> Reviews(Guid id, [FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        reviews.ListAsync(id, cursor, limit, User.GetUserIdOrNull(), ct);

    /// <summary>DD04: create or update my review (one per place).</summary>
    [HttpPut("{id:guid}/reviews/me")]
    public Task<ReviewDto> UpsertMyReview(Guid id, UpsertReviewRequest request, CancellationToken ct) =>
        reviews.UpsertMineAsync(id, User.GetUserId(), request, ct);

    [HttpDelete("{id:guid}/reviews/me")]
    public async Task<IActionResult> DeleteMyReview(Guid id, CancellationToken ct)
    {
        await reviews.DeleteMineAsync(id, User.GetUserId(), ct);
        return NoContent();
    }

    /// <summary>DD06: report wrong information (name, address, position, hours, category, closed...).</summary>
    [HttpPost("{id:guid}/info-reports")]
    public async Task<ActionResult<PlaceInfoReportDto>> ReportInfo(Guid id, CreatePlaceInfoReportRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await infoReports.CreateAsync(User.GetUserId(), id, request, ct));

    /// <summary>DD05: propose a new place. It stays pending until an admin approves it.</summary>
    [HttpPost("proposals")]
    public async Task<ActionResult<ProposalDto>> Propose(ProposePlaceRequest request, CancellationToken ct)
    {
        var created = await proposals.ProposeAsync(User.GetUserId(), request, ct);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    [HttpGet("proposals/mine")]
    public Task<IReadOnlyList<ProposalDto>> MyProposals(CancellationToken ct) => proposals.ListMineAsync(User.GetUserId(), ct);
}

/// <summary>PR community price board and TI ideal time of a place.</summary>
[ApiController]
[Route("api/v1/places/{placeId:guid}")]
public sealed class PlaceInsightsController(IPlaceInsightsService insights) : ControllerBase
{
    /// <summary>Median and P10-P90 per item type (≥ 5 approved reports in 6 months), recent reports, tourism hotline.</summary>
    [HttpGet("prices")]
    [AllowAnonymous]
    public Task<PriceBoardDto> Prices(Guid placeId, CancellationToken ct) => insights.PricesAsync(placeId, ct);

    /// <summary>While typing a price: warn above 1.5 × median and show the province tourism hotline.</summary>
    [HttpGet("prices/check")]
    [AllowAnonymous]
    public Task<PriceCheckDto> Check(Guid placeId, [FromQuery] TourV.Domain.Prices.PriceItemType itemType, [FromQuery] long price, CancellationToken ct) =>
        insights.CheckAsync(placeId, itemType, price, ct);

    [HttpPost("prices")]
    public async Task<ActionResult<CreatePriceReportResult>> Report(Guid placeId, CreatePriceReportRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await insights.ReportPriceAsync(User.GetUserId(), placeId, request, ct));

    /// <summary>Check-ins and ratings per month, check-ins per day of week × slot (≥ 20 check-ins).</summary>
    [HttpGet("ideal-time")]
    [AllowAnonymous]
    public Task<IdealTimeDto> IdealTime(Guid placeId, CancellationToken ct) => insights.IdealTimeAsync(placeId, ct);
}

/// <summary>PR across places: overpricing hotspots (decided 2026-12-06).</summary>
[ApiController]
[Route("api/v1/prices")]
public sealed class PricesController(IPlaceInsightsService insights) : ControllerBase
{
    /// <summary>Places where ≥ 2 and ≥ 20% of the approved reports of the last 6 months are above 1.5 × the reference median.</summary>
    [HttpGet("estimate")]
    [AllowAnonymous]
    public ActionResult<TripEstimate> Estimate([FromQuery] TripEstimateRequest request, [FromServices] IDefaultPriceTable catalog)
    {
        if ((request.Rooms == 0) != (request.Nights == 0))
        {
            ModelState.AddModelError("rooms", "Nhập cả số phòng và số đêm lưu trú.");
            return ValidationProblem(ModelState);
        }
        return TripEstimate.Calculate(request, catalog);
    }

    [HttpGet("hotspots")]
    [AllowAnonymous]
    public Task<PriceHotspotsDto> Hotspots([FromQuery] int? provinceId, CancellationToken ct) => insights.HotspotsAsync(provinceId, ct);
}
