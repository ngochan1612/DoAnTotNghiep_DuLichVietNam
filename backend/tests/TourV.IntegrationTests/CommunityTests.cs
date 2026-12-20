using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TourV.Application.Itineraries;
using TourV.Application.Journal;
using TourV.Application.Places;
using TourV.Application.Social;
using TourV.Domain.Common;
using TourV.Domain.Prices;
using TourV.Domain.Social;
using TourV.Infrastructure.Persistence;

namespace TourV.IntegrationTests;

/// <summary>
/// Features decided 2026-12-06: area price estimates, overpricing hotspots, badges + leaderboard, group expenses, trip recap.
/// Uses Điện Biên (11) and Lai Châu (12), which no other test touches.
/// </summary>
[Collection(ApiCollection.Name)]
public class CommunityTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));

    private async Task AddReportsAsync(Guid placeId, Guid userId, PriceItemType type, params long[] prices)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var price in prices)
            db.PriceReports.Add(new PriceReport
            {
                PlaceId = placeId, UserId = userId, ItemType = type, ItemName = "Phòng đôi", Price = price, PaidAt = Today.AddDays(-3),
                Status = PriceReportStatus.Approved,
            });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_place_without_enough_reports_gets_an_estimate_from_nearby_places_of_the_same_category()
    {
        var user = await factory.SignUpAsync(_http, "estimate@tourv.test");
        var target = await factory.AddPlaceAsync("Nhà nghỉ Ước Tính", 21.3860, 103.0170, provinceId: 11, categoryCode: "lodging");
        var near1 = await factory.AddPlaceAsync("Khách sạn Gần Một", 21.3870, 103.0180, provinceId: 11, categoryCode: "lodging");
        var near2 = await factory.AddPlaceAsync("Khách sạn Gần Hai", 21.3880, 103.0160, provinceId: 11, categoryCode: "lodging");
        await AddReportsAsync(near1, user.Id, PriceItemType.Room, 400_000, 420_000, 450_000);
        await AddReportsAsync(near2, user.Id, PriceItemType.Room, 500_000, 480_000);
        await AddReportsAsync(target, user.Id, PriceItemType.Room, 430_000);

        var board = await _http.SendAsync(HttpMethod.Get, $"/api/v1/places/{target}/prices", null).ReadAsync<PriceBoardDto>();
        board.Stats.Should().Contain(s => s.ItemType == PriceItemType.Room && !s.EnoughData);
        var estimate = board.Estimates.Should().ContainSingle(e => e.ItemType == PriceItemType.Room).Subject;
        estimate.Scope.Should().Be(PriceEstimateScope.Nearby);
        estimate.PlaceCount.Should().Be(3, "the place's own report counts too");
        estimate.Count.Should().Be(6);
        estimate.Median.Should().BeInRange(430_000, 450_000);
    }

    private sealed class FixedDefaults(params DefaultPriceRange[] items) : IDefaultPriceTable
    {
        public IReadOnlyList<DefaultPriceRange> Items { get; } = items;
    }

    [Fact]
    public async Task A_place_to_stay_without_any_price_shows_the_default_reference_price()
    {
        // Chốt 09/12/2026: no community price and no area estimate → the owner's default range per night, as "Giá tham khảo".
        var user = await factory.SignUpAsync(_http, "default-price@tourv.test");
        var stop = await factory.AddPlaceAsync("Bản Sin Suối Hồ", 22.3300, 103.3800, provinceId: 12);
        var stay = await factory.AddPlaceAsync("Homestay Sin Suối Hồ", 22.3310, 103.3810, provinceId: 12, categoryCode: "lodging");
        var today = Today;
        var it = await _http.SendAsync(HttpMethod.Post, "/api/v1/itineraries", user,
            new CreateItineraryRequest("Lai Châu", today.AddDays(3), 1, null, false)).ReadAsync<ItineraryDto>();
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/days/{it.Days[0].Id}/items", user, new AddItemRequest(stop, null, 60, null))
            .ReadAsync<ItineraryDto>();

        // The HTTP response uses the reference table configured for this host.
        var plain = await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}/lodging", user).ReadAsync<ItineraryLodgingDto>();
        var row = plain.Days[0].Places.Should().ContainSingle(p => p.PlaceId == stay).Subject;
        row.RoomPrice.Should().BeNull();
        row.RoomPriceEstimate.Should().BeNull();

        using var scope = factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var range = DefaultPriceRules.Find(sp.GetRequiredService<IDefaultPriceTable>().Items, DefaultPriceGroup.LodgingNight);
        (row.DefaultRoomPriceMin, row.DefaultRoomPriceMax).Should().Be((range?.Min, range?.Max));
        var service = new ItineraryLodgingService(sp.GetRequiredService<TourV.Application.Abstractions.IAppDbContext>(),
            sp.GetRequiredService<IItineraryService>(), sp.GetRequiredService<IGlobalRatingProvider>(), TimeProvider.System,
            new FixedDefaults(new DefaultPriceRange(DefaultPriceGroup.Eatery, 30_000, 60_000, "người", null, null),
                new DefaultPriceRange(DefaultPriceGroup.LodgingNight, 300_000, 700_000, "đêm", "Khảo sát", "https://example.org/gia")));
        var withDefaults = await service.GetAsync(user.Id, it.Id, maxPrice: 200_000, CancellationToken.None);
        var stayRow = withDefaults.Days[0].Places.Should().ContainSingle(p => p.PlaceId == stay,
            "a default price is only a reference, never used by the price limit").Subject;
        (stayRow.DefaultRoomPriceMin, stayRow.DefaultRoomPriceMax, stayRow.DefaultPriceSource, stayRow.DefaultPriceSourceUrl)
            .Should().Be((300_000L, 700_000L, "Khảo sát", "https://example.org/gia"));
        stayRow.RoomPrice.Should().BeNull();
    }

    [Fact]
    public async Task Hotspots_list_places_with_many_unusual_reports()
    {
        var user = await factory.SignUpAsync(_http, "hotspot@tourv.test");
        var place = await factory.AddPlaceAsync("Quán Chặt Chém", 21.3900, 103.0200, provinceId: 11, categoryCode: "food");
        var fair = await factory.AddPlaceAsync("Quán Giá Đúng", 21.3910, 103.0210, provinceId: 11, categoryCode: "food");
        await AddReportsAsync(place, user.Id, PriceItemType.Food, 50_000, 55_000, 60_000, 200_000, 250_000);
        await AddReportsAsync(fair, user.Id, PriceItemType.Food, 50_000, 52_000, 55_000, 58_000, 60_000);

        var result = await _http.SendAsync(HttpMethod.Get, "/api/v1/prices/hotspots?provinceId=11", null).ReadAsync<PriceHotspotsDto>();
        result.MinUnusual.Should().Be(PriceHotspots.MinUnusual);
        var hot = result.Places.Should().ContainSingle(p => p.PlaceId == place).Subject;
        hot.Unusual.Should().Be(2);
        hot.Reports.Should().Be(5);
        hot.ItemTypes.Should().Equal(PriceItemType.Food);
        result.Places.Should().NotContain(p => p.PlaceId == fair);
    }

    [Fact]
    public async Task Receipt_ocr_amount_is_kept_only_with_a_receipt()
    {
        var user = await factory.SignUpAsync(_http, "ocr@tourv.test");
        var place = await factory.AddPlaceAsync("Quán OCR", 21.3950, 103.0250, provinceId: 11, categoryCode: "food");
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/places/{place}/prices", user,
            new CreatePriceReportRequest(PriceItemType.Food, "Cơm", 45_000, Today, 21.3950, 103.0250, null, 45_000))).EnsureSuccessStatusCode();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.PriceReports.SingleAsync(r => r.UserId == user.Id)).OcrPrice.Should().BeNull("no receipt photo was attached");
    }

    [Fact]
    public async Task Badges_and_leaderboard_count_public_contributions()
    {
        var top = await factory.SignUpAsync(_http, "leader-top@tourv.test", "Người Đóng Góp");
        var other = await factory.SignUpAsync(_http, "leader-other@tourv.test");
        var place = await factory.AddPlaceAsync("Cổng Trời Lai Châu", 22.3500, 103.4500, provinceId: 12);
        await AddReportsAsync(place, top.Id, PriceItemType.Ticket, 20_000, 20_000, 20_000, 20_000, 20_000);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/checkins", other,
            new CheckInRequest(place, 22.3501, 103.4500, Visibility.Private, null))).EnsureSuccessStatusCode();

        var badges = await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{top.Id}/badges", null).ReadAsync<UserBadgesDto>();
        badges.Score.Should().Be(25);
        badges.Badges.Should().ContainSingle(b => b.Kind == BadgeKind.PriceHunter).Which.Level.Should().Be(1);

        // A private check-in counts on one's own badges but not for others or on the leaderboard.
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{other.Id}/badges", other).ReadAsync<UserBadgesDto>()).Counts.CheckIns.Should().Be(1);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{other.Id}/badges", top).ReadAsync<UserBadgesDto>()).Counts.CheckIns.Should().Be(0);

        var board = await _http.SendAsync(HttpMethod.Get, "/api/v1/leaderboard?provinceId=12&period=month", top).ReadAsync<LeaderboardDto>();
        board.Entries.Should().ContainSingle();
        board.Entries[0].User.Id.Should().Be(top.Id);
        board.Entries[0].Rank.Should().Be(1);
        board.Entries[0].IsMe.Should().BeTrue();
        board.Me.Should().BeNull("the viewer is already in the list");
    }

    [Fact]
    public async Task Group_expenses_split_balance_and_settle()
    {
        var leader = await factory.SignUpAsync(_http, "exp-leader@tourv.test");
        var member = await factory.SignUpAsync(_http, "exp-member@tourv.test");
        var outsider = await factory.SignUpAsync(_http, "exp-outsider@tourv.test");
        var group = await _http.SendAsync(HttpMethod.Post, "/api/v1/groups", leader, new SaveGroupRequest("Đi Điện Biên", null, 11, null, null))
            .ReadAsync<GroupDetailDto>();
        var invite = await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/invites", leader, new CreateInviteRequest(24))
            .ReadAsync<InviteDto>();
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/groups/join", member, new JoinGroupRequest(invite.Code))).EnsureSuccessStatusCode();
        var url = $"/api/v1/groups/{group.Id}/expenses";

        (await _http.SendAsync(HttpMethod.Get, url, outsider)).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Post, url, leader,
            new SaveGroupExpenseRequest("Ăn tối", 300_000, leader.Id, Today, null, [leader.Id, outsider.Id]))).ShouldBeStatus(400);

        var added = await _http.SendAsync(HttpMethod.Post, url, leader,
            new SaveGroupExpenseRequest("Ăn tối", 300_001, leader.Id, Today, null, [leader.Id, member.Id])).ReadAsync<GroupExpensesDto>();
        added.Total.Should().Be(300_001);
        added.Expenses.Single().Shares.Sum(s => s.Amount).Should().Be(300_001);
        added.Balances.Single(b => b.User.Id == leader.Id).Net.Should().Be(150_000);
        added.Transfers.Should().ContainSingle().Which.Should().Match<ExpenseTransferDto>(t =>
            t.From.Id == member.Id && t.To.Id == leader.Id && t.Amount == 150_000);

        // Only the creator or the leader edits an expense.
        var expenseId = added.Expenses.Single().Id;
        (await _http.SendAsync(HttpMethod.Delete, $"{url}/{expenseId}", member)).ShouldBeStatus(403);

        var settled = await _http.SendAsync(HttpMethod.Post, $"{url}/settle", member, new SettleExpenseRequest(member.Id, leader.Id, 150_000))
            .ReadAsync<GroupExpensesDto>();
        settled.Total.Should().Be(300_001, "a repayment is not spending");
        settled.Transfers.Should().BeEmpty();
        settled.Expenses.Should().Contain(e => e.IsSettlement);
        (await _http.SendAsync(HttpMethod.Post, $"{url}/settle", outsider, new SettleExpenseRequest(member.Id, leader.Id, 1))).ShouldBeStatus(404);

        var notifications = await (await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", leader)).JsonAsync();
        notifications.ToString().Should().Contain("groupExpense");

        // When a member leaves with an unpaid expense, the leader can still edit that expense and settle their debt.
        var unpaid = await _http.SendAsync(HttpMethod.Post, url, leader,
            new SaveGroupExpenseRequest("Cà phê", 100_000, member.Id, Today, null, [leader.Id, member.Id])).ReadAsync<GroupExpensesDto>();
        var coffeeId = unpaid.Expenses.First(e => e.Title == "Cà phê").Id;
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/leave", member)).EnsureSuccessStatusCode();

        var edited = await _http.SendAsync(HttpMethod.Put, $"{url}/{coffeeId}", leader,
            new SaveGroupExpenseRequest("Cà phê sáng", 120_000, member.Id, Today, null, [leader.Id, member.Id])).ReadAsync<GroupExpensesDto>();
        edited.Transfers.Should().ContainSingle(t => t.From.Id == leader.Id && t.To.Id == member.Id && t.Amount == 60_000);

        var settledFormer = await _http.SendAsync(HttpMethod.Post, $"{url}/settle", leader,
            new SettleExpenseRequest(leader.Id, member.Id, 60_000)).ReadAsync<GroupExpensesDto>();
        settledFormer.Transfers.Should().BeEmpty();
    }

    [Fact]
    public async Task Trip_recap_counts_planned_and_extra_check_ins()
    {
        var user = await factory.SignUpAsync(_http, "recap@tourv.test");
        var stranger = await factory.SignUpAsync(_http, "recap-stranger@tourv.test");
        var planned = await factory.AddPlaceAsync("Đồi A1 Tóm Tắt", 21.3870, 103.0200, provinceId: 11);
        var skipped = await factory.AddPlaceAsync("Hầm De Castries Tóm Tắt", 21.3800, 103.0100, provinceId: 11);
        var extra = await factory.AddPlaceAsync("Bảo tàng Tóm Tắt", 21.3920, 103.0230, provinceId: 11);

        var it = await _http.SendAsync(HttpMethod.Post, "/api/v1/itineraries", user, new CreateItineraryRequest("Điện Biên 1 ngày", Today, 1, null, false))
            .ReadAsync<ItineraryDto>();
        var day = it.Days[0].Id;
        foreach (var p in new[] { planned, skipped })
            (await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/days/{day}/items", user, new AddItemRequest(p, null, 45, null)))
                .EnsureSuccessStatusCode();
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/checkins", user, new CheckInRequest(planned, 21.3870, 103.0200, Visibility.Private, null)))
            .EnsureSuccessStatusCode();
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/checkins", user, new CheckInRequest(extra, 21.3920, 103.0230, Visibility.Public, null)))
            .EnsureSuccessStatusCode();

        var recap = await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}/recap", user).ReadAsync<TripRecapDto>();
        recap.Status.Should().Be(TripRecapStatus.InProgress);
        recap.PlannedStops.Should().Be(2);
        recap.VisitedPlannedStops.Should().Be(1);
        recap.ExtraPlaces.Should().Be(1);
        recap.ActiveDays.Should().Be(1);
        recap.Provinces.Should().Equal("Điện Biên");
        recap.DistanceKm.Should().BeGreaterThan(0);
        recap.CheckIns.Select(c => c.Planned).Should().Equal(true, false);

        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}/recap", stranger)).ShouldBeStatus(404);
    }
}
