using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Domain.Common;
using TourV.Domain.Journal;
using TourV.Domain.Places;
using TourV.Domain.Safety;
using TourV.Domain.Seasons;
using TourV.Domain.Social;
using TourV.Domain.Trips;
using TourV.Domain.Users;

namespace TourV.Infrastructure.Persistence;

public class AppDbContext : IdentityDbContext<User, Role, Guid>, IAppDbContext
{
    private readonly TimeProvider _clock;

    public AppDbContext(DbContextOptions<AppDbContext> options, TimeProvider clock) : base(options) => _clock = clock;

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<EmailOtp> EmailOtps => Set<EmailOtp>();
    public DbSet<AccountWarning> AccountWarnings => Set<AccountWarning>();
    public DbSet<Province> Provinces => Set<Province>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Place> Places => Set<Place>();
    public DbSet<PlaceImage> PlaceImages => Set<PlaceImage>();
    public DbSet<PlaceTag> PlaceTags => Set<PlaceTag>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<PlaceInfoReport> PlaceInfoReports => Set<PlaceInfoReport>();
    public DbSet<UserInterest> UserInterests => Set<UserInterest>();
    public DbSet<UserPrivacySettings> UserPrivacySettings => Set<UserPrivacySettings>();
    public DbSet<DeviceToken> DeviceTokens => Set<DeviceToken>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<PostPlace> PostPlaces => Set<PostPlace>();
    public DbSet<PostImage> PostImages => Set<PostImage>();
    public DbSet<Hashtag> Hashtags => Set<Hashtag>();
    public DbSet<PostHashtag> PostHashtags => Set<PostHashtag>();
    public DbSet<Like> Likes => Set<Like>();
    public DbSet<SavedPost> SavedPosts => Set<SavedPost>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<Share> Shares => Set<Share>();
    public DbSet<Follow> Follows => Set<Follow>();
    public DbSet<Friendship> Friendships => Set<Friendship>();
    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();
    public DbSet<Report> Reports => Set<Report>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Collection> Collections => Set<Collection>();
    public DbSet<CollectionPlace> CollectionPlaces => Set<CollectionPlace>();
    public DbSet<CheckIn> CheckIns => Set<CheckIn>();
    public DbSet<Itinerary> Itineraries => Set<Itinerary>();
    public DbSet<ItineraryDay> ItineraryDays => Set<ItineraryDay>();
    public DbSet<ItineraryItem> ItineraryItems => Set<ItineraryItem>();
    public DbSet<TripGroup> TripGroups => Set<TripGroup>();
    public DbSet<TripGroupMember> TripGroupMembers => Set<TripGroupMember>();
    public DbSet<GroupInvite> GroupInvites => Set<GroupInvite>();
    public DbSet<GroupMemberInvite> GroupMemberInvites => Set<GroupMemberInvite>();
    public DbSet<GroupExpense> GroupExpenses => Set<GroupExpense>();
    public DbSet<GroupExpenseShare> GroupExpenseShares => Set<GroupExpenseShare>();
    public DbSet<GroupPoll> GroupPolls => Set<GroupPoll>();
    public DbSet<GroupPollOption> GroupPollOptions => Set<GroupPollOption>();
    public DbSet<GroupPollVote> GroupPollVotes => Set<GroupPollVote>();
    public DbSet<GroupChecklistItem> GroupChecklistItems => Set<GroupChecklistItem>();
    public DbSet<GroupMessage> GroupMessages => Set<GroupMessage>();
    public DbSet<EmergencyContact> EmergencyContacts => Set<EmergencyContact>();
    public DbSet<SosEvent> SosEvents => Set<SosEvent>();
    public DbSet<SosLocation> SosLocations => Set<SosLocation>();
    public DbSet<SosAcknowledgement> SosAcknowledgements => Set<SosAcknowledgement>();
    public DbSet<SafetyTimer> SafetyTimers => Set<SafetyTimer>();
    public DbSet<Hotline> Hotlines => Set<Hotline>();
    public DbSet<HotlineReport> HotlineReports => Set<HotlineReport>();
    public DbSet<HotlineVersion> HotlineVersions => Set<HotlineVersion>();
    public DbSet<Season> Seasons => Set<Season>();
    public DbSet<SeasonPlace> SeasonPlaces => Set<SeasonPlace>();
    public DbSet<SeasonReport> SeasonReports => Set<SeasonReport>();
    public DbSet<SeasonSubscription> SeasonSubscriptions => Set<SeasonSubscription>();
    public DbSet<TourV.Domain.Ai.AiRequestLog> AiRequestLogs => Set<TourV.Domain.Ai.AiRequestLog>();
    public DbSet<TourV.Domain.Prices.PriceReport> PriceReports => Set<TourV.Domain.Prices.PriceReport>();

    /// <summary>
    /// All DateTime values are stored in UTC. SQL Server returns them with Kind = Unspecified, which would be
    /// serialised without "Z"; mark them as UTC on read so the API always returns ISO 8601 UTC.
    /// </summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    private sealed class UtcDateTimeConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
        v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : DateTime.SpecifyKind(v, DateTimeKind.Utc),
        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private sealed class NullableUtcDateTimeConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime?, DateTime?>(
        v => v == null ? v : v.Value.Kind == DateTimeKind.Local ? v.Value.ToUniversalTime() : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc),
        v => v == null ? v : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc));

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Shorter Identity table names (AspNetUsers -> Users, ...)
        builder.Entity<User>().ToTable("Users");
        builder.Entity<Role>().ToTable("Roles");
        builder.Entity<IdentityUserRole<Guid>>().ToTable("UserRoles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("UserClaims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("UserLogins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("UserTokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("RoleClaims");

        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Entity ids are Guid v7 created by the application. Without this, EF treats a new child added through a
        // navigation (e.g. place.Images.Add(...)) as an existing row because its key is already set.
        foreach (var type in builder.Model.GetEntityTypes().Where(t => typeof(Entity).IsAssignableFrom(t.ClrType)))
            builder.Entity(type.ClrType).Property(nameof(Entity.Id)).ValueGeneratedNever();

        // Soft-deleted places disappear from every query unless IgnoreQueryFilters() is used (admin).
        builder.Entity<Place>().HasQueryFilter(p => !p.IsDeleted);
        builder.Entity<Review>().HasQueryFilter(r => !r.Place.IsDeleted);
        builder.Entity<Post>().HasQueryFilter(p => !p.IsDeleted);
        builder.Entity<Comment>().HasQueryFilter(c => !c.IsDeleted);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampAuditFields();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampAuditFields();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>CreatedAt/UpdatedAt in UTC for every IAuditable row.</summary>
    private void StampAuditFields()
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        foreach (var entry in ChangeTracker.Entries<User>())
            if (entry.State is EntityState.Added or EntityState.Modified)
                entry.Entity.SearchName = TextNormalizer.ForSearch(entry.Entity.FullName);
        foreach (var entry in ChangeTracker.Entries<Place>())
            if (entry.State is EntityState.Added || entry.State == EntityState.Modified && entry.Property(p => p.Address).IsModified)
                entry.Entity.SearchAddress = string.IsNullOrWhiteSpace(entry.Entity.Address) ? null : TextNormalizer.ForSearch(entry.Entity.Address);
        foreach (var entry in ChangeTracker.Entries<IAuditable>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAt == default) entry.Entity.CreatedAt = now;
                entry.Entity.UpdatedAt = now;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
            }
        }
    }
}
