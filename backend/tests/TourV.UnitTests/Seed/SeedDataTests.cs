using System.Text.Json;
using FluentAssertions;
using NetTopologySuite.Geometries;
using TourV.Domain.Common;

namespace TourV.UnitTests.Seed;

public class SeedDataTests
{
    private static string SeedDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "data", "seed");
            if (Directory.Exists(candidate)) return candidate;
        }
        throw new DirectoryNotFoundException("data/seed not found");
    }

    private static JsonElement Read(string file, string array) =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(SeedDir(), file))).RootElement.GetProperty(array);

    [Fact]
    public void There_are_34_provinces_with_unique_codes_and_id_equal_to_code()
    {
        var provinces = Read("provinces.json", "provinces").EnumerateArray().ToList();
        provinces.Should().HaveCount(34);
        provinces.Select(p => p.GetProperty("code").GetString()).Should().OnlyHaveUniqueItems();
        provinces.Should().OnlyContain(p => p.GetProperty("id").GetInt32() == int.Parse(p.GetProperty("code").GetString()!));
        provinces.Select(p => p.GetProperty("name").GetString()).Should().Contain(new[] { "Hà Nội", "TP. Hồ Chí Minh", "Lâm Đồng" });
    }

    [Fact]
    public void Categories_match_the_spec()
    {
        var all = Read("categories.json", "categories").EnumerateArray().ToList();
        static bool Emergency(JsonElement c) => c.TryGetProperty("isEmergency", out var e) && e.GetBoolean();
        all.Where(c => !Emergency(c)).Select(c => c.GetProperty("name").GetString())
            .Should().Equal("Tham quan", "Ẩm thực", "Cà phê", "Lưu trú", "Thiên nhiên", "Văn hóa – Lịch sử");
        // AT03: hospitals, clinics, police, fuel stations (OSM mapping of tài liệu đặc tả section 11)
        all.Where(Emergency).Select(c => c.GetProperty("code").GetString())
            .Should().BeEquivalentTo("hospital", "clinic", "police", "fuel");
    }

    [Fact]
    public void Interests_are_travel_interests_without_hotels_or_guest_houses()
    {
        // Decided on 2026-12-04: lodging is not a travel interest (TK04); lodging places keep their category.
        var tags = Read("tags.json", "tags").EnumerateArray().ToList();
        tags.Select(t => t.GetProperty("code").GetString()).Should().NotContain(["hotel", "homestay"]);
        tags.Select(t => t.GetProperty("id").GetInt32()).Should().OnlyHaveUniqueItems().And.NotContain([12, 13]);
        tags.Should().HaveCountGreaterThanOrEqualTo(3, "a user must be able to pick at least 3 interests");
    }

    [Fact]
    public void Only_112_is_seeded_as_a_national_emergency_number()
    {
        // Decided on 2026-12-04: 113, 114 and 115 are left out of the directory, 112 stays first.
        var hotlines = Read("hotlines.json", "hotlines").EnumerateArray().ToList();
        var national = hotlines.Where(h => h.GetProperty("type").GetString() == "National").ToList();
        national.Select(h => h.GetProperty("number").GetString()).Should().Equal("112");
        national.Select(h => h.TryGetProperty("provinceId", out var _p)).Should().OnlyContain(has => !has);
    }

    [Fact]
    public void Every_province_has_its_traffic_police_hotline_with_the_source()
    {
        // From https://csgt.bocongan.gov.vn/duong-day-nong (read 2026-12-05). Never seeded as verified: the admin checks them (QT05).
        var provinces = Read("provinces.json", "provinces").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).ToList();
        var traffic = Read("hotlines.json", "hotlines").EnumerateArray()
            .Where(h => h.GetProperty("type").GetString() == "Other" && h.GetProperty("name").GetString()!.Contains("Cảnh sát giao thông"))
            .ToList();
        traffic.Select(h => h.GetProperty("provinceId").GetInt32()).Should().BeEquivalentTo(provinces, "one number for each of the 34 provinces");
        traffic.Should().OnlyContain(h => System.Text.RegularExpressions.Regex.IsMatch(h.GetProperty("number").GetString()!, "^0[35789][0-9]{8}$"));
        traffic.Should().OnlyContain(h => h.GetProperty("sourceUrl").GetString() == "https://csgt.bocongan.gov.vn/duong-day-nong");
        traffic.Select(h => h.TryGetProperty("verifiedAt", out var _v)).Should().OnlyContain(has => !has);
    }

    [Fact]
    public void Season_draft_uses_real_provinces_valid_months_and_kinds_and_stays_unverified()
    {
        var provinces = Read("provinces.json", "provinces").EnumerateArray().Select(p => p.GetProperty("id").GetInt32()).ToHashSet();
        var seasons = Read("seasons.json", "seasons").EnumerateArray().ToList();
        seasons.Should().HaveCountGreaterThanOrEqualTo(20);
        seasons.Should().OnlyContain(s => provinces.Contains(s.GetProperty("provinceId").GetInt32()));
        seasons.Should().OnlyContain(s => TourV.Domain.Seasons.SeasonCalendar.IsValidMonth(s.GetProperty("startMonth").GetInt32())
                                          && TourV.Domain.Seasons.SeasonCalendar.IsValidMonth(s.GetProperty("endMonth").GetInt32()));
        seasons.Select(s => Enum.TryParse<TourV.Domain.Seasons.SeasonKind>(s.GetProperty("kind").GetString(), true, out var _k)).Should().OnlyContain(ok => ok);
        seasons.Select(s => s.TryGetProperty("verifiedAt", out var _v)).Should().OnlyContain(has => !has, "the draft is checked by the admin, never pre-verified");
        seasons.Select(s => (s.GetProperty("name").GetString(), s.GetProperty("provinceId").GetInt32())).Should().OnlyHaveUniqueItems();
        // Names say where: "Mùa mưa bão Huế", "Mùa mưa bão Đà Nẵng"... never the same name for several provinces
        seasons.Select(s => s.GetProperty("name").GetString()).Should().OnlyHaveUniqueItems();
        // Every season says where to read more (official weather service for hazards); this is not a verification
        seasons.Should().OnlyContain(s => s.GetProperty("sourceUrl").GetString()!.StartsWith("https://")
                                          && s.GetProperty("sourceNote").GetString()!.Length > 0 && s.GetProperty("sourceNote").GetString()!.Length <= 300);
        seasons.Where(s => s.GetProperty("kind").GetString() == "Hazard")
            .Should().OnlyContain(s => s.GetProperty("sourceUrl").GetString() == "https://nchmf.gov.vn/");
    }

    [Fact]
    public void Checked_season_set_names_real_provinces_valid_kinds_months_sources_and_commons_covers()
    {
        var provinces = Read("provinces.json", "provinces").EnumerateArray()
            .ToDictionary(p => p.GetProperty("id").GetInt32(), p => p.GetProperty("name").GetString()!);
        var seasons = Read("tourv-seasons-seed.json", "seasons").EnumerateArray().ToList();
        seasons.Should().NotBeEmpty();
        seasons.Should().OnlyContain(s => TourV.Application.Seasons.SeasonSeedRules.ProvinceId(s.GetProperty("provinceName").GetString()!, provinces) != null);
        seasons.Should().OnlyContain(s => Enum.IsDefined((TourV.Domain.Seasons.SeasonKind)s.GetProperty("kind").GetInt32()));
        seasons.Should().OnlyContain(s => TourV.Domain.Seasons.SeasonCalendar.IsValidMonth(s.GetProperty("startMonth").GetInt32())
                                          && TourV.Domain.Seasons.SeasonCalendar.IsValidMonth(s.GetProperty("endMonth").GetInt32()));
        seasons.Select(s => s.GetProperty("name").GetString()).Should().OnlyHaveUniqueItems();
        seasons.Should().OnlyContain(s => s.GetProperty("sourceUrl").GetString()!.StartsWith("https://") && s.GetProperty("sourceNote").GetString()!.Length > 0);
        // photos only from Wikimedia Commons
        seasons.Select(s => s.GetProperty("coverImageUrl")).Where(c => c.ValueKind == JsonValueKind.String)
            .Should().OnlyContain(c => c.GetString()!.StartsWith("https://upload.wikimedia.org/wikipedia/commons/"));
    }
}

public class GeoTests
{
    [Fact]
    public void Point_uses_longitude_as_X_and_latitude_as_Y()
    {
        var p = Geo.Point(latitude: 10.7769, longitude: 106.7009);
        p.X.Should().Be(106.7009);
        p.Y.Should().Be(10.7769);
        p.SRID.Should().Be(4326);
    }

    [Fact]
    public void Clockwise_polygon_is_reoriented_for_sql_server_geography()
    {
        // clockwise square
        var cw = Geo.Factory.CreatePolygon(new[]
        {
            new Coordinate(106, 10), new Coordinate(106, 11), new Coordinate(107, 11), new Coordinate(107, 10), new Coordinate(106, 10),
        });
        cw.Shell.IsCCW.Should().BeFalse();

        var fixedPolygon = (Polygon)Geo.OrientForGeography(cw);
        fixedPolygon.Shell.IsCCW.Should().BeTrue();
        fixedPolygon.Area.Should().Be(cw.Area);
    }
}
