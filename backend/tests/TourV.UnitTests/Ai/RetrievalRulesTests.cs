using FluentAssertions;
using TourV.Application.Ai;
using TourV.Domain.Places;

namespace TourV.UnitTests.Ai;

/// <summary>Retrieval rules of AI02 and CB01 chốt 13/12/2026 (quality score, kind mix, follow-up, keywords, typos, note filters, summary).</summary>
public class RetrievalRulesTests
{
    private static readonly (int Id, string Name)[] Provinces =
        [(68, "Lâm Đồng"), (79, "TP. Hồ Chí Minh"), (48, "Đà Nẵng"), (56, "Khánh Hòa"), (22, "Quảng Ninh")];

    [Fact]
    public void A_documented_sight_scores_above_a_vague_name_without_data()
    {
        var famous = PlaceQuality.Score(PlaceCoverKind.Official, true, true, 1, 4, clearName: true);
        var busy = PlaceQuality.Score(PlaceCoverKind.Illustration, false, true, 20, 4.2, clearName: true);
        var vague = PlaceQuality.Score(PlaceCoverKind.None, false, false, 0, 0, clearName: false);
        famous.Should().BeGreaterThan(busy);
        vague.Should().BeLessThan(5);
        PlaceQuality.Score(PlaceCoverKind.Official, true, true, 100, 5, true).Should().BeLessThanOrEqualTo(100);
    }

    [Fact]
    public void Blend_weights_quality_three_times_the_personal_rank()
    {
        PlaceQuality.Blend(80, null, 50).Should().BeApproximately(0.60, 1e-9);
        PlaceQuality.Blend(20, 0, 50).Should().BeApproximately(0.40, 1e-9);
    }

    [Fact]
    public void A_general_question_gets_mostly_sights_then_meals_and_cafes_interleaved()
    {
        var pool = Enumerable.Range(0, 20).Select(i => (Guid.NewGuid(), "food", 0.9 - i * 0.01))
            .Concat(Enumerable.Range(0, 10).Select(i => (Guid.NewGuid(), "nature", 0.5 - i * 0.01)))
            .Concat(Enumerable.Range(0, 5).Select(i => (Guid.NewGuid(), "cafe", 0.4 - i * 0.01)))
            .Concat([(Guid.NewGuid(), "lodging", 1.0)]).ToList();
        var ids = ChatCandidateMix.Compose(pool, new HashSet<string>(), 15);
        var kinds = ids.Select(id => pool.First(p => p.Item1 == id).Item2).ToList();
        kinds.Should().HaveCount(15).And.NotContain("lodging");
        kinds.Count(k => k == "nature").Should().Be(8);
        kinds.Take(3).Should().Equal("nature", "nature", "food");
    }

    [Fact]
    public void A_question_about_one_kind_gets_only_that_kind_best_first()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var ids = ChatCandidateMix.Compose([(a, "cafe", 0.3), (Guid.NewGuid(), "food", 0.9), (b, "cafe", 0.8)], new HashSet<string> { "cafe" }, 15);
        ids.Should().Equal(b, a);
    }

    [Theory]
    [InlineData("Còn Đà Lạt thì sao?", true)]
    [InlineData("vậy còn ở đó ăn gì", true)]
    [InlineData("Có quán nào khác không?", true)]
    [InlineData("Đà Lạt có gì chơi?", false)]
    [InlineData("Hà Nội có gì đẹp", false)]
    public void Only_a_follow_up_keeps_the_previous_kind(string question, bool followUp) =>
        ChatContextDetector.IsFollowUp(question).Should().Be(followUp);

    [Theory]
    [InlineData("Ăn bánh mì ở Sài Gòn hết bao nhiêu tiền?", "banh mi")]
    [InlineData("Phở bò ngon ở Đà Nẵng", "pho bo")]
    [InlineData("Đà Lạt có gì chơi?", "")]
    [InlineData("Nha Trang có quán cà phê nào đẹp không", "")]
    public void Keywords_keep_the_dish_or_need_asked_for(string question, string keywords) =>
        ChatContextDetector.Keywords(question, Provinces).Should().Be(keywords);

    [Theory]
    [InlineData("Đà Lạc có chỗ nào đẹp không", 68)]
    [InlineData("Nha Trag có gì chơi", 56)]
    [InlineData("Hạ Lonh đi đâu", 22)]
    public void A_one_letter_typo_in_a_destination_is_still_understood(string question, int provinceId) =>
        ChatContextDetector.DetectArea(question, Provinces)!.ProvinceId.Should().Be(provinceId);

    [Fact]
    public void The_typo_fallback_needs_the_first_word_exact() =>
        ChatContextDetector.DetectArea("Mình muốn hỏi an toàn không", Provinces).Should().BeNull();

    [Theory]
    [InlineData("Mình không ăn hải sản và đồ cay", new[] { "hai san", "cay" })]
    [InlineData("Tránh bảo tàng, ngày 2 đi chợ", new[] { "bao tang" })]
    [InlineData("không thích cà phê", new[] { "ca phe" })]
    [InlineData("Ngày 1 không đi xa, kiêng thịt chó", new[] { "thit cho" })]
    [InlineData("Ngày 1 đi Chợ Bến Thành", new string[0])]
    public void Negative_phrases_of_the_note_are_read(string note, string[] phrases) =>
        TripAvoid.Phrases(note).Should().Equal(phrases);

    [Fact]
    public void Avoided_phrases_remove_places_by_whole_words_and_by_kind()
    {
        var phrases = TripAvoid.Phrases("không ăn hải sản, không uống cà phê");
        TripAvoid.Excludes("nha hang hai san be man", phrases).Should().BeTrue();
        TripAvoid.Excludes("quan hai sang", phrases).Should().BeFalse();
        TripAvoid.Categories(phrases).Should().Contain("cafe");
    }

    [Fact]
    public void The_summary_is_rebuilt_only_when_the_final_plan_differs_from_the_model()
    {
        (string, int)[] model = [("p1", 1), ("p2", 1), ("p3", 2)];
        TripSummary.Changed(model, [("P1", 1), ("p2", 1), ("p3", 2)]).Should().BeFalse();
        TripSummary.Changed(model, [("p1", 1), ("p3", 1), ("p2", 2)]).Should().BeTrue();
        TripSummary.Build("Huế", [["Hoàng thành", "Chùa Thiên Mụ"], ["Lăng Tự Đức"]])
            .Should().Be("Lịch trình 2 ngày ở Huế. Ngày 1: Hoàng thành, Chùa Thiên Mụ. Ngày 2: Lăng Tự Đức.");
    }

    [Fact]
    public void Trip_dates_name_every_month_crossed()
    {
        TripWhen.Months(new DateOnly(2026, 12, 30), 3).Should().Equal(12, 1);
        TripWhen.Dates(new DateOnly(2026, 12, 20), 3).Should().Be("20/12/2026 – 22/12/2026 (tháng 12)");
    }

    [Theory]
    [InlineData("Rất tiếc, TourV chỉ hỗ trợ thông tin du lịch tại Việt Nam và không cung cấp thông tin về nước ngoài. Nếu bạn muốn, hãy ghé Hồ Gươm.", true)]
    [InlineData("Xin lỗi, câu hỏi này nằm ngoài phạm vi của TourV.", true)]
    [InlineData("Chào bạn, TourV là trợ lý du lịch chuyên về Việt Nam nên hiện không có dữ liệu về các khách sạn ở Paris. Nếu bạn cần chỗ ở tại Đà Lạt…", true)]
    [InlineData("Chào bạn, Trợ lý TourV không hỗ trợ chỉ đường chi tiết nhé. Tuy nhiên, bạn có thể ghé Dinh Độc Lập.", false)]
    [InlineData("Chào bạn, nguyên tắc của TourV là không cung cấp chỉ đường chi tiết. Tuy nhiên, bạn có thể ghé Chợ Bến Thành.", false)]
    [InlineData("Hiện TourV chưa có dữ liệu chi tiết về khu vực này. Một số điểm gần đó: Chợ Đà Lạt.", false)]
    [InlineData("Đà Lạt có Hồ Xuân Hương và Ga Đà Lạt rất đẹp.", false)]
    public void A_declined_question_gets_no_place_cards(string answer, bool refusal) =>
        ChatAnswerFormatter.IsRefusal(answer).Should().Be(refusal);
}
