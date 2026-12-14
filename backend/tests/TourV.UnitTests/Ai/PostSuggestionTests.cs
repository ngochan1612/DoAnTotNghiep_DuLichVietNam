using FluentAssertions;
using TourV.Application.Ai;
using TourV.Domain.Ai;

namespace TourV.UnitTests.Ai;

/// <summary>AI03: reading and cleaning the post suggestion returned by Llama.</summary>
public class PostSuggestionTests
{
    [Fact]
    public void Json_inside_extra_text_is_read_and_hashtags_are_cleaned()
    {
        const string reply = """
            Đây là gợi ý của mình:
            {"title":"**Một buổi chiều ở Đà Lạt**","content":"Mình ghé chợ Đà Lạt lúc chiều, không khí se lạnh rất dễ chịu.",
             "hashtags":["#DaLat","Đà Lạt","#da-lat ","#ChoDaLat","123","#","#CaPhe","#SanMay","#ThongReo","#DuLich"]}
            """;

        var p = PostSuggestionParser.Parse(reply);

        p.Success.Should().BeTrue();
        p.Title.Should().Be("Một buổi chiều ở Đà Lạt", "markdown bold is removed");
        p.Content.Should().StartWith("Mình ghé chợ Đà Lạt");
        p.Hashtags.Should().Equal(["#DaLat", "#ChoDaLat", "#CaPhe", "#SanMay", "#ThongReo", "#DuLich"],
            "'Đà Lạt' and '#da-lat' are the same tag as '#DaLat' once spaces, dashes and diacritics go; " +
            "numbers only and empty tags are dropped; at most 6 are kept");
        PostSuggestionParser.CleanHashtag("Đà Lạt").Should().Be("#ĐàLạt", "the display form keeps Vietnamese letters");
    }

    [Theory]
    [InlineData(null, "rỗng")]
    [InlineData("không có json", "Không tìm thấy")]
    [InlineData("""{"title":"","content":"Nội dung"}""", "title")]
    [InlineData("""{"title":"Tiêu đề"}""", "content")]
    [InlineData("""{"title":"Tiêu đề","content":"x",""", "Không tìm thấy")]
    public void Invalid_answers_are_rejected_with_a_reason_for_the_retry(string? reply, string reason)
    {
        var p = PostSuggestionParser.Parse(reply);
        p.Success.Should().BeFalse();
        p.Error.Should().Contain(reason);
    }

    [Fact]
    public void Long_title_and_content_are_cut_on_a_word()
    {
        var longTitle = string.Join(' ', Enumerable.Repeat("Đà Lạt mộng mơ", 20));
        var p = PostSuggestionParser.Parse($$"""{"title":"{{longTitle}}","content":"Ngắn thôi.","hashtags":[]}""");
        p.Title.Length.Should().BeLessThanOrEqualTo(PostSuggestionParser.MaxTitleLength + 1);
        p.Title.Should().EndWith("…");
        p.Hashtags.Should().BeEmpty();
    }

    [Fact]
    public void Chat_has_its_own_larger_hourly_limit()
    {
        AiRequestLog.LimitPerHour(AiKinds.Itinerary).Should().Be(10);
        AiRequestLog.LimitPerHour(AiKinds.Post).Should().Be(10);
        AiRequestLog.LimitPerHour(AiKinds.Chat).Should().Be(30);
    }

    [Fact]
    public void The_prompt_gives_each_place_its_description_as_the_only_facts_to_use()
    {
        var dinh = new PostPromptPlace(Guid.NewGuid(), "Dinh Độc Lập", "Văn hóa – Lịch sử", "TP. Hồ Chí Minh", ["Di tích"],
            "Dinh Độc Lập là một tòa dinh thự tại TP. Hồ Chí Minh.\n\nHiện nay là di tích quốc gia đặc biệt.");
        var cafe = new PostPromptPlace(Guid.NewGuid(), "Cà phê Mây", "Cà phê", null, [], "  ");

        var list = PostPrompt.PlaceList([dinh, cafe]);

        list.Should().Be(
            "- Dinh Độc Lập (Văn hóa – Lịch sử, TP. Hồ Chí Minh) – Di tích\n" +
            "  Thông tin: Dinh Độc Lập là một tòa dinh thự tại TP. Hồ Chí Minh. Hiện nay là di tích quốc gia đặc biệt.\n" +
            "- Cà phê Mây (Cà phê)\n" +
            "  Thông tin: Chưa có dữ liệu", "a place without a description says so, and the model states no facts about it");
    }

    [Fact]
    public void A_long_description_is_cut_at_a_sentence_end_within_the_limit()
    {
        var sentence = new string('a', 199) + ". ";
        var longText = string.Concat(Enumerable.Repeat(sentence, 5));

        var shortened = PostPrompt.ShortDescription(longText)!;

        shortened.Length.Should().BeLessThanOrEqualTo(PostPrompt.MaxDescriptionLength);
        shortened.Should().EndWith(".").And.HaveLength(2 * sentence.Length - 1);
        PostPrompt.ShortDescription(new string('b', 600))!.Should().EndWith("…", "no sentence end: cut and marked");
        PostPrompt.ShortDescription(null).Should().BeNull();
    }
}

public class PostSuggestionHashtagTests
{
    [Fact]
    public void Hashtags_written_at_the_end_of_the_content_move_to_the_hashtag_list()
    {
        const string reply = """
            {"title":"Dinh Độc Lập","content":"Mình đã ghé Dinh Độc Lập, nơi từng là nơi làm việc của Tổng thống. #DinhDocLap #TPHCM #Di TichLichSu #TenDiaDiem","hashtags":[]}
            """;

        var p = PostSuggestionParser.Parse(reply);

        p.Success.Should().BeTrue();
        p.Content.Should().Be("Mình đã ghé Dinh Độc Lập, nơi từng là nơi làm việc của Tổng thống.");
        p.Hashtags.Should().Equal(["#DinhDocLap", "#TPHCM", "#DiTichLichSu"], "the prompt's placeholder example is dropped");
    }

    [Fact]
    public void A_hash_sign_inside_a_sentence_stays_in_the_content()
    {
        PostSuggestionParser.SplitTrailingHashtags("Quán số #1 của mình ở Đà Lạt, rất đáng ghé.")
            .Should().Be(("Quán số #1 của mình ở Đà Lạt, rất đáng ghé.", (IReadOnlyList<string>)[]));
    }
}
