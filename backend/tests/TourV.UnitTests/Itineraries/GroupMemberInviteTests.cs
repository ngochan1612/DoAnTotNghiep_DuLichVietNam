using FluentAssertions;
using TourV.Domain.Trips;

namespace TourV.UnitTests.Itineraries;

/// <summary>Chốt 06/12/2026: a friend invited to a group joins only after accepting, within 72 hours.</summary>
public class GroupMemberInviteTests
{
    private static readonly DateTime Now = new(2026, 12, 6, 1, 0, 0, DateTimeKind.Utc);

    private static GroupMemberInvite Sent()
    {
        var invite = new GroupMemberInvite { GroupId = Guid.NewGuid(), InviteeId = Guid.NewGuid() };
        invite.Renew(Guid.NewGuid(), Now);
        return invite;
    }

    [Fact]
    public void A_new_invite_is_open_for_72_hours()
    {
        var invite = Sent();
        invite.Status.Should().Be(GroupMemberInviteStatus.Pending);
        invite.ExpiresAt.Should().Be(Now.AddHours(GroupMemberInvite.ValidHours));
        GroupMemberInvite.ValidHours.Should().Be(72);
        invite.IsOpen(Now.AddHours(71)).Should().BeTrue();
        invite.IsOpen(Now.AddHours(72)).Should().BeFalse();
    }

    [Theory]
    [InlineData(true, GroupMemberInviteStatus.Accepted)]
    [InlineData(false, GroupMemberInviteStatus.Declined)]
    public void An_answered_invite_is_closed(bool accept, GroupMemberInviteStatus status)
    {
        var invite = Sent();
        invite.Respond(accept, Now.AddHours(1));
        invite.Status.Should().Be(status);
        invite.RespondedAt.Should().Be(Now.AddHours(1));
        invite.IsOpen(Now.AddHours(2)).Should().BeFalse();
    }

    [Fact]
    public void Inviting_again_renews_the_same_invite()
    {
        var invite = Sent();
        invite.Respond(accept: false, Now.AddHours(1));
        var leader = Guid.NewGuid();
        invite.Renew(leader, Now.AddDays(5));
        invite.IsOpen(Now.AddDays(5).AddHours(1)).Should().BeTrue();
        invite.InviterId.Should().Be(leader);
        invite.RespondedAt.Should().BeNull();
        invite.ExpiresAt.Should().Be(Now.AddDays(5).AddHours(72));
    }
}
