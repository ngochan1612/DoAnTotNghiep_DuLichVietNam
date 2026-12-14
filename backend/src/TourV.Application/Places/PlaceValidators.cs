using FluentValidation;
using TourV.Application.Common;
using TourV.Domain.Common;
using TourV.Domain.Places;

namespace TourV.Application.Places;

public static class PlaceLimits
{
    public const double MinRadiusKm = 0.5;
    public const double MaxRadiusKm = 200;
    public const int MaxPageSize = 50;
    public const int MaxMapMarkers = 1000;
    public const int MaxPendingProposalsPerUser = 10;
    public const double DuplicateDistanceMeters = 100;
}

internal sealed class PlaceSearchQueryValidator : AbstractValidator<PlaceSearchQuery>
{
    public PlaceSearchQueryValidator()
    {
        RuleFor(x => x.Q).MaximumLength(100).WithMessage(Messages.TextTooLong("Từ khóa", 100));
        RuleFor(x => x).Must(x => x.Lat.HasValue == x.Lng.HasValue).WithName("lat").WithMessage(Messages.CoordinatesPair);
        RuleFor(x => x).Must(x => x.Lat is null || Geo.IsValidCoordinate(x.Lat.Value, x.Lng ?? 0))
            .WithName("lat").WithMessage(Messages.CoordinatesInvalid);
        RuleFor(x => x.RadiusKm)
            .InclusiveBetween(PlaceLimits.MinRadiusKm, PlaceLimits.MaxRadiusKm)
            .When(x => x.RadiusKm.HasValue)
            .WithMessage(Messages.RadiusRange(PlaceLimits.MinRadiusKm, PlaceLimits.MaxRadiusKm));
        RuleFor(x => x.RadiusKm).Null().When(x => x.Lat is null).WithMessage(Messages.RadiusNeedsLocation);
        RuleFor(x => x.Sort).IsInEnum();
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.Size).InclusiveBetween(1, PlaceLimits.MaxPageSize).WithMessage(Messages.PageSizeRange(PlaceLimits.MaxPageSize));
    }
}

internal sealed class PlaceMapQueryValidator : AbstractValidator<PlaceMapQuery>
{
    public PlaceMapQueryValidator()
    {
        RuleFor(x => x).Must(x =>
                Geo.IsValidCoordinate(x.MinLat, x.MinLng) && Geo.IsValidCoordinate(x.MaxLat, x.MaxLng)
                && x.MinLat < x.MaxLat && x.MinLng < x.MaxLng)
            .WithName("bounds").WithMessage(Messages.MapBoundsInvalid);
        RuleFor(x => x.Q).MaximumLength(100).WithMessage(Messages.TextTooLong("Từ khóa", 100));
        RuleFor(x => x.Limit).InclusiveBetween(1, PlaceLimits.MaxMapMarkers);
    }
}

internal sealed class UpsertReviewRequestValidator : AbstractValidator<UpsertReviewRequest>
{
    public UpsertReviewRequestValidator()
    {
        RuleFor(x => x.Rating).InclusiveBetween(1, 5).WithMessage(Messages.RatingRange);
        RuleFor(x => x.Content).MaximumLength(Review.ContentMaxLength)
            .WithMessage(Messages.TextTooLong("Nội dung đánh giá", Review.ContentMaxLength));
    }
}

internal sealed class ProposePlaceRequestValidator : AbstractValidator<ProposePlaceRequest>
{
    public ProposePlaceRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage(Messages.PlaceNameRequired)
            .MaximumLength(Place.NameMaxLength).WithMessage(Messages.PlaceNameTooLong(Place.NameMaxLength));
        RuleFor(x => x.CategoryId).GreaterThan(0).WithMessage(Messages.CategoryRequired);
        RuleFor(x => x).Must(x => Geo.IsValidCoordinate(x.Latitude, x.Longitude))
            .WithName("latitude").WithMessage(Messages.CoordinatesInvalid);
        RuleFor(x => x.Address).MaximumLength(Place.AddressMaxLength).WithMessage(Messages.TextTooLong("Địa chỉ", Place.AddressMaxLength));
        RuleFor(x => x.Description).MaximumLength(Place.DescriptionMaxLength).WithMessage(Messages.TextTooLong("Mô tả", Place.DescriptionMaxLength));
        RuleFor(x => x.OpeningHoursText)
            .Must(t => string.IsNullOrWhiteSpace(t) || OpeningHoursParser.TryParse(t, out _))
            .WithMessage(Messages.OpeningHoursInvalid);
    }
}
