using FluentAssertions;
using TourV.Application.Seasons;
using TourV.Domain.Seasons;

namespace TourV.UnitTests.Seasons;

/// <summary>AI01 tab strip "Đang vào mùa đẹp tháng này": in-season provinces from the seasons table.</summary>
public class InSeasonProvincesTests
{
    private static readonly DateTime Checked = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private static InSeasonCandidate S(string name, int province, int start, int end, SeasonKind kind = SeasonKind.Flower,
        bool verified = false, int places = 0) =>
        new(Guid.NewGuid(), name, kind, province, $"Tỉnh {province:00}", start, end, verified ? Checked : null, places, null);

    [Fact]
    public void Only_non_hazard_seasons_covering_the_month_count_and_hazard_provinces_are_left_out()
    {
        var picked = InSeasonProvinces.Pick([
            S("Mùa hoa", 1, 12, 1),
            S("Mùa lúa", 2, 9, 10),            // not this month
            S("Mùa hoa cải", 3, 11, 12),
            S("Mùa bão", 3, 9, 12, SeasonKind.Hazard),
            S("Mùa lũ", 4, 10, 12, SeasonKind.Hazard),
        ], 12, 5);

        picked.Select(p => p.ProvinceId).Should().Equal(1);
    }

    [Fact]
    public void Verified_seasons_come_first_then_more_places_one_season_per_province()
    {
        var picked = InSeasonProvinces.Pick([
            S("Mùa nháp", 1, 12, 12, places: 9),
            S("Mùa đã kiểm tra ít điểm", 2, 12, 12, verified: true, places: 1),
            S("Mùa đã kiểm tra nhiều điểm", 3, 12, 12, verified: true, places: 4),
            S("Mùa nháp khác", 2, 12, 12, places: 20),
        ], 12, 5);

        picked.Select(p => p.ProvinceId).Should().Equal(3, 2, 1);
        picked[1].SeasonName.Should().Be("Mùa đã kiểm tra ít điểm", "a verified season beats a draft of the same province");
        picked[1].Verified.Should().BeTrue();
        picked[2].Verified.Should().BeFalse();
    }

    [Theory]
    [InlineData(3, 3)]
    [InlineData(0, 1)]
    [InlineData(100, 6)]
    public void The_limit_is_clamped(int limit, int expected)
    {
        var seasons = Enumerable.Range(1, 6).Select(i => S($"Mùa {i}", i, 1, 12)).ToList();
        InSeasonProvinces.Pick(seasons, 6, limit).Should().HaveCount(expected);
    }
}
