namespace TourV.Application.Ai;

public sealed record LlmMessage(string Role, string Content)
{
    public static LlmMessage User(string text) => new("user", text);
    public static LlmMessage Assistant(string text) => new("assistant", text);
}

public sealed record LlmReply(string Text, string Model);

/// <summary>
/// An LLM behind an OpenAI-compatible API: Google Gemini by default (chốt 06/12/2026), Ollama on this machine as an option.
/// Only the backend calls it; the API key never reaches the app.
/// </summary>
public interface ILlmClient
{
    /// <param name="json">
    /// Ask the server for a JSON object (AI02, AI03). False for plain text (CB01 chatbot); the JSON mode of the config
    /// (Llm:JsonMode) can still turn JSON off for every call.
    /// </param>
    Task<LlmReply> CompleteAsync(string system, IReadOnlyList<LlmMessage> messages, CancellationToken ct, bool json = true);
}

/// <summary>Prompt templates kept in Infrastructure/Llm/Prompts/*.txt, never hard-coded.</summary>
public interface IPromptStore
{
    string Get(string name);
}

public static class PromptTemplate
{
    /// <summary>Written for every empty field of the place data sent to the model (opening hours, price, rating…),
    /// so it never has to guess what a missing value means.</summary>
    public const string NoData = "Chưa có dữ liệu";

    /// <summary>Replaces {{key}} placeholders.</summary>
    public static string Fill(string template, IReadOnlyDictionary<string, string> values) =>
        values.Aggregate(template, (text, kv) => text.Replace("{{" + kv.Key + "}}", kv.Value, StringComparison.Ordinal));
}
