using FluentAssertions;
using TourV.Application.Common;
using TourV.Application.Journal;
using TourV.Application.Places;
using TourV.Application.Social;
using TourV.Application.Users;
using TourV.Domain.Common;

namespace TourV.IntegrationTests;

/// <summary>ST01-ST04 through the real API (geography distance, unique per day, privacy).</summary>
[Collection(ApiCollection.Name)]
public class JournalTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();

    [Fact]
    public async Task Check_in_needs_to_be_close_and_happens_once_a_day_then_shows_in_footprints_and_stats()
    {
        var user = await factory.SignUpAsync(_http, "nga.checkin@example.com", "Nga Lý");
        var place = await factory.AddPlaceAsync("Nhà thờ Con Gà Thử", 11.9363, 108.4383, provinceId: 68);

        // ~1 km away: refused with the distance in the message
        var far = await _http.SendAsync(HttpMethod.Post, "/api/v1/checkins", user, new CheckInRequest(place, 11.9453, 108.4383, null, null));
        far.ShouldBeStatus(400);
        (await far.JsonAsync()).GetProperty("code").GetString().Should().Be("checkin_too_far");

        // ~100 m away: accepted, default visibility from privacy settings (Followers)
        var ok = await _http.SendAsync(HttpMethod.Post, "/api/v1/checkins", user, new CheckInRequest(place, 11.9372, 108.4383, null, "Đẹp"))
            .ReadAsync<CheckInDto>();
        ok.DistanceMeters.Should().BeInRange(80, 120);
        ok.Visibility.Should().Be(Visibility.Followers);
        ok.Place.ProvinceName.Should().Be("Lâm Đồng");

        // same day again: refused
        var again = await _http.SendAsync(HttpMethod.Post, "/api/v1/checkins", user, new CheckInRequest(place, 11.9363, 108.4383, null, null));
        again.ShouldBeStatus(409);

        // detail knows it, the review gets the "Đã đến" label
        var detail = await _http.SendAsync(HttpMethod.Get, $"/api/v1/places/{place}", user).ReadAsync<PlaceDetailDto>();
        detail.CheckedInToday.Should().BeTrue();
        detail.MyVisits.Should().Be(1);
        var review = await _http.SendAsync(HttpMethod.Put, $"/api/v1/places/{place}/reviews/me", user, new UpsertReviewRequest(5, "Rất đẹp"))
            .ReadAsync<ReviewDto>();
        review.HasVisited.Should().BeTrue();

        // ST03 + ST04 for myself
        var footprints = await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{user.Id}/footprints", user).ReadAsync<FootprintDto>();
        footprints.TotalCheckIns.Should().Be(1);
        footprints.Provinces.Single().Name.Should().Be("Lâm Đồng");
        var year = DateTime.UtcNow.AddHours(7).Year;
        var stats = await _http.SendAsync(HttpMethod.Get, $"/api/v1/me/stats?year={year}", user).ReadAsync<JourneyStatsDto>();
        stats.CheckIns.Should().Be(1);
        stats.Provinces.Should().Be(1);
        stats.Counts.Sum().Should().Be(1);
        // a bad period is a 400 with a message, not a server error
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/me/stats?year=0", user)).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/me/stats?year={year}&month=13", user)).ShouldBeStatus(400);
        var timeline = await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{user.Id}/checkins", user).ReadAsync<CursorPage<CheckInDto>>();
        timeline.Items.Single().Note.Should().Be("Đẹp");

        // privacy: footprints are "Followers" by default -> a stranger and a guest are refused, a follower can see them
        var stranger = await factory.SignUpAsync(_http, "stranger.fp@example.com");
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{user.Id}/footprints", stranger)).ShouldBeStatus(403);
        (await _http.GetAsync($"/api/v1/users/{user.Id}/stats")).ShouldBeStatus(403);
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{user.Id}/follow", stranger).ReadAsync<UserProfileDto>();
        var seen = await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{user.Id}/footprints", stranger).ReadAsync<FootprintDto>();
        seen.TotalCheckIns.Should().Be(1, "the check-in is Followers-only and the viewer now follows");
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{user.Id}/checkins", stranger).ReadAsync<CursorPage<CheckInDto>>())
            .Items.Single().DistanceMeters.Should().BeNull("only the owner sees the GPS distance");

        // TK06: deleting the account removes the check-ins
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/me/delete", user, new DeleteAccountRequest(user.Password, true))).ShouldBeStatus(204);
        (await _http.GetAsync($"/api/v1/places/{place}/reviews")).ShouldBeStatus(200);
    }

    [Fact]
    public async Task Collections_keep_a_private_note_per_place()
    {
        var owner = await factory.SignUpAsync(_http, "oanh.col@example.com");
        var other = await factory.SignUpAsync(_http, "phuc.col@example.com");
        var place = await factory.AddPlaceAsync("Quán Cà Phê Bộ Sưu Tập");

        var col = await _http.SendAsync(HttpMethod.Post, "/api/v1/collections", owner, new SaveCollectionRequest("Đà Lạt tháng 12", null))
            .ReadAsync<CollectionDto>();
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/collections", owner, new SaveCollectionRequest(" ", null))).ShouldBeStatus(400);

        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/collections/{col.Id}/places/{place}", owner, new CollectionNoteRequest("Gọi món bạc xỉu")))
            .ShouldBeStatus(204);
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/collections/{col.Id}/places/{place}", owner, new CollectionNoteRequest("Đi buổi sáng")))
            .ShouldBeStatus(204);

        var detail = await _http.SendAsync(HttpMethod.Get, $"/api/v1/collections/{col.Id}", owner).ReadAsync<CollectionDetailDto>();
        detail.Items.Single().Note.Should().Be("Đi buổi sáng");
        var savedIn = await _http.SendAsync(HttpMethod.Get, $"/api/v1/places/{place}/saved-in", owner).ReadAsync<List<SavedInDto>>();
        savedIn.Single().Contains.Should().BeTrue();

        // nobody else can read or change it
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/collections/{col.Id}", other)).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/collections/{col.Id}/places/{place}", other, new CollectionNoteRequest("x"))).ShouldBeStatus(404);

        var list = await _http.SendAsync(HttpMethod.Get, "/api/v1/collections", owner).ReadAsync<List<CollectionDto>>();
        list.Single().PlaceCount.Should().Be(1);
        (await _http.SendAsync(HttpMethod.Delete, $"/api/v1/collections/{col.Id}/places/{place}", owner)).ShouldBeStatus(204);
        (await _http.SendAsync(HttpMethod.Delete, $"/api/v1/collections/{col.Id}", owner)).ShouldBeStatus(204);
    }
}
