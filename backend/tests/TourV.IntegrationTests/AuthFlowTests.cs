using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TourV.Application.Abstractions;
using TourV.Application.Admin;
using TourV.Application.Auth;
using TourV.Application.Lookups;
using TourV.Application.Users;
using TourV.Domain.Seasons;
using TourV.Infrastructure.Persistence;

namespace TourV.IntegrationTests;

[Collection(ApiCollection.Name)]
public class AuthFlowTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();

    private static async Task<JsonElement> Problem(HttpResponseMessage r) =>
        JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Register_verify_login_refresh_logout()
    {
        const string email = "linh.dalat@example.com";
        const string password = "dalat2026";

        // TK01: register sends a code
        var register = await _http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("Trần Linh", email, password));
        register.StatusCode.Should().Be(HttpStatusCode.OK);
        var code = factory.Emails.LastCodeFor(email);
        code.Should().MatchRegex("^[0-9]{6}$");

        // cannot log in before confirming the email
        var early = await _http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password));
        early.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Problem(early)).GetProperty("code").GetString().Should().Be("email_not_confirmed");

        // wrong code, then the right one
        var wrongCode = code == "000000" ? "111111" : "000000";
        var wrong = await _http.PostAsJsonAsync("/api/v1/auth/verify-email", new VerifyEmailRequest(email, wrongCode));
        wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Problem(wrong)).GetProperty("title").GetString().Should().Be("Mã xác thực không đúng.");

        var verified = await _http.PostAsJsonAsync("/api/v1/auth/verify-email", new VerifyEmailRequest(email, code));
        verified.StatusCode.Should().Be(HttpStatusCode.OK);

        // TK02: login, call a protected endpoint
        var login = await (await _http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, password)))
            .Content.ReadFromJsonAsync<AuthResponse>();
        login!.User.Roles.Should().Contain("User");

        var me = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        var meResponse = await _http.SendAsync(me);
        meResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        (await meResponse.Content.ReadFromJsonAsync<UserDto>())!.FullName.Should().Be("Trần Linh");

        // refresh rotates the token; reusing the old one ends every session
        var refreshed = await _http.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(login.RefreshToken));
        refreshed.StatusCode.Should().Be(HttpStatusCode.OK);
        var second = (await refreshed.Content.ReadFromJsonAsync<AuthResponse>())!;

        var reuse = await _http.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(login.RefreshToken));
        reuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var afterReuse = await _http.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(second.RefreshToken));
        afterReuse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // logout is idempotent
        (await _http.PostAsJsonAsync("/api/v1/auth/logout", new LogoutRequest(second.RefreshToken)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Registering_a_confirmed_email_again_is_a_conflict()
    {
        const string email = "an.hue@example.com";
        await _http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("Lê An", email, "hue12345"));
        await _http.PostAsJsonAsync("/api/v1/auth/verify-email", new VerifyEmailRequest(email, factory.Emails.LastCodeFor(email)));

        var again = await _http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("Lê An", email, "hue12345"));
        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await Problem(again)).GetProperty("title").GetString().Should().Be("Email này đã được sử dụng.");
    }

    [Fact]
    public async Task A_failed_otp_email_can_be_retried_at_once()
    {
        const string email = "minh.vungtau@example.com";
        factory.Emails.FailNextFor(email);

        var failed = await _http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("Võ Minh", email, "vungtau26"));
        failed.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await Problem(failed)).GetProperty("code").GetString().Should().Be("email_send_failed");
        factory.Emails.CountFor(email).Should().Be(0);

        // No resend cooldown from the unsent code: the retry really sends one, and it works.
        var retry = await _http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("Võ Minh", email, "vungtau26"));
        retry.StatusCode.Should().Be(HttpStatusCode.OK);
        factory.Emails.CountFor(email).Should().Be(1);
        var verified = await _http.PostAsJsonAsync("/api/v1/auth/verify-email",
            new VerifyEmailRequest(email, factory.Emails.LastCodeFor(email)));
        verified.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Invalid_register_returns_field_errors()
    {
        (await _http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("Số Sai", "so.sai@example.com", "matkhau123", "12345")))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var r = await _http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("", "abc", "123"));
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var errors = (await Problem(r)).GetProperty("errors");
        errors.TryGetProperty("password", out _).Should().BeTrue();
        errors.TryGetProperty("email", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Protected_endpoint_without_token_is_401_with_vietnamese_title()
    {
        var r = await _http.GetAsync("/api/v1/me");
        r.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Problem(r)).GetProperty("title").GetString().Should().Be("Bạn cần đăng nhập để tiếp tục.");
    }

    [Fact]
    public async Task An_expired_or_invalid_token_is_401_even_on_guest_endpoints_so_the_app_refreshes_it()
    {
        // A guest without token still reads the public feed.
        (await _http.GetAsync("/api/v1/feed?mode=explore")).StatusCode.Should().Be(HttpStatusCode.OK);

        // With a bad token the API must not silently answer as a guest.
        var bad = new HttpRequestMessage(HttpMethod.Get, "/api/v1/feed?mode=explore");
        bad.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "eyJhbGciOiJIUzI1NiJ9.e30.invalid");
        var r = await _http.SendAsync(bad);
        r.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await Problem(r)).GetProperty("code").GetString().Should().Be("session_expired");

        // The auth endpoints are not blocked: the app sends the refresh token even if its access token is stale.
        var login = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new LoginRequest("nobody@example.com", "sai-mat-khau-1")),
        };
        login.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "eyJhbGciOiJIUzI1NiJ9.e30.invalid");
        (await _http.SendAsync(login)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, "wrong credentials, not the stale token");
    }

    [Fact]
    public async Task Guests_can_read_provinces_and_categories()
    {
        (await _http.GetFromJsonAsync<List<ProvinceDto>>("/api/v1/provinces")).Should().HaveCount(34);
        (await _http.GetFromJsonAsync<List<CategoryDto>>("/api/v1/categories")).Should().HaveCount(6);
    }

    [Fact]
    public async Task Verify_email_rejects_already_confirmed_account_and_never_issues_tokens()
    {
        const string email = "confirmed.bypass@example.com";
        await factory.SignUpAsync(_http, email, "Đã Xác Nhận");

        var bypass = await _http.PostAsJsonAsync("/api/v1/auth/verify-email", new VerifyEmailRequest(email, "000000"));
        bypass.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Problem(bypass)).GetProperty("code").GetString().Should().Be("otp_invalid");
    }

    [Fact]
    public async Task Reset_password_cannot_unlock_an_admin_locked_account()
    {
        var admin = await factory.SignUpAsync(_http, "lock.admin@example.com", "Quản Trị");
        var victim = await factory.SignUpAsync(_http, "locked.reset@example.com", "Bị Khóa");

        // Request reset OTP before being locked, then admin permanently locks the user.
        (await _http.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest(victim.Email)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var codeBeforeLock = factory.Emails.LastCodeFor(victim.Email);

        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IUserAdminService>().LockAsync(admin.Id, victim.Id, CancellationToken.None);

        // Forgot-password must not send a new OTP to an admin-locked account.
        var countBefore = factory.Emails.CountFor(victim.Email);
        (await _http.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest(victim.Email)))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        factory.Emails.CountFor(victim.Email).Should().Be(countBefore);

        // Reset-password with an earlier OTP must be rejected (403) and keep the account locked.
        var reset = await _http.PostAsJsonAsync("/api/v1/auth/reset-password",
            new ResetPasswordRequest(victim.Email, codeBeforeLock, "matkhaumoi123"));
        reset.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var login = await _http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(victim.Email, victim.Password));
        login.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Google_login_clears_unverified_password_to_prevent_account_pre_hijacking()
    {
        const string email = "prehijack.victim@example.com";
        const string attackerPassword = "attacker123";

        // Attacker registers the victim's email first with a known password but never confirms it.
        (await _http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("Tên Giả", email, attackerPassword, "0901234567")))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        factory.Google.Respond = token => token == "valid-google-token"
            ? new GoogleIdentity("google-sub-prehijack", email, true, "Nạn Nhân Thật", null)
            : null;
        try
        {
            var google = await _http.PostAsJsonAsync("/api/v1/auth/google", new GoogleLoginRequest("valid-google-token"));
            google.StatusCode.Should().Be(HttpStatusCode.OK);
            var auth = (await google.Content.ReadFromJsonAsync<AuthResponse>())!;
            auth.User.FullName.Should().Be("Nạn Nhân Thật");

            // Attacker's pre-registered password must no longer work.
            var attackerLogin = await _http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, attackerPassword));
            attackerLogin.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }
        finally
        {
            factory.Google.Respond = null;
        }
    }

    [Fact]
    public async Task Deleted_account_erases_season_subscriptions_and_is_not_treated_as_locked()
    {
        var user = await factory.SignUpAsync(_http, "tk06.clean@example.com", "Sẽ Xóa");
        Guid seasonId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var season = new Season { Name = "Mùa Xóa TK", ProvinceId = 79, Kind = SeasonKind.Flower, StartMonth = 1, EndMonth = 3, IsActive = true };
            db.Seasons.Add(season);
            db.SeasonSubscriptions.Add(new SeasonSubscription { UserId = user.Id, SeasonId = season.Id });
            await db.SaveChangesAsync();
            seasonId = season.Id;
        }

        (await _http.SendAsync(HttpMethod.Post, "/api/v1/me/delete", user, new DeleteAccountRequest(user.Password, true)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.SeasonSubscriptions.AnyAsync(s => s.UserId == user.Id && s.SeasonId == seasonId)).Should().BeFalse();

            var adminUsers = scope.ServiceProvider.GetRequiredService<IUserAdminService>();
            var lockedList = await adminUsers.ListAsync(new AdminUserQuery { Filter = AdminUserFilter.Locked, Q = user.Id.ToString() }, CancellationToken.None);
            lockedList.Items.Should().BeEmpty("deleted accounts must not appear in the Locked filter");

            var detail = await adminUsers.GetAsync(user.Id, CancellationToken.None);
            detail.User.IsDeleted.Should().BeTrue();
            detail.User.IsLocked.Should().BeFalse();

            var unlock = () => adminUsers.UnlockAsync(user.Id, CancellationToken.None);
            await unlock.Should().ThrowAsync<TourV.Application.Common.AppException>();
        }
    }
}
