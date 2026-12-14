using System.Buffers.Binary;
using System.Text;
using System.Text.RegularExpressions;

namespace TourV.Infrastructure.Media;

/// <summary>
/// XH08: reads and cleans MP4/MOV videos (ISO base media format) without external tools.
/// <list type="bullet">
/// <item><see cref="Inspect"/>: duration (moov/mvhd) and displayed size of the first video track (tkhd, rotation applied).</item>
/// <item><see cref="StripLocation"/>: removes where the video was filmed, like EXIF GPS for images:
/// ISO 6709 coordinates written by Android ("©xyz") and iPhone (location key) are overwritten with zeros, 3GPP "loci" boxes
/// become "free". Only the moov box (metadata) is touched; the media data (mdat) is left as is.</item>
/// </list>
/// </summary>
public static partial class VideoSanitizer
{
    public sealed record Info(double DurationSeconds, int Width, int Height, bool QuickTime);

    private readonly record struct Box(int Start, int Header, int End, string Type)
    {
        public int Content => Start + Header;
    }

    /// <summary>"+10.7714+106.7030/" (Android: %+08.4f%+09.4f) or "+10.7714+106.7030+012.345/" (iPhone, with altitude).</summary>
    [GeneratedRegex(@"[+-]\d{2}\.\d{2,}[+-]\d{3}\.\d{2,}(?:[+-]\d+(?:\.\d+)?)?")]
    private static partial Regex Iso6709();

    public static Info? Inspect(byte[] data)
    {
        var top = Children(data, 0, data.Length);
        var moov = top.FirstOrDefault(b => b.Type == "moov");
        if (moov.Type is null) return null;
        var quickTime = top.FirstOrDefault(b => b.Type == "ftyp") is { Type: not null } ftyp
                        && ftyp.Content + 4 <= ftyp.End && Encoding.Latin1.GetString(data, ftyp.Content, 4) == "qt  ";

        var children = Children(data, moov.Content, moov.End);
        var mvhd = children.FirstOrDefault(b => b.Type == "mvhd");
        if (mvhd.Type is null || mvhd.Content + 32 > mvhd.End) return null;
        var c = mvhd.Content;
        double timescale, duration;
        if (data[c] == 1)
        {
            timescale = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(c + 20));
            duration = BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(c + 24));
        }
        else
        {
            timescale = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(c + 12));
            duration = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(c + 16));
        }
        if (timescale <= 0) return null;

        var (width, height) = (0, 0);
        foreach (var trak in children.Where(b => b.Type == "trak"))
        {
            var tkhd = Children(data, trak.Content, trak.End).FirstOrDefault(b => b.Type == "tkhd");
            if (tkhd.Type is null) continue;
            var t = tkhd.Content;
            var matrix = data[t] == 1 ? t + 52 : t + 40;
            if (matrix + 44 > tkhd.End) continue;
            var w = (int)(BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(matrix + 36)) >> 16);
            var h = (int)(BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(matrix + 40)) >> 16);
            if (w <= 0 || h <= 0) continue; // audio track
            var a = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(matrix));
            var b = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(matrix + 4));
            var rotated = a == 0 && Math.Abs(b) == 0x10000; // 90° or 270°: a portrait video filmed by a phone
            (width, height) = rotated ? (h, w) : (w, h);
            break;
        }
        return new Info(duration / timescale, width, height, quickTime);
    }

    /// <summary>Removes location metadata in place. Returns how many coordinates or location boxes were removed.</summary>
    public static int StripLocation(byte[] data)
    {
        var moov = Children(data, 0, data.Length).FirstOrDefault(b => b.Type == "moov");
        if (moov.Type is null) return 0;
        var removed = 0;

        // 3GPP location box: binary coordinates, renamed to "free" and emptied.
        for (var i = moov.Start + 4; i + 4 <= moov.End; i++)
        {
            if (data[i] != 'l' || data[i + 1] != 'o' || data[i + 2] != 'c' || data[i + 3] != 'i') continue;
            var size = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(i - 4));
            if (size < 8 || size > 4096 || i - 4 + size > moov.End) continue;
            "free"u8.CopyTo(data.AsSpan(i));
            data.AsSpan(i + 4, (int)size - 8).Clear();
            removed++;
        }

        // ISO 6709 text (Android "©xyz", iPhone "com.apple.quicktime.location.ISO6709"): every digit becomes 0.
        var text = Encoding.Latin1.GetString(data, moov.Start, moov.End - moov.Start);
        foreach (Match m in Iso6709().Matches(text))
        {
            for (var k = 0; k < m.Length; k++)
                if (char.IsAsciiDigit(m.Value[k])) data[moov.Start + m.Index + k] = (byte)'0';
            removed++;
        }
        return removed;
    }

    private static List<Box> Children(byte[] d, int from, int to)
    {
        var list = new List<Box>();
        var p = from;
        while (p + 8 <= to)
        {
            long size = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(p));
            var header = 8;
            if (size == 1)
            {
                if (p + 16 > to) break;
                size = (long)BinaryPrimitives.ReadUInt64BigEndian(d.AsSpan(p + 8));
                header = 16;
            }
            else if (size == 0)
            {
                size = to - p;
            }
            if (size < header || p + size > to) break;
            list.Add(new Box(p, header, (int)(p + size), Encoding.Latin1.GetString(d, p + 4, 4)));
            p += (int)size;
        }
        return list;
    }
}
