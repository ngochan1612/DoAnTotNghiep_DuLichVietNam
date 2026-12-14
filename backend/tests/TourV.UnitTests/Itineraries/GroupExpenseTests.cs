using FluentAssertions;
using TourV.Domain.Trips;

namespace TourV.UnitTests.Itineraries;

/// <summary>NH03 group expenses (decided 2026-12-06): equal split in whole đồng, balances, few repayments.</summary>
public class GroupExpenseTests
{
    private static readonly Guid A = new("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid B = new("00000000-0000-0000-0000-00000000000b");
    private static readonly Guid C = new("00000000-0000-0000-0000-00000000000c");
    private static readonly Guid D = new("00000000-0000-0000-0000-00000000000d");

    private static ExpenseEntry Paid(Guid by, long amount, params Guid[] among) =>
        new(by, amount, ExpenseSplitter.SplitEqually(amount, among).ToList());

    [Fact]
    public void Equal_shares_always_add_up_to_the_amount()
    {
        var shares = ExpenseSplitter.SplitEqually(100_000, [A, B, C]);
        shares.Select(s => s.Amount).Should().Equal(33_334, 33_333, 33_333);
        shares.Sum(s => s.Amount).Should().Be(100_000);
        ExpenseSplitter.SplitEqually(90_000, [A, B, A]).Should().HaveCount(2, "a person is counted once");
    }

    [Fact]
    public void Splitting_needs_someone()
    {
        var act = () => ExpenseSplitter.SplitEqually(10_000, []);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Balances_are_paid_minus_owed_and_sum_to_zero()
    {
        var net = ExpenseSplitter.Balances([Paid(A, 300_000, A, B, C), Paid(B, 60_000, B, C)]);
        net[A].Should().Be(200_000);
        net[B].Should().Be(-100_000 + 60_000 - 30_000);
        net[C].Should().Be(-100_000 - 30_000);
        net.Values.Sum().Should().Be(0);
    }

    [Fact]
    public void Settle_clears_every_balance_with_at_most_n_minus_one_transfers()
    {
        var net = ExpenseSplitter.Balances([Paid(A, 400_000, A, B, C, D), Paid(B, 200_000, A, B, C, D), Paid(C, 40_000, C, D)]);
        var transfers = ExpenseSplitter.Settle(net);
        transfers.Count.Should().BeLessThanOrEqualTo(3);

        var after = new Dictionary<Guid, long>(net);
        foreach (var t in transfers)
        {
            t.Amount.Should().BePositive();
            after[t.From] += t.Amount;
            after[t.To] -= t.Amount;
        }
        after.Values.Should().OnlyContain(v => v == 0);
    }

    [Fact]
    public void A_recorded_repayment_brings_the_balance_back_to_zero()
    {
        // A paid 100 000 for A and B; B pays A back 50 000 (stored as an expense paid by B, shared only by A).
        var net = ExpenseSplitter.Balances([Paid(A, 100_000, A, B), new ExpenseEntry(B, 50_000, [(A, 50_000)])]);
        net.Values.Should().OnlyContain(v => v == 0);
        ExpenseSplitter.Settle(net).Should().BeEmpty();
    }

    [Fact]
    public void The_biggest_debtor_pays_the_biggest_creditor_first()
    {
        var transfers = ExpenseSplitter.Settle(new Dictionary<Guid, long> { [A] = 70_000, [B] = 30_000, [C] = -80_000, [D] = -20_000 });
        transfers.Should().Equal(new ExpenseTransfer(C, A, 70_000), new ExpenseTransfer(C, B, 10_000), new ExpenseTransfer(D, B, 20_000));
    }
}
