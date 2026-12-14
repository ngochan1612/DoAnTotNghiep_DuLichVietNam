namespace TourV.Application.Common;

/// <summary>Vietnamese messages of the group collaboration features decided on 2026-12-13: meetup pin, polls, checklist.</summary>
public static partial class Messages
{
    public const string MeetupTitleRequired = "Vui lòng nhập tên điểm hẹn.";
    public const string MeetupTimeInvalid = "Giờ hẹn không hợp lệ (không được ở quá khứ, tối đa 1 năm tới).";
    public const string PollNotFound = "Không tìm thấy bình chọn.";
    public const string PollQuestionRequired = "Vui lòng nhập câu hỏi bình chọn.";
    public const string PollOptionsInvalid = "Bình chọn cần từ 2 đến 6 lựa chọn khác nhau.";
    public const string PollOptionInvalid = "Lựa chọn không thuộc bình chọn này.";
    public const string PollClosed = "Bình chọn đã đóng, không bình chọn được nữa.";
    public const string PollManageNotAllowed = "Chỉ người tạo bình chọn hoặc trưởng nhóm được đóng, xóa bình chọn.";
    public const string ChecklistItemNotFound = "Không tìm thấy việc cần làm.";
    public const string ChecklistTitleRequired = "Vui lòng nhập việc cần làm.";
    public const string ChecklistEditNotAllowed = "Chỉ người thêm việc hoặc trưởng nhóm được sửa, xóa.";
    public const string ChecklistAssignNotAllowed = "Bạn chỉ nhận được việc chưa có người nhận, hoặc trả lại việc của mình.";
    public const string ChecklistAssigneeNotMember = "Người nhận việc phải là thành viên của nhóm.";
    public const string GroupMessageNotFound = "Không tìm thấy tin thảo luận.";
    public const string GroupMessageInvalid = "Nội dung thảo luận cần từ 1 đến 500 ký tự.";
    public const string GroupMessageDeleteNotAllowed = "Chỉ người viết hoặc trưởng nhóm được xóa tin này.";
    public static string NotifyGroupMeetup(string actor, string group) => $"{actor} đã ghim điểm hẹn mới trong nhóm \"{group}\".";
    public static string NotifyGroupPoll(string actor, string group, string question) =>
        $"{actor} tạo bình chọn trong nhóm \"{group}\": {question}";
}
