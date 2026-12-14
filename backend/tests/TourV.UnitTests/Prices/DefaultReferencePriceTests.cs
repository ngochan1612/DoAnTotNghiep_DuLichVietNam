using FluentAssertions;
using TourV.Application.Places;
using TourV.Infrastructure.Seed;

namespace TourV.UnitTests.Prices;

/// <summary>Chốt 09/12/2026: default reference prices by kind of place, filled in by the project owner.</summary>
public class DefaultReferencePriceTests
{
    [Theory]
    [InlineData("food", "Phở Thìn", DefaultPriceGroup.Eatery)]
    [InlineData("food", "Nhà hàng Ngon", DefaultPriceGroup.Restaurant)]
    [InlineData("food", "NHÀ HÀNG: Hải Sản Bé Mặn", DefaultPriceGroup.Restaurant)]
    [InlineData("food", "The Deck Restaurant", DefaultPriceGroup.Restaurant)]
    [InlineData("food", "Buffet Hoàng Yến", DefaultPriceGroup.Restaurant)]
    [InlineData("food", "Quán Nhà Hàng Xóm", DefaultPriceGroup.Restaurant)] // whole words "nhà hàng" are enough
    [InlineData("food", "Restaurantia", DefaultPriceGroup.Eatery)]
    [InlineData("cafe", "Cộng Cà Phê", DefaultPriceGroup.Cafe)]
    [InlineData("sightseeing", "Dinh Độc Lập", DefaultPriceGroup.Attraction)]
    [InlineData("nature", "Vịnh Hạ Long", DefaultPriceGroup.Attraction)]
    [InlineData("culture-history", "Bảo tàng Chứng tích", DefaultPriceGroup.Attraction)]
    [InlineData("lodging", "Khách sạn Rex", DefaultPriceGroup.LodgingNight)]
    public void The_group_comes_from_the_category_and_the_name(string category, string name, DefaultPriceGroup expected) =>
        DefaultPriceRules.GroupFor(category, name).Should().Be(expected);

    [Theory]
    [InlineData("hospital")]
    [InlineData("police")]
    [InlineData(null)]
    public void Emergency_facilities_have_no_default_price(string? category) =>
        DefaultPriceRules.GroupFor(category, "Bệnh viện Chợ Rẫy").Should().BeNull();

    [Theory]
    [InlineData(null, 500_000L, false)]
    [InlineData(300_000L, null, false)]
    [InlineData(0L, 500_000L, false)]
    [InlineData(600_000L, 500_000L, false)]
    [InlineData(300_000L, 300_000L, true)]
    [InlineData(300_000L, 800_000L, true)]
    public void A_row_needs_both_prices_in_order(long? min, long? max, bool valid) =>
        DefaultPriceRules.IsValid(min, max).Should().Be(valid);

    [Fact]
    public void The_seed_file_skips_empty_and_invalid_rows()
    {
        const string json = """
        {
          "_comment": "x",
          "prices": [
            { "group": "Eatery", "min": null, "max": null, "unit": "người" },
            { "group": "LodgingNight", "min": 300000, "max": 800000, "unit": "đêm", "source": "Khảo sát", "sourceUrl": "https://example.org/gia" },
            { "group": "LodgingNight", "min": 1, "max": 2, "unit": "đêm" },
            { "group": "Cafe", "min": 50000, "max": 20000 },
            { "group": "Spa", "min": 1000, "max": 2000 },
            { "group": "attraction", "min": 20000, "max": 100000, "sourceUrl": "javascript:alert(1)" }
          ]
        }
        """;
        var items = DefaultPriceCatalog.Parse(json);
        items.Should().HaveCount(2);
        var room = DefaultPriceRules.Find(items, DefaultPriceGroup.LodgingNight)!;
        (room.Min, room.Max, room.Unit, room.Source, room.SourceUrl).Should().Be((300_000L, 800_000L, "đêm", "Khảo sát", "https://example.org/gia"));
        var ticket = DefaultPriceRules.Find(items, DefaultPriceGroup.Attraction)!;
        ticket.SourceUrl.Should().BeNull();
        ticket.Unit.Should().Be("người");
        DefaultPriceRules.Find(items, DefaultPriceGroup.Eatery).Should().BeNull();
        DefaultPriceRules.Find(items, null).Should().BeNull();
    }

    [Fact]
    public void The_shipped_seed_file_parses()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "data", "seed", DefaultPriceCatalog.FileName))) dir = dir.Parent;
        dir.Should().NotBeNull();
        var act = () => DefaultPriceCatalog.Parse(File.ReadAllText(Path.Combine(dir!.FullName, "data", "seed", DefaultPriceCatalog.FileName)));
        act.Should().NotThrow();
    }
}
