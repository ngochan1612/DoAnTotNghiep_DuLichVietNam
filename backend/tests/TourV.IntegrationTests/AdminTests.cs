extern alias AdminSite;
using System.Net.Http.Json;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Identity;
using TourV.Domain.Users;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using TourV.Application.Admin;
using TourV.Application.Auth;
using TourV.Application.Common;
using TourV.Application.Places;
using TourV.Application.Safety;
using TourV.Application.Social;
using TourV.Domain.Common;
using TourV.Domain.Prices;
using TourV.Domain.Safety;
using TourV.Domain.Social;

namespace TourV.IntegrationTests;

/// <summary>QT01-QT05: the admin services (used by the MVC site) against the real database and API.</summary>
[Collection(ApiCollection.Name)]
public class AdminTests(ApiFactory factory)
{
    private readonly HttpClient _http = factory.CreateClient();

    private async Task<T> WithAsync<TService, T>(Func<TService, Task<T>> action) where TService : notnull
    {
        using var scope = factory.Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    private Task WithAsync<TService>(Func<TService, Task> action) where TService : notnull =>
        WithAsync<TService, bool>(async s => { await action(s); return true; });

    [Fact]
    public async Task Locked_accounts_cannot_sign_in_or_refresh_until_unlocked()
    {
        var admin = await factory.SignUpAsync(_http, "qt02.admin@example.com", "Quản Trị Thử");
        var user = await factory.SignUpAsync(_http, "qt02.user@example.com", "Khóa Thử");
        var other = await factory.SignUpAsync(_http, "qt02.other@example.com", "Cấp Quyền Thử");
        var session = await _http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(user.Email, user.Password)).ReadAsync<AuthResponse>();

        await WithAsync<IUserAdminService>(async svc =>
        {
            await svc.LockAsync(admin.Id, user.Id, default);
            (await svc.GetAsync(user.Id, default)).User.IsLocked.Should().BeTrue();
            (await svc.ListAsync(new AdminUserQuery { Filter = AdminUserFilter.Locked }, default)).Items.Should().Contain(u => u.Id == user.Id);
            (await svc.ListAsync(new AdminUserQuery { Q = "khoa thu" }, default)).Items.Should().ContainSingle(u => u.Id == user.Id);

            await svc.Invoking(s => s.LockAsync(admin.Id, admin.Id, default)).Should().ThrowAsync<AppException>().Where(e => e.Code == "cannot_lock_self");
            await svc.SetAdminAsync(admin.Id, other.Id, true, default);
            (await svc.GetAsync(other.Id, default)).User.IsAdmin.Should().BeTrue();
            await svc.Invoking(s => s.LockAsync(admin.Id, other.Id, default)).Should().ThrowAsync<AppException>().Where(e => e.Code == "cannot_lock_admin");
            await svc.Invoking(s => s.SetAdminAsync(other.Id, other.Id, false, default)).Should().ThrowAsync<AppException>()
                .Where(e => e.Code == "cannot_change_own_role");
            await svc.Invoking(s => s.SetAdminAsync(admin.Id, user.Id, true, default)).Should().ThrowAsync<AppException>().Where(e => e.Code == "user_locked");
            await svc.SetAdminAsync(admin.Id, other.Id, false, default);
        });

        var refused = await _http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(user.Email, user.Password));
        refused.ShouldBeStatus(403);
        (await refused.JsonAsync()).GetProperty("code").GetString().Should().Be("account_disabled");
        (await _http.PostAsJsonAsync("/api/v1/auth/refresh", new RefreshRequest(session.RefreshToken))).ShouldBeStatus(401);

        await WithAsync<IUserAdminService>(svc => svc.UnlockAsync(user.Id, default));
        (await _http.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(user.Email, user.Password))).ShouldBeStatus(200);
    }

    [Fact]
    public async Task Reported_content_is_hidden_or_dismissed_and_the_author_is_told()
    {
        var author = await factory.SignUpAsync(_http, "qt03.author@example.com", "Tác Giả Thử");
        var reporter = await factory.SignUpAsync(_http, "qt03.reporter@example.com", "Người Báo Thử");
        var admin = await factory.SignUpAsync(_http, "qt03.admin@example.com", "Kiểm Duyệt Thử");
        var place = await factory.AddPlaceAsync("Chợ Kiểm Duyệt Thử");

        var bad = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", author, new CreatePostRequest("Bán vé giả giá rẻ", [place], null, Visibility.Public))
            .ReadAsync<PostDto>();
        var fine = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", author, new CreatePostRequest("Chợ rất đẹp", [place], null, Visibility.Public))
            .ReadAsync<PostDto>();
        var comment = await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{fine.Id}/comments", author, new CreateCommentRequest("Spam spam", null))
            .ReadAsync<CommentDto>();
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/places/{place}/reviews/me", author, new UpsertReviewRequest(1, "Lừa đảo")).ReadAsync<ReviewDto>();
        var reviewId = (await _http.GetAsync($"/api/v1/places/{place}/reviews").ReadAsync<CursorPage<ReviewDto>>()).Items.Single().Id;

        foreach (var (type, id) in new[] { (ReportTargetType.Post, bad.Id), (ReportTargetType.Post, fine.Id), (ReportTargetType.Comment, comment.Id),
                     (ReportTargetType.Review, reviewId) })
            (await _http.SendAsync(HttpMethod.Post, "/api/v1/reports", reporter, new CreateReportRequest(type, id, ReportReason.Scam, "Lừa khách")))
                .ShouldBeStatus(201);

        var queue = await WithAsync<IModerationService, PagedResult<ReportedTarget>>(m => m.ReportsAsync(1, 50, default));
        var badRow = queue.Items.Single(r => r.TargetId == bad.Id);
        badRow.ReportCount.Should().Be(1);
        badRow.AuthorName.Should().Be("Tác Giả Thử");
        badRow.Preview.Should().Contain("vé giả");
        badRow.Reasons[ReportReason.Scam].Should().Be(1);
        queue.Items.Single(r => r.TargetId == comment.Id).Context.Should().Be("Chợ rất đẹp");

        await WithAsync<IModerationService>(async m =>
        {
            await m.ResolveAsync(admin.Id, ReportTargetType.Post, bad.Id, ModerationAction.Hide, null, default);
            await m.ResolveAsync(admin.Id, ReportTargetType.Post, fine.Id, ModerationAction.Dismiss, "Không vi phạm", default);
            await m.ResolveAsync(admin.Id, ReportTargetType.Comment, comment.Id, ModerationAction.Hide, null, default);
            await m.ResolveAsync(admin.Id, ReportTargetType.Review, reviewId, ModerationAction.Hide, null, default);
            await m.Invoking(x => x.ResolveAsync(admin.Id, ReportTargetType.Post, bad.Id, ModerationAction.Hide, null, default))
                .Should().ThrowAsync<AppException>("nothing is pending any more");
        });

        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{bad.Id}", reporter)).ShouldBeStatus(404);
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{fine.Id}", reporter)).ShouldBeStatus(200);
        var fineNow = await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{fine.Id}", reporter).ReadAsync<PostDto>();
        fineNow.CommentCount.Should().Be(0, "the hidden comment is not counted");
        (await _http.GetAsync($"/api/v1/posts/{fine.Id}/comments").ReadAsync<CursorPage<CommentDto>>()).Items.Should().BeEmpty();
        var detail = await _http.GetAsync($"/api/v1/places/{place}").ReadAsync<PlaceDetailDto>();
        detail.RatingCount.Should().Be(0, "the removed review no longer counts");

        var notes = await (await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", author)).JsonAsync();
        var texts = notes.GetProperty("items").EnumerateArray().Select(n => n.GetProperty("text").GetString()).ToList();
        texts.Should().Contain(Messages.ContentHiddenPost).And.Contain(Messages.ContentHiddenComment).And.Contain(Messages.ContentHiddenReview);
        (await WithAsync<IModerationService, PagedResult<ReportedTarget>>(m => m.ReportsAsync(1, 50, default)))
            .Items.Should().NotContain(r => r.TargetId == bad.Id || r.TargetId == fine.Id || r.TargetId == comment.Id || r.TargetId == reviewId);
    }

    [Fact]
    public async Task Flagged_prices_wait_for_an_admin_before_they_count()
    {
        const double lat = 21.0285, lng = 105.8542; // Hồ Hoàn Kiếm
        var user = await factory.SignUpAsync(_http, "qt03.price@example.com", "Báo Giá Thử");
        var place = await factory.AddPlaceAsync("Hồ Gươm Thử Kiểm Duyệt Giá", lat, lng, provinceId: 1);
        var url = $"/api/v1/places/{place}/prices";
        var today = DateTime.UtcNow.AddHours(7).ToString("yyyy-MM-dd");
        object Report(long price) => new { itemType = "drink", itemName = "Nước dừa", price, paidAt = today, latitude = lat, longitude = lng };

        foreach (var p in new long[] { 20_000, 25_000, 25_000, 30_000, 30_000 })
            await _http.SendAsync(HttpMethod.Post, url, user, Report(p)).ReadAsync<CreatePriceReportResult>();
        var rejected = await _http.SendAsync(HttpMethod.Post, url, user, Report(120_000)).ReadAsync<CreatePriceReportResult>();
        var approved = await _http.SendAsync(HttpMethod.Post, url, user, Report(90_000)).ReadAsync<CreatePriceReportResult>();
        rejected.PendingModeration.Should().BeTrue();
        approved.PendingModeration.Should().BeTrue();
        var pendingBoard = await _http.GetAsync(url).ReadAsync<PriceBoardDto>();
        pendingBoard.Stats.Single().Count.Should().Be(5);

        var queue = await WithAsync<IModerationService, PagedResult<PriceQueueRow>>(m => m.PricesAsync(1, 50, default));
        var row = queue.Items.Single(r => r.Id == rejected.Report.Id);
        row.Median.Should().Be(25_000);
        row.FlagReason.Should().NotBeNullOrEmpty();
        row.PlaceName.Should().Be("Hồ Gươm Thử Kiểm Duyệt Giá");

        await using var adminHost = new WebApplicationFactory<AdminSite::TourV.Admin.Controllers.ModerationController>()
            .WithWebHostBuilder(factory.ConfigureIsolatedSql);
        using var browser = adminHost.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        const string queueUrl = "/Moderation/Prices";
        (await browser.GetAsync(queueUrl)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        static string Token(string html)
        {
            var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
            match.Success.Should().BeTrue();
            return WebUtility.HtmlDecode(match.Groups[1].Value);
        }
        async Task<HttpResponseMessage> Login(TestUser account)
        {
            var login = await browser.GetStringAsync("/Account/Login");
            return await browser.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = account.Email, ["Password"] = account.Password, ["__RequestVerificationToken"] = Token(login)
            }));
        }
        (await Login(user)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await browser.GetAsync(queueUrl)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        var moderator = await factory.SignUpAsync(_http, "moderator@example.test", "Quản trị thử");
        await WithAsync<UserManager<User>>(async manager =>
        {
            var account = await manager.FindByIdAsync(moderator.Id.ToString());
            (await manager.AddToRoleAsync(account!, Roles.Admin)).Succeeded.Should().BeTrue();
        });
        (await Login(moderator)).StatusCode.Should().Be(HttpStatusCode.Redirect);
        foreach (var (id, approve) in new[] { (rejected.Report.Id, false), (approved.Report.Id, true) })
        {
            var page = await browser.GetStringAsync(queueUrl);
            page.Should().Contain(id.ToString());
            var response = await browser.PostAsync($"/Moderation/Price/{id}", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["approve"] = approve.ToString(), ["page"] = "1", ["__RequestVerificationToken"] = Token(page)
            }));
            response.StatusCode.Should().Be(HttpStatusCode.Redirect);
            (await browser.GetStringAsync(queueUrl)).Should().NotContain(id.ToString());
        }
        await WithAsync<IModerationService>(async m =>
        {
            await m.Invoking(x => x.ModeratePriceAsync(rejected.Report.Id, true, null, default)).Should().ThrowAsync<AppException>()
                .Where(e => e.Code == "price_moderated");
        });
        var board = await _http.GetAsync(url).ReadAsync<PriceBoardDto>();
        board.Stats.Single().Count.Should().Be(6, "5 + the approved one; the rejected one never counts");
        var stat = board.Stats.Single();
        (stat.Median, stat.P10, stat.P90).Should().Be((27500d, 22500d, 60000d));
        var cost = await _http.GetAsync("/api/v1/prices/estimate?people=2&services=3&servicePrice=27500&budget=90000")
            .ReadAsync<TripEstimate>();
        (cost.KnownMin, cost.KnownMax, cost.PerPersonMin, cost.BudgetStatus).Should().Be((82500L, 82500L, 41250L, "within"));
    }

    [Fact]
    public async Task Hotline_changes_bump_the_directory_version_and_unchecked_numbers_are_flagged()
    {
        var user = await factory.SignUpAsync(_http, "qt05.user@example.com", "Báo Số Sai Thử");
        var before = await _http.GetAsync("/api/v1/hotlines?provinceId=24").ReadAsync<HotlineDirectoryDto>();

        var id = await WithAsync<IHotlineAdminService, int>(async svc =>
        {
            await svc.Invoking(s => s.SaveAsync(new HotlineEditModel { Name = "Thiếu tỉnh", Number = "0222000000", Type = HotlineType.ProvinceTourism }, default))
                .Should().ThrowAsync<AppException>().Where(e => e.Errors!.ContainsKey("ProvinceId"));
            await svc.Invoking(s => s.SaveAsync(new HotlineEditModel { Name = "Sai số", Number = "abc", Type = HotlineType.Other }, default))
                .Should().ThrowAsync<AppException>().Where(e => e.Errors!.ContainsKey("Number"));
            await svc.Invoking(s => s.SaveAsync(new HotlineEditModel
                {
                    Name = "Nguồn sai", Number = "0222000000", Type = HotlineType.ProvinceTourism, ProvinceId = 24, SourceUrl = "javascript:alert(1)",
                }, default))
                .Should().ThrowAsync<AppException>().Where(e => e.Errors!.ContainsKey("SourceUrl"));
            return await svc.SaveAsync(new HotlineEditModel
            {
                Name = "Đường dây nóng du lịch (dữ liệu thử QT05)", Number = "0222  000 000", Type = HotlineType.ProvinceTourism, ProvinceId = 24,
                SourceUrl = "https://example.com/nguon",
            }, default);
        });

        // the same number twice in the same scope is refused; 112 cannot be hidden, the other national numbers can (04/12/2026)
        await WithAsync<IHotlineAdminService>(async svc =>
        {
            await svc.Invoking(s => s.SaveAsync(new HotlineEditModel
                {
                    Name = "Trùng số", Number = "0222 000 000", Type = HotlineType.ProvinceTourism, ProvinceId = 24, IsActive = true,
                }, default))
                .Should().ThrowAsync<AppException>().Where(e => e.Errors!.ContainsKey("Number"));
            var overview = await svc.ListAsync(new AdminHotlineQuery(), default);
            var general = overview.Items.First(h => h.Number == Hotline.GeneralEmergencyNumber);
            await svc.Invoking(s => s.SetActiveAsync(general.Id, false, default)).Should().ThrowAsync<AppException>();
            var other = overview.Items.FirstOrDefault(h => h.Type == HotlineType.National && h.Number != Hotline.GeneralEmergencyNumber);
            if (other is not null) await svc.SetActiveAsync(other.Id, false, default);
        });

        // the apps see a new version (no 304) with the new number
        var after = await _http.GetAsync($"/api/v1/hotlines?provinceId=24&version={before.Version}").ReadAsync<HotlineDirectoryDto>();
        after.Version.Should().BeGreaterThan(before.Version);
        after.Items.Should().NotContain(h => h.Id == id);

        var list = await WithAsync<IHotlineAdminService, HotlineAdminOverview>(s => s.ListAsync(new AdminHotlineQuery { ProvinceId = 24 }, default));
        list.Items.Single(h => h.Id == id).NeedsReview.Should().BeTrue("never checked");
        await WithAsync<IHotlineAdminService>(s => s.MarkVerifiedAsync(id, default));
        list = await WithAsync<IHotlineAdminService, HotlineAdminOverview>(s => s.ListAsync(new AdminHotlineQuery { ProvinceId = 24 }, default));
        list.Items.Single(h => h.Id == id).NeedsReview.Should().BeFalse();
        list.Version.Should().BeGreaterThan(after.Version);
        var published = await _http.GetAsync("/api/v1/hotlines?provinceId=24").ReadAsync<HotlineDirectoryDto>();
        published.Items.Should().Contain(h => h.Id == id && h.SourceCheckedOn != null);

        // a wrong-number report from the app goes to the admin
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/hotlines/{id}/reports", user, new ReportHotlineRequest("Gọi không được"))).ShouldBeStatus(204);
        var reports = await WithAsync<IHotlineAdminService, IReadOnlyList<HotlineReportRow>>(s => s.PendingReportsAsync(default));
        var report = reports.Single(r => r.HotlineId == id);
        report.Note.Should().Be("Gọi không được");
        report.ReporterName.Should().Be("Báo Số Sai Thử");
        await WithAsync<IHotlineAdminService>(s => s.ResolveReportAsync(report.Id, fixedIt: true, default));
        (await WithAsync<IHotlineAdminService, IReadOnlyList<HotlineReportRow>>(s => s.PendingReportsAsync(default)))
            .Should().NotContain(r => r.Id == report.Id);

        // deactivated numbers leave the directory
        await WithAsync<IHotlineAdminService>(s => s.SetActiveAsync(id, false, default));
        (await _http.GetAsync("/api/v1/hotlines?provinceId=24").ReadAsync<HotlineDirectoryDto>()).Items.Should().NotContain(h => h.Id == id);
    }

    [Fact]
    public async Task Dashboard_has_daily_series_and_safe_defaults()
    {
        await factory.SignUpAsync(_http, "qt01.user@example.com");
        var d = await WithAsync<IAdminDashboardService, DashboardDto>(s => s.GetAsync(7, default));
        d.Days.Should().Be(7);
        d.Daily.Should().HaveCount(7);
        d.Daily[^1].Date.Should().Be(VietnamTime.Today(TimeProvider.System));
        d.Daily[^1].NewUsers.Should().BeGreaterThan(0);
        d.Users.Should().BeGreaterThan(0);
        (await WithAsync<IAdminDashboardService, DashboardDto>(s => s.GetAsync(12345, default))).Days.Should().Be(30);
    }
    [Fact]
    public async Task Admin_manages_seasons_their_places_and_reports()
    {
        var place = await factory.AddPlaceAsync("Ruộng Bậc Thang Quản Trị", 21.86, 104.10, provinceId: 15, isOutdoor: true);
        // validation: name, province, months, URLs
        var bad = new SeasonEditModel { Name = "", ProvinceId = null, StartMonth = 13, SourceUrl = "ftp://x" };
        var error = await Assert.ThrowsAsync<AppException>(() => WithAsync<ISeasonAdminService, Guid>(s => s.SaveAsync(bad, CancellationToken.None)));
        error.Errors!.Keys.Should().Contain(["Name", "ProvinceId", "StartMonth", "SourceUrl"]);

        var id = await WithAsync<ISeasonAdminService, Guid>(s => s.SaveAsync(new SeasonEditModel
        {
            Name = "Mùa lúa chín quản trị", Kind = TourV.Domain.Seasons.SeasonKind.Harvest, ProvinceId = 15, StartMonth = 9, EndMonth = 10,
            SourceUrl = "https://example.org/mua-lua", MarkVerified = true,
        }, CancellationToken.None));
        var found = await WithAsync<ISeasonAdminService, IReadOnlyList<AdminSeasonPlace>>(s => s.SearchPlacesAsync(15, "ruong bac thang", CancellationToken.None));
        found.Should().Contain(p => p.Id == place);
        await WithAsync<ISeasonAdminService>(s => s.AddPlaceAsync(id, place, CancellationToken.None));
        await WithAsync<ISeasonAdminService>(s => s.AddPlaceAsync(id, place, CancellationToken.None)); // twice: no duplicate

        var detail = await WithAsync<ISeasonAdminService, AdminSeasonDetail>(s => s.GetAsync(id, CancellationToken.None));
        detail.Places.Should().ContainSingle().Which.Id.Should().Be(place);
        detail.Form.VerifiedAt.Should().NotBeNull();
        (await WithAsync<ISeasonAdminService, IReadOnlyList<AdminSeasonRow>>(s => s.ListAsync(new AdminSeasonQuery { Month = 10, ProvinceId = 15 }, CancellationToken.None)))
            .Should().Contain(r => r.Id == id && r.PlaceCount == 1);
        (await WithAsync<ISeasonAdminService, IReadOnlyList<AdminSeasonRow>>(s => s.ListAsync(new AdminSeasonQuery { Month = 3, ProvinceId = 15 }, CancellationToken.None)))
            .Should().NotContain(r => r.Id == id);

        await WithAsync<ISeasonAdminService>(s => s.SetActiveAsync(id, false, CancellationToken.None));
        (await _http.GetAsync($"/api/v1/seasons/{id}")).ShouldBeStatus(404);
        await WithAsync<ISeasonAdminService>(s => s.RemovePlaceAsync(id, place, CancellationToken.None));
        (await WithAsync<ISeasonAdminService, AdminSeasonDetail>(s => s.GetAsync(id, CancellationToken.None))).Places.Should().BeEmpty();
    }
    [Fact]
    public async Task Wrong_place_information_is_reported_and_handled_in_the_queue()
    {
        var user = await factory.SignUpAsync(_http, "bao.sai@example.com");
        var other = await factory.SignUpAsync(_http, "bao.sai2@example.com");
        var place = await factory.AddPlaceAsync("Quán Sai Giờ Mở Cửa");
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/places/{place}/info-reports", user,
            new CreatePlaceInfoReportRequest(TourV.Domain.Places.PlaceInfoField.OpeningHours, "Đóng cửa lúc 21:00, không phải 23:00"))).ShouldBeStatus(201);
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/places/{place}/info-reports", user,
            new CreatePlaceInfoReportRequest(TourV.Domain.Places.PlaceInfoField.OpeningHours, null))).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/places/{place}/info-reports", user,
            new CreatePlaceInfoReportRequest(TourV.Domain.Places.PlaceInfoField.Other, " "))).ShouldBeStatus(400);
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/places/{place}/info-reports", other,
            new CreatePlaceInfoReportRequest(TourV.Domain.Places.PlaceInfoField.OpeningHours, null))).ShouldBeStatus(201);

        var queue = await WithAsync<IPlaceInfoReportService, PagedResult<PlaceInfoQueueRow>>(s => s.PendingAsync(1, 50, CancellationToken.None));
        var row = queue.Items.First(r => r.PlaceId == place);
        row.SamePlaceReports.Should().Be(2);
        await WithAsync<IPlaceInfoReportService>(s => s.ResolveAsync(row.Id, fixedIt: true, CancellationToken.None));
        (await WithAsync<IPlaceInfoReportService, PagedResult<PlaceInfoQueueRow>>(s => s.PendingAsync(1, 50, CancellationToken.None)))
            .Items.Should().NotContain(r => r.PlaceId == place, "both reports of the same field are closed");
        // once handled, the same user can report again later
        (await _http.SendAsync(HttpMethod.Post, $"/api/v1/places/{place}/info-reports", user,
            new CreatePlaceInfoReportRequest(TourV.Domain.Places.PlaceInfoField.OpeningHours, null))).ShouldBeStatus(201);
    }

    [Fact]
    public async Task Admin_lists_content_hides_and_restores_it_and_warns_the_author()
    {
        var author = await factory.SignUpAsync(_http, "qt08.author@example.com", "Tác Giả Nội Dung");
        var reader = await factory.SignUpAsync(_http, "qt08.reader@example.com", "Người Đọc Nội Dung");
        var admin = await factory.SignUpAsync(_http, "qt08.admin@example.com", "Quản Trị Nội Dung");
        var place = await factory.AddPlaceAsync("Bến Thuyền Nội Dung");

        var post = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", author,
            new CreatePostRequest("Quảng cáo tour giá sốc qt08", [place], null, Visibility.Public)).ReadAsync<PostDto>();
        var secret = await _http.SendAsync(HttpMethod.Post, "/api/v1/posts", author,
            new CreatePostRequest("Nhật ký riêng qt08", [place], null, Visibility.Private)).ReadAsync<PostDto>();
        var top = await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{post.Id}/comments", reader, new CreateCommentRequest("Hỏi giá qt08", null))
            .ReadAsync<CommentDto>();
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{post.Id}/comments", author, new CreateCommentRequest("Inbox nhé qt08", top.Id))
            .ReadAsync<CommentDto>();
        await _http.SendAsync(HttpMethod.Post, $"/api/v1/posts/{secret.Id}/comments", author, new CreateCommentRequest("Ghi chú qt08", null))
            .ReadAsync<CommentDto>();
        await _http.SendAsync(HttpMethod.Put, $"/api/v1/places/{place}/reviews/me", author, new UpsertReviewRequest(1, "Tệ qt08")).ReadAsync<ReviewDto>();
        (await _http.SendAsync(HttpMethod.Post, "/api/v1/reports", reader,
            new CreateReportRequest(ReportTargetType.Post, post.Id, ReportReason.Spam, null))).ShouldBeStatus(201);

        // lists: search by text or author name, never private posts or their comments
        var posts = await WithAsync<IContentAdminService, PagedResult<AdminPostRow>>(s => s.PostsAsync(new AdminContentQuery { Q = "qt08" }, default));
        posts.Items.Should().ContainSingle().Which.Id.Should().Be(post.Id);
        posts.Items[0].Places.Should().Equal("Bến Thuyền Nội Dung");
        posts.Items[0].PendingReports.Should().Be(1);
        (await WithAsync<IContentAdminService, PagedResult<AdminPostRow>>(s => s.PostsAsync(new AdminContentQuery { Q = "tac gia noi dung" }, default)))
            .Items.Select(p => p.Id).Should().Equal(post.Id);
        (await WithAsync<IContentAdminService, PagedResult<AdminPostRow>>(s => s.PostsAsync(new AdminContentQuery { Filter = ContentFilter.Reported }, default)))
            .Items.Should().Contain(p => p.Id == post.Id);
        var comments = await WithAsync<IContentAdminService, PagedResult<AdminCommentRow>>(s =>
            s.CommentsAsync(new AdminContentQuery { Q = "qt08" }, default));
        comments.Items.Select(c => c.Content).Should().BeEquivalentTo(["Hỏi giá qt08", "Inbox nhé qt08"]);
        comments.Items.Single(c => c.IsReply).PostPreview.Should().Contain("giá sốc");
        var review = (await WithAsync<IContentAdminService, PagedResult<AdminReviewRow>>(s =>
            s.ReviewsAsync(new AdminContentQuery { Q = "ben thuyen noi dung" }, default))).Items.Should().ContainSingle().Subject;
        review.Rating.Should().Be(1);

        await WithAsync<IContentAdminService>(async s =>
        {
            await s.Invoking(x => x.SetPostHiddenAsync(admin.Id, secret.Id, true, default)).Should().ThrowAsync<AppException>("private posts are off limits");
            await s.SetPostHiddenAsync(admin.Id, post.Id, true, default);
            await s.SetPostHiddenAsync(admin.Id, post.Id, true, default); // twice: nothing more happens
            await s.SetCommentHiddenAsync(admin.Id, top.Id, true, default);
        });
        (await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{post.Id}", reader)).ShouldBeStatus(404);
        (await WithAsync<IModerationService, PagedResult<ReportedTarget>>(m => m.ReportsAsync(1, 50, default)))
            .Items.Should().NotContain(r => r.TargetId == post.Id, "hiding closes the pending reports");
        (await WithAsync<IContentAdminService, PagedResult<AdminPostRow>>(s => s.PostsAsync(new AdminContentQuery { Filter = ContentFilter.Hidden, Q = "qt08" }, default)))
            .Items.Should().ContainSingle(p => p.Id == post.Id && p.Comments == 0, "the hidden comment takes its reply with it");

        await WithAsync<IContentAdminService>(async s =>
        {
            await s.SetPostHiddenAsync(admin.Id, post.Id, false, default);
            await s.SetCommentHiddenAsync(admin.Id, top.Id, false, default);
            await s.RemoveReviewAsync(admin.Id, review.Id, default);
        });
        var back = await _http.SendAsync(HttpMethod.Get, $"/api/v1/posts/{post.Id}", reader).ReadAsync<PostDto>();
        back.CommentCount.Should().Be(2);
        (await _http.GetAsync($"/api/v1/places/{place}").ReadAsync<PlaceDetailDto>()).RatingCount.Should().Be(0);

        // warnings: notified, counted, the third one suggests a lock
        await WithAsync<IUserAdminService>(async s =>
        {
            await s.WarnAsync(admin.Id, author.Id, ReportReason.Spam, "Đừng đăng quảng cáo tour.", default);
            await s.WarnAsync(admin.Id, author.Id, ReportReason.Scam, null, default);
            (await s.GetAsync(author.Id, default)).SuggestLock.Should().BeFalse();
            await s.WarnAsync(admin.Id, author.Id, ReportReason.Spam, "  ", default);
            var detail = await s.GetAsync(author.Id, default);
            detail.User.Warnings.Should().Be(3);
            detail.SuggestLock.Should().BeTrue();
            detail.Warnings.Should().HaveCount(3);
            detail.Warnings.Should().Contain(w => w.Note == "Đừng đăng quảng cáo tour." && w.AdminName == "Quản Trị Nội Dung");
            await s.Invoking(x => x.WarnAsync(admin.Id, admin.Id, ReportReason.Spam, null, default)).Should().ThrowAsync<AppException>()
                .Where(e => e.Code == "cannot_warn_self");
            await s.Invoking(x => x.WarnAsync(admin.Id, reader.Id, ReportReason.Other, new string('x', 301), default)).Should().ThrowAsync<AppException>();
        });

        var notes = await (await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", author)).JsonAsync();
        var texts = notes.GetProperty("items").EnumerateArray().Select(n => n.GetProperty("text").GetString()).ToList();
        texts.Should().Contain(Messages.ContentHiddenPost).And.Contain(Messages.ContentRestoredPost).And.Contain(Messages.ContentHiddenReview)
            .And.Contain(Messages.AccountWarned(ReportReason.Spam, "Đừng đăng quảng cáo tour."));
        texts.Count(t => t == Messages.ContentHiddenPost).Should().Be(1);
        var readerNotes = await (await _http.SendAsync(HttpMethod.Get, "/api/v1/notifications", reader)).JsonAsync();
        readerNotes.GetProperty("items").EnumerateArray()
            .Select(n => n.GetProperty("text").GetString()).Should().Contain(Messages.ContentHiddenComment).And.Contain(Messages.ContentRestoredComment);
    }
}
