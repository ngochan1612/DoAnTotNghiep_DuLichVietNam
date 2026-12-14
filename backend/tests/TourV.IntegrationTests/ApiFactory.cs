using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TourV.Application.Abstractions;

namespace TourV.IntegrationTests;

/// <summary>
/// Runs the real API against a throw-away SQL Server database (TourV_IntegrationTests).
/// The database files are created in TOURV_SQL_DATA (default E:\DevTools\sqldata) so nothing lands on drive C.
/// Requires the SQLEXPRESS instance to be running (override with TOURV_SQL_SERVER).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private const string Database = "TourV_IntegrationTests";
    private static readonly string SqlServer = Environment.GetEnvironmentVariable("TOURV_SQL_SERVER") ?? @".\SQLEXPRESS";
    private static readonly string DataDir = Environment.GetEnvironmentVariable("TOURV_SQL_DATA") ?? @"E:\DevTools\sqldata";

    static ApiFactory()
    {
        // Read while services are registered (before UseSetting applies): tests call the SOS jobs directly.
        Environment.SetEnvironmentVariable("Hangfire__Enabled", "false");
    }

    public CapturingEmailSender Emails { get; } = new();
    public FakeLlmClient Llm { get; } = new();
    public FakeWeatherClient Weather { get; } = new();
    public FakeGoogleTokenValidator Google { get; } = new();
    public static readonly string MediaDir = Path.Combine(DataDir, "..", "tmp", "test-media");

    private static string ConnectionString(string db) =>
        $"Server={SqlServer};Database={db};Trusted_Connection=True;TrustServerCertificate=True";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString(Database));
        builder.UseSetting("Jwt:Key", "integration-tests-signing-key-0123456789abcdef");
        builder.UseSetting("Seed:RunOnStartup", "true");
        builder.UseSetting("Media:LocalPath", MediaDir);
        // the seasons draft would add hazard seasons to the provinces used by the season tests
        builder.UseSetting("Seed:Seasons", "false");
        // the hand-written sample accounts and posts (data/seed/sample-posts.json) would show up in feeds and searches
        builder.UseSetting("Seed:Samples:Enabled", "false");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<IEmailSender>();
            s.AddSingleton<IEmailSender>(Emails);
            s.RemoveAll<TourV.Application.Ai.ILlmClient>();
            s.AddSingleton<TourV.Application.Ai.ILlmClient>(Llm);
            s.RemoveAll<TourV.Application.Places.IWeatherClient>();
            s.AddSingleton<TourV.Application.Places.IWeatherClient>(Weather);
            s.RemoveAll<IGoogleTokenValidator>();
            s.AddSingleton<IGoogleTokenValidator>(Google);
        });
    }

    public async Task InitializeAsync()
    {
        await using var conn = new SqlConnection(ConnectionString("master"));
        await conn.OpenAsync();
        var sql = $"""
            IF DB_ID('{Database}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{Database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{Database}];
            END
            CREATE DATABASE [{Database}]
                ON (NAME = N'{Database}', FILENAME = N'{Path.Combine(DataDir, Database + ".mdf")}')
                LOG ON (NAME = N'{Database}_log', FILENAME = N'{Path.Combine(DataDir, Database + "_log.ldf")}');
            """;
        await using var cmd = new SqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;
}

public sealed partial class CapturingEmailSender : IEmailSender
{
    private readonly List<(string To, string Body)> _sent = new();
    private readonly HashSet<string> _failNext = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The next email to this address fails, like a mail server that is down or rejects the login.</summary>
    public void FailNextFor(string email)
    {
        lock (_sent) _failNext.Add(email);
    }

    public Task SendAsync(string toEmail, string subject, string body, CancellationToken ct)
    {
        lock (_sent)
        {
            if (_failNext.Remove(toEmail)) throw new InvalidOperationException("SMTP server unavailable (test)");
            _sent.Add((toEmail, body));
        }
        return Task.CompletedTask;
    }

    public int CountFor(string email)
    {
        lock (_sent) return _sent.Count(m => m.To.Equals(email, StringComparison.OrdinalIgnoreCase));
    }

    public string LastCodeFor(string email)
    {
        lock (_sent)
        {
            var body = _sent.Last(m => m.To.Equals(email, StringComparison.OrdinalIgnoreCase)).Body;
            return SixDigits().Match(body).Value;
        }
    }

    [GeneratedRegex(@"\b\d{6}\b")]
    private static partial Regex SixDigits();
}

/// <summary>All API test classes share one factory: they use the same database, so they must not run in parallel.</summary>
[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}

/// <summary>Stands in for OpenWeather: no forecast (like a missing API key) unless a test sets <see cref="Respond"/>.</summary>
public sealed class FakeWeatherClient : TourV.Application.Places.IWeatherClient
{
    public Func<double, double, IReadOnlyList<TourV.Application.Places.ForecastSlot>?>? Respond { get; set; }

    public Task<IReadOnlyList<TourV.Application.Places.ForecastSlot>?> GetForecastAsync(double latitude, double longitude, CancellationToken ct) =>
        Task.FromResult(Respond?.Invoke(latitude, longitude));
}

/// <summary>Stands in for Google OAuth validation: configured only when a test assigns <see cref="Respond"/>.</summary>
public sealed class FakeGoogleTokenValidator : IGoogleTokenValidator
{
    public Func<string, GoogleIdentity?>? Respond { get; set; }
    public bool IsConfigured => Respond is not null;

    public Task<GoogleIdentity?> ValidateAsync(string idToken, CancellationToken ct) =>
        Task.FromResult(Respond?.Invoke(idToken));
}

/// <summary>Stands in for Llama: answers come from a queue filled by the test.</summary>
public sealed class FakeLlmClient : TourV.Application.Ai.ILlmClient
{
    private readonly Queue<string> _answers = new();
    public List<(string System, IReadOnlyList<TourV.Application.Ai.LlmMessage> Messages, bool Json)> Calls { get; } = [];

    public void Enqueue(params string[] answers)
    {
        lock (_answers) foreach (var a in answers) _answers.Enqueue(a);
    }

    public Task<TourV.Application.Ai.LlmReply> CompleteAsync(string system, IReadOnlyList<TourV.Application.Ai.LlmMessage> messages, CancellationToken ct,
        bool json = true)
    {
        lock (_answers)
        {
            Calls.Add((system, messages.ToList(), json));
            if (_answers.Count == 0) throw new HttpRequestException("Fake LLM: no answer queued");
            return Task.FromResult(new TourV.Application.Ai.LlmReply(_answers.Dequeue(), "fake-llama"));
        }
    }
}
