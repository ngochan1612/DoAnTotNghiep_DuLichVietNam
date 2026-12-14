using FluentValidation;
using TourV.Application.Common;
using TourV.Domain.Users;

namespace TourV.Application.Auth;

public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().WithMessage(Messages.FullNameRequired)
            .MaximumLength(100).WithMessage(Messages.FullNameTooLong);
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Password).NotEmpty().WithMessage(Messages.PasswordRequired)
            .Must(PasswordRules.IsStrongEnough).WithMessage(Messages.PasswordRule);
        RuleFor(x => x.PhoneNumber).Must(VietnamPhone.IsEmptyOrValid).WithMessage(Messages.MobilePhoneInvalid);
    }
}

public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Password).NotEmpty().WithMessage(Messages.PasswordRequired);
    }
}

public sealed class VerifyEmailRequestValidator : AbstractValidator<VerifyEmailRequest>
{
    public VerifyEmailRequestValidator()
    {
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Code).Matches("^[0-9]{6}$").WithMessage(Messages.OtpFormat);
    }
}

public sealed class ResendOtpRequestValidator : AbstractValidator<ResendOtpRequest>
{
    public ResendOtpRequestValidator() => RuleFor(x => x.Email).ValidEmail();
}

public sealed class RefreshRequestValidator : AbstractValidator<RefreshRequest>
{
    public RefreshRequestValidator() => RuleFor(x => x.RefreshToken).NotEmpty().WithMessage(Messages.RefreshTokenRequired);
}

public sealed class LogoutRequestValidator : AbstractValidator<LogoutRequest>
{
    public LogoutRequestValidator() => RuleFor(x => x.RefreshToken).NotEmpty().WithMessage(Messages.RefreshTokenRequired);
}

public static class PasswordRules
{
    public const int MinLength = 8;

    /// <summary>At least 8 characters with at least one letter and one digit (same rule as Identity options).</summary>
    public static bool IsStrongEnough(string? password) =>
        password is { Length: >= MinLength and <= 100 }
        && password.Any(char.IsLetter)
        && password.Any(char.IsDigit);
}

internal static class RuleExtensions
{
    public static IRuleBuilderOptions<T, string> ValidEmail<T>(this IRuleBuilder<T, string> rule) =>
        rule.NotEmpty().WithMessage(Messages.EmailRequired)
            .MaximumLength(256).WithMessage(Messages.EmailInvalid)
            .EmailAddress().WithMessage(Messages.EmailInvalid);
}

public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator() => RuleFor(x => x.Email).ValidEmail();
}

public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.Email).ValidEmail();
        RuleFor(x => x.Code).NotEmpty().Matches("^[0-9]{6}$").WithMessage(Messages.OtpFormat);
        RuleFor(x => x.NewPassword).Must(PasswordRules.IsStrongEnough).WithMessage(Messages.PasswordRule);
    }
}

public sealed class GoogleLoginRequestValidator : AbstractValidator<GoogleLoginRequest>
{
    public GoogleLoginRequestValidator() => RuleFor(x => x.IdToken).NotEmpty().MaximumLength(8192);
}
