using FluentAssertions;
using TourV.Application.Places;

namespace TourV.UnitTests.Places;

/// <summary>DD01: "khu du lịch" / "KDL" in a search (chốt 12/12/2026).</summary>
public class PlaceKeywordTests
{
    [Theory]
    [InlineData("khu du lịch", "")]
    [InlineData("Khu Du Lịch Đà Lạt", "Đà Lạt")]
    [InlineData("khu du lich vung tau", "vung tau")]
    [InlineData("KDL Suối Tiên", "Suối Tiên")]
    [InlineData("Đà Lạt kdl", "Đà Lạt")]
    public void Tourist_area_words_are_taken_out_of_the_query(string query, string rest) =>
        PlaceKeyword.TouristAreaRest(query).Should().Be(rest);

    [Theory]
    [InlineData("du lịch Đà Lạt")]
    [InlineData("nhà nghỉ du lịch")]
    [InlineData("kdlx")]
    [InlineData("Hồ Gươm")]
    public void Other_queries_are_not_tourist_area_searches(string query) =>
        PlaceKeyword.TouristAreaRest(query).Should().BeNull();
}
