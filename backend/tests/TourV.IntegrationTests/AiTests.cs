using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TourV.Application.Ai;
using TourV.Application.Itineraries;
using TourV.Application.Journal;
using TourV.Application.Recommendations;
using TourV.Application.Social;
using TourV.Application.Users;
using TourV.Domain.Ai;
using TourV.Domain.Places;
using TourV.Domain.Prices;
using TourV.Domain.Trips;
using TourV.Infrastructure.Persistence;

namespace TourV.IntegrationTests;

/// <summary>AI01 recommendations and AI02 Llama drafts (with a fake model).</summary>
[Collection(ApiCollection.Name)]
public partial class AiTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();

    private async Task TagAsync(Guid placeId, params string[] tagCodes)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var code in tagCodes)
        {
            var tag = await db.Tags.FirstAsync(t => t.Code == code);
            db.PlaceTags.Add(new PlaceTag { PlaceId = placeId, TagId = tag.Id });
        }
        await db.SaveChangesAsync();
    }

    private async Task<PostSuggestionRequest> ConsentAsync(TestUser user, PostSuggestionRequest request)
    {
        var response = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/post-suggestion/preview", user, request);
        response.EnsureSuccessStatusCode();
        return request with { ApprovedContent = (await response.JsonAsync()).GetProperty("content").GetString() };
    }
    [Fact]
    public async Task Recommendations_follow_interests_skip_visited_places_and_explain_themselves()
    {
        var user = await factory.SignUpAsync(_http, "goiy.ai01@example.com");
        // Phú Quốc-like area in An Giang (province 91): beach vs museum vs a visited beach
        var beach = await factory.AddPlaceAsync("Bãi Sao Gợi Ý", 10.0568, 104.0360, provinceId: 91);
        var museum = await factory.AddPlaceAsync("Bảo tàng Gợi Ý", 10.0570, 104.0362, provinceId: 91);
        var visited = await factory.AddPlaceAsync("Bãi Khem Đã Đến", 10.0569, 104.0361, provinceId: 91);
        await TagAsync(beach, "beach");
        await TagAsync(museum, "museum");
        await TagAsync(visited, "beach");

        var beachTag = await TagIdAsync("beach");
        var viewTag = await TagIdAsync("viewpoint");
        var islandTag = await TagIdAsync("island");
        await _http.SendAsync(HttpMethod.Put, "/api/v1/me/interests", user, new UpdateInterestsRequest([beachTag, viewTag, islandTag]))
            .ReadAsync<ProfileDto>();
        await _http.SendAsync(HttpMethod.Post, "/api/v1/checkins", user, new CheckInRequest(visited, 10.0569, 104.0361, null, null))
            .ReadAsync<CheckInDto>();

        (await _http.SendAsync(HttpMethod.Get, "/api/v1/recommendations/places", user)).ShouldBeStatus(400);
        var list = await _http.SendAsync(HttpMethod.Get, "/api/v1/recommendations/places?lat=10.0568&lng=104.036&radiusKm=5", user)
            .ReadAsync<List<RecommendationDto>>();

        list.Select(r => r.Place.Id).Should().NotContain(visited, "places already checked in are excluded");
        list.Select(r => r.Place.Id).Should().ContainInOrder(beach, museum);
        var top = list.First(r => r.Place.Id == beach);
        top.Components.S1Interest.Should().BeGreaterThan(0);
        top.Components.S2Distance.Should().BeGreaterThan(0.9);
        top.Reasons.Should().Contain(r => r.StartsWith("Hợp sở thích: Biển"));
        top.Reasons.Should().Contain(r => r.StartsWith("Cách bạn"));
        list.Should().BeInDescendingOrder(r => r.Score);
    }

    [Fact]
    public async Task Recommendations_filter_by_category_code_before_scoring()
    {
        var user = await factory.SignUpAsync(_http, "goiy.loai@example.com");
        var cafe = await factory.AddPlaceAsync("Cà phê Lọc Loại", 10.3460, 107.0840, provinceId: 79, categoryCode: "cafe");
        var food = await factory.AddPlaceAsync("Quán ăn Lọc Loại", 10.3461, 107.0841, provinceId: 79, categoryCode: "food");

        var cafes = await _http.SendAsync(HttpMethod.Get, "/api/v1/recommendations/places?lat=10.346&lng=107.084&radiusKm=2&categoryCode=cafe", user)
            .ReadAsync<List<RecommendationDto>>();
        cafes.Select(r => r.Place.Id).Should().Contain(cafe).And.NotContain(food);
        cafes.Should().OnlyContain(r => r.Place.CategoryName == "Cà phê");

        var all = await _http.SendAsync(HttpMethod.Get, "/api/v1/recommendations/places?lat=10.346&lng=107.084&radiusKm=2", user)
            .ReadAsync<List<RecommendationDto>>();
        all.Select(r => r.Place.Id).Should().Contain([cafe, food]);
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/recommendations/places?lat=10.346&lng=107.084&radiusKm=2&categoryCode=unknown", user)
            .ReadAsync<List<RecommendationDto>>()).Should().BeEmpty();
    }

    [Fact]
    public async Task Budget_and_specific_place_shape_the_candidates_and_the_cost_is_summed_by_the_backend()
    {
        var user = await factory.SignUpAsync(_http, "goiy.ai02.budget@example.com");
        var waterfall = await factory.AddPlaceAsync("Thác Bản Giốc Thử AI", 22.85, 106.72, provinceId: 4, categoryCode: "sightseeing");
        var pricey = await factory.AddPlaceAsync("Khu Nghỉ Dưỡng Đắt Thử AI", 22.86, 106.72, provinceId: 4, categoryCode: "sightseeing");
        for (var i = 0; i < 8; i++) await factory.AddPlaceAsync($"Điểm Cao Bằng AI {i}", 22.84 + i * 0.005, 106.70, provinceId: 4);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var paid = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(-3);
            foreach (var (place, price) in new[] { (waterfall, 50_000L), (pricey, 900_000L) })
                for (var k = 0; k < 5; k++)
                    db.PriceReports.Add(new PriceReport
                    {
                        PlaceId = place, UserId = user.Id, ItemType = PriceItemType.Ticket, ItemName = "Vé", Price = price, PaidAt = paid,
                        Status = PriceReportStatus.Approved,
                    });
            await db.SaveChangesAsync();
        }

        const string budgetDraft = """{"days":[{"day":1,"items":[{"placeId":"p2"},{"placeId":"p3"},{"placeId":"p4"},{"placeId":"p5"}]},{"day":2,"items":[{"placeId":"p6"},{"placeId":"p7"},{"placeId":"p8"},{"placeId":"p9"}]}],"summary":"Cao Bằng."}""";
        // The model forgets the place the user asked for: it is added to day 1 anyway.
        factory.Llm.Enqueue(budgetDraft);
        var draft = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(4, new DateOnly(2026, 12, 10), 2, BudgetVnd: 600_000, Destination: "ban gioc")).ReadAsync<ItineraryDraftDto>();

        var prompt = factory.Llm.Calls[^1].System + string.Join("\n", factory.Llm.Calls[^1].Messages.Select(m => m.Content));
        prompt.Should().Contain("Thác Bản Giốc Thử AI (mã p1), bắt buộc có trong ngày 1");
        prompt.Should().Contain("600.000 đ cho cả chuyến").And.Contain("khoảng 50.000 đ");
        prompt.Should().NotContain("Khu Nghỉ Dưỡng Đắt Thử AI", "900.000 đ is above one day of a 600.000 đ budget for 2 days");

        draft.FocusPlace.Should().Be("Thác Bản Giốc Thử AI");
        draft.Days[0].Items.Should().Contain(i => i.PlaceId == waterfall && i.ReferencePrice == 50_000);
        draft.Cost.Budget.Should().Be(600_000);
        draft.Cost.EstimatedTotal.Should().Be(50_000, "only the waterfall has community prices");
        draft.Cost.PricedItems.Should().Be(1);
        draft.Cost.OverBudget.Should().BeFalse();
        draft.Cost.PeopleCount.Should().Be(1, "peopleCount defaults to 1 when the app does not send it");
        draft.Cost.EstimatedCostPerPerson.Should().Be(50_000);

        // 3 people share the 600.000 đ budget: 100.000 đ per person per day; the total is 3 × the cost per person.
        factory.Llm.Enqueue(budgetDraft);
        var group = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(4, new DateOnly(2026, 12, 10), 2, BudgetVnd: 600_000, Destination: "ban gioc", PeopleCount: 3)).ReadAsync<ItineraryDraftDto>();
        var groupPrompt = factory.Llm.Calls[^1].System + string.Join("\n", factory.Llm.Calls[^1].Messages.Select(m => m.Content));
        groupPrompt.Should().Contain("Số người tham gia: 3").And.Contain("600.000 đ cho cả chuyến của 3 người (khoảng 100.000 đ mỗi người mỗi ngày)");
        group.Cost.PeopleCount.Should().Be(3);
        group.Cost.EstimatedCostPerPerson.Should().Be(50_000);
        group.Cost.EstimatedTotal.Should().Be(150_000);
        group.Cost.OverBudget.Should().BeFalse();

        (await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(4, new DateOnly(2026, 12, 10), 2, PeopleCount: 21))).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(4, new DateOnly(2026, 12, 10), 2, BudgetVnd: 1_000))).ShouldBeStatus(400);
    }

    [Fact]
    public async Task Places_named_in_the_note_keep_their_day_and_personal_numbers_never_reach_the_llm()
    {
        var user = await factory.SignUpAsync(_http, "goiy.ai02.note@example.com");
        // Ninh Bình (37): no other test uses it.
        var museum = await factory.AddPlaceAsync("Bảo Tàng Ghi Chú Thử", 20.25, 105.97, provinceId: 37);
        var market = await factory.AddPlaceAsync("Chợ Đêm Ghi Chú Thử", 20.26, 105.97, provinceId: 37);
        for (var i = 0; i < 4; i++) await factory.AddPlaceAsync($"Điểm Ninh Bình Ghi Chú {i}", 20.2 + i * 0.01, 105.9, provinceId: 37);

        // The model puts the museum on day 1 and forgets the market.
        factory.Llm.Enqueue("{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"p1\"},{\"placeId\":\"p3\"},{\"placeId\":\"p4\"}]}," +
                            "{\"day\":2,\"items\":[{\"placeId\":\"p5\"},{\"placeId\":\"p6\"}]}],\"summary\":\"Ninh Bình.\"}");
        var draft = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(37, new DateOnly(2026, 12, 10), 2,
                Note: "Ngày 2 đi Bảo tàng ghi chú thử, ngày 1 ghé chợ đêm ghi chú thử. Có gì gọi mình 0901 234 567"))
            .ReadAsync<ItineraryDraftDto>();

        draft.NotePlaces.Should().Equal(new NotePlaceDto(museum, "Bảo Tàng Ghi Chú Thử", 2), new NotePlaceDto(market, "Chợ Đêm Ghi Chú Thử", 1));
        draft.Days.Single(d => d.Day == 2).Items.Should().Contain(i => i.PlaceId == museum);
        draft.Days.Single(d => d.Day == 1).Items.Should().Contain(i => i.PlaceId == market).And.NotContain(i => i.PlaceId == museum);

        var prompt = factory.Llm.Calls[^1].System + string.Join("\n", factory.Llm.Calls[^1].Messages.Select(m => m.Content));
        prompt.Should().Contain("Ghi chú của người dùng: Ngày 2 đi Bảo tàng ghi chú thử, ngày 1 ghé chợ đêm ghi chú thử. Có gì gọi mình [đã ẩn]");
        prompt.Should().Contain("Bảo Tàng Ghi Chú Thử (mã p1): ngày 2").And.Contain("Chợ Đêm Ghi Chú Thử (mã p2): ngày 1");
        prompt.Should().NotContain("0901").And.NotContain("234 567");

        var tooLong = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(37, new DateOnly(2026, 12, 10), 2, Note: new string('x', 301)));
        tooLong.ShouldBeStatus(400);
    }

    [Fact]
    public async Task A_valid_but_too_short_plan_is_asked_again_with_the_reason()
    {
        var user = await factory.SignUpAsync(_http, "goiy.ai02.short@example.com");
        for (var i = 0; i < 6; i++) await factory.AddPlaceAsync($"Điểm Lai Châu AI {i}", 22.39 + i * 0.01, 103.45, provinceId: 12);

        // the small model copied the one-item shape -> asked again; then a full plan (2 days x 3 places)
        factory.Llm.Enqueue(
            "{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"p1\"}]}],\"summary\":\"Ngắn.\"}",
            "{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"p1\"},{\"placeId\":\"p2\"},{\"placeId\":\"p3\"}]}," +
            "{\"day\":2,\"items\":[{\"placeId\":\"p4\"},{\"placeId\":\"p5\"},{\"placeId\":\"p6\"}]}],\"summary\":\"Hai ngày.\"}");
        var callsBefore = factory.Llm.Calls.Count;

        var draft = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(12, new DateOnly(2026, 12, 10), 2, TripPace.Relaxed, null)).ReadAsync<ItineraryDraftDto>();

        factory.Llm.Calls.Count.Should().Be(callsBefore + 2);
        factory.Llm.Calls[^1].Messages[^1].Content.Should().Contain("chưa đủ").And.Contain("ngày 2: 0");
        factory.Llm.Calls[^2].System.Should().Contain("đúng 2 ngày").And.Contain("3 địa điểm");
        draft.Days.Should().HaveCount(2).And.OnlyContain(d => d.Items.Count == 3);
        draft.Meta.Attempts.Should().Be(2);
    }

    [Fact]
    public async Task Draft_retries_on_invalid_json_drops_unknown_places_optimises_and_can_be_saved()
    {
        var user = await factory.SignUpAsync(_http, "goiy.ai02@example.com");
        var ids = new List<Guid>();
        // Quảng Trị: no other test adds places there, so the candidate list is the same whatever order the tests run in
        for (var i = 0; i < 4; i++) ids.Add(await factory.AddPlaceAsync($"Điểm Quảng Trị AI {i}", 16.75 + i * 0.01, 107.18, provinceId: 44));

        // first answer is not JSON -> retry; second answer has an invented code -> dropped
        factory.Llm.Enqueue(
            "Chắc chắn rồi! Đây là lịch trình của bạn...",
            "{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"p3\",\"time\":\"08:00\",\"note\":\"Đi sớm\"},{\"placeId\":\"p999\"},{\"placeId\":\"p1\"}]}," +
            "{\"day\":2,\"items\":[{\"placeId\":\"p2\",\"time\":\"09:00\"}]}],\"summary\":\"Hai ngày ở Quảng Trị.\"}");
        var callsBefore = factory.Llm.Calls.Count;

        var draft = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(44, new DateOnly(2026, 12, 10), 2, TripPace.Normal, null)).ReadAsync<ItineraryDraftDto>();

        factory.Llm.Calls.Count.Should().Be(callsBefore + 2, "one retry after the invalid answer");
        var retry = factory.Llm.Calls[^1].Messages;
        retry.Should().HaveCount(3);
        retry[^1].Content.Should().Contain("chưa đạt").And.Contain("Không tìm thấy đối tượng JSON");
        // only data needed by the plan is sent: no name/email of the user
        var prompt = factory.Llm.Calls[^1].System + string.Join("\n", retry.Select(m => m.Content));
        prompt.Should().NotContain("goiy.ai02@example.com").And.NotContain("Người Thử");
        prompt.Should().Contain("Quảng Trị");
        PlaceCode().IsMatch(prompt).Should().BeTrue();

        draft.ProvinceName.Should().Be("Quảng Trị");
        draft.Days.Should().HaveCount(2);
        // 3 valid places from the model; the map regroups them and the short day gets the 4th place (2 places a day here)
        draft.Days.Should().OnlyContain(d => d.Items.Count == 2);
        draft.Meta.ModelItems.Should().Be(3);
        draft.Meta.FilledItems.Should().Be(1);
        draft.Meta.Attempts.Should().Be(2);
        draft.Meta.Removed.Should().Be(1);
        // The backend changed the model's plan (a filled place, days regrouped): the summary is rebuilt from the final days.
        draft.Summary.Should().StartWith("Lịch trình 2 ngày ở Quảng Trị. Ngày 1: ");
        foreach (var item in draft.Days.SelectMany(d => d.Items)) draft.Summary.Should().Contain(item.Name);
        draft.Days.Should().OnlyContain(d => d.Items[0].Time >= new TimeOnly(7, 0) && d.Items[0].Time <= new TimeOnly(9, 0),
            "a day starts at the model's first time, kept between 07:00 and 09:00");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var log = await db.AiRequestLogs.Where(l => l.UserId == user.Id).SingleAsync();
            log.Success.Should().BeTrue();
            log.JsonValidFirstTry.Should().BeFalse();
            log.Attempts.Should().Be(2);
            log.ItemsRemoved.Should().Be(1);
        }

        // the user edits the draft (drops one place) and saves it
        var saved = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft/save", user, new SaveDraftRequest(draft.Title, draft.StartDate,
            null, draft.Days.Select(d => new SaveDraftDay(d.Items.Take(1).Select(i => new SaveDraftItem(i.PlaceId, i.Time, i.Note)).ToList())).ToList()))
            .ReadAsync<ItineraryDto>();
        saved.Source.Should().Be(ItinerarySource.Ai);
        saved.Days.Should().HaveCount(2);
        saved.Days.Sum(d => d.Items.Count).Should().Be(2);
    }

    [Fact]
    public async Task Draft_fails_cleanly_after_three_bad_answers_and_is_rate_limited()
    {
        var user = await factory.SignUpAsync(_http, "goiy.limit@example.com");
        await factory.AddPlaceAsync("Điểm Giới Hạn 1", 21.03, 105.85, provinceId: 1);
        await factory.AddPlaceAsync("Điểm Giới Hạn 2", 21.04, 105.85, provinceId: 1);
        factory.Llm.Enqueue("không phải json", "{\"days\": 1}", "{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"zzz\"}]}]}");
        var failed = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(1, new DateOnly(2026, 12, 1), 1, TripPace.Relaxed, null));
        failed.ShouldBeStatus(502);
        (await failed.JsonAsync()).GetProperty("title").GetString().Should().Be("AI chưa tạo được lịch trình hợp lệ. Vui lòng thử lại.");

        // the model being down is a clean 503 (nothing queued in the fake)
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(1, new DateOnly(2026, 12, 1), 1, TripPace.Relaxed, null))).ShouldBeStatus(503);

        // 10 requests per hour per user
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < AiRequestLog.MaxPerHour; i++) db.AiRequestLogs.Add(new AiRequestLog { UserId = user.Id, Model = "x" });
            await db.SaveChangesAsync();
        }
        var limited = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(1, new DateOnly(2026, 12, 1), 1, TripPace.Relaxed, null));
        limited.ShouldBeStatus(429);
    }

    [Fact]
    public async Task Post_suggestion_uses_the_tagged_places_retries_bad_json_and_sends_no_personal_data()
    {
        var user = await factory.SignUpAsync(_http, "viet.ai03@example.com", "Hoàng Viết Bài");
        var market = await factory.AddPlaceAsync("Chợ Đêm Viết Bài", 11.9425, 108.4370, provinceId: 68);
        await TagAsync(market, "local-food");
        var pending = await factory.AddPlaceAsync("Quán Chưa Duyệt Viết Bài", 11.94, 108.43, PlaceStatus.Pending, provinceId: 68);

        var calls = factory.Llm.Calls.Count;
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/post-suggestion", user,
            new PostSuggestionRequest([market], "Bản nháp chưa đồng ý"))).ShouldBeStatus(400);
        factory.Llm.Calls.Count.Should().Be(calls);

        factory.Llm.Enqueue(
            "Xin lỗi, đây là gợi ý: tiêu đề Chợ đêm",
            """{"title":"Đêm se lạnh ở chợ","content":"Mình dạo chợ đêm, mua vài món quà cho cả nhà.","hashtags":["#DaLat","Chợ đêm","#DaLat"]}""");
        var s = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/post-suggestion", user,
            await ConsentAsync(user, new PostSuggestionRequest([market, pending], "đi cùng mẹ, mua mứt"))).ReadAsync<PostSuggestionDto>();

        s.Title.Should().Be("Đêm se lạnh ở chợ");
        s.Hashtags.Should().Equal("#DaLat", "#Chợđêm");
        s.Attempts.Should().Be(2, "the first answer had no JSON");
        var prompt = string.Join('\n', factory.Llm.Calls[^1].Messages.Select(m => m.Content));
        prompt.Should().Contain("Chợ Đêm Viết Bài").And.Contain("Lâm Đồng").And.Contain("đi cùng mẹ, mua mứt");
        prompt.Should().NotContain("Quán Chưa Duyệt", "only approved places are sent");
        prompt.Should().NotContain("viet.ai03@example.com").And.NotContain("Hoàng Viết Bài", "no personal data goes to the model");

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Posts.AnyAsync(p => p.AuthorId == user.Id)).Should().BeFalse();
        }

        // An exhausted test provider returns an error; the user can still publish their edited draft.
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/post-suggestion", user,
            await ConsentAsync(user, new PostSuggestionRequest([market], null)))).ShouldBeStatus(503);
        var edited = s.Content + " Đây là phần mình chỉnh lại.";
        var published = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", user,
            new CreatePostRequest(edited, [market], null, null)).ReadAsync<PostDto>();
        var saved = await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{published.Id}", user).ReadAsync<PostDto>();
        saved.Content.Should().Be(edited);
        // validation, then the per-kind hourly limit (itinerary drafts are counted separately)
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/post-suggestion", user, new PostSuggestionRequest([], null))).ShouldBeStatus(400);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < AiRequestLog.MaxPerHour; i++) db.AiRequestLogs.Add(new AiRequestLog { UserId = user.Id, Kind = AiKinds.Post, Model = "x" });
            await db.SaveChangesAsync();
        }
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/post-suggestion", user, await ConsentAsync(user, new PostSuggestionRequest([market], null)))).ShouldBeStatus(429);
    }

    [Fact]
    public async Task Chatbot_answers_from_tourv_places_and_drops_unknown_codes()
    {
        var user = await factory.SignUpAsync(_http, "hoi.cb01@example.com", "Lan Hỏi Đáp");
        var cafe = await factory.AddPlaceAsync("Quán Cà Phê Mây Trợ Lý", 11.95, 108.44, provinceId: 68, categoryCode: "cafe");
        await factory.AddPlaceAsync("Khách Sạn Đồi Thông Trợ Lý", 11.95, 108.45, provinceId: 68, categoryCode: "lodging");

        factory.Llm.Enqueue("Bạn có thể ghé Quán Cà Phê Mây Trợ Lý [p1], view đồi thông rất đẹp. Hoặc thử Quán Bịa [p77].");
        var reply = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/chat", user, new ChatRequest(
        [
            new ChatMessageDto("user", "Mình sắp đi Đà Lạt"),
            new ChatMessageDto("assistant", "Tuyệt! Bạn muốn tìm gì ở Đà Lạt?"),
            new ChatMessageDto("user", "Quán Cà Phê Mây Trợ Lý có đẹp không? Còn quán cà phê nào khác?"),
        ])).ReadAsync<ChatReplyDto>();

        reply.Answer.Should().Be("Bạn có thể ghé Quán Cà Phê Mây Trợ Lý, view đồi thông rất đẹp.");
        reply.Places.Should().ContainSingle().Which.Id.Should().Be(cafe);

        var call = factory.Llm.Calls[^1];
        call.Json.Should().BeFalse("the chatbot answers in plain text");
        call.System.Should().Contain("Lâm Đồng", "the province comes from an earlier message (Đà Lạt)");
        call.System.Should().Contain("[p1] Quán Cà Phê Mây Trợ Lý – ", "a place named in the question comes first");
        call.System.Should().NotContain("Khách Sạn Đồi Thông Trợ Lý", "lodging is not sent when the question is about cafés");
        call.Messages.Should().HaveCount(3);
        var everything = call.System + string.Join('\n', call.Messages.Select(m => m.Content));
        everything.Should().NotContain("hoi.cb01@example.com").And.NotContain("Lan Hỏi Đáp", "no personal data goes to the model");

        // nothing of the kind asked for in the province: a fixed answer with other TourV places, the model is not called
        var calls = factory.Llm.Calls.Count;
        var other = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/chat", user,
            new ChatRequest([new ChatMessageDto("user", "Ở Đà Lạt có bảo tàng nào hay không?")])).ReadAsync<ChatReplyDto>();
        other.Answer.Should().StartWith("Hiện TourV chưa có dữ liệu chi tiết về văn hóa – lịch sử ở Đà Lạt (Lâm Đồng)");
        other.Places.Should().NotBeEmpty().And.OnlyContain(p => p.ProvinceName == "Lâm Đồng");
        factory.Llm.Calls.Count.Should().Be(calls);

        // a district only (Mộc Châu): its province is inferred, never asked; no data there, so the nearest TourV place of
        // that kind is suggested with its distance, and the model is not called
        var nearby = await factory.AddPlaceAsync("Quán Cà Phê Gần Mộc Châu", 20.85, 105.20, provinceId: 14, categoryCode: "cafe");
        var district = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/chat", user,
            new ChatRequest([new ChatMessageDto("user", "Mộc Châu có quán cà phê nào đẹp?")])).ReadAsync<ChatReplyDto>();
        district.Answer.Should().StartWith("Hiện TourV chưa có dữ liệu chi tiết về cà phê ở khu vực Mộc Châu (Sơn La).")
            .And.Contain("Quán Cà Phê Gần Mộc Châu (cách khoảng 59 km)");
        district.Places.Should().Contain(p => p.Id == nearby);
        factory.Llm.Calls.Count.Should().Be(calls);

        // an open question with no place ("đi chơi cuối tuần"): a nationwide suggestion by season, from TourV places only
        factory.Llm.Enqueue("Cuối tuần này bạn có thể lên Đà Lạt, ghé Quán Cà Phê Mây Trợ Lý [p1].");
        var open = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/chat", user,
            new ChatRequest([new ChatMessageDto("user", "Gợi ý cho mình chỗ đi chơi cuối tuần")])).ReadAsync<ChatReplyDto>();
        open.Answer.Should().NotContain("tỉnh/thành nào");
        factory.Llm.Calls[^1].System.Should().Contain("Gợi ý toàn quốc").And.Contain("Ngày hiện tại:");
        calls = factory.Llm.Calls.Count;

        // nothing recognised at all: the no-data answer, without asking for a province; the model is not called
        var ask = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/chat", user,
            new ChatRequest([new ChatMessageDto("user", "Cho mình hỏi chút")])).ReadAsync<ChatReplyDto>();
        ask.Answer.Should().StartWith("Hiện TourV chưa có dữ liệu chi tiết về khu vực này").And.NotContain("tỉnh/thành nào");
        ask.Places.Should().BeEmpty();
        factory.Llm.Calls.Count.Should().Be(calls);

        // the conversation must end with the user's question
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/chat", user,
            new ChatRequest([new ChatMessageDto("assistant", "Xin chào")]))).ShouldBeStatus(400);

        // its own hourly limit (30), independent from itinerary drafts and post help
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < AiRequestLog.MaxChatPerHour; i++) db.AiRequestLogs.Add(new AiRequestLog { UserId = user.Id, Kind = AiKinds.Chat, Model = "x" });
            await db.SaveChangesAsync();
        }
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/chat", user,
            new ChatRequest([new ChatMessageDto("user", "Còn gì nữa không?")]))).ShouldBeStatus(429);
    }

    [Fact]
    public async Task All_ai_features_share_one_hourly_budget()
    {
        var user = await factory.SignUpAsync(_http, "ai.shared.limit@example.com");
        using (var scope = factory.Services.CreateScope())
        {
            // each kind is under its own limit, but together they use the whole shared budget
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            foreach (var kind in new[] { AiKinds.Itinerary, AiKinds.Post, AiKinds.Chat })
                for (var i = 0; i < AiRequestLog.MaxTotalPerHour / 3; i++) db.AiRequestLogs.Add(new AiRequestLog { UserId = user.Id, Kind = kind, Model = "x" });
            await db.SaveChangesAsync();
        }
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/chat", user,
            new ChatRequest([new ChatMessageDto("user", "Đà Lạt có gì chơi?")]))).ShouldBeStatus(429);
    }

    [Fact]
    public async Task Pii_is_redacted_in_ai03_and_cb01_and_cb01_finds_aliases_even_with_secondary_category()
    {
        var user = await factory.SignUpAsync(_http, "pii.ai.audit@example.com");
        var placeId = await factory.AddPlaceAsync("Hồ Hoàn Kiếm Audit", 21.0285, 105.8542, provinceId: 1);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var place = await db.Places.FirstAsync(p => p.Id == placeId);
            place.SearchAliases = "ho guom audit";
            await db.SaveChangesAsync();
        }

        // AI03 must redact email and phone from the draft before calling the LLM.
        factory.Llm.Enqueue("""{"title":"Dạo hồ","content":"Đi dạo quanh hồ rất thoáng mát.","hashtags":["#HaNoi"]}""");
        await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/post-suggestion", user,
            await ConsentAsync(user, new PostSuggestionRequest([placeId], "Liên hệ mình qua 0912 345 678 hoặc secret.user@example.com")))
            .ReadAsync<PostSuggestionDto>();
        var postPrompt = string.Join('\n', factory.Llm.Calls[^1].Messages.Select(m => m.Content));
        postPrompt.Should().NotContain("0912 345 678").And.NotContain("secret.user@example.com").And.Contain("[đã ẩn]");

        // CB01 must redact PII from messages AND match SearchAliases even when a secondary category ("ăn uống") has no places.
        factory.Llm.Enqueue("Bạn có thể ghé Hồ Hoàn Kiếm Audit [p1] buổi tối rất đẹp.");
        var reply = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/chat", user, new ChatRequest(
            [new ChatMessageDto("user", "Kể về ho guom audit và ăn uống gần đó, số mình 0987.654.321, mail chat@example.com")]))
            .ReadAsync<ChatReplyDto>();
        reply.Places.Should().Contain(p => p.Id == placeId);
        var chatSent = string.Join('\n', factory.Llm.Calls[^1].Messages.Select(m => m.Content));
        chatSent.Should().NotContain("0987.654.321").And.NotContain("chat@example.com").And.Contain("[đã ẩn]");
    }

    [Fact]
    public async Task Recommendations_do_not_leak_private_checkins_or_hidden_posts_in_s4_and_s5()
    {
        var viewer = await factory.SignUpAsync(_http, "ai01.viewer@example.com");
        var friend = await factory.SignUpAsync(_http, "ai01.friend@example.com");
        // Follow friend
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{friend.Id}/follow", viewer)).EnsureSuccessStatusCode();

        // Isolated coordinates in Điện Biên (province 11)
        var secretSpot = await factory.AddPlaceAsync("Điểm Riêng Tư AI01", 21.3860, 103.0230, provinceId: 11);
        var publicSpot = await factory.AddPlaceAsync("Điểm Công Khai AI01", 21.3861, 103.0231, provinceId: 11);

        // Friend checks in PRIVATELY at secretSpot and PUBLICLY at publicSpot
        await _http.SendAsync(HttpMethod.Post, "/api/v1/checkins", friend,
            new CheckInRequest(secretSpot, 21.3860, 103.0230, TourV.Domain.Common.Visibility.Private, null)).ReadAsync<CheckInDto>();
        await _http.SendAsync(HttpMethod.Post, "/api/v1/checkins", friend,
            new CheckInRequest(publicSpot, 21.3861, 103.0231, TourV.Domain.Common.Visibility.Public, null)).ReadAsync<CheckInDto>();

        var recs = await _http.SendAsync(HttpMethod.Get, "/api/v1/recommendations/places?lat=21.386&lng=103.023&radiusKm=5", viewer)
            .ReadAsync<List<RecommendationDto>>();

        var secretRec = recs.Single(r => r.Place.Id == secretSpot);
        secretRec.Components.S5Social.Should().Be(0, "a followee's private check-in must never leak through S5");
        secretRec.Components.S4Popularity.Should().Be(0, "private check-ins must not count towards public popularity");
        secretRec.Reasons.Should().NotContain(r => r.Contains("theo dõi"));

        var publicRec = recs.Single(r => r.Place.Id == publicSpot);
        publicRec.Components.S5Social.Should().Be(1);
        publicRec.Reasons.Should().Contain(r => r.Contains("theo dõi"));
    }

    [Fact]
    public async Task Ai02_multiline_note_splits_days_redacts_destination_pii_and_counts_injected_focus_as_filled()
    {
        var user = await factory.SignUpAsync(_http, "ai02.multiline@example.com");
        // Tỉnh 26 (Phú Thọ / Vĩnh Phúc cũ -> Phú Thọ) — pick province 19 (Thái Nguyên) isolated coords
        var focusId = await factory.AddPlaceAsync("Hồ Núi Cốc Audit", 21.58, 105.71, provinceId: 19);
        var pA = await factory.AddPlaceAsync("Đồi Chè Tân Cương Audit", 21.59, 105.72, provinceId: 19);
        var pB = await factory.AddPlaceAsync("Bảo Tàng Văn Hóa Audit", 21.60, 105.73, provinceId: 19);
        var pC = await factory.AddPlaceAsync("Chợ Thái Audit", 21.61, 105.74, provinceId: 19);

        // Model chooses only p2, p3, p4 and omits focus p1 (Hồ Núi Cốc Audit).
        factory.Llm.Enqueue("{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"p2\"},{\"placeId\":\"p3\"}]}," +
                            "{\"day\":2,\"items\":[{\"placeId\":\"p4\"}]}],\"summary\":\"Thái Nguyên.\"}");

        var draft = await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(19, new DateOnly(2026, 12, 10), 2,
                Destination: "Hồ Núi Cốc Audit",
                Note: "Đồi Chè Tân Cương Audit\nNgày 2 đi Bảo Tàng Văn Hóa Audit"))
            .ReadAsync<ItineraryDraftDto>();

        // Multi-line note: Đồi Chè (line 1) has no fixed day (null); Bảo Tàng (line 2) is pinned to day 2.
        draft.NotePlaces.Should().Equal(
            new NotePlaceDto(pA, "Đồi Chè Tân Cương Audit", null),
            new NotePlaceDto(pB, "Bảo Tàng Văn Hóa Audit", 2));
        // Model picked 3 places (p2, p3, p4); backend injected focus p1 so ModelItems == 3 and FilledItems == 1.
        draft.Meta.ModelItems.Should().Be(3);
        draft.Meta.FilledItems.Should().Be(1);
        draft.Days[0].Items.Should().Contain(i => i.PlaceId == focusId);

        // Destination with PII (when not matching a TourV place) must redact phone/email before reaching the LLM.
        factory.Llm.Enqueue("{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"p1\"},{\"placeId\":\"p2\"},{\"placeId\":\"p3\"}]}],\"summary\":\"Ok.\"}");
        await _http.SendAsync(HttpMethod.Post, "/api/v1/ai/itinerary-draft", user,
            new ItineraryDraftRequest(19, new DateOnly(2026, 12, 10), 1,
                Destination: "Gần nhà bạn 0901 234 567 hoặc mail@example.com"))
            .ReadAsync<ItineraryDraftDto>();
        var prompt = factory.Llm.Calls[^1].System + string.Join('\n', factory.Llm.Calls[^1].Messages.Select(m => m.Content));
        prompt.Should().NotContain("0901 234 567").And.NotContain("mail@example.com").And.Contain("[đã ẩn]");
    }

    private async Task<int> TagIdAsync(string code)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Tags.Where(t => t.Code == code).Select(t => t.Id).FirstAsync();
    }

    [GeneratedRegex(@"\bp1 \| ")]
    private static partial Regex PlaceCode();
}
