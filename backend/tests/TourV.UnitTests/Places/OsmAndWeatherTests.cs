using FluentAssertions;
using TourV.Application.Places;
using TourV.Infrastructure.Osm;

namespace TourV.UnitTests.Places;

/// <summary>OSM tag -> category mapping.</summary>
public class OsmPlaceMapperTests
{
    private static OsmMapping? Map(params (string Key, string Value)[] tags) =>
        OsmPlaceMapper.Map(tags.ToDictionary(t => t.Key, t => t.Value));

    [Theory]
    [InlineData("amenity", "cafe", "cafe")]
    [InlineData("amenity", "restaurant", "food")]
    [InlineData("tourism", "hotel", "lodging")]
    [InlineData("tourism", "guest_house", "lodging")]
    [InlineData("tourism", "hostel", "lodging")]
    [InlineData("tourism", "museum", "culture-history")]
    [InlineData("tourism", "attraction", "sightseeing")]
    [InlineData("tourism", "viewpoint", "sightseeing")]
    public void Spec_mapping(string key, string value, string category)
    {
        Map((key, value))!.CategoryCode.Should().Be(category);
    }

    [Fact]
    public void One_market_mapped_three_times_is_kept_once_but_two_markets_with_the_same_name_far_apart_stay()
    {
        var kept = OsmPlaceMapper.KeepDistinct([
            ("cho cao lanh", 10.4535, 105.6379, 1, "way/170190898"),
            ("cho cao lanh", 10.4541, 105.6363, 1, "way/170190960"),
            ("cho cao lanh", 10.4546, 105.6372, 2, "way/1025703504"),
            ("cho ben thanh", 10.7726, 106.6980, 1, "way/39514795"),
            ("cho ben thanh", 12.2137, 109.1967, 1, "way/1258471548"),
            ("cho da lat", 11.9435, 108.4372, 1, "node/1152317883"),
            ("cho da lat", 11.9434, 108.4372, 1, "relation/4119185"),
        ]);
        kept.Should().Equal(2, 3, 4, 6); // best score; both Bến Thành (300 km apart); the relation over the node
    }

    [Fact]
    public void Markets_are_sightseeing_with_local_food_and_a_market_attraction_keeps_its_landmark_tag()
    {
        var market = Map(("amenity", "marketplace"))!;
        market.CategoryCode.Should().Be("sightseeing");
        market.TagCodes.Should().Equal("local-food");
        Map(("amenity", "marketplace"), ("tourism", "attraction"))!.TagCodes.Should().Equal("landmark");
    }

    [Theory]
    [InlineData("hotel")]
    [InlineData("guest_house")]
    [InlineData("hostel")]
    public void Lodging_gets_its_category_but_no_interest_tag(string value)
    {
        Map(("tourism", value))!.TagCodes.Should().BeEmpty();
    }

    [Fact]
    public void Nature_and_heritage_mapping()
    {
        var park = Map(("boundary", "national_park"))!;
        park.CategoryCode.Should().Be("nature");
        park.TagCodes.Should().Equal("national-park");
        park.IsOutdoor.Should().BeTrue();
        Map(("natural", "beach"))!.TagCodes.Should().Equal("beach");
        Map(("natural", "cave_entrance"), ("tourism", "attraction"))!.CategoryCode.Should().Be("nature");
        Map(("amenity", "place_of_worship"), ("historic", "temple"))!.TagCodes.Should().BeEquivalentTo("religious", "heritage");
        Map(("historic", "citadel"))!.Should().Match<OsmMapping>(m => m.CategoryCode == "culture-history" && m.IsOutdoor);
        Map(("tourism", "attraction"), ("historic", "monument"))!.CategoryCode.Should().Be("culture-history");
    }

    [Fact]
    public void Theme_parks_peaks_lakes_islands_and_parks_are_mapped()
    {
        Map(("tourism", "theme_park"))!.Should().Match<OsmMapping>(m => m.CategoryCode == "sightseeing" && m.IsOutdoor);
        Map(("tourism", "aquarium"))!.Should().Match<OsmMapping>(m => m.CategoryCode == "sightseeing" && !m.IsOutdoor);
        Map(("natural", "peak"))!.TagCodes.Should().Equal("mountain");
        Map(("natural", "water"))!.CategoryCode.Should().Be("nature");
        Map(("place", "island"))!.Should().Match<OsmMapping>(m => m.CategoryCode == "nature" && m.TagCodes.Contains("island"));
        Map(("leisure", "park"))!.Should().Match<OsmMapping>(m => m.CategoryCode == "sightseeing" && m.IsOutdoor);
        Map(("place", "village")).Should().BeNull();
    }

    [Fact]
    public void Restaurants_are_tagged_local_food_unless_cuisine_is_foreign()
    {
        Map(("amenity", "restaurant"))!.TagCodes.Should().Equal("local-food");
        Map(("amenity", "restaurant"), ("cuisine", "vietnamese;noodle"))!.TagCodes.Should().Equal("local-food");
        Map(("amenity", "restaurant"), ("cuisine", "pizza"))!.TagCodes.Should().BeEmpty();
    }

    [Fact]
    public void Unrelated_objects_are_skipped()
    {
        Map(("shop", "supermarket")).Should().BeNull();
        Map(("amenity", "hospital"))!.CategoryCode.Should().Be("hospital"); // emergency facility (AT03)
        Map(("amenity", "police"))!.CategoryCode.Should().Be("police");
        Map(("amenity", "fuel"))!.CategoryCode.Should().Be("fuel");
        Map(("historic", "no")).Should().BeNull();
    }

    [Theory]
    [InlineData("Thánh địa Mỹ Sơn", "Thánh địa Mỹ Sơn", true)]
    [InlineData("Chùa Thiên Mụ (Huế)", "Chùa Thiên Mụ", true)]
    [InlineData("Chùa Một Cột", "Chua Mot Cot", true)] // OSM name typed without diacritics
    [InlineData("Hội An", "Chợ vải Hội An", false)] // the town article is not the market
    [InlineData("Chợ vải Hội An", "Hội An", false)]
    [InlineData("Hồ", "Hồ", false)] // too short to be trusted
    public void Wikipedia_articles_nearby_match_only_the_same_name(string title, string name, bool matches) =>
        WikiEnricher.TitleMatches(title, [name]).Should().Be(matches);

    [Theory]
    [InlineData("Chợ_Đông_Ba_Huế_(July_2024)_-_img_03.jpg", true)]
    [InlineData("Cột cờ Lũng Cú.JPG", true)]
    [InlineData("Champa_tower.png", true)]
    [InlineData("Vietnam_relief_location_map.svg", false)]
    [InlineData("Map_of_Phu_Yen.png", false)]
    [InlineData("Logo xã Hoà An.png", false)]
    [InlineData("Flag_of_Vietnam.png", false)]
    [InlineData("Bản đồ hành chính.jpg", false)]
    public void Only_photos_are_used_as_place_pictures(string file, bool photo) => WikiEnricher.IsPhoto(file).Should().Be(photo);

    [Fact]
    public void One_area_search_resolves_every_place_inside_it()
    {
        // Search centred on the citadel (Huế); about 0.011° of latitude is 1.2 km.
        (string, IReadOnlyList<string>, double, double) Place(string key, string name, double lat, double lng) => (key, [name], lat, lng);
        var citadel = Place("way/1", "Kinh thành Huế", 16.4698, 107.5786);
        var pagoda = Place("way/2", "Chùa Thiên Mụ", 16.4533, 107.5446);           // ~4 km away, its article is next to it
        var farMuseum = Place("node/3", "Bảo tàng Cổ vật", 16.4698 + 0.011, 107.5786); // same name as an article 1.2 km away
        var hanoi = Place("node/4", "Hồ Hoàn Kiếm", 21.0287, 105.8524);            // outside the 10 km area
        WikiEnricher.GeoArticle Article(string title, double lat, double lng) =>
            new(title, lat, lng, Domain.Common.Geo.HaversineMeters(16.4698, 107.5786, lat, lng));
        List<WikiEnricher.GeoArticle> articles =
        [
            Article("Kinh thành Huế", 16.4700, 107.5780),
            Article("Bảo tàng Cổ vật", 16.4698, 107.5786),
            Article("Chùa Thiên Mụ (Huế)", 16.4535, 107.5448),
        ];

        var resolved = WikiEnricher.MatchArea(16.4698, 107.5786, articles, [citadel, pagoda, farMuseum, hanoi], "way/1");

        resolved.Should().BeEquivalentTo(new (string, string?)[]
        {
            ("way/1", "Kinh thành Huế"), ("way/2", "Chùa Thiên Mụ (Huế)"), ("node/3", null),
        }); // Hà Nội is left for its own search

        // 500 articles (the maximum) only cover up to the farthest one, minus 1 km: the pagoda 4 km away is not resolved yet.
        var crowded = Enumerable.Range(0, WikiEnricher.AreaLimit).Select(i => Article($"Bài {i}", 16.4698 + i * 0.00004, 107.5786)).ToList();
        WikiEnricher.MatchArea(16.4698, 107.5786, crowded, [citadel, pagoda], "way/1").Select(r => r.Key).Should().Equal("way/1");
    }

    [Fact]
    public void Alternative_names_are_searchable_without_repeating_the_official_name()
    {
        var tags = new Dictionary<string, string>
        {
            ["name"] = "Hồ Hoàn Kiếm", ["alt_name"] = "Hồ Gươm;Hồ Lục Thủy", ["name:en"] = "Hoan Kiem Lake", ["old_name"] = "  ",
        };
        OsmPlaceMapper.AlternativeNames(tags).Should().Equal("Hồ Hoàn Kiếm", "Hồ Gươm", "Hồ Lục Thủy", "Hoan Kiem Lake");

        var place = new TourV.Domain.Places.Place();
        place.SetName("Hồ Hoàn Kiếm");
        place.SetAliases(OsmPlaceMapper.AlternativeNames(tags).Append("ho guom"));
        place.SearchAliases.Should().Be("ho guom | ho luc thuy | hoan kiem lake");

        place.SetAliases(["Hồ Hoàn Kiếm", null, "x"]);
        place.SearchAliases.Should().BeNull();

        place.SetAliases(Enumerable.Range(1, 100).Select(i => $"ten thu {i:000} rat dai de vuot gioi han"));
        place.SearchAliases!.Length.Should().BeLessThanOrEqualTo(TourV.Domain.Places.Place.SearchAliasesMaxLength);
        place.SearchAliases.Should().EndWith("gioi han"); // whole names only
    }

    [Fact]
    public void Vietnamese_name_and_address()
    {
        var tags = new Dictionary<string, string>
        {
            ["name"] = "Ben Thanh Market", ["name:vi"] = "Chợ Bến Thành",
            ["addr:housenumber"] = "1", ["addr:street"] = "Lê Lợi", ["addr:district"] = "Quận 1", ["addr:city"] = "Thành phố Hồ Chí Minh",
        };
        OsmPlaceMapper.Name(tags).Should().Be("Chợ Bến Thành");
        OsmPlaceMapper.Address(tags).Should().Be("1 Lê Lợi, Quận 1, Thành phố Hồ Chí Minh");
        OsmPlaceMapper.Address(new Dictionary<string, string>()).Should().BeNull();
    }

    [Fact]
    public void Wikipedia_and_wikidata_make_a_place_more_notable()
    {
        var plain = new Dictionary<string, string> { ["tourism"] = "attraction", ["name"] = "A" };
        var famous = new Dictionary<string, string>(plain) { ["wikidata"] = "Q1", ["wikipedia"] = "vi:A" };
        OsmPlaceMapper.NotabilityScore(famous).Should().BeGreaterThan(OsmPlaceMapper.NotabilityScore(plain) + 4);
    }

    [Theory]
    [InlineData("Tỉnh Lào Cai", "lao cai")]
    [InlineData("Thành phố Huế", "hue")]
    [InlineData("TP. Hồ Chí Minh", "ho chi minh")]
    [InlineData("Thành phố Hồ Chí Minh", "ho chi minh")]
    public void Osm_province_names_match_seed_names(string name, string expected)
    {
        OsmFetcher.NormalizeProvinceName(name).Should().Be(expected);
    }

    [Fact]
    public void Wikimedia_urls_and_extract_shortening()
    {
        WikiEnricher.CommonsImageUrl("Chợ Bến Thành.jpg").Should()
            .Be("https://commons.wikimedia.org/wiki/Special:FilePath/Ch%E1%BB%A3_B%E1%BA%BFn_Th%C3%A0nh.jpg?width=1024");
        var text = string.Join(" ", Enumerable.Repeat("Câu này khá dài để kiểm tra.", 60));
        var shortText = WikiEnricher.ShortenExtract(text, 300);
        shortText.Length.Should().BeLessThanOrEqualTo(301);
        shortText.Should().EndWith(".");
    }
}

public class WeatherSummarizerTests
{
    private static ForecastSlot Slot(DateTime utc, double t, string icon = "01d", double pop = 0, string desc = "trời quang") =>
        new(utc, t, t - 1, t + 1, desc, icon, pop);

    [Fact]
    public void Slots_are_grouped_by_vietnam_date()
    {
        var day = new DateTime(2026, 11, 22, 0, 0, 0, DateTimeKind.Utc);
        var slots = new[]
        {
            Slot(day.AddHours(3), 30),   // 10:00 on the 22nd (local)
            Slot(day.AddHours(9), 28),   // 16:00 on the 22nd
            Slot(day.AddHours(18), 24),  // 01:00 on the 23rd
            Slot(day.AddHours(27), 31, "10d", 0.8, "mưa nhẹ"), // 10:00 on the 23rd
        };
        var w = WeatherSummarizer.Summarize(slots, day.AddHours(4))!;
        w.Days.Should().HaveCount(2);
        w.Days[0].Date.Should().Be(new DateOnly(2026, 11, 22));
        w.Days[0].MaxTemperature.Should().Be(31);
        w.Days[0].MinTemperature.Should().Be(27);
        w.Days[1].Icon.Should().Be("10d");
        w.Days[1].RainChance.Should().Be(0.8);
        w.Now.Temperature.Should().Be(30);
    }

    [Fact]
    public void Night_icons_become_day_icons_in_the_daily_summary()
    {
        var day = new DateTime(2026, 11, 22, 15, 0, 0, DateTimeKind.Utc); // 22:00 local
        var w = WeatherSummarizer.Summarize([Slot(day, 25, "02n")], day)!;
        w.Days.Single().Icon.Should().Be("02d");
        w.Now.Icon.Should().Be("02n");
    }

    [Fact]
    public void No_slots_no_summary()
    {
        WeatherSummarizer.Summarize([], DateTime.UtcNow).Should().BeNull();
    }

    [Fact]
    public void Daily_humidity_is_the_average_and_daily_rain_is_the_total()
    {
        var day = new DateTime(2026, 11, 22, 0, 0, 0, DateTimeKind.Utc);
        var slots = new[]
        {
            Slot(day.AddHours(3), 30) with { Humidity = 70, RainMm = 0 },
            Slot(day.AddHours(6), 29) with { Humidity = 80, RainMm = 1.2 },
            Slot(day.AddHours(9), 28) with { Humidity = 91, RainMm = 2.35 },
        };
        var w = WeatherSummarizer.Summarize(slots, day.AddHours(4))!;
        w.Days.Single().Humidity.Should().Be(80);
        w.Days.Single().RainMm.Should().Be(3.6);
        w.Now.Humidity.Should().Be(70);
    }
}

/// <summary>Reading the OpenWeather 5 day / 3 hour response (no network: a stub handler returns the JSON).</summary>
public class OpenWeatherClientTests
{
    private sealed class StubHandler(string json) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) });
    }

    [Fact]
    public async Task Humidity_and_rain_volume_are_read_and_missing_rain_is_zero()
    {
        const string json = """
            { "list": [
              { "dt": 1795327200, "main": { "temp": 30.2, "temp_min": 29, "temp_max": 31, "humidity": 74 },
                "weather": [ { "description": "mưa nhẹ", "icon": "10d" } ], "pop": 0.6, "rain": { "3h": 1.85 } },
              { "dt": 1795338000, "main": { "temp": 27.1, "temp_min": 27, "temp_max": 28, "humidity": 88 },
                "weather": [ { "description": "mây rải rác", "icon": "03n" } ], "pop": 0 }
            ] }
            """;
        var client = new TourV.Infrastructure.Weather.OpenWeatherClient(
            new HttpClient(new StubHandler(json)),
            Microsoft.Extensions.Options.Options.Create(new TourV.Infrastructure.Weather.OpenWeatherOptions { ApiKey = "test" }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<TourV.Infrastructure.Weather.OpenWeatherClient>.Instance);

        var slots = (await client.GetForecastAsync(10.77, 106.70, CancellationToken.None))!;

        slots.Should().HaveCount(2);
        slots[0].Humidity.Should().Be(74);
        slots[0].RainMm.Should().Be(1.85);
        slots[1].Humidity.Should().Be(88);
        slots[1].RainMm.Should().Be(0);
    }
}

public class OsmImporterNameTests
{
    [Theory]
    [InlineData("Lung Khuy Cave", false, "Hang Lùng Khúy", "Hang Lùng Khúy")]
    [InlineData("Pho Minh Pagoda", false, "Chùa Phổ Minh (Buôn Ma Thuột)", "Chùa Phổ Minh")]
    [InlineData("Chùa Một Cột", false, "Chùa Một Cột (Hà Nội)", "Chùa Một Cột")]
    [InlineData("Lung Khuy Cave", true, "Hang Lùng Khúy", "Lung Khuy Cave")]
    [InlineData("Lung Khuy Cave", false, null, "Lung Khuy Cave")]
    public void English_osm_names_are_replaced_by_the_vietnamese_wikipedia_title(string osm, bool hasNameVi, string? title, string expected)
    {
        OsmImporter.VietnameseName(osm, hasNameVi, title).Should().Be(expected);
    }
}
