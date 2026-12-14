using FluentAssertions;
using TourV.Application.Itineraries;

namespace TourV.IntegrationTests;

/// <summary>Group collaboration (decided 2026-12-13): meetup pin, discussion, polls, shared checklist. Members only, outsiders get 404.</summary>
[Collection(ApiCollection.Name)]
public class GroupCollaborationTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();

    private async Task<(TestUser Leader, TestUser Member, TestUser Outsider, Guid GroupId)> GroupAsync(string prefix)
    {
        var leader = await factory.SignUpAsync(_http, $"{prefix}-leader@tourv.test");
        var member = await factory.SignUpAsync(_http, $"{prefix}-member@tourv.test");
        var outsider = await factory.SignUpAsync(_http, $"{prefix}-outsider@tourv.test");
        var group = await _http.SendAsync(HttpMethod.Post, "/api/v1/groups", leader, new SaveGroupRequest("Nhóm cộng tác", null, null, null, null))
            .ReadAsync<GroupDetailDto>();
        var invite = await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{group.Id}/invites", leader, new CreateInviteRequest(24))
            .ReadAsync<InviteDto>();
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/groups/join", member, new JoinGroupRequest(invite.Code))).EnsureSuccessStatusCode();
        return (leader, member, outsider, group.Id);
    }

    [Fact]
    public async Task Leader_pins_a_meetup_that_members_see_in_the_group()
    {
        var (leader, member, outsider, groupId) = await GroupAsync("meetup");
        var place = await factory.AddPlaceAsync("Cổng Chợ Hẹn Gặp", 21.3860, 103.0170, provinceId: 11);
        var url = $"/api/v1/groups/{groupId}/meetup";
        var at = DateTime.UtcNow.AddHours(3);

        (await _http.SendAsync(HttpMethod.Put, url, member, new SaveMeetupRequest("Cổng chợ", at, null, place))).ShouldBeStatus(403);
        (await _http.SendAsync(HttpMethod.Put, url, outsider, new SaveMeetupRequest("Cổng chợ", at, null, place))).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Put, url, leader, new SaveMeetupRequest("", at, null, place))).ShouldBeStatus(400);

        var pin = await _http.SendAsync(HttpMethod.Put, url, leader, new SaveMeetupRequest("Cổng chợ", at, "Mang nước", place))
            .ReadAsync<GroupMeetupDto>();
        pin.PlaceName.Should().Be("Cổng Chợ Hẹn Gặp");
        pin.Latitude.Should().BeApproximately(21.3860, 1e-6);
        pin.Longitude.Should().BeApproximately(103.0170, 1e-6);

        var seen = await _http.SendAsync(HttpMethod.Get, $"/api/v1/groups/{groupId}", member).ReadAsync<GroupDetailDto>();
        seen.Meetup!.Title.Should().Be("Cổng chợ");
        seen.Meetup.Note.Should().Be("Mang nước");
        (await (await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", member)).JsonAsync()).ToString().Should().Contain("groupMeetup");

        (await _http.SendAsync(HttpMethod.Delete, url, member)).ShouldBeStatus(403);
        (await _http.SendAsync(HttpMethod.Delete, url, leader)).ShouldBeStatus(204);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/groups/{groupId}", member).ReadAsync<GroupDetailDto>()).Meetup.Should().BeNull();
    }

    [Fact]
    public async Task Members_vote_change_their_vote_until_the_poll_is_closed()
    {
        var (leader, member, outsider, groupId) = await GroupAsync("poll");
        var url = $"/api/v1/groups/{groupId}/polls";

        (await _http.SendAsync(HttpMethod.Post, url, member, new CreatePollRequest("Ăn gì?", ["Phở"]))).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, url, outsider, new CreatePollRequest("Ăn gì?", ["Phở", "Bún"]))).ShouldBeStatus(404);

        var poll = await _http.SendAsync(HttpMethod.Post, url, member, new CreatePollRequest("Ăn gì?", ["Phở", "Bún chả", "Cơm tấm"]))
            .ReadAsync<GroupPollDto>();
        poll.Options.Should().HaveCount(3);
        var (pho, bun) = (poll.Options[0].Id, poll.Options[1].Id);

        await _http.SendAsync(HttpMethod.Post, $"{url}/{poll.Id}/vote", leader, new VotePollRequest(pho)).ReadAsync<GroupPollDto>();
        var voted = await _http.SendAsync(HttpMethod.Post, $"{url}/{poll.Id}/vote", member, new VotePollRequest(pho)).ReadAsync<GroupPollDto>();
        voted.TotalVotes.Should().Be(2);
        voted.Options[0].Percent.Should().Be(100);

        var changed = await _http.SendAsync(HttpMethod.Post, $"{url}/{poll.Id}/vote", member, new VotePollRequest(bun)).ReadAsync<GroupPollDto>();
        changed.TotalVotes.Should().Be(2, "a changed vote replaces the old one");
        changed.MyOptionId.Should().Be(bun);
        changed.Options.Select(o => o.Percent).Should().Equal(50, 50, 0);
        (await _http.SendAsync(HttpMethod.Post, $"{url}/{poll.Id}/vote", outsider, new VotePollRequest(bun))).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Post, $"{url}/{poll.Id}/vote", member, new VotePollRequest(Guid.NewGuid()))).ShouldBeStatus(400);

        // The leader closes a poll someone else created; then nobody can vote.
        var closed = await _http.SendAsync(HttpMethod.Post, $"{url}/{poll.Id}/close", leader, null).ReadAsync<GroupPollDto>();
        closed.IsClosed.Should().BeTrue();
        (await _http.SendAsync(HttpMethod.Post, $"{url}/{poll.Id}/vote", member, new VotePollRequest(pho))).ShouldBeStatus(400);

        var leaderPoll = await _http.SendAsync(HttpMethod.Post, url, leader, new CreatePollRequest("Mấy giờ đi?", ["6:00", "7:00"]))
            .ReadAsync<GroupPollDto>();
        (await _http.SendAsync(HttpMethod.Post, $"{url}/{leaderPoll.Id}/close", member, null)).ShouldBeStatus(403);
        (await _http.SendAsync(HttpMethod.Delete, $"{url}/{leaderPoll.Id}", member)).ShouldBeStatus(403);

        var list = await _http.SendAsync(HttpMethod.Get, url, member).ReadAsync<List<GroupPollDto>>();
        list.Select(p => p.Id).Should().Equal(leaderPoll.Id, poll.Id); // open polls first
        (await (await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", leader)).JsonAsync()).ToString().Should().Contain("groupPoll");

        (await _http.SendAsync(HttpMethod.Delete, $"{url}/{leaderPoll.Id}", leader)).ShouldBeStatus(204);
        (await _http.SendAsync(HttpMethod.Get, url, outsider)).ShouldBeStatus(404);
    }

    [Fact]
    public async Task Checklist_take_tick_edit_and_delete_rights()
    {
        var (leader, member, outsider, groupId) = await GroupAsync("check");
        var url = $"/api/v1/groups/{groupId}/checklist";

        (await _http.SendAsync(HttpMethod.Get, url, outsider)).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Post, url, member, new SaveChecklistItemRequest(""))).ShouldBeStatus(400);

        var list = await _http.SendAsync(HttpMethod.Post, url, leader, new SaveChecklistItemRequest("Mang lều")).ReadAsync<GroupChecklistDto>();
        var tent = list.Items.Single().Id;

        // A member takes a free item, cannot take it from someone else, can give it back.
        var taken = await _http.SendAsync(HttpMethod.Put, $"{url}/{tent}/assignee", member, new AssignChecklistItemRequest(member.Id))
            .ReadAsync<GroupChecklistDto>();
        taken.Items.Single().Assignee!.Id.Should().Be(member.Id);
        (await _http.SendAsync(HttpMethod.Put, $"{url}/{tent}/assignee", member, new AssignChecklistItemRequest(leader.Id))).ShouldBeStatus(403);
        (await _http.SendAsync(HttpMethod.Put, $"{url}/{tent}/assignee", leader, new AssignChecklistItemRequest(outsider.Id))).ShouldBeStatus(400);

        // Any member ticks done; only the creator or the leader edits and deletes.
        var done = await _http.SendAsync(HttpMethod.Put, $"{url}/{tent}/done", member, new SetChecklistDoneRequest(true)).ReadAsync<GroupChecklistDto>();
        done.DoneCount.Should().Be(1);
        (await _http.SendAsync(HttpMethod.Put, $"{url}/{tent}", member, new SaveChecklistItemRequest("Mang 2 lều"))).ShouldBeStatus(403);
        (await _http.SendAsync(HttpMethod.Delete, $"{url}/{tent}", member)).ShouldBeStatus(403);

        var mine = await _http.SendAsync(HttpMethod.Post, url, member, new SaveChecklistItemRequest("Đặt xe")).ReadAsync<GroupChecklistDto>();
        var car = mine.Items.Single(i => i.Title == "Đặt xe");
        car.CanEdit.Should().BeTrue();
        mine.Items.First().Id.Should().Be(car.Id, "items not done come first");
        (await _http.SendAsync(HttpMethod.Put, $"{url}/{car.Id}", member, new SaveChecklistItemRequest("Đặt xe 16 chỗ"))).ShouldBeStatus(200);
        (await _http.SendAsync(HttpMethod.Delete, $"{url}/{car.Id}", leader)).ShouldBeStatus(200);

        // A member who leaves gives back their items.
        await _http.SendAsync(HttpMethod.Put, $"{url}/{tent}/assignee", leader, new AssignChecklistItemRequest(member.Id)).ReadAsync<GroupChecklistDto>();
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/groups/{groupId}/leave", member)).EnsureSuccessStatusCode();
        var after = await _http.SendAsync(HttpMethod.Get, url, leader).ReadAsync<GroupChecklistDto>();
        after.Items.Single().Assignee.Should().BeNull();
        (await _http.SendAsync(HttpMethod.Get, url, member)).ShouldBeStatus(404);
    }

    [Fact]
    public async Task Discussion_is_paged_the_leader_pins_and_the_author_or_leader_deletes()
    {
        var (leader, member, outsider, groupId) = await GroupAsync("talk");
        var url = $"/api/v1/groups/{groupId}/messages";

        (await _http.SendAsync(HttpMethod.Get, url, outsider)).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Post, url, outsider, new PostGroupMessageRequest("Chào"))).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Post, url, member, new PostGroupMessageRequest("  "))).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, url, member, new PostGroupMessageRequest(new string('a', 501)))).ShouldBeStatus(400);

        var ids = new List<Guid>();
        for (var i = 1; i <= 5; i++)
            ids.Add((await _http.SendAsync(HttpMethod.Post, url, i % 2 == 0 ? leader : member, new PostGroupMessageRequest($"Tin {i}"))
                .ReadAsync<GroupMessageDto>()).Id);

        var first = await _http.SendAsync(HttpMethod.Get, $"{url}?limit=3", member).ReadAsync<GroupMessagesDto>();
        first.Items.Select(m => m.Content).Should().Equal("Tin 5", "Tin 4", "Tin 3");
        first.NextCursor.Should().NotBeNull();
        var second = await _http.SendAsync(HttpMethod.Get, $"{url}?limit=3&cursor={first.NextCursor}", member).ReadAsync<GroupMessagesDto>();
        second.Items.Select(m => m.Content).Should().Equal("Tin 2", "Tin 1");
        second.NextCursor.Should().BeNull();

        // Only the leader pins; pinned notes come on the first page.
        (await _http.SendAsync(HttpMethod.Put, $"{url}/{ids[0]}/pin", member, new PinGroupMessageRequest(true))).ShouldBeStatus(403);
        (await _http.SendAsync(HttpMethod.Put, $"{url}/{ids[0]}/pin", leader, new PinGroupMessageRequest(true)).ReadAsync<GroupMessageDto>())
            .IsPinned.Should().BeTrue();
        var withPin = await _http.SendAsync(HttpMethod.Get, url, member).ReadAsync<GroupMessagesDto>();
        withPin.Pinned.Should().ContainSingle(m => m.Content == "Tin 1");
        withPin.IsLeader.Should().BeFalse();

        // The author or the leader deletes; another member cannot.
        (await _http.SendAsync(HttpMethod.Delete, $"{url}/{ids[1]}", member)).ShouldBeStatus(403);
        (await _http.SendAsync(HttpMethod.Delete, $"{url}/{ids[2]}", member)).ShouldBeStatus(204);
        (await _http.SendAsync(HttpMethod.Delete, $"{url}/{ids[0]}", leader)).ShouldBeStatus(204);
        var after = await _http.SendAsync(HttpMethod.Get, url, leader).ReadAsync<GroupMessagesDto>();
        after.Items.Select(m => m.Content).Should().Equal("Tin 5", "Tin 4", "Tin 2");
        after.Pinned.Should().BeEmpty();
        after.Items.Should().OnlyContain(m => m.CanDelete, "the leader can delete every message");
        (await _http.SendAsync(HttpMethod.Get, $"{url}?cursor=bad!", leader)).ShouldBeStatus(400);
    }
}
