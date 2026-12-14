namespace TourV.Application.Ai;

/// <summary>
/// What an AI service sent to the model on this call: the candidate places (RAG top-K), their reference prices and the
/// area it understood. Only the evaluation tool (evaluate-ai-quality) turns it on, in memory, for the current async flow;
/// nothing is stored and the app never sees it. Lets the evaluation measure Recall@K and check numbers in answers.
/// </summary>
public sealed class AiTrace
{
    private static readonly AsyncLocal<AiTrace?> Slot = new();

    /// <summary>The trace of the running evaluation case, null in normal use (the services then skip recording).</summary>
    public static AiTrace? Current => Slot.Value;

    /// <summary>Starts a trace for the calls made after this point in the same async flow.</summary>
    public static AiTrace Begin() => Slot.Value = new AiTrace();

    public static void End() => Slot.Value = null;

    /// <summary>Places listed in the prompt, in prompt order.</summary>
    public List<Guid> Candidates { get; } = [];
    /// <summary>Reference prices (đồng) printed in the prompt.</summary>
    public Dictionary<Guid, long> Prices { get; } = [];
    /// <summary>Area the chatbot understood ("Đà Lạt", "Lâm Đồng"…); null when none.</summary>
    public string? Area { get; set; }
    /// <summary>False when the answer was a fixed one (no data) and the model was not called.</summary>
    public bool ModelCalled { get; set; }
}
