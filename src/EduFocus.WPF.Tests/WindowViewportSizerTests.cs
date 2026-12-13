using System.Windows;
using EduFocus.WPF.Services;
using FluentAssertions;

namespace EduFocus.WPF.Tests;

public sealed class WindowViewportSizerTests
{
    public static TheoryData<string, double, double> DisplayConfigurations => new()
    {
        // 1024x768 @100% (minus 40 DIP taskbar)
        { "1024x768@100%", 1024, 728 },
        // 1366x768 @100% (minus 40 DIP taskbar)
        { "1366x768@100%", 1366, 728 },
        // 1366x768 @125% -> 1092.8 x 614.4 DIPs (minus 40 DIP taskbar = 574.4)
        { "1366x768@125%", 1092, 574 },
        // 1366x768 @150% -> 910.6 x 512.0 DIPs (minus 40 DIP taskbar = 472.0)
        { "1366x768@150%", 910, 472 },
        // 1920x1080 @150% -> 1280 x 720 DIPs (minus 40 DIP taskbar = 680)
        { "1920x1080@150%", 1280, 680 },
    };

    [Theory]
    [MemberData(nameof(DisplayConfigurations))]
    public void Onboarding_main_and_parent_windows_fit_strictly_inside_work_area(
        string profile,
        double workWidth,
        double workHeight)
    {
        var workArea = new Rect(0, 0, workWidth, workHeight);

        var onboarding = WindowViewportSizer.Calculate(
            workArea,
            desiredWidth: 980,
            desiredHeight: 700,
            preferredMinWidth: 780,
            preferredMinHeight: 500);
        var main = WindowViewportSizer.Calculate(
            workArea,
            desiredWidth: 1120,
            desiredHeight: 740,
            preferredMinWidth: 840,
            preferredMinHeight: 520);
        var parent = WindowViewportSizer.Calculate(
            workArea,
            desiredWidth: 1080,
            desiredHeight: 720,
            preferredMinWidth: 860,
            preferredMinHeight: 520);

        foreach (var layout in new[] { onboarding, main, parent })
        {
            layout.Width.Should().BeLessThanOrEqualTo(workArea.Width, because: profile);
            layout.Height.Should().BeLessThanOrEqualTo(workArea.Height, because: profile);
            layout.MinWidth.Should().BeLessThanOrEqualTo(layout.Width, because: profile);
            layout.MinHeight.Should().BeLessThanOrEqualTo(layout.Height, because: profile);
            layout.Left.Should().BeGreaterThanOrEqualTo(workArea.Left, because: profile);
            layout.Top.Should().BeGreaterThanOrEqualTo(workArea.Top, because: profile);
            (layout.Left + layout.Width).Should().BeLessThanOrEqualTo(workArea.Right, because: profile);
            (layout.Top + layout.Height).Should().BeLessThanOrEqualTo(workArea.Bottom, because: profile);
        }
    }

    [Fact]
    public void Child_window_centered_over_edge_owner_is_clamped_back_into_work_area()
    {
        var workArea = new Rect(0, 0, 1092, 574);
        var ownerNearBottomRight = new Rect(700, 350, 500, 400);

        var layout = WindowViewportSizer.Calculate(
            workArea,
            desiredWidth: 1080,
            desiredHeight: 720,
            preferredMinWidth: 860,
            preferredMinHeight: 520,
            ownerBounds: ownerNearBottomRight);

        layout.Left.Should().BeGreaterThanOrEqualTo(workArea.Left);
        layout.Top.Should().BeGreaterThanOrEqualTo(workArea.Top);
        (layout.Left + layout.Width).Should().BeLessThanOrEqualTo(workArea.Right);
        (layout.Top + layout.Height).Should().BeLessThanOrEqualTo(workArea.Bottom);
        layout.IsCompactHeight.Should().BeTrue();
    }

    [Theory]
    [InlineData(1920, 0, 1920, 1040)]
    [InlineData(-1920, 0, 1920, 1040)]
    [InlineData(0, -1080, 1920, 1040)]
    public void Child_dialogs_center_on_secondary_monitors_including_negative_coordinates(
        double monitorLeft,
        double monitorTop,
        double monitorWidth,
        double monitorHeight)
    {
        var secondaryWorkArea = new Rect(monitorLeft, monitorTop, monitorWidth, monitorHeight);
        var ownerOnSecondary = new Rect(monitorLeft + 160, monitorTop + 80, 1120, 740);

        var parentLayout = WindowViewportSizer.Calculate(
            secondaryWorkArea,
            desiredWidth: 1080,
            desiredHeight: 720,
            preferredMinWidth: 860,
            preferredMinHeight: 520,
            ownerBounds: ownerOnSecondary);

        parentLayout.Left.Should().Be(monitorLeft + 180);
        parentLayout.Top.Should().Be(monitorTop + 90);
        parentLayout.Left.Should().BeGreaterThanOrEqualTo(secondaryWorkArea.Left);
        (parentLayout.Left + parentLayout.Width).Should().BeLessThanOrEqualTo(secondaryWorkArea.Right);
    }

    [Fact]
    public void ResolveOwnerBounds_uses_monitor_work_area_when_owner_is_maximized_and_null_when_minimized()
    {
        var secondaryWorkArea = new Rect(1920, 0, 1920, 1040);

        // WPF leaves Left/Top at the pre-maximized restore position (e.g. 2400, 320)
        // while ActualWidth/ActualHeight report the maximized 1936x1056 frame.
        var maximizedBounds = WindowViewportSizer.ResolveOwnerBounds(
            secondaryWorkArea,
            ownerIsVisible: true,
            ownerWindowState: WindowState.Maximized,
            ownerLeft: 2400,
            ownerTop: 320,
            ownerActualWidth: 1936,
            ownerActualHeight: 1056);

        maximizedBounds.Should().Be(secondaryWorkArea);

        var centeredDialog = WindowViewportSizer.Calculate(
            secondaryWorkArea,
            desiredWidth: 860,
            desiredHeight: 680,
            preferredMinWidth: 640,
            preferredMinHeight: 480,
            ownerBounds: maximizedBounds);

        centeredDialog.Left.Should().Be(1920 + (1920 - 860) / 2);
        centeredDialog.Top.Should().Be((1040 - 680) / 2);

        var minimizedBounds = WindowViewportSizer.ResolveOwnerBounds(
            secondaryWorkArea,
            ownerIsVisible: true,
            ownerWindowState: WindowState.Minimized,
            ownerLeft: -32000,
            ownerTop: -32000,
            ownerActualWidth: 1120,
            ownerActualHeight: 740);

        minimizedBounds.Should().BeNull();
    }

    [Fact]
    public void ConvertPhysicalRectToDip_scales_high_dpi_secondary_monitor_work_area_accurately()
    {
        // Secondary 2560x1440 monitor at 125% DPI positioned at physical X=1920..4480, Y=0..1380.
        var dipRect = WindowViewportSizer.ConvertPhysicalRectToDip(
            leftPx: 1920,
            topPx: 0,
            rightPx: 4480,
            bottomPx: 1380,
            dpiScaleX: 1.25,
            dpiScaleY: 1.25);

        dipRect.Left.Should().BeApproximately(1536, 0.01);
        dipRect.Top.Should().BeApproximately(0, 0.01);
        dipRect.Width.Should().BeApproximately(2048, 0.01);
        dipRect.Height.Should().BeApproximately(1104, 0.01);
    }
}
