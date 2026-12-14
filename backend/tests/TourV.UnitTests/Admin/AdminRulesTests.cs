using FluentAssertions;
using FluentValidation;
using TourV.Application.Admin;
using TourV.Domain.Safety;
using TourV.Domain.Users;

namespace TourV.UnitTests.Admin;

/// <summary>QT01 daily series, QT02 admin lock, QT05 hotline form and 6-month check.</summary>
public class AdminRulesTests
{
    [Fact]
    public void Only_a_lock_until_the_end_of_time_is_an_admin_lock()
    {
        AccountLock.IsLockedByAdmin(null).Should().BeFalse();
        AccountLock.IsLockedByAdmin(DateTimeOffset.UtcNow.AddMinutes(5)).Should().BeFalse("wrong-password lockout");
        AccountLock.IsLockedByAdmin(AccountLock.Forever).Should().BeTrue();
        AccountLock.IsLockedByAdmin(DateTimeOffset.MaxValue).Should().BeTrue();
    }

    [Fact]
    public void Daily_series_has_one_point_per_local_day_including_empty_days()
    {
        var first = new DateOnly(2026, 11, 1);
        // 2026-11-01 17:30 UTC is already 2026-11-02 00:30 in Vietnam
        var users = new[] { new DateTime(2026, 11, 1, 3, 0, 0, DateTimeKind.Utc), new DateTime(2026, 11, 1, 17, 30, 0, DateTimeKind.Utc) };
        var posts = new[] { new DateTime(2026, 11, 3, 2, 0, 0, DateTimeKind.Utc) };
        var daily = AdminDashboardService.BuildDaily(first, 3, users, posts, []);

        daily.Should().HaveCount(3);
        daily[0].Should().Be(new DailyPoint(new DateOnly(2026, 11, 1), 1, 0, 0));
        daily[1].Should().Be(new DailyPoint(new DateOnly(2026, 11, 2), 1, 0, 0));
        daily[2].Should().Be(new DailyPoint(new DateOnly(2026, 11, 3), 0, 1, 0));
    }

    [Fact]
    public void P95_uses_the_nearest_rank()
    {
        var latencies = Enumerable.Range(1, 20).Select(i => (double)i * 100).ToList();
        AdminDashboardService.Percentile(latencies, 0.95).Should().Be(1900);
        AdminDashboardService.Percentile([700], 0.95).Should().Be(700);
        AdminDashboardService.Percentile([], 0.95).Should().Be(0);
    }

    [Fact]
    public void Numbers_are_flagged_when_not_checked_for_six_months()
    {
        var now = new DateTime(2026, 11, 25, 0, 0, 0, DateTimeKind.Utc);
        new Hotline { VerifiedAt = null }.NeedsReview(now).Should().BeTrue();
        new Hotline { VerifiedAt = now.AddDays(-30) }.NeedsReview(now).Should().BeFalse();
        new Hotline { VerifiedAt = now.AddDays(-200) }.NeedsReview(now).Should().BeTrue();
    }

    private static readonly IValidator<HotlineEditModel> Validator = new HotlineEditModelValidator();

    [Theory]
    [InlineData("112", true)]
    [InlineData("1900 1234", true)]
    [InlineData("+84 24 3825 1234", true)]
    [InlineData("024.3825.1234", true)]
    [InlineData("12", false)]
    [InlineData("abc", false)]
    [InlineData("0912345678901234567890", false)]
    public void Hotline_numbers_are_digits_with_simple_separators(string number, bool valid)
    {
        var m = new HotlineEditModel { Name = "Thử", Number = number, Type = HotlineType.Other };
        Validator.Validate(m).IsValid.Should().Be(valid);
    }

    [Fact]
    public void Tourism_hotlines_need_a_province_and_national_numbers_have_none()
    {
        Validator.Validate(new HotlineEditModel { Name = "Du lịch", Number = "0222000000", Type = HotlineType.ProvinceTourism })
            .Errors.Should().Contain(e => e.PropertyName == nameof(HotlineEditModel.ProvinceId));
        Validator.Validate(new HotlineEditModel { Name = "Quốc gia", Number = "113", Type = HotlineType.National, ProvinceId = 1 })
            .Errors.Should().Contain(e => e.PropertyName == nameof(HotlineEditModel.ProvinceId));
        Validator.Validate(new HotlineEditModel { Name = "Du lịch", Number = "0222000000", Type = HotlineType.ProvinceTourism, ProvinceId = 24 })
            .IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("https://bocongan.gov.vn/", true)]
    [InlineData("http://example.com/a", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("ftp://example.com", false)]
    [InlineData("not a url", false)]
    public void Sources_must_be_web_links(string url, bool valid)
    {
        var m = new HotlineEditModel { Name = "Thử", Number = "113", Type = HotlineType.National, SourceUrl = url };
        Validator.Validate(m).IsValid.Should().Be(valid);
    }
}
