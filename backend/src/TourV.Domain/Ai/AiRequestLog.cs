using TourV.Domain.Common;

namespace TourV.Domain.Ai;

/// <summary>What an AI request was for (stored in <see cref="AiRequestLog.Kind"/>).</summary>
public static class AiKinds
{
    /// <summary>AI02 itinerary draft.</summary>
    public const string Itinerary = "itinerary";
    /// <summary>AI03 help writing a post.</summary>
    public const string Post = "post";
    /// <summary>CB01 travel chatbot (one message = one request).</summary>
    public const string Chat = "chat";
}

/// <summary>
/// One AI request (AI02, AI03, CB01): used for the per-user rate limit and for the evaluation chapter
/// (response time, success rate, share of valid JSON). No prompt or personal data is stored.
/// </summary>
public class AiRequestLog : Entity
{
    /// <summary>Itinerary drafts and post help: 10 per hour per user.</summary>
    public const int MaxPerHour = 10;
    /// <summary>A conversation needs more turns: 30 chatbot messages per hour per user.</summary>
    public const int MaxChatPerHour = 30;

    public static int LimitPerHour(string kind) => kind == AiKinds.Chat ? MaxChatPerHour : MaxPerHour;

    /// <summary>All AI features share one budget per user: 30 calls per hour in total.</summary>
    public const int MaxTotalPerHour = 30;

    public Guid UserId { get; set; }
    public string Kind { get; set; } = AiKinds.Itinerary;
    public string Model { get; set; } = string.Empty;
    public int LatencyMs { get; set; }
    public int Attempts { get; set; }
    public bool Success { get; set; }
    /// <summary>The first answer was valid JSON with the expected schema.</summary>
    public bool JsonValidFirstTry { get; set; }
    public int ItemsReturned { get; set; }
    /// <summary>placeIds removed because they were not in the list sent to the model.</summary>
    public int ItemsRemoved { get; set; }
    public string? Error { get; set; }
}
