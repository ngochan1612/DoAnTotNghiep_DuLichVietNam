using FluentAssertions;
using TourV.Application.Ai;
using TourV.Domain.Prices;

namespace TourV.UnitTests.Ai;

/// <summary>AI02 "Chi phí": reference prices from community medians, budget filter, cost summed by the backend.</summary>
public class TripBudgetTests
{
    private static IEnumerable<(PriceItemType, long)> Five(PriceItemType type, params long[] prices) => prices.Select(p => (type, p));

    [Fact]
    public void The_reference_price_is_the_median_of_the_main_item_of_the_category()
    {
        var reports = Five(PriceItemType.Ticket, 40_000, 45_000, 50_000, 55_000, 60_000)
            .Concat(Five(PriceItemType.Parking, 5_000, 5_000, 5_000, 5_000, 5_000));
        TripBudget.ReferencePrice("sightseeing", reports).Should().Be(50_000);
        TripBudget.ReferencePrice("cafe", Five(PriceItemType.Drink, 29_000, 30_000, 31_000, 35_000, 39_000)).Should().Be(31_000);
    }

    [Fact]
    public void Without_five_reports_or_with_only_parking_there_is_no_price()
    {
        TripBudget.ReferencePrice("sightseeing", Five(PriceItemType.Ticket, 40_000, 50_000, 60_000)).Should().BeNull();
        TripBudget.ReferencePrice("sightseeing", Five(PriceItemType.Parking, 5_000, 5_000, 5_000, 5_000, 5_000)).Should().BeNull();
    }

    [Fact]
    public void Another_visit_price_is_used_when_the_main_one_is_missing()
    {
        // A café without drink reports but with food prices.
        TripBudget.ReferencePrice("cafe", Five(PriceItemType.Food, 60_000, 65_000, 70_000, 75_000, 80_000)).Should().Be(70_000);
    }

    [Fact]
    public void A_place_above_one_day_of_budget_is_left_out()
    {
        TripBudget.Affordable(900_000, budget: 600_000, days: 2).Should().BeFalse();
        TripBudget.Affordable(300_000, 600_000, 2).Should().BeTrue("exactly one day of budget");
        TripBudget.Affordable(null, 600_000, 2).Should().BeTrue("unknown prices are not filtered");
        TripBudget.Affordable(5_000_000, null, 2).Should().BeTrue("no budget");
    }

    [Fact]
    public void The_total_is_summed_from_known_prices_and_compared_with_the_budget()
    {
        var cost = TripBudget.Summarise([50_000, null, 120_000, null], 150_000);
        cost.EstimatedTotal.Should().Be(170_000);
        cost.PricedItems.Should().Be(2);
        cost.UnpricedItems.Should().Be(2);
        cost.OverBudget.Should().BeTrue();
        TripBudget.Summarise([50_000], null).OverBudget.Should().BeFalse();
    }

    [Fact]
    public void With_several_people_the_daily_filter_uses_one_persons_share_of_the_budget()
    {
        // 1,200,000 đ for 2 days and 3 people = 200,000 đ per person per day
        TripBudget.PerPersonPerDay(1_200_000, days: 2, people: 3).Should().Be(200_000);
        TripBudget.Affordable(200_000, 1_200_000, 2, people: 3).Should().BeTrue("exactly one person's day");
        TripBudget.Affordable(250_000, 1_200_000, 2, people: 3).Should().BeFalse("affordable alone (600,000 đ a day) but not for 3");
        TripBudget.Affordable(250_000, 1_200_000, 2).Should().BeTrue("one person by default");
        TripBudget.Affordable(null, 1_200_000, 2, people: 3).Should().BeTrue("unknown prices are not filtered");
    }

    [Fact]
    public void With_several_people_the_total_is_the_cost_per_person_times_the_people()
    {
        var cost = TripBudget.Summarise([50_000, null, 120_000], budget: 500_000, people: 3);
        cost.EstimatedCostPerPerson.Should().Be(170_000);
        cost.PeopleCount.Should().Be(3);
        cost.EstimatedTotal.Should().Be(510_000);
        cost.OverBudget.Should().BeTrue("510,000 đ for 3 people is above 500,000 đ, although one person's share is not");

        var alone = TripBudget.Summarise([50_000, null, 120_000], budget: 500_000);
        alone.EstimatedCostPerPerson.Should().Be(170_000);
        alone.EstimatedTotal.Should().Be(170_000);
        alone.PeopleCount.Should().Be(1);
        alone.OverBudget.Should().BeFalse();
    }

    [Fact]
    public void The_place_asked_by_the_user_is_put_first_in_day_one_when_missing()
    {
        var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "p1", "p2", "p3" };
        var parsed = ItineraryJsonParser.Parse("{\"days\":[{\"day\":1,\"items\":[{\"placeId\":\"p2\"}]},{\"day\":2,\"items\":[{\"placeId\":\"p3\"}]}]}", codes, 2);
        var withFocus = ItineraryDraftService.WithFocusFirst(parsed, "p1");
        withFocus.Days[0].Items.Select(i => i.PlaceCode).Should().Equal("p1", "p2");
        withFocus.Returned.Should().Be(parsed.Returned + 1);
        ItineraryDraftService.WithFocusFirst(withFocus, "p1").Should().BeSameAs(withFocus, "already there");
    }
}
