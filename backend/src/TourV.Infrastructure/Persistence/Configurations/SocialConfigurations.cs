using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TourV.Domain.Places;
using TourV.Domain.Social;
using TourV.Domain.Users;

namespace TourV.Infrastructure.Persistence.Configurations;

public sealed class UserInterestConfiguration : IEntityTypeConfiguration<UserInterest>
{
    public void Configure(EntityTypeBuilder<UserInterest> b)
    {
        b.ToTable("UserInterests");
        b.HasKey(x => new { x.UserId, x.TagId });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Tag>().WithMany().HasForeignKey(x => x.TagId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class UserPrivacySettingsConfiguration : IEntityTypeConfiguration<UserPrivacySettings>
{
    public void Configure(EntityTypeBuilder<UserPrivacySettings> b)
    {
        b.ToTable("UserPrivacySettings");
        b.HasKey(x => x.UserId);
        b.Property(x => x.DefaultPostVisibility).HasConversion<byte>();
        b.Property(x => x.DefaultCheckInVisibility).HasConversion<byte>();
        b.Property(x => x.FootprintVisibility).HasConversion<byte>();
        b.HasOne<User>().WithOne().HasForeignKey<UserPrivacySettings>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class DeviceTokenConfiguration : IEntityTypeConfiguration<DeviceToken>
{
    public void Configure(EntityTypeBuilder<DeviceToken> b)
    {
        b.ToTable("DeviceTokens");
        b.Property(x => x.Token).HasMaxLength(512).IsRequired();
        b.Property(x => x.Platform).HasMaxLength(20);
        b.HasIndex(x => x.Token).IsUnique();
        b.HasIndex(x => x.UserId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PostConfiguration : IEntityTypeConfiguration<Post>
{
    public void Configure(EntityTypeBuilder<Post> b)
    {
        b.ToTable("Posts");
        b.Property(x => x.Content).HasMaxLength(Post.ContentMaxLength).IsRequired();
        b.Property(x => x.Visibility).HasConversion<byte>();
        b.Property(x => x.VideoUrl).HasMaxLength(500);
        b.Property(x => x.WeatherIcon).HasMaxLength(8);
        b.Property(x => x.WeatherDescription).HasMaxLength(Post.WeatherDescriptionMaxLength);
        b.HasOne<TourV.Domain.Trips.Itinerary>().WithMany().HasForeignKey(x => x.ItineraryId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => new { x.AuthorId, x.CreatedAt });
        b.HasIndex(x => new { x.Visibility, x.CreatedAt });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(x => x.Places).WithOne().HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Images).WithOne().HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(x => x.Hashtags).WithOne().HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class PostPlaceConfiguration : IEntityTypeConfiguration<PostPlace>
{
    public void Configure(EntityTypeBuilder<PostPlace> b)
    {
        b.ToTable("PostPlaces");
        b.HasKey(x => new { x.PostId, x.PlaceId });
        b.HasIndex(x => x.PlaceId);
        b.HasOne<Place>().WithMany().HasForeignKey(x => x.PlaceId).OnDelete(DeleteBehavior.Restrict);
    }
}

public sealed class PostImageConfiguration : IEntityTypeConfiguration<PostImage>
{
    public void Configure(EntityTypeBuilder<PostImage> b)
    {
        b.ToTable("PostImages");
        b.Property(x => x.Url).HasMaxLength(1000).IsRequired();
        b.HasIndex(x => new { x.PostId, x.Order });
    }
}

public sealed class HashtagConfiguration : IEntityTypeConfiguration<Hashtag>
{
    public void Configure(EntityTypeBuilder<Hashtag> b)
    {
        b.ToTable("Hashtags");
        b.Property(x => x.Tag).HasMaxLength(HashtagParser.MaxLength * 2).IsRequired();
        b.Property(x => x.Display).HasMaxLength(HashtagParser.MaxLength * 2).IsRequired();
        b.HasIndex(x => x.Tag).IsUnique();
    }
}

public sealed class PostHashtagConfiguration : IEntityTypeConfiguration<PostHashtag>
{
    public void Configure(EntityTypeBuilder<PostHashtag> b)
    {
        b.ToTable("PostHashtags");
        b.HasKey(x => new { x.PostId, x.HashtagId });
        b.HasIndex(x => x.HashtagId);
        b.HasOne(x => x.Hashtag).WithMany().HasForeignKey(x => x.HashtagId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class LikeConfiguration : IEntityTypeConfiguration<Like>
{
    public void Configure(EntityTypeBuilder<Like> b)
    {
        b.ToTable("Likes");
        b.HasKey(x => new { x.UserId, x.PostId });
        b.HasIndex(x => x.PostId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Post>().WithMany().HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class SavedPostConfiguration : IEntityTypeConfiguration<SavedPost>
{
    public void Configure(EntityTypeBuilder<SavedPost> b)
    {
        b.ToTable("SavedPosts");
        b.HasKey(x => new { x.UserId, x.PostId });
        b.HasIndex(x => new { x.UserId, x.CreatedAt });
        b.HasIndex(x => x.PostId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Post>().WithMany().HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class CommentConfiguration : IEntityTypeConfiguration<Comment>
{
    public void Configure(EntityTypeBuilder<Comment> b)
    {
        b.ToTable("Comments");
        b.Property(x => x.Content).HasMaxLength(Comment.ContentMaxLength).IsRequired();
        b.HasIndex(x => new { x.PostId, x.ParentId, x.CreatedAt });
        b.HasOne<Post>().WithMany().HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne<Comment>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class ShareConfiguration : IEntityTypeConfiguration<Share>
{
    public void Configure(EntityTypeBuilder<Share> b)
    {
        b.ToTable("Shares");
        b.Property(x => x.Content).HasMaxLength(Share.ContentMaxLength);
        b.Property(x => x.Visibility).HasConversion<byte>();
        b.HasIndex(x => new { x.UserId, x.CreatedAt });
        b.HasIndex(x => x.PostId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Post>().WithMany().HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class FollowConfiguration : IEntityTypeConfiguration<Follow>
{
    public void Configure(EntityTypeBuilder<Follow> b)
    {
        b.ToTable("Follows", t => t.HasCheckConstraint("CK_Follows_NotSelf", "[FollowerId] <> [FolloweeId]"));
        b.HasKey(x => new { x.FollowerId, x.FolloweeId });
        b.HasIndex(x => x.FolloweeId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.FollowerId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.FolloweeId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class FriendshipConfiguration : IEntityTypeConfiguration<Friendship>
{
    public void Configure(EntityTypeBuilder<Friendship> b)
    {
        b.ToTable("Friendships", t => t.HasCheckConstraint("CK_Friendships_NotSelf", "[RequesterId] <> [AddresseeId]"));
        b.HasKey(x => new { x.RequesterId, x.AddresseeId });
        b.HasIndex(x => new { x.AddresseeId, x.Status });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.RequesterId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.AddresseeId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class UserBlockConfiguration : IEntityTypeConfiguration<UserBlock>
{
    public void Configure(EntityTypeBuilder<UserBlock> b)
    {
        b.ToTable("UserBlocks", t => t.HasCheckConstraint("CK_UserBlocks_NotSelf", "[BlockerId] <> [BlockedId]"));
        b.HasKey(x => new { x.BlockerId, x.BlockedId });
        b.HasIndex(x => x.BlockedId);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.BlockerId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<User>().WithMany().HasForeignKey(x => x.BlockedId).OnDelete(DeleteBehavior.NoAction);
    }
}

public sealed class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    public void Configure(EntityTypeBuilder<Report> b)
    {
        b.ToTable("Reports");
        b.Property(x => x.TargetType).HasConversion<byte>();
        b.Property(x => x.Reason).HasConversion<byte>();
        b.Property(x => x.Status).HasConversion<byte>();
        b.Property(x => x.Details).HasMaxLength(Report.DetailsMaxLength);
        b.Property(x => x.Resolution).HasMaxLength(500);
        b.HasIndex(x => new { x.Status, x.CreatedAt });
        b.HasIndex(x => new { x.TargetType, x.TargetId });
        b.HasIndex(x => new { x.ReporterId, x.TargetType, x.TargetId });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.ReporterId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.ToTable("Notifications");
        b.Property(x => x.Type).HasConversion<byte>();
        b.Property(x => x.Text).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.UserId, x.CreatedAt });
        b.HasIndex(x => new { x.UserId, x.IsRead });
        b.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
