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
/// Android implementation of <see cref="IRemoteProtectionAuthService"/> (#149, #167).
/// Disabling protection always explains consequences first, then enforces
/// <see cref="BiometricPrompt"/> (<c>BIOMETRIC_STRONG | DEVICE_CREDENTIAL</c> on
/// Android 11+, or device-credential-enabled <see cref="BiometricPrompt"/> on
/// Android 8–10). Only when the phone has neither enrolled biometrics nor a
/// secure lock screen does it fall back to typing <c>TẮT</c>.
/// </summary>
public sealed class AndroidRemoteProtectionAuthService : IRemoteProtectionAuthService
{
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

        var proceed = await MainThread.InvokeOnMainThreadAsync(() =>
            page.DisplayAlertAsync(
                "Tắt bảo vệ từ xa?",
                $"Tắt bảo vệ trên \"{desktopName}\" sẽ dừng chặn trang web/ứng dụng gây xao nhãng và tạm dừng khung lịch học hiện tại (nếu đang trong giờ học). Học sinh cũng sẽ thấy thông báo phụ huynh đã tắt bảo vệ từ xa.\n\nTiếp tục để xác thực danh tính phụ huynh.",
                "Tiếp tục",
                "Hủy"));

        if (!proceed || cancellationToken.IsCancellationRequested)
            return false;

        var activity = Platform.CurrentActivity as FragmentActivity;
        if (activity is null || activity.IsFinishing || activity.IsDestroyed)
            return false;

        var deviceSecured = IsDeviceSecure(activity);
        if (CanUseSystemAuthPrompt(activity, deviceSecured))
        {
            return await AuthenticateWithSystemPromptAsync(activity, desktopName, cancellationToken);
        }

        if (deviceSecured)
        {
            // Device has a lock screen even if BiometricManager reported unsupported;
            // still try BiometricPrompt with device credential before ever falling back.
            var promptOutcome = await TryAuthenticateWithDeviceCredentialAsync(
                activity,
                desktopName,
                cancellationToken);
            if (promptOutcome.Handled)
                return promptOutcome.Authorized;
        }

        return await PromptTypedDisableConfirmationAsync(page, desktopName, cancellationToken);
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

    private static bool CanUseSystemAuthPrompt(FragmentActivity activity, bool deviceSecured)
    {
        try
        {
            var manager = BiometricManager.From(activity);
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                const int authenticators =
                    BiometricManager.Authenticators.BiometricStrong
                    | BiometricManager.Authenticators.DeviceCredential;
                return manager.CanAuthenticate(authenticators) == BiometricManager.BiometricSuccess;
            }

            return deviceSecured
                || manager.CanAuthenticate(BiometricManager.Authenticators.BiometricWeak)
                    == BiometricManager.BiometricSuccess;
        }
        catch
        {
            return deviceSecured;
        }
    }

    private static async Task<bool> AuthenticateWithSystemPromptAsync(
        FragmentActivity activity,
        string desktopName,
        CancellationToken cancellationToken)
    {
        var outcome = await RunBiometricPromptAsync(
            activity,
            desktopName,
            useApi30StrongPlusCredential: OperatingSystem.IsAndroidVersionAtLeast(30),
            cancellationToken);
        return outcome.Authorized;
    }

    private static Task<(bool Handled, bool Authorized)> TryAuthenticateWithDeviceCredentialAsync(
        FragmentActivity activity,
        string desktopName,
        CancellationToken cancellationToken) =>
        RunBiometricPromptAsync(
            activity,
            desktopName,
            useApi30StrongPlusCredential: false,
            cancellationToken);

    private static async Task<(bool Handled, bool Authorized)> RunBiometricPromptAsync(
        FragmentActivity activity,
        string desktopName,
        bool useApi30StrongPlusCredential,
        CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource<(bool Handled, bool Authorized)>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        BiometricPrompt? prompt = null;
        DestroyLifecycleObserver? lifecycleObserver = null;

        await MainThread.InvokeOnMainThreadAsync(() =>
        {
            try
            {
                // AndroidX BiometricPrompt silently drops Authenticate() without firing
                // any callback when the FragmentManager has already saved instance state
                // (e.g. app backgrounded right after the confirmation dialog) or is destroyed (#167).
                if (cancellationToken.IsCancellationRequested
                    || activity.IsFinishing
                    || activity.IsDestroyed
                    || activity.SupportFragmentManager.IsDestroyed
                    || activity.SupportFragmentManager.IsStateSaved)
                {
                    tcs.TrySetResult((Handled: true, Authorized: false));
                    return;
                }

                lifecycleObserver = new DestroyLifecycleObserver(tcs);
                activity.Lifecycle.AddObserver(lifecycleObserver);

                var executor = ContextCompat.GetMainExecutor(activity);
                if (executor is null)
                {
                    tcs.TrySetResult((Handled: false, Authorized: false));
                    return;
                }

                var callback = new PromptCallback(tcs);
                prompt = new BiometricPrompt(activity, executor, callback);

                var builder = new BiometricPrompt.PromptInfo.Builder()
                    .SetTitle("Xác nhận tắt bảo vệ")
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
                tcs.TrySetResult((Handled: false, Authorized: false));
            }
            catch
            {
                tcs.TrySetResult((Handled: true, Authorized: false));
            }
        });

        await using var registration = cancellationToken.Register(() =>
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

                tcs.TrySetResult((Handled: true, Authorized: false));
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

    private static async Task<bool> PromptTypedDisableConfirmationAsync(
        Page page,
        string desktopName,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return false;

        var confirmation = await MainThread.InvokeOnMainThreadAsync(() =>
            page.DisplayPromptAsync(
                "Xác nhận tắt bảo vệ",
                $"Thiết bị này chưa bật sinh trắc học hoặc khóa màn hình. Nhập đúng chữ {IRemoteProtectionAuthService.DisableTypedConfirmation} để tắt bảo vệ trên \"{desktopName}\".",
                "Tắt bảo vệ",
                "Hủy",
                placeholder: IRemoteProtectionAuthService.DisableTypedConfirmation,
                maxLength: 8));

        if (confirmation is null || cancellationToken.IsCancellationRequested)
            return false;

        if (!string.Equals(
                confirmation.Trim(),
                IRemoteProtectionAuthService.DisableTypedConfirmation,
                StringComparison.Ordinal))
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
                page.DisplayAlertAsync(
                    "Chưa tắt bảo vệ",
                    $"Bạn phải nhập đúng chữ {IRemoteProtectionAuthService.DisableTypedConfirmation} để xác nhận.",
                    "OK"));
            return false;
        }

        return true;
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
        TaskCompletionSource<(bool Handled, bool Authorized)> completion)
        : BiometricPrompt.AuthenticationCallback
    {
        public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult result) =>
            completion.TrySetResult((Handled: true, Authorized: true));

        public override void OnAuthenticationError(int errorCode, ICharSequence errString)
        {
            var notEnrolled = errorCode == BiometricPrompt.ErrorNoDeviceCredential;
            completion.TrySetResult((Handled: !notEnrolled, Authorized: false));
        }
    }

    private sealed class DestroyLifecycleObserver(
        TaskCompletionSource<(bool Handled, bool Authorized)> completion)
        : Java.Lang.Object, ILifecycleEventObserver
    {
        public void OnStateChanged(ILifecycleOwner source, Lifecycle.Event e)
        {
            if (e == Lifecycle.Event.OnDestroy)
            {
                completion.TrySetResult((Handled: true, Authorized: false));
            }
        }
    }
#nullable restore
}
