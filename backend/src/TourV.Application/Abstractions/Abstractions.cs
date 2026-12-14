using Microsoft.EntityFrameworkCore;
using TourV.Domain.Journal;
using TourV.Domain.Places;
using TourV.Domain.Safety;
using TourV.Domain.Seasons;
using TourV.Domain.Social;
using TourV.Domain.Trips;
using TourV.Domain.Users;

namespace TourV.Application.Abstractions;

/// <summary>The parts of the EF Core context that Application services use.</summary>
public interface IAppDbContext
{
    DbSet<User> Users { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<EmailOtp> EmailOtps { get; }
    DbSet<AccountWarning> AccountWarnings { get; }
    DbSet<Province> Provinces { get; }
    DbSet<Category> Categories { get; }
    DbSet<Tag> Tags { get; }
    DbSet<Place> Places { get; }
    DbSet<PlaceImage> PlaceImages { get; }
    DbSet<PlaceTag> PlaceTags { get; }
    DbSet<Review> Reviews { get; }
    DbSet<PlaceInfoReport> PlaceInfoReports { get; }
    public DbSet<UserInterest> UserInterests { get; }
    public DbSet<UserPrivacySettings> UserPrivacySettings { get; }
    public DbSet<DeviceToken> DeviceTokens { get; }
    public DbSet<Post> Posts { get; }
    public DbSet<PostPlace> PostPlaces { get; }
    public DbSet<PostImage> PostImages { get; }
    public DbSet<Hashtag> Hashtags { get; }
    public DbSet<PostHashtag> PostHashtags { get; }
    public DbSet<Like> Likes { get; }
    public DbSet<SavedPost> SavedPosts { get; }
    public DbSet<Comment> Comments { get; }
    public DbSet<Share> Shares { get; }
    public DbSet<Follow> Follows { get; }
    public DbSet<Friendship> Friendships { get; }
    public DbSet<UserBlock> UserBlocks { get; }
    public DbSet<Report> Reports { get; }
    public DbSet<Notification> Notifications { get; }
    DbSet<Collection> Collections { get; }
    DbSet<CollectionPlace> CollectionPlaces { get; }
    DbSet<CheckIn> CheckIns { get; }
    DbSet<Itinerary> Itineraries { get; }
    DbSet<ItineraryDay> ItineraryDays { get; }
    DbSet<ItineraryItem> ItineraryItems { get; }
    DbSet<TripGroup> TripGroups { get; }
    DbSet<TripGroupMember> TripGroupMembers { get; }
    DbSet<GroupInvite> GroupInvites { get; }
    DbSet<GroupMemberInvite> GroupMemberInvites { get; }
    DbSet<GroupExpense> GroupExpenses { get; }
    DbSet<GroupExpenseShare> GroupExpenseShares { get; }
    DbSet<GroupPoll> GroupPolls { get; }
    DbSet<GroupPollOption> GroupPollOptions { get; }
    DbSet<GroupPollVote> GroupPollVotes { get; }
    DbSet<GroupChecklistItem> GroupChecklistItems { get; }
    DbSet<GroupMessage> GroupMessages { get; }
    DbSet<EmergencyContact> EmergencyContacts { get; }
    DbSet<SosEvent> SosEvents { get; }
    DbSet<SosLocation> SosLocations { get; }
    DbSet<SosAcknowledgement> SosAcknowledgements { get; }
    DbSet<SafetyTimer> SafetyTimers { get; }
    DbSet<Hotline> Hotlines { get; }
    DbSet<HotlineReport> HotlineReports { get; }
    DbSet<HotlineVersion> HotlineVersions { get; }
    DbSet<Season> Seasons { get; }
    DbSet<SeasonPlace> SeasonPlaces { get; }
    DbSet<SeasonReport> SeasonReports { get; }
    DbSet<SeasonSubscription> SeasonSubscriptions { get; }
    DbSet<TourV.Domain.Ai.AiRequestLog> AiRequestLogs { get; }
    DbSet<TourV.Domain.Prices.PriceReport> PriceReports { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public interface IJwtTokenService
{
    (string Token, DateTime ExpiresAt) CreateAccessToken(User user, IEnumerable<string> roles);
}

public interface IEmailSender
{
    Task SendAsync(string toEmail, string subject, string body, CancellationToken ct);
}

public sealed class JwtOptions
{
    public const string Section = "Jwt";

    public string Key { get; set; } = string.Empty;
    public string Issuer { get; set; } = "TourV";
    public string Audience { get; set; } = "TourV.Mobile";
    /// <summary>Short-lived access token (spec: "JWT hết hạn ngắn").</summary>
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 30;
}
