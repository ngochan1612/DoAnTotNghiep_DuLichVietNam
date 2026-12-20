using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Ai;
using TourV.Application.Itineraries;
using TourV.Application.Recommendations;

namespace TourV.Api.Controllers;

/// <summary>AI01 place recommendations (formula), AI02 itinerary drafts and AI03 post writing help (Llama).</summary>
[ApiController]
[Route("api/v1")]
public sealed class AiController(IRecommendationService recommendations, IItineraryDraftService drafts, IPostWritingService postWriting,
    ITravelChatService chat) : ControllerBase
{
    /// <summary>CB01: travel chatbot answer from TourV data (the conversation stays on the phone; 30 messages per hour).</summary>
    [HttpPost("ai/chat")]
    public Task<ChatReplyDto> Chat(ChatRequest request, CancellationToken ct) => chat.ReplyAsync(User.GetUserId(), request, ct);

    /// <summary>AI03: title, short description and hashtags for a post about the tagged places (a suggestion, 10 per hour).</summary>
    [HttpPost("ai/post-suggestion/preview")]
    public async Task<IActionResult> PostPreview(PostSuggestionRequest request, CancellationToken ct) =>
        Ok(new { content = await postWriting.PreviewAsync(request, ct) });

    [HttpPost("ai/post-suggestion")]
    public Task<PostSuggestionDto> PostSuggestion(PostSuggestionRequest request, CancellationToken ct) =>
        postWriting.SuggestAsync(User.GetUserId(), request, ct);

    /// <summary>AI01: top N places with their score components S1..S5 and the reasons shown to the user.</summary>
    [HttpGet("recommendations/places")]
    public Task<IReadOnlyList<RecommendationDto>> Places([FromQuery] RecommendationQuery query, CancellationToken ct) =>
        recommendations.RecommendAsync(User.GetUserId(), query, ct);

    /// <summary>AI02: draft itinerary from Llama (not saved; limited to 10 per hour per user).</summary>
    [HttpPost("ai/itinerary-draft")]
    public Task<ItineraryDraftDto> Draft(ItineraryDraftRequest request, CancellationToken ct) => drafts.DraftAsync(User.GetUserId(), request, ct);

    /// <summary>AI02: the edited draft becomes an itinerary (Source = AI).</summary>
    [HttpPost("ai/itinerary-draft/save")]
    public async Task<ActionResult<ItineraryDto>> Save(SaveDraftRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await drafts.SaveAsync(User.GetUserId(), request, ct));
}
