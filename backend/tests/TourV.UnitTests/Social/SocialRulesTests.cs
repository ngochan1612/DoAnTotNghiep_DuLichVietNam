using FluentAssertions;
using SkiaSharp;
using TourV.Application.Social;
using TourV.Domain.Social;
using TourV.Infrastructure.Media;

namespace TourV.UnitTests.Social;

public class HashtagParserTests
{
    [Fact]
    public void Finds_vietnamese_hashtags_and_normalises_the_key()
    {
        var tags = HashtagParser.Parse("Sáng nay ở #ĐàLạt quá đẹp #cafe_sáng #DALAT #2024 email@#x a#b");
        tags.Select(t => t.Key).Should().Equal("dalat", "cafe_sang", "x");
        tags[0].Display.Should().Be("ĐàLạt");
    }

    [Fact]
    public void No_hashtag_in_plain_text()
    {
        HashtagParser.Parse("Không có thẻ nào").Should().BeEmpty();
        HashtagParser.Parse(null).Should().BeEmpty();
    }

    [Fact]
    public void At_most_twenty_tags_per_post()
    {
        var text = string.Join(' ', Enumerable.Range(1, 30).Select(i => $"#tag{i}"));
        HashtagParser.Parse(text).Should().HaveCount(HashtagParser.MaxPerPost);
    }
}

public class PostRuleTests
{
    [Fact]
    public void A_post_needs_at_least_one_place_and_at_most_ten_images()
    {
        var v = new CreatePostRequestValidator();
        var place = Guid.NewGuid();
        v.Validate(new CreatePostRequest("Đẹp", [], null, null)).IsValid.Should().BeFalse();
        v.Validate(new CreatePostRequest("Đẹp", [place], null, null)).IsValid.Should().BeTrue();
        var eleven = Enumerable.Range(0, 11).Select(_ => new PostImageDto("/media/posts/a.jpg", 10, 10)).ToList();
        v.Validate(new CreatePostRequest("Đẹp", [place], eleven, null)).IsValid.Should().BeFalse();
        v.Validate(new CreatePostRequest(" ", [place], null, null)).IsValid.Should().BeFalse("no text and no image");
        v.Validate(new CreatePostRequest(null, [place], [new PostImageDto("/media/posts/a.jpg", 1, 1)], null)).IsValid.Should().BeTrue();
    }
}

/// <summary>Business rule: EXIF (especially GPS) is removed before an image is stored.</summary>
public class ImageSanitizerTests
{
    /// <summary>Minimal JPEG with an APP1 Exif segment containing a GPS IFD and the given orientation.</summary>
    private static byte[] JpegWithExif(ushort orientation, int width = 40, int height = 20)
    {
        using var bmp = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bmp))
        {
            canvas.Clear(SKColors.Blue);
            using var red = new SKPaint { Color = SKColors.Red };
            canvas.DrawRect(0, 0, width / 2f, height, red); // left half red
        }
        using var img = SKImage.FromBitmap(bmp);
        var jpeg = img.Encode(SKEncodedImageFormat.Jpeg, 95).ToArray();

        // TIFF (little endian): IFD0 with Orientation (0x0112) and GPSInfo pointer (0x8825) -> GPS IFD with GPSLatitudeRef 'N'.
        var tiff = new List<byte> { 0x49, 0x49, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00 };
        void U16(ushort v) { tiff.Add((byte)v); tiff.Add((byte)(v >> 8)); }
        void U32(uint v) { for (var i = 0; i < 4; i++) tiff.Add((byte)(v >> (8 * i))); }
        U16(2);                                             // 2 entries
        U16(0x0112); U16(3); U32(1); U16(orientation); U16(0);
        U16(0x8825); U16(4); U32(1); U32(8 + 2 + 24 + 4);   // GPS IFD right after IFD0
        U32(0);                                             // no next IFD
        U16(1);                                             // GPS IFD: 1 entry
        U16(0x0001); U16(2); U32(2); tiff.AddRange("N\0"u8.ToArray()); tiff.AddRange(new byte[2]);
        U32(0);
        var exif = "Exif\0\0"u8.ToArray().Concat(tiff).ToArray();
        var len = (ushort)(exif.Length + 2);
        var app1 = new byte[] { 0xFF, 0xE1, (byte)(len >> 8), (byte)len }.Concat(exif).ToArray();
        return jpeg.Take(2).Concat(app1).Concat(jpeg.Skip(2)).ToArray(); // after SOI
    }

    private static bool ContainsExif(byte[] bytes) =>
        bytes.AsSpan().IndexOf("Exif\0\0"u8) >= 0;

    [Fact]
    public void Test_image_really_has_exif_and_gps()
    {
        var input = JpegWithExif(1);
        ContainsExif(input).Should().BeTrue();
        using var codec = SKCodec.Create(new MemoryStream(input));
        codec.Should().NotBeNull();
    }

    [Fact]
    public async Task Exif_and_gps_are_removed()
    {
        var result = await ImageSanitizer.SanitizeAsync(new MemoryStream(JpegWithExif(1)), 2048, CancellationToken.None);
        var output = result.Jpeg.ToArray();
        ContainsExif(output).Should().BeFalse();
        output.Take(2).Should().Equal(0xFF, 0xD8); // still a JPEG
        (result.Width, result.Height).Should().Be((40, 20));
    }

    [Fact]
    public async Task Orientation_is_applied_before_the_tag_is_dropped()
    {
        // Orientation 6 = rotate 90° clockwise to display: 40x20 becomes 20x40 and the red half ends up on top.
        var result = await ImageSanitizer.SanitizeAsync(new MemoryStream(JpegWithExif(6)), 2048, CancellationToken.None);
        (result.Width, result.Height).Should().Be((20, 40));
        using var bmp = SKBitmap.Decode(result.Jpeg.ToArray());
        bmp.GetPixel(10, 5).Red.Should().BeGreaterThan(200);
        bmp.GetPixel(10, 35).Blue.Should().BeGreaterThan(200);
    }

    [Fact]
    public async Task Large_images_are_scaled_down()
    {
        var result = await ImageSanitizer.SanitizeAsync(new MemoryStream(JpegWithExif(1, 3000, 1500)), 2048, CancellationToken.None);
        (result.Width, result.Height).Should().Be((2048, 1024));
    }

    [Theory]
    [InlineData(SKEncodedOrigin.TopLeft, 0, 0)]
    [InlineData(SKEncodedOrigin.TopRight, 2, 0)]
    [InlineData(SKEncodedOrigin.BottomRight, 2, 1)]
    [InlineData(SKEncodedOrigin.BottomLeft, 0, 1)]
    [InlineData(SKEncodedOrigin.LeftTop, 0, 0)]
    [InlineData(SKEncodedOrigin.RightTop, 1, 0)]
    [InlineData(SKEncodedOrigin.RightBottom, 1, 2)]
    [InlineData(SKEncodedOrigin.LeftBottom, 0, 2)]
    public void Every_exif_orientation_moves_the_top_left_pixel_to_the_right_place(SKEncodedOrigin origin, int x, int y)
    {
        // 3x2 source, only the top-left pixel is red
        using var src = new SKBitmap(3, 2);
        src.Erase(SKColors.Black);
        src.SetPixel(0, 0, SKColors.Red);
        using var result = ImageSanitizer.ApplyOrientation(src, origin);
        result.GetPixel(x, y).Should().Be(SKColors.Red, origin.ToString());
    }

    [Fact]
    public async Task Garbage_is_rejected_with_a_vietnamese_message()
    {
        var act = () => ImageSanitizer.SanitizeAsync(new MemoryStream("not an image"u8.ToArray()), 2048, CancellationToken.None);
        (await act.Should().ThrowAsync<TourV.Application.Common.AppException>()).Which.Errors!["file"][0]
            .Should().Be("Không đọc được tệp ảnh.");
    }
}
