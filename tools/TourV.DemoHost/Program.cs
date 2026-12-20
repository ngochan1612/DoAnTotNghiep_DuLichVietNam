extern alias AdminSite;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using TourV.IntegrationTests;

if (args.Length != 1 || !System.Text.RegularExpressions.Regex.IsMatch(args[0], @"\ATourV_Test_DaLat_[a-f0-9]{32}\z"))
    throw new ArgumentException("Supply the fresh database name printed by New-DaLatDemo.ps1.");
var database = args[0];
const string server = @".\SQLEXPRESS";
Environment.SetEnvironmentVariable("TOURV_TEST_DATABASE", database);
Environment.SetEnvironmentVariable("TOURV_SQL_SERVER", server);
Environment.SetEnvironmentVariable("Hangfire__Enabled", "false");
var seed = Path.Combine(Path.GetTempPath(), database);
if (!File.Exists(Path.Combine(seed, "demo-login.dpapi"))) throw new InvalidOperationException("Missing local demo credentials.");
Environment.SetEnvironmentVariable("TOURV_TEST_MEDIA", Path.Combine(seed, "test-media"));
Environment.SetEnvironmentVariable("Seed__DataPath", seed);
await using var check = new SqlConnection(new SqlConnectionStringBuilder {
    DataSource = server, InitialCatalog = database, IntegratedSecurity = true, TrustServerCertificate = true
}.ConnectionString);
await check.OpenAsync();
using var query = check.CreateCommand();
query.CommandText = "SELECT CONCAT(CONVERT(nvarchar(128),SERVERPROPERTY('ServerName')),'|',DB_NAME())";
if (!string.Equals(await query.ExecuteScalarAsync() as string, Environment.MachineName + @"\SQLEXPRESS|" + database, StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("Unexpected SQL target");
await using var fixture = new ApiFactory();
await using var api = fixture.WithWebHostBuilder(b => {
    b.UseSetting("Seed:RunOnStartup","false");
    b.UseSetting("Jwt:Key", Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64)));
});
await using var admin = new WebApplicationFactory<AdminSite::TourV.Admin.Controllers.ModerationController>()
    .WithWebHostBuilder(b => {
        b.UseEnvironment("Development");
        fixture.ConfigureIsolatedSql(b);
        b.UseSetting("Media:LocalPath", ApiFactory.MediaDir);
    });
api.UseKestrel(o => o.Listen(IPAddress.Loopback, 5086));
admin.UseKestrel(o => o.Listen(IPAddress.Loopback, 5087));
api.StartServer();
admin.StartServer();
await Task.Delay(Timeout.Infinite);
