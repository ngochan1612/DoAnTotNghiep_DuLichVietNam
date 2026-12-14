using FluentAssertions;
using TourV.Application.Ai;

namespace TourV.UnitTests.Ai;

/// <summary>CB01: reading what the question is about, and keeping only the place codes sent to the model.</summary>
public class TravelChatTests
{
    private static readonly (int Id, string Name)[] Provinces =
    [
        (1, "Hà Nội"), (46, "Huế"), (48, "Đà Nẵng"), (68, "Lâm Đồng"), (79, "TP. Hồ Chí Minh"), (91, "An Giang"), (37, "Ninh Bình"),
        (14, "Sơn La"), (24, "Bắc Ninh"), (8, "Tuyên Quang"),
    ];

    [Theory]
    [InlineData("Đi Đà Lạt 2 ngày nên ghé đâu?", 68)]
    [InlineData("Ăn gì ở Sài Gòn bây giờ?", 79)]
    [InlineData("TP. Hồ Chí Minh có bảo tàng nào hay?", 79)]
    [InlineData("Vũng Tàu cuối tuần", 79)]
    [InlineData("Hà Nội có gì vui", 1)]
    [InlineData("Huế mùa này đẹp không", 46)]
    [InlineData("phu quoc co bai bien nao dep", 91)]
    [InlineData("Hội An về đêm", 48)]
    [InlineData("Tràng An đi thuyền mất bao lâu", 37)]
    [InlineData("Lục Ngạn có gì chơi?", 24)]
    [InlineData("Mộc Châu mùa hoa mận", 14)]
    [InlineData("Phú Quốc nên ở đâu", 91)]
    [InlineData("Quán cà phê nào đẹp?", null)]
    [InlineData("Cho mình hỏi an toàn không", null)]
    public void Province_is_found_by_its_name_a_former_province_or_a_famous_destination(string text, int? expected)
    {
        ChatContextDetector.DetectProvince(text, Provinces).Should().Be(expected);
    }

    [Theory]
    [InlineData("cà phê Đà Lạt", "")]
    [InlineData("phở Hà Nội", "pho")]
    [InlineData("khách sạn ở Phú Quốc", "")]
    [InlineData("bun bo hue Sài Gòn", "bun bo")] // "hue" reads as the province Huế
    [InlineData("Chợ Bến Thành", "cho ben thanh")]
    public void Leftover_keeps_only_the_words_that_are_neither_an_area_nor_a_kind(string text, string expected) =>
        ChatContextDetector.Leftover(text, Provinces).Should().Be(expected);

    [Theory]
    [InlineData("Thanh", 0, false, false)]
    [InlineData("Lyn", 0, false, false)]
    [InlineData("bình thường", 0, false, false)]
    [InlineData("Da Lat", 0, false, false)]
    [InlineData("Coffee One Day", 0, false, true)]
    [InlineData("Enjoy", 3, false, true)]
    [InlineData("Holeworker", 0, true, true)]
    public void Suggested_places_need_a_name_a_traveller_can_use(string name, int ratings, bool photo, bool expected) =>
        ChatPlaceFilter.IsClearName(name, ratings, photo, ["Lâm Đồng", "Đà Lạt"]).Should().Be(expected);

    [Theory]
    [InlineData("Đi Lục Ngạn mùa vải nên ghé đâu?", 24, "Lục Ngạn (Bắc Ninh)", "Lục Ngạn", 25)]
    [InlineData("Mộc Châu có gì đẹp", 14, "Mộc Châu (Sơn La)", "Mộc Châu", 25)]
    [InlineData("phu quoc an gi ngon", 91, "Phú Quốc (An Giang)", "Phú Quốc", 25)]
    [InlineData("Hà Giang cuối tuần", 8, "Hà Giang (nay thuộc Tuyên Quang)", "Hà Giang", 60)]
    [InlineData("Lục Ngạn, Bắc Giang có quán ăn nào", 24, "Lục Ngạn (Bắc Ninh)", "Lục Ngạn", 25)]
    [InlineData("Đà Lạt, Lâm Đồng có gì", 68, "Đà Lạt (Lâm Đồng)", "Đà Lạt", 25)]
    [InlineData("Ăn gì ở Sài Gòn?", 79, "TP. Hồ Chí Minh", "TP. Hồ Chí Minh", 0)]
    [InlineData("Hà Nội có gì vui", 1, "Hà Nội", "Hà Nội", 0)]
    public void District_or_destination_gives_its_province_and_a_centre_without_asking(string text, int province, string name, string label, double radiusKm)
    {
        var area = ChatContextDetector.DetectArea(text, Provinces);

        area.Should().NotBeNull();
        area!.ProvinceId.Should().Be(province);
        area.Name.Should().Be(name);
        area.Label.Should().Be(label);
        area.RadiusKm.Should().Be(radiusKm);
        (area.Lat is not null).Should().Be(radiusKm > 0, "a destination or former province has a centre, a whole province has none");
    }

    [Fact]
    public void Every_destination_centre_lies_in_Vietnam()
    {
        var all = new[] { "Lục Ngạn", "Mộc Châu", "Phú Quốc", "Côn Đảo", "Sa Pa", "Hội An", "Mũi Cà Mau", "Bản Giốc", "Cô Tô" };
        var provinces = Enumerable.Range(1, 96).Select(i => (i, $"Tỉnh số {i}"));
        foreach (var name in all)
        {
            var area = ChatContextDetector.DetectArea(name, provinces);
            area.Should().NotBeNull(name);
            area!.Lat.Should().BeInRange(8.3, 23.4, name);
            area.Lng.Should().BeInRange(102.1, 109.5, name);
        }
    }

    [Theory]
    [InlineData("Quán cà phê view đẹp ở Đà Lạt", new[] { "cafe" })]
    [InlineData("Khách sạn gần biển ở Nha Trang", new[] { "lodging", "nature" })]
    [InlineData("Ăn gì ngon ở Huế?", new[] { "food" })]
    [InlineData("Mình chưa đi Huế bao giờ", new string[0])]
    public void Kind_of_place_is_read_from_keywords(string text, string[] expected)
    {
        ChatContextDetector.DetectCategories(text).Should().BeEquivalentTo(expected);
    }

    [Fact]
    public void Only_codes_sent_to_the_model_are_kept_in_order_and_removed_from_the_text()
    {
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var codes = new Dictionary<string, Guid> { ["p1"] = p1, ["p2"] = p2 };

        var f = ChatAnswerFormatter.Format("Bạn nên ghé Chợ Đà Lạt [p2] và Hồ Xuân Hương (P1). Quán X [p9] thì chưa rõ. Chợ lần nữa [p2].", codes);

        f.Text.Should().Be("Bạn nên ghé Chợ Đà Lạt và Hồ Xuân Hương. Chợ lần nữa.");
        f.PlaceIds.Should().Equal(p2, p1);
        f.Removed.Should().Be(1);

        // Multi-line bullet list: only the hallucinated bullet is removed, abbreviations like "TP." stay intact.
        var bullets = ChatAnswerFormatter.Format("- Chợ Đà Lạt [p2] ở TP. Đà Lạt.\n- Quán Bịa [p88]: rất ngon.\n- Hồ Xuân Hương [p1].", codes);
        bullets.Text.Should().Be("- Chợ Đà Lạt ở TP. Đà Lạt.\n- Hồ Xuân Hương.");
        bullets.PlaceIds.Should().Equal(p2, p1);
        bullets.Removed.Should().Be(1);
    }

    [Fact]
    public void A_place_named_without_its_code_is_still_listed_after_the_cited_ones()
    {
        var market = Guid.NewGuid();
        var lake = Guid.NewGuid();
        var f = ChatAnswerFormatter.Format("Ghé hồ xuân hương buổi sáng, chiều sang Chợ Đà Lạt [p1].",
            new Dictionary<string, Guid> { ["p1"] = market, ["p2"] = lake },
            new Dictionary<Guid, string> { [market] = "Chợ Đà Lạt", [lake] = "Hồ Xuân Hương" });
        f.PlaceIds.Should().Equal(market, lake);

        // Whole-word match only: "Chợ Mơ" must not match inside "Chợ Mới".
        var choMo = Guid.NewGuid();
        var partial = ChatAnswerFormatter.Format("Bạn nên ghé Chợ Mới buổi sáng.",
            new Dictionary<string, Guid> { ["p1"] = choMo },
            new Dictionary<Guid, string> { [choMo] = "Chợ Mơ" });
        partial.PlaceIds.Should().BeEmpty();
    }

    [Theory]
    [InlineData("{\"XQ Cafe\":[123, \"Cà phê\"]}", true)]
    [InlineData("```json\n[{\"a\":1}]\n```", true)]
    [InlineData("- Hồ Xuân Hương: dạo bộ buổi sáng.", false)]
    public void Answers_shaped_like_data_are_detected(string answer, bool expected)
    {
        ChatAnswerFormatter.LooksLikeData(answer).Should().Be(expected);
    }

    [Theory]
    [InlineData("Tháng này nên đi đâu cho mát?", true, "cool")]
    [InlineData("Muốn đi biển cuối tuần", true, "beach")]
    [InlineData("Gợi ý chỗ đi chơi bây giờ", true, "season")]
    [InlineData("Quán phở ngon", false, null)]
    public void Open_questions_without_a_place_are_read_by_theme(string question, bool open, string? theme)
    {
        // CB01: "đi đâu cho mát" with no province asks for a nationwide suggestion by month and climate
        ChatContextDetector.DetectOpenIntent(question).Should().Be((open, theme));
    }
}
