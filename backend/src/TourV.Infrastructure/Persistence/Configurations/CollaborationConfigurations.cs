using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TourV.Domain.Trips;
using TourV.Domain.Users;

namespace TourV.Infrastructure.Persistence.Configurations;

/// <summary>Group collaboration (decided 2026-12-13): polls and shared checklist. Deleting the group deletes them.</summary>
public sealed class GroupPollConfiguration : IEntityTypeConfiguration<GroupPoll>
{
    public void Configure(EntityTypeBuilder<GroupPoll> b)
    {
        b.ToTable("GroupPolls");
        b.Property(x => x.Question).HasMaxLength(GroupPoll.QuestionMaxLength).IsRequired();
        b.Ignore(x => x.IsClosed);
        b.HasIndex(x => new { x.GroupId, x.CreatedAt });
        b.HasOne<TripGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.NoAction);
        b.HasMany(x => x.Options).WithOne().HasForeignKey(x => x.PollId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Votes).WithOne().HasForeignKey(x => x.PollId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class GroupPollOptionConfiguration : IEntityTypeConfiguration<GroupPollOption>
{
    public void Configure(EntityTypeBuilder<GroupPollOption> b)
    {
        b.ToTable("GroupPollOptions");
        b.Property(x => x.Text).HasMaxLength(GroupPollOption.TextMaxLength).IsRequired();
        b.HasIndex(x => new { x.PollId, x.Order });
    }
}

public sealed class GroupPollVoteConfiguration : IEntityTypeConfiguration<GroupPollVote>
{
    public void Configure(EntityTypeBuilder<GroupPollVote> b)
    {
        b.ToTable("GroupPollVotes");
        b.HasKey(x => new { x.PollId, x.UserId });
        b.HasIndex(x => x.UserId);
        b.HasIndex(x => x.OptionId);
        b.HasOne<GroupPollOption>().WithMany().HasForeignKey(x => x.OptionId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class GroupChecklistItemConfiguration : IEntityTypeConfiguration<GroupChecklistItem>
{
    public void Configure(EntityTypeBuilder<GroupChecklistItem> b)
    {
        b.ToTable("GroupChecklistItems");
        b.Property(x => x.Title).HasMaxLength(GroupChecklistItem.TitleMaxLength).IsRequired();
        b.HasIndex(x => new { x.GroupId, x.IsDone });
        b.HasOne<TripGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.AssigneeUserId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class GroupMessageConfiguration : IEntityTypeConfiguration<GroupMessage>
{
    public void Configure(EntityTypeBuilder<GroupMessage> b)
    {
        b.ToTable("GroupMessages");
        b.Property(x => x.Content).HasMaxLength(GroupMessage.ContentMaxLength).IsRequired();
        b.HasIndex(x => new { x.GroupId, x.CreatedAt });
        b.HasIndex(x => new { x.GroupId, x.IsPinned });
        b.HasIndex(x => x.AuthorId);
        b.HasOne<TripGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.NoAction);
    }
}
