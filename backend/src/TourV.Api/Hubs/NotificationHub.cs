using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using TourV.Application.Abstractions;
using TourV.Infrastructure.Identity;

namespace TourV.Api.Hubs;

/// <summary>
/// XH07: realtime notifications at /hubs/notifications. The app connects with its access token
/// (?access_token=... for WebSockets) and receives "notification" events.
/// </summary>
[Authorize]
public sealed class NotificationHub : Hub;

/// <summary>SignalR users are identified by the "sub" claim of the JWT.</summary>
public sealed class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection) => connection.User?.FindFirst(TourVClaims.UserId)?.Value;
}

public sealed class SignalRNotifier(IHubContext<NotificationHub> hub) : IRealtimeNotifier
{
    public const string EventName = "notification";

    public Task NotifyAsync(Guid userId, NotificationPayload payload, CancellationToken ct) =>
        hub.Clients.User(userId.ToString()).SendAsync(EventName, payload, ct);
}

/// <summary>AT02: live SOS updates at /hubs/sos ("sos" events) for the people alerted and the sender.</summary>
[Authorize]
public sealed class SosHub : Hub;

public sealed class SignalRSosRealtime(IHubContext<SosHub> hub) : TourV.Application.Safety.ISosRealtime
{
    public const string EventName = "sos";

    public Task SendAsync(IReadOnlyCollection<Guid> userIds, TourV.Application.Safety.SosUpdate update, CancellationToken ct) =>
        userIds.Count == 0 ? Task.CompletedTask : hub.Clients.Users(userIds.Select(u => u.ToString())).SendAsync(EventName, update, ct);
}
