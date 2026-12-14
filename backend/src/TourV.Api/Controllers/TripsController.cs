using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Itineraries;

namespace TourV.Api.Controllers;

/// <summary>ST05 itineraries with route optimisation; NH02 group itineraries use the same endpoints.</summary>
[ApiController]
[Route("api/v1/itineraries")]
public sealed class ItinerariesController(IItineraryService itineraries, IItineraryWeatherService weather,
    IItineraryLodgingService lodging, TourV.Application.Seasons.ISeasonService seasons) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<ItinerarySummaryDto>> List(CancellationToken ct) => itineraries.ListAsync(User.GetUserId(), ct);

    [HttpPost]
    public async Task<ActionResult<ItineraryDto>> Create(CreateItineraryRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await itineraries.CreateAsync(User.GetUserId(), request, ct));

    [HttpGet("{id:guid}")]
    public Task<ItineraryDto> Get(Guid id, CancellationToken ct) => itineraries.GetAsync(User.GetUserId(), id, ct);

    [HttpPut("{id:guid}")]
    public Task<ItineraryDto> Update(Guid id, UpdateItineraryRequest request, CancellationToken ct) =>
        itineraries.UpdateAsync(User.GetUserId(), id, request, ct);

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await itineraries.DeleteAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/days")]
    public Task<ItineraryDto> AddDay(Guid id, CancellationToken ct) => itineraries.AddDayAsync(User.GetUserId(), id, ct);

    [HttpDelete("{id:guid}/days/{dayId:guid}")]
    public Task<ItineraryDto> DeleteDay(Guid id, Guid dayId, CancellationToken ct) => itineraries.DeleteDayAsync(User.GetUserId(), id, dayId, ct);

    [HttpPost("{id:guid}/days/{dayId:guid}/items")]
    public Task<ItineraryDto> AddItem(Guid id, Guid dayId, AddItemRequest request, CancellationToken ct) =>
        itineraries.AddItemAsync(User.GetUserId(), id, dayId, request, ct);

    [HttpPut("{id:guid}/days/{dayId:guid}/order")]
    public Task<ItineraryDto> Reorder(Guid id, Guid dayId, ReorderRequest request, CancellationToken ct) =>
        itineraries.ReorderAsync(User.GetUserId(), id, dayId, request, ct);

    [HttpPut("{id:guid}/items/{itemId:guid}")]
    public Task<ItineraryDto> UpdateItem(Guid id, Guid itemId, UpdateItemRequest request, CancellationToken ct) =>
        itineraries.UpdateItemAsync(User.GetUserId(), id, itemId, request, ct);

    [HttpDelete("{id:guid}/items/{itemId:guid}")]
    public Task<ItineraryDto> DeleteItem(Guid id, Guid itemId, CancellationToken ct) => itineraries.DeleteItemAsync(User.GetUserId(), id, itemId, ct);

    /// <summary>ST05: best visiting order of one day (apply = save the order and planned times).</summary>
    [HttpPost("{id:guid}/optimize")]
    public Task<OptimizeResultDto> Optimize(Guid id, OptimizeRequest request, CancellationToken ct) =>
        itineraries.OptimizeAsync(User.GetUserId(), id, request, ct);

    /// <summary>
    /// Weather warnings for the stops of the next 5 days (rain, heavy rain, thunderstorm, heat) with a drier time for
    /// outdoor stops. 503 when the weather service is not available.
    /// </summary>
    [HttpGet("{id:guid}/weather")]
    public Task<ItineraryWeatherDto> Weather(Guid id, CancellationToken ct) => weather.GetAsync(User.GetUserId(), id, ct);

    /// <summary>
    /// Same weather for an AI02 draft that is not saved yet (it stays on the phone): days with their date and the stops
    /// (placeId, estimated time, stay) in the current order. Stops are identified by placeId in the answer.
    /// </summary>
    [HttpPost("weather/preview")]
    public Task<ItineraryWeatherDto> WeatherPreview(WeatherPreviewRequest request, CancellationToken ct) => weather.PreviewAsync(request, ct);

    /// <summary>
    /// LT01: places to stay near the stops of each day, ranked from community ratings and room prices (no AI).
    /// maxPrice: room price limit per night in VND (places without enough price reports stay).
    /// </summary>
    [HttpGet("{id:guid}/lodging")]
    public Task<ItineraryLodgingDto> Lodging(Guid id, [FromQuery] long? maxPrice, CancellationToken ct) =>
        lodging.GetAsync(User.GetUserId(), id, maxPrice, ct);

    /// <summary>MU06: hazard seasons (storms, floods...) of the itinerary's provinces during its months.</summary>
    [HttpGet("{id:guid}/hazards")]
    public async Task<IReadOnlyList<TourV.Application.Seasons.SeasonSummaryDto>> Hazards(Guid id, CancellationToken ct)
    {
        var it = await itineraries.GetAsync(User.GetUserId(), id, ct);
        var provinces = it.Days.SelectMany(d => d.Items).Select(i => i.Place.ProvinceId).OfType<int>().Distinct().ToList();
        var months = it.Days.Select(d => d.Date.Month).Distinct().ToList();
        return await seasons.HazardsAsync(provinces, months, ct);
    }

    /// <summary>P2: copy an itinerary I can see (public, mine or of my group) into a new private one of mine.</summary>
    [HttpPost("{id:guid}/copy")]
    public async Task<ActionResult<ItineraryDto>> Copy(Guid id, CopyItineraryRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await itineraries.CopyAsync(User.GetUserId(), id, request, ct));
}

/// <summary>ST06: itineraries shown on a profile.</summary>
[ApiController]
[Route("api/v1/users")]
public sealed class UserItinerariesController(IItineraryService itineraries) : ControllerBase
{
    [HttpGet("{id:guid}/itineraries")]
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    public Task<IReadOnlyList<ItinerarySummaryDto>> OfUser(Guid id, CancellationToken ct) =>
        itineraries.OfUserAsync(id, User.GetUserIdOrNull(), ct);
}

/// <summary>NH01 trip groups.</summary>
[ApiController]
[Route("api/v1/groups")]
public sealed class GroupsController(IGroupService groups) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<GroupSummaryDto>> List(CancellationToken ct) => groups.ListAsync(User.GetUserId(), ct);

    [HttpPost]
    public async Task<ActionResult<GroupDetailDto>> Create(SaveGroupRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await groups.CreateAsync(User.GetUserId(), request, ct));

    [HttpGet("{id:guid}")]
    public Task<GroupDetailDto> Get(Guid id, CancellationToken ct) => groups.GetAsync(User.GetUserId(), id, ct);

    [HttpPut("{id:guid}")]
    public Task<GroupDetailDto> Update(Guid id, SaveGroupRequest request, CancellationToken ct) => groups.UpdateAsync(User.GetUserId(), id, request, ct);

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        await groups.DeleteAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/invites")]
    public Task<InviteDto> Invite(Guid id, CreateInviteRequest request, CancellationToken ct) => groups.CreateInviteAsync(User.GetUserId(), id, request, ct);

    [HttpPost("join")]
    public Task<GroupDetailDto> Join(JoinGroupRequest request, CancellationToken ct) => groups.JoinAsync(User.GetUserId(), request, ct);

    /// <summary>Friends of the leader who are not in the group yet (chốt 06/12/2026).</summary>
    [HttpGet("{id:guid}/friends")]
    public Task<IReadOnlyList<InvitableFriendDto>> InvitableFriends(Guid id, CancellationToken ct) =>
        groups.InvitableFriendsAsync(User.GetUserId(), id, ct);

    [HttpPost("{id:guid}/friend-invites")]
    public async Task<IActionResult> InviteFriend(Guid id, InviteFriendRequest request, CancellationToken ct)
    {
        await groups.InviteFriendAsync(User.GetUserId(), id, request, ct);
        return NoContent();
    }

    /// <summary>Open invites from friends, answered with accept / decline.</summary>
    [HttpGet("invites")]
    public Task<IReadOnlyList<GroupMemberInviteDto>> MyInvites(CancellationToken ct) => groups.MyInvitesAsync(User.GetUserId(), ct);

    [HttpPost("invites/{inviteId:guid}/accept")]
    public async Task<GroupDetailDto> AcceptInvite(Guid inviteId, CancellationToken ct) =>
        (await groups.RespondInviteAsync(User.GetUserId(), inviteId, accept: true, ct))!;

    [HttpPost("invites/{inviteId:guid}/decline")]
    public async Task<IActionResult> DeclineInvite(Guid inviteId, CancellationToken ct)
    {
        await groups.RespondInviteAsync(User.GetUserId(), inviteId, accept: false, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/leave")]
    public async Task<IActionResult> Leave(Guid id, CancellationToken ct)
    {
        await groups.LeaveAsync(User.GetUserId(), id, ct);
        return NoContent();
    }

    [HttpDelete("{id:guid}/members/{userId:guid}")]
    public Task<GroupDetailDto> RemoveMember(Guid id, Guid userId, CancellationToken ct) => groups.RemoveMemberAsync(User.GetUserId(), id, userId, ct);

    [HttpPut("{id:guid}/members/{userId:guid}/leader")]
    public Task<GroupDetailDto> MakeLeader(Guid id, Guid userId, CancellationToken ct) => groups.MakeLeaderAsync(User.GetUserId(), id, userId, ct);
}
