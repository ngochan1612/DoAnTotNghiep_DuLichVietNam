using System.Net.Http.Headers;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using TourV.Application.Abstractions;
using TourV.Application.Places;
using TourV.Application.Users;
using TourV.Domain.Common;
using TourV.Domain.Journal;
using TourV.Domain.Prices;
using TourV.Domain.Safety;
using TourV.Infrastructure.Persistence;

namespace TourV.IntegrationTests;

/// <summary>PR community price board and TI ideal time through the real API.</summary>
[Collection(ApiCollection.Name)]
public class InsightsTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();
    private const double Lat = 20.9510, Lng = 107.0800; // Bãi Cháy, Quảng Ninh (province 22)

    private static string Today => DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd");

    private static object Report(long price, double? lat = Lat + 0.0005, double? lng = Lng, string? receipt = null,
        PriceItemType type = PriceItemType.Ticket, string? paidAt = null) =>
        new
        {
            itemType = type.ToString(), itemName = "Vé tham quan", price, paidAt = paidAt ?? Today, latitude = lat, longitude = lng,
            receiptImageUrl = receipt,
        };

    private async Task<string> UploadReceiptAsync(TestUser user)
    {
        using var bmp = new SKBitmap(40, 60);
        bmp.Erase(SKColors.White);
        using var img = SKImage.FromBitmap(bmp);
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(img.Encode(SKEncodedImageFormat.Jpeg, 90).ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "file", "receipt.jpg");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/media/images?folder=receipts") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        return (await _http.SendAsync(request).ReadAsync<StoredImage>()).Url;
    }

    [Fact]
    public async Task Price_reports_need_proof_stats_need_five_and_outliers_are_moderated()
    {
        var user = await factory.SignUpAsync(_http, "gia.pr@example.com", "Giang Phạm");
        var place = await factory.AddPlaceAsync("Vịnh Hạ Long Thử Giá", Lat, Lng, provinceId: 22);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Hotlines.Add(new Hotline
            {
                Name = "Đường dây nóng du lịch (dữ liệu thử)", Number = "0200000000", Type = HotlineType.ProvinceTourism, ProvinceId = 22,
                DisplayOrder = 1,
            });
            await db.SaveChangesAsync();
        }
        var url = $"/api/v1/places/{place}/prices";

        // no proof: no GPS and no receipt, or GPS ~1 km away
        var none = await _http.SendAsync(HttpMethod.Post, url, user, Report(50_000, null, null));
        none.ShouldBeStatus(400);
        (await none.JsonAsync()).GetProperty("code").GetString().Should().Be("price_needs_proof");
        (await _http.SendAsync(HttpMethod.Post, url, user, Report(50_000, Lat + 0.009))).ShouldBeStatus(400);
        // validation: price, future date, guests
        (await _http.SendAsync(HttpMethod.Post, url, user, Report(0))).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, url, user, Report(50_000, paidAt: DateTime.UtcNow.AddDays(3).ToString("yyyy-MM-dd"))))
            .ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, url, null, Report(50_000))).ShouldBeStatus(401);

        // 4 reports: not enough for statistics
        foreach (var price in new long[] { 40_000, 45_000, 50_000, 55_000 })
        {
            var r = await _http.SendAsync(HttpMethod.Post, url, user, Report(price)).ReadAsync<CreatePriceReportResult>();
            r.Report.Status.Should().Be(PriceReportStatus.Approved);
            r.Report.VerifiedByLocation.Should().BeTrue();
            r.Unusual.Should().BeFalse();
        }
        var board = await _http.GetAsync(url).ReadAsync<PriceBoardDto>();
        board.Stats.Single().Should().Match<PriceStatDto>(s => s.Count == 4 && !s.EnoughData && s.Median == null);
        board.MinReports.Should().Be(5);

        // the 5th: median and P10-P90 are shown, with the tourism hotline of the province
        await _http.SendAsync(HttpMethod.Post, url, user, Report(60_000)).ReadAsync<CreatePriceReportResult>();
        board = await _http.GetAsync(url).ReadAsync<PriceBoardDto>();
        var ticket = board.Stats.Single(s => s.ItemType == PriceItemType.Ticket);
        ticket.EnoughData.Should().BeTrue();
        ticket.Median.Should().Be(50_000);
        ticket.P10.Should().BeApproximately(42_000, 0.01);
        ticket.P90.Should().BeApproximately(58_000, 0.01);
        board.Recent.Should().HaveCount(5);
        board.TourismHotline!.Number.Should().Be("0200000000");

        // while typing: above 1.5 × median -> warning with the hotline
        var check = await _http.GetAsync($"{url}/check?itemType=ticket&price=80000").ReadAsync<PriceCheckDto>();
        check.Unusual.Should().BeTrue();
        check.Median.Should().Be(50_000);
        check.TourismHotline!.Name.Should().Contain("du lịch");
        var normal = await _http.GetAsync($"{url}/check?itemType=ticket&price=70000").ReadAsync<PriceCheckDto>();
        normal.Unusual.Should().BeFalse();
        normal.TourismHotline.Should().BeNull();
        (await _http.GetAsync($"{url}/check?itemType=food&price=999999").ReadAsync<PriceCheckDto>()).Median.Should().BeNull();

        // more than 3 × median -> moderation queue, not counted
        var outlier = await _http.SendAsync(HttpMethod.Post, url, user, Report(160_000)).ReadAsync<CreatePriceReportResult>();
        outlier.PendingModeration.Should().BeTrue();
        outlier.Report.Status.Should().Be(PriceReportStatus.Pending);
        outlier.Unusual.Should().BeTrue();
        outlier.TourismHotline.Should().NotBeNull();
        (await _http.GetAsync(url).ReadAsync<PriceBoardDto>()).Stats.Single(s => s.ItemType == PriceItemType.Ticket).Count.Should().Be(5);

        // a receipt photo is enough proof (no GPS); a foreign URL is not accepted
        var receipt = await UploadReceiptAsync(user);
        receipt.Should().StartWith("/media/receipts/");
        var withReceipt = await _http.SendAsync(HttpMethod.Post, url, user, Report(35_000, null, null, receipt, PriceItemType.Food))
            .ReadAsync<CreatePriceReportResult>();
        withReceipt.Report.HasReceipt.Should().BeTrue();
        withReceipt.Report.VerifiedByLocation.Should().BeFalse();
        (await _http.SendAsync(HttpMethod.Post, url, user, Report(35_000, null, null, "https://evil.example.com/r.jpg"))).ShouldBeStatus(400);

        // far GPS + receipt: accepted, but the far position is not kept
        var farWithReceipt = await _http.SendAsync(HttpMethod.Post, url, user, Report(36_000, Lat + 0.02, Lng, receipt, PriceItemType.Food))
            .ReadAsync<CreatePriceReportResult>();
        farWithReceipt.Report.VerifiedByLocation.Should().BeFalse();

        // TK06: the account goes away, the prices stay without any position
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/me/delete", user, new DeleteAccountRequest(user.Password, true))).ShouldBeStatus(204);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var rows = await db.PriceReports.Where(r => r.UserId == user.Id).ToListAsync();
            rows.Should().HaveCount(8);
            rows.Should().OnlyContain(r => r.Location == null);
        }
    }

    [Fact]
    public async Task Ideal_time_needs_twenty_check_ins()
    {
        var user = await factory.SignUpAsync(_http, "thoi.diem@example.com", "Thảo Đinh");
        var place = await factory.AddPlaceAsync("Đồi Chè Thử Thời Điểm", 11.30, 108.20, provinceId: 68);
        var url = $"/api/v1/places/{place}/ideal-time";

        var empty = await _http.GetAsync(url).ReadAsync<IdealTimeDto>();
        empty.EnoughData.Should().BeFalse();
        empty.TotalCheckIns.Should().Be(0);
        empty.MinCheckIns.Should().Be(20);

        // 12 mornings in March (08:00 VN = 01:00 UTC) and 8 evenings in July (19:00 VN = 12:00 UTC)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var times = Enumerable.Range(1, 12).Select(d => new DateTime(2026, 3, d, 1, 0, 0, DateTimeKind.Utc))
                .Concat(Enumerable.Range(1, 8).Select(d => new DateTime(2026, 7, d, 12, 0, 0, DateTimeKind.Utc)));
            foreach (var t in times)
                db.CheckIns.Add(new CheckIn
                {
                    UserId = user.Id, PlaceId = place, CheckedInAt = t, LocalDate = DateOnly.FromDateTime(t.AddHours(7)),
                    Location = Geo.Point(11.30, 108.20), DistanceMeters = 5, Visibility = Visibility.Public,
                });
            await db.SaveChangesAsync();
        }

        var r = await _http.GetAsync(url).ReadAsync<IdealTimeDto>();
        r.EnoughData.Should().BeTrue();
        r.TotalCheckIns.Should().Be(20);
        r.ByMonth[2].CheckIns.Should().Be(12);
        r.ByMonth[6].CheckIns.Should().Be(8);
        r.BestMonths.Should().Equal(3, 7);
        r.BusiestSlot.Should().Be(0);
        r.ByWeekday.Sum(w => w.Counts[3]).Should().Be(8, "19:00 Vietnam time is an evening");

        (await _http.GetAsync($"/api/v1/places/{Guid.NewGuid()}/ideal-time")).ShouldBeStatus(404);
    }
}
