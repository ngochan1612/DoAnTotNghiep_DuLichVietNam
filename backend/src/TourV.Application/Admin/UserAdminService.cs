using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using TourV.Application.Abstractions;
using TourV.Application.Auth;
using TourV.Application.Common;
using TourV.Application.Social;
using TourV.Domain.Common;
using TourV.Domain.Social;
using TourV.Domain.Users;

namespace TourV.Application.Admin;

public enum AdminUserFilter { All = 0, Locked = 1, Admins = 2, Unverified = 3, Deleted = 4 }

public sealed record AdminUserQuery
{
    public string? Q { get; init; }
    public AdminUserFilter Filter { get; init; }
    public int Page { get; init; } = 1;
    public int Size { get; init; } = 20;
}

public sealed record AdminUserRow(
    Guid Id, string FullName, string? Email, bool EmailConfirmed, bool IsLocked, bool IsAdmin, bool IsDeleted,
    int Posts, int CheckIns, int ReportsAgainst, int Warnings, DateTime CreatedAt);

public sealed record AdminReportBrief(ReportReason Reason, string? Details, ReportStatus Status, DateTime CreatedAt);

/// <summary>QT08: one warning sent to the user.</summary>
public sealed record AdminWarningBrief(ReportReason Reason, string? Note, string? AdminName, DateTime CreatedAt);

public sealed record AdminUserDetail(
    AdminUserRow User, string? Bio, string? AvatarUrl, IReadOnlyList<string> Interests, int Followers, int Following, int Reviews,
    int PriceReports, int ReportsMade, IReadOnlyList<AdminReportBrief> ReportsAgainstUser, IReadOnlyList<AdminWarningBrief> Warnings)
{
    /// <summary>From the third warning the page suggests locking the account (never automatic).</summary>
    public bool SuggestLock => !User.IsLocked && !User.IsDeleted && User.Warnings >= AccountWarning.SuggestLockAt;
}

/// <summary>QT02: search users, lock/unlock accounts, grant or remove the Admin role. QT08: warn an account.</summary>
public interface IUserAdminService
{
    Task<PagedResult<AdminUserRow>> ListAsync(AdminUserQuery query, CancellationToken ct);
    Task<AdminUserDetail> GetAsync(Guid id, CancellationToken ct);
    Task LockAsync(Guid adminId, Guid userId, CancellationToken ct);
    Task UnlockAsync(Guid userId, CancellationToken ct);
    Task SetAdminAsync(Guid adminId, Guid userId, bool isAdmin, CancellationToken ct);
    /// <summary>QT08: records a warning and tells the user by a notification. Not for oneself, admins or deleted accounts.</summary>
    Task WarnAsync(Guid adminId, Guid userId, ReportReason reason, string? note, CancellationToken ct);
}

public sealed class UserAdminService(IAppDbContext db, UserManager<User> users, INotificationService notifications, TimeProvider clock)
    : IUserAdminService
{
    public async Task<PagedResult<AdminUserRow>> ListAsync(AdminUserQuery query, CancellationToken ct)
    {
        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.Size, 5, 100);
        var adminIds = await AdminIdsAsync();

        var q = db.Users.AsNoTracking();
        q = query.Filter switch
        {
            AdminUserFilter.Locked => q.Where(u => !u.IsDeleted && u.LockoutEnd >= AccountLock.AdminThreshold),
            AdminUserFilter.Admins => q.Where(u => adminIds.Contains(u.Id)),
            AdminUserFilter.Unverified => q.Where(u => !u.EmailConfirmed && !u.IsDeleted),
            AdminUserFilter.Deleted => q.Where(u => u.IsDeleted),
            _ => q,
        };
        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var text = query.Q.Trim();
            var normalized = TextNormalizer.ForSearch(text);
            q = Guid.TryParse(text, out var id)
                ? q.Where(u => u.Id == id)
                : q.Where(u => u.SearchName.Contains(normalized) || (u.Email != null && u.Email.Contains(text)));
        }

        var total = await q.CountAsync(ct);
        var rows = await Project(q.OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id).Skip((page - 1) * size).Take(size), adminIds)
            .ToListAsync(ct);
        return new PagedResult<AdminUserRow>(rows, page, size, total);
    }

    public async Task<AdminUserDetail> GetAsync(Guid id, CancellationToken ct)
    {
        var adminIds = await AdminIdsAsync();
        var row = await Project(db.Users.AsNoTracking().Where(u => u.Id == id), adminIds).FirstOrDefaultAsync(ct)
                  ?? throw AppException.NotFound(Messages.UserNotFound);
        var profile = await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => new { u.Bio, u.AvatarUrl }).FirstAsync(ct);
        var interests = await (from i in db.UserInterests.AsNoTracking()
                               join t in db.Tags on i.TagId equals t.Id
                               where i.UserId == id
                               orderby t.Name
                               select t.Name).ToListAsync(ct);
        var reports = await db.Reports.AsNoTracking().Where(r => r.TargetType == ReportTargetType.User && r.TargetId == id)
            .OrderByDescending(r => r.CreatedAt).Take(20)
            .Select(r => new AdminReportBrief(r.Reason, r.Details, r.Status, r.CreatedAt)).ToListAsync(ct);
        var warnings = await db.AccountWarnings.AsNoTracking().Where(w => w.UserId == id)
            .OrderByDescending(w => w.CreatedAt).Take(50)
            .Select(w => new AdminWarningBrief(w.Reason, w.Note, db.Users.Where(u => u.Id == w.AdminId).Select(u => u.FullName).FirstOrDefault(), w.CreatedAt))
            .ToListAsync(ct);
        return new AdminUserDetail(
            row, profile.Bio, profile.AvatarUrl, interests,
            Followers: await db.Follows.CountAsync(f => f.FolloweeId == id, ct),
            Following: await db.Follows.CountAsync(f => f.FollowerId == id, ct),
            Reviews: await db.Reviews.CountAsync(r => r.UserId == id, ct),
            PriceReports: await db.PriceReports.CountAsync(r => r.UserId == id, ct),
            ReportsMade: await db.Reports.CountAsync(r => r.ReporterId == id, ct),
            reports, warnings);
    }

    public async Task LockAsync(Guid adminId, Guid userId, CancellationToken ct)
    {
        if (adminId == userId) throw AppException.BadRequest("cannot_lock_self", Messages.CannotLockSelf);
        var user = await FindAsync(userId);
        if (user.IsDeleted) throw AppException.BadRequest("user_deleted", Messages.UserAlreadyDeleted);
        if (await users.IsInRoleAsync(user, Roles.Admin)) throw AppException.BadRequest("cannot_lock_admin", Messages.CannotLockAdmin);

        await users.SetLockoutEnabledAsync(user, true);
        await users.SetLockoutEndDateAsync(user, AccountLock.Forever);
        await users.UpdateSecurityStampAsync(user);
        // Ends every session: the access token (15 minutes) cannot be refreshed any more.
        await AuthService.RevokeAllSessionsAsync(db, userId, clock.GetUtcNow().UtcDateTime, ct);
    }

    public async Task UnlockAsync(Guid userId, CancellationToken ct)
    {
        var user = await FindAsync(userId);
        if (user.IsDeleted) throw AppException.BadRequest("user_deleted", Messages.UserAlreadyDeleted);
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
    }

    public async Task SetAdminAsync(Guid adminId, Guid userId, bool isAdmin, CancellationToken ct)
    {
        var user = await FindAsync(userId);
        var current = await users.IsInRoleAsync(user, Roles.Admin);
        if (current == isAdmin) return;
        if (!isAdmin)
        {
            if (adminId == userId) throw AppException.BadRequest("cannot_change_own_role", Messages.CannotChangeOwnRole);
            await users.RemoveFromRoleAsync(user, Roles.Admin);
        }
        else
        {
            if (user.IsDeleted) throw AppException.BadRequest("user_deleted", Messages.UserAlreadyDeleted);
            if (AccountLock.IsLockedByAdmin(user.LockoutEnd))
                throw AppException.BadRequest("user_locked", Messages.UserLockedCannotBeAdmin);
            await users.AddToRoleAsync(user, Roles.Admin);
        }
        await users.UpdateSecurityStampAsync(user);
    }

    public async Task WarnAsync(Guid adminId, Guid userId, ReportReason reason, string? note, CancellationToken ct)
    {
        if (adminId == userId) throw AppException.BadRequest("cannot_warn_self", Messages.CannotWarnSelf);
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (note is { Length: > AccountWarning.NoteMaxLength })
            throw AppException.Validation(new Dictionary<string, string[]> { ["note"] = [Messages.WarningNoteTooLong(AccountWarning.NoteMaxLength)] });
        if (!Enum.IsDefined(reason)) reason = ReportReason.Other;
        var user = await FindAsync(userId);
        if (user.IsDeleted) throw AppException.BadRequest("user_deleted", Messages.UserAlreadyDeleted);
        if (await users.IsInRoleAsync(user, Roles.Admin)) throw AppException.BadRequest("cannot_warn_admin", Messages.CannotWarnAdmin);

        db.AccountWarnings.Add(new AccountWarning { UserId = userId, AdminId = adminId, Reason = reason, Note = note });
        await db.SaveChangesAsync(ct);
        await notifications.NotifyAsync(new NotifyCommand(userId, NotificationType.System, Messages.AccountWarned(reason, note)), ct);
    }

    private async Task<User> FindAsync(Guid id) =>
        await users.FindByIdAsync(id.ToString()) ?? throw AppException.NotFound(Messages.UserNotFound);

    private async Task<List<Guid>> AdminIdsAsync() => (await users.GetUsersInRoleAsync(Roles.Admin)).Select(u => u.Id).ToList();

    private IQueryable<AdminUserRow> Project(IQueryable<User> q, List<Guid> adminIds) =>
        q.Select(u => new AdminUserRow(
            u.Id, u.FullName, u.Email, u.EmailConfirmed,
            !u.IsDeleted && u.LockoutEnd >= AccountLock.AdminThreshold,
            adminIds.Contains(u.Id),
            u.IsDeleted,
            db.Posts.Count(p => p.AuthorId == u.Id),
            db.CheckIns.Count(c => c.UserId == u.Id),
            db.Reports.Count(r => r.TargetType == ReportTargetType.User && r.TargetId == u.Id && r.Status == ReportStatus.Pending),
            db.AccountWarnings.Count(w => w.UserId == u.Id),
            u.CreatedAt));
}
