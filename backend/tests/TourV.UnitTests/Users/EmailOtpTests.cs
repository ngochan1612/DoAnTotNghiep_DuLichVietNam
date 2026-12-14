using FluentAssertions;
using TourV.Application.Common;
using TourV.Domain.Users;

namespace TourV.UnitTests.Users;

public class EmailOtpTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid UserId = Guid.NewGuid();

    private static EmailOtp NewOtp(string code = "123456") =>
        EmailOtp.Create(UserId, OtpPurpose.ConfirmEmail, SecretHasher.HashOtp(UserId, code), T0);

    [Fact]
    public void Correct_code_within_lifetime_is_valid_and_consumed()
    {
        var otp = NewOtp();
        otp.Check(SecretHasher.HashOtp(UserId, "123456"), T0.AddMinutes(9)).Should().Be(OtpCheckResult.Valid);
        otp.ConsumedAt.Should().Be(T0.AddMinutes(9));
    }

    [Fact]
    public void A_code_can_only_be_used_once()
    {
        var otp = NewOtp();
        otp.Check(SecretHasher.HashOtp(UserId, "123456"), T0);
        otp.Check(SecretHasher.HashOtp(UserId, "123456"), T0).Should().Be(OtpCheckResult.AlreadyUsed);
    }

    [Fact]
    public void Code_expires_after_ten_minutes()
    {
        NewOtp().Check(SecretHasher.HashOtp(UserId, "123456"), T0 + EmailOtp.Lifetime).Should().Be(OtpCheckResult.Expired);
    }

    [Fact]
    public void Wrong_code_counts_an_attempt_and_the_fifth_locks_the_code()
    {
        var otp = NewOtp();
        var wrong = SecretHasher.HashOtp(UserId, "000000");
        for (var i = 1; i < EmailOtp.MaxAttempts; i++)
            otp.Check(wrong, T0).Should().Be(OtpCheckResult.Invalid);

        otp.Check(wrong, T0).Should().Be(OtpCheckResult.TooManyAttempts);
        // even the right code is refused afterwards
        otp.Check(SecretHasher.HashOtp(UserId, "123456"), T0).Should().Be(OtpCheckResult.TooManyAttempts);
    }

    [Fact]
    public void Resend_is_allowed_only_after_cooldown()
    {
        var otp = NewOtp();
        otp.CanResend(T0.AddSeconds(59)).Should().BeFalse();
        otp.CanResend(T0 + EmailOtp.ResendCooldown).Should().BeTrue();
    }

    [Fact]
    public void Same_code_for_two_users_hashes_differently()
    {
        SecretHasher.HashOtp(Guid.NewGuid(), "123456").Should().NotBe(SecretHasher.HashOtp(Guid.NewGuid(), "123456"));
    }

    [Fact]
    public void Generated_codes_are_six_digits()
    {
        Enumerable.Range(0, 200).Select(_ => SecretHasher.NewOtpCode())
            .Should().OnlyContain(c => c.Length == 6 && c.All(char.IsDigit));
    }
}
