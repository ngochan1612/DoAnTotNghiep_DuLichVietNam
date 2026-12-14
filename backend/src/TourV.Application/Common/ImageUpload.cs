namespace TourV.Application.Common;

/// <summary>Checks an image file before it is stored (API uploads and the admin place photos, QT04).</summary>
public static class ImageUpload
{
    public const int MaxMb = 10;
    public static readonly string[] AllowedTypes = ["image/jpeg", "image/png", "image/webp", "image/gif"];

    /// <summary>Throws a validation error (field "file") for an empty, too large or unsupported file.</summary>
    public static void Validate(long length, string? contentType)
    {
        string? error = length <= 0 ? Messages.ImageRequired
            : length > MaxMb * 1024L * 1024 ? Messages.ImageTooLarge(MaxMb)
            : !AllowedTypes.Contains(contentType?.ToLowerInvariant()) ? Messages.ImageFormat
            : null;
        if (error is not null) throw AppException.Validation(new Dictionary<string, string[]> { ["file"] = [error] });
    }
}
