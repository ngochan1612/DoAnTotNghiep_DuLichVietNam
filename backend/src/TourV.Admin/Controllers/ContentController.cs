using Microsoft.AspNetCore.Mvc;
using TourV.Admin.Models;
using TourV.Application.Admin;

namespace TourV.Admin.Controllers;

/// <summary>QT08: posts, comments and reviews with search; hide or show again, remove reviews; warn the author from their page.</summary>
public sealed class ContentController(IContentAdminService content) : AdminControllerBase
{
    public async Task<IActionResult> Index([FromQuery] AdminContentQuery query, CancellationToken ct) =>
        View(new ContentListViewModel<AdminPostRow>(await content.PostsAsync(query, ct), query));

    public async Task<IActionResult> Comments([FromQuery] AdminContentQuery query, CancellationToken ct) =>
        View(new ContentListViewModel<AdminCommentRow>(await content.CommentsAsync(query, ct), query));

    public async Task<IActionResult> Reviews([FromQuery] AdminContentQuery query, CancellationToken ct) =>
        View(new ContentListViewModel<AdminReviewRow>(await content.ReviewsAsync(query, ct), query));

    [HttpPost]
    public async Task<IActionResult> SetPostHidden(Guid id, bool hidden, string? returnUrl, CancellationToken ct)
    {
        await RunAsync(() => content.SetPostHiddenAsync(CurrentUserId, id, hidden, ct),
            hidden ? "Đã ẩn bài viết và báo cho tác giả." : "Đã hiển thị lại bài viết và báo cho tác giả.");
        return BackTo(returnUrl, nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> SetCommentHidden(Guid id, bool hidden, string? returnUrl, CancellationToken ct)
    {
        await RunAsync(() => content.SetCommentHiddenAsync(CurrentUserId, id, hidden, ct),
            hidden ? "Đã ẩn bình luận và báo cho tác giả." : "Đã hiển thị lại bình luận và báo cho tác giả.");
        return BackTo(returnUrl, nameof(Comments));
    }

    [HttpPost]
    public async Task<IActionResult> RemoveReview(Guid id, string? returnUrl, CancellationToken ct)
    {
        await RunAsync(() => content.RemoveReviewAsync(CurrentUserId, id, ct), "Đã gỡ đánh giá, cập nhật điểm địa điểm và báo cho tác giả.");
        return BackTo(returnUrl, nameof(Reviews));
    }
}
