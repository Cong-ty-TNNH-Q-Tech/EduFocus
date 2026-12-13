using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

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
/// area in DIPs (#154, #226) so 1366x768 @125%/150%, 1024x768, multi-monitor
/// secondary displays, and maximized owner windows always center accurately
/// without clipping headers, footers, status messages or primary action buttons.
/// </summary>
public static class WindowViewportSizer
{
    public const double DefaultViewportMargin = 12.0;
    public const double DefaultCompactWidthThreshold = 960.0;
    public const double DefaultCompactHeightThreshold = 620.0;
    private const uint MonitorDefaultToNearest = 2;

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

    public static Rect? ResolveOwnerBounds(
        Rect workArea,
        bool ownerIsVisible,
        WindowState ownerWindowState,
        double ownerLeft,
        double ownerTop,
        double ownerActualWidth,
        double ownerActualHeight)
    {
        if (!ownerIsVisible
            || ownerWindowState == WindowState.Minimized
            || ownerActualWidth <= 0
            || ownerActualHeight <= 0
            || double.IsNaN(ownerLeft)
            || double.IsNaN(ownerTop))
        {
            return null;
        }

        // In WPF, Window.Left and Window.Top retain the pre-maximized restore
        // position while ActualWidth/ActualHeight reflect the maximized monitor
        // dimensions (#226). Center directly against the resolved monitor work area.
        if (ownerWindowState == WindowState.Maximized && workArea is { Width: > 0, Height: > 0 })
        {
            return workArea;
        }

        return new Rect(ownerLeft, ownerTop, ownerActualWidth, ownerActualHeight);
    }

    public static Rect ConvertPhysicalRectToDip(
        int leftPx,
        int topPx,
        int rightPx,
        int bottomPx,
        Matrix transformFromDevice)
    {
        var topLeft = transformFromDevice.Transform(new Point(leftPx, topPx));
        var bottomRight = transformFromDevice.Transform(new Point(rightPx, bottomPx));
        var width = Math.Max(0, bottomRight.X - topLeft.X);
        var height = Math.Max(0, bottomRight.Y - topLeft.Y);
        return new Rect(topLeft.X, topLeft.Y, width, height);
    }

    public static Rect ConvertPhysicalRectToDip(
        int leftPx,
        int topPx,
        int rightPx,
        int bottomPx,
        double dpiScaleX,
        double dpiScaleY)
    {
        var scaleX = dpiScaleX > 0 ? dpiScaleX : 1.0;
        var scaleY = dpiScaleY > 0 ? dpiScaleY : 1.0;
        return ConvertPhysicalRectToDip(
            leftPx,
            topPx,
            rightPx,
            bottomPx,
            new Matrix(1.0 / scaleX, 0, 0, 1.0 / scaleY, 0, 0));
    }

    public static WindowViewportLayout FitToWorkArea(
        Window window,
        double desiredWidth,
        double desiredHeight,
        double preferredMinWidth,
        double preferredMinHeight)
    {
        ArgumentNullException.ThrowIfNull(window);

        var workArea = ResolveMonitorWorkAreaInDips(window);
        Rect? ownerBounds = window.Owner is { } owner
            ? ResolveOwnerBounds(
                workArea,
                owner.IsVisible,
                owner.WindowState,
                owner.Left,
                owner.Top,
                owner.ActualWidth,
                owner.ActualHeight)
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

    private static Rect ResolveMonitorWorkAreaInDips(Window window)
    {
        var referenceWindow = window.Owner is { IsVisible: true } owner ? owner : window;
        var hwnd = new WindowInteropHelper(referenceWindow).Handle;
        if (hwnd == IntPtr.Zero && !ReferenceEquals(referenceWindow, window))
        {
            referenceWindow = window;
            hwnd = new WindowInteropHelper(window).Handle;
        }

        if (hwnd != IntPtr.Zero)
        {
            var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (monitor != IntPtr.Zero)
            {
                var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
                if (GetMonitorInfoW(monitor, ref info))
                {
                    Rect dipRect;
                    if (PresentationSource.FromVisual(window)?.CompositionTarget is { } windowTarget)
                    {
                        dipRect = ConvertPhysicalRectToDip(
                            info.rcWork.Left,
                            info.rcWork.Top,
                            info.rcWork.Right,
                            info.rcWork.Bottom,
                            windowTarget.TransformFromDevice);
                    }
                    else if (PresentationSource.FromVisual(referenceWindow)?.CompositionTarget is { } refTarget)
                    {
                        dipRect = ConvertPhysicalRectToDip(
                            info.rcWork.Left,
                            info.rcWork.Top,
                            info.rcWork.Right,
                            info.rcWork.Bottom,
                            refTarget.TransformFromDevice);
                    }
                    else
                    {
                        var dpi = VisualTreeHelper.GetDpi(window);
                        dipRect = ConvertPhysicalRectToDip(
                            info.rcWork.Left,
                            info.rcWork.Top,
                            info.rcWork.Right,
                            info.rcWork.Bottom,
                            dpi.DpiScaleX,
                            dpi.DpiScaleY);
                    }

                    if (dipRect is { Width: > 0, Height: > 0 })
                        return dipRect;
                }
            }
        }

        return SystemParameters.WorkArea;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MonitorInfo lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public uint dwFlags;
    }
}
