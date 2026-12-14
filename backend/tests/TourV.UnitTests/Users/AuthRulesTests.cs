using System.IdentityModel.Tokens.Jwt;
using FluentAssertions;
using Microsoft.Extensions.Options;
using TourV.Application.Abstractions;
using TourV.Application.Auth;
using TourV.Domain.Users;
using TourV.Infrastructure.Identity;

namespace TourV.UnitTests.Users;

internal sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

public class RefreshTokenTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Token_is_active_until_expiry_unless_revoked()
    {
        var t = new RefreshToken { ExpiresAt = Now.AddDays(30) };
        t.IsActive(Now).Should().BeTrue();
        t.IsActive(Now.AddDays(30)).Should().BeFalse();

        t.Revoke(Now, replacedBy: Guid.Empty);
        t.IsActive(Now).Should().BeFalse();
    }

    [Fact]
    public void Revoking_twice_keeps_the_first_revocation()
    {
        var t = new RefreshToken { ExpiresAt = Now.AddDays(1) };
        var next = Guid.NewGuid();
        t.Revoke(Now, next);
        t.Revoke(Now.AddHours(1), Guid.NewGuid());
        t.RevokedAt.Should().Be(Now);
        t.ReplacedByTokenId.Should().Be(next);
    }
}

public class PasswordRuleTests
{
    [Theory]
    [InlineData("abc12345", true)]
    [InlineData("Matkhau2026", true)]
    [InlineData("abc1234", false)]    // 7 characters
    [InlineData("abcdefgh", false)]   // no digit
    [InlineData("12345678", false)]   // no letter
    [InlineData("", false)]
    public void Password_needs_8_chars_with_letters_and_digits(string password, bool ok)
    {
        PasswordRules.IsStrongEnough(password).Should().Be(ok);
    }

    [Fact]
    public void Register_validator_reports_each_field_in_vietnamese()
    {
        var result = new RegisterRequestValidator().Validate(new RegisterRequest("", "khong-phai-email", "123"));
        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo("FullName", "Email", "Password");
        result.Errors.Should().Contain(e => e.ErrorMessage == "Email không hợp lệ.");
    }

    [Theory]
    [InlineData("123456", true)]
    [InlineData("12345", false)]
    [InlineData("12a456", false)]
    public void Otp_must_be_six_digits(string code, bool ok)
    {
        new VerifyEmailRequestValidator().Validate(new VerifyEmailRequest("a@b.vn", code)).IsValid.Should().Be(ok);
    }
}

public class JwtTokenServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 7, 0, 0, TimeSpan.Zero);

    private static JwtTokenService Create(string key = "0123456789abcdef0123456789abcdef-test") =>
        new(Options.Create(new JwtOptions { Key = key, AccessTokenMinutes = 15 }), new FixedClock(Now));

    [Fact]
    public void Access_token_carries_user_id_and_roles_and_expires_in_15_minutes()
    {
        var user = new User { Email = "a@tourv.vn", FullName = "Nguyễn Văn A" };
        var (token, expires) = Create().CreateAccessToken(user, new[] { Roles.User, Roles.Admin });

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
        jwt.Subject.Should().Be(user.Id.ToString());
        jwt.Claims.Where(c => c.Type == "role").Select(c => c.Value).Should().BeEquivalentTo(Roles.User, Roles.Admin);
        jwt.Claims.Should().Contain(c => c.Type == "name" && c.Value == "Nguyễn Văn A");
        expires.Should().Be(Now.UtcDateTime.AddMinutes(15));
        jwt.ValidTo.Should().Be(expires);
    }

    [Fact]
    public void Short_key_is_rejected_at_startup()
    {
        var act = () => Create(key: "too-short");
        act.Should().Throw<InvalidOperationException>().WithMessage("*Jwt:Key*");
    }
}
