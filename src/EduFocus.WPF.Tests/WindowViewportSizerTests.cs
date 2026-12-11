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
}
