using System.Net;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TourV.Application.Common;
using TourV.Application.Itineraries;
using TourV.Application.Safety;
using TourV.Application.Social;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Safety;
using TourV.Domain.Social;
using TourV.Infrastructure.Persistence;

namespace TourV.IntegrationTests;

/// <summary>AT01 contacts, AT02 SOS (with the Hangfire jobs called directly), AT03 directory.</summary>
[Collection(ApiCollection.Name)]
public class SafetyTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();

    [Theory]
    [InlineData("/hubs/sos")]
    [InlineData("/hubs/notifications")]
    public async Task Realtime_hubs_refuse_anonymous_connections(string hub)
    {
        // Both hubs are [Authorize] and expose no method a client can call (no way to join someone else's SOS):
        // the server alone pushes SOS updates to the sender's emergency contacts and group members.
        var negotiate = await _http.PostAsync($"{hub}/negotiate?negotiateVersion=1", null);
        negotiate.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        typeof(TourV.Api.Hubs.SosHub).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
            .Should().BeEmpty("clients cannot invoke anything on the SOS hub");
    }

    [Fact]
    public async Task Hotline_directory_starts_with_112_and_syncs_by_version()
    {
        var dir = await _http.GetAsync("/api/v1/hotlines?provinceId=79").ReadAsync<HotlineDirectoryDto>();
        dir.Items.First().Number.Should().Be("112");
        dir.Items.Where(i => i.Type == HotlineType.National).Select(i => i.Number).Should().Equal("112");

        var same = await _http.GetAsync($"/api/v1/hotlines?provinceId=79&version={dir.Version}");
        same.StatusCode.Should().Be(HttpStatusCode.NotModified);

        // emergency facilities: nearest first, never listed in tourist search
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hospital = await db.Categories.FirstAsync(c => c.Code == "hospital");
            foreach (var (name, lat) in new[] { ("Bệnh viện Gần", 10.7730), ("Bệnh viện Xa", 10.8000) })
            {
                var p = new Place { Location = Geo.Point(lat, 106.6980), CategoryId = hospital.Id, ProvinceId = 79, Status = PlaceStatus.Approved,
                    Source = PlaceSource.Manual, Phone = "02838000000" };
                p.SetName(name);
                db.Places.Add(p);
            }
            await db.SaveChangesAsync();
        }
        var near = await _http.GetAsync("/api/v1/hotlines/facilities?lat=10.7725&lng=106.698").ReadAsync<List<FacilityDto>>();
        near.Take(2).Select(f => f.Name).Should().Equal("Bệnh viện Gần", "Bệnh viện Xa");
        near[0].Phone.Should().Be("02838000000");
        var search = await _http.GetAsync("/api/v1/places?q=benh%20vien%20gan").ReadAsync<PagedResult<TourV.Application.Places.PlaceSummaryDto>>();
        search.Items.Should().BeEmpty();
        (await _http.GetAsync("/api/v1/categories").ReadAsync<List<TourV.Application.Lookups.CategoryDto>>())
            .Should().NotContain(c => c.Code == "hospital");
    }

    [Fact]
    public async Task Sos_alerts_contacts_and_group_members_reminds_and_expires()
    {
        var victim = await factory.SignUpAsync(_http, "vy.sos@example.com", "Vy Nạn Nhân", phone: "+84 912 345 678");
        var friend = await factory.SignUpAsync(_http, "xuan.sos@example.com", "Xuân Bạn");
        var teammate = await factory.SignUpAsync(_http, "yen.sos@example.com", "Yến Đồng Đội");
        var stranger = await factory.SignUpAsync(_http, "z.sos@example.com");

        // AT01: one app user and one phone-only contact
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/me/emergency-contacts", victim,
            new AddEmergencyContactRequest(friend.Id, null, "Xuân", "Bạn thân"))).ShouldBeStatus(201);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/me/emergency-contacts", victim,
            new AddEmergencyContactRequest(null, "0901 234 567", "Mẹ", "Gia đình"))).ShouldBeStatus(201);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/me/emergency-contacts", victim,
            new AddEmergencyContactRequest(null, "abc", "Sai", null))).ShouldBeStatus(400);
        var contacts = await _http.SendAsync(HttpMethod.Get, "/api/v1/me/emergency-contacts", victim).ReadAsync<List<EmergencyContactDto>>();
        contacts.Should().HaveCount(2);
        contacts.Single(c => c.User == null).PhoneNumber.Should().Be("0901234567");

        // group member
        var group = await _http.SendAsync(HttpMethod.Post, "/api/v1/groups", victim, new SaveGroupRequest("Đi Tà Xùa", null, null, null, null))
            .ReadAsync<GroupDetailDto>();
        var invite = await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/invites", victim, new CreateInviteRequest(null))
            .ReadAsync<InviteDto>();
        await _http.SendAsync(HttpMethod.Post, "/api/v1/groups/join", teammate, new JoinGroupRequest(invite.Code)).ReadAsync<GroupDetailDto>();

        // AT02 start
        var sos = await _http.SendAsync(HttpMethod.Post, "/api/v1/sos", victim, new StartSosRequest(21.30, 104.40, 12, null, false, null))
            .ReadAsync<SosEventDto>();
        sos.Status.Should().Be(SosStatus.Active);
        sos.SenderPhone.Should().BeNull("the sender does not need their own number");
        sos.Message.Should().StartWith("[TourV SOS] Vy Nạn Nhân cần trợ giúp khẩn cấp").And.Contain("https://maps.google.com/?q=21.300000,104.400000");
        sos.NextUpdateSeconds.Should().Be(300, "battery is under 15%");
        sos.ExpiresAt.Should().BeCloseTo(sos.StartedAt.AddMinutes(60), TimeSpan.FromSeconds(1));

        // only one open SOS
        var again = await _http.SendAsync(HttpMethod.Post, "/api/v1/sos", victim, new StartSosRequest(21.30, 104.40, 12, null, false, null))
            .ReadAsync<SosEventDto>();
        again.Id.Should().Be(sos.Id);
        again.AlreadyActive.Should().BeTrue();

        // contacts and group members are alerted, strangers cannot see it
        foreach (var who in new[] { friend, teammate })
        {
            var incoming = await _http.SendAsync(HttpMethod.Get, "/api/v1/sos/incoming", who).ReadAsync<List<SosEventDto>>();
            incoming.Should().ContainSingle(e => e.Id == sos.Id);
            incoming.Single(e => e.Id == sos.Id).SenderPhone.Should().Be("0912345678", "people alerted can call the sender back");
            var notes = await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", who).ReadAsync<CursorPage<NotificationDto>>();
            notes.Items.Should().Contain(n => n.Type == TourV.Domain.Social.NotificationType.SosAlert);
        }
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/sos/{sos.Id}", stranger)).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/sos/incoming", stranger).ReadAsync<List<SosEventDto>>()).Should().BeEmpty();

        // location updates (GPS slow: last known position)
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/sos/{sos.Id}/locations", victim,
            new SosLocationRequest(21.31, 104.41, 11, DateTime.UtcNow.AddMinutes(-2), true)).ReadAsync<SosEventDto>();
        var locations = await _http.SendAsync(HttpMethod.Get, $"/api/v1/sos/{sos.Id}/locations", friend).ReadAsync<List<SosLocationDto>>();
        locations.Should().HaveCount(2);
        locations.Should().ContainSingle(l => l.IsLastKnown);
        locations.Should().BeInAscendingOrder(l => l.RecordedAt);

        // reminder after 3 minutes when nobody acknowledged (Hangfire job)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.SosEvents.Where(e => e.Id == sos.Id).ExecuteUpdateAsync(s => s.SetProperty(e => e.StartedAt, DateTime.UtcNow.AddMinutes(-4)));
            await scope.ServiceProvider.GetRequiredService<SosJobs>().RemindAsync(sos.Id, CancellationToken.None);
        }
        var victimNotes = await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", victim).ReadAsync<CursorPage<NotificationDto>>();
        victimNotes.Items.Should().Contain(n => n.Text.Contains("hãy gọi ngay 112"));

        // "Đã thấy"
        var acked = await _http.SendAsync(HttpMethod.Post, $"/api/v1/sos/{sos.Id}/ack", friend).ReadAsync<SosEventDto>();
        acked.Status.Should().Be(SosStatus.Acknowledged);
        acked.AcknowledgedBy.Single().FullName.Should().Be("Xuân Bạn");
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/sos/{sos.Id}/ack", stranger)).ShouldBeStatus(404);

        // ends by itself after 60 minutes (Hangfire job)
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.SosEvents.Where(e => e.Id == sos.Id).ExecuteUpdateAsync(s => s.SetProperty(e => e.ExpiresAt, DateTime.UtcNow.AddSeconds(-1)));
            await scope.ServiceProvider.GetRequiredService<SosJobs>().ExpireStaleAsync(CancellationToken.None);
        }
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/sos/{sos.Id}", victim).ReadAsync<SosEventDto>()).Status.Should().Be(SosStatus.Expired);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/sos/{sos.Id}", friend).ReadAsync<SosEventDto>()).SenderPhone
            .Should().BeNull("the number is only shared while the SOS is open");
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/sos/active", victim)).ShouldBeStatus(204);

        // a new SOS can start, "Tôi đã an toàn" resolves it
        var second = await _http.SendAsync(HttpMethod.Post, "/api/v1/sos", victim, new StartSosRequest(21.3, 104.4, 80, null, false, null))
            .ReadAsync<SosEventDto>();
        second.Id.Should().NotBe(sos.Id);
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/sos/{second.Id}/resolve", victim).ReadAsync<SosEventDto>())
            .Status.Should().Be(SosStatus.Resolved);
    }

    [Fact]
    public async Task Offline_sos_keeps_the_time_it_was_pressed()
    {
        var user = await factory.SignUpAsync(_http, "offline.sos@example.com", "Ẩn Mạng");
        var pressed = DateTime.UtcNow.AddMinutes(-10);
        var sos = await _http.SendAsync(HttpMethod.Post, "/api/v1/sos", user, new StartSosRequest(10.8, 106.7, 50, pressed, false, pressed))
            .ReadAsync<SosEventDto>();
        sos.StartedAt.Should().BeCloseTo(pressed, TimeSpan.FromSeconds(1));
        sos.ExpiresAt.Should().BeCloseTo(pressed.AddMinutes(60), TimeSpan.FromSeconds(1));

        // SOS Offline (chốt 05/12/2026): the positions saved without network arrive later with their own time.
        var saved = new[] { 2, 4, 6 }.Select(m => new SosLocationRequest(10.8 + m / 1000.0, 106.7, 49, pressed.AddMinutes(m), false)).ToList();
        var synced = await _http.SendAsync(HttpMethod.Post, $"/api/v1/sos/{sos.Id}/locations/sync", user,
            new SyncSosLocationsRequest([.. saved, new SosLocationRequest(10.9, 106.7, 49, DateTime.UtcNow.AddHours(1), false)]))
            .ReadAsync<SosEventDto>();
        synced.LastLocation!.Latitude.Should().BeApproximately(10.806, 1e-6, "the newest saved point, not the one in the future");
        // A retried request does not store the points twice.
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/sos/{sos.Id}/locations/sync", user, new SyncSosLocationsRequest(saved))
            .ReadAsync<SosEventDto>();
        var track = await _http.SendAsync(HttpMethod.Get, $"/api/v1/sos/{sos.Id}/locations", user).ReadAsync<List<SosLocationDto>>();
        track.Select(l => l.RecordedAt).Should().BeInAscendingOrder().And.HaveCount(4);
        // Points need their time; at most 120 per request.
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/sos/{sos.Id}/locations/sync", user,
            new SyncSosLocationsRequest([new SosLocationRequest(10.8, 106.7, 49, null, false)]))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/sos/{sos.Id}/locations/sync", user,
            new SyncSosLocationsRequest(Enumerable.Repeat(saved[0], 121).ToList()))).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        await _http.SendAsync(HttpMethod.Post, $"/api/v1/sos/{sos.Id}/cancel", user).ReadAsync<SosEventDto>();
        // Once the SOS is over, saved points are refused (the app then drops them).
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/sos/{sos.Id}/locations/sync", user, new SyncSosLocationsRequest(saved)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Facilities_of_a_province_download_for_offline_use_and_sync_by_version()
    {
        (await _http.GetAsync("/api/v1/ping")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var empty = await _http.GetAsync("/api/v1/hotlines/facilities/pack?provinceId=96").ReadAsync<FacilityPackDto>();
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var police = await db.Categories.FirstAsync(c => c.Code == "police");
            var p = new Place { Location = Geo.Point(9.18, 105.15), CategoryId = police.Id, ProvinceId = 96, Status = PlaceStatus.Approved,
                Source = PlaceSource.Manual, Phone = "02903000000" };
            p.SetName("Công an Thử Gói Offline");
            db.Places.Add(p);
            var pending = new Place { Location = Geo.Point(9.19, 105.15), CategoryId = police.Id, ProvinceId = 96, Status = PlaceStatus.Pending,
                Source = PlaceSource.User };
            pending.SetName("Công an Chưa Duyệt");
            db.Places.Add(pending);
            await db.SaveChangesAsync();
        }
        var pack = await _http.GetAsync($"/api/v1/hotlines/facilities/pack?provinceId=96&version={empty.Version}").ReadAsync<FacilityPackDto>();
        pack.Version.Should().NotBe(empty.Version, "a facility was added");
        var item = pack.Items.Should().ContainSingle(i => i.Name == "Công an Thử Gói Offline").Subject;
        (item.Latitude, item.Longitude, item.Phone).Should().Be((9.18, 105.15, "02903000000"));
        pack.Items.Should().NotContain(i => i.Name == "Công an Chưa Duyệt");
        (await _http.GetAsync($"/api/v1/hotlines/facilities/pack?provinceId=96&version={pack.Version}")).StatusCode
            .Should().Be(HttpStatusCode.NotModified);
    }
    [Fact]
    public async Task Safety_timer_reminds_then_alerts_contacts_and_check_in_tells_them_all_is_well()
    {
        var hiker = await factory.SignUpAsync(_http, "leo.nui@example.com", "Hùng Leo Núi");
        var mom = await factory.SignUpAsync(_http, "me.hung@example.com", "Mẹ Hùng");
        await _http.SendAsync(HttpMethod.Post, "/api/v1/me/emergency-contacts", hiker, new AddEmergencyContactRequest(mom.Id, null, "Mẹ", "Gia đình"));

        (await _http.SendAsync(HttpMethod.Post, "/api/v1/safety-timers", hiker, new StartSafetyTimerRequest("", 60, null, null))).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/safety-timers", hiker, new StartSafetyTimerRequest("Leo núi", 5, null, null))).ShouldBeStatus(400);
        var timer = await _http.SendAsync(HttpMethod.Post, "/api/v1/safety-timers", hiker,
            new StartSafetyTimerRequest("Leo núi Bà Đen một mình", 120, 11.38, 106.17)).ReadAsync<SafetyTimerDto>();
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/safety-timers", hiker, new StartSafetyTimerRequest("Lần hai", 60, null, null))).ShouldBeStatus(400);
        var extended = await _http.SendAsync(HttpMethod.Post, $"/api/v1/safety-timers/{timer.Id}/extend", hiker, new ExtendSafetyTimerRequest(30))
            .ReadAsync<SafetyTimerDto>();
        (extended.DueAt - timer.DueAt).TotalMinutes.Should().BeApproximately(30, 0.1);
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/safety-timers/active", hiker).ReadAsync<SafetyTimerDto>()).Id.Should().Be(timer.Id);

        async Task RunJobAfter(int minutesPastDue)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.SafetyTimers.Where(t => t.Id == timer.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(t => t.DueAt, DateTime.UtcNow.AddMinutes(-minutesPastDue)));
            await scope.ServiceProvider.GetRequiredService<SafetyTimerJobs>().ProcessAsync(CancellationToken.None);
        }
        Task<List<NotificationDto>> Notes(TestUser u) => _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", u)
            .ReadAsync<CursorPage<NotificationDto>>().ContinueWith(t => t.Result.Items.ToList());

        // time is up: only the hiker is reminded
        await RunJobAfter(1);
        (await Notes(hiker)).Should().Contain(n => n.Type == NotificationType.SafetyTimerReminder);
        (await Notes(mom)).Should().NotContain(n => n.Type == NotificationType.SafetyTimerOverdue);

        // 15 minutes later: the contacts are alerted, with the note and the starting position
        await RunJobAfter(16);
        var alert = (await Notes(mom)).Single(n => n.Type == NotificationType.SafetyTimerOverdue && n.TargetId == timer.Id);
        alert.Text.Should().Contain("Hùng Leo Núi").And.Contain("Leo núi Bà Đen một mình").And.Contain("maps.google.com/?q=11.38000,106.17000");
        await RunJobAfter(30);
        (await Notes(mom)).Count(n => n.Type == NotificationType.SafetyTimerOverdue).Should().Be(1, "alerted once");

        // Overdue timer must remain visible in /active so the user can still tap "Tôi đã an toàn", and block starting another timer.
        var overdueActive = await _http.SendAsync(HttpMethod.Get, "/api/v1/safety-timers/active", hiker).ReadAsync<SafetyTimerDto>();
        overdueActive.Id.Should().Be(timer.Id);
        overdueActive.Status.Should().Be(SafetyTimerStatus.Overdue);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/safety-timers", hiker, new StartSafetyTimerRequest("Lần hai", 60, null, null))).ShouldBeStatus(400);

        // "Tôi đã an toàn": the contacts are told
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/safety-timers/{timer.Id}/checkin", hiker).ReadAsync<SafetyTimerDto>())
            .Status.Should().Be(SafetyTimerStatus.CheckedIn);
        (await Notes(mom)).Should().Contain(n => n.Type == NotificationType.SafetyTimerSafe);
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/safety-timers/active", hiker)).ShouldBeStatus(204);
    }

    [Fact]
    public async Task Unswept_expired_sos_allows_starting_new_sos_and_normalizes_utc_timestamps()
    {
        var sender = await factory.SignUpAsync(_http, "expired.sos@example.com", "Hết Hạn", phone: "0909888777");
        var contact = await factory.SignUpAsync(_http, "expired.contact@example.com", "Người Nhận");
        await _http.SendAsync(HttpMethod.Post, "/api/v1/me/emergency-contacts", sender, new AddEmergencyContactRequest(contact.Id, null, "Bạn", null));

        var first = await _http.SendAsync(HttpMethod.Post, "/api/v1/sos", sender, new StartSosRequest(10.77, 106.70, 70, null, false, null))
            .ReadAsync<SosEventDto>();

        // Expire the SOS in DB without running Hangfire sweep job.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.SosEvents.Where(e => e.Id == first.Id).ExecuteUpdateAsync(s => s.SetProperty(e => e.ExpiresAt, DateTime.UtcNow.AddMinutes(-5)));
        }

        (await _http.SendAsync(HttpMethod.Get, "/api/v1/sos/active", sender)).ShouldBeStatus(204);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/sos/{first.Id}", contact).ReadAsync<SosEventDto>())
            .SenderPhone.Should().BeNull("expired SOS must stop exposing SenderPhone even before Hangfire sweeps");

        // Starting a new SOS with an explicit +07:00 offset StartedAt must create a brand-new SOS and keep StartedAt in UTC.
        var pressedUtc = DateTime.UtcNow.AddMinutes(-10);
        var pressedVn = new DateTimeOffset(pressedUtc).ToOffset(TimeSpan.FromHours(7)).ToString("yyyy-MM-ddTHH:mm:ss+07:00");
        var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sos")
        {
            Content = new StringContent(
                $$"""{"latitude":10.77,"longitude":106.70,"batteryPercent":65,"recordedAt":"{{pressedVn}}","isLastKnown":false,"startedAt":"{{pressedVn}}"}""",
                System.Text.Encoding.UTF8, "application/json"),
        };
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sender.AccessToken);
        var second = await _http.SendAsync(req).ReadAsync<SosEventDto>();
        second.Id.Should().NotBe(first.Id);
        second.AlreadyActive.Should().BeFalse();
        second.StartedAt.Should().BeCloseTo(pressedUtc, TimeSpan.FromSeconds(2));

        // Syncing an offline point without trailing 'Z' (Unspecified kind) must be treated as UTC, not shifted by server timezone.
        var pointUtc = pressedUtc.AddMinutes(3);
        var syncReq = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/sos/{second.Id}/locations/sync")
        {
            Content = new StringContent(
                $$"""{"locations":[{"latitude":10.78,"longitude":106.71,"batteryPercent":64,"recordedAt":"{{pointUtc:yyyy-MM-ddTHH:mm:ss}}","isLastKnown":false}]}""",
                System.Text.Encoding.UTF8, "application/json"),
        };
        syncReq.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", sender.AccessToken);
        var synced = await _http.SendAsync(syncReq).ReadAsync<SosEventDto>();
        synced.LastLocation!.Latitude.Should().BeApproximately(10.78, 1e-6);
        synced.LastLocation.RecordedAt.Should().BeCloseTo(pointUtc, TimeSpan.FromSeconds(2));
    }
}
