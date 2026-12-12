using Android.App;
using Android.Content;
using AndroidX.Biometric;
using AndroidX.Core.Content;
using AndroidX.Fragment.App;
using AndroidX.Lifecycle;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using EduFocus.Parent.Core.Presentation;
using Java.Lang;

namespace EduFocus.Parent.App.Services;

/// <summary>
/// Android implementation of <see cref="IRemoteProtectionAuthService"/> (#149, #167, #168).
/// Disabling protection explains consequences first, then strictly enforces OS
/// authentication via <see cref="BiometricPrompt"/> (<c>BIOMETRIC_STRONG | DEVICE_CREDENTIAL</c>
/// on Android 11+, or device-credential <see cref="BiometricPrompt"/> fallback when the
/// device has an active lock screen). Never falls back to a typed text prompt: if no
/// lock screen is configured or authentication fails/cancels, it fails closed.
/// </summary>
public sealed class AndroidRemoteProtectionAuthService : IRemoteProtectionAuthService
{
    private static readonly TimeSpan PromptTimeout = TimeSpan.FromSeconds(90);

    public async Task<bool> ConfirmEnableAsync(
        string desktopName,
        CancellationToken cancellationToken = default)
    {
        var page = GetActivePage();
        if (page is null || cancellationToken.IsCancellationRequested)
            return false;

        return await MainThread.InvokeOnMainThreadAsync(() =>
            page.DisplayAlertAsync(
                "Bật bảo vệ từ xa?",
                $"Chế độ bảo vệ học tập trên \"{desktopName}\" sẽ được bật ngay khi máy tính nhận lệnh.",
                "Bật bảo vệ",
                "Hủy"));
    }

    public async Task<bool> AuthorizeDisableAsync(
        string desktopName,
        CancellationToken cancellationToken = default)
    {
        var page = GetActivePage();
        if (page is null || cancellationToken.IsCancellationRequested)
            return false;

        return await RemoteProtectionDisableAuthorizer.AuthorizeAsync(
            desktopName,
            confirmConsequencesAsync: (title, message) =>
                MainThread.InvokeOnMainThreadAsync(() =>
                    page.DisplayAlertAsync(title, message, "Tiếp tục", "Hủy")),
            isDeviceSecure: () =>
            {
                var act = GetUsableActivity();
                return act is not null && IsDeviceSecure(act);
            },
            runPrimarySystemPromptAsync: ct =>
            {
                var act = GetUsableActivity();
                if (act is null)
                    return Task.FromResult(SystemAuthPromptOutcome.PromptError);

                var deviceSecured = IsDeviceSecure(act);
                var useApi30StrongPlusCredential = OperatingSystem.IsAndroidVersionAtLeast(30)
                    && CanUseApi30StrongOrDeviceCredential(act);

                return RunBiometricPromptAsync(
                    act,
                    desktopName,
                    deviceSecured,
                    useApi30StrongPlusCredential,
                    ct);
            },
            runFallbackDeviceCredentialPromptAsync: ct =>
            {
                var act = GetUsableActivity();
                if (act is null)
                    return Task.FromResult(SystemAuthPromptOutcome.PromptError);

                var deviceSecured = IsDeviceSecure(act);
                if (!deviceSecured)
                    return Task.FromResult(SystemAuthPromptOutcome.NoDeviceCredential);

                return RunBiometricPromptAsync(
                    act,
                    desktopName,
                    deviceSecured,
                    useApi30StrongPlusCredential: false,
                    ct);
            },
            showBlockingAlertAsync: (title, message) =>
                MainThread.InvokeOnMainThreadAsync(() =>
                    page.DisplayAlertAsync(title, message, "Đã hiểu")),
            cancellationToken);
    }

    public async Task NotifySuccessAsync(
        string message,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(message) || cancellationToken.IsCancellationRequested)
            return;

        try
        {
            await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                var toast = Toast.Make(message, ToastDuration.Short);
                await toast.Show(cancellationToken);
            });
        }
        catch
        {
            // Toast notifications are best-effort UI feedback.
        }
    }

    private static FragmentActivity? GetUsableActivity()
    {
        var activity = Platform.CurrentActivity as FragmentActivity;
        if (activity is null || activity.IsFinishing || activity.IsDestroyed)
            return null;

        return activity;
    }

    private static bool CanUseApi30StrongOrDeviceCredential(FragmentActivity activity)
    {
        try
        {
            if (!OperatingSystem.IsAndroidVersionAtLeast(30))
                return false;

            var manager = BiometricManager.From(activity);
            const int authenticators =
                BiometricManager.Authenticators.BiometricStrong
                | BiometricManager.Authenticators.DeviceCredential;
            return manager.CanAuthenticate(authenticators) == BiometricManager.BiometricSuccess;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<SystemAuthPromptOutcome> RunBiometricPromptAsync(
        FragmentActivity activity,
        string desktopName,
        bool deviceSecured,
        bool useApi30StrongPlusCredential,
        CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(PromptTimeout);
        var effectiveToken = timeoutCts.Token;

        var tcs = new TaskCompletionSource<SystemAuthPromptOutcome>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        BiometricPrompt? prompt = null;
        DestroyLifecycleObserver? lifecycleObserver = null;

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            try
            {
                // AndroidX BiometricPrompt silently drops Authenticate() without firing
                // any callback when the FragmentManager has already saved instance state
                // or is destroyed (#167). Fail closed immediately.
                if (effectiveToken.IsCancellationRequested)
                {
                    tcs.TrySetResult(SystemAuthPromptOutcome.UserCancelled);
                    return;
                }

                if (activity.IsFinishing
                    || activity.IsDestroyed
                    || activity.SupportFragmentManager.IsDestroyed
                    || activity.SupportFragmentManager.IsStateSaved)
                {
                    tcs.TrySetResult(SystemAuthPromptOutcome.PromptError);
                    return;
                }

                lifecycleObserver = new DestroyLifecycleObserver(tcs);
                activity.Lifecycle.AddObserver(lifecycleObserver);

                var executor = ContextCompat.GetMainExecutor(activity);
                if (executor is null)
                {
                    tcs.TrySetResult(SystemAuthPromptOutcome.PromptError);
                    return;
                }

                var callback = new PromptCallback(tcs, deviceSecured);
                prompt = new BiometricPrompt(activity, executor, callback);

                var builder = new BiometricPrompt.PromptInfo.Builder()
                    .SetTitle("Xác nhận tắt bảo vệ từ xa")
                    .SetSubtitle($"Xác thực phụ huynh để tắt bảo vệ trên {desktopName}")
                    .SetConfirmationRequired(true);

                if (useApi30StrongPlusCredential && OperatingSystem.IsAndroidVersionAtLeast(30))
                {
                    builder.SetAllowedAuthenticators(
                        BiometricManager.Authenticators.BiometricStrong
                        | BiometricManager.Authenticators.DeviceCredential);
                }
                else
                {
#pragma warning disable CS0618, CA1422
                    builder.SetDeviceCredentialAllowed(true);
#pragma warning restore CS0618, CA1422
                }

                var promptInfo = builder.Build();
                prompt.Authenticate(promptInfo);
            }
            catch (IllegalArgumentException)
            {
                tcs.TrySetResult(SystemAuthPromptOutcome.PromptUnsupported);
            }
            catch
            {
                tcs.TrySetResult(SystemAuthPromptOutcome.PromptError);
            }
        });

        await using var registration = effectiveToken.Register(() =>
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                try
                {
                    prompt?.CancelAuthentication();
                }
                catch
                {
                }

                tcs.TrySetResult(SystemAuthPromptOutcome.UserCancelled);
            });
        });

        try
        {
            return await tcs.Task;
        }
        finally
        {
            if (lifecycleObserver is { } observer)
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    try
                    {
                        activity.Lifecycle.RemoveObserver(observer);
                    }
                    catch
                    {
                    }
                });
            }
        }
    }

    private static bool IsDeviceSecure(Context context)
    {
        try
        {
            var keyguard = context.GetSystemService(Context.KeyguardService) as KeyguardManager;
            return keyguard?.IsDeviceSecure == true;
        }
        catch
        {
            return false;
        }
    }

    private static Page? GetActivePage()
    {
        if (Shell.Current?.CurrentPage is { } shellPage)
            return shellPage;

        var windows = Microsoft.Maui.Controls.Application.Current?.Windows;
        return windows is { Count: > 0 } ? windows[0].Page : null;
    }

#nullable disable
    private sealed class PromptCallback(
        TaskCompletionSource<SystemAuthPromptOutcome> completion,
        bool deviceSecured)
        : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult result) =>
            completion.TrySetResult(SystemAuthPromptOutcome.Authorized);

        public override void OnAuthenticationError(int errorCode, ICharSequence errString) =>
            completion.TrySetResult(
                RemoteProtectionDisableAuthorizer.ClassifyAndroidBiometricError(errorCode, deviceSecured));
    }

    private sealed class DestroyLifecycleObserver(
        TaskCompletionSource<SystemAuthPromptOutcome> completion)
        : Java.Lang.Object, ILifecycleEventObserver
    {
        public void OnStateChanged(ILifecycleOwner source, Lifecycle.Event e)
        {
            if (e == Lifecycle.Event.OnDestroy)
            {
                completion.TrySetResult(SystemAuthPromptOutcome.PromptError);
            }
        }
    }
#nullable restore
}
