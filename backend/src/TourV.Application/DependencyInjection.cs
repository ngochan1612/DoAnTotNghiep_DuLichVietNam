using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using TourV.Application.Ai;
using TourV.Application.Auth;
using TourV.Application.Lookups;
using TourV.Application.Itineraries;
using TourV.Application.Journal;
using TourV.Application.Places;
using TourV.Application.Recommendations;
using TourV.Application.Safety;
using TourV.Application.Social;
using TourV.Application.Users;

namespace TourV.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, includeInternalTypes: true);
        services.AddMemoryCache();

        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ILookupService, LookupService>();

        services.AddScoped<IGlobalRatingProvider, GlobalRatingProvider>();
        services.AddScoped<IProvinceLocator, ProvinceLocator>();
        services.AddScoped<IPlaceService, PlaceService>();
        services.AddScoped<IReviewService, ReviewService>();
        services.AddScoped<IProposalService, ProposalService>();
        services.AddScoped<IWeatherService, WeatherService>();
        services.AddScoped<IPlaceAdminService, PlaceAdminService>();
        services.AddScoped<IPlaceCoverService, PlaceCoverService>();
        services.AddScoped<IPlaceInfoReportService, PlaceInfoReportService>();

        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<IPostService, PostService>();
        services.AddScoped<ICommentService, CommentService>();
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IFriendService, FriendService>();
        services.AddScoped<IBlockService, BlockService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddScoped<IContributionService, ContributionService>();
        services.AddScoped<IGroupExpenseService, GroupExpenseService>();
        services.AddScoped<IGroupCollaborationService, GroupCollaborationService>();
        services.AddScoped<ITripRecapService, TripRecapService>();

        services.AddScoped<IJournalService, JournalService>();
        services.AddScoped<IAccountDataEraser, JournalDataEraser>();

        services.AddScoped<ISafetyTimerService, SafetyTimerService>();
        services.AddScoped<SafetyTimerJobs>();
        services.AddScoped<IItineraryService, ItineraryService>();
        services.AddScoped<IItineraryWeatherService, ItineraryWeatherService>();
        services.AddScoped<IItineraryLodgingService, ItineraryLodgingService>();
        services.AddScoped<TourV.Application.Seasons.ISeasonService, TourV.Application.Seasons.SeasonService>();
        services.AddScoped<TourV.Application.Admin.ISeasonAdminService, TourV.Application.Admin.SeasonAdminService>();
        services.AddScoped<IGroupService, GroupService>();
        services.AddScoped<IAccountDataEraser, TripDataEraser>();

        services.AddScoped<IEmergencyContactService, EmergencyContactService>();
        services.AddScoped<IHotlineService, HotlineService>();
        services.AddScoped<ISosService, SosService>();
        services.AddScoped<IAccountDataEraser, SafetyDataEraser>();

        services.AddOptions<RecommendationWeights>().BindConfiguration(RecommendationWeights.Section);
        services.AddScoped<IRecommendationService, RecommendationService>();
        services.AddScoped<IItineraryDraftService, ItineraryDraftService>();
        services.AddScoped<IPostWritingService, PostWritingService>();
        services.AddScoped<ITravelChatService, TravelChatService>();

        services.AddScoped<IPlaceInsightsService, PlaceInsightsService>();

        // Admin site (QT01-QT05)
        services.AddScoped<TourV.Application.Admin.IAdminDashboardService, TourV.Application.Admin.AdminDashboardService>();
        services.AddScoped<TourV.Application.Admin.IUserAdminService, TourV.Application.Admin.UserAdminService>();
        services.AddScoped<TourV.Application.Admin.IModerationService, TourV.Application.Admin.ModerationService>();
        services.AddScoped<TourV.Application.Admin.IContentAdminService, TourV.Application.Admin.ContentAdminService>();
        services.AddScoped<TourV.Application.Admin.IHotlineAdminService, TourV.Application.Admin.HotlineAdminService>();
        services.AddScoped<IAccountDataEraser, PriceDataEraser>();
        return services;
    }
}
