extern alias AdminSite;
using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using TourV.IntegrationTests;

const string database = "TourV_Test_DaLat_e8f02bd8454e43f0a3696694338d0687";
const string server = @".\SQLEXPRESS";
Environment.SetEnvironmentVariable("TOURV_TEST_DATABASE", database);
Environment.SetEnvironmentVariable("TOURV_SQL_SERVER", server);
Environment.SetEnvironmentVariable("Hangfire__Enabled", "false");
var seed = Path.Combine(@"E:\DevTools\tmp", database);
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
