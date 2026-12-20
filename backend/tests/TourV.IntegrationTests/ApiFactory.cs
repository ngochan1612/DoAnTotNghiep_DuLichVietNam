using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TourV.Infrastructure.Persistence;
using TourV.Application.Abstractions;

namespace TourV.IntegrationTests;

/// <summary>
/// Runs the real API against a new, explicitly named test database, retained after the test.
/// The database files are created in TOURV_SQL_DATA (default E:\DevTools\sqldata) so nothing lands on drive C.
/// Requires the SQLEXPRESS instance to be running (override with TOURV_SQL_SERVER).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly string Database = TestDatabaseName();
    private readonly string signingKey = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64));

    private static string TestDatabaseName()
    {
        var name = Environment.GetEnvironmentVariable("TOURV_TEST_DATABASE") ?? "";
        if (!Regex.IsMatch(name, @"\ATourV_Test_[A-Za-z0-9_]{1,48}\z"))
            throw new InvalidOperationException("Specify a new TourV_Test_ database for this fixture.");
        return name;
    }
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
    public static readonly string MediaDir = Environment.GetEnvironmentVariable("TOURV_TEST_MEDIA") ?? Path.Combine(DataDir, "..", "tmp", TestDatabaseName(), "test-media");

    private static string ConnectionString(string db) => new SqlConnectionStringBuilder
    {
        DataSource = SqlServer, InitialCatalog = db, IntegratedSecurity = true, TrustServerCertificate = true
    }.ConnectionString;

    public void ConfigureIsolatedSql(IWebHostBuilder builder)
    {
        builder.UseSetting("Seed:AdminEmail", "");
        builder.UseSetting("Seed:AdminPassword", "");
        builder.UseSetting("Seed:Demo:Enabled", "false");
        builder.UseSetting("Seed:Demo:TopUpAdmin", "false");
        builder.ConfigureServices(s =>
        {
            s.RemoveAll<IEmailSender>();
            s.AddSingleton<IEmailSender>(Emails);
            s.RemoveAll<IPushSender>();
            s.AddSingleton<IPushSender, TestPushSender>();
        });
        builder.UseSetting("ConnectionStrings:Default", ConnectionString(Database));
        builder.ConfigureServices(services => services.ConfigureDbContext<AppDbContext>((sp, options) =>
        {
            var configured = sp.GetRequiredService<IConfiguration>().GetConnectionString("Default");
            if (configured != ConnectionString(Database))
                throw new InvalidOperationException("Host configuration does not match the isolated test target.");
            options.AddInterceptors(new TestSqlGuard(SqlServer, Database));
        }));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        ConfigureIsolatedSql(builder);
        builder.UseSetting("Jwt:Key", signingKey);
        builder.UseSetting("Seed:RunOnStartup", "true");
        builder.UseSetting("Media:LocalPath", MediaDir);
        // the seasons draft would add hazard seasons to the provinces used by the season tests
        builder.UseSetting("Seed:Seasons", "false");
        // the hand-written sample accounts and posts (data/seed/sample-posts.json) would show up in feeds and searches
        builder.UseSetting("Seed:Samples:Enabled", "false");
        builder.ConfigureServices(s =>
        {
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
        await VerifyTargetAsync(conn, "master");
        var sql = $"""
            IF DB_ID('{Database}') IS NOT NULL
                THROW 50001, 'Test database already exists. Choose a new test name.', 1;
            CREATE DATABASE [{Database}]
                ON (NAME = N'{Database}', FILENAME = N'{Path.Combine(DataDir, Database + ".mdf")}')
                LOG ON (NAME = N'{Database}_log', FILENAME = N'{Path.Combine(DataDir, Database + "_log.ldf")}');
            """;
        if (Environment.GetEnvironmentVariable("TOURV_SQL_DEFAULT_FILES") == "true")
            sql = $"IF DB_ID(N'{Database}') IS NOT NULL THROW 50001, 'Test database already exists.', 1; CREATE DATABASE [{Database}];";
        await using var cmd = new SqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
        await using var target = new SqlConnection(ConnectionString(Database));
        await target.OpenAsync();
        await VerifyTargetAsync(target, Database);
    }

    private static async Task VerifyTargetAsync(SqlConnection connection, string expectedDatabase)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')), DB_NAME()";
        using var reader = await cmd.ExecuteReaderAsync();
        var expectedServer = SqlServer.StartsWith(@".\", StringComparison.Ordinal)
            ? Environment.MachineName + SqlServer[1..] : SqlServer;
        if (!await reader.ReadAsync() || !string.Equals(reader.GetString(0), expectedServer, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(reader.GetString(1), expectedDatabase, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Connected SQL Server or database differs from the requested test target.");
    }

    Task IAsyncLifetime.DisposeAsync() => Task.CompletedTask;
}

internal sealed class TestPushSender : IPushSender
{
    public Task SendAsync(IReadOnlyCollection<string> deviceTokens, string title, string body,
        IReadOnlyDictionary<string, string> data, CancellationToken ct) => Task.CompletedTask;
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
