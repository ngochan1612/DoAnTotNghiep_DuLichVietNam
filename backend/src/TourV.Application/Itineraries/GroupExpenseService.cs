using FluentValidation;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Common;
using TourV.Application.Social;
using TourV.Domain.Common;
using TourV.Domain.Social;
using TourV.Domain.Trips;

namespace TourV.Application.Itineraries;

public sealed record ExpenseShareDto(UserSummaryDto User, long Amount);

public sealed record GroupExpenseDto(Guid Id, string Title, long Amount, UserSummaryDto PaidBy, DateOnly SpentOn, string? Note, bool IsSettlement,
    IReadOnlyList<ExpenseShareDto> Shares, Guid CreatedById, bool CanEdit, DateTime CreatedAt);

/// <summary>Paid and Owed exclude nothing (repayments included); Net = Paid − Owed, positive = the others owe this person.</summary>
public sealed record ExpenseBalanceDto(UserSummaryDto User, long Paid, long Owed, long Net, bool IsMember);

public sealed record ExpenseTransferDto(UserSummaryDto From, UserSummaryDto To, long Amount);

/// <summary>Total: sum of real expenses (repayments are not spending).</summary>
public sealed record GroupExpensesDto(Guid GroupId, string GroupName, long Total, IReadOnlyList<ExpenseBalanceDto> Balances,
    IReadOnlyList<ExpenseTransferDto> Transfers, IReadOnlyList<GroupExpenseDto> Expenses);

/// <summary>ParticipantIds: who shares the expense equally (default in the app: every member).</summary>
public sealed record SaveGroupExpenseRequest(string Title, long Amount, Guid PaidById, DateOnly SpentOn, string? Note, IReadOnlyList<Guid> ParticipantIds);

public sealed record SettleExpenseRequest(Guid FromUserId, Guid ToUserId, long Amount);

/// <summary>NH03 (decided 2026-12-06): shared trip expenses of a group, "who owes whom". Bookkeeping only, no payment.</summary>
public interface IGroupExpenseService
{
    Task<GroupExpensesDto> ListAsync(Guid userId, Guid groupId, CancellationToken ct);
    Task<GroupExpensesDto> AddAsync(Guid userId, Guid groupId, SaveGroupExpenseRequest request, CancellationToken ct);
    Task<GroupExpensesDto> UpdateAsync(Guid userId, Guid groupId, Guid expenseId, SaveGroupExpenseRequest request, CancellationToken ct);
    Task<GroupExpensesDto> DeleteAsync(Guid userId, Guid groupId, Guid expenseId, CancellationToken ct);
    Task<GroupExpensesDto> SettleAsync(Guid userId, Guid groupId, SettleExpenseRequest request, CancellationToken ct);
}

/// <summary>
/// Rules: only members see and add expenses; payer and participants must be current members; only the member who recorded
/// an expense or the leader edits or deletes it; a repayment is recorded by the payer, the receiver or the leader.
/// Members who left keep their balance (shown as former members) so the accounts still add up.
/// </summary>
public sealed class GroupExpenseService(IAppDbContext db, INotificationService notifications, TimeProvider clock) : IGroupExpenseService
{
    public async Task<GroupExpensesDto> ListAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var (group, members) = await GroupOfMemberAsync(userId, groupId, ct);
        var expenses = await db.GroupExpenses.AsNoTracking().Include(e => e.Shares).Where(e => e.GroupId == groupId)
            .OrderByDescending(e => e.SpentOn).ThenByDescending(e => e.CreatedAt).ToListAsync(ct);

        var balances = ExpenseSplitter.Balances(expenses.Select(e =>
            new ExpenseEntry(e.PaidById, e.Amount, e.Shares.Select(s => (s.UserId, s.Amount)).ToList())));
        var transfers = ExpenseSplitter.Settle(balances);

        var ids = members.Keys.Concat(expenses.SelectMany(e => e.Shares.Select(s => s.UserId).Append(e.PaidById))).ToHashSet();
        var users = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .Select(u => new UserSummaryDto(u.Id, u.FullName, u.AvatarUrl)).ToDictionaryAsync(u => u.Id, ct);
        UserSummaryDto U(Guid id) => users.GetValueOrDefault(id) ?? new UserSummaryDto(id, "?", null);

        var paid = expenses.GroupBy(e => e.PaidById).ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));
        var owed = expenses.SelectMany(e => e.Shares).GroupBy(s => s.UserId).ToDictionary(g => g.Key, g => g.Sum(s => s.Amount));
        var people = members.Keys.Concat(balances.Keys).Distinct()
            .Select(id => new ExpenseBalanceDto(U(id), paid.GetValueOrDefault(id), owed.GetValueOrDefault(id), balances.GetValueOrDefault(id),
                members.ContainsKey(id)))
            .OrderByDescending(b => b.IsMember).ThenByDescending(b => b.Net).ThenBy(b => b.User.FullName).ToList();

        var leader = members.GetValueOrDefault(userId) == GroupRole.Leader;
        return new GroupExpensesDto(groupId, group.Name, expenses.Where(e => !e.IsSettlement).Sum(e => e.Amount), people,
            transfers.Select(t => new ExpenseTransferDto(U(t.From), U(t.To), t.Amount)).ToList(),
            expenses.Select(e => new GroupExpenseDto(e.Id, e.Title, e.Amount, U(e.PaidById), e.SpentOn, e.Note, e.IsSettlement,
                e.Shares.OrderByDescending(s => s.Amount).Select(s => new ExpenseShareDto(U(s.UserId), s.Amount)).ToList(),
                e.CreatedById, leader || e.CreatedById == userId, e.CreatedAt)).ToList());
    }

    public async Task<GroupExpensesDto> AddAsync(Guid userId, Guid groupId, SaveGroupExpenseRequest request, CancellationToken ct)
    {
        var (group, members) = await GroupOfMemberAsync(userId, groupId, ct);
        var expense = new GroupExpense { GroupId = groupId, CreatedById = userId };
        Apply(expense, request, members);
        db.GroupExpenses.Add(expense);
        await db.SaveChangesAsync(ct);
        await NotifyAsync(userId, group.Name, expense, ct);
        return await ListAsync(userId, groupId, ct);
    }

    public async Task<GroupExpensesDto> UpdateAsync(Guid userId, Guid groupId, Guid expenseId, SaveGroupExpenseRequest request, CancellationToken ct)
    {
        var (_, members) = await GroupOfMemberAsync(userId, groupId, ct);
        var expense = await EditableAsync(userId, groupId, expenseId, members, ct);
        if (expense.IsSettlement) throw AppException.BadRequest("settlement_readonly", Messages.ExpenseEditNotAllowed);
        var existingPeople = expense.Shares.Select(s => s.UserId).Append(expense.PaidById).ToHashSet();
        Apply(expense, request, members, existingPeople);
        await db.SaveChangesAsync(ct);
        return await ListAsync(userId, groupId, ct);
    }

    public async Task<GroupExpensesDto> DeleteAsync(Guid userId, Guid groupId, Guid expenseId, CancellationToken ct)
    {
        var (_, members) = await GroupOfMemberAsync(userId, groupId, ct);
        db.GroupExpenses.Remove(await EditableAsync(userId, groupId, expenseId, members, ct));
        await db.SaveChangesAsync(ct);
        return await ListAsync(userId, groupId, ct);
    }

    public async Task<GroupExpensesDto> SettleAsync(Guid userId, Guid groupId, SettleExpenseRequest request, CancellationToken ct)
    {
        var (group, members) = await GroupOfMemberAsync(userId, groupId, ct);
        // Allow settling debts involving former members who already took part in this group's expenses.
        var knownIds = members.Keys.ToHashSet();
        if (!knownIds.Contains(request.FromUserId) || !knownIds.Contains(request.ToUserId))
        {
            var payers = await db.GroupExpenses.Where(e => e.GroupId == groupId).Select(e => e.PaidById).Distinct().ToListAsync(ct);
            var sharers = await db.GroupExpenses.Where(e => e.GroupId == groupId).SelectMany(e => e.Shares).Select(s => s.UserId).Distinct().ToListAsync(ct);
            knownIds.UnionWith(payers);
            knownIds.UnionWith(sharers);
        }
        if (request.FromUserId == request.ToUserId || !knownIds.Contains(request.FromUserId) || !knownIds.Contains(request.ToUserId))
            throw AppException.BadRequest("settlement_invalid", Messages.SettlementInvalid);
        if (userId != request.FromUserId && userId != request.ToUserId && members[userId] != GroupRole.Leader)
            throw AppException.Forbidden("settlement_forbidden", Messages.SettlementNotAllowed);

        var expense = new GroupExpense
        {
            GroupId = groupId, CreatedById = userId, PaidById = request.FromUserId, Title = Messages.SettlementTitle, Amount = request.Amount,
            SpentOn = VietnamTime.Today(clock), IsSettlement = true,
            Shares = [new GroupExpenseShare { UserId = request.ToUserId, Amount = request.Amount }],
        };
        db.GroupExpenses.Add(expense);
        await db.SaveChangesAsync(ct);
        var actor = await ActorAsync(userId, ct);
        foreach (var to in new[] { request.FromUserId, request.ToUserId }.Where(id => id != userId))
            await notifications.NotifyAsync(new NotifyCommand(to, NotificationType.GroupExpense, Messages.NotifyGroupSettlement(actor, group.Name),
                userId, TargetId: groupId), ct);
        return await ListAsync(userId, groupId, ct);
    }

    private static void Apply(GroupExpense expense, SaveGroupExpenseRequest request, IReadOnlyDictionary<Guid, GroupRole> members,
        IReadOnlySet<Guid>? existingPeople = null)
    {
        bool Allowed(Guid id) => members.ContainsKey(id) || (existingPeople?.Contains(id) ?? false);
        var participants = request.ParticipantIds.Distinct().ToList();
        if (!Allowed(request.PaidById) || participants.Any(p => !Allowed(p)))
            throw AppException.BadRequest("expense_members_only", Messages.ExpenseMembersOnly);
        expense.Title = request.Title.Trim();
        expense.Amount = request.Amount;
        expense.PaidById = request.PaidById;
        expense.SpentOn = request.SpentOn;
        expense.Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        // Merge into the tracked shares (same key = same row): update, remove the people taken out, add the new ones.
        var split = ExpenseSplitter.SplitEqually(request.Amount, participants).ToDictionary(s => s.UserId, s => s.Amount);
        expense.Shares.RemoveAll(s => !split.ContainsKey(s.UserId));
        foreach (var share in expense.Shares) share.Amount = split[share.UserId];
        foreach (var (user, amount) in split.Where(x => expense.Shares.All(s => s.UserId != x.Key)))
            expense.Shares.Add(new GroupExpenseShare { ExpenseId = expense.Id, UserId = user, Amount = amount });
    }

    private async Task NotifyAsync(Guid userId, string groupName, GroupExpense expense, CancellationToken ct)
    {
        var actor = await ActorAsync(userId, ct);
        foreach (var to in expense.Shares.Select(s => s.UserId).Append(expense.PaidById).Distinct().Where(id => id != userId))
            await notifications.NotifyAsync(new NotifyCommand(to, NotificationType.GroupExpense,
                Messages.NotifyGroupExpense(actor, expense.Title, groupName), userId, TargetId: expense.GroupId), ct);
    }

    private Task<string> ActorAsync(Guid userId, CancellationToken ct) =>
        db.Users.Where(u => u.Id == userId).Select(u => u.FullName).FirstAsync(ct);

    private async Task<GroupExpense> EditableAsync(Guid userId, Guid groupId, Guid expenseId, IReadOnlyDictionary<Guid, GroupRole> members,
        CancellationToken ct)
    {
        var expense = await db.GroupExpenses.Include(e => e.Shares).FirstOrDefaultAsync(e => e.Id == expenseId && e.GroupId == groupId, ct)
                      ?? throw AppException.NotFound(Messages.ExpenseNotFound);
        if (expense.CreatedById != userId && members[userId] != GroupRole.Leader)
            throw AppException.Forbidden("expense_forbidden", Messages.ExpenseEditNotAllowed);
        return expense;
    }

    /// <summary>Not a member: "group not found", like the other group endpoints (do not reveal the group).</summary>
    private async Task<(TripGroup Group, Dictionary<Guid, GroupRole> Members)> GroupOfMemberAsync(Guid userId, Guid groupId, CancellationToken ct)
    {
        var group = await db.TripGroups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId, ct)
                    ?? throw AppException.NotFound(Messages.GroupNotFound);
        var members = await db.TripGroupMembers.AsNoTracking().Where(m => m.GroupId == groupId).ToDictionaryAsync(m => m.UserId, m => m.Role, ct);
        if (!members.ContainsKey(userId)) throw AppException.NotFound(Messages.GroupNotFound);
        return (group, members);
    }
}

internal sealed class SaveGroupExpenseRequestValidator : AbstractValidator<SaveGroupExpenseRequest>
{
    public SaveGroupExpenseRequestValidator(TimeProvider clock)
    {
        RuleFor(x => x.Title).NotEmpty().WithMessage(Messages.ExpenseTitleRequired).MaximumLength(GroupExpense.TitleMaxLength);
        RuleFor(x => x.Amount).InclusiveBetween(1, GroupExpense.MaxAmount).WithMessage(Messages.ExpenseAmountInvalid);
        RuleFor(x => x.Note).MaximumLength(GroupExpense.NoteMaxLength);
        RuleFor(x => x.ParticipantIds).NotEmpty().WithMessage(Messages.ExpenseParticipantsRequired)
            .Must(p => p is null || p.Count <= GroupExpense.MaxParticipants);
        RuleFor(x => x.SpentOn).Must(d => d <= VietnamTime.Today(clock).AddDays(1) && d >= new DateOnly(2000, 1, 1))
            .WithMessage(Messages.ExpenseDateInvalid);
    }
}

internal sealed class SettleExpenseRequestValidator : AbstractValidator<SettleExpenseRequest>
{
    public SettleExpenseRequestValidator() =>
        RuleFor(x => x.Amount).InclusiveBetween(1, GroupExpense.MaxAmount).WithMessage(Messages.ExpenseAmountInvalid);
}
