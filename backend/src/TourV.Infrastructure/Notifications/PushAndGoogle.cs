using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth;
using Google.Apis.Auth.OAuth2;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
#pragma warning disable CS0618 // MulticastMessage.Tokens: registration tokens are still the documented way for FCM HTTP v1
using TourV.Application.Abstractions;

namespace TourV.Infrastructure.Notifications;

/// <summary>Firebase Cloud Messaging through the Firebase Admin SDK (credential file from Firebase:CredentialPath).</summary>
public sealed class FcmPushSender(IConfiguration config, ILogger<FcmPushSender> logger) : IPushSender
{
    private static readonly Lock Gate = new();
    private FirebaseMessaging? _messaging;

    private FirebaseMessaging? Messaging()
    {
        if (_messaging is not null) return _messaging;
        var path = config["Firebase:CredentialPath"];
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        lock (Gate)
        {
            var app = FirebaseApp.DefaultInstance ?? FirebaseApp.Create(new AppOptions
            {
                Credential = CredentialFactory.FromFile<ServiceAccountCredential>(path).ToGoogleCredential(),
            });
            return _messaging = FirebaseMessaging.GetMessaging(app);
        }
    }

    public async Task SendAsync(IReadOnlyCollection<string> deviceTokens, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct)
    {
        var messaging = Messaging();
        if (messaging is null)
        {
            logger.LogInformation("FCM not configured, push skipped: {Title} - {Body}", title, body);
            return;
        }
        var message = new MulticastMessage
        {
            Tokens = deviceTokens.ToList(), // registration tokens from firebase_messaging
            Notification = new Notification { Title = title, Body = body },
            Data = data,
            Android = new AndroidConfig { Priority = data.TryGetValue("type", out var t) && t.StartsWith("Sos") ? Priority.High : Priority.Normal },
        };
        var result = await messaging.SendEachForMulticastAsync(message, ct);
        if (result.FailureCount > 0)
            logger.LogWarning("FCM: {Failures}/{Total} messages failed", result.FailureCount, deviceTokens.Count);
    }
}

/// <summary>Used by the admin site (no SignalR hub there): notifications are stored and pushed, not sent live.</summary>
public sealed class NoRealtimeNotifier : IRealtimeNotifier
{
    public Task NotifyAsync(Guid userId, NotificationPayload payload, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>TK02: validates Google ID tokens for the configured client id(s) (Google:ClientId, comma separated).</summary>
public sealed class GoogleTokenValidator(IConfiguration config, ILogger<GoogleTokenValidator> logger) : IGoogleTokenValidator
{
    private string[] Audiences => (config["Google:ClientId"] ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public bool IsConfigured => Audiences.Length > 0;

    public async Task<GoogleIdentity?> ValidateAsync(string idToken, CancellationToken ct)
    {
        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken,
                new GoogleJsonWebSignature.ValidationSettings { Audience = Audiences });
            return new GoogleIdentity(payload.Subject, payload.Email, payload.EmailVerified, payload.Name, payload.Picture);
        }
        catch (InvalidJwtException ex)
        {
            logger.LogInformation("Invalid Google ID token: {Message}", ex.Message);
            return null;
        }
    }
}
