using FluentAssertions;
using TourV.Application.Ai;
using TourV.Infrastructure.Llm;

namespace TourV.UnitTests.Ai;

/// <summary>Gemini through the OpenAI-compatible endpoint: readable errors, missing key, JSON in a markdown fence.</summary>
public class LlmClientTests
{
    private const string GoogleKeyError = """
        [{
          "error": {
            "code": 400,
            "message": "Please pass a valid API key",
            "status": "INVALID_ARGUMENT"
          }
        }
        ]
        """;

    [Fact]
    public void Google_error_body_becomes_a_readable_message()
    {
        LlmErrors.Describe("gemini-3.5-flash-lite", 400, GoogleKeyError)
            .Should().Be("gemini-3.5-flash-lite: HTTP 400 INVALID_ARGUMENT: Please pass a valid API key");
        LlmErrors.Describe("m", 400, """{"error":{"message":"Unknown name \"foo\"","type":"invalid_request_error"}}""")
            .Should().Be("m: HTTP 400 invalid_request_error: Unknown name \"foo\"");
        LlmErrors.Describe("m", 502, "Bad gateway").Should().Be("m: HTTP 502 Bad gateway");
        LlmErrors.Describe("m", 500, null).Should().Be("m: HTTP 500");
    }

    [Fact]
    public void Key_errors_are_not_retried_but_parameter_errors_are()
    {
        LlmErrors.IsKeyProblem(GoogleKeyError).Should().BeTrue();
        LlmErrors.IsKeyProblem("""[{"error":{"code":403,"message":"Method doesn't allow unregistered callers","status":"PERMISSION_DENIED"}}]""")
            .Should().BeTrue();
        LlmErrors.IsKeyProblem("""[{"error":{"code":400,"message":"Invalid JSON payload received. Unknown name \"reasoning_effort\"","status":"INVALID_ARGUMENT"}}]""")
            .Should().BeFalse();
        LlmErrors.IsKeyProblem(null).Should().BeFalse();

        // UnsupportedParameters scopes fallback to the specific rejected option and ignores transient/content 400s.
        LlmErrors.UnsupportedParameters("""[{"error":{"code":400,"message":"Invalid JSON payload received. Unknown name \"reasoning_effort\"","status":"INVALID_ARGUMENT"}}]""")
            .Should().Be((false, true));
        LlmErrors.UnsupportedParameters("""{"error":{"message":"response_format json_object is not supported","type":"invalid_request_error"}}""")
            .Should().Be((true, false));
        LlmErrors.UnsupportedParameters("""{"error":{"message":"Request payload size exceeds limit","type":"invalid_request_error"}}""")
            .Should().Be((false, false));
        LlmErrors.UnsupportedParameters(GoogleKeyError).Should().Be((false, false));
    }

    [Theory]
    [InlineData("https://generativelanguage.googleapis.com/v1beta/openai/", "", true)]
    [InlineData("https://generativelanguage.googleapis.com/v1beta/openai/", "  ", true)]
    [InlineData("https://generativelanguage.googleapis.com/v1beta/openai/", "some-key", false)]
    [InlineData("http://localhost:11434/v1", "", false)] // Ollama needs no key
    [InlineData("http://127.0.0.1:11434/v1", "", false)]
    public void A_remote_server_without_key_is_reported_before_calling_it(string baseUrl, string key, bool missing)
    {
        var o = new LlmOptions { BaseUrl = baseUrl, ApiKey = key };
        LlmErrors.MissingKey(o).Should().Be(missing);
        if (missing) LlmErrors.MissingKeyMessage(o).Should().Contain("Llm:ApiKey").And.Contain("generativelanguage.googleapis.com");
    }

    [Fact]
    public void Post_suggestion_in_a_markdown_fence_is_read()
    {
        const string reply = "```json\n{\"title\":\"Chiều ở Bảo tàng\",\"content\":\"Mình ghé bảo tàng buổi chiều.\",\"hashtags\":[\"#BaoTang\"]}\n```";
        var r = PostSuggestionParser.Parse(reply);
        r.Success.Should().BeTrue();
        r.Title.Should().Be("Chiều ở Bảo tàng");
        r.Hashtags.Should().Equal("#BaoTang");
    }
}
