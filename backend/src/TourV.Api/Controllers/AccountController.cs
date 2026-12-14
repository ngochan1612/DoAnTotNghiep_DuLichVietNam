using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TourV.Api.Infrastructure;
using TourV.Application.Abstractions;
using TourV.Application.Auth;
using TourV.Application.Common;
using TourV.Application.Users;
using TourV.Infrastructure.Media;

namespace TourV.Api.Controllers;

/// <summary>TK02 Google sign-in, TK03 forgot password.</summary>
[ApiController]
[Route("api/v1/auth")]
[AllowAnonymous]
public sealed class PasswordController(IAuthService auth) : ControllerBase
{
    [HttpPost("forgot-password")]
    public Task<RegisterResponse> Forgot(ForgotPasswordRequest request, CancellationToken ct) => auth.ForgotPasswordAsync(request, ct);

    [HttpPost("reset-password")]
    public async Task<IActionResult> Reset(ResetPasswordRequest request, CancellationToken ct)
    {
        await auth.ResetPasswordAsync(request, ct);
        return NoContent();
    }

    [HttpPost("google")]
    public Task<AuthResponse> Google(GoogleLoginRequest request, CancellationToken ct) => auth.GoogleLoginAsync(request, ct);
}

/// <summary>TK03 change password, TK04 profile and interests, TK05 privacy, TK06 delete account, FCM devices.</summary>
[ApiController]
[Route("api/v1/me")]
public sealed class AccountController(IAccountService account) : ControllerBase
{
    [HttpGet("profile")]
    public Task<ProfileDto> Profile(CancellationToken ct) => account.GetProfileAsync(User.GetUserId(), ct);

    [HttpPut("profile")]
    public Task<ProfileDto> UpdateProfile(UpdateProfileRequest request, CancellationToken ct) =>
        account.UpdateProfileAsync(User.GetUserId(), request, ct);

    [HttpPut("interests")]
    public Task<ProfileDto> UpdateInterests(UpdateInterestsRequest request, CancellationToken ct) =>
        account.UpdateInterestsAsync(User.GetUserId(), request, ct);

    [HttpPut("privacy")]
    public Task<PrivacyDto> UpdatePrivacy(PrivacyDto request, CancellationToken ct) => account.UpdatePrivacyAsync(User.GetUserId(), request, ct);

    [HttpPost("change-password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        await account.ChangePasswordAsync(User.GetUserId(), request, ct);
        return NoContent();
    }

    /// <summary>TK06: delete the account and personal data (POST with a body, confirmed by the password).</summary>
    [HttpPost("delete")]
    public async Task<IActionResult> Delete(DeleteAccountRequest request, CancellationToken ct)
    {
        await account.DeleteAccountAsync(User.GetUserId(), request, ct);
        return NoContent();
    }

    [HttpPost("devices")]
    public async Task<IActionResult> RegisterDevice(RegisterDeviceRequest request, CancellationToken ct)
    {
        await account.RegisterDeviceAsync(User.GetUserId(), request, ct);
        return NoContent();
    }

    [HttpDelete("devices/{token}")]
    public async Task<IActionResult> UnregisterDevice(string token, CancellationToken ct)
    {
        await account.UnregisterDeviceAsync(User.GetUserId(), token, ct);
        return NoContent();
    }
}

/// <summary>Image upload (posts, avatar, receipts...). EXIF/GPS is removed before the file is stored.</summary>
[ApiController]
[Route("api/v1/media")]
public sealed class MediaController(IMediaStorage media) : ControllerBase
{
    private const int MaxMb = ImageUpload.MaxMb;
    private static readonly string[] Folders = ["posts", "avatars", "receipts", "places", "reviews", "seasons"];

    [HttpPost("images")]
    [RequestSizeLimit(MaxMb * 1024 * 1024 + 64 * 1024)]
    public async Task<StoredImage> Upload(IFormFile? file, [FromQuery] string folder = "posts", CancellationToken ct = default)
    {
        ImageUpload.Validate(file?.Length ?? 0, file?.ContentType);
        if (!Folders.Contains(folder)) folder = "posts";

        await using var stream = file!.OpenReadStream();
        return await media.SaveImageAsync(stream, folder, ct);
    }

    private static readonly string[] VideoTypes = ["video/mp4", "video/quicktime"];

    /// <summary>XH08: one short video for a post (MP4/MOV, at most 60 seconds and 50 MB); the GPS location in it is removed.</summary>
    [HttpPost("videos")]
    [RequestSizeLimit(VideoUpload.MaxMb * 1024 * 1024 + 64 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = VideoUpload.MaxMb * 1024 * 1024 + 64 * 1024)]
    public async Task<StoredVideo> UploadVideo(IFormFile? file, CancellationToken ct = default)
    {
        if (file is null || file.Length == 0)
            throw AppException.Validation(new Dictionary<string, string[]> { ["file"] = [Messages.VideoRequired] });
        if (file.Length > VideoUpload.MaxMb * 1024 * 1024)
            throw AppException.Validation(new Dictionary<string, string[]> { ["file"] = [Messages.VideoTooLarge(VideoUpload.MaxMb)] });
        if (!VideoTypes.Contains(file.ContentType?.ToLowerInvariant()))
            throw AppException.Validation(new Dictionary<string, string[]> { ["file"] = [Messages.VideoFormat] });

        await using var stream = file.OpenReadStream();
        return await media.SaveVideoAsync(stream, ct);
    }
}
