using TourV.Domain.Social;

namespace TourV.Application.Abstractions;

public sealed record StoredImage(string Url, int Width, int Height);

/// <summary>XH08: a short video (at most 60 seconds), location metadata removed.</summary>
public sealed record StoredVideo(string Url, int DurationSeconds, int Width, int Height);

/// <summary>
/// Image upload (Cloudinary in production, local folder in development). Implementations must remove EXIF
/// (especially GPS) before storing the file.
/// </summary>
public interface IMediaStorage
{
    Task<StoredImage> SaveImageAsync(Stream content, string folder, CancellationToken ct);

    /// <summary>XH08: MP4/MOV only, at most 60 seconds; the location (GPS) written by the phone is removed first.</summary>
    Task<StoredVideo> SaveVideoAsync(Stream content, CancellationToken ct);

    /// <summary>True when the URL was produced by this storage (users cannot attach arbitrary URLs).</summary>
    bool IsOwnUrl(string url);
}

/// <summary>Payload pushed to the app (SignalR "notification" event and FCM data).</summary>
public sealed record NotificationPayload(
    Guid Id, NotificationType Type, string Text, Guid? ActorId, string? ActorName, string? ActorAvatarUrl,
    Guid? PostId, Guid? CommentId, Guid? TargetId, DateTime CreatedAt);

/// <summary>In-app realtime channel (SignalR hub /hubs/notifications).</summary>
public interface IRealtimeNotifier
{
    Task NotifyAsync(Guid userId, NotificationPayload payload, CancellationToken ct);
}

/// <summary>Push notification to the user's devices (Firebase Cloud Messaging).</summary>
public interface IPushSender
{
    Task SendAsync(IReadOnlyCollection<string> deviceTokens, string title, string body, IReadOnlyDictionary<string, string> data,
        CancellationToken ct);
}

public sealed record GoogleIdentity(string Subject, string Email, bool EmailVerified, string? Name, string? Picture);

/// <summary>TK02: validates a Google ID token issued for our client id. Null when invalid.</summary>
public interface IGoogleTokenValidator
{
    bool IsConfigured { get; }
    Task<GoogleIdentity?> ValidateAsync(string idToken, CancellationToken ct);
}
