using FluentAssertions;
using TourV.Application.Ai;
using TourV.Domain.Common;

namespace TourV.UnitTests.Ai;

/// <summary>AI02 "Ghi chú" (chốt 04/12/2026): places named in the note keep the day the user asked for.</summary>
public class TripNoteTests
{
    private static readonly DateOnly Start = new(2026, 12, 11);

    private static NoteCandidate Place(string name, int ratings = 0, params string[] otherNames) =>
        new(Guid.NewGuid(), name, [TextNormalizer.ForSearch(name), .. otherNames.Select(TextNormalizer.ForSearch)], ratings);

    private static readonly NoteCandidate BenThanh = Place("Chợ Bến Thành", 40);
    private static readonly NoteCandidate CuChi = Place("Địa đạo Củ Chi", 30);
    private static readonly NoteCandidate Dinh = Place("Dinh Độc Lập", 25);
    private static readonly NoteCandidate HoGuom = Place("Hồ Hoàn Kiếm", 50, "Hồ Gươm");
    private static readonly NoteCandidate[] All = [BenThanh, CuChi, Dinh, HoGuom, Place("Chùa"), Place("Bến Thành Bakery")];

    private static IReadOnlyList<NotePlaceDto> Find(string note, int days = 3) => TripNote.FindPlaces(note, All, Start, days);

    [Fact]
    public void Each_place_takes_the_day_written_before_it()
    {
        var found = Find("Ngày 1 đi Chợ Bến Thành, ngày 2 đi Địa đạo Củ Chi.");
        found.Select(f => (f.Name, f.Day)).Should().Equal(("Chợ Bến Thành", 1), ("Địa đạo Củ Chi", 2));
    }

    [Fact]
    public void A_day_written_after_the_place_counts_too_but_not_across_sentences()
    {
        Find("Muốn ghé Dinh Độc Lập vào ngày 3").Single().Day.Should().Be(3);
        // The day belongs to the next sentence: Dinh Độc Lập has no fixed day.
        Find("Muốn ghé Dinh Độc Lập. Ngày 2 nghỉ ngơi.").Single().Day.Should().BeNull();
    }

    [Theory]
    [InlineData("ngày đầu tiên đi chợ bến thành", 1)]
    [InlineData("Ngày cuối: Chợ Bến Thành mua quà", 3)]
    [InlineData("12/12 ghé Chợ Bến Thành", 2)]         // the trip starts on 11/12
    [InlineData("ngày 13/12/2026 đi Chợ Bến Thành", 3)]  // "ngày 13" is not read as day 13
    [InlineData("Ngay thu 2 di cho ben thanh", 2)]      // written without diacritics
    [InlineData("ngày 9 đi Chợ Bến Thành", null)]       // outside the 3-day trip
    public void Day_markers(string note, int? day) => Find(note).Single().Day.Should().Be(day);

    [Fact]
    public void Names_match_whole_words_longest_first_and_by_other_names()
    {
        // "Bến Thành Bakery" is longer than "Chợ Bến Thành"... but only the words written count.
        Find("ngày 1 Bến Thành Bakery").Select(f => f.Name).Should().Equal("Bến Thành Bakery");
        Find("ngày 2 dạo Hồ Gươm buổi tối").Single().Should().Be(new NotePlaceDto(HoGuom.Id, "Hồ Hoàn Kiếm", 2));
        // Too short to be a place ("Chùa"), and no partial words.
        Find("ngày 1 đi chùa, ngày 2 đi chợ bến thànhh").Should().BeEmpty();
    }

    [Fact]
    public void At_most_five_places_once_each()
    {
        var many = Enumerable.Range(1, 8).Select(i => Place($"Điểm Thử Số {i}")).ToList();
        var note = string.Join(", ", many.Select(m => m.Name)) + ", Điểm Thử Số 1";
        TripNote.FindPlaces(note, many, Start, 3).Should().HaveCount(TripNote.MaxPins).And.OnlyHaveUniqueItems(p => p.PlaceId);
    }

    [Fact]
    public void Clean_removes_emails_and_phone_numbers_before_the_llm()
    {
        TripNote.Clean("Ngày 1 đi Chợ Bến Thành,\n gọi 0901 234 567 hoặc +84901234567, mail an.nguyen@gmail.com")
            .Should().Be("Ngày 1 đi Chợ Bến Thành, gọi [đã ẩn] hoặc [đã ẩn], mail [đã ẩn]");
        // Dates, budgets and day numbers stay.
        TripNote.Clean("12/12 đi chợ, ngân sách 500.000 đ").Should().Be("12/12 đi chợ, ngân sách 500.000 đ");
        TripNote.Clean("   ").Should().BeNull();
        TripNote.Clean(new string('a', 400))!.Length.Should().Be(TripNote.MaxLength);

        // RedactPii keeps line breaks so multi-line notes do not bleed day markers across lines.
        var redacted = TripNote.RedactPii("Chợ Bến Thành\nNgày 2 đi Dinh Độc Lập, gọi 0901 234 567 hoặc test@example.com");
        redacted.Should().Be("Chợ Bến Thành\nNgày 2 đi Dinh Độc Lập, gọi [đã ẩn] hoặc [đã ẩn]");
        Find(redacted!).Select(f => (f.Name, f.Day)).Should().Equal(("Chợ Bến Thành", (int?)null), ("Dinh Độc Lập", 2));
    }

    // ---- pins applied to the model's answer ----

    private static ParsedItinerary Plan(params string[][] days) =>
        new(true, null, days.Select((codes, i) => new ParsedDay(i + 1, codes.Select(c => new ParsedItem(c, null, null)).ToList())).ToList(),
            null, days.Sum(d => d.Length), 0);

    private static string[][] Codes(ParsedItinerary p) => p.Days.OrderBy(d => d.Day).Select(d => d.Items.Select(i => i.PlaceCode).ToArray()).ToArray();

    [Fact]
    public void A_pinned_place_is_moved_to_its_day_or_added_when_the_model_forgot_it()
    {
        var plan = Plan(["p2", "p5"], ["p6", "p3"]);
        var result = ItineraryDraftService.WithPins(plan, [("p2", 2), ("p3", 2), ("p4", 1)], 2);
        Codes(result).Should().BeEquivalentTo(new[] { new[] { "p5", "p4" }, new[] { "p6", "p3", "p2" } }, o => o.WithStrictOrdering());
        result.Returned.Should().Be(plan.Returned + 1, "p4 was added");
    }

    [Fact]
    public void A_pinned_place_without_a_day_is_kept_where_it_is_or_added_to_the_shortest_day()
    {
        var plan = Plan(["p2", "p5", "p7"], ["p6"]);
        Codes(ItineraryDraftService.WithPins(plan, [("p2", null), ("p3", null)], 2))
            .Should().BeEquivalentTo(new[] { new[] { "p2", "p5", "p7" }, new[] { "p6", "p3" } }, o => o.WithStrictOrdering());
    }
}
