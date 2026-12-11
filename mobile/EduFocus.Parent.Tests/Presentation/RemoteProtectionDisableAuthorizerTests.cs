using EduFocus.Parent.Core.Presentation;

namespace EduFocus.Parent.Tests.Presentation;

public sealed class RemoteProtectionDisableAuthorizerTests
{
    [Fact]
    public async Task Unsecured_device_without_screen_lock_fails_closed_and_guides_parent_to_android_settings()
    {
        var promptCalls = 0;
        var alerts = new List<(string Title, string Message)>();

        var authorized = await RemoteProtectionDisableAuthorizer.AuthorizeAsync(
            "PC Học tập",
            confirmConsequencesAsync: (_, _) => Task.FromResult(true),
            isDeviceSecure: () => false,
            runPrimarySystemPromptAsync: _ =>
            {
                promptCalls++;
                return Task.FromResult(SystemAuthPromptOutcome.Authorized);
            },
            runFallbackDeviceCredentialPromptAsync: null,
            showBlockingAlertAsync: (title, msg) =>
            {
                alerts.Add((title, msg));
                return Task.CompletedTask;
            });

        Assert.False(authorized);
        Assert.Equal(0, promptCalls);
        var alert = Assert.Single(alerts);
        Assert.Equal(RemoteProtectionDisableAuthorizer.NoScreenLockTitle, alert.Title);
        Assert.Contains("Cài đặt Android", alert.Message);
    }

    [Fact]
    public async Task ErrorNoDeviceCredential_from_biometric_prompt_fails_closed_with_no_screen_lock_alert()
    {
        var alerts = new List<(string Title, string Message)>();
        var outcome = RemoteProtectionDisableAuthorizer.ClassifyAndroidBiometricError(
            RemoteProtectionDisableAuthorizer.BiometricErrorNoDeviceCredential,
            isDeviceSecure: true);

        var authorized = await RemoteProtectionDisableAuthorizer.AuthorizeAsync(
            "PC Học tập",
            confirmConsequencesAsync: (_, _) => Task.FromResult(true),
            isDeviceSecure: () => true,
            runPrimarySystemPromptAsync: _ => Task.FromResult(outcome),
            runFallbackDeviceCredentialPromptAsync: null,
            showBlockingAlertAsync: (title, msg) =>
            {
                alerts.Add((title, msg));
                return Task.CompletedTask;
            });

        Assert.False(authorized);
        var alert = Assert.Single(alerts);
        Assert.Equal(RemoteProtectionDisableAuthorizer.NoScreenLockTitle, alert.Title);
    }

    [Theory]
    [InlineData(RemoteProtectionDisableAuthorizer.BiometricErrorUserCanceled)]
    [InlineData(RemoteProtectionDisableAuthorizer.BiometricErrorNegativeButton)]
    [InlineData(RemoteProtectionDisableAuthorizer.BiometricErrorCanceled)]
    public async Task User_cancel_codes_return_false_quietly_without_showing_error_alert(int cancelCode)
    {
        var alerts = new List<(string Title, string Message)>();
        var classified = RemoteProtectionDisableAuthorizer.ClassifyAndroidBiometricError(
            cancelCode,
            isDeviceSecure: true);

        var authorized = await RemoteProtectionDisableAuthorizer.AuthorizeAsync(
            "PC Học tập",
            confirmConsequencesAsync: (_, _) => Task.FromResult(true),
            isDeviceSecure: () => true,
            runPrimarySystemPromptAsync: _ => Task.FromResult(classified),
            runFallbackDeviceCredentialPromptAsync: null,
            showBlockingAlertAsync: (title, msg) =>
            {
                alerts.Add((title, msg));
                return Task.CompletedTask;
            });

        Assert.False(authorized);
        Assert.Empty(alerts);
    }

    [Fact]
    public async Task Cancelling_consequence_dialog_aborts_before_invoking_biometric_prompt()
    {
        var promptInvoked = false;

        var authorized = await RemoteProtectionDisableAuthorizer.AuthorizeAsync(
            "PC Học tập",
            confirmConsequencesAsync: (_, _) => Task.FromResult(false),
            isDeviceSecure: () => true,
            runPrimarySystemPromptAsync: _ =>
            {
                promptInvoked = true;
                return Task.FromResult(SystemAuthPromptOutcome.Authorized);
            },
            runFallbackDeviceCredentialPromptAsync: null,
            showBlockingAlertAsync: (_, _) => Task.CompletedTask);

        Assert.False(authorized);
        Assert.False(promptInvoked);
    }

    [Theory]
    [InlineData(RemoteProtectionDisableAuthorizer.BiometricErrorLockout, RemoteProtectionDisableAuthorizer.LockoutTitle)]
    [InlineData(RemoteProtectionDisableAuthorizer.BiometricErrorLockoutPermanent, RemoteProtectionDisableAuthorizer.LockoutTitle)]
    [InlineData(RemoteProtectionDisableAuthorizer.BiometricErrorHwUnavailable, RemoteProtectionDisableAuthorizer.PromptErrorTitle)]
    [InlineData(RemoteProtectionDisableAuthorizer.BiometricErrorTimeout, RemoteProtectionDisableAuthorizer.PromptErrorTitle)]
    public async Task Lockout_and_prompt_errors_fail_closed_and_surface_appropriate_alert(
        int errorCode,
        string expectedAlertTitle)
    {
        var alerts = new List<(string Title, string Message)>();
        var classified = RemoteProtectionDisableAuthorizer.ClassifyAndroidBiometricError(
            errorCode,
            isDeviceSecure: true);

        var authorized = await RemoteProtectionDisableAuthorizer.AuthorizeAsync(
            "PC Học tập",
            confirmConsequencesAsync: (_, _) => Task.FromResult(true),
            isDeviceSecure: () => true,
            runPrimarySystemPromptAsync: _ => Task.FromResult(classified),
            runFallbackDeviceCredentialPromptAsync: null,
            showBlockingAlertAsync: (title, msg) =>
            {
                alerts.Add((title, msg));
                return Task.CompletedTask;
            });

        Assert.False(authorized);
        var alert = Assert.Single(alerts);
        Assert.Equal(expectedAlertTitle, alert.Title);
    }

    [Fact]
    public async Task Unsupported_primary_prompt_on_secured_device_retries_device_credential_and_respects_its_result()
    {
        var alerts = new List<(string Title, string Message)>();
        var fallbackCalls = 0;

        // 1. Fallback succeeds -> authorized.
        var ok = await RemoteProtectionDisableAuthorizer.AuthorizeAsync(
            "PC Học tập",
            confirmConsequencesAsync: (_, _) => Task.FromResult(true),
            isDeviceSecure: () => true,
            runPrimarySystemPromptAsync: _ => Task.FromResult(SystemAuthPromptOutcome.PromptUnsupported),
            runFallbackDeviceCredentialPromptAsync: _ =>
            {
                fallbackCalls++;
                return Task.FromResult(SystemAuthPromptOutcome.Authorized);
            },
            showBlockingAlertAsync: (t, m) =>
            {
                alerts.Add((t, m));
                return Task.CompletedTask;
            });

        Assert.True(ok);
        Assert.Equal(1, fallbackCalls);
        Assert.Empty(alerts);

        // 2. Fallback errors -> fails closed (never falls back to typed "TẮT").
        var fail = await RemoteProtectionDisableAuthorizer.AuthorizeAsync(
            "PC Học tập",
            confirmConsequencesAsync: (_, _) => Task.FromResult(true),
            isDeviceSecure: () => true,
            runPrimarySystemPromptAsync: _ => Task.FromResult(SystemAuthPromptOutcome.PromptUnsupported),
            runFallbackDeviceCredentialPromptAsync: _ =>
            {
                fallbackCalls++;
                return Task.FromResult(SystemAuthPromptOutcome.PromptError);
            },
            showBlockingAlertAsync: (t, m) =>
            {
                alerts.Add((t, m));
                return Task.CompletedTask;
            });

        Assert.False(fail);
        Assert.Equal(2, fallbackCalls);
        Assert.Single(alerts);
    }
}
