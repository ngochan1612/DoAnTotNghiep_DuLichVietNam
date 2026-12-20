using TourV.Application.Ai;
using TourV.Application.Places;
using TourV.Domain.Prices;
using Xunit;

namespace TourV.UnitTests.Prices;

public class TripEstimateTests
{
    private sealed record Catalog(IReadOnlyList<DefaultPriceRange> Items) : IDefaultPriceTable;

    [Fact]
    public void Rooms_and_services_are_shared_by_the_group()
    {
        var catalog = new Catalog([new(DefaultPriceGroup.LodgingNight, 250000, 700000, "đêm", null, null)]);
        var estimate = TripEstimate.Calculate(new() { People = 4, Rooms = 2, Nights = 3, Services = 2, ServicePrice = 10000 }, catalog);
        Assert.Equal(1520000, estimate.KnownMin);
        Assert.Equal(4220000, estimate.KnownMax);
        Assert.Equal(0, estimate.MissingLines);
    }

    [Fact]
    public void Missing_prices_remain_unknown()
    {
        var estimate = TripEstimate.Calculate(new() { People = 2, Meals = 1, Services = 1 }, new Catalog([]));
        Assert.Equal(2, estimate.MissingLines);
        Assert.All(estimate.Lines, line => Assert.Null(line.Min));
    }

    [Fact]
    public void Transport_fares_do_not_establish_a_hotel_price()
    {
        Assert.Null(TripBudget.ReferencePrice("lodging", Enumerable.Repeat((PriceItemType.Transport, 50000L), 5)));
    }

    [Theory]
    [InlineData(99, 0, "over")]
    [InlineData(100, 0, "mayExceed")]
    [InlineData(201, 0, "within")]
    [InlineData(201, 1, "unknown")]
    [InlineData(99, 1, "over")]
    public void Budget_uses_group_range_and_flags_missing_lines(int budget, int services, string status)
    {
        var catalog = new Catalog([new(DefaultPriceGroup.LodgingNight, 100, 201, "đêm", null, null)]);
        var result = TripEstimate.Calculate(new() { People = 2, Rooms = 1, Nights = 1, Services = services, Budget = budget }, catalog);
        Assert.Equal(status, result.BudgetStatus);
        Assert.Equal(50, result.PerPersonMin);
        Assert.Equal(101, result.PerPersonMax);
    }
}
