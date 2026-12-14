using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Itineraries;

namespace TourV.Api.Controllers;

/// <summary>
/// Group collaboration (decided 2026-12-13): meetup pin, discussion / notes, quick polls, shared checklist. REST only, members only
/// (outsiders get 404 like /groups/{id}/expenses).
/// </summary>
[ApiController]
[Route("api/v1/groups/{groupId:guid}")]
public sealed class GroupCollaborationController(IGroupCollaborationService collab) : ControllerBase
{
    // Meetup pin (leader only). The current pin is part of GET /groups/{id}.
    [HttpPut("meetup")]
    public Task<GroupMeetupDto> SetMeetup(Guid groupId, SaveMeetupRequest request, CancellationToken ct) =>
        collab.SetMeetupAsync(User.GetUserId(), groupId, request, ct);

    [HttpDelete("meetup")]
    public async Task<IActionResult> ClearMeetup(Guid groupId, CancellationToken ct)
    {
        await collab.ClearMeetupAsync(User.GetUserId(), groupId, ct);
        return NoContent();
    }

    // Polls
    [HttpGet("polls")]
    public Task<IReadOnlyList<GroupPollDto>> Polls(Guid groupId, CancellationToken ct) => collab.ListPollsAsync(User.GetUserId(), groupId, ct);

    [HttpPost("polls")]
    public async Task<ActionResult<GroupPollDto>> CreatePoll(Guid groupId, CreatePollRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await collab.CreatePollAsync(User.GetUserId(), groupId, request, ct));

    [HttpPost("polls/{pollId:guid}/vote")]
    public Task<GroupPollDto> Vote(Guid groupId, Guid pollId, VotePollRequest request, CancellationToken ct) =>
        collab.VoteAsync(User.GetUserId(), groupId, pollId, request, ct);

    [HttpPost("polls/{pollId:guid}/close")]
    public Task<GroupPollDto> ClosePoll(Guid groupId, Guid pollId, CancellationToken ct) =>
        collab.ClosePollAsync(User.GetUserId(), groupId, pollId, ct);

    [HttpDelete("polls/{pollId:guid}")]
    public async Task<IActionResult> DeletePoll(Guid groupId, Guid pollId, CancellationToken ct)
    {
        await collab.DeletePollAsync(User.GetUserId(), groupId, pollId, ct);
        return NoContent();
    }

    // Shared checklist
    [HttpGet("checklist")]
    public Task<GroupChecklistDto> Checklist(Guid groupId, CancellationToken ct) => collab.ChecklistAsync(User.GetUserId(), groupId, ct);

    [HttpPost("checklist")]
    public async Task<ActionResult<GroupChecklistDto>> AddItem(Guid groupId, SaveChecklistItemRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await collab.AddChecklistItemAsync(User.GetUserId(), groupId, request, ct));

    [HttpPut("checklist/{itemId:guid}")]
    public Task<GroupChecklistDto> UpdateItem(Guid groupId, Guid itemId, SaveChecklistItemRequest request, CancellationToken ct) =>
        collab.UpdateChecklistItemAsync(User.GetUserId(), groupId, itemId, request, ct);

    [HttpPut("checklist/{itemId:guid}/assignee")]
    public Task<GroupChecklistDto> Assign(Guid groupId, Guid itemId, AssignChecklistItemRequest request, CancellationToken ct) =>
        collab.AssignChecklistItemAsync(User.GetUserId(), groupId, itemId, request, ct);

    [HttpPut("checklist/{itemId:guid}/done")]
    public Task<GroupChecklistDto> SetDone(Guid groupId, Guid itemId, SetChecklistDoneRequest request, CancellationToken ct) =>
        collab.SetChecklistItemDoneAsync(User.GetUserId(), groupId, itemId, request, ct);

    [HttpDelete("checklist/{itemId:guid}")]
    public Task<GroupChecklistDto> DeleteItem(Guid groupId, Guid itemId, CancellationToken ct) =>
        collab.DeleteChecklistItemAsync(User.GetUserId(), groupId, itemId, ct);

    // Discussion / notes (REST only: the app pulls to refresh)
    [HttpGet("messages")]
    public Task<GroupMessagesDto> Messages(Guid groupId, [FromQuery] string? cursor, [FromQuery] int limit, CancellationToken ct) =>
        collab.MessagesAsync(User.GetUserId(), groupId, cursor, limit, ct);

    [HttpPost("messages")]
    public async Task<ActionResult<GroupMessageDto>> PostMessage(Guid groupId, PostGroupMessageRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await collab.PostMessageAsync(User.GetUserId(), groupId, request, ct));

    [HttpPut("messages/{messageId:guid}/pin")]
    public Task<GroupMessageDto> PinMessage(Guid groupId, Guid messageId, PinGroupMessageRequest request, CancellationToken ct) =>
        collab.PinMessageAsync(User.GetUserId(), groupId, messageId, request, ct);

    [HttpDelete("messages/{messageId:guid}")]
    public async Task<IActionResult> DeleteMessage(Guid groupId, Guid messageId, CancellationToken ct)
    {
        await collab.DeleteMessageAsync(User.GetUserId(), groupId, messageId, ct);
        return NoContent();
    }
}
