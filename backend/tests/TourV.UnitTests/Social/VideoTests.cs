using System.Buffers.Binary;
using System.Text;
using FluentAssertions;
using TourV.Infrastructure.Media;

namespace TourV.UnitTests.Social;

/// <summary>XH08: video length and size read from the MP4 boxes; location metadata removed like EXIF GPS for images.</summary>
public class VideoTests
{
    private static byte[] Box(string type, params byte[][] payload)
    {
        var body = payload.SelectMany(p => p).ToArray();
        var box = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        Encoding.Latin1.GetBytes(type).CopyTo(box, 4);
        body.CopyTo(box, 8);
        return box;
    }

    private static byte[] U32(uint v) { var b = new byte[4]; BinaryPrimitives.WriteUInt32BigEndian(b, v); return b; }
    private static byte[] I32(int v) { var b = new byte[4]; BinaryPrimitives.WriteInt32BigEndian(b, v); return b; }
    private static byte[] Zeros(int n) => new byte[n];

    /// <summary>A minimal MP4: ftyp, moov (mvhd, video trak with tkhd, udta/©xyz location), mdat.</summary>
    public static byte[] Mp4(uint timescale, uint duration, bool portrait, string? location = "+10.7714+106.7030/", string brand = "isom")
    {
        var mvhd = Box("mvhd", Zeros(4), Zeros(8), U32(timescale), U32(duration), Zeros(80));
        var matrix = portrait
            ? new[] { I32(0), I32(0x10000), I32(0), I32(-0x10000), I32(0), I32(0), I32(0), I32(0), I32(0x40000000) }
            : new[] { I32(0x10000), I32(0), I32(0), I32(0), I32(0x10000), I32(0), I32(0), I32(0), I32(0x40000000) };
        var tkhd = Box("tkhd", [Zeros(4), Zeros(20), Zeros(8), Zeros(8), .. matrix, U32(1920u << 16), U32(1080u << 16)]);
        var trak = Box("trak", tkhd);
        var udta = location is null ? Array.Empty<byte>() : Box("udta", Box("©xyz", Zeros(4), Encoding.ASCII.GetBytes(location)));
        var moov = Box("moov", mvhd, trak, udta);
        var mdat = Box("mdat", Encoding.ASCII.GetBytes("frames... +10.7714+106.7030 ...frames"));
        return [.. Box("ftyp", Encoding.ASCII.GetBytes(brand), Zeros(4), Encoding.ASCII.GetBytes("isommp41")), .. moov, .. mdat];
    }

    [Fact]
    public void Duration_and_displayed_size_are_read_and_a_portrait_video_is_rotated()
    {
        var info = VideoSanitizer.Inspect(Mp4(1000, 45_300, portrait: true))!;
        info.DurationSeconds.Should().BeApproximately(45.3, 0.001);
        (info.Width, info.Height).Should().Be((1080, 1920));
        info.QuickTime.Should().BeFalse();

        var landscape = VideoSanitizer.Inspect(Mp4(600, 600 * 61, portrait: false, brand: "qt  "))!;
        landscape.DurationSeconds.Should().Be(61);
        (landscape.Width, landscape.Height).Should().Be((1920, 1080));
        landscape.QuickTime.Should().BeTrue();
    }

    [Fact]
    public void Not_a_video_is_rejected()
    {
        VideoSanitizer.Inspect(Encoding.ASCII.GetBytes("GIF89a this is not an mp4")).Should().BeNull();
        VideoSanitizer.Inspect([]).Should().BeNull();
    }

    [Fact]
    public void Location_in_the_metadata_is_removed_and_the_media_data_is_untouched()
    {
        var video = Mp4(1000, 10_000, portrait: true);
        var moovEnd = Encoding.Latin1.GetString(video).IndexOf("mdat", StringComparison.Ordinal);

        VideoSanitizer.StripLocation(video).Should().Be(1);

        var text = Encoding.Latin1.GetString(video);
        text[..moovEnd].Should().NotContain("10.7714").And.Contain("+00.0000+000.0000/");
        text[moovEnd..].Should().Contain("+10.7714+106.7030", "the frames are not modified");
        VideoSanitizer.Inspect(video)!.DurationSeconds.Should().Be(10, "the file still reads after cleaning");
    }

    [Fact]
    public void A_3gpp_location_box_becomes_free_space()
    {
        var loci = Box("loci", Zeros(4), Encoding.ASCII.GetBytes("vi"), I32(0x0A_C5_00), I32(0x6A_B3_00));
        var moov = Box("moov", Box("mvhd", Zeros(4), Zeros(8), U32(1000), U32(5000), Zeros(80)), Box("udta", loci));
        byte[] video = [.. Box("ftyp", Encoding.ASCII.GetBytes("3gp4"), Zeros(4)), .. moov];

        VideoSanitizer.StripLocation(video).Should().Be(1);
        Encoding.Latin1.GetString(video).Should().NotContain("loci").And.Contain("free");
    }
}
