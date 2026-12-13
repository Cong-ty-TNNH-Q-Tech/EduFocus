using EduFocus.Parent.Core.Presentation;
using EduFocus.Parent.Core.Services;
using EduFocus.Parent.Core.Settings;

namespace EduFocus.Parent.Core.Pairing;

/// <summary>
/// Restores the linked state at app start from SecureStorage + preferences.
/// A token without link metadata (or the reverse) is treated as a partial
/// link and cleared so the app falls back to the welcome screen. Android may
/// restore SecureStorage ciphertext without the Keystore key, so an unreadable
/// token is handled like a missing token: everything is reset and the phone
/// must pair again.
/// </summary>
public sealed class LinkStateRestorer(
    ITokenStore tokenStore,
    ParentSettingsStore settings,
    ParentDataCache cache,
    AppState appState)
{
    public async Task<bool> RestoreAsync(CancellationToken cancellationToken = default)
    {
        var initialSnapshot = appState.GetLinkSnapshot();
        if (initialSnapshot.IsTransitioning)
            return initialSnapshot.IsLinked;

        settings.RemoveLegacyPushToken();
        await SyncPendingRevokeFlagAsync(cancellationToken);

        string? token;
        try
        {
            token = await tokenStore.GetTokenAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            var afterFailure = appState.GetLinkSnapshot();
            if (afterFailure.IsTransitioning || afterFailure.LinkGeneration != initialSnapshot.LinkGeneration)
                return afterFailure.IsLinked;

            await ResetAsync(cancellationToken);
            return false;
        }

        var currentSnapshot = appState.GetLinkSnapshot();
        if (currentSnapshot.IsTransitioning || currentSnapshot.LinkGeneration != initialSnapshot.LinkGeneration)
            return currentSnapshot.IsLinked;

        var cloudBaseUrl = settings.CloudBaseUrl;
        var familyId = settings.FamilyId;
        var deviceId = settings.DeviceId;

        if (!string.IsNullOrWhiteSpace(token)
            && !string.IsNullOrWhiteSpace(cloudBaseUrl)
            && familyId is not null
            && deviceId is not null)
        {
            appState.CommitLinkTransition(
                cloudBaseUrl,
                familyId.Value,
                deviceId.Value,
                settings.TimeZoneId,
                settings.DesktopName);
            return true;
        }

        appState.CloudBaseUrl = cloudBaseUrl;
        await ResetAsync(cancellationToken);
        return false;
    }

    private async Task ResetAsync(CancellationToken cancellationToken)
    {
        try
        {
            await tokenStore.ClearAsync(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // The stored token is already unusable; settings and cache still go.
        }

        settings.ClearLink();
        cache.Clear();
        appState.CommitUnlinked(settings.CloudBaseUrl, updateCloudBaseUrl: true);
    }

    private async Task SyncPendingRevokeFlagAsync(CancellationToken cancellationToken)
    {
        if (!settings.HasPendingRevoke)
        {
            appState.HasPendingRevoke = false;
            return;
        }

        try
        {
            var pendingToken = await tokenStore.GetPendingRevokeTokenAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(pendingToken))
            {
                settings.ClearPendingRevoke();
                appState.HasPendingRevoke = false;
                return;
            }

            appState.HasPendingRevoke = true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            try
            {
                await tokenStore.ClearPendingRevokeTokenAsync(cancellationToken);
            }
            catch
            {
            }

            settings.ClearPendingRevoke();
            appState.HasPendingRevoke = false;
        }
    }
}
