using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Identity;
using TourV.Domain.Users;
using FluentAssertions;
using TourV.Application.Auth;
using TourV.Application.Itineraries;
using TourV.Application.Safety;

namespace TourV.IntegrationTests;

[Collection(ApiCollection.Name)]
public class DaLatDemoTests(ApiFactory factory)
{
    [Fact]
    public async Task Four_demo_accounts_share_three_days_in_Da_Lat()
    {
        using var http = factory.CreateClient();
        var password = Environment.GetEnvironmentVariable("TOURV_DEMO_PASSWORD") ?? Guid.NewGuid().ToString("N");
        async Task<TestUser> Account(string alias, string name)
        {
            var u = await factory.SignUpAsync(http, alias + "@dalat.test", name, password);
            var res = await http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(u.Email, password));
            res.EnsureSuccessStatusCode();
            var auth = await res.Content.ReadFromJsonAsync<AuthResponse>();
            return u with { AccessToken = auth!.AccessToken };
        }
        var han = await Account("han", "Ngọc Hân");
        var truc = await Account("truc", "Thanh Trúc");
        var ha = await Account("ha", "Mẫn Hà");
        var qui = await Account("qui", "Ngọc Quí");
        await Account("guest", "Khách thử");
        var admin = await Account("admin", "Quản trị demo");
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var account = await users.FindByIdAsync(admin.Id.ToString());
            (await users.AddToRoleAsync(account!, Roles.Admin)).Succeeded.Should().BeTrue();
        }
        var members = new[] { han, truc, ha, qui };
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)).AddDays(3);
        var g = await http.SendAsync(HttpMethod.Post, "/api/v1/groups", han,
            new SaveGroupRequest("Đà Lạt 3 ngày 2 đêm · Demo", "Dữ liệu tổng hợp", 68, day, day.AddDays(2))).ReadAsync<GroupDetailDto>();
        var root = $"/api/v1/groups/{g.Id}";
        async Task Send(HttpMethod method, string path, TestUser actor, object? body = null)
        {
            (await http.SendAsync(method, path, actor, body)).EnsureSuccessStatusCode();
        }
        await Send(HttpMethod.Put, $"/api/v1/users/{truc.Id}/friend", han);
        await Send(HttpMethod.Put, $"/api/v1/users/{han.Id}/friend", truc);
        await Send(HttpMethod.Post, root + "/friend-invites", han, new InviteFriendRequest(truc.Id));
        var pending = await http.SendAsync(HttpMethod.Get, "/api/v1/groups/invites", truc).ReadAsync<List<GroupMemberInviteDto>>();
        await Send(HttpMethod.Post, $"/api/v1/groups/invites/{pending.Single().Id}/accept", truc);
        var code = await http.SendAsync(HttpMethod.Post, root + "/invites", han, new CreateInviteRequest(72)).ReadAsync<InviteDto>();
        foreach (var u in new[] { ha, qui }) await Send(HttpMethod.Post, "/api/v1/groups/join", u, new JoinGroupRequest(code.Code));
        (await http.SendAsync(HttpMethod.Get, root, qui).ReadAsync<GroupDetailDto>()).Members.Should().HaveCount(4);
        var stops = new[] {
            await factory.AddPlaceAsync("Hồ Xuân Hương · Demo", 11.941, 108.442, provinceId: 68),
            await factory.AddPlaceAsync("Ga Đà Lạt · Demo", 11.941, 108.455, provinceId: 68),
            await factory.AddPlaceAsync("Chợ Đà Lạt · Demo", 11.942, 108.437, provinceId: 68) };
        var it = await http.SendAsync(HttpMethod.Post, "/api/v1/itineraries", truc,
            new CreateItineraryRequest("Ba ngày ở Đà Lạt", day, 3, g.Id, false)).ReadAsync<ItineraryDto>();
        for (var i = 0; i < stops.Length; i++)
            await Send(HttpMethod.Post, $"/api/v1/itineraries/{it.Id}/days/{it.Days[i].Id}/items", members[i],
                new AddItemRequest(stops[i], new TimeOnly(8, 0), 60, null));
        var plan = await http.SendAsync(HttpMethod.Get, $"/api/v1/itineraries/{it.Id}", qui).ReadAsync<ItineraryDto>();
        plan.Days.SelectMany(d => d.Items).Select(i => i.Place.Id).Should().Equal(stops);
        var meet = new SaveMeetupRequest("Gặp bên hồ lúc 08:00", DateTime.SpecifyKind(day.ToDateTime(new TimeOnly(1, 0)), DateTimeKind.Utc), "Mang áo khoác", stops[0]);
        (await http.SendAsync(HttpMethod.Put, root + "/meetup", ha, meet)).ShouldBeStatus(403);
        await Send(HttpMethod.Put, root + "/meetup", han, meet);
        var poll = await http.SendAsync(HttpMethod.Post, root + "/polls", ha, new CreatePollRequest("Chiều ngày hai ghé đâu?", ["Ga Đà Lạt", "Chợ Đà Lạt"])).ReadAsync<GroupPollDto>();
        for (var i = 0; i < members.Length; i++)
            await Send(HttpMethod.Post, $"{root}/polls/{poll.Id}/vote", members[i], new VotePollRequest(poll.Options[i == 3 ? 1 : 0].Id));
        var votes = (await http.SendAsync(HttpMethod.Get, root + "/polls", truc).ReadAsync<List<GroupPollDto>>()).Single();
        votes.TotalVotes.Should().Be(4);
        votes.Options[0].Percent.Should().Be(75);
        foreach (var (who, text) in new[] { (han, "Hẹn cả nhóm bên hồ lúc tám giờ."), (ha, "Mình chuẩn bị nước uống."), (qui, "Mình sẽ đến sớm đón các bạn.") })
            await Send(HttpMethod.Post, root + "/messages", who, new PostGroupMessageRequest(text));
        (await http.SendAsync(HttpMethod.Get, root + "/messages", truc).ReadAsync<GroupMessagesDto>()).Items.Should().HaveCount(3);
        var tasks = await http.SendAsync(HttpMethod.Post, root + "/checklist", han, new SaveChecklistItemRequest("Chuẩn bị nước uống")).ReadAsync<GroupChecklistDto>();
        var item = tasks.Items.Single().Id;
        await Send(HttpMethod.Put, $"{root}/checklist/{item}/assignee", ha, new AssignChecklistItemRequest(ha.Id));
        await Send(HttpMethod.Put, $"{root}/checklist/{item}/done", ha, new SetChecklistDoneRequest(true));
        await Send(HttpMethod.Post, root + "/checklist", qui, new SaveChecklistItemRequest("Mang áo khoác"));
        (await http.SendAsync(HttpMethod.Get, root + "/checklist", truc).ReadAsync<GroupChecklistDto>()).DoneCount.Should().Be(1);
        await Send(HttpMethod.Post, root + "/expenses", truc, new SaveGroupExpenseRequest("Đặt cọc bữa tối nhóm", 480001, truc.Id, day.AddDays(-3), null, members.Select(m => m.Id).ToList()));
        var costs = await http.SendAsync(HttpMethod.Get, root + "/expenses", qui).ReadAsync<GroupExpensesDto>();
        costs.Total.Should().Be(480001);
        costs.Expenses.Single().Shares.Sum(s => s.Amount).Should().Be(costs.Total);
        (await (await http.SendAsync(HttpMethod.Get, "/api/v1/notifications", qui)).JsonAsync()).ToString().Should().Contain("groupMeetup");
        var sos = await http.SendAsync(HttpMethod.Post, "/api/v1/sos", han, new StartSosRequest(11.941, 108.442, 60, null, false, null)).ReadAsync<SosEventDto>();
        (await http.SendAsync(HttpMethod.Get, "/api/v1/sos/incoming", ha).ReadAsync<List<SosEventDto>>()).Should().Contain(e => e.Id == sos.Id);
        await Send(HttpMethod.Post, $"/api/v1/sos/{sos.Id}/ack", ha);
        await Send(HttpMethod.Post, $"/api/v1/sos/{sos.Id}/resolve", han);
    }
}
