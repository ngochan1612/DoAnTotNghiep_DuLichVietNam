using TourV.Domain.Common;
using TourV.Domain.Social;

namespace TourV.Domain.Users;

/// <summary>
/// QT08 (decided 2026-12-04): an admin warns a user about a violation of the community rules. The user is told by a
/// notification; the admin site keeps the history. From <see cref="SuggestLockAt"/> warnings the admin site suggests
/// locking the account (QT02) — it never locks by itself. Removed with the account (TK06).
/// </summary>
public class AccountWarning : Entity
{
    public const int NoteMaxLength = 300;
    public const int SuggestLockAt = 3;

    public Guid UserId { get; set; }
    /// <summary>Admin who sent it (no foreign key, like Report.HandledById).</summary>
    public Guid? AdminId { get; set; }
    public ReportReason Reason { get; set; }
    public string? Note { get; set; }
}
