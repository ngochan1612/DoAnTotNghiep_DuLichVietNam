using FluentAssertions;
using TourV.Application.Places;
using TourV.Domain.Places;
using TourV.Infrastructure.Seed;

namespace TourV.UnitTests.Places;

/// <summary>Cover photos (chốt 04/12/2026): official photo, else public post photo, else a labelled illustration.</summary>
public class PlaceCoverTests
{
    private static PlaceIllustration Item(string key, string[] categories, string[] keywords, string[]? unaccented = null, bool isDefault = false) =>
        new(key, categories, keywords, unaccented ?? [], isDefault, $"https://img/{key}.jpg", $"{key} author · CC0 · Wikimedia Commons", $"https://page/{key}");

    private static readonly IllustrationMatcher Matcher = new([
        Item("banh-mi", ["food"], ["bánh mì"]),
        Item("pho", ["food"], ["phở"], ["pho"]),
        Item("noodles", ["food"], ["bún", "mì"], ["bun", "mi"]),
        Item("vegetarian", ["food"], ["chay"]),
        Item("food", ["food"], [], isDefault: true),
        Item("homestay", ["lodging"], ["homestay"]),
        Item("lodging", ["lodging"], [], isDefault: true),
    ]);

    [Theory]
    [InlineData("food", "Phở Thìn Lò Đúc", "pho")]
    [InlineData("food", "PHỞ GÀ NAM ĐỊNH", "pho")]
    [InlineData("food", "Bánh mì Huỳnh Hoa", "banh-mi")] // not "mì" (noodles): the first matching item wins
    [InlineData("food", "Bún chả Hương Liên", "noodles")]
    [InlineData("food", "Nhà hàng chay Hoa Đăng", "vegetarian")]
    [InlineData("lodging", "Mây Homestay Đà Lạt", "homestay")]
    [InlineData("lodging", "Khách sạn Rex", "lodging")]
    public void Picks_the_illustration_from_the_dish_or_kind_in_the_name(string category, string name, string expected) =>
        Matcher.Match(category, name)!.Key.Should().Be(expected);

    [Theory]
    [InlineData("Quán Ăn Phố Cổ")]   // phố (street) is not phở
    [InlineData("Cơm Phổ Thông")]
    [InlineData("Chạy Bộ Quán")]     // chạy is not chay
    [InlineData("Mít Tố Nữ")]        // whole words only: "mít" is not "mì"
    public void Diacritics_and_whole_words_matter(string name) =>
        Matcher.Match("food", name)!.Key.Should().Be("food");

    [Fact]
    public void Words_written_without_diacritics_match_only_when_the_whole_name_has_none()
    {
        Matcher.Match("food", "Pho 24")!.Key.Should().Be("pho");
        Matcher.Match("food", "Bun Bo Hue O Xuan")!.Key.Should().Be("noodles");
        // The name has diacritics, so "Pho" here is read as written (phố), not as phở.
        Matcher.Match("food", "Pho Cổ Quán")!.Key.Should().Be("food");
    }

    [Fact]
    public void Categories_without_illustrations_keep_the_icon()
    {
        Matcher.Match("sightseeing", "Phở Cổ Viewpoint").Should().BeNull();
        Matcher.Match("hospital", "Bệnh viện Chợ Rẫy").Should().BeNull();
        Matcher.Match(null, "Phở Thìn").Should().BeNull();
        // The phở keyword belongs to food only: a café is never shown a bowl of phở.
        Matcher.Match("cafe", "Pho Co Cafe").Should().BeNull();
    }

    [Fact]
    public void Words_are_lower_case_composed_and_split_on_punctuation()
    {
        // "phở" typed with combining marks (decomposed) still matches.
        IllustrationMatcher.Words("PHỞ - Bò, Gà").Should().Equal("phở", "bò", "gà");
        IllustrationMatcher.HasMarks("Pho 24").Should().BeFalse();
        IllustrationMatcher.HasMarks("Phở 24").Should().BeTrue();
        IllustrationMatcher.HasMarks("Đồng Xanh").Should().BeTrue();
    }

    [Fact]
    public void Official_photo_beats_post_photo_beats_illustration()
    {
        var official = new PlaceImage { Url = "https://img/official.jpg", Attribution = "Wikimedia Commons", SourceUrl = "https://page/official" };
        var illustration = Item("pho", ["food"], ["phở"]);

        PlaceCover.Choose(official, "/media/posts/a.jpg", illustration)
            .Should().Be(new PlaceCover("https://img/official.jpg", PlaceCoverKind.Official, "Wikimedia Commons", "https://page/official"));
        PlaceCover.Choose(null, "/media/posts/a.jpg", illustration)
            .Should().Be(new PlaceCover("/media/posts/a.jpg", PlaceCoverKind.Post, null, null));
        PlaceCover.Choose(null, null, illustration)
            .Should().Be(new PlaceCover("https://img/pho.jpg", PlaceCoverKind.Illustration, "pho author · CC0 · Wikimedia Commons", "https://page/pho"));
        PlaceCover.Choose(null, null, null).Should().Be(PlaceCover.None);
    }

    // ---- the real catalog, data/seed/place-illustrations.json ----

    private static IReadOnlyList<PlaceIllustration> RealCatalog()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var path = Path.Combine(d.FullName, "data", "seed", PlaceIllustrationCatalog.FileName);
            if (File.Exists(path)) return PlaceIllustrationCatalog.Parse(File.ReadAllText(path));
        }
        throw new FileNotFoundException(PlaceIllustrationCatalog.FileName);
    }

    [Fact]
    public void Catalog_uses_free_licence_commons_photos_with_credit_and_one_default_per_category()
    {
        var items = RealCatalog();
        items.Should().NotBeEmpty();
        items.Select(i => i.Key).Should().OnlyHaveUniqueItems();
        items.Should().OnlyContain(i => i.ImageUrl.StartsWith("https://commons.wikimedia.org/wiki/Special:FilePath/"));
        items.Should().OnlyContain(i => i.SourceUrl.StartsWith("https://commons.wikimedia.org/wiki/File:"));
        // Credit: "author · licence · Wikimedia Commons", licence CC0 / CC BY / CC BY-SA only.
        items.Should().OnlyContain(i => i.Attribution.EndsWith(" · Wikimedia Commons") && i.Attribution.Length <= 200);
        items.Should().OnlyContain(i => i.Attribution.Contains(" · CC0 · ") || i.Attribution.Contains(" · CC BY"));

        // Only food, cafés and places to stay get illustrations; never sights (a wrong landmark would mislead) or emergency facilities.
        items.SelectMany(i => i.CategoryCodes).Distinct().Should().BeEquivalentTo("food", "cafe", "lodging");
        foreach (var category in new[] { "cafe", "lodging" })
            items.Count(i => i.IsDefault && i.CategoryCodes.Contains(category)).Should().Be(1, category);
        items.Count(i => i.IsDefault && i.CategoryCodes.Contains("food")).Should().BeInRange(4, 5, "several dishes for restaurants");
    }

    [Fact]
    public void Restaurants_without_a_known_dish_get_one_of_several_dishes_always_the_same_for_a_place()
    {
        var matcher = new IllustrationMatcher(RealCatalog());
        var ids = Enumerable.Range(0, 200).Select(i => new Guid(i, 7, 9, [1, 2, 3, 4, 5, 6, 7, (byte)(i * 37)])).ToList();
        var picked = ids.Select(id => matcher.Match("food", "Quán Ăn Phố Cổ", id)!.Key).ToList();

        picked.Distinct().Should().HaveCountGreaterThanOrEqualTo(4, "neighbouring restaurants do not all show the same photo");
        picked.GroupBy(k => k).Should().OnlyContain(g => g.Count() >= 20, "the dishes are spread out");
        ids.Select(id => matcher.Match("food", "Quán Ăn Phố Cổ", id)!.Key).Should().Equal(picked, "stable for a place");
        IllustrationMatcher.StableIndex(Guid.Parse("6f1c2a3b-4d5e-4f60-8a7b-9c0d1e2f3a4b"), 4)
            .Should().Be(IllustrationMatcher.StableIndex(Guid.Parse("6f1c2a3b-4d5e-4f60-8a7b-9c0d1e2f3a4b"), 4));

        // A dish in the name still wins, whatever the place; cafés keep their single default
        ids.Select(id => matcher.Match("food", "Phở Thìn", id)!.Key).Distinct().Should().Equal("pho");
        ids.Select(id => matcher.Match("food", "Bánh xèo Mười Xiềm", id)!.Key).Distinct().Should().Equal("food-banh-xeo");
        ids.Select(id => matcher.Match("cafe", "Quán Gió", id)!.Key).Distinct().Should().Equal("cafe");
    }

    [Theory]
    [InlineData("food", "Phở Thìn Lò Đúc", "pho")]
    [InlineData("food", "Pho 24", "pho")]
    [InlineData("food", "Quán Ăn Phố Cổ", "food")]
    [InlineData("food", "Bánh Mì Huỳnh Hoa", "banh-mi")]
    [InlineData("food", "Bún bò Huế O Xuân", "noodles")]
    [InlineData("food", "Mì Ý Pasta Fresca", "pizza")]
    [InlineData("food", "Lẩu Dê Lâm Ký", "hotpot")]
    [InlineData("food", "Cơm Tấm Ba Ghiền", "rice")]
    [InlineData("food", "Sushi Hokkaido Sachi", "japanese")]
    [InlineData("food", "Nhà Hàng Chay Hoa Đăng", "vegetarian")]
    [InlineData("cafe", "Highlands Coffee", "cafe")]
    [InlineData("cafe", "Trà sữa Gong Cha", "milk-tea")]
    [InlineData("cafe", "Pho Co Cafe", "cafe")]
    [InlineData("lodging", "Mây Homestay", "homestay")]
    [InlineData("lodging", "Khách sạn Rex", "lodging")]
    public void Catalog_matches_real_place_names(string category, string name, string expected) =>
        new IllustrationMatcher(RealCatalog()).Match(category, name)!.Key.Should().Be(expected);

    [Fact]
    public void Catalog_has_nothing_for_sights()
    {
        var matcher = new IllustrationMatcher(RealCatalog());
        matcher.Match("sightseeing", "Chợ Bến Thành").Should().BeNull();
        matcher.Match("culture-history", "Chùa Một Cột").Should().BeNull();
        matcher.Match("nature", "Vịnh Hạ Long").Should().BeNull();
    }
}
