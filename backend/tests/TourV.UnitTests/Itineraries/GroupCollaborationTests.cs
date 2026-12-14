using FluentAssertions;
using TourV.Application.Itineraries;
using TourV.Domain.Trips;
using TourV.UnitTests.Users;

namespace TourV.UnitTests.Itineraries;

/// <summary>Group collaboration (decided 2026-12-13): rights, poll options and percentages, message length, request validation.</summary>
public class GroupCollaborationTests
{
    private static readonly Guid Me = new("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid Other = new("00000000-0000-0000-0000-00000000000b");
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 3, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Only_the_creator_or_the_leader_manages_a_poll_or_a_checklist_item()
    {
        GroupCollaboration.CanManage(GroupRole.Member, Me, createdById: Me).Should().BeTrue();
        GroupCollaboration.CanManage(GroupRole.Member, Me, createdById: Other).Should().BeFalse();
        GroupCollaboration.CanManage(GroupRole.Leader, Me, createdById: Other).Should().BeTrue();
    }

    [Fact]
    public void A_member_takes_a_free_item_or_gives_back_their_own()
    {
        GroupCollaboration.CanAssign(GroupRole.Member, Me, currentAssignee: null, newAssignee: Me).Should().BeTrue("take a free item");
        GroupCollaboration.CanAssign(GroupRole.Member, Me, currentAssignee: Me, newAssignee: null).Should().BeTrue("give it back");
        GroupCollaboration.CanAssign(GroupRole.Member, Me, currentAssignee: Other, newAssignee: Me).Should().BeFalse("someone has it");
        GroupCollaboration.CanAssign(GroupRole.Member, Me, currentAssignee: Other, newAssignee: null).Should().BeFalse("not theirs to free");
        GroupCollaboration.CanAssign(GroupRole.Member, Me, currentAssignee: null, newAssignee: Other).Should().BeFalse("only the leader assigns others");
    }

    [Fact]
    public void The_leader_assigns_anyone()
    {
        GroupCollaboration.CanAssign(GroupRole.Leader, Me, currentAssignee: null, newAssignee: Other).Should().BeTrue();
        GroupCollaboration.CanAssign(GroupRole.Leader, Me, currentAssignee: Other, newAssignee: null).Should().BeTrue();
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(6, true)]
    [InlineData(7, false)]
    public void A_poll_has_2_to_6_options(int count, bool valid) =>
        GroupCollaboration.HasValidOptionCount(Enumerable.Range(1, count).Select(i => $"Lựa chọn {i}")).Should().Be(valid);

    [Fact]
    public void Blank_and_duplicate_options_do_not_count()
    {
        GroupCollaboration.CleanOptions(["  Đà Lạt ", "đà lạt", "", null, "Vũng Tàu"]).Should().Equal("Đà Lạt", "Vũng Tàu");
        GroupCollaboration.HasValidOptionCount(["Biển", "biển", "  "]).Should().BeFalse();
    }

    [Fact]
    public void Percentages_add_up_to_100()
    {
        GroupCollaboration.Percentages([1, 1, 1]).Should().Equal(34, 33, 33);
        GroupCollaboration.Percentages([3, 1]).Should().Equal(75, 25);
        GroupCollaboration.Percentages([0, 0]).Should().Equal(0, 0);
        GroupCollaboration.Percentages([2, 0, 5]).Sum().Should().Be(100);
    }

    [Fact]
    public void Poll_request_checks_question_and_option_count()
    {
        var v = new CreatePollRequestValidator();
        v.Validate(new CreatePollRequest("Đi đâu?", ["Biển", "Núi"])).IsValid.Should().BeTrue();
        v.Validate(new CreatePollRequest("", ["Biển", "Núi"])).IsValid.Should().BeFalse();
        v.Validate(new CreatePollRequest("Đi đâu?", ["Biển"])).IsValid.Should().BeFalse();
        v.Validate(new CreatePollRequest("Đi đâu?", ["1", "2", "3", "4", "5", "6", "7"])).IsValid.Should().BeFalse();
        v.Validate(new CreatePollRequest(new string('a', GroupPoll.QuestionMaxLength + 1), ["Biển", "Núi"])).IsValid.Should().BeFalse();
        v.Validate(new CreatePollRequest("Đi đâu?", ["Biển", new string('a', GroupPollOption.TextMaxLength + 1)])).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Checklist_title_is_required_and_short()
    {
        var v = new SaveChecklistItemRequestValidator();
        v.Validate(new SaveChecklistItemRequest("Mang lều")).IsValid.Should().BeTrue();
        v.Validate(new SaveChecklistItemRequest(" ")).IsValid.Should().BeFalse();
        v.Validate(new SaveChecklistItemRequest(new string('a', GroupChecklistItem.TitleMaxLength + 1))).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Meetup_needs_a_title_and_a_time_that_is_not_past()
    {
        var v = new SaveMeetupRequestValidator(new FixedClock(Now));
        var at = Now.UtcDateTime.AddHours(2);
        v.Validate(new SaveMeetupRequest("Cổng chợ Bến Thành", at, null, null)).IsValid.Should().BeTrue();
        v.Validate(new SaveMeetupRequest("", at, null, null)).IsValid.Should().BeFalse();
        v.Validate(new SaveMeetupRequest("Cổng chợ", Now.UtcDateTime.AddHours(-1), null, null)).IsValid.Should().BeFalse();
        v.Validate(new SaveMeetupRequest("Cổng chợ", Now.UtcDateTime.AddYears(2), null, null)).IsValid.Should().BeFalse();
        v.Validate(new SaveMeetupRequest("Cổng chợ", at, new string('a', GroupCollaboration.MeetupNoteMaxLength + 1), null)).IsValid
            .Should().BeFalse();
    }

    [Fact]
    public void Only_the_leader_pins_and_the_author_or_leader_deletes_a_message()
    {
        GroupCollaboration.CanPin(GroupRole.Leader).Should().BeTrue();
        GroupCollaboration.CanPin(GroupRole.Member).Should().BeFalse();
        GroupCollaboration.CanManage(GroupRole.Member, Me, createdById: Me).Should().BeTrue("the author deletes their message");
        GroupCollaboration.CanManage(GroupRole.Member, Me, createdById: Other).Should().BeFalse();
        GroupCollaboration.CanManage(GroupRole.Leader, Me, createdById: Other).Should().BeTrue();
    }

    [Theory]
    [InlineData("Mai 6h tập trung ở cổng", true)]
    [InlineData("   ", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_message_needs_some_text(string? content, bool valid) => GroupCollaboration.IsValidMessage(content).Should().Be(valid);

    [Fact]
    public void A_message_has_at_most_500_characters_after_trimming()
    {
        GroupCollaboration.IsValidMessage(new string('a', GroupMessage.ContentMaxLength)).Should().BeTrue();
        GroupCollaboration.IsValidMessage("  " + new string('a', GroupMessage.ContentMaxLength) + "  ").Should().BeTrue();
        GroupCollaboration.IsValidMessage(new string('a', GroupMessage.ContentMaxLength + 1)).Should().BeFalse();
        var v = new PostGroupMessageRequestValidator();
        v.Validate(new PostGroupMessageRequest("Ok")).IsValid.Should().BeTrue();
        v.Validate(new PostGroupMessageRequest(new string('a', 501))).IsValid.Should().BeFalse();
    }
}
