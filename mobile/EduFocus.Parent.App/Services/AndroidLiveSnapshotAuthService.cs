using Android.App;
using Android.Content;
using AndroidX.Biometric;
using AndroidX.Core.Content;
using AndroidX.Fragment.App;
using AndroidX.Lifecycle;
using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Snapshots;
using Java.Lang;

namespace EduFocus.Parent.App.Services;

/// <summary>
/// Android implementation of <see cref="ILiveSnapshotAuthService"/> (<c>ADR-24 §3.4</c>).
/// Strictly enforces OS authentication (<c>BiometricPrompt</c> with biometric or device
/// lock credential) on EVERY single live snapshot request and fails closed if no
/// device lock screen is configured or authentication is cancelled.
/// </summary>
public sealed class AndroidLiveSnapshotAuthService : ILiveSnapshotAuthService
{
    private static readonly TimeSpan PromptTimeout = TimeSpan.FromSeconds(90);

    public async Task<bool> AuthorizeSnapshotAsync(
        string desktopName,
        CancellationToken cancellationToken = default)
    {
        var page = GetActivePage();
        if (page is null || cancellationToken.IsCancellationRequested)
            return false;

        var activity = GetUsableActivity();
        if (activity is null)
            return false;

        if (!IsDeviceSecure(activity))
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
                page.DisplayAlertAsync(
                    "Cần bật khóa màn hình điện thoại",
                    "Để bảo vệ quyền riêng tư của con, điện thoại cần được cài đặt vân tay, khuôn mặt hoặc mã PIN khóa máy trước khi sử dụng tính năng Xem nhanh.",
                    "Đã hiểu"));
            return false;
        }

        var useApi30StrongPlusCredential = OperatingSystem.IsAndroidVersionAtLeast(30)
            && CanUseApi30StrongOrDeviceCredential(activity);

        var outcome = await RunBiometricPromptAsync(
            activity,
            desktopName,
            deviceSecured: true,
            useApi30StrongPlusCredential,
            cancellationToken);

        if (outcome == SystemAuthPromptOutcome.PromptUnsupported && useApi30StrongPlusCredential)
        {
            outcome = await RunBiometricPromptAsync(
                activity,
                desktopName,
                deviceSecured: true,
                useApi30StrongPlusCredential: false,
                cancellationToken);
        }

        if (outcome == SystemAuthPromptOutcome.Lockout)
        {
            await MainThread.InvokeOnMainThreadAsync(() =>
                page.DisplayAlertAsync(
                    "Xác thực sinh trắc học tạm khóa",
                    "Thiết bị đang tạm khóa sinh trắc học do nhập sai nhiều lần. Vui lòng mở khóa bằng mã PIN/mật khẩu thiết bị hoặc thử lại sau.",
                    "Đã hiểu"));
            return false;
        }

        if (outcome == SystemAuthPromptOutcome.Authorized)
        {
            // When ConfirmDeviceCredentialActivity finishes on Android, the host FragmentActivity
            // transitions back to RESUMED asynchronously across a few Looper frames. Wait briefly
            // for RESUMED and synchronize LiveSnapshotViewModel.OnWindowForegrounded() on MainThread
            // so isViewerForeground() never races Window.Activated; if the parent actually locked
            // the screen or left the app, IsAtLeast(Resumed) stays false and fails closed (#236).
            for (var attempt = 0; attempt < 10 && !cancellationToken.IsCancellationRequested; attempt++)
            {
                var isResumed = await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    if (activity.IsFinishing || activity.IsDestroyed)
                        return false;

                    if (!activity.Lifecycle.CurrentState.IsAtLeast(Lifecycle.State.Resumed))
                        return false;

                    try
                    {
                        ServiceHelper.GetService<LiveSnapshotViewModel>().OnWindowForegrounded();
                    }
                    catch
                    {
                    }

                    return true;
                });

                if (isResumed)
                    break;

                await Task.Delay(40, cancellationToken).ConfigureAwait(false);
            }

            return !cancellationToken.IsCancellationRequested;
        }

        return false;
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
                    .SetTitle("Xác thực Xem nhanh từ xa")
                    .SetSubtitle($"Xác thực phụ huynh để xem ảnh nhanh E2EE trên {desktopName}")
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

                prompt.Authenticate(builder.Build());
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
