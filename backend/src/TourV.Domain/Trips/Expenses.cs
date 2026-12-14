using TourV.Domain.Common;

namespace TourV.Domain.Trips;

/// <summary>
/// NH03 (decided 2026-12-06): an expense of a trip group, paid by one member and shared by some members. Only bookkeeping:
/// TourV never moves money. A repayment between two members is stored as an expense with IsSettlement = true
/// (paid by the debtor, shared only by the creditor), so balances stay one simple sum.
/// </summary>
public class GroupExpense : Entity
{
    public const int TitleMaxLength = 100;
    public const int NoteMaxLength = 300;
    public const long MaxAmount = 1_000_000_000;
    public const int MaxParticipants = 50;

    public Guid GroupId { get; set; }
    public Guid PaidById { get; set; }
    public Guid CreatedById { get; set; }
    public string Title { get; set; } = string.Empty;
    /// <summary>VND.</summary>
    public long Amount { get; set; }
    public DateOnly SpentOn { get; set; }
    public string? Note { get; set; }
    public bool IsSettlement { get; set; }
    public List<GroupExpenseShare> Shares { get; set; } = [];
}

/// <summary>How much of an expense one member owes (VND, whole đồng).</summary>
public class GroupExpenseShare
{
    public Guid ExpenseId { get; set; }
    public Guid UserId { get; set; }
    public long Amount { get; set; }
}

/// <summary>Suggested repayment: From pays To this amount.</summary>
public sealed record ExpenseTransfer(Guid From, Guid To, long Amount);

public sealed record ExpenseEntry(Guid PaidBy, long Amount, IReadOnlyCollection<(Guid UserId, long Amount)> Shares);

public static class ExpenseSplitter
{
    /// <summary>
    /// Equal shares in whole đồng; the remainder (fewer đồng than people) goes one đồng each to the first people in the list,
    /// so the shares always add up to the amount.
    /// </summary>
    public static IReadOnlyList<(Guid UserId, long Amount)> SplitEqually(long amount, IReadOnlyList<Guid> users)
    {
        if (users.Count == 0) throw new ArgumentException("At least one person shares the expense", nameof(users));
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount));
        var people = users.Distinct().ToList();
        var each = amount / people.Count;
        var rest = amount % people.Count;
        return people.Select((u, i) => (u, each + (i < rest ? 1L : 0L))).ToList();
    }

    /// <summary>Net balance per person: what they paid minus what they owe. Positive = others owe them.</summary>
    public static Dictionary<Guid, long> Balances(IEnumerable<ExpenseEntry> expenses)
    {
        var net = new Dictionary<Guid, long>();
        foreach (var e in expenses)
        {
            net[e.PaidBy] = net.GetValueOrDefault(e.PaidBy) + e.Amount;
            foreach (var (user, share) in e.Shares) net[user] = net.GetValueOrDefault(user) - share;
        }
        return net;
    }

    /// <summary>
    /// Few transfers that clear every balance: repeatedly the person who owes most pays the person owed most
    /// (greedy, at most n − 1 transfers). Ties are broken by id so the result is stable.
    /// </summary>
    public static IReadOnlyList<ExpenseTransfer> Settle(IReadOnlyDictionary<Guid, long> balances)
    {
        var debtors = balances.Where(b => b.Value < 0).Select(b => (Id: b.Key, Left: -b.Value)).OrderByDescending(b => b.Left).ThenBy(b => b.Id).ToList();
        var creditors = balances.Where(b => b.Value > 0).Select(b => (Id: b.Key, Left: b.Value)).OrderByDescending(b => b.Left).ThenBy(b => b.Id).ToList();
        var transfers = new List<ExpenseTransfer>();
        int d = 0, c = 0;
        while (d < debtors.Count && c < creditors.Count)
        {
            var pay = Math.Min(debtors[d].Left, creditors[c].Left);
            if (pay > 0) transfers.Add(new ExpenseTransfer(debtors[d].Id, creditors[c].Id, pay));
            debtors[d] = (debtors[d].Id, debtors[d].Left - pay);
            creditors[c] = (creditors[c].Id, creditors[c].Left - pay);
            if (debtors[d].Left == 0) d++;
            if (creditors[c].Left == 0) c++;
        }
        return transfers;
    }
}
