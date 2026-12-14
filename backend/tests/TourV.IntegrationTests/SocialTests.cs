using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;
using TourV.Application.Abstractions;
using TourV.Application.Auth;
using TourV.Application.Common;
using TourV.Application.Social;
using TourV.Application.Users;
using TourV.Domain.Common;
using TourV.Domain.Places;
using TourV.Domain.Social;

namespace TourV.IntegrationTests;

/// <summary>TK03-TK06 and XH01-XH07 through the real API.</summary>
[Collection(ApiCollection.Name)]
public class SocialTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();

    private async Task<StoredImage> UploadAsync(TestUser user)
    {
        using var bmp = new SKBitmap(64, 48);
        bmp.Erase(SKColors.Green);
        using var img = SKImage.FromBitmap(bmp);
        var bytes = img.Encode(SKEncodedImageFormat.Jpeg, 90).ToArray();
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "file", "photo.jpg");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/media/images?folder=posts") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        return await _http.SendAsync(request).ReadAsync<StoredImage>();
    }

    [Fact]
    public async Task Posts_need_an_approved_place_images_are_served_and_hashtags_are_searchable()
    {
        var an = await factory.SignUpAsync(_http, "an.post@example.com", "An Nguyễn");
        var approved = await factory.AddPlaceAsync("Hồ Xuân Hương Thử");
        var pending = await factory.AddPlaceAsync("Quán Chưa Duyệt Thử", status: PlaceStatus.Pending);

        // no place / pending place -> 400
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", an, new CreatePostRequest("Hello", [], null, null))).ShouldBeStatus(400);
        var bad = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", an, new CreatePostRequest("Hello", [pending], null, null));
        bad.ShouldBeStatus(400);
        (await bad.JsonAsync()).GetProperty("errors").GetProperty("placeIds")[0].GetString().Should().Be("Chỉ gắn được địa điểm đã được duyệt.");
        // images must come from our upload endpoint
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", an,
            new CreatePostRequest("x", [approved], [new PostImageDto("https://evil.example.com/a.jpg", 1, 1)], null))).ShouldBeStatus(400);

        var image = await UploadAsync(an);
        image.Url.Should().StartWith("/media/posts/");
        (await _http.GetAsync(image.Url)).ShouldBeStatus(200);

        var post = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", an,
            new CreatePostRequest("Chiều nay ở #ĐàLạt, hồ rất đẹp #hoxuanhuong", [approved], [new PostImageDto(image.Url, image.Width, image.Height)],
                Visibility.Public)).ReadAsync<PostDto>();
        post.Places.Single().Name.Should().Be("Hồ Xuân Hương Thử");
        post.Hashtags.Should().BeEquivalentTo("ĐàLạt", "hoxuanhuong");
        post.IsMine.Should().BeTrue();

        var tags = await _http.GetFromJsonAsync<List<HashtagDto>>("/api/v1/hashtags?q=da", TestHelpers.Json);
        tags!.Should().Contain(t => t.Tag == "dalat");
        var byTag = await _http.GetFromJsonAsync<CursorPage<PostDto>>("/api/v1/hashtags/dalat/posts", TestHelpers.Json);
        byTag!.Items.Select(p => p.Id).Should().Contain(post.Id);
        var byPlace = await _http.GetFromJsonAsync<CursorPage<PostDto>>($"/api/v1/places/{approved}/posts", TestHelpers.Json);
        byPlace!.Items.Select(p => p.Id).Should().Contain(post.Id);
    }

    [Fact]
    public async Task Visibility_follow_feed_likes_comments_shares_and_notifications()
    {
        var binh = await factory.SignUpAsync(_http, "binh.feed@example.com", "Bình Trần");
        var chi = await factory.SignUpAsync(_http, "chi.feed@example.com", "Chi Lê");
        var dung = await factory.SignUpAsync(_http, "dung.feed@example.com", "Dũng Phạm");
        var place = await factory.AddPlaceAsync("Chợ Đêm Thử Feed");

        var publicPost = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", binh,
            new CreatePostRequest("Bài công khai", [place], null, Visibility.Public)).ReadAsync<PostDto>();
        var followersPost = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", binh,
            new CreatePostRequest("Chỉ người theo dõi", [place], null, Visibility.Followers)).ReadAsync<PostDto>();
        var privatePost = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", binh,
            new CreatePostRequest("Chỉ mình tôi", [place], null, Visibility.Private)).ReadAsync<PostDto>();

        // guests and non-followers only see the public post
        (await _http.GetAsync($"/api/v1/posts/{publicPost.Id}")).ShouldBeStatus(200);
        (await _http.GetAsync($"/api/v1/posts/{followersPost.Id}")).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{followersPost.Id}", chi)).ShouldBeStatus(404);

        // Chi follows Bình: followers-only becomes visible, private never
        var profile = await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{binh.Id}/follow", chi).ReadAsync<UserProfileDto>();
        profile.IsFollowing.Should().BeTrue();
        profile.FollowerCount.Should().Be(1);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{followersPost.Id}", chi)).ShouldBeStatus(200);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{privatePost.Id}", chi)).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{chi.Id}/follow", chi)).ShouldBeStatus(400);

        var chiFeed = await _http.SendAsync(HttpMethod.Get, "/api/v1/feed?limit=10", chi).ReadAsync<CursorPage<FeedItemDto>>();
        chiFeed.Items.Select(i => i.Post.Id).Should().Contain([publicPost.Id, followersPost.Id]).And.NotContain(privatePost.Id);

        // XH03: like twice is idempotent, unlike, comment + reply to reply (one level)
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{publicPost.Id}/like", chi).ReadAsync<PostDto>();
        var liked = await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{publicPost.Id}/like", chi).ReadAsync<PostDto>();
        liked.LikeCount.Should().Be(1);
        liked.LikedByMe.Should().BeTrue();

        var root = await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{publicPost.Id}/comments", chi,
            new CreateCommentRequest("Đẹp quá!", null)).ReadAsync<CommentDto>();
        var reply = await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{publicPost.Id}/comments", binh,
            new CreateCommentRequest("Cảm ơn bạn", root.Id)).ReadAsync<CommentDto>();
        var replyToReply = await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{publicPost.Id}/comments", dung,
            new CreateCommentRequest("Mình cũng thấy vậy", reply.Id)).ReadAsync<CommentDto>();
        replyToReply.ParentId.Should().Be(root.Id, "replies have only one level");
        var thread = await _http.GetFromJsonAsync<CursorPage<CommentDto>>($"/api/v1/posts/{publicPost.Id}/comments", TestHelpers.Json);
        thread!.Items.Single().Replies.Should().HaveCount(2);

        // XH03 share: Dũng follows Chi, Chi shares Bình's public post -> appears in Dũng's feed with "shared by"
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{chi.Id}/follow", dung).ReadAsync<UserProfileDto>();
        var shared = await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{publicPost.Id}/share", chi, new ShareRequest("Nên đi!", null))
            .ReadAsync<PostDto>();
        shared.ShareCount.Should().Be(1);
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{followersPost.Id}/share", chi, new ShareRequest(null, null))).ShouldBeStatus(404);
        var dungFeed = await _http.SendAsync(HttpMethod.Get, "/api/v1/feed", dung).ReadAsync<CursorPage<FeedItemDto>>();
        var item = dungFeed.Items.Single(i => i.SharedBy != null);
        item.Post.Id.Should().Be(publicPost.Id);
        item.SharedBy!.User.FullName.Should().Be("Chi Lê");

        // XH07: Bình received follow, like, comment and share notifications
        var notes = await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", binh).ReadAsync<CursorPage<NotificationDto>>();
        notes.Items.Select(n => n.Type).Should().Contain([NotificationType.Follow, NotificationType.Like, NotificationType.Comment, NotificationType.Share]);
        notes.Items.Should().Contain(n => n.Text == "Chi Lê đã thích bài viết của bạn.");
        // Chi got a reply notification from Bình's answer and from Dũng (attached to her root comment)
        var chiNotes = await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", chi).ReadAsync<CursorPage<NotificationDto>>();
        chiNotes.Items.Count(n => n.Type == NotificationType.Reply).Should().Be(2);

        var unread = await (await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications/unread-count", binh)).JsonAsync();
        unread.GetProperty("count").GetInt32().Should().BeGreaterThanOrEqualTo(4);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/notifications/read", binh, new MarkReadRequest(null))).ShouldBeStatus(204);
        (await (await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications/unread-count", binh)).JsonAsync())
            .GetProperty("count").GetInt32().Should().Be(0);

        // unlike and delete comment update the counters
        (await _http.SendAsync(HttpMethod.Delete, $"/api/v1/posts/{publicPost.Id}/like", chi).ReadAsync<PostDto>()).LikeCount.Should().Be(0);
        (await _http.SendAsync(HttpMethod.Delete, $"/api/v1/comments/{root.Id}", dung)).ShouldBeStatus(403);
        (await _http.SendAsync(HttpMethod.Delete, $"/api/v1/comments/{root.Id}", binh)).ShouldBeStatus(204); // post author may remove
        (await _http.GetFromJsonAsync<PostDto>($"/api/v1/posts/{publicPost.Id}", TestHelpers.Json))!.CommentCount.Should().Be(0);

        // XH06: report once, duplicate is refused
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/reports", dung,
            new CreateReportRequest(ReportTargetType.Post, publicPost.Id, ReportReason.Spam, null))).ShouldBeStatus(201);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/reports", dung,
            new CreateReportRequest(ReportTargetType.Post, publicPost.Id, ReportReason.Spam, null))).ShouldBeStatus(409);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/reports", dung,
            new CreateReportRequest(ReportTargetType.Post, publicPost.Id, ReportReason.Other, " "))).ShouldBeStatus(400);

        // XH05: search without accents
        var found = await _http.GetFromJsonAsync<List<UserSummaryDto>>("/api/v1/users?q=binh%20tran", TestHelpers.Json);
        found!.Select(u => u.Id).Should().Contain(binh.Id);
    }

    [Fact]
    public async Task Six_reactions_change_without_counting_twice_and_the_post_shows_the_most_given()
    {
        var giang = await factory.SignUpAsync(_http, "giang.react@example.com", "Giang Võ");
        var hoa = await factory.SignUpAsync(_http, "hoa.react@example.com", "Hoa Đỗ");
        var khang = await factory.SignUpAsync(_http, "khang.react@example.com", "Khang Lý");
        var place = await factory.AddPlaceAsync("Đồi Chè Thử Cảm Xúc");
        var post = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", giang,
            new CreatePostRequest("Đồi chè sáng sớm", [place], null, Visibility.Public)).ReadAsync<PostDto>();
        post.MyReaction.Should().BeNull();
        post.TopReactions.Should().BeEmpty();

        // a tap is a like; holding the button picks another reaction, which replaces it without counting twice
        var liked = await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{post.Id}/like", hoa).ReadAsync<PostDto>();
        liked.MyReaction.Should().Be(Reaction.Like);
        var loved = await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{post.Id}/like?reaction=love", hoa).ReadAsync<PostDto>();
        loved.LikeCount.Should().Be(1);
        loved.LikedByMe.Should().BeTrue();
        loved.MyReaction.Should().Be(Reaction.Love);
        loved.TopReactions.Should().Equal(Reaction.Love);

        var json = await (await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{post.Id}/like?reaction=surprised", khang)).JsonAsync();
        json.GetProperty("myReaction").GetString().Should().Be("surprised");
        json.GetProperty("likeCount").GetInt32().Should().Be(2);
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{post.Id}/like?reaction=99", khang)).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{post.Id}/like?reaction=haha", khang)).ShouldBeStatus(400);

        // the author sees both, the most given first; guests see the summary but no reaction of their own
        var seen = await _http.GetFromJsonAsync<PostDto>($"/api/v1/posts/{post.Id}", TestHelpers.Json);
        seen!.TopReactions.Should().Equal(Reaction.Love, Reaction.Surprised);
        seen.MyReaction.Should().BeNull();

        // one notification per person, worded after the first reaction
        var notes = await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", giang).ReadAsync<CursorPage<NotificationDto>>();
        notes.Items.Where(n => n.Type == NotificationType.Like).Select(n => n.Text).Should().BeEquivalentTo(
            "Hoa Đỗ đã thích bài viết của bạn.", "Khang Lý đã bày tỏ cảm xúc 😮 Bất ngờ về bài viết của bạn.");

        // taking a reaction back lowers the total
        var removed = await _http.SendAsync(HttpMethod.Delete, $"/api/v1/posts/{post.Id}/like", hoa).ReadAsync<PostDto>();
        removed.LikeCount.Should().Be(1);
        removed.MyReaction.Should().BeNull();
        removed.TopReactions.Should().Equal(Reaction.Surprised);
    }

    [Fact]
    public async Task Saved_posts_are_listed_last_saved_first_and_only_while_still_visible()
    {
        var lan = await factory.SignUpAsync(_http, "lan.save@example.com", "Lan Hồ");
        var minh = await factory.SignUpAsync(_http, "minh.save@example.com", "Minh Tạ");
        var place = await factory.AddPlaceAsync("Bãi Biển Thử Lưu Bài");
        async Task<PostDto> PostAsync(string text) => await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", lan,
            new CreatePostRequest(text, [place], null, Visibility.Public)).ReadAsync<PostDto>();
        var first = await PostAsync("Bình minh trên biển");
        var second = await PostAsync("Hải sản ngon, giá ổn");
        var third = await PostAsync("Hoàng hôn");
        var lansPrivate = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", lan,
            new CreatePostRequest("Riêng tư", [place], null, Visibility.Private)).ReadAsync<PostDto>();

        // guests cannot save; nobody can save a post they cannot see
        (await _http.PutAsync($"/api/v1/posts/{first.Id}/save", null)).ShouldBeStatus(401);
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{lansPrivate.Id}/save", minh)).ShouldBeStatus(404);

        var saved = await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{second.Id}/save", minh).ReadAsync<PostDto>();
        saved.SavedByMe.Should().BeTrue();
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{second.Id}/save", minh)).ShouldBeStatus(200); // twice is fine
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{first.Id}/save", minh).ReadAsync<PostDto>();
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{third.Id}/save", minh).ReadAsync<PostDto>();

        // last saved first, two per page
        var page1 = await _http.SendAsync(HttpMethod.Get, "/api/v1/me/saved-posts?limit=2", minh).ReadAsync<CursorPage<PostDto>>();
        page1.Items.Select(p => p.Id).Should().Equal(third.Id, first.Id);
        page1.Items.Should().OnlyContain(p => p.SavedByMe);
        page1.NextCursor.Should().NotBeNull();
        var page2 = await _http.SendAsync(HttpMethod.Get, $"/api/v1/me/saved-posts?limit=2&cursor={page1.NextCursor}", minh)
            .ReadAsync<CursorPage<PostDto>>();
        page2.Items.Select(p => p.Id).Should().Equal(second.Id);
        page2.NextCursor.Should().BeNull();

        // the list is private to its owner; the author is not told and does not see it as saved
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/me/saved-posts", lan).ReadAsync<CursorPage<PostDto>>()).Items.Should().BeEmpty();
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{second.Id}", lan).ReadAsync<PostDto>()).SavedByMe.Should().BeFalse();
        var notes = await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", lan).ReadAsync<CursorPage<NotificationDto>>();
        notes.Items.Should().BeEmpty();

        // made private or deleted by the author -> gone from the list; unsaving -> gone too
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{third.Id}", lan,
            new UpdatePostRequest("Hoàng hôn", Visibility.Private))).ShouldBeStatus(200);
        (await _http.SendAsync(HttpMethod.Delete, $"/api/v1/posts/{first.Id}", lan)).ShouldBeStatus(204);
        (await _http.SendAsync(HttpMethod.Delete, $"/api/v1/posts/{third.Id}/save", minh)).ShouldBeStatus(204);
        var left = await _http.SendAsync(HttpMethod.Get, "/api/v1/me/saved-posts", minh).ReadAsync<CursorPage<PostDto>>();
        left.Items.Select(p => p.Id).Should().Equal(second.Id);
        (await _http.SendAsync(HttpMethod.Delete, $"/api/v1/posts/{second.Id}/save", minh)).ShouldBeStatus(204);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{second.Id}", minh).ReadAsync<PostDto>()).SavedByMe.Should().BeFalse();
    }

    [Fact]
    public async Task Profile_reposts_follow_the_share_visibility_and_the_shared_post()
    {
        var oanh = await factory.SignUpAsync(_http, "oanh.repost@example.com", "Oanh Mai");
        var phuc = await factory.SignUpAsync(_http, "phuc.repost@example.com", "Phúc Lâm");
        var quan = await factory.SignUpAsync(_http, "quan.repost@example.com", "Quân Vũ");
        var place = await factory.AddPlaceAsync("Phố Cổ Thử Đăng Lại");
        async Task<PostDto> PostAsync(string text) => await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", oanh,
            new CreatePostRequest(text, [place], null, Visibility.Public)).ReadAsync<PostDto>();
        var a = await PostAsync("Đèn lồng buổi tối");
        var b = await PostAsync("Cao lầu ngon");
        var c = await PostAsync("Thuyền trên sông");

        // Phúc shares three posts: public with a note, followers only, private
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{a.Id}/share", phuc, new ShareRequest("Phải ghé!", Visibility.Public)).ReadAsync<PostDto>();
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{b.Id}/share", phuc, new ShareRequest(null, Visibility.Followers)).ReadAsync<PostDto>();
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{c.Id}/share", phuc, new ShareRequest(null, Visibility.Private)).ReadAsync<PostDto>();

        // the sharer sees all, newest first, with the share note
        var own = await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{phuc.Id}/shares", phuc).ReadAsync<CursorPage<FeedItemDto>>();
        own.Items.Select(i => i.Post.Id).Should().Equal(c.Id, b.Id, a.Id);
        own.Items.Should().OnlyContain(i => i.SharedBy!.User.Id == phuc.Id);
        own.Items[^1].SharedBy!.Content.Should().Be("Phải ghé!");

        // guests and non-followers: public share only; followers also see the followers-only share; private never
        var guest = await _http.GetFromJsonAsync<CursorPage<FeedItemDto>>($"/api/v1/users/{phuc.Id}/shares", TestHelpers.Json);
        guest!.Items.Select(i => i.Post.Id).Should().Equal(a.Id);
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{phuc.Id}/follow", quan).ReadAsync<UserProfileDto>();
        var follower = await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{phuc.Id}/shares", quan).ReadAsync<CursorPage<FeedItemDto>>();
        follower.Items.Select(i => i.Post.Id).Should().Equal(b.Id, a.Id);

        // paging by cursor
        var page1 = await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{phuc.Id}/shares?limit=2", phuc).ReadAsync<CursorPage<FeedItemDto>>();
        page1.Items.Should().HaveCount(2);
        var page2 = await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{phuc.Id}/shares?limit=2&cursor={page1.NextCursor}", phuc)
            .ReadAsync<CursorPage<FeedItemDto>>();
        page2.Items.Select(i => i.Post.Id).Should().Equal(a.Id);
        page2.NextCursor.Should().BeNull();

        // the author makes the post private or deletes it -> the repost disappears; the sharer can remove a repost
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{a.Id}", oanh, new UpdatePostRequest("Đèn lồng buổi tối", Visibility.Private)))
            .ShouldBeStatus(200);
        (await _http.SendAsync(HttpMethod.Delete, $"/api/v1/posts/{b.Id}", oanh)).ShouldBeStatus(204);
        var left = await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{phuc.Id}/shares", phuc).ReadAsync<CursorPage<FeedItemDto>>();
        left.Items.Select(i => i.Post.Id).Should().Equal(c.Id);
        (await _http.SendAsync(HttpMethod.Delete, $"/api/v1/shares/{left.Items[0].SharedBy!.ShareId}", phuc)).ShouldBeStatus(204);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{phuc.Id}/shares", phuc).ReadAsync<CursorPage<FeedItemDto>>()).Items.Should().BeEmpty();
    }

    [Fact]
    public async Task Realtime_notification_arrives_through_signalr()
    {
        var giang = await factory.SignUpAsync(_http, "giang.rt@example.com", "Giang Võ");
        var ha = await factory.SignUpAsync(_http, "ha.rt@example.com", "Hà Đỗ");

        var received = new TaskCompletionSource<NotificationPayload>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "hubs/notifications"), o =>
            {
                o.Transports = HttpTransportType.LongPolling;
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                o.AccessTokenProvider = () => Task.FromResult<string?>(giang.AccessToken);
            })
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(
                new System.Text.Json.Serialization.JsonStringEnumConverter()))
            .Build();
        connection.On<NotificationPayload>("notification", p => received.TrySetResult(p));
        await connection.StartAsync();

        await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{giang.Id}/follow", ha).ReadAsync<UserProfileDto>();
        var payload = await received.Task.WaitAsync(TimeSpan.FromSeconds(10));
        payload.Type.Should().Be(NotificationType.Follow);
        payload.Text.Should().Be("Hà Đỗ đã bắt đầu theo dõi bạn.");
    }

    [Fact]
    public async Task Forgot_and_change_password_profile_interests_privacy()
    {
        var user = await factory.SignUpAsync(_http, "khanh.acc@example.com", "Khánh Bùi");

        // TK03 forgot password (no account enumeration) + reset ends sessions
        (await _http.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest("nobody@example.com"))).ShouldBeStatus(200);
        (await _http.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest(user.Email))).ShouldBeStatus(200);
        var code = factory.Emails.LastCodeFor(user.Email);
        (await _http.PostAsJsonAsync("/api/v1/auth/reset-password", new ResetPasswordRequest(user.Email, code, "matkhaumoi1"))).ShouldBeStatus(204);
        (await _http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(user.Email, user.Password))).ShouldBeStatus(401);
        var login = await _http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(user.Email, "matkhaumoi1")).ReadAsync<AuthResponse>();
        var me = user with { AccessToken = login.AccessToken, Password = "matkhaumoi1" };

        // TK03 change password
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/me/change-password", me, new ChangePasswordRequest("sai12345", "khac12345"))).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/me/change-password", me, new ChangePasswordRequest("matkhaumoi1", "khac12345"))).ShouldBeStatus(204);
        (await _http.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(login.RefreshToken))).ShouldBeStatus(401);

        // TK04 profile + at least 3 interests
        var profile = await _http.SendAsync(HttpMethod.Get, "/api/v1/me/profile", me).ReadAsync<ProfileDto>();
        profile.NeedsInterests.Should().BeTrue();
        (await _http.SendAsync(HttpMethod.Put, "/api/v1/me/interests", me, new UpdateInterestsRequest([1, 2]))).ShouldBeStatus(400);
        profile = await _http.SendAsync(HttpMethod.Put, "/api/v1/me/interests", me, new UpdateInterestsRequest([1, 3, 7])).ReadAsync<ProfileDto>();
        profile.InterestTagIds.Should().Equal(1, 3, 7);
        profile.NeedsInterests.Should().BeFalse();
        profile = await _http.SendAsync(HttpMethod.Put, "/api/v1/me/profile", me,
            new UpdateProfileRequest("Khánh Bùi Văn", "Thích đi phượt", null)).ReadAsync<ProfileDto>();
        profile.Bio.Should().Be("Thích đi phượt");
        profile.PhoneNumber.Should().BeNull();

        // phone number: optional, changed or removed in "Sửa hồ sơ" without deleting the account, never on the public profile
        (await _http.SendAsync(HttpMethod.Put, "/api/v1/me/profile", me,
            new UpdateProfileRequest("Khánh Bùi Văn", null, null, "0123 456"))).ShouldBeStatus(400);
        profile = await _http.SendAsync(HttpMethod.Put, "/api/v1/me/profile", me,
            new UpdateProfileRequest("Khánh Bùi Văn", "Thích đi phượt", null, "0987.654.321")).ReadAsync<ProfileDto>();
        profile.PhoneNumber.Should().Be("0987654321");
        var other = await factory.SignUpAsync(_http, "nhin.profile@example.com");
        var publicProfile = await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{me.Id}", other);
        (await publicProfile.Content.ReadAsStringAsync()).Should().NotContain("0987654321");
        profile = await _http.SendAsync(HttpMethod.Put, "/api/v1/me/profile", me,
            new UpdateProfileRequest("Khánh Bùi Văn", "Thích đi phượt", null, "")).ReadAsync<ProfileDto>();
        profile.PhoneNumber.Should().BeNull();

        // TK05 privacy: not searchable, default visibility used for new posts
        await _http.SendAsync(HttpMethod.Put, "/api/v1/me/privacy", me,
            new PrivacyDto(Visibility.Followers, Visibility.Private, Visibility.Private, false)).ReadAsync<PrivacyDto>();
        (await _http.GetFromJsonAsync<List<UserSummaryDto>>("/api/v1/users?q=khanh%20bui", TestHelpers.Json))!.Should().BeEmpty();
        var place = await factory.AddPlaceAsync("Điểm Riêng Tư Thử");
        var post = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", me, new CreatePostRequest("Mặc định", [place], null, null))
            .ReadAsync<PostDto>();
        post.Visibility.Should().Be(Visibility.Followers);
    }

    [Fact]
    public async Task Deleting_an_account_removes_personal_data_and_anonymises_content()
    {
        var lan = await factory.SignUpAsync(_http, "lan.delete@example.com", "Lan Hồ");
        var minh = await factory.SignUpAsync(_http, "minh.keep@example.com", "Minh Tạ");
        var place = await factory.AddPlaceAsync("Điểm Xóa Tài Khoản");
        var post = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", lan, new CreatePostRequest("Bài của Lan", [place], null, Visibility.Public))
            .ReadAsync<PostDto>();
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{minh.Id}/follow", lan).ReadAsync<UserProfileDto>();
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{post.Id}/like", minh).ReadAsync<PostDto>();

        (await _http.SendAsync(HttpMethod.Post, "/api/v1/me/delete", lan, new DeleteAccountRequest("sai", false))).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/me/delete", lan, new DeleteAccountRequest(lan.Password, true))).ShouldBeStatus(204);

        (await _http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(lan.Email, lan.Password))).ShouldBeStatus(401);
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/me", lan)).ShouldBeStatus(401);
        (await _http.GetAsync($"/api/v1/users/{lan.Id}")).ShouldBeStatus(404);
        var minhProfile = await _http.GetFromJsonAsync<UserProfileDto>($"/api/v1/users/{minh.Id}", TestHelpers.Json);
        minhProfile!.FollowerCount.Should().Be(0);
        var kept = await _http.GetFromJsonAsync<PostDto>($"/api/v1/posts/{post.Id}", TestHelpers.Json);
        kept!.Author.FullName.Should().Be("Người dùng đã xóa");
        kept.Author.AvatarUrl.Should().BeNull();
        // the email can be used again for a new account
        (await _http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest("Lan Mới", lan.Email, "matkhau123"))).ShouldBeStatus(200);
    }
    [Fact]
    public async Task Friend_request_accept_decline_and_unfriend()
    {
        var an = await factory.SignUpAsync(_http, "an.friend@example.com", "An Bạn Bè");
        var binh = await factory.SignUpAsync(_http, "binh.friend@example.com", "Bình Bạn Bè");
        var cuong = await factory.SignUpAsync(_http, "cuong.friend@example.com", "Cường Bạn Bè");
        Task<UserProfileDto> Profile(TestUser viewer, TestUser of) =>
            _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{of.Id}", viewer).ReadAsync<UserProfileDto>();

        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{an.Id}/friend", an)).ShouldBeStatus(400);

        // An asks Bình
        var seenByAn = await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{binh.Id}/friend", an).ReadAsync<UserProfileDto>();
        seenByAn.Friend.Should().Be(FriendState.RequestSent);
        (await Profile(binh, an)).Friend.Should().Be(FriendState.RequestReceived);
        var requests = await _http.SendAsync(HttpMethod.Get, "/api/v1/me/friend-requests", binh).ReadAsync<FriendRequestsDto>();
        requests.Incoming.Should().ContainSingle().Which.User.Id.Should().Be(an.Id);
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/me/friend-requests", an).ReadAsync<FriendRequestsDto>())
            .Outgoing.Should().ContainSingle().Which.User.Id.Should().Be(binh.Id);
        var binhNotes = await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", binh).ReadAsync<CursorPage<NotificationDto>>();
        binhNotes.Items.Should().Contain(n => n.Type == NotificationType.FriendRequest && n.TargetId == an.Id);

        // Bình accepts (same call as asking): friends, and both follow each other
        var seenByBinh = await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{an.Id}/friend", binh).ReadAsync<UserProfileDto>();
        seenByBinh.Friend.Should().Be(FriendState.Friends);
        seenByBinh.FriendCount.Should().Be(1);
        seenByBinh.IsFollowing.Should().BeTrue();
        (await Profile(an, binh)).IsFollowing.Should().BeTrue();
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{an.Id}/friends", cuong).ReadAsync<List<UserSummaryDto>>())
            .Should().ContainSingle().Which.Id.Should().Be(binh.Id);
        var anNotes = await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", an).ReadAsync<CursorPage<NotificationDto>>();
        anNotes.Items.Should().Contain(n => n.Type == NotificationType.FriendAccepted && n.TargetId == binh.Id);

        // Cường asks An, An declines
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{an.Id}/friend", cuong).ReadAsync<UserProfileDto>();
        (await _http.SendAsync(HttpMethod.Delete, $"/api/v1/users/{cuong.Id}/friend", an).ReadAsync<UserProfileDto>()).Friend.Should().Be(FriendState.None);
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/me/friend-requests", cuong).ReadAsync<FriendRequestsDto>()).Outgoing.Should().BeEmpty();

        // An unfriends Bình: the follows stay (one-way follows are separate)
        var after = await _http.SendAsync(HttpMethod.Delete, $"/api/v1/users/{binh.Id}/friend", an).ReadAsync<UserProfileDto>();
        after.Friend.Should().Be(FriendState.None);
        after.FriendCount.Should().Be(0);
        after.IsFollowing.Should().BeTrue();
    }
    /// <summary>A minimal MP4 (ftyp, moov with mvhd + udta/©xyz location, mdat) of the given length in seconds.</summary>
    private static byte[] Mp4(uint seconds)
    {
        static byte[] Box(string type, params byte[][] payload)
        {
            var body = payload.SelectMany(p => p).ToArray();
            var box = new byte[8 + body.Length];
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
            System.Text.Encoding.Latin1.GetBytes(type).CopyTo(box, 4);
            body.CopyTo(box, 8);
            return box;
        }
        static byte[] U32(uint v) { var b = new byte[4]; System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(b, v); return b; }
        var mvhd = Box("mvhd", new byte[12], U32(1000), U32(seconds * 1000), new byte[80]);
        var udta = Box("udta", Box("©xyz", new byte[4], System.Text.Encoding.ASCII.GetBytes("+10.7714+106.7030/")));
        return [.. Box("ftyp", System.Text.Encoding.ASCII.GetBytes("isom"), new byte[4]), .. Box("moov", mvhd, udta), .. Box("mdat", new byte[64])];
    }

    private async Task<HttpResponseMessage> UploadVideoAsync(TestUser user, byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
        form.Add(file, "file", "clip.mp4");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/media/videos") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", user.AccessToken);
        return await _http.SendAsync(request);
    }

    [Fact]
    public async Task Videos_up_to_60_seconds_lose_their_location_and_can_be_posted()
    {
        var user = await factory.SignUpAsync(_http, "video.xh08@example.com");
        var place = await factory.AddPlaceAsync("Bãi Biển Quay Video");

        var video = await UploadVideoAsync(user, Mp4(45)).ReadAsync<StoredVideo>();
        video.DurationSeconds.Should().Be(45);
        video.Url.Should().StartWith("/media/videos/").And.EndWith(".mp4");
        var stored = await File.ReadAllBytesAsync(Path.Combine(ApiFactory.MediaDir, "videos", Path.GetFileName(video.Url)));
        System.Text.Encoding.Latin1.GetString(stored).Should().NotContain("10.7714", "the filming location is removed");
        (await _http.GetAsync(video.Url)).ShouldBeStatus(200);

        var tooLong = await UploadVideoAsync(user, Mp4(61));
        tooLong.ShouldBeStatus(400);
        (await tooLong.Content.ReadAsStringAsync()).Should().Contain("Video tối đa 60 giây.");
        (await UploadVideoAsync(user, System.Text.Encoding.ASCII.GetBytes("not a video"))).ShouldBeStatus(400);

        var post = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", user,
            new CreatePostRequest(null, [place], null, Visibility.Public, new PostVideoDto(video.Url, video.DurationSeconds, 1080, 1920))).ReadAsync<PostDto>();
        post.Video!.Url.Should().Be(video.Url);
        post.Video.DurationSeconds.Should().Be(45);
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", user,
            new CreatePostRequest("Video lạ", [place], null, Visibility.Public, new PostVideoDto("https://example.com/x.mp4", 10, 0, 0))))
            .ShouldBeStatus(400);
    }
    [Fact]
    public async Task Blocking_hides_both_sides_and_removes_follows_and_friendship()
    {
        var an = await factory.SignUpAsync(_http, "an.block@example.com", "An Người Chặn");
        var binh = await factory.SignUpAsync(_http, "binh.block@example.com", "Bình Bị Chặn");
        var chi = await factory.SignUpAsync(_http, "chi.block@example.com", "Chi Ở Giữa");
        var place = await factory.AddPlaceAsync("Quán Chặn Thử");
        var anPost = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", an, new CreatePostRequest("Bài của An", [place], null, Visibility.Public))
            .ReadAsync<PostDto>();
        var chiPost = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", chi, new CreatePostRequest("Bài của Chi", [place], null, Visibility.Public))
            .ReadAsync<PostDto>();
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{an.Id}/follow", binh).ReadAsync<UserProfileDto>();
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{an.Id}/friend", binh).ReadAsync<UserProfileDto>();
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{binh.Id}/friend", an).ReadAsync<UserProfileDto>();
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{chiPost.Id}/comments", binh, new CreateCommentRequest("Bình bình luận", null))
            .ReadAsync<CommentDto>();

        var blocked = await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{binh.Id}/block", an).ReadAsync<UserProfileDto>();
        blocked.IsBlocked.Should().BeTrue();
        blocked.Friend.Should().Be(FriendState.None, "friendship is removed");
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/me/blocks", an).ReadAsync<List<UserSummaryDto>>()).Select(u => u.Id).Should().Equal(binh.Id);

        // Bình no longer finds An, her profile, her posts; cannot follow or befriend her again
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{an.Id}", binh)).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{anPost.Id}", binh)).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{anPost.Id}/like", binh)).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{an.Id}/follow", binh)).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{an.Id}/friend", binh)).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Get, "/api/v1/users?q=An Người Chặn", binh).ReadAsync<List<UserSummaryDto>>()).Should().BeEmpty();
        var explore = await _http.SendAsync(HttpMethod.Get, "/api/v1/feed?mode=explore&limit=50", binh).ReadAsync<CursorPage<FeedItemDto>>();
        explore.Items.Should().NotContain(i => i.Post.Id == anPost.Id);

        // An does not see Bình's comment under Chi's post; Chi still does
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{chiPost.Id}/comments", an).ReadAsync<CursorPage<CommentDto>>()).Items.Should().BeEmpty();
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{chiPost.Id}/comments", chi).ReadAsync<CursorPage<CommentDto>>()).Items.Should().ContainSingle();

        // unblock: visible again, but the follow is not restored
        var unblocked = await _http.SendAsync(HttpMethod.Delete, $"/api/v1/users/{binh.Id}/block", an).ReadAsync<UserProfileDto>();
        unblocked.IsBlocked.Should().BeFalse();
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/users/{an.Id}", binh).ReadAsync<UserProfileDto>()).IsFollowing.Should().BeFalse();
        (await _http.SendAsync(HttpMethod.Put, $"/api/v1/users/{binh.Id}/block", binh)).ShouldBeStatus(400);
    }
    [Fact]
    public async Task Weather_tag_is_taken_from_the_place_forecast_and_the_author_can_edit_hide_or_drop_it()
    {
        var tam = await factory.SignUpAsync(_http, "tam.posttag@example.com", "Tâm Lê");
        var other = await factory.SignUpAsync(_http, "vy.posttag@example.com", "Vy Hồ");
        // own coordinates so no other test's cached forecast is used
        var place = await factory.AddPlaceAsync("Dinh Thử Thời Tiết", 10.4321, 106.1234);
        try
        {
            // no forecast (no OpenWeather key): the post is still published, without the tag
            var plain = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", tam,
                new CreatePostRequest("Trời đẹp", [place], null, Visibility.Public, AddWeather: true)).ReadAsync<PostDto>();
            plain.Weather.Should().BeNull();

            var now = DateTime.UtcNow;
            factory.Weather.Respond = (_, _) => Enumerable.Range(0, 8)
                .Select(h => new TourV.Application.Places.ForecastSlot(now.AddHours(h * 3), 31.46, 29, 33, "nắng nhẹ", "01d", 0.1, 70))
                .ToList();
            var noTag = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", tam,
                new CreatePostRequest("Không gắn thời tiết", [place], null, Visibility.Public)).ReadAsync<PostDto>();
            noTag.Weather.Should().BeNull("the tag is optional");

            var tagged = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", tam,
                new CreatePostRequest("Nắng đẹp ở dinh", [place], null, Visibility.Public, AddWeather: true)).ReadAsync<PostDto>();
            tagged.Weather.Should().BeEquivalentTo(new PostWeatherDto("01d", 31, "nắng nhẹ"), "the same rounded temperature as the place page");
            (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{tagged.Id}", other).ReadAsync<PostDto>()).Weather!.Icon.Should().Be("01d");

            // edit the text, keep the tag
            var edited = await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{tagged.Id}", tam,
                new UpdatePostRequest("Nắng đẹp ở dinh, đông khách", Visibility.Public)).ReadAsync<PostDto>();
            edited.Content.Should().Be("Nắng đẹp ở dinh, đông khách");
            edited.Weather.Should().NotBeNull();

            // hide the post (only me): others no longer see it, the author still does
            await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{tagged.Id}", tam,
                new UpdatePostRequest(edited.Content, Visibility.Private)).ReadAsync<PostDto>();
            (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{tagged.Id}", other)).ShouldBeStatus(404);
            (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{tagged.Id}", tam).ReadAsync<PostDto>()).Visibility.Should().Be(Visibility.Private);

            // drop the tag; only the author may edit
            var dropped = await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{tagged.Id}", tam,
                new UpdatePostRequest(edited.Content, Visibility.Public, KeepWeather: false)).ReadAsync<PostDto>();
            dropped.Weather.Should().BeNull();
            (await _http.SendAsync(HttpMethod.Put, $"/api/v1/posts/{tagged.Id}", other,
                new UpdatePostRequest("Sửa bài người khác", Visibility.Public))).ShouldBeStatus(403);
        }
        finally
        {
            factory.Weather.Respond = null;
        }
    }
}
