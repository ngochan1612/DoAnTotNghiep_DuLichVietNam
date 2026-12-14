using FluentAssertions;
using TourV.Application.Common;
using TourV.Domain.Social;

namespace TourV.UnitTests.Social;

/// <summary>XH03: six reactions; a post shows its most given ones next to the total.</summary>
public class ReactionTests
{
    [Fact]
    public void A_post_shows_its_three_most_given_reactions()
    {
        var top = Reactions.Top([(Reaction.Like, 4), (Reaction.Sad, 1), (Reaction.Love, 6), (Reaction.Surprised, 2)]);
        top.Should().Equal(Reaction.Love, Reaction.Like, Reaction.Surprised);
    }

    [Fact]
    public void Ties_follow_the_order_of_the_reaction_bar()
    {
        Reactions.Top([(Reaction.Angry, 2), (Reaction.Curious, 2), (Reaction.Like, 2)])
            .Should().Equal(Reaction.Like, Reaction.Curious, Reaction.Angry);
    }

    [Fact]
    public void Reactions_nobody_gave_and_unknown_values_are_left_out()
    {
        Reactions.Top([(Reaction.Love, 0), ((Reaction)42, 9), (Reaction.Sad, 1)]).Should().Equal(Reaction.Sad);
        Reactions.Top([]).Should().BeEmpty();
    }

    [Fact]
    public void A_like_keeps_its_old_notification_and_other_reactions_name_the_emoji()
    {
        Messages.NotifyReaction("An", Reaction.Like).Should().Be("An đã thích bài viết của bạn.");
        Messages.NotifyReaction("An", Reaction.Love).Should().Be("An đã bày tỏ cảm xúc ❤️ Yêu thích về bài viết của bạn.");
        Enum.GetValues<Reaction>().Select(Messages.ReactionLabel).Should().OnlyHaveUniqueItems();
    }
}
