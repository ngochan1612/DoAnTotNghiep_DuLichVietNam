using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Auth;
using TourV.Application.Common;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Users;

namespace TourV.Application.Users;

public sealed record PrivacyDto(Visibility DefaultPostVisibility, Visibility DefaultCheckInVisibility, Visibility FootprintVisibility, bool Searchable);

public sealed record ProfileDto(
    Guid Id, string Email, string FullName, string? AvatarUrl, string? Bio, IReadOnlyList<int> InterestTagIds,
    PrivacyDto Privacy, bool HasPassword, bool NeedsInterests, DateTime CreatedAt, string? PhoneNumber);

/// <summary>An empty PhoneNumber removes the number; the account stays.</summary>
public sealed record UpdateProfileRequest(string FullName, string? Bio, string? AvatarUrl, string? PhoneNumber = null);
public sealed record UpdateInterestsRequest(IReadOnlyList<int> TagIds);
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);
public sealed record DeleteAccountRequest(string? Password, bool Confirm);
public sealed record RegisterDeviceRequest(string Token, string? Platform);

/// <summary>TK03 (change password), TK04 (profile, interests), TK05 (privacy), TK06 (delete account), FCM devices.</summary>
public interface IAccountService
{
    Task<ProfileDto> GetProfileAsync(Guid userId, CancellationToken ct);
    Task<ProfileDto> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct);
    Task<ProfileDto> UpdateInterestsAsync(Guid userId, UpdateInterestsRequest request, CancellationToken ct);
    Task<PrivacyDto> UpdatePrivacyAsync(Guid userId, PrivacyDto request, CancellationToken ct);
    Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct);
    Task DeleteAccountAsync(Guid userId, DeleteAccountRequest request, CancellationToken ct);
    Task RegisterDeviceAsync(Guid userId, RegisterDeviceRequest request, CancellationToken ct);
    Task UnregisterDeviceAsync(Guid userId, string token, CancellationToken ct);
}

public sealed class AccountService(
    UserManager<User> users, IAppDbContext db, IMediaStorage media, TimeProvider clock, IEnumerable<IAccountDataEraser> erasers)
    : IAccountService
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<ProfileDto> GetProfileAsync(Guid userId, CancellationToken ct)
    {
        var user = await FindAsync(userId);
        var interests = await db.UserInterests.Where(i => i.UserId == userId).Select(i => i.TagId).OrderBy(i => i).ToListAsync(ct);
        var privacy = await GetPrivacyAsync(db, userId, ct);
        return new ProfileDto(user.Id, user.Email!, user.FullName, user.AvatarUrl, user.Bio, interests, ToDto(privacy),
            user.PasswordHash is not null, interests.Count < UserInterest.Minimum, user.CreatedAt, user.PhoneNumber);
    }

    public async Task<ProfileDto> UpdateProfileAsync(Guid userId, UpdateProfileRequest request, CancellationToken ct)
    {
        var user = await FindAsync(userId);
        var avatar = string.IsNullOrWhiteSpace(request.AvatarUrl) ? null : request.AvatarUrl.Trim();
        if (avatar is not null && avatar != user.AvatarUrl && !media.IsOwnUrl(avatar))
            throw AppException.Validation(new Dictionary<string, string[]> { ["avatarUrl"] = [Messages.PostImageInvalid] });
        user.FullName = request.FullName.Trim();
        user.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();
        user.AvatarUrl = avatar;
        user.PhoneNumber = VietnamPhone.Normalize(request.PhoneNumber);
        await users.UpdateAsync(user);
        return await GetProfileAsync(userId, ct);
    }

    public async Task<ProfileDto> UpdateInterestsAsync(Guid userId, UpdateInterestsRequest request, CancellationToken ct)
    {
        var ids = request.TagIds.Distinct().ToList();
        var valid = await db.Tags.Where(t => ids.Contains(t.Id)).Select(t => t.Id).ToListAsync(ct);
        if (valid.Count != ids.Count)
            throw AppException.Validation(new Dictionary<string, string[]> { ["tagIds"] = [Messages.TagNotFound] });
        if (valid.Count < UserInterest.Minimum)
            throw AppException.Validation(new Dictionary<string, string[]> { ["tagIds"] = [Messages.InterestsMinimum(UserInterest.Minimum)] });

        var existing = await db.UserInterests.Where(i => i.UserId == userId).ToListAsync(ct);
        db.UserInterests.RemoveRange(existing.Where(e => !valid.Contains(e.TagId)));
        foreach (var id in valid.Where(id => existing.All(e => e.TagId != id)))
            db.UserInterests.Add(new UserInterest { UserId = userId, TagId = id });
        await db.SaveChangesAsync(ct);
        return await GetProfileAsync(userId, ct);
    }

    public async Task<PrivacyDto> UpdatePrivacyAsync(Guid userId, PrivacyDto request, CancellationToken ct)
    {
        var p = await GetPrivacyAsync(db, userId, ct);
        p.DefaultPostVisibility = request.DefaultPostVisibility;
        p.DefaultCheckInVisibility = request.DefaultCheckInVisibility;
        p.FootprintVisibility = request.FootprintVisibility;
        p.Searchable = request.Searchable;
        await db.SaveChangesAsync(ct);
        return ToDto(p);
    }

    public async Task ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken ct)
    {
        var user = await FindAsync(userId);
        if (request.CurrentPassword == request.NewPassword)
            throw AppException.Validation(new Dictionary<string, string[]> { ["newPassword"] = [Messages.NewPasswordSame] });
        IdentityResult result;
        if (user.PasswordHash is null)
        {
            // Account created with Google: set a first password.
            result = await users.AddPasswordAsync(user, request.NewPassword);
        }
        else
        {
            if (!await users.CheckPasswordAsync(user, request.CurrentPassword))
                throw AppException.Validation(new Dictionary<string, string[]> { ["currentPassword"] = [Messages.CurrentPasswordWrong] });
            result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        }
        if (!result.Succeeded)
            throw AppException.Validation(new Dictionary<string, string[]> { ["newPassword"] = [Messages.PasswordRule] });
        await AuthService.RevokeAllSessionsAsync(db, userId, Now, ct);
    }

    /// <summary>
    /// TK06: removes personal data (profile, sessions, devices, interests, follows, likes, notifications, and the data
    /// added by later modules through <see cref="IAccountDataEraser"/>) and anonymises content that stays linked
    /// (posts, comments, reviews are shown as written by "Người dùng đã xóa").
    /// </summary>
    public async Task DeleteAccountAsync(Guid userId, DeleteAccountRequest request, CancellationToken ct)
    {
        var user = await FindAsync(userId);
        if (user.PasswordHash is not null)
        {
            if (string.IsNullOrEmpty(request.Password) || !await users.CheckPasswordAsync(user, request.Password))
                throw AppException.Validation(new Dictionary<string, string[]> { ["password"] = [Messages.CurrentPasswordWrong] });
        }
        else if (!request.Confirm)
        {
            throw AppException.Validation(new Dictionary<string, string[]> { ["confirm"] = [Messages.DeleteAccountPasswordRequired] });
        }

        foreach (var eraser in erasers) await eraser.EraseAsync(userId, ct);

        // Likes: remove and fix the counters of the posts.
        var likedPosts = await db.Likes.Where(l => l.UserId == userId).Select(l => l.PostId).ToListAsync(ct);
        await db.Likes.Where(l => l.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Posts.IgnoreQueryFilters().Where(p => likedPosts.Contains(p.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.LikeCount, p => db.Likes.Count(l => l.PostId == p.Id)), ct);

        await db.SavedPosts.Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Follows.Where(f => f.FollowerId == userId || f.FolloweeId == userId).ExecuteDeleteAsync(ct);
        await db.Friendships.Where(f => f.RequesterId == userId || f.AddresseeId == userId).ExecuteDeleteAsync(ct);
        await db.UserBlocks.Where(b => b.BlockerId == userId || b.BlockedId == userId).ExecuteDeleteAsync(ct);
        await db.SafetyTimers.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Notifications.Where(n => n.UserId == userId || n.ActorId == userId).ExecuteDeleteAsync(ct);
        await db.UserInterests.Where(i => i.UserId == userId).ExecuteDeleteAsync(ct);
        await db.UserPrivacySettings.Where(p => p.UserId == userId).ExecuteDeleteAsync(ct);
        await db.DeviceTokens.Where(d => d.UserId == userId).ExecuteDeleteAsync(ct);
        await db.RefreshTokens.Where(t => t.UserId == userId).ExecuteDeleteAsync(ct);
        await db.EmailOtps.Where(o => o.UserId == userId).ExecuteDeleteAsync(ct);
        await db.AccountWarnings.Where(w => w.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Reports.Where(r => r.ReporterId == userId).ExecuteDeleteAsync(ct);
        await db.SeasonSubscriptions.Where(s => s.UserId == userId).ExecuteDeleteAsync(ct);
        await db.PlaceInfoReports.Where(r => r.UserId == userId).ExecuteDeleteAsync(ct);
        await db.HotlineReports.Where(r => r.UserId == userId).ExecuteDeleteAsync(ct);
        await db.AiRequestLogs.Where(l => l.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Places.IgnoreQueryFilters().Where(p => p.CreatedByUserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedByUserId, (Guid?)null), ct);

        foreach (var login in await users.GetLoginsAsync(user))
            await users.RemoveLoginAsync(user, login.LoginProvider, login.ProviderKey);

        var placeholder = $"deleted-{user.Id:N}@deleted.tourv";
        user.Email = placeholder;
        user.UserName = placeholder;
        user.EmailConfirmed = false;
        user.PasswordHash = null;
        user.PhoneNumber = null;
        user.FullName = User.DeletedDisplayName;
        user.AvatarUrl = null;
        user.Bio = null;
        user.IsDeleted = true;
        user.DeletedAt = Now;
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.MaxValue;
        await users.UpdateSecurityStampAsync(user);
        await users.UpdateAsync(user);
    }

    public async Task RegisterDeviceAsync(Guid userId, RegisterDeviceRequest request, CancellationToken ct)
    {
        var token = request.Token.Trim();
        var device = await db.DeviceTokens.FirstOrDefaultAsync(d => d.Token == token, ct);
        if (device is null) db.DeviceTokens.Add(device = new DeviceToken { Token = token });
        device.UserId = userId; // a device signed in with another account now belongs to this one
        device.Platform = string.IsNullOrWhiteSpace(request.Platform) ? "android" : request.Platform.Trim().ToLowerInvariant();
        device.LastSeenAt = Now;
        await db.SaveChangesAsync(ct);
    }

    public async Task UnregisterDeviceAsync(Guid userId, string token, CancellationToken ct) =>
        await db.DeviceTokens.Where(d => d.UserId == userId && d.Token == token).ExecuteDeleteAsync(ct);

    internal static async Task<UserPrivacySettings> GetPrivacyAsync(IAppDbContext db, Guid userId, CancellationToken ct)
    {
        var p = await db.UserPrivacySettings.FirstOrDefaultAsync(x => x.UserId == userId, ct);
        if (p is not null) return p;
        p = new UserPrivacySettings { UserId = userId };
        db.UserPrivacySettings.Add(p);
        await db.SaveChangesAsync(ct);
        return p;
    }

    private static PrivacyDto ToDto(UserPrivacySettings p) =>
        new(p.DefaultPostVisibility, p.DefaultCheckInVisibility, p.FootprintVisibility, p.Searchable);

    private async Task<User> FindAsync(Guid userId)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || user.IsDeleted) throw AppException.Unauthorized("session_expired", Messages.SessionExpired);
        return user;
    }
}

/// <summary>Modules that store personal data (check-ins, collections, emergency contacts, SOS...) erase it on TK06.</summary>
public interface IAccountDataEraser
{
    Task EraseAsync(Guid userId, CancellationToken ct);
}

internal sealed class UpdateProfileRequestValidator : AbstractValidator<UpdateProfileRequest>
{
    public UpdateProfileRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().WithMessage(Messages.FullNameRequired).MaximumLength(100).WithMessage(Messages.FullNameTooLong);
        RuleFor(x => x.Bio).MaximumLength(500).WithMessage(Messages.BioTooLong);
        RuleFor(x => x.PhoneNumber).Must(VietnamPhone.IsEmptyOrValid).WithMessage(Messages.MobilePhoneInvalid);
    }
}

internal sealed class UpdateInterestsRequestValidator : AbstractValidator<UpdateInterestsRequest>
{
    public UpdateInterestsRequestValidator() =>
        RuleFor(x => x.TagIds).NotNull().Must(t => t.Distinct().Count() >= UserInterest.Minimum)
            .WithMessage(Messages.InterestsMinimum(UserInterest.Minimum));
}

internal sealed class PrivacyDtoValidator : AbstractValidator<PrivacyDto>
{
    public PrivacyDtoValidator()
    {
        RuleFor(x => x.DefaultPostVisibility).IsInEnum();
        RuleFor(x => x.DefaultCheckInVisibility).IsInEnum();
        RuleFor(x => x.FootprintVisibility).IsInEnum();
    }
}

internal sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator() =>
        RuleFor(x => x.NewPassword).Must(PasswordRules.IsStrongEnough).WithMessage(Messages.PasswordRule);
}

internal sealed class RegisterDeviceRequestValidator : AbstractValidator<RegisterDeviceRequest>
{
    public RegisterDeviceRequestValidator() => RuleFor(x => x.Token).NotEmpty().MaximumLength(512);
}
