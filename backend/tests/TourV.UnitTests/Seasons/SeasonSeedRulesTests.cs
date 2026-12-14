using FluentAssertions;
using TourV.Application.Seasons;

namespace TourV.UnitTests.Seasons;

/// <summary>MU01 seed: which draft a checked season replaces, province names, keywords too broad to link places.</summary>
public class SeasonSeedRulesTests
{
    private static readonly Dictionary<int, string> Provinces = new()
    {
        [8] = "Tuyên Quang", [14] = "Sơn La", [46] = "Huế", [68] = "Lâm Đồng", [79] = "TP. Hồ Chí Minh",
    };

    [Theory]
    [InlineData("Mùa khô Phú Quốc", "Mùa khô biển đảo Phú Quốc", true)]
    [InlineData("Lễ hội chùa Hương", "Lễ hội Chùa Hương", true)]
    [InlineData("Mùa hoa cà phê", "Mùa hoa cà phê Tây Nguyên", true)]
    [InlineData("Mùa săn mây Tà Xùa", "Mùa săn mây Tà Xùa", true)]
    [InlineData("Mùa lúa chín Mù Cang Chải", "Mùa lúa chín vùng cao Tây Bắc", false)]
    [InlineData("Mùa nước nổi An Giang", "Mùa nước nổi Rừng tràm Trà Sư", false)]
    [InlineData("Mùa mưa bão miền Trung", "Mùa mưa bão Huế", false)]
    public void A_draft_is_the_same_season_when_all_its_words_are_in_the_checked_name(string draft, string checkedName, bool same) =>
        SeasonSeedRules.SameSeason(draft, checkedName).Should().Be(same);

    [Fact]
    public void Provinces_are_found_by_name_and_province_names_are_not_place_keywords()
    {
        SeasonSeedRules.ProvinceId("Huế", Provinces).Should().Be(46);
        SeasonSeedRules.ProvinceId("Hồ Chí Minh", Provinces).Should().Be(79);
        SeasonSeedRules.ProvinceId("Lam Dong", Provinces).Should().Be(68);
        SeasonSeedRules.ProvinceId("Hà Giang", Provinces).Should().BeNull("a former province is not a province of the seed");

        SeasonSeedRules.IsProvinceName("Sơn La", Provinces).Should().BeTrue();
        SeasonSeedRules.IsProvinceName("Hà Giang", Provinces).Should().BeTrue("former provinces are as broad");
        SeasonSeedRules.IsProvinceName("Mộc Châu", Provinces).Should().BeFalse();
        SeasonSeedRules.IsProvinceName("Đại Nội Huế", Provinces).Should().BeFalse();
    }
}
