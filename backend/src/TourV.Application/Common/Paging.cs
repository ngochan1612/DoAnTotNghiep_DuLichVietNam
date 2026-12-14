using System.Buffers.Text;
using System.Globalization;
using System.Text;

namespace TourV.Application.Common;

/// <summary>Page/size pagination (admin lists, place search).</summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int Size, int Total)
{
    public bool HasMore => Page * Size < Total;
}

/// <summary>Cursor pagination (feeds, comments, reviews, notifications). NextCursor is null on the last page.</summary>
public sealed record CursorPage<T>(IReadOnlyList<T> Items, string? NextCursor);

/// <summary>Opaque cursor made of (CreatedAt, Id) of the last item returned.</summary>
public readonly record struct Cursor(DateTime CreatedAt, Guid Id)
{
    public string Encode() =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"{CreatedAt.Ticks.ToString(CultureInfo.InvariantCulture)}_{Id:N}"));

    public static Cursor? Decode(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try
        {
            var text = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(value));
            var parts = text.Split('_');
            if (parts.Length == 2 && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
                && Guid.TryParseExact(parts[1], "N", out var id))
                return new Cursor(new DateTime(ticks, DateTimeKind.Utc), id);
        }
        catch (FormatException)
        {
        }
        throw AppException.BadRequest("invalid_cursor", Messages.InvalidCursor);
    }
}
