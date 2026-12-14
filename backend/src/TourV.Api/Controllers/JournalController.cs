using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Common;
using TourV.Application.Journal;

namespace TourV.Api.Controllers;

/// <summary>ST01 collections, ST02 check-ins, ST03 footprints/timeline, ST04 statistics.</summary>
[ApiController]
[Route("api/v1")]
public sealed class JournalController(IJournalService journal, TimeProvider clock) : ControllerBase
{
    [HttpGet("collections")]
    public Task<IReadOnlyList<CollectionDto>> Collections(CancellationToken ct) => journal.CollectionsAsync(User.GetUserId(), ct);

    [HttpPost("collections")]
    public async Task<ActionResult<CollectionDto>> CreateCollection(SaveCollectionRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await journal.CreateCollectionAsync(User.GetUserId(), request, ct));

    [HttpGet("collections/{id:guid}")]
    public Task<CollectionDetailDto> Collection(Guid id, CancellationToken ct) => journal.CollectionAsync(User.GetUserId(), id, ct);

    [HttpPut("collections/{id:guid}")]
    public Task<CollectionDto> UpdateCollection(Guid id, SaveCollectionRequest request, CancellationToken ct) =>
        journal.UpdateCollectionAsync(User.GetUserId(), id, request, ct);

    [HttpDelete("collections/{id:guid}")]
    public async Task<IActionResult> DeleteCollection(Guid id, CancellationToken ct)
    {
        await journal.DeleteCollectionAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    /// <summary>Add a place to a collection or update its private note.</summary>
    [HttpPut("collections/{id:guid}/places/{placeId:guid}")]
    public async Task<IActionResult> SavePlace(Guid id, Guid placeId, CollectionNoteRequest request, CancellationToken ct)
    {
        await journal.SavePlaceAsync(User.GetUserId(), id, placeId, request, ct);
        return NoContent();
    }

    [HttpDelete("collections/{id:guid}/places/{placeId:guid}")]
    public async Task<IActionResult> RemovePlace(Guid id, Guid placeId, CancellationToken ct)
    {
        await journal.RemovePlaceAsync(User.GetUserId(), id, placeId, ct);
        return NoContent();
    }

    [HttpGet("places/{placeId:guid}/saved-in")]
    public Task<IReadOnlyList<SavedInDto>> SavedIn(Guid placeId, CancellationToken ct) => journal.SavedInAsync(User.GetUserId(), placeId, ct);

    /// <summary>ST02: GPS within 300 m of the place, once per place per day (Vietnam time).</summary>
    [HttpPost("checkins")]
    public async Task<ActionResult<CheckInDto>> CheckIn(CheckInRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await journal.CheckInAsync(User.GetUserId(), request, ct));

    [HttpDelete("checkins/{id:guid}")]
    public async Task<IActionResult> DeleteCheckIn(Guid id, CancellationToken ct)
    {
        await journal.DeleteCheckInAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    [HttpGet("users/{userId:guid}/checkins")]
    [AllowAnonymous]
    public Task<CursorPage<CheckInDto>> Timeline(Guid userId, [FromQuery] string? cursor, [FromQuery] int limit = 20, CancellationToken ct = default) =>
        journal.TimelineAsync(userId, User.GetUserIdOrNull(), cursor, limit, ct);

    [HttpGet("users/{userId:guid}/footprints")]
    [AllowAnonymous]
    public Task<FootprintDto> Footprints(Guid userId, CancellationToken ct) => journal.FootprintsAsync(userId, User.GetUserIdOrNull(), ct);

    [HttpGet("users/{userId:guid}/stats")]
    [AllowAnonymous]
    public Task<JourneyStatsDto> Stats(Guid userId, [FromQuery] int? year, [FromQuery] int? month, CancellationToken ct) =>
        journal.StatsAsync(userId, User.GetUserIdOrNull(), year ?? TourV.Domain.Common.VietnamTime.Today(clock).Year, month, ct);

    /// <summary>ST04 shortcut for the signed-in user.</summary>
    [HttpGet("me/stats")]
    public Task<JourneyStatsDto> MyStats([FromQuery] int? year, [FromQuery] int? month, CancellationToken ct) =>
        Stats(User.GetUserId(), year, month, ct);
}
