using FluentAssertions;
using TourV.Application.Places;
using TourV.Domain.Prices;

namespace TourV.UnitTests.Prices;

/// <summary>
/// PR area estimate (decided 2026-12-06): same-category places within 2 km first, else the province; the pool needs ≥ 5 reports
/// from ≥ 2 places. Hotspots: ≥ 2 and ≥ 20% of a place's approved reports above 1.5 × the reference median.
/// </summary>
public class PriceEstimateTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();

    private static AreaPriceSample S(Guid place, double km, long price, bool sameProvince = true) => new(place, km, sameProvince, price);

    [Fact]
    public void Nearby_places_are_used_first()
    {
        var e = PriceEstimator.Estimate([
            S(A, 0.5, 400_000), S(A, 0.5, 420_000), S(B, 1.8, 500_000), S(B, 1.8, 480_000), S(B, 1.8, 450_000),
            S(C, 15, 2_000_000), S(C, 15, 2_100_000),
        ]);
        e.Should().NotBeNull();
        e!.Scope.Should().Be(PriceEstimateScope.Nearby);
        e.Summary.Count.Should().Be(5);
        e.Summary.Median.Should().Be(450_000);
        e.PlaceCount.Should().Be(2);
    }

    [Fact]
    public void The_province_is_used_when_the_neighbourhood_has_too_few_reports()
    {
        var e = PriceEstimator.Estimate([
            S(A, 0.5, 400_000), S(A, 0.5, 420_000), S(B, 12, 500_000), S(B, 12, 480_000), S(C, 30, 450_000),
        ]);
        e!.Scope.Should().Be(PriceEstimateScope.Province);
        e.Summary.Count.Should().Be(5);
        e.PlaceCount.Should().Be(3);
    }

    [Fact]
    public void Places_of_another_province_only_count_when_they_are_within_2_km()
    {
        PriceEstimator.Estimate([
            S(A, 5, 1), S(A, 5, 2), S(A, 5, 3), S(B, 8, 4, sameProvince: false), S(B, 8, 5, sameProvince: false),
        ]).Should().BeNull("only 3 reports are in the province and the other place is 8 km away");

        PriceEstimator.Estimate([
            S(A, 1, 1), S(A, 1, 2), S(A, 1, 3), S(B, 1.5, 4, sameProvince: false), S(B, 1.5, 5, sameProvince: false),
        ])!.Scope.Should().Be(PriceEstimateScope.Nearby, "across the border but 1.5 km away");
    }

    [Fact]
    public void One_place_alone_never_sets_the_area_price()
    {
        PriceEstimator.Estimate([S(A, 0.3, 1), S(A, 0.3, 2), S(A, 0.3, 3), S(A, 0.3, 4), S(A, 0.3, 5), S(A, 0.3, 6)])
            .Should().BeNull("the 2-place minimum avoids copying one neighbour");
    }

    [Fact]
    public void Estimates_from_loaded_rows_compare_the_same_category_only()
    {
        var target = new AreaPriceTarget(Guid.NewGuid(), CategoryId: 4, ProvinceId: 79, Lat: 10.77, Lng: 106.70);
        var rows = new List<AreaPriceRow>();
        foreach (var (place, price) in new[] { (A, 300_000L), (A, 320_000L), (B, 350_000L), (B, 360_000L), (B, 400_000L) })
            rows.Add(new AreaPriceRow(place, PriceItemType.Room, price, 4, 79, 10.771, 106.701));
        foreach (var p in new[] { 30_000L, 35_000L, 40_000L, 45_000L, 50_000L })
            rows.Add(new AreaPriceRow(C, PriceItemType.Room, p, 2, 79, 10.771, 106.701)); // a restaurant: other category

        var result = AreaPrices.Estimate([target], rows);
        result.Should().ContainKey((target.PlaceId, PriceItemType.Room));
        result[(target.PlaceId, PriceItemType.Room)].Summary.Median.Should().Be(350_000);
    }

    [Fact]
    public void A_hotspot_needs_two_unusual_reports_and_a_fifth_of_them()
    {
        HotspotSample H(Guid place, long price) => new(place, PriceItemType.Food, price, ReferenceMedian: 100_000);
        var found = PriceHotspots.Find([
            // A: 2 of 6 above 150 000 → hotspot
            H(A, 90_000), H(A, 100_000), H(A, 110_000), H(A, 120_000), H(A, 160_000), H(A, 200_000),
            // B: 1 of 3 above → not enough unusual reports
            H(B, 100_000), H(B, 100_000), H(B, 180_000),
            // C: 2 of 12 above (17%) → rate too low
            .. Enumerable.Repeat(H(C, 100_000), 10), H(C, 170_000), H(C, 190_000),
        ]);
        found.Should().ContainSingle();
        found[0].PlaceId.Should().Be(A);
        found[0].Unusual.Should().Be(2);
        found[0].Reports.Should().Be(6);
        found[0].ItemTypes.Should().Equal(PriceItemType.Food);
    }

    [Fact]
    public void Exactly_one_and_a_half_times_the_median_is_not_unusual()
    {
        PriceHotspots.Find([
            new(A, PriceItemType.Ticket, 150_000, 100_000), new(A, PriceItemType.Ticket, 150_000, 100_000),
        ]).Should().BeEmpty();
    }
}
