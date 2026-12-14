using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TourV.Application.Common;
using TourV.Application.Itineraries;
using TourV.Application.Recommendations;
using TourV.Application.Seasons;
using TourV.Application.Social;
using TourV.Domain.Common;
using TourV.Domain.Seasons;
using TourV.Domain.Social;
using TourV.Infrastructure.Persistence;

namespace TourV.IntegrationTests;

/// <summary>P2 seasons: MU01 calendar, MU02 map, MU03 detail, MU04 reports, MU05 follow + notifications, MU06 hazards, S6.</summary>
[Collection(ApiCollection.Name)]
public class SeasonsTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();
    private static readonly int Now = VietnamTime.Today(TimeProvider.System).Month;
    private static int Plus(int months) => ((Now - 1 + months) % 12 + 12) % 12 + 1;

    private async Task<Guid> AddSeasonAsync(string name, SeasonKind kind, int start, int end, int provinceId, bool active = true,
        params Guid[] places)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var season = new Season { Name = name, Kind = kind, StartMonth = start, EndMonth = end, ProvinceId = provinceId, IsActive = active };
        season.Places.AddRange(places.Select(p => new SeasonPlace { SeasonId = season.Id, PlaceId = p }));
        db.Seasons.Add(season);
        await db.SaveChangesAsync();
        return season.Id;
    }

    [Fact]
    public async Task Calendar_detail_map_hazards_reports_follow_and_recommendation()
    {
        var reporter = await factory.SignUpAsync(_http, "bao.mua@example.com");
        var fan = await factory.SignUpAsync(_http, "theo.mua@example.com");
        var hill = await factory.AddPlaceAsync("Đồi Hoa Thử Mùa", 16.45, 107.58, provinceId: 46, isOutdoor: true);
        var bloom = await AddSeasonAsync("Mùa hoa thử nghiệm", SeasonKind.Flower, Now, Now, 46, places: hill);
        var harvest = await AddSeasonAsync("Mùa gặt sắp tới", SeasonKind.Harvest, Plus(2), Plus(3), 46);
        var storm = await AddSeasonAsync("Mùa bão thử nghiệm", SeasonKind.Hazard, Plus(-1), Plus(1), 46);
        var hidden = await AddSeasonAsync("Mùa đã tắt", SeasonKind.Flower, Now, Now, 46, active: false);

        // MU01: this month's seasons first (hazard last among them), then the coming ones; inactive ones never
        var calendar = await _http.SendAsync(HttpMethod.Get, "/api/v1/seasons?provinceId=46", fan).ReadAsync<List<SeasonSummaryDto>>();
        calendar.Select(s => s.Id).Should().ContainInOrder(bloom, storm, harvest).And.NotContain(hidden);
        calendar.Single(s => s.Id == harvest).MonthsUntilStart.Should().Be(2);

        // MU03 + MU06 on the place page, MU06 for an itinerary's months, MU02 map
        var detail = await _http.SendAsync(HttpMethod.Get, $"/api/v1/seasons/{bloom}", fan).ReadAsync<SeasonDetailDto>();
        detail.Places.Should().ContainSingle().Which.Id.Should().Be(hill);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/places/{hill}/seasons", fan).ReadAsync<List<SeasonSummaryDto>>())
            .Select(s => s.Id).Should().BeEquivalentTo([storm, bloom]);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/seasons/hazards?provinceIds=46&months={Plus(1)}", fan).ReadAsync<List<SeasonSummaryDto>>())
            .Select(s => s.Id).Should().Equal(storm);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/seasons/hazards?provinceIds=46&months={Plus(4)}", fan).ReadAsync<List<SeasonSummaryDto>>())
            .Should().BeEmpty();
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/seasons/map", fan).ReadAsync<List<SeasonMapPointDto>>())
            .Should().Contain(p => p.SeasonId == bloom && p.PlaceId == hill);

        // MU05 follow, MU04 reports: the first "peak" of the week is pushed to followers
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/seasons/{bloom}/follow", fan).ReadAsync<SeasonSummaryDto>()).Following.Should().BeTrue();
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/seasons/{storm}/follow", fan)).ShouldBeStatus(400); // MU06: warnings only
        var report = await _http.SendAsync(HttpMethod.Post, $"/api/v1/seasons/{bloom}/reports", reporter,
            new CreateSeasonReportRequest(SeasonStatus.Peak, "Hoa nở rộ cả đồi", null, null)).ReadAsync<SeasonReportDto>();
        report.IsMine.Should().BeTrue();
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/seasons/{bloom}/reports", reporter,
            new CreateSeasonReportRequest(SeasonStatus.Peak, null, null, null))).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/seasons/{bloom}/reports", fan,
            new CreateSeasonReportRequest(SeasonStatus.Peak, null, null, VietnamTime.Today(TimeProvider.System).AddDays(1)))).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/seasons/{storm}/reports", fan,
            new CreateSeasonReportRequest(SeasonStatus.Peak, null, null, null))).ShouldBeStatus(400);
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/seasons/{bloom}/reports", fan,
            new CreateSeasonReportRequest(SeasonStatus.Peak, "Đẹp lắm", null, null)).ReadAsync<SeasonReportDto>();
        var notes = await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", fan).ReadAsync<CursorPage<NotificationDto>>();
        notes.Items.Count(n => n.Type == NotificationType.SeasonPeak && n.TargetId == bloom).Should().Be(1);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/seasons/{bloom}", fan).ReadAsync<SeasonDetailDto>())
            .Season.CurrentStatus.Should().Be(SeasonStatus.Peak);

        // MU05 job: "the season has started", once a year
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.SeasonSubscriptions.Add(new SeasonSubscription { UserId = reporter.Id, SeasonId = bloom });
            await db.SaveChangesAsync();
            var jobs = scope.ServiceProvider.GetRequiredService<ISeasonService>();
            (await jobs.NotifySeasonStartsAsync(CancellationToken.None)).Should().BeGreaterThanOrEqualTo(1);
            (await jobs.NotifySeasonStartsAsync(CancellationToken.None)).Should().Be(0);
        }
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", reporter).ReadAsync<CursorPage<NotificationDto>>())
            .Items.Should().Contain(n => n.Type == NotificationType.SeasonStarted && n.TargetId == bloom);

        // MU06: an itinerary visiting the province during the storm season is warned
        var today = VietnamTime.Today(TimeProvider.System);
        var it = await _http.SendAsync(HttpMethod.Post, "/api/v1/itineraries", fan,
            new CreateItineraryRequest("Huế mùa bão", today, 1, null, false)).ReadAsync<ItineraryDto>();
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/days/{it.Days[0].Id}/items", fan, new AddItemRequest(hill, null, 60, null));
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}/hazards", fan).ReadAsync<List<SeasonSummaryDto>>())
            .Select(s => s.Id).Should().Equal(storm);

        // S6: the place in season is marked in the recommendations
        var recs = await _http.SendAsync(HttpMethod.Get, "/api/v1/recommendations/places?provinceId=46&limit=50", fan)
            .ReadAsync<List<RecommendationDto>>();
        var rec = recs.Single(r => r.Place.Id == hill);
        rec.Components.S6Season.Should().Be(1);
        rec.Reasons.Should().Contain("Đang vào mùa: Mùa hoa thử nghiệm");
    }

    [Fact]
    public async Task In_season_provinces_list_good_seasons_of_this_month_verified_first_without_hazard_provinces()
    {
        var draft = await AddSeasonAsync("Mùa nháp tỉnh 11", SeasonKind.Nature, Now, Now, 11);
        var verified = await AddSeasonAsync("Mùa đã kiểm tra tỉnh 12", SeasonKind.Festival, Plus(-1), Plus(1), 12);
        await AddSeasonAsync("Mùa hoa tỉnh 14", SeasonKind.Flower, Now, Now, 14);
        await AddSeasonAsync("Mùa lũ tỉnh 14", SeasonKind.Hazard, Now, Now, 14);
        await AddSeasonAsync("Mùa sau tỉnh 15", SeasonKind.Harvest, Plus(3), Plus(4), 15);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Seasons.SingleAsync(s => s.Id == verified)).VerifiedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        var list = await _http.SendAsync(HttpMethod.Get, "/api/v1/seasons/in-season-provinces?limit=34", null).ReadAsync<List<InSeasonProvinceDto>>();
        list.Select(p => p.ProvinceId).Should().OnlyHaveUniqueItems().And.NotContain([14, 15]);
        list.Select(p => p.SeasonId).Should().ContainInOrder(verified, draft);
        list.Single(p => p.ProvinceId == 12).Verified.Should().BeTrue();
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/seasons/in-season-provinces", null).ReadAsync<List<InSeasonProvinceDto>>()).Count.Should().BeLessThanOrEqualTo(5);
    }
}
