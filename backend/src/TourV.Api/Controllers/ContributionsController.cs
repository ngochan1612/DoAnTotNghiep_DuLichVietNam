using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Social;

namespace TourV.Api.Controllers;

/// <summary>Badges and the contributor leaderboard (decided 2026-12-06).</summary>
[ApiController]
[Route("api/v1")]
public sealed class ContributionsController(IContributionService contributions) : ControllerBase
{
    /// <summary>Badge levels and contribution counts. Another user's check-ins count only when Public.</summary>
    [HttpGet("users/{id:guid}/badges")]
    [AllowAnonymous]
    public Task<UserBadgesDto> Badges(Guid id, CancellationToken ct) => contributions.BadgesAsync(id, User.GetUserIdOrNull(), ct);

    /// <summary>Top 20 contributors of a province (or the whole country), over the last 30 days or all time.</summary>
    [HttpGet("leaderboard")]
    [AllowAnonymous]
    public Task<LeaderboardDto> Leaderboard([FromQuery] int? provinceId, [FromQuery] LeaderboardPeriod period, CancellationToken ct) =>
        contributions.LeaderboardAsync(User.GetUserIdOrNull(), provinceId, period, ct);
}
