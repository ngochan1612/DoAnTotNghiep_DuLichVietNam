using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TourV.Application.Auth;
using TourV.Application.Common;
using TourV.Application.Places;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Infrastructure.Persistence;

namespace TourV.IntegrationTests;

/// <summary>DD01-DD05 and QT04 through the real API and SQL Server (geography, spatial queries, unique indexes).</summary>
[Collection(ApiCollection.Name)]
public class PlacesTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();

    // Real coordinates: Chợ Bến Thành and two places nearby, plus a place in Đà Lạt.
    private const double BenThanhLat = 10.7725, BenThanhLng = 106.6980;

    private async Task<Guid> AddPlaceAsync(string name, double lat, double lng, string categoryCode = "sightseeing",
        PlaceStatus status = PlaceStatus.Approved, int? provinceId = 79, string? hours = null, string[]? aliases = null,
        string? address = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var place = new Place
        {
            Location = Geo.Point(lat, lng),
            CategoryId = await db.Categories.Where(c => c.Code == categoryCode).Select(c => c.Id).FirstAsync(),
            ProvinceId = provinceId,
            Status = status,
            Source = PlaceSource.Manual,
            Address = address,
        };
        place.SetName(name);
        if (aliases is not null) place.SetAliases(aliases);
        if (hours is not null && OpeningHoursParser.TryParse(hours, out var h))
        {
            place.OpeningHoursText = hours;
            place.OpeningHours = h!.ToJson();
        }
        db.Places.Add(place);
        await db.SaveChangesAsync();
        return place.Id;
    }

    private async Task<string> SignUpAsync(string email)
    {
        await _http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("Người Thử", email, "matkhau123"));
        var verified = await _http.PostAsJsonAsync("/api/v1/auth/verify-email",
            new VerifyEmailRequest(email, factory.Emails.LastCodeFor(email)));
        return (await verified.Content.ReadFromJsonAsync<AuthResponse>())!.AccessToken;
    }

    private static HttpRequestMessage Authed(HttpMethod method, string url, string token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        return request;
    }

    private static async Task<JsonElement> Json(HttpResponseMessage r) =>
        JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Search_ignores_accents_hides_pending_places_and_filters_by_radius()
    {
        var market = await AddPlaceAsync("Chợ Bến Thành Thử Nghiệm", BenThanhLat, BenThanhLng);
        var church = await AddPlaceAsync("Nhà thờ Đức Bà Thử Nghiệm", 10.7798, 106.6990, "culture-history");
        await AddPlaceAsync("Chợ Bến Thành Chờ Duyệt", BenThanhLat, BenThanhLng + 0.001, status: PlaceStatus.Pending);
        var dalat = await AddPlaceAsync("Chợ Đà Lạt Thử Nghiệm", 11.9425, 108.4370, provinceId: 68);

        // DD01: "cho ben thanh" (no accents) finds the approved place, never the pending one
        var byName = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=cho%20ben%20thanh%20thu", TestHelpers.Json);
        byName!.Items.Select(p => p.Id).Should().Contain(market);
        byName.Items.Should().NotContain(p => p.Name.Contains("Chờ Duyệt"));

        // radius 2 km around Bến Thành: the market and the church (~0.8 km), not Đà Lạt; sorted by distance
        var near = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>(
            FormattableString.Invariant($"/api/v1/places?q=thu%20nghiem&lat={BenThanhLat}&lng={BenThanhLng}&radiusKm=2"), TestHelpers.Json);
        near!.Items.Select(p => p.Id).Should().ContainInOrder(market, church).And.NotContain(dalat);
        near.Items.First(p => p.Id == church).DistanceKm.Should().BeInRange(0.7, 0.9);

        // province + category filters
        var inDalat = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=thu%20nghiem&provinceId=68", TestHelpers.Json);
        inDalat!.Items.Select(p => p.Id).Should().Equal(dalat);

        // DD02: map bounds around District 1
        var markers = await _http.GetFromJsonAsync<List<PlaceMarkerDto>>(
            "/api/v1/places/map?minLat=10.76&minLng=106.69&maxLat=10.79&maxLng=106.71");
        markers!.Select(m => m.Id).Should().Contain([market, church]).And.NotContain(dalat);

        // Searching in map view: the keyword and province filter the markers like the list does
        const string vietnam = "minLat=6&minLng=100&maxLat=24&maxLng=118";
        var found = await _http.GetFromJsonAsync<List<PlaceMarkerDto>>($"/api/v1/places/map?{vietnam}&q=cho%20ben%20thanh%20thu");
        found!.Select(m => m.Id).Should().Equal(market);
        var inDalatMap = await _http.GetFromJsonAsync<List<PlaceMarkerDto>>($"/api/v1/places/map?{vietnam}&q=thu%20nghiem&provinceId=68");
        inDalatMap!.Select(m => m.Id).Should().Equal(dalat);

        // Other names (OSM alt_name): "Hồ Gươm" finds Hồ Hoàn Kiếm, in the list and on the map
        var lake = await AddPlaceAsync("Hồ Hoàn Kiếm Thử Nghiệm", 21.0287, 105.8524, "nature", provinceId: 1, aliases: ["Hồ Gươm Thử Nghiệm"]);
        var byAlias = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=ho%20guom%20thu", TestHelpers.Json);
        byAlias!.Items.Select(p => p.Id).Should().Equal(lake);
        var onMap = await _http.GetFromJsonAsync<List<PlaceMarkerDto>>($"/api/v1/places/map?{vietnam}&q=h%E1%BB%93%20g%C6%B0%C6%A1m%20th%E1%BB%AD");
        onMap!.Select(m => m.Id).Should().Equal(lake);
    }

    [Fact]
    public async Task Search_also_matches_the_address_and_former_province_names()
    {
        const string vietnam = "minLat=6&minLng=100&maxLat=24&maxLng=118";
        // The address is searched without accents, "đ" included
        var byAddress = await AddPlaceAsync("Quán Không Tên Thử", 10.7760, 106.7010,
            address: "Số 9 Đường Đông Du Thử Địa Chỉ, Phường Sài Gòn");
        var found = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=dong%20du%20thu%20dia%20chi", TestHelpers.Json);
        found!.Items.Select(p => p.Id).Should().Equal(byAddress);
        var onMap = await _http.GetFromJsonAsync<List<PlaceMarkerDto>>($"/api/v1/places/map?{vietnam}&q=%C4%90%C3%B4ng%20Du%20Th%E1%BB%AD%20%C4%90%E1%BB%8Ba");
        onMap!.Select(m => m.Id).Should().Equal(byAddress);

        // "Hà Giang" (merged into Tuyên Quang in 2025): places of Tuyên Quang near the old Hà Giang, not the whole province
        var quanBa = await AddPlaceAsync("Cổng Trời Quản Bạ Thử", 23.07, 104.98, "nature", provinceId: 8);
        var tuyenQuang = await AddPlaceAsync("Quảng Trường Tuyên Quang Thử", 21.82, 105.21, provinceId: 8);
        var oldName = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=ha%20giang&size=50", TestHelpers.Json);
        oldName!.Items.Select(p => p.Id).Should().Contain(quanBa).And.NotContain(tuyenQuang);

        // A current province named in full finds its places even without the name in them
        var current = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=Tuy%C3%AAn%20Quang&size=50", TestHelpers.Json);
        current!.Items.Select(p => p.Id).Should().Contain([quanBa, tuyenQuang]);
        // ...also with the "Tỉnh"/"TP." prefix shown in the app, and for a former province
        var prefixed = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=T%E1%BB%89nh%20Tuy%C3%AAn%20Quang&size=50", TestHelpers.Json);
        prefixed!.Items.Select(p => p.Id).Should().Contain([quanBa, tuyenQuang]);
        var oldPrefixed = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=t%E1%BB%89nh%20ha%20giang&size=50", TestHelpers.Json);
        oldPrefixed!.Items.Select(p => p.Id).Should().Contain(quanBa).And.NotContain(tuyenQuang);
    }

    [Fact]
    public async Task Kind_plus_area_queries_and_name_first_ranking()
    {
        var cafe = await AddPlaceAsync("Quán Biển Xanh Kiểm Thử", 12.241, 109.191, "cafe", provinceId: 56);
        var museum = await AddPlaceAsync("Nhà Nghỉ Biển Kiểm Thử", 12.242, 109.192, "lodging", provinceId: 56);
        var farCafe = await AddPlaceAsync("Quán Xa Nha Trang Kiểm Thử", 11.57, 108.99, "cafe", provinceId: 56);

        // "cà phê Nha Trang": no place has that phrase, so cafés around Nha Trang (not one in Phan Rang) (not the far one, not the museum)
        var cafes = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=c%C3%A0%20ph%C3%AA%20Nha%20Trang&size=50", TestHelpers.Json);
        cafes!.Items.Select(p => p.Id).Should().Contain(cafe).And.NotContain(museum).And.NotContain(farCafe);
        cafes.Items.Should().OnlyContain(p => p.CategoryName == "Cà phê");

        // "chợ Nha Trang": "chợ" is a whole word, so a market is found and "Chocolate…" is not
        var choco = await AddPlaceAsync("Chocolate Biển Kiểm Thử", 12.243, 109.193, "food", provinceId: 56);
        var market = await AddPlaceAsync("Chợ Biển Kiểm Thử", 12.244, 109.194, provinceId: 56);
        var markets = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=ch%E1%BB%A3%20Nha%20Trang&size=50", TestHelpers.Json);
        var rental = await AddPlaceAsync("Dịch Vụ Cho Thuê Biển Kiểm Thử", 12.245, 109.195, provinceId: 56);
        markets!.Items.Select(p => p.Id).Should().Contain(market).And.NotContain(choco).And.NotContain(rental, "chợ typed with diacritics is not cho");

        // "khu du lịch Nha Trang" / "KDL Nha Trang": places named as a tourist area there, not a guest house with "du lịch"
        var resortArea = await AddPlaceAsync("Khu Du Lịch Đảo Kiểm Thử", 12.246, 109.196, provinceId: 56);
        var shortName = await AddPlaceAsync("KDL Hòn Kiểm Thử", 12.247, 109.197, "nature", provinceId: 56);
        var guestHouse = await AddPlaceAsync("Nhà Nghỉ Du Lịch Kiểm Thử", 12.248, 109.198, "lodging", provinceId: 56);
        foreach (var q in new[] { "khu%20du%20l%E1%BB%8Bch%20Nha%20Trang", "KDL%20Nha%20Trang" })
        {
            var spots = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>($"/api/v1/places?q={q}&size=50", TestHelpers.Json);
            spots!.Items.Select(p => p.Id).Should().Contain([resortArea, shortName]).And.NotContain(guestHouse).And.NotContain(choco);
        }

        // "nhà hàng Nha Trang": the place named so comes first, then the other restaurants there (not only the named one)
        var named = await AddPlaceAsync("Nhà Hàng Nha Trang Kiểm Thử", 12.249, 109.199, "food", provinceId: 56);
        var seafood = await AddPlaceAsync("Quán Hải Sản Biển Kiểm Thử", 12.250, 109.190, "food", provinceId: 56);
        var restaurants = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=nh%C3%A0%20h%C3%A0ng%20Nha%20Trang&size=50", TestHelpers.Json);
        restaurants!.Items.First().Id.Should().Be(named);
        restaurants.Items.Select(p => p.Id).Should().Contain(seafood).And.NotContain(resortArea);

        // "Sài Gòn" is the whole TP. Hồ Chí Minh
        var saigonPlace = await AddPlaceAsync("Nhà Văn Hóa Kiểm Thử Quận Một", 10.776, 106.701);
        var saigon = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=S%C3%A0i%20G%C3%B2n&size=50", TestHelpers.Json);
        saigon!.Items.Select(p => p.Id).Should().Contain(saigonPlace, "its name does not say Sài Gòn, but it is in TP. Hồ Chí Minh");
        var exactName = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=Nh%C3%A0%20V%C4%83n%20H%C3%B3a%20Ki%E1%BB%83m%20Th%E1%BB%AD&size=5", TestHelpers.Json);
        exactName!.Items.First().Id.Should().Be(saigonPlace);

        // the name beats the address; typed with diacritics, "phở" beats "phố"
        var byAddress = await AddPlaceAsync("Khách Sạn Kiểm Thử Xếp Hạng", 10.770, 106.698, address: "1 Đường Chợ Lớn Xếp Hạng Thử");
        var byName = await AddPlaceAsync("Chợ Lớn Xếp Hạng Thử", 10.750, 106.660);
        var ranked = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=ch%E1%BB%A3%20l%E1%BB%9Bn%20x%E1%BA%BFp%20h%E1%BA%A1ng%20th%E1%BB%AD&size=5", TestHelpers.Json);
        ranked!.Items.Select(p => p.Id).Should().ContainInOrder(byName, byAddress);
        var street = await AddPlaceAsync("Phố Kiểm Thử Dấu", 10.771, 106.699);
        var soup = await AddPlaceAsync("Phở Kiểm Thử Dấu", 10.772, 106.700, "food");
        var pho = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=Ph%E1%BB%9F%20Ki%E1%BB%83m%20Th%E1%BB%AD%20D%E1%BA%A5u&size=5", TestHelpers.Json);
        pho!.Items.Select(p => p.Id).Should().ContainInOrder(soup, street);
    }

    [Fact]
    public async Task Default_list_shows_real_photos_first_then_the_best_rated()
    {
        // Same name prefix, so only the cover kind and the score decide; the best rated place has no photo at all.
        var none = await AddPlaceAsync("Thứ Tự Ảnh Thử Không Ảnh", 10.80, 106.70);
        var illustration = await AddPlaceAsync("Thứ Tự Ảnh Thử Minh Họa", 10.80, 106.71);
        var post = await AddPlaceAsync("Thứ Tự Ảnh Thử Bài Viết", 10.80, 106.72);
        var official = await AddPlaceAsync("Thứ Tự Ảnh Thử Chính Thức", 10.80, 106.73);
        var officialBetter = await AddPlaceAsync("Thứ Tự Ảnh Thử Chính Thức Hay", 10.80, 106.74);
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            foreach (var (id, kind, count, average) in new[]
                     {
                         (none, PlaceCoverKind.None, 50, 5.0), (illustration, PlaceCoverKind.Illustration, 20, 4.8),
                         (post, PlaceCoverKind.Post, 0, 0.0), (official, PlaceCoverKind.Official, 2, 3.0),
                         (officialBetter, PlaceCoverKind.Official, 30, 4.6),
                     })
            {
                var p = await db.Places.FirstAsync(x => x.Id == id);
                (p.CoverKind, p.RatingCount, p.RatingAverage) = (kind, count, average);
            }
            await db.SaveChangesAsync();
        }

        var list = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=thu%20tu%20anh%20thu", TestHelpers.Json);
        list!.Items.Select(p => p.Id).Should().Equal(officialBetter, official, post, illustration, none);

        // A sort chosen by the user still wins: by rating, the place without a photo comes first.
        var byRating = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=thu%20tu%20anh%20thu&sort=Rating", TestHelpers.Json);
        byRating!.Items[0].Id.Should().Be(none);
    }

    [Fact]
    public async Task Detail_shows_opening_hours_and_pending_places_are_not_found()
    {
        var open = await AddPlaceAsync("Bảo tàng Giờ Mở Cửa", 10.7769, 106.7009, "culture-history", hours: "Mo off; Tu-Su 08:00-17:00");
        var pending = await AddPlaceAsync("Quán Chưa Duyệt", 10.7770, 106.7010, "cafe", PlaceStatus.Pending);

        var detail = await _http.GetFromJsonAsync<PlaceDetailDto>($"/api/v1/places/{open}", TestHelpers.Json);
        detail!.OpeningHours!.Text.Should().Be("Mo off; Tu-Su 08:00-17:00");
        detail.OpeningHours.Days.Should().HaveCount(7);
        detail.OpeningHours.Days[0].Ranges.Should().BeEmpty(); // Monday closed
        detail.ProvinceName.Should().Be("TP. Hồ Chí Minh");

        (await _http.GetAsync($"/api/v1/places/{pending}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var missing = await _http.GetAsync($"/api/v1/places/{Guid.NewGuid()}");
        (await Json(missing)).GetProperty("title").GetString().Should().Be("Không tìm thấy địa điểm.");
    }

    [Fact]
    public async Task One_review_per_user_per_place_with_bayesian_score_and_cursor_paging()
    {
        var place = await AddPlaceAsync("Thác Đánh Giá", 11.90, 108.40, "nature", provinceId: 68);
        var url = $"/api/v1/places/{place}/reviews/me";

        // guests cannot review
        (await _http.PutAsJsonAsync(url, new UpsertReviewRequest(5, null))).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var tokens = new List<string>();
        foreach (var (email, rating) in new[] { ("rv1@example.com", 5), ("rv2@example.com", 4), ("rv3@example.com", 3) })
        {
            var token = await SignUpAsync(email);
            tokens.Add(token);
            (await _http.SendAsync(Authed(HttpMethod.Put, url, token, new UpsertReviewRequest(rating, $"Đánh giá {rating} sao"))))
                .StatusCode.Should().Be(HttpStatusCode.OK);
        }
        // the first user edits instead of adding a second review
        var edited = await _http.SendAsync(Authed(HttpMethod.Put, url, tokens[0], new UpsertReviewRequest(2, "Đổi ý")));
        (await edited.Content.ReadFromJsonAsync<ReviewDto>())!.Rating.Should().Be(2);

        var detail = await (await _http.SendAsync(Authed(HttpMethod.Get, $"/api/v1/places/{place}", tokens[0])))
            .Content.ReadFromJsonAsync<PlaceDetailDto>(TestHelpers.Json);
        detail!.RatingCount.Should().Be(3);
        detail.RatingAverage.Should().Be(3); // (2 + 4 + 3) / 3
        detail.RatingDistribution.Should().Equal(0, 1, 1, 1, 0);
        detail.MyReview!.Content.Should().Be("Đổi ý");
        detail.MyReview.IsMine.Should().BeTrue();
        detail.Rating.Should().BeInRange(1, 5);

        // cursor paging: 2 + 1, newest first, no duplicates
        var first = await _http.GetFromJsonAsync<CursorPage<ReviewDto>>($"/api/v1/places/{place}/reviews?limit=2");
        first!.Items.Should().HaveCount(2);
        first.NextCursor.Should().NotBeNull();
        var second = await _http.GetFromJsonAsync<CursorPage<ReviewDto>>($"/api/v1/places/{place}/reviews?limit=2&cursor={first.NextCursor}");
        second!.Items.Should().HaveCount(1);
        second.NextCursor.Should().BeNull();
        first.Items.Concat(second.Items).Select(r => r.Id).Should().OnlyHaveUniqueItems().And.HaveCount(3);

        // delete my review: the aggregate follows
        (await _http.SendAsync(Authed(HttpMethod.Delete, url, tokens[0]))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await _http.GetFromJsonAsync<PlaceDetailDto>($"/api/v1/places/{place}", TestHelpers.Json))!.RatingCount.Should().Be(2);

        // invalid rating
        var invalid = await _http.SendAsync(Authed(HttpMethod.Put, url, tokens[1], new UpsertReviewRequest(6, null)));
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(invalid)).GetProperty("errors").GetProperty("rating")[0].GetString().Should().Be("Số sao từ 1 đến 5.");
    }

    [Fact]
    public async Task Proposals_are_pending_get_their_province_from_the_boundary_and_appear_after_approval()
    {
        var token = await SignUpAsync("proposer@example.com");
        var cafeId = await CategoryIdAsync("cafe");

        // Đà Lạt -> Lâm Đồng, found from the province boundary (business rule: Boundary.Contains(point))
        var created = await _http.SendAsync(Authed(HttpMethod.Post, "/api/v1/places/proposals", token,
            new ProposePlaceRequest("Cà phê Đề Xuất Đồi Thông", cafeId, 11.9465, 108.4419, null, "Phường 3", null, "Mo-Su 07:00-22:00")));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var proposal = (await created.Content.ReadFromJsonAsync<ProposalDto>())!;
        proposal.Status.Should().Be("pending");
        proposal.ProvinceName.Should().Be("Lâm Đồng");

        // not visible yet
        (await _http.GetAsync($"/api/v1/places/{proposal.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var search = await _http.GetFromJsonAsync<PagedResult<PlaceSummaryDto>>("/api/v1/places?q=de%20xuat%20doi%20thong", TestHelpers.Json);
        search!.Items.Should().BeEmpty();

        // same name within 100 m -> conflict
        var duplicate = await _http.SendAsync(Authed(HttpMethod.Post, "/api/v1/places/proposals", token,
            new ProposePlaceRequest("ca phe de xuat doi thong", cafeId, 11.9466, 108.4419, null, null, null, null)));
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // at sea: no province contains the point -> the user must choose one
        var atSea = await _http.SendAsync(Authed(HttpMethod.Post, "/api/v1/places/proposals", token,
            new ProposePlaceRequest("Điểm Ngoài Khơi", cafeId, 9.0, 112.0, null, null, null, null)));
        atSea.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Json(atSea)).GetProperty("code").GetString().Should().Be("province_required");

        var mine = await (await _http.SendAsync(Authed(HttpMethod.Get, "/api/v1/places/proposals/mine", token)))
            .Content.ReadFromJsonAsync<List<ProposalDto>>();
        mine!.Should().ContainSingle(p => p.Id == proposal.Id);

        // QT04: the admin approves, then the place is public
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IPlaceAdminService>().ApproveAsync(proposal.Id, CancellationToken.None);
        (await _http.GetAsync($"/api/v1/places/{proposal.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Province_locate_endpoint()
    {
        var hue = await _http.GetAsync("/api/v1/provinces/locate?lat=16.4637&lng=107.5909");
        (await Json(hue)).GetProperty("name").GetString().Should().Be("Huế");
        (await _http.GetAsync("/api/v1/provinces/locate?lat=9&lng=112")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Admin_rejects_with_a_note_and_soft_deleted_places_disappear()
    {
        var token = await SignUpAsync("rejected@example.com");
        var created = await _http.SendAsync(Authed(HttpMethod.Post, "/api/v1/places/proposals", token,
            new ProposePlaceRequest("Quán Bị Từ Chối", await CategoryIdAsync("food"), 10.80, 106.70, null, null, null, null)));
        var proposal = (await created.Content.ReadFromJsonAsync<ProposalDto>())!;
        var approved = await AddPlaceAsync("Điểm Sẽ Bị Ẩn", 10.81, 106.71);

        using (var scope = factory.Services.CreateScope())
        {
            var admin = scope.ServiceProvider.GetRequiredService<IPlaceAdminService>();
            await admin.RejectAsync(proposal.Id, "Trùng với địa điểm đã có", CancellationToken.None);
            await admin.DeleteAsync(approved, CancellationToken.None);
        }

        var mine = await (await _http.SendAsync(Authed(HttpMethod.Get, "/api/v1/places/proposals/mine", token)))
            .Content.ReadFromJsonAsync<List<ProposalDto>>();
        mine!.Single().Should().Match<ProposalDto>(p => p.Status == "rejected" && p.ModerationNote == "Trùng với địa điểm đã có");
        (await _http.GetAsync($"/api/v1/places/{approved}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private async Task<int> CategoryIdAsync(string code) =>
        (await _http.GetFromJsonAsync<List<TourV.Application.Lookups.CategoryDto>>("/api/v1/categories"))!.Single(c => c.Code == code).Id;

    [Fact]
    public async Task Admin_uploads_place_photos_without_exif_and_the_app_gets_them()
    {
        var place = await AddPlaceAsync("Quán Có Ảnh Tải Lên", 10.79, 106.69, "food");
        using var bmp = new SkiaSharp.SKBitmap(80, 60);
        bmp.Erase(SkiaSharp.SKColors.Orange);
        using var img = SkiaSharp.SKImage.FromBitmap(bmp);
        var png = img.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100).ToArray();

        using (var scope = factory.Services.CreateScope())
        {
            var admin = scope.ServiceProvider.GetRequiredService<IPlaceAdminService>();
            await admin.AddImageAsync(place, new AddImageRequest("https://upload.wikimedia.org/a.jpg", "Wikimedia Commons", null), CancellationToken.None);
            await admin.AddUploadedImageAsync(place, new MemoryStream(png), "  Ảnh tự chụp ", CancellationToken.None);
            await admin.Invoking(a => a.AddUploadedImageAsync(Guid.NewGuid(), new MemoryStream(png), null, CancellationToken.None))
                .Should().ThrowAsync<AppException>();
        }

        var detail = await _http.GetFromJsonAsync<PlaceDetailDto>($"/api/v1/places/{place}", TestHelpers.Json);
        detail!.Images.Should().HaveCount(2);
        var uploaded = detail.Images[1];
        uploaded.Url.Should().StartWith("/media/places/").And.EndWith(".jpg", "every upload is re-encoded as a plain JPEG");
        uploaded.Attribution.Should().Be("Ảnh tự chụp");
        var file = await _http.GetAsync(uploaded.Url);
        file.StatusCode.Should().Be(HttpStatusCode.OK);
        file.Content.Headers.ContentType!.MediaType.Should().Be("image/jpeg");
    }
}
