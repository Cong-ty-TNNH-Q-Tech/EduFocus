using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using EduFocus.WPF.Services;
using EduFocus.WPF.ViewModels;

namespace EduFocus.WPF;

public partial class MainWindow : Window
{
    public const int WmQueryEndSession = 0x0011;
    public const int WmEndSession = 0x0016;

    private readonly MainWindowViewModel _viewModel;
    private readonly Func<ParentModeWindow> _parentModeWindowFactory;
    private readonly TrayIconService _tray;
    private readonly AppExitState _exitState;
    private readonly DispatcherTimer _refreshTimer;
    private HwndSource? _hwndSource;

    public MainWindow(
        MainWindowViewModel viewModel,
        Func<ParentModeWindow> parentModeWindowFactory,
        TrayIconService tray,
        AppExitState exitState)
    {
        InitializeComponent();
        DataContext = viewModel;
        _viewModel = viewModel;
        _parentModeWindowFactory = parentModeWindowFactory;
        _tray = tray;
        _exitState = exitState;

        // UC10: protection/session/camera refresh near realtime while the
        // student overview is visible; hidden windows stop polling.
        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        _refreshTimer.Tick += OnRefreshTick;
        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        IsVisibleChanged += OnIsVisibleChanged;
        Closed += OnClosed;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
        {
            _hwndSource = HwndSource.FromHwnd(handle);
            _hwndSource?.AddHook(WndProc);
        }

        WindowViewportSizer.FitToWorkArea(
            this,
            desiredWidth: 1120,
            desiredHeight: 740,
            preferredMinWidth: 840,
            preferredMinHeight: 520);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) =>
        ProcessSessionWindowMessage(
            msg,
            wParam,
            _exitState,
            () => Dispatcher.BeginInvoke(() => Application.Current?.Shutdown()),
            ref handled);

    public static IntPtr ProcessSessionWindowMessage(
        int msg,
        IntPtr wParam,
        AppExitState exitState,
        Action requestShutdown,
        ref bool handled)
    {
        ArgumentNullException.ThrowIfNull(exitState);
        ArgumentNullException.ThrowIfNull(requestShutdown);

        if (msg == WmQueryEndSession)
        {
            // Windows Restart Manager (MSI upgrade/uninstall) and Windows Logoff/Shutdown
            // probe readiness via WM_QUERYENDSESSION before sending WM_ENDSESSION.
            exitState.ApproveExit();
            handled = true;
            return new IntPtr(1);
        }

        if (msg == WmEndSession)
        {
            if (wParam != IntPtr.Zero)
            {
                exitState.ApproveExit();
                handled = true;
                requestShutdown();
            }
            else
            {
                // Another application cancelled the logoff/restart session: restore
                // the close guard so Alt+F4 cannot bypass the parent PIN afterward.
                exitState.RevokeExitApproval();
            }

            return IntPtr.Zero;
        }

        return IntPtr.Zero;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // UC12: X and Alt+F4 only hide the window; quitting needs the PIN exit flow.
        if (!_exitState.IsExitApproved)
        {
            e.Cancel = true;
            Hide();
            _tray.NotifyHiddenToTray(_viewModel.Protection.IsEnabled);
        }

        base.OnClosing(e);
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await RefreshDashboardAsync();
            _loadedOnce = true;

            if (IsVisible)
                _refreshTimer.Start();
        }
        catch (Exception)
        {
        }
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!IsVisible)
        {
            _refreshTimer.Stop();
            return;
        }

        if (_loadedOnce)
            _ = RefreshDashboardAsync();
        _refreshTimer.Start();
    }

    private async void OnRefreshTick(object? sender, EventArgs e)
    {
        try
        {
            await RefreshDashboardAsync();
        }
        catch (Exception)
        {
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_hwndSource is not null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }

        SourceInitialized -= OnSourceInitialized;
        _refreshTimer.Stop();
        _refreshTimer.Tick -= OnRefreshTick;
    }

    private bool _refreshingDashboard;
    private bool _loadedOnce;

    private async Task RefreshDashboardAsync()
    {
        if (_refreshingDashboard)
            return;

        _refreshingDashboard = true;
        try
        {
            await _viewModel.Protection.RefreshAsync();
            await _viewModel.Dashboard.RefreshAsync();
        }
        finally
        {
            _refreshingDashboard = false;
        }
    }

    private void ParentModeButton_Click(object sender, RoutedEventArgs e)
    {
        var window = _parentModeWindowFactory();
        window.Owner = this;
        window.ShowDialog();

        if (_exitState.IsExitApproved || !IsLoaded)
            return;

        // Protection and the today dashboard may have changed inside Parent Mode.
        _ = RefreshDashboardAsync();
    }
}
