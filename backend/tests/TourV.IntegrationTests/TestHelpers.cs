using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TourV.Application.Auth;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Infrastructure.Persistence;

namespace TourV.IntegrationTests;

public sealed record TestUser(Guid Id, string Email, string Password, string AccessToken);

/// <summary>Helpers shared by the API tests: sign up users, call with a token, seed places.</summary>
public static class TestHelpers
{
    public static async Task<TestUser> SignUpAsync(this ApiFactory factory, HttpClient http, string email, string fullName = "Người Thử",
        string password = "matkhau123", string? phone = null)
    {
        (await http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(fullName, email, password, phone))).EnsureSuccessStatusCode();
        var verified = await http.PostAsJsonAsync("/api/v1/auth/verify-email", new VerifyEmailRequest(email, factory.Emails.LastCodeFor(email)));
        verified.EnsureSuccessStatusCode();
        var auth = (await verified.Content.ReadFromJsonAsync<AuthResponse>())!;
        return new TestUser(auth.User.Id, email, password, auth.AccessToken);
    }

    public static Task<HttpResponseMessage> SendAsync(this HttpClient http, HttpMethod method, string url, TestUser? user, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (user is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        if (body is not null) request.Content = JsonContent.Create(body);
        return http.SendAsync(request);
    }

    public static async Task<T> ReadAsync<T>(this Task<HttpResponseMessage> response)
    {
        var r = await response;
        if (!r.IsSuccessStatusCode)
            throw new Xunit.Sdk.XunitException($"{(int)r.StatusCode} {r.ReasonPhrase}: {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public static async Task<JsonElement> JsonAsync(this HttpResponseMessage r) =>
        JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static async Task<Guid> AddPlaceAsync(this ApiFactory factory, string name, double lat = 10.7725, double lng = 106.698,
        PlaceStatus status = PlaceStatus.Approved, int provinceId = 79, bool isOutdoor = false, string? categoryCode = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var place = new Place
        {
            Location = Geo.Point(lat, lng), ProvinceId = provinceId, Status = status, Source = PlaceSource.Manual, IsOutdoor = isOutdoor,
            CategoryId = categoryCode is null
                ? await db.Categories.Select(c => c.Id).FirstAsync()
                : await db.Categories.Where(c => c.Code == categoryCode).Select(c => c.Id).FirstAsync(),
        };
        place.SetName(name);
        db.Places.Add(place);
        await db.SaveChangesAsync();
        return place.Id;
    }

    public static void ShouldBeStatus(this HttpResponseMessage r, int status) =>
        ((int)r.StatusCode).Should().Be(status, r.Content.ReadAsStringAsync().GetAwaiter().GetResult());
}
