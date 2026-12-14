namespace TourV.Application.Common;

/// <summary>Vietnamese messages of the features decided on 2026-12-06: group expenses (NH03) and trip recap.</summary>
public static partial class Messages
{
    public const string ExpenseNotFound = "Không tìm thấy khoản chi.";
    public const string ExpenseTitleRequired = "Vui lòng nhập nội dung khoản chi.";
    public const string ExpenseAmountInvalid = "Số tiền phải lớn hơn 0 và không quá 1 tỷ đồng.";
    public const string ExpenseParticipantsRequired = "Chọn ít nhất một người cùng chia khoản chi.";
    public const string ExpenseMembersOnly = "Người trả và người cùng chia phải là thành viên của nhóm.";
    public const string ExpenseEditNotAllowed = "Chỉ người ghi khoản chi hoặc trưởng nhóm được sửa, xóa.";
    public const string ExpenseDateInvalid = "Ngày chi không hợp lệ.";
    public const string SettlementInvalid = "Người trả và người nhận phải khác nhau và là thành viên của nhóm.";
    public const string SettlementNotAllowed = "Chỉ người trả, người nhận hoặc trưởng nhóm được ghi khoản trả lại.";
    public const string SettlementTitle = "Trả lại tiền";
    public static string NotifyGroupExpense(string actor, string title, string group) =>
        $"{actor} đã ghi khoản chi \"{title}\" trong nhóm \"{group}\".";
    public static string NotifyGroupSettlement(string actor, string group) => $"{actor} đã ghi một khoản trả lại trong nhóm \"{group}\".";
}
