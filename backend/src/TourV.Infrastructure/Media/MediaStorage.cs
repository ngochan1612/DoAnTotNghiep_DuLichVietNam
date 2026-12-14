using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SkiaSharp;
using TourV.Application.Abstractions;
using TourV.Application.Common;

namespace TourV.Infrastructure.Media;

public sealed class MediaOptions
{
    public const string Section = "Media";
    /// <summary>Portable fallback folder shared by API and Web Admin when Cloudinary and Media:LocalPath are not configured.</summary>
    public static string DefaultLocalPath => Path.Combine(
        string.IsNullOrWhiteSpace(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))
            ? Path.GetTempPath()
            : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "TourV", "media");

    /// <summary>Folder for uploads when Cloudinary is not configured (development). Served at /media.</summary>
    public string LocalPath { get; set; } = DefaultLocalPath;
    public int MaxUploadMb { get; set; } = 10;
    public int MaxDimension { get; set; } = 2048;
}

public sealed class CloudinaryOptions
{
    public const string Section = "Cloudinary";
    public string CloudName { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string ApiSecret { get; set; } = string.Empty;
    public string Folder { get; set; } = "tourv";
    public bool IsConfigured => !string.IsNullOrWhiteSpace(CloudName) && !string.IsNullOrWhiteSpace(ApiKey) && !string.IsNullOrWhiteSpace(ApiSecret);
}

/// <summary>
/// Re-encodes every uploaded image with SkiaSharp: applies the EXIF orientation, limits the size and writes a plain
/// JPEG. The encoder writes no metadata, so EXIF (including GPS), IPTC and XMP are dropped.
/// Business rule: remove EXIF before uploading to Cloudinary.
/// </summary>
public static class ImageSanitizer
{
    public sealed record Result(MemoryStream Jpeg, int Width, int Height);

    public static async Task<Result> SanitizeAsync(Stream input, int maxDimension, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, ct);
        buffer.Position = 0;

        using var data = SKData.Create(buffer);
        using var codec = data is null ? null : SKCodec.Create(data);
        if (codec is null) throw Unreadable();
        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null) throw Unreadable();

        using var oriented = ApplyOrientation(decoded, codec.EncodedOrigin);
        var scale = Math.Min(1.0, (double)maxDimension / Math.Max(oriented.Width, oriented.Height));
        var width = Math.Max(1, (int)Math.Round(oriented.Width * scale));
        var height = Math.Max(1, (int)Math.Round(oriented.Height * scale));

        using var resized = scale < 1
            ? oriented.Resize(new SKImageInfo(width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
            : oriented.Copy();
        if (resized is null) throw Unreadable();

        using var image = SKImage.FromBitmap(resized);
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 85);
        var output = new MemoryStream();
        jpeg.SaveTo(output);
        output.Position = 0;
        return new Result(output, resized.Width, resized.Height);
    }

    private static AppException Unreadable() =>
        AppException.Validation(new Dictionary<string, string[]> { ["file"] = [Messages.ImageUnreadable] });

    /// <summary>Draws the bitmap so that it looks upright, according to the EXIF orientation of the original file.</summary>
    internal static SKBitmap ApplyOrientation(SKBitmap source, SKEncodedOrigin origin)
    {
        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var result = new SKBitmap(swap ? source.Height : source.Width, swap ? source.Width : source.Height);
        using var canvas = new SKCanvas(result);
        float w = source.Width, h = source.Height;
        // Canvas transforms apply to the drawn points in reverse order of the calls.
        switch (origin)
        {
            case SKEncodedOrigin.TopRight: canvas.Translate(w, 0); canvas.Scale(-1, 1); break;               // (w-x, y)
            case SKEncodedOrigin.BottomRight: canvas.Translate(w, h); canvas.RotateDegrees(180); break;     // (w-x, h-y)
            case SKEncodedOrigin.BottomLeft: canvas.Translate(0, h); canvas.Scale(1, -1); break;            // (x, h-y)
            case SKEncodedOrigin.LeftTop: canvas.RotateDegrees(90); canvas.Scale(1, -1); break;             // (y, x)
            case SKEncodedOrigin.RightTop: canvas.Translate(h, 0); canvas.RotateDegrees(90); break;         // (h-y, x)
            case SKEncodedOrigin.RightBottom: canvas.Translate(h, w); canvas.RotateDegrees(-90); canvas.Scale(1, -1); break; // (h-y, w-x)
            case SKEncodedOrigin.LeftBottom: canvas.Translate(0, w); canvas.RotateDegrees(-90); break;      // (y, w-x)
        }
        using (var img = SKImage.FromBitmap(source))
            canvas.DrawImage(img, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
        canvas.Flush();
        return result;
    }
}

/// <summary>XH08: checks an uploaded video (format, length) and removes its location metadata before it is stored.</summary>
public static class VideoUpload
{
    public const int MaxSeconds = 60;
    public const int MaxMb = 50;

    public sealed record Clean(byte[] Bytes, VideoSanitizer.Info Info);

    public static async Task<Clean> PrepareAsync(Stream input, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        var info = VideoSanitizer.Inspect(bytes)
                   ?? throw AppException.Validation(new Dictionary<string, string[]> { ["file"] = [Messages.VideoUnreadable] });
        // half a second of tolerance: phones stop recording slightly after the 60 s mark
        if (info.DurationSeconds > MaxSeconds + 0.5)
            throw AppException.Validation(new Dictionary<string, string[]> { ["file"] = [Messages.VideoTooLong(MaxSeconds)] });
        VideoSanitizer.StripLocation(bytes);
        return new Clean(bytes, info);
    }

    public static int Seconds(VideoSanitizer.Info info) => Math.Clamp((int)Math.Round(info.DurationSeconds), 1, MaxSeconds);
}

/// <summary>Development storage: files in Media:LocalPath, served by the API at /media/... (relative URL).</summary>
public sealed class LocalMediaStorage(IOptions<MediaOptions> options) : IMediaStorage
{
    public const string UrlPrefix = "/media/";

    public async Task<StoredImage> SaveImageAsync(Stream content, string folder, CancellationToken ct)
    {
        var o = options.Value;
        var clean = await ImageSanitizer.SanitizeAsync(content, o.MaxDimension, ct);
        await using (clean.Jpeg)
        {
            var safeFolder = string.Concat(folder.Where(c => char.IsAsciiLetterOrDigit(c) || c == '-'));
            var dir = Path.Combine(o.LocalPath, safeFolder);
            Directory.CreateDirectory(dir);
            var name = $"{Guid.CreateVersion7():N}.jpg";
            await using (var file = File.Create(Path.Combine(dir, name)))
                await clean.Jpeg.CopyToAsync(file, ct);
            return new StoredImage($"{UrlPrefix}{safeFolder}/{name}", clean.Width, clean.Height);
        }
    }

    public async Task<StoredVideo> SaveVideoAsync(Stream content, CancellationToken ct)
    {
        var clean = await VideoUpload.PrepareAsync(content, ct);
        var dir = Path.Combine(options.Value.LocalPath, "videos");
        Directory.CreateDirectory(dir);
        var name = $"{Guid.CreateVersion7():N}.{(clean.Info.QuickTime ? "mov" : "mp4")}";
        await File.WriteAllBytesAsync(Path.Combine(dir, name), clean.Bytes, ct);
        return new StoredVideo($"{UrlPrefix}videos/{name}", VideoUpload.Seconds(clean.Info), clean.Info.Width, clean.Info.Height);
    }

    public bool IsOwnUrl(string url) => url.StartsWith(UrlPrefix, StringComparison.Ordinal) && !url.Contains("..");
}

/// <summary>Production storage: Cloudinary (secure URL). The image is sanitised before it leaves the server.</summary>
public sealed class CloudinaryMediaStorage(IOptions<CloudinaryOptions> options, IOptions<MediaOptions> media, ILogger<CloudinaryMediaStorage> logger)
    : IMediaStorage
{
    private readonly Lazy<Cloudinary> _client = new(() =>
        new Cloudinary(new Account(options.Value.CloudName, options.Value.ApiKey, options.Value.ApiSecret)) { Api = { Secure = true } });

    public async Task<StoredImage> SaveImageAsync(Stream content, string folder, CancellationToken ct)
    {
        var clean = await ImageSanitizer.SanitizeAsync(content, media.Value.MaxDimension, ct);
        await using (clean.Jpeg)
        {
            var upload = new ImageUploadParams
            {
                File = new FileDescription($"{Guid.CreateVersion7():N}.jpg", clean.Jpeg),
                Folder = $"{options.Value.Folder}/{folder}",
                UseFilename = false,
                UniqueFilename = true,
            };
            var result = await _client.Value.UploadAsync(upload, ct);
            if (result.Error is not null || result.SecureUrl is null)
            {
                logger.LogError("Cloudinary upload failed: {Error}", result.Error?.Message);
                throw new AppException(502, "upload_failed", Messages.UnexpectedError);
            }
            return new StoredImage(result.SecureUrl.ToString(), result.Width, result.Height);
        }
    }

    public async Task<StoredVideo> SaveVideoAsync(Stream content, CancellationToken ct)
    {
        var clean = await VideoUpload.PrepareAsync(content, ct);
        using var stream = new MemoryStream(clean.Bytes);
        var upload = new VideoUploadParams
        {
            File = new FileDescription($"{Guid.CreateVersion7():N}.{(clean.Info.QuickTime ? "mov" : "mp4")}", stream),
            Folder = $"{options.Value.Folder}/videos",
            UseFilename = false,
            UniqueFilename = true,
        };
        var result = await _client.Value.UploadAsync(upload, ct);
        if (result.Error is not null || result.SecureUrl is null)
        {
            logger.LogError("Cloudinary video upload failed: {Error}", result.Error?.Message);
            throw new AppException(502, "upload_failed", Messages.UnexpectedError);
        }
        return new StoredVideo(result.SecureUrl.ToString(), VideoUpload.Seconds(clean.Info), clean.Info.Width, clean.Info.Height);
    }

    public bool IsOwnUrl(string url) =>
        url.StartsWith($"https://res.cloudinary.com/{options.Value.CloudName}/", StringComparison.Ordinal);
}
