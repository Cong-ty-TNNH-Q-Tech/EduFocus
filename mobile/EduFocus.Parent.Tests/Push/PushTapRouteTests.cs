using EduFocus.Parent.Core.Push;

namespace EduFocus.Parent.Tests.Push;

public sealed class PushTapRouteTests
{
    [Theory]
    [InlineData("daily_summary")]
    [InlineData("attention_alert")]
    [InlineData("blocked_attempt")]
    public void Report_types_open_reports_with_date(string type)
    {
        var created = PushTapRoute.TryCreate(type, "2026-11-17", out var route);

        Assert.True(created);
        Assert.Equal("//reports?date=2026-11-17", route);
    }

    [Theory]
    [InlineData("daily_summary", null)]
    [InlineData("attention_alert", "17/11/2026")]
    [InlineData("blocked_attempt", null)]
    [InlineData("daily_summary", "2026-13-01")]
    public void Report_types_still_open_reports_without_a_valid_date(string type, string? date)
    {
        var created = PushTapRoute.TryCreate(type, date, out var route);

        Assert.True(created);
        Assert.Equal("//reports", route);
    }

    [Theory]
    [InlineData("protection_off")]
    [InlineData("security_alert")]
    [InlineData("activity_alert")]
    public void Alert_types_open_relative_notifications_route(string type)
    {
        var created = PushTapRoute.TryCreate(type, "2026-11-17", out var route);

        Assert.True(created);
        Assert.Equal("notifications", route);
    }

    [Fact]
    public void Session_report_with_a_notification_id_opens_that_notification()
    {
        var notificationId = Guid.NewGuid();

        var created = PushTapRoute.TryCreate(
            "session_activity_report",
            "2026-11-17",
            notificationId.ToString("D"),
            out var route);

        Assert.True(created);
        Assert.Equal($"notifications?notification={notificationId:D}", route);
    }

    [Fact]
    public void Session_report_without_a_valid_notification_id_opens_notifications()
    {
        var created = PushTapRoute.TryCreate(
            "session_activity_report",
            "2026-11-17",
            "not-a-guid",
            out var route);

        Assert.True(created);
        Assert.Equal("notifications", route);
    }

    [Fact]
    public void Control_and_billing_types_open_remote_and_settings_tabs()
    {
        Assert.True(PushTapRoute.TryCreate("command_completed", null, out var commandRoute));
        Assert.Equal("//remote", commandRoute);

        Assert.True(PushTapRoute.TryCreate("subscription_updated", null, out var billingRoute));
        Assert.Equal("//settings", billingRoute);
    }

    [Theory]
    [InlineData("unknown_type")]
    [InlineData("")]
    [InlineData(null)]
    public void Unknown_types_are_ignored(string? type)
    {
        Assert.False(PushTapRoute.TryCreate(type, "2026-11-17", out var route));
        Assert.Null(route);
    }
}
