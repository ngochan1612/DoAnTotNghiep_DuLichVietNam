using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Itineraries;

namespace TourV.Api.Controllers;

/// <summary>Trip recap (decided 2026-12-06): the traveller's own check-ins, distance, provinces and photos during an itinerary.</summary>
[ApiController]
[Route("api/v1/itineraries/{id:guid}/recap")]
public sealed class TripRecapController(ITripRecapService recaps) : ControllerBase
{
    [HttpGet]
    public Task<TripRecapDto> Get(Guid id, CancellationToken ct) => recaps.GetAsync(User.GetUserId(), id, ct);
}
