using FluentAssertions;
using TourV.Application.Safety;
using TourV.Domain.Safety;

namespace TourV.UnitTests.Safety;

/// <summary>AT02 business rules.</summary>
public class SosRulesTests
{
    private static readonly DateTime Start = new(2026, 11, 22, 3, 15, 0, DateTimeKind.Utc); // 10:15 in Vietnam

    [Fact]
    public void Message_comes_from_the_fixed_template_with_name_time_map_link_and_battery()
    {
        var text = SosPolicy.BuildMessage("Lan Hồ", Start, 11.9404, 108.4583, 42, isLastKnown: false);
        text.Should().Be("[TourV SOS] Lan Hồ cần trợ giúp khẩn cấp lúc 10:15 22/11/2026. Vị trí: https://maps.google.com/?q=11.940400,108.458300. Pin: 42%.");
    }

    [Fact]
    public void Slow_gps_sends_the_last_known_position_with_its_time()
    {
        var text = SosPolicy.BuildMessage("Lan", Start, 10, 106, null, isLastKnown: true, recordedAtUtc: Start.AddMinutes(-7));
        text.Should().Contain("(vị trí đo lúc 10:08)").And.NotContain("Pin");
    }

    [Theory]
    [InlineData(80, 90)]
    [InlineData(15, 90)]
    [InlineData(14, 300)]
    [InlineData(null, 90)]
    public void Location_interval_is_1_to_2_minutes_and_5_minutes_under_15_percent(int? battery, int seconds)
    {
        SosPolicy.NextIntervalSeconds(battery).Should().Be(seconds);
    }

    [Fact]
    public void Event_lives_60_minutes_and_reminds_after_3_minutes_without_acknowledgement()
    {
        var sos = SosEvent.Start(Guid.NewGuid(), Start, offline: false);
        sos.ExpiresAt.Should().Be(Start.AddMinutes(60));
        sos.NeedsReminder(Start.AddMinutes(2)).Should().BeFalse();
        sos.NeedsReminder(Start.AddMinutes(3)).Should().BeTrue();

        sos.Acknowledge(Start.AddMinutes(1));
        sos.Status.Should().Be(SosStatus.Acknowledged);
        sos.NeedsReminder(Start.AddMinutes(5)).Should().BeFalse("someone saw it");
    }

    [Fact]
    public void Closed_events_stay_closed()
    {
        var sos = SosEvent.Start(Guid.NewGuid(), Start, false);
        sos.Close(SosStatus.Resolved, Start.AddMinutes(10));
        sos.Close(SosStatus.Expired, Start.AddMinutes(60));
        sos.Status.Should().Be(SosStatus.Resolved);
        sos.EndedAt.Should().Be(Start.AddMinutes(10));
        sos.Acknowledge(Start.AddMinutes(11));
        sos.Status.Should().Be(SosStatus.Resolved);
        sos.IsOpen.Should().BeFalse();
    }

    /// <summary>SOS Offline (chốt 05/12/2026): positions saved without network are kept when measured in the SOS window.</summary>
    [Theory]
    [InlineData(-59, true)]   // measured offline before an old event restarted on arrival
    [InlineData(-61, false)]  // older than the 60-minute window
    [InlineData(30, true)]
    [InlineData(41, true)]    // up to 2 minutes ahead of the server clock (phone clock drift)
    [InlineData(43, false)]   // in the future
    public void Late_positions_are_kept_only_inside_the_sos_window(int minutesFromStart, bool kept)
    {
        var now = Start.AddMinutes(40);
        SosPolicy.AcceptsLatePoint(Start, Start.AddMinutes(minutesFromStart), now).Should().Be(kept);
    }
}

public class EmergencyContactRulesTests
{
    [Theory]
    [InlineData("090 123-4567", "0901234567")]
    [InlineData("+84 90 123 4567", "+84901234567")]
    [InlineData("112", "112")]
    public void Phone_numbers_are_normalised(string input, string expected) =>
        EmergencyContactService.NormalizePhone(input).Should().Be(expected);

    [Theory]
    [InlineData("0901234567", true)]
    [InlineData("12", false)]
    [InlineData("abc0901234567", false)]
    [InlineData("+84 (90) 123.4567", true)]
    public void Phone_validation(string input, bool valid) => EmergencyContactService.IsValidPhone(input).Should().Be(valid);

    [Fact]
    public void Hotlines_not_checked_for_six_months_need_review()
    {
        var now = new DateTime(2026, 11, 22, 0, 0, 0, DateTimeKind.Utc);
        new Hotline { VerifiedAt = now.AddDays(-30) }.NeedsReview(now).Should().BeFalse();
        new Hotline { VerifiedAt = now.AddDays(-200) }.NeedsReview(now).Should().BeTrue();
        new Hotline { VerifiedAt = null }.NeedsReview(now).Should().BeTrue();
    }
}

/// <summary>AT04: remind at the time, alert the contacts 15 minutes later, only while the timer is running.</summary>
public class SafetyTimerRulesTests
{
    private static readonly DateTime Due = new(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Reminder_at_the_time_then_alert_after_the_grace_period()
    {
        var t = new TourV.Domain.Safety.SafetyTimer { DueAt = Due, Status = TourV.Domain.Safety.SafetyTimerStatus.Active };
        t.NeedsReminder(Due.AddMinutes(-1)).Should().BeFalse();
        t.NeedsReminder(Due).Should().BeTrue();
        t.NeedsAlert(Due.AddMinutes(14)).Should().BeFalse();
        t.NeedsAlert(Due.AddMinutes(TourV.Domain.Safety.SafetyTimer.GraceMinutes)).Should().BeTrue();

        t.RemindedAt = Due;
        t.NeedsReminder(Due.AddMinutes(1)).Should().BeFalse("reminded once");
        t.AlertedAt = Due.AddMinutes(15);
        t.NeedsAlert(Due.AddMinutes(30)).Should().BeFalse("alerted once");
    }

    [Fact]
    public void A_finished_timer_never_reminds_or_alerts()
    {
        foreach (var status in new[] { TourV.Domain.Safety.SafetyTimerStatus.CheckedIn, TourV.Domain.Safety.SafetyTimerStatus.Cancelled })
        {
            var t = new TourV.Domain.Safety.SafetyTimer { DueAt = Due, Status = status };
            t.NeedsReminder(Due.AddHours(1)).Should().BeFalse();
            t.NeedsAlert(Due.AddHours(1)).Should().BeFalse();
        }
    }
}
