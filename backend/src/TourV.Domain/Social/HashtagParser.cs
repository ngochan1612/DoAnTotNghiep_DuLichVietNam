using System.Text.RegularExpressions;
using TourV.Domain.Common;

namespace TourV.Domain.Social;

/// <summary>Finds #hashtags in a post ("#ĐàLạt", "#cafe_sai_gon"). The search key has no diacritics.</summary>
public static partial class HashtagParser
{
    public const int MaxLength = 50;
    public const int MaxPerPost = 20;

    [GeneratedRegex(@"(?<![\p{L}\p{M}\p{N}_])#([\p{L}\p{M}\p{N}_]{1,50})")]
    private static partial Regex TagRegex();

    public static IReadOnlyList<(string Key, string Display)> Parse(string? content)
    {
        if (string.IsNullOrEmpty(content)) return [];
        return TagRegex().Matches(content)
            .Select(m => m.Groups[1].Value)
            .Where(t => t.Any(char.IsLetter))
            .Select(t => (Key: Normalize(t), Display: t))
            .Where(t => t.Key.Length > 0)
            .DistinctBy(t => t.Key)
            .Take(MaxPerPost)
            .ToList();
    }

    public static string Normalize(string tag) => TextNormalizer.ForSearch(tag.TrimStart('#')).Replace(" ", "");
}
