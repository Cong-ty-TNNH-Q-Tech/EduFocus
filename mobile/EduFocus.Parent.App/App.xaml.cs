using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core.Pairing;

namespace EduFocus.Parent.App;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var shell = new AppShell();
        var window = new Window(shell);
        window.Activated += (_, _) => AppLifecycleState.IsForeground = true;
        window.Resumed += (_, _) =>
        {
            AppLifecycleState.IsForeground = true;
            _ = FlushPendingRevokeSafeAsync();
        };
        window.Deactivated += (_, _) => AppLifecycleState.IsForeground = false;
        window.Stopped += (_, _) => AppLifecycleState.IsForeground = false;
        window.Destroying += (_, _) =>
        {
            AppLifecycleState.IsForeground = false;
            shell.Cleanup();
        };
        return window;
    }

    private static async Task FlushPendingRevokeSafeAsync()
    {
        try
        {
            await ServiceHelper.GetService<IPairingService>().RetryPendingRevokeAsync();
        }
        catch
        {
        }
    }
}
