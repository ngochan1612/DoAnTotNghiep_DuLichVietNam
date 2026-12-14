using System.ClientModel;
using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenAI;
using OpenAI.Chat;
using TourV.Application.Ai;

namespace TourV.Infrastructure.Llm;

/// <summary>
/// Llm:BaseUrl, Llm:ApiKey, Llm:Model. Defaults target Google Gemini through its OpenAI-compatible endpoint
/// (chốt 06/12/2026); the key is set with user-secrets in development and environment variables in production.
/// Ollama on this machine only needs other values (BaseUrl http://localhost:11434/v1, Model llama3.2:3b, ReasoningEffort "").
/// </summary>
public sealed class LlmOptions
{
    public const string Section = "Llm";
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta/openai/";
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "gemini-3.5-flash-lite";
    /// <summary>Ask the server for a JSON object (response_format json_object). Turn off if a provider rejects it:
    /// the prompts already ask for JSON only and the reply is parsed and retried either way.</summary>
    public bool JsonMode { get; set; } = true;
    public int TimeoutSeconds { get; set; } = 120;
    /// <summary>Low (0.1–0.2) so answers stick to the TourV data sent in the prompt.</summary>
    public float Temperature { get; set; } = 0.15f;
    /// <summary>Gemini 3 always "thinks" and the thinking tokens count against MaxOutputTokens.</summary>
    public int MaxOutputTokens { get; set; } = 4096;
    /// <summary>reasoning_effort sent to the server ("minimal", "low"…); empty = not sent (Ollama).</summary>
    public string? ReasoningEffort { get; set; } = "low";
}

/// <summary>
/// ILlmClient on top of the official OpenAI .NET library with a custom endpoint.
/// <list type="bullet">
/// <item>No Llm:ApiKey for a remote server (Gemini): fails at once with a clear message instead of a bare 400 from Google.</item>
/// <item>Errors carry the server message ("Please pass a valid API key", unknown parameter…), so AiRequestLogs.Error and the
/// API log say what went wrong.</item>
/// <item>A 400 that is not about the key, while optional parameters were sent (response_format json_object, reasoning_effort),
/// is retried once without them; later calls skip them too. The prompts ask for JSON only and the parsers take the text
/// between the first "{" and the last "}", so a reply in a markdown fence still parses.</item>
/// </list>
/// </summary>
public sealed class OpenAiLlmClient(IOptions<LlmOptions> options, ILogger<OpenAiLlmClient> logger) : ILlmClient
{
    private readonly Lazy<ChatClient> _client = new(() => new ChatClient(
        options.Value.Model,
        new ApiKeyCredential(string.IsNullOrWhiteSpace(options.Value.ApiKey) ? "none" : options.Value.ApiKey),
        new OpenAIClientOptions
        {
            Endpoint = new Uri(options.Value.BaseUrl),
            NetworkTimeout = TimeSpan.FromSeconds(options.Value.TimeoutSeconds),
        }));
    private volatile bool _skipJsonMode;
    private volatile bool _skipReasoningEffort;

    private ChatClient Client => _client.Value;

    public async Task<LlmReply> CompleteAsync(string system, IReadOnlyList<LlmMessage> messages, CancellationToken ct, bool json = true)
    {
        var chat = new List<ChatMessage> { new SystemChatMessage(system) };
        foreach (var m in messages)
            chat.Add(m.Role == "assistant" ? new AssistantChatMessage(m.Content) : new UserChatMessage(m.Content));

        var o = options.Value;
        if (LlmErrors.MissingKey(o)) throw new LlmCallException(LlmErrors.MissingKeyMessage(o));

        var useJson = json && o.JsonMode && !_skipJsonMode;
        var useReasoning = !string.IsNullOrWhiteSpace(o.ReasoningEffort) && !_skipReasoningEffort;
        ChatCompletion completion;
        try
        {
            completion = await CompleteWithTransientRetryAsync(chat, Settings(o, useJson, useReasoning), o.Model, ct);
        }
        catch (ClientResultException ex) when (ex.Status == 400 && (useJson || useReasoning))
        {
            var body = Body(ex);
            var unsup = LlmErrors.UnsupportedParameters(body);
            var dropJson = useJson && unsup.JsonMode;
            var dropReasoning = useReasoning && unsup.ReasoningEffort;
            if (!dropJson && !dropReasoning)
                throw new LlmCallException(LlmErrors.Describe(o.Model, ex.Status, body), ex);

            // Only disable the specific optional parameter(s) rejected by the provider, never on transient/content 400s.
            logger.LogWarning("LLM {Model} rejected optional parameters ({Error}); retrying without{Json}{Reasoning}",
                o.Model, LlmErrors.Describe(o.Model, ex.Status, body),
                dropJson ? " response_format" : "", dropReasoning ? " reasoning_effort" : "");
            try
            {
                completion = await CompleteWithTransientRetryAsync(chat, Settings(o, useJson && !dropJson, useReasoning && !dropReasoning), o.Model, ct);
                if (dropJson) _skipJsonMode = true;
                if (dropReasoning) _skipReasoningEffort = true;
            }
            catch (ClientResultException again)
            {
                throw new LlmCallException(LlmErrors.Describe(o.Model, again.Status, Body(again)), again);
            }
        }
        catch (ClientResultException ex)
        {
            throw new LlmCallException(LlmErrors.Describe(o.Model, ex.Status, Body(ex)), ex);
        }
        var text = string.Concat(completion.Content.Select(c => c.Text));
        var model = completion.Model ?? o.Model;
        if (completion.FinishReason == ChatFinishReason.Length)
        {
            logger.LogWarning("LLM {Model} reached MaxOutputTokens ({Max}); output ({Len} chars) may be truncated",
                model, o.MaxOutputTokens, text.Length);
            if (string.IsNullOrWhiteSpace(text))
                throw new LlmCallException($"{model}: reached MaxOutputTokens ({o.MaxOutputTokens}) with empty output (thinking tokens exhausted budget)");
        }
        return new LlmReply(text, model);
    }

    private async Task<ChatCompletion> CompleteWithTransientRetryAsync(
        IReadOnlyList<ChatMessage> chat, ChatCompletionOptions settings, string model, CancellationToken ct)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await Client.CompleteChatAsync(chat, settings, ct);
            }
            catch (ClientResultException ex) when (attempt < 2 && ex.Status is 429 or 503)
            {
                logger.LogWarning("LLM {Model} returned transient HTTP {Status}; retrying once after 1.2s", model, ex.Status);
                await Task.Delay(TimeSpan.FromMilliseconds(1200), ct);
            }
        }
    }

    private static ChatCompletionOptions Settings(LlmOptions o, bool useJson, bool useReasoning)
    {
        var settings = new ChatCompletionOptions { Temperature = o.Temperature, MaxOutputTokenCount = o.MaxOutputTokens };
        if (useJson) settings.ResponseFormat = ChatResponseFormat.CreateJsonObjectFormat();
#pragma warning disable OPENAI001 // reasoning_effort is marked experimental in the library; Gemini 3 accepts it
        if (useReasoning) settings.ReasoningEffortLevel = new ChatReasoningEffortLevel(o.ReasoningEffort!.Trim());
#pragma warning restore OPENAI001
        return settings;
    }

    private static string? Body(ClientResultException ex)
    {
        try
        {
            return ex.GetRawResponse()?.Content?.ToString();
        }
        catch (InvalidOperationException)
        {
            return null; // content not buffered
        }
    }
}

/// <summary>An LLM call that failed; the message says why (never contains the key).</summary>
public sealed class LlmCallException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>Readable LLM errors (pure, unit tested).</summary>
public static class LlmErrors
{
    /// <summary>A remote server (Gemini) needs a key; Ollama on this machine does not.</summary>
    public static bool MissingKey(LlmOptions o) =>
        string.IsNullOrWhiteSpace(o.ApiKey) && Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out var uri) && !uri.IsLoopback;

    public static string MissingKeyMessage(LlmOptions o) =>
        $"Llm:ApiKey is not set for {new Uri(o.BaseUrl).Host} (configure Llm:ApiKey via dotnet user-secrets or environment variables, then restart the API)";

    /// <summary>"gemini-3.5-flash-lite: HTTP 400 INVALID_ARGUMENT: Please pass a valid API key".</summary>
    public static string Describe(string model, int status, string? body)
    {
        var (code, message) = Read(body);
        var detail = string.Join(": ", new[] { code, message }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return $"{model}: HTTP {status}" + (detail.Length > 0 ? " " + detail : "");
    }

    /// <summary>Errors that a request without optional parameters would not fix.</summary>
    public static bool IsKeyProblem(string? body)
    {
        var (code, message) = Read(body);
        var text = (code + " " + message).ToLowerInvariant();
        return text.Contains("api key") || text.Contains("api_key") || text.Contains("unauthenticated") || text.Contains("permission_denied");
    }

    /// <summary>Detects which optional parameters (response_format, reasoning_effort) a provider rejected in HTTP 400.</summary>
    public static (bool JsonMode, bool ReasoningEffort) UnsupportedParameters(string? body)
    {
        if (string.IsNullOrWhiteSpace(body) || IsKeyProblem(body)) return (false, false);
        var (code, message) = Read(body);
        var text = (code + " " + message).ToLowerInvariant();
        var json = text.Contains("response_format") || text.Contains("json_object");
        var reasoning = text.Contains("reasoning_effort") || text.Contains("reasoning");
        if (json || reasoning) return (json, reasoning);
        var unknownParam = text.Contains("unknown name") || text.Contains("unrecognized")
            || text.Contains("unsupported parameter") || text.Contains("not supported");
        return (unknownParam, unknownParam);
    }

    /// <summary>Google answers [{"error":{...}}], OpenAI-style servers {"error":{...}}; anything else is kept as text.</summary>
    private static (string? Code, string? Message) Read(string? body)
    {
        if (string.IsNullOrWhiteSpace(body)) return (null, null);
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0 ? doc.RootElement[0] : doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("error", out var e))
            {
                if (e.ValueKind == JsonValueKind.String) return (null, e.GetString());
                if (e.ValueKind == JsonValueKind.Object)
                {
                    var code = e.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString()
                        : e.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
                    var message = e.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
                    return (code, message);
                }
            }
        }
        catch (JsonException)
        {
        }
        var plain = body.Trim();
        return (null, plain.Length > 200 ? plain[..200] : plain);
    }
}

/// <summary>Reads Llm/Prompts/{name}.txt next to the application (copied at build time).</summary>
public sealed class FilePromptStore : IPromptStore
{
    private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Llm", "Prompts");
    private readonly ConcurrentDictionary<string, string> _cache = new();

    public string Get(string name) => _cache.GetOrAdd(name, n =>
    {
        var path = Path.Combine(Folder, n + ".txt");
        if (!File.Exists(path)) throw new FileNotFoundException($"Prompt template not found: {path}");
        return File.ReadAllText(path).Trim();
    });
}
