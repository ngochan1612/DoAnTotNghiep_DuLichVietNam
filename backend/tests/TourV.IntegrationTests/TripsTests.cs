using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TourV.Application.Common;
using TourV.Application.Itineraries;
using TourV.Application.Social;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Prices;
using TourV.Domain.Social;
using TourV.Domain.Trips;
using TourV.Infrastructure.Persistence;

namespace TourV.IntegrationTests;

/// <summary>ST05 itineraries + route optimisation, NH01/NH02 trip groups.</summary>
[Collection(ApiCollection.Name)]
public class TripsTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();

    [Fact]
    public async Task Itinerary_day_is_optimised_and_the_new_order_is_saved()
    {
        var user = await factory.SignUpAsync(_http, "quang.trip@example.com");
        // Five places on a north-south line in Đà Lạt, added in a zigzag order.
        var lat = new[] { 11.930, 11.960, 11.940, 11.970, 11.950 };
        var places = new List<Guid>();
        for (var i = 0; i < lat.Length; i++) places.Add(await factory.AddPlaceAsync($"Điểm Lộ Trình {i}", lat[i], 108.44, provinceId: 68));

        var it = await _http.SendAsync(HttpMethod.Post, "/api/v1/itineraries", user,
            new CreateItineraryRequest("Đà Lạt 2 ngày", new DateOnly(2026, 12, 1), 2, null, false)).ReadAsync<ItineraryDto>();
        it.Days.Should().HaveCount(2);
        it.Days[1].Date.Should().Be(new DateOnly(2026, 12, 2));
        var day = it.Days[0].Id;
        foreach (var p in places)
            it = await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/days/{day}/items", user, new AddItemRequest(p, null, 45, null))
                .ReadAsync<ItineraryDto>();

        var preview = await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/optimize", user,
            new OptimizeRequest(day, null, null, new TimeOnly(8, 0), false)).ReadAsync<OptimizeResultDto>();
        preview.Method.Should().Be("brute-force");
        preview.KmAfter.Should().BeLessThan(preview.KmBefore);
        preview.SavedPercent.Should().BeGreaterThan(30);
        preview.Applied.Should().BeFalse();
        preview.Schedule[0].Arrival.Should().Be(new TimeOnly(8, 0));

        var applied = await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/optimize", user,
            new OptimizeRequest(day, null, null, new TimeOnly(8, 0), true)).ReadAsync<OptimizeResultDto>();
        var saved = await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}", user).ReadAsync<ItineraryDto>();
        saved.Days[0].Items.Select(i => i.Id).Should().Equal(applied.Order);
        var latitudes = saved.Days[0].Items.Select(i => i.Place.Latitude).ToList();
        (latitudes.SequenceEqual(latitudes.Order()) || latitudes.SequenceEqual(latitudes.OrderDescending())).Should().BeTrue("the optimised day follows the line");
        saved.Days[0].Items.Should().OnlyContain(i => i.PlannedTime != null);

        // manual reorder, move to another day, delete a day
        var reversed = saved.Days[0].Items.Select(i => i.Id).Reverse().ToList();
        saved = await _http.SendAsync(HttpMethod.Put, $"/api/v1/itineraries/{it.Id}/days/{day}/order", user, new ReorderRequest(reversed))
            .ReadAsync<ItineraryDto>();
        saved.Days[0].Items.Select(i => i.Id).Should().Equal(reversed);
        var moved = saved.Days[0].Items[0];
        saved = await _http.SendAsync(HttpMethod.Put, $"/api/v1/itineraries/{it.Id}/items/{moved.Id}", user,
            new UpdateItemRequest(new TimeOnly(9, 0), 30, "Ăn sáng", saved.Days[1].Id)).ReadAsync<ItineraryDto>();
        saved.Days[1].Items.Single().Note.Should().Be("Ăn sáng");
        saved = await _http.SendAsync(HttpMethod.Delete, $"/api/v1/itineraries/{it.Id}/days/{saved.Days[0].Id}", user).ReadAsync<ItineraryDto>();
        saved.Days.Should().ContainSingle().Which.DayNumber.Should().Be(1);

        // private itinerary: invisible to someone else
        var other = await factory.SignUpAsync(_http, "ron.trip@example.com");
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}", other)).ShouldBeStatus(404);
    }

    [Fact]
    public async Task Group_invite_join_leave_and_shared_itinerary()
    {
        var leader = await factory.SignUpAsync(_http, "son.group@example.com", "Sơn Trưởng Nhóm");
        var member = await factory.SignUpAsync(_http, "tam.group@example.com", "Tâm Thành Viên");
        var outsider = await factory.SignUpAsync(_http, "uyen.group@example.com");

        var group = await _http.SendAsync(HttpMethod.Post, "/api/v1/groups", leader,
            new SaveGroupRequest("Phượt Hà Giang", null, 8, new DateOnly(2026, 12, 20), new DateOnly(2026, 12, 23))).ReadAsync<GroupDetailDto>();
        group.MyRole.Should().Be(GroupRole.Leader);
        group.ProvinceName.Should().Be("Tuyên Quang");

        // only the leader invites
        var invite = await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/invites", leader, new CreateInviteRequest(24))
            .ReadAsync<InviteDto>();
        invite.Code.Should().HaveLength(8);
        invite.ExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddHours(24), TimeSpan.FromMinutes(2));

        (await _http.SendAsync(HttpMethod.Post, "/api/v1/groups/join", member, new JoinGroupRequest("WRONG123"))).ShouldBeStatus(400);
        var joined = await _http.SendAsync(HttpMethod.Post, "/api/v1/groups/join", member, new JoinGroupRequest(invite.Code.ToLowerInvariant()))
            .ReadAsync<GroupDetailDto>();
        joined.Members.Should().HaveCount(2);
        joined.MyRole.Should().Be(GroupRole.Member);
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/invites", member, new CreateInviteRequest(null))).ShouldBeStatus(403);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/groups/{group.Id}", outsider)).ShouldBeStatus(404);

        // the leader is told someone joined
        var notes = await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", leader).ReadAsync<CursorPage<NotificationDto>>();
        notes.Items.Should().Contain(n => n.Text.Contains("Tâm Thành Viên đã tham gia nhóm"));

        // NH02: a member creates the group itinerary, both can edit it
        var plan = await _http.SendAsync(HttpMethod.Post, "/api/v1/itineraries", member,
            new CreateItineraryRequest("Lịch trình chung", new DateOnly(2026, 12, 20), 3, group.Id, false)).ReadAsync<ItineraryDto>();
        plan.GroupName.Should().Be("Phượt Hà Giang");
        var place = await factory.AddPlaceAsync("Cột cờ Lũng Cú Thử", 23.3636, 105.3155, provinceId: 8);
        var edited = await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{plan.Id}/days/{plan.Days[0].Id}/items", leader,
            new AddItemRequest(place, new TimeOnly(7, 30), 60, null)).ReadAsync<ItineraryDto>();
        edited.CanEdit.Should().BeTrue();
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{plan.Id}", outsider)).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/groups/{group.Id}", leader).ReadAsync<GroupDetailDto>())
            .Itineraries.Should().ContainSingle(i => i.Id == plan.Id);

        // the leader leaves: the member becomes leader
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/leave", leader)).ShouldBeStatus(204);
        var after = await _http.SendAsync(HttpMethod.Get, $"/api/v1/groups/{group.Id}", member).ReadAsync<GroupDetailDto>();
        after.MyRole.Should().Be(GroupRole.Leader);
        after.Members.Should().ContainSingle();

        // expired codes are refused
        var old = await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/invites", member, new CreateInviteRequest(1)).ReadAsync<InviteDto>();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.GroupInvites.Where(i => i.Code == old.Code).ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
        }
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/groups/join", outsider, new JoinGroupRequest(old.Code))).ShouldBeStatus(400);
    }

    [Fact]
    public async Task Leader_invites_a_friend_who_joins_only_after_accepting()
    {
        var leader = await factory.SignUpAsync(_http, "lan.ginvite@example.com", "Lan Trưởng Nhóm");
        var friend = await factory.SignUpAsync(_http, "minh.ginvite@example.com", "Minh Bạn Lan");
        var other = await factory.SignUpAsync(_http, "nga.ginvite@example.com", "Nga Bạn Lan");
        var stranger = await factory.SignUpAsync(_http, "oanh.ginvite@example.com", "Oanh Người Lạ");
        async Task Befriend(TestUser a, TestUser b)
        {
            (await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{b.Id}/friend", a)).EnsureSuccessStatusCode();
            (await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{a.Id}/friend", b)).EnsureSuccessStatusCode();
        }
        await Befriend(leader, friend);
        await Befriend(leader, other);
        await Befriend(friend, stranger); // a friend of a friend is not the leader's friend

        var group = await _http.SendAsync(HttpMethod.Post, "/api/v1/groups", leader,
            new SaveGroupRequest("Phú Quốc mùa khô", null, null, new DateOnly(2026, 12, 12), null)).ReadAsync<GroupDetailDto>();

        // the leader sees friends who are not in the group yet
        var friends = await _http.SendAsync(HttpMethod.Get, $"/api/v1/groups/{group.Id}/friends", leader).ReadAsync<List<InvitableFriendDto>>();
        friends.Select(x => x.User.Id).Should().BeEquivalentTo([friend.Id, other.Id]);
        friends.Should().OnlyContain(x => !x.Invited);

        // only friends, only by the leader
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/friend-invites", leader, new InviteFriendRequest(stranger.Id)))
            .ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/friend-invites", leader, new InviteFriendRequest(friend.Id)))
            .ShouldBeStatus(204);
        using (var scope = factory.Services.CreateScope()) // the first invite is about to expire
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.GroupMemberInvites.Where(i => i.GroupId == group.Id && i.InviteeId == friend.Id)
                .ExecuteUpdateAsync(x => x.SetProperty(i => i.ExpiresAt, DateTime.UtcNow.AddHours(1)));
        }
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/friend-invites", leader, new InviteFriendRequest(friend.Id)))
            .ShouldBeStatus(204); // again while open: renewed to 72 h, no second notification
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.GroupMemberInvites.Where(i => i.GroupId == group.Id && i.InviteeId == friend.Id).Select(i => i.ExpiresAt).SingleAsync())
                .Should().BeAfter(DateTime.UtcNow.AddHours(71));
        }
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/friend-invites", leader, new InviteFriendRequest(other.Id)))
            .ShouldBeStatus(204);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/groups/{group.Id}/friends", leader).ReadAsync<List<InvitableFriendDto>>())
            .Should().OnlyContain(x => x.Invited);

        // the friend is notified and is not a member before accepting
        var notes = await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", friend).ReadAsync<CursorPage<NotificationDto>>();
        notes.Items.Where(n => n.Type == NotificationType.GroupMemberInvite).Should().ContainSingle()
            .Which.Text.Should().Be("Lan Trưởng Nhóm mời bạn tham gia nhóm \"Phú Quốc mùa khô\".");
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/groups/{group.Id}", friend)).ShouldBeStatus(404);
        var invites = await _http.SendAsync(HttpMethod.Get, "/api/v1/groups/invites", friend).ReadAsync<List<GroupMemberInviteDto>>();
        var invite = invites.Should().ContainSingle().Subject;
        invite.GroupName.Should().Be("Phú Quốc mùa khô");
        invite.Inviter!.Id.Should().Be(leader.Id);
        invite.MemberCount.Should().Be(1);

        // someone else cannot answer it
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/invites/{invite.Id}/accept", other)).ShouldBeStatus(404);

        var joined = await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/invites/{invite.Id}/accept", friend).ReadAsync<GroupDetailDto>();
        joined.MyRole.Should().Be(GroupRole.Member);
        joined.Members.Should().HaveCount(2);
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/invites/{invite.Id}/accept", friend)).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/groups/invites", friend).ReadAsync<List<GroupMemberInviteDto>>()).Should().BeEmpty();
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", leader).ReadAsync<CursorPage<NotificationDto>>())
            .Items.Should().Contain(n => n.Text.Contains("Minh Bạn Lan đã tham gia nhóm"));
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/friend-invites", leader, new InviteFriendRequest(friend.Id)))
            .ShouldBeStatus(400); // already a member
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/friend-invites", friend, new InviteFriendRequest(stranger.Id)))
            .ShouldBeStatus(403); // members do not invite

        // declined: not a member; an expired invite cannot be accepted
        var otherInvite = (await _http.SendAsync(HttpMethod.Get, "/api/v1/groups/invites", other).ReadAsync<List<GroupMemberInviteDto>>()).Single();
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/invites/{otherInvite.Id}/decline", other)).ShouldBeStatus(204);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/groups/{group.Id}", other)).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/friend-invites", leader, new InviteFriendRequest(other.Id)))
            .ShouldBeStatus(204); // invited again after declining
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.GroupMemberInvites.Where(i => i.Id == otherInvite.Id)
                .ExecuteUpdateAsync(x => x.SetProperty(i => i.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
        }
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/groups/invites", other).ReadAsync<List<GroupMemberInviteDto>>()).Should().BeEmpty();
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/invites/{otherInvite.Id}/accept", other)).ShouldBeStatus(400);
    }

    [Fact]
    public async Task Itinerary_weather_warns_outdoor_stops_of_the_next_5_days()
    {
        var user = await factory.SignUpAsync(_http, "vy.weather@example.com");
        var hill = await factory.AddPlaceAsync("Đồi Chè Thời Tiết", 11.88, 108.55, provinceId: 68, isOutdoor: true);
        var museum = await factory.AddPlaceAsync("Bảo Tàng Thời Tiết", 11.94, 108.45, provinceId: 68);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        var it = await _http.SendAsync(HttpMethod.Post, "/api/v1/itineraries", user,
            new CreateItineraryRequest("Đà Lạt mùa mưa", today.AddDays(1), 7, null, false)).ReadAsync<ItineraryDto>();
        var day1 = it.Days[0].Id;
        foreach (var p in new[] { hill, museum })
            await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/days/{day1}/items", user, new AddItemRequest(p, new TimeOnly(13, 30), 60, null));

        try
        {
            // no forecast (no OpenWeather key): 503, like the place weather
            (await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}/weather", user)).ShouldBeStatus(503);

            // every day: dry, except rain at the 13:00-16:00 slot (Vietnam time)
            factory.Weather.Respond = (_, _) => Enumerable.Range(0, 7)
                .SelectMany(d => new[] { 1, 4, 7, 10, 13, 16, 19, 22 }.Select(h => new TourV.Application.Places.ForecastSlot(
                    today.AddDays(d).ToDateTime(new TimeOnly(h, 0)).AddHours(-7), 27, 26, 28, h == 13 ? "mưa vừa" : "mây rải rác",
                    h == 13 ? "10d" : "03d", h == 13 ? 0.8 : 0.1, 85, h == 13 ? 3 : 0)))
                .ToList();
            var w = await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}/weather", user).ReadAsync<ItineraryWeatherDto>();

            w.AlertCount.Should().Be(1);
            w.Days.Select(d => d.HasForecast).Should().Equal(true, true, true, true, true, false, false);
            var stops = w.Days[0].Items.ToDictionary(i => i.ItemId);
            var items = (await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}", user).ReadAsync<ItineraryDto>()).Days[0].Items;
            var hillWeather = stops[items.Single(i => i.Place.Id == hill).Id];
            hillWeather.Alerts.Should().ContainSingle().Which.Kind.Should().Be(WeatherAlertKind.Rain);
            hillWeather.DrierTime.Should().Be(new TimeOnly(16, 0), "10:00 and 16:00 are dry, 16:00 is closer to 13:30");
            stops[items.Single(i => i.Place.Id == museum).Id].Alerts.Should().BeEmpty("the museum is indoors");
            w.Days[0].Summary!.RainChance.Should().Be(0.8);
            // the weather line of a stop without a warning
            var museumWeather = stops[items.Single(i => i.Place.Id == museum).Id];
            (museumWeather.Temperature, museumWeather.Description, museumWeather.WeatherIcon, museumWeather.Humidity, museumWeather.RainMm)
                .Should().Be((27d, "mưa vừa", "10d", 85d, 3d));

            // AI02 draft (not saved, kept on the phone): same weather by place id; days beyond 5 days have none
            var preview = await _http.SendAsync(HttpMethod.Post, "/api/v1/itineraries/weather/preview", user, new WeatherPreviewRequest([
                new WeatherPreviewDay(today.AddDays(1), [new WeatherPreviewItem(hill, new TimeOnly(13, 30), 60), new WeatherPreviewItem(Guid.NewGuid(), new TimeOnly(15, 0))]),
                new WeatherPreviewDay(today.AddDays(2), [new WeatherPreviewItem(museum, new TimeOnly(9, 0), 90)]),
                new WeatherPreviewDay(today.AddDays(8), [new WeatherPreviewItem(museum, new TimeOnly(9, 0), 90)]),
            ])).ReadAsync<ItineraryWeatherDto>();
            preview.Days.Select(d => d.HasForecast).Should().Equal(true, true, false);
            preview.Days[0].Items.Should().ContainSingle("an unknown place is left out").Which.ItemId.Should().Be(hill);
            preview.Days[0].Items[0].Alerts.Should().ContainSingle().Which.Kind.Should().Be(WeatherAlertKind.Rain);
            preview.Days[1].Items.Single().Should().Match<ItemWeatherDto>(i => i.ItemId == museum && i.Alerts.Count == 0 && i.Description == "mây rải rác");
            preview.AlertCount.Should().Be(1);
            (await _http.SendAsync(HttpMethod.Post, "/api/v1/itineraries/weather/preview", user, new WeatherPreviewRequest([]))).ShouldBeStatus(400);

            // a private itinerary's weather is as hidden as the itinerary
            var other = await factory.SignUpAsync(_http, "xuan.weather@example.com");
            (await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}/weather", other)).ShouldBeStatus(404);
        }
        finally
        {
            factory.Weather.Respond = null;
        }
    }
    [Fact]
    public async Task Public_itinerary_is_listed_shared_in_a_post_and_copied()
    {
        var owner = await factory.SignUpAsync(_http, "chu.share@example.com");
        var other = await factory.SignUpAsync(_http, "khach.share@example.com");
        var a = await factory.AddPlaceAsync("Điểm Chia Sẻ A", 16.06, 108.22, provinceId: 48);
        var b = await factory.AddPlaceAsync("Điểm Chia Sẻ B", 16.07, 108.23, provinceId: 48);
        var it = await _http.SendAsync(HttpMethod.Post, "/api/v1/itineraries", owner,
            new CreateItineraryRequest("Đà Nẵng cuối tuần", new DateOnly(2026, 12, 5), 2, null, false)).ReadAsync<ItineraryDto>();
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/days/{it.Days[0].Id}/items", owner, new AddItemRequest(a, new TimeOnly(8, 0), 60, "Ăn sáng"));
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/days/{it.Days[1].Id}/items", owner, new AddItemRequest(b, null, 90, null));
        var secret = await _http.SendAsync(HttpMethod.Post, "/api/v1/itineraries", owner,
            new CreateItineraryRequest("Riêng tư", new DateOnly(2026, 12, 5), 1, null, false)).ReadAsync<ItineraryDto>();

        // private: cannot be copied or shared
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/copy", other, new CopyItineraryRequest(null, null))).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", owner,
            new CreatePostRequest("Lịch trình của mình", [a], null, Visibility.Public, null, it.Id))).ShouldBeStatus(400);

        await _http.SendAsync(HttpMethod.Put, $"/api/v1/itineraries/{it.Id}", owner, new UpdateItineraryRequest(it.Title, it.StartDate, true))
            .ReadAsync<ItineraryDto>();
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{owner.Id}/itineraries", other).ReadAsync<List<ItinerarySummaryDto>>())
            .Select(i => i.Id).Should().Equal(it.Id);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{owner.Id}/itineraries", owner).ReadAsync<List<ItinerarySummaryDto>>())
            .Select(i => i.Id).Should().BeEquivalentTo([it.Id, secret.Id]);

        var post = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", owner,
            new CreatePostRequest("Lịch trình của mình", [a], null, Visibility.Public, null, it.Id)).ReadAsync<PostDto>();
        post.Itinerary!.Title.Should().Be("Đà Nẵng cuối tuần");
        post.Itinerary.DayCount.Should().Be(2);
        post.Itinerary.PlaceCount.Should().Be(2);

        var copy = await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/copy", other,
            new CopyItineraryRequest(new DateOnly(2027, 1, 10), null)).ReadAsync<ItineraryDto>();
        copy.Id.Should().NotBe(it.Id);
        copy.Title.Should().Be("Bản sao: Đà Nẵng cuối tuần");
        copy.StartDate.Should().Be(new DateOnly(2027, 1, 10));
        copy.IsPublic.Should().BeFalse();
        copy.CanEdit.Should().BeTrue();
        copy.Days.Select(d => d.Items.Count).Should().Equal(1, 1);
        copy.Days[0].Items[0].Note.Should().Be("Ăn sáng");
        copy.Days[0].Items[0].PlannedTime.Should().Be(new TimeOnly(8, 0));

        // back to private: the post no longer shows it
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/itineraries/{it.Id}", owner, new UpdateItineraryRequest(it.Title, it.StartDate, false))
            .ReadAsync<ItineraryDto>();
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{post.Id}", other).ReadAsync<PostDto>()).Itinerary.Should().BeNull();
    }

    [Fact]
    public async Task Lodging_suggestions_rank_nearby_places_to_stay_from_community_data()
    {
        var user = await factory.SignUpAsync(_http, "luu.tru@example.com");
        // A quiet spot so no other test's places are nearby. Stops: a beach and a homestay the user already booked.
        var beach = await factory.AddPlaceAsync("Bãi Biển Lưu Trú", 10.450, 107.150);
        var booked = await factory.AddPlaceAsync("Homestay Đã Đặt", 10.449, 107.149, categoryCode: "lodging");
        var good = await factory.AddPlaceAsync("Khách Sạn Được Khen", 10.460, 107.150, categoryCode: "lodging");
        var pricey = await factory.AddPlaceAsync("Resort Giá Cao", 10.455, 107.155, categoryCode: "lodging");
        var next = await factory.AddPlaceAsync("Nhà Nghỉ Sát Bên", 10.4502, 107.1502, categoryCode: "lodging");
        await factory.AddPlaceAsync("Quán Cà Phê Gần Biển", 10.4501, 107.1501, categoryCode: "cafe");
        await factory.AddPlaceAsync("Nhà Nghỉ Chờ Duyệt", 10.4503, 107.1503, PlaceStatus.Pending, categoryCode: "lodging");
        await factory.AddPlaceAsync("Khách Sạn Quá Xa", 10.650, 107.150, categoryCode: "lodging");

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            async Task Rate(Guid id, int count, double average) =>
                await db.Places.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.RatingCount, count).SetProperty(p => p.RatingAverage, average));
            await Rate(good, 40, 4.8);
            await Rate(pricey, 30, 3.8);
            await Rate(next, 30, 2.0);
            foreach (var (place, price) in new[] { (good, 800_000L), (pricey, 2_500_000L) })
                for (var i = 0; i < 5; i++)
                    db.PriceReports.Add(new PriceReport
                    {
                        PlaceId = place, UserId = user.Id, ItemType = PriceItemType.Room, ItemName = "Phòng đôi", Price = price + i * 10_000,
                        PaidAt = today.AddDays(-10 - i), Status = PriceReportStatus.Approved,
                    });
            await db.SaveChangesAsync();
        }
        await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", user,
            new CreatePostRequest("Phòng sạch, chủ dễ thương", [good], null, Visibility.Public)).ReadAsync<PostDto>();
        await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", user,
            new CreatePostRequest("Ghi chú riêng", [good], null, Visibility.Private)).ReadAsync<PostDto>();

        var it = await _http.SendAsync(HttpMethod.Post, "/api/v1/itineraries", user,
            new CreateItineraryRequest("Biển 2 ngày", today.AddDays(3), 2, null, false)).ReadAsync<ItineraryDto>();
        foreach (var p in new[] { beach, booked })
            await _http.SendAsync(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/days/{it.Days[0].Id}/items", user, new AddItemRequest(p, null, 60, null))
                .ReadAsync<ItineraryDto>();

        var all = await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}/lodging", user).ReadAsync<ItineraryLodgingDto>();
        all.Days.Should().HaveCount(2);
        all.Days[0].Places.Select(p => p.PlaceId).Should().Equal([good, pricey, next],
            "well rated first; not the cafe, the pending one, the far one or the homestay already in the trip");
        var first = all.Days[0].Places[0];
        first.Name.Should().Be("Khách Sạn Được Khen");
        first.RoomPrice.Should().Be(820_000, "median of the approved room reports");
        first.PostCount.Should().Be(1, "only public posts count");
        first.RatingCount.Should().Be(40);
        first.Rating.Should().BeInRange(4.3, 4.8);
        first.DistanceKm.Should().BeApproximately(1.2, 0.1);
        all.Days[0].HasStops.Should().BeTrue();
        all.Days[1].HasStops.Should().BeFalse();
        all.Days[1].Places.Should().BeEmpty("a day without stops has no centre");

        var cheap = await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}/lodging?maxPrice=1000000", user).ReadAsync<ItineraryLodgingDto>();
        cheap.MaxPrice.Should().Be(1_000_000);
        cheap.Days[0].Places.Select(p => p.PlaceId).Should().Equal([good, next], "the resort's rooms cost more; no price yet still shows");
        cheap.Days[0].Places[1].RoomPrice.Should().BeNull();

        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}/lodging?maxPrice=-1", user)).ShouldBeStatus(400);
        var other = await factory.SignUpAsync(_http, "khach.luutru@example.com");
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}/lodging", other)).ShouldBeStatus(404);
    }
}
