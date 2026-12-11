using System.Windows;

namespace EduFocus.WPF.Services;

public sealed record WindowViewportLayout(
    double Width,
    double Height,
    double MinWidth,
    double MinHeight,
    double Left,
    double Top,
    bool IsCompactWidth,
    bool IsCompactHeight);

/// <summary>
/// Clamps initial and minimum WPF window dimensions to the active monitor work
/// area in DIPs (#154) so 1366x768 @125%/150% and 1024x768 displays never clip
/// headers, footers, status messages or primary action buttons.
/// </summary>
public static class WindowViewportSizer
{
    public const double DefaultViewportMargin = 12.0;
    public const double DefaultCompactWidthThreshold = 960.0;
    public const double DefaultCompactHeightThreshold = 620.0;

    public static WindowViewportLayout Calculate(
        Rect workArea,
        double desiredWidth,
        double desiredHeight,
        double preferredMinWidth,
        double preferredMinHeight,
        Rect? ownerBounds = null,
        double margin = DefaultViewportMargin,
        double compactWidthThreshold = DefaultCompactWidthThreshold,
        double compactHeightThreshold = DefaultCompactHeightThreshold)
    {
        if (workArea.Width <= 0 || workArea.Height <= 0)
        {
            return new WindowViewportLayout(
                desiredWidth,
                desiredHeight,
                preferredMinWidth,
                preferredMinHeight,
                0,
                0,
                desiredWidth < compactWidthThreshold,
                desiredHeight < compactHeightThreshold);
        }

        var safeMarginX = workArea.Width > margin * 2 + 320 ? margin : 0;
        var safeMarginY = workArea.Height > margin * 2 + 240 ? margin : 0;

        var availableWidth = Math.Max(320, workArea.Width - safeMarginX * 2);
        var availableHeight = Math.Max(240, workArea.Height - safeMarginY * 2);

        if (availableWidth > workArea.Width)
            availableWidth = workArea.Width;
        if (availableHeight > workArea.Height)
            availableHeight = workArea.Height;

        var minWidth = Math.Min(preferredMinWidth, availableWidth);
        var minHeight = Math.Min(preferredMinHeight, availableHeight);

        var width = Math.Clamp(desiredWidth, minWidth, availableWidth);
        var height = Math.Clamp(desiredHeight, minHeight, availableHeight);

        double left;
        double top;
        if (ownerBounds is { Width: > 0, Height: > 0 } owner)
        {
            left = owner.Left + (owner.Width - width) / 2.0;
            top = owner.Top + (owner.Height - height) / 2.0;
        }
        else
        {
            left = workArea.Left + (workArea.Width - width) / 2.0;
            top = workArea.Top + (workArea.Height - height) / 2.0;
        }

        var maxLeft = Math.Max(workArea.Left, workArea.Right - width);
        var maxTop = Math.Max(workArea.Top, workArea.Bottom - height);
        left = Math.Clamp(left, workArea.Left, maxLeft);
        top = Math.Clamp(top, workArea.Top, maxTop);

        return new WindowViewportLayout(
            Math.Round(width),
            Math.Round(height),
            Math.Round(minWidth),
            Math.Round(minHeight),
            Math.Round(left),
            Math.Round(top),
            width < compactWidthThreshold,
            height < compactHeightThreshold);
    }

    public static WindowViewportLayout FitToWorkArea(
        Window window,
        double desiredWidth,
        double desiredHeight,
        double preferredMinWidth,
        double preferredMinHeight)
    {
        ArgumentNullException.ThrowIfNull(window);

        var workArea = SystemParameters.WorkArea;
        Rect? ownerBounds = window.Owner is { IsVisible: true, ActualWidth: > 0, ActualHeight: > 0 } owner
            ? new Rect(owner.Left, owner.Top, owner.ActualWidth, owner.ActualHeight)
            : null;

        var layout = Calculate(
            workArea,
            desiredWidth,
            desiredHeight,
            preferredMinWidth,
            preferredMinHeight,
            ownerBounds);

        window.MinWidth = layout.MinWidth;
        window.MinHeight = layout.MinHeight;
        window.Width = layout.Width;
        window.Height = layout.Height;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Left = layout.Left;
        window.Top = layout.Top;

        return layout;
    }
}
