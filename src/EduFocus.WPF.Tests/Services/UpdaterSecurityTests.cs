using System.ComponentModel;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using EduFocus.Domain.Entities;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using EduFocus.UseCases.Protection;
using EduFocus.WPF.Services;
using EduFocus.WPF.Tests.TestSupport;
using EduFocus.WPF.ViewModels;
using FluentAssertions;

namespace EduFocus.WPF.Tests.Services;

public sealed class UpdaterSecurityTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _appExePath;
    private readonly string _serviceExePath;
    private readonly AuthenticodeSignerIdentity _trustedPublisher;
    private readonly AuthenticodeSignerIdentity _attackerPublisher;

    public UpdaterSecurityTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"edufocus-updater-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);

        _appExePath = Path.Combine(_tempRoot, "EduFocus.exe");
        _serviceExePath = Path.Combine(_tempRoot, "EduFocus.Service.exe");
        File.WriteAllBytes(_appExePath, [0x4D, 0x5A, 0x01]);
        File.WriteAllBytes(_serviceExePath, [0x4D, 0x5A, 0x02]);

        using var trustedRsa = RSA.Create(2048);
        var trustedReq = new CertificateRequest(
            "CN=Q-Tech EduFocus Official, O=Q-Tech",
            trustedRsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        using var trustedCert = trustedReq.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-10),
            DateTimeOffset.UtcNow.AddYears(1));
        _trustedPublisher = AuthenticodeSignerIdentity.FromCertificate(trustedCert);

        using var attackerRsa = RSA.Create(2048);
        var attackerReq = new CertificateRequest(
            "CN=Unrelated Third Party Corp, O=Other",
            attackerRsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        using var attackerCert = attackerReq.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddDays(-10),
            DateTimeOffset.UtcNow.AddYears(1));
        _attackerPublisher = AuthenticodeSignerIdentity.FromCertificate(attackerCert);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch
        {
        }
    }

    [Fact]
    public async Task Valid_manifest_online_revocation_and_pinned_publisher_allow_msi_launch()
    {
        var msiBytes = Encoding.UTF8.GetBytes("signed-msi-payload-v99.0.0");
        var verifier = new StubPackageVerifier
        {
            MsiResult = new AuthenticodeVerificationResult(
                AuthenticodeTrustStatus.Valid,
                0,
                UsedCachedRevocationFallback: false,
                _trustedPublisher),
            InstalledSigners =
            {
                [_appExePath] = _trustedPublisher,
                [_serviceExePath] = _trustedPublisher,
            },
        };

        var launchedMsi = string.Empty;
        var shutdownCalled = false;
        using var updater = CreateUpdater(
            msiBytes,
            BuildManifest(msiBytes, "EduFocus-99.0.0-win-x64.msi"),
            verifier,
            CreatePinnedTrustOptions(),
            msi =>
            {
                launchedMsi = msi;
                return true;
            },
            () => shutdownCalled = true);

        await updater.DownloadAndApplyAsync(SampleRelease());

        launchedMsi.Should().EndWith(".msi");
        shutdownCalled.Should().BeTrue();
    }

    [Fact]
    public async Task Wrong_publisher_signer_is_rejected_even_when_chain_and_sha256_manifest_are_valid()
    {
        var msiBytes = Encoding.UTF8.GetBytes("attacker-signed-msi");
        var verifier = new StubPackageVerifier
        {
            MsiResult = new AuthenticodeVerificationResult(
                AuthenticodeTrustStatus.Valid,
                0,
                UsedCachedRevocationFallback: false,
                _attackerPublisher),
            InstalledSigners =
            {
                [_appExePath] = _trustedPublisher,
                [_serviceExePath] = _trustedPublisher,
            },
        };

        var launched = false;
        using var updater = CreateUpdater(
            msiBytes,
            BuildManifest(msiBytes, "EduFocus-99.0.0-win-x64.msi"),
            verifier,
            CreatePinnedTrustOptions(),
            _ => launched = true);

        var act = () => updater.DownloadAndApplyAsync(SampleRelease());

        (await act.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain("publisher");
        launched.Should().BeFalse();
    }

    [Fact]
    public async Task Mismatched_publisher_between_installed_app_exe_and_service_exe_is_rejected()
    {
        var msiBytes = Encoding.UTF8.GetBytes("msi-payload");
        var verifier = new StubPackageVerifier
        {
            MsiResult = new AuthenticodeVerificationResult(
                AuthenticodeTrustStatus.Valid,
                0,
                UsedCachedRevocationFallback: false,
                _trustedPublisher),
            InstalledSigners =
            {
                [_appExePath] = _trustedPublisher,
                [_serviceExePath] = _attackerPublisher,
            },
        };

        var launched = false;
        using var updater = CreateUpdater(
            msiBytes,
            BuildManifest(msiBytes, "EduFocus-99.0.0-win-x64.msi"),
            verifier,
            CreatePinnedTrustOptions(),
            _ => launched = true);

        var act = () => updater.DownloadAndApplyAsync(SampleRelease());

        (await act.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain("EduFocus.Service.exe");
        launched.Should().BeFalse();
    }

    [Theory]
    [InlineData(AuthenticodeTrustStatus.Revoked, WindowsAuthenticodePackageVerifier.HrCertERevoked, "thu hồi")]
    [InlineData(AuthenticodeTrustStatus.Expired, WindowsAuthenticodePackageVerifier.HrCertEExpired, "hết hạn")]
    [InlineData(AuthenticodeTrustStatus.RevocationOffline, WindowsAuthenticodePackageVerifier.HrCryptERevocationOffline, "CRL/OCSP")]
    public async Task Revoked_expired_or_offline_revocation_certificates_are_blocked(
        AuthenticodeTrustStatus status,
        int hresult,
        string expectedReasonSubstring)
    {
        var msiBytes = Encoding.UTF8.GetBytes("problematic-cert-msi");
        var verifier = new StubPackageVerifier
        {
            MsiResult = new AuthenticodeVerificationResult(status, hresult, false, _trustedPublisher),
            InstalledSigners =
            {
                [_appExePath] = _trustedPublisher,
                [_serviceExePath] = _trustedPublisher,
            },
        };

        var launched = false;
        using var updater = CreateUpdater(
            msiBytes,
            BuildManifest(msiBytes, "EduFocus-99.0.0-win-x64.msi"),
            verifier,
            CreatePinnedTrustOptions(),
            _ => launched = true);

        var act = () => updater.DownloadAndApplyAsync(SampleRelease());

        (await act.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain(expectedReasonSubstring);
        launched.Should().BeFalse();
    }

    [Fact]
    public async Task Cached_revocation_fallback_logs_explicit_reason_and_still_enforces_publisher_pin()
    {
        var msiBytes = Encoding.UTF8.GetBytes("cached-revocation-msi");
        var logger = new RecordingLogger();
        var verifier = new StubPackageVerifier
        {
            MsiResult = new AuthenticodeVerificationResult(
                AuthenticodeTrustStatus.Valid,
                0,
                UsedCachedRevocationFallback: true,
                _trustedPublisher),
            InstalledSigners =
            {
                [_appExePath] = _trustedPublisher,
                [_serviceExePath] = _trustedPublisher,
            },
        };

        var launched = false;
        using var updater = CreateUpdater(
            msiBytes,
            BuildManifest(msiBytes, "EduFocus-99.0.0-win-x64.msi"),
            verifier,
            CreatePinnedTrustOptions() with { AllowCachedRevocationFallback = true },
            _ => launched = true,
            logger: logger);

        await updater.DownloadAndApplyAsync(SampleRelease());

        launched.Should().BeTrue();
        logger.Warnings.Should().Contain(e => e.Contains("CRL/OCSP"));
    }

    [Fact]
    public async Task Bad_or_missing_sha256_manifest_is_rejected_before_install()
    {
        var msiBytes = Encoding.UTF8.GetBytes("real-msi-bytes");
        var wrongBytes = Encoding.UTF8.GetBytes("different-bytes");
        var verifier = new StubPackageVerifier
        {
            MsiResult = new AuthenticodeVerificationResult(
                AuthenticodeTrustStatus.Valid,
                0,
                false,
                _trustedPublisher),
        };

        var launched = false;
        using var updater = CreateUpdater(
            msiBytes,
            BuildManifest(wrongBytes, "EduFocus-99.0.0-win-x64.msi"),
            verifier,
            CreatePinnedTrustOptions(),
            _ => launched = true);

        var mismatchAct = () => updater.DownloadAndApplyAsync(SampleRelease());
        (await mismatchAct.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain("SHA-256");

        var missingAct = () => updater.DownloadAndApplyAsync(SampleRelease() with { Sha256SumsUrl = null });
        (await missingAct.Should().ThrowAsync<InvalidOperationException>())
            .Which.Message.Should().Contain("SHA256SUMS.txt");

        launched.Should().BeFalse();
    }

    [Fact]
    public async Task Update_check_network_or_http_failure_is_logged_and_displayed_instead_of_claiming_up_to_date()
    {
        var logger = new RecordingLogger();
        var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.Forbidden));
        using var updater = new UpdaterService(
            logger: logger,
            trustOptions: CreatePinnedTrustOptions(),
            stagingRootDirectory: _tempRoot,
            messageHandler: handler);

        var settings = AppSettings.CreateDefault(new DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc));
        settings.UpdateUpdateCheck(true, new DateTime(2026, 12, 11, 0, 1, 0, DateTimeKind.Utc));

        var vm = new UpdateViewModel(
            updater,
            new StubSettingsRepo(settings),
            logger: logger);

        await vm.CheckForUpdateAsync();

        vm.HasError.Should().BeTrue();
        vm.IsUpdateAvailable.Should().BeFalse();
        vm.StatusMessage.Should().Contain("Không thể kiểm tra cập nhật");
        vm.StatusMessage.Should().NotContain("GitHub");
        vm.StatusMessage.Should().NotContain("Cong-ty-TNNH-Q-Tech");
        vm.StatusMessage.Should().NotContain("Đang dùng phiên bản mới nhất");
        logger.Warnings.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Custom_https_update_feed_and_cdn_host_are_supported_without_exposing_github_strings()
    {
        var msiBytes = Encoding.UTF8.GetBytes("custom-cdn-signed-msi-v99.0.0");
        var manifest = BuildManifest(msiBytes, "EduFocus-99.0.0-win-x64.msi");
        var customFeedJson = $$"""
        [
          {
            "tag_name": "v99.0.0",
            "body": "Neutral CDN release",
            "draft": false,
            "prerelease": false,
            "assets": [
              {
                "name": "EduFocus-99.0.0-win-x64.msi",
                "browser_download_url": "https://cdn.edufocus.vn/releases/v99.0.0/EduFocus-99.0.0-win-x64.msi",
                "size": {{msiBytes.Length}}
              },
              {
                "name": "SHA256SUMS.txt",
                "browser_download_url": "https://cdn.edufocus.vn/releases/v99.0.0/SHA256SUMS.txt",
                "size": {{manifest.Length}}
              }
            ]
          }
        ]
        """;

        var verifier = new StubPackageVerifier
        {
            MsiResult = new AuthenticodeVerificationResult(
                AuthenticodeTrustStatus.Valid,
                0,
                UsedCachedRevocationFallback: false,
                _trustedPublisher),
            InstalledSigners =
            {
                [_appExePath] = _trustedPublisher,
                [_serviceExePath] = _trustedPublisher,
            },
        };

        var trust = CreatePinnedTrustOptions() with
        {
            UpdateFeedUrl = "https://updates.edufocus.vn/v1/releases.json",
            AdditionalAllowedDownloadHosts = UpdaterTrustOptions.ParseHostSet(["cdn.edufocus.vn"]),
        };

        var launchedMsi = string.Empty;
        var handler = new StubHttpHandler(req =>
        {
            if (req.RequestUri!.Host == "updates.edufocus.vn")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(customFeedJson, Encoding.UTF8, "application/json"),
                };
            }

            if (req.RequestUri.AbsolutePath.EndsWith("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(manifest, Encoding.UTF8, "text/plain"),
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(msiBytes),
            };
        });

        using var updater = new UpdaterService(
            trustOptions: trust,
            verifier: verifier,
            stagingRootDirectory: _tempRoot,
            messageHandler: handler,
            installerLauncher: path =>
            {
                launchedMsi = path;
                return true;
            },
            requestApplicationShutdown: () => { });

        var release = await updater.CheckForUpdateAsync();
        release.Should().NotBeNull();
        release!.Version.Should().Be("99.0.0");

        await updater.DownloadAndApplyAsync(release);
        launchedMsi.Should().EndWith(".msi");

        var insecureFeedAct = () => new UpdaterService(
            trustOptions: CreatePinnedTrustOptions() with { UpdateFeedUrl = "http://updates.edufocus.vn/releases.json" },
            stagingRootDirectory: _tempRoot);
        insecureFeedAct.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void CleanupStaleStagingDirectories_deletes_expired_staging_folders_and_preserves_fresh_or_unrelated_ones()
    {
        var now = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        var staleDir = Path.Combine(_tempRoot, "EduFocus-update-stale123");
        var freshDir = Path.Combine(_tempRoot, "EduFocus-update-fresh456");
        var otherDir = Path.Combine(_tempRoot, "KeepOtherFolder");

        Directory.CreateDirectory(staleDir);
        Directory.CreateDirectory(freshDir);
        Directory.CreateDirectory(otherDir);

        var staleMsi = Path.Combine(staleDir, "EduFocus-2.6.3.msi");
        var freshMsi = Path.Combine(freshDir, "EduFocus-2.7.0.msi");
        File.WriteAllText(staleMsi, "stale");
        File.WriteAllText(freshMsi, "fresh");

        var staleTime = now.AddHours(-30).UtcDateTime;
        var freshTime = now.AddHours(-2).UtcDateTime;
        File.SetLastWriteTimeUtc(staleMsi, staleTime);
        Directory.SetCreationTimeUtc(staleDir, staleTime);
        Directory.SetLastWriteTimeUtc(staleDir, staleTime);

        File.SetLastWriteTimeUtc(freshMsi, freshTime);
        Directory.SetCreationTimeUtc(freshDir, freshTime);
        Directory.SetLastWriteTimeUtc(freshDir, freshTime);

        Directory.SetCreationTimeUtc(otherDir, staleTime);
        Directory.SetLastWriteTimeUtc(otherDir, staleTime);

        using var updater = new UpdaterService(
            trustOptions: CreatePinnedTrustOptions(),
            stagingRootDirectory: _tempRoot);

        var removed = updater.CleanupStaleStagingDirectories(TimeSpan.FromHours(24), now);

        removed.Should().Be(1);
        Directory.Exists(staleDir).Should().BeFalse();
        Directory.Exists(freshDir).Should().BeTrue();
        Directory.Exists(otherDir).Should().BeTrue();
    }

    [Fact]
    public void CleanupStaleStagingDirectories_immediately_deletes_already_applied_version_on_post_upgrade_startup()
    {
        var now = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        var appliedDir = Path.Combine(_tempRoot, "EduFocus-update-applied789");
        var pendingNewerDir = Path.Combine(_tempRoot, "EduFocus-update-newer999");

        Directory.CreateDirectory(appliedDir);
        Directory.CreateDirectory(pendingNewerDir);

        // CurrentVersion in test assembly is 1.0.0: 1.0.0 is already applied, 99.0.0 is still newer.
        var appliedMsi = Path.Combine(appliedDir, $"EduFocus-{UpdaterService.CurrentVersion}.msi");
        var newerMsi = Path.Combine(pendingNewerDir, "EduFocus-99.0.0.msi");
        File.WriteAllText(appliedMsi, "applied");
        File.WriteAllText(newerMsi, "pending");

        var oneMinuteAgo = now.AddMinutes(-1).UtcDateTime;
        foreach (var (dir, file) in new[] { (appliedDir, appliedMsi), (pendingNewerDir, newerMsi) })
        {
            File.SetLastWriteTimeUtc(file, oneMinuteAgo);
            Directory.SetCreationTimeUtc(dir, oneMinuteAgo);
            Directory.SetLastWriteTimeUtc(dir, oneMinuteAgo);
        }

        using var updater = new UpdaterService(
            trustOptions: CreatePinnedTrustOptions(),
            stagingRootDirectory: _tempRoot);

        var removed = updater.CleanupStaleStagingDirectories(TimeSpan.FromHours(24), now);

        removed.Should().Be(1);
        Directory.Exists(appliedDir).Should().BeFalse();
        Directory.Exists(pendingNewerDir).Should().BeTrue();
    }

    [Fact]
    public void UpdaterTrustOptions_parses_assembly_metadata_pins_and_App_classifies_fatal_dispatcher_exceptions()
    {
        var spki = new string('A', 64);
        var thumb = new string('B', 40);
        var parsedSpki = UpdaterTrustOptions.ParseHexSet([$" {spki.ToLowerInvariant()} ; invalid-token "]);
        var parsedThumbs = UpdaterTrustOptions.ParseHexSet([$"{thumb[..2]}:{string.Join(":", Enumerable.Range(1, 19).Select(i => thumb.Substring(i * 2, 2)))}" ]);

        parsedSpki.Should().ContainSingle().Which.Should().Be(spki);
        parsedThumbs.Should().ContainSingle().Which.Should().Be(thumb);

        EduFocus.WPF.App.IsFatalDispatcherException(new InvalidOperationException("ui glitch")).Should().BeFalse();
        EduFocus.WPF.App.IsFatalDispatcherException(new OutOfMemoryException()).Should().BeTrue();
        EduFocus.WPF.App.IsFatalDispatcherException(new AggregateException(new InvalidOperationException(), new AccessViolationException()))
            .Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Installer_launch_failure_or_uac_cancel_keeps_protection_enabled_and_exit_unapproved(
        bool throwUacCancelled)
    {
        var msiBytes = Encoding.UTF8.GetBytes("signed-msi-payload-v99.0.0");
        var releaseJson = BuildGitHubReleaseListJson("v99.0.0", msiBytes.Length);
        var exitState = new AppExitState();
        var protection = new RecordingProtectionUseCase();
        var shutdownCalled = false;

        using var updater = CreateFullFlowUpdater(
            releaseJson,
            msiBytes,
            BuildManifest(msiBytes, "EduFocus-99.0.0-win-x64.msi"),
            exitState,
            _ =>
            {
                if (throwUacCancelled)
                    throw new Win32Exception(1223, "The operation was canceled by the user.");
                return false;
            },
            () => shutdownCalled = true);

        var settings = CreateProtectionAndUpdateEnabledSettings();
        var vm = new UpdateViewModel(
            updater,
            new StubSettingsRepo(settings),
            new AuthenticatedParentStub(),
            protection,
            exitState,
            new RecordingLogger());

        await vm.CheckForUpdateAsync();
        vm.IsUpdateAvailable.Should().BeTrue();

        await vm.DownloadAndInstallAsync();

        protection.DisableForExitCalls.Should().Be(0);
        exitState.IsExitApproved.Should().BeFalse();
        shutdownCalled.Should().BeFalse();
        vm.HasError.Should().BeTrue();
        vm.IsDownloading.Should().BeFalse();
        vm.CanInteract.Should().BeTrue();
    }

    [Fact]
    public async Task Successful_installer_launch_runs_before_disabling_protection_and_approving_exit()
    {
        var msiBytes = Encoding.UTF8.GetBytes("signed-msi-payload-v99.0.0");
        var releaseJson = BuildGitHubReleaseListJson("v99.0.0", msiBytes.Length);
        var exitState = new AppExitState();
        var timeline = new List<string>();
        var protection = new RecordingProtectionUseCase(
            onDisableForExit: () => timeline.Add("disable_for_exit"));

        using var updater = CreateFullFlowUpdater(
            releaseJson,
            msiBytes,
            BuildManifest(msiBytes, "EduFocus-99.0.0-win-x64.msi"),
            exitState,
            _ =>
            {
                exitState.IsExitApproved.Should().BeFalse();
                timeline.Add("launch_msi");
                return true;
            },
            () =>
            {
                exitState.IsExitApproved.Should().BeTrue();
                timeline.Add("shutdown");
            });

        var settings = CreateProtectionAndUpdateEnabledSettings();
        var vm = new UpdateViewModel(
            updater,
            new StubSettingsRepo(settings),
            new AuthenticatedParentStub(),
            protection,
            exitState,
            new RecordingLogger());

        await vm.CheckForUpdateAsync();
        await vm.DownloadAndInstallAsync();

        timeline.Should().Equal("launch_msi", "disable_for_exit", "shutdown");
        protection.DisableForExitCalls.Should().Be(1);
        settings.ProtectionEnabled.Should().BeTrue("Standalone update restarts must keep ProtectionEnabled = true fail-closed in AppSettings");
        exitState.IsExitApproved.Should().BeTrue();
        vm.HasError.Should().BeFalse();
    }

    [Fact]
    public async Task Post_launch_shutdown_exception_revokes_exit_approval_and_restores_protection()
    {
        var msiBytes = Encoding.UTF8.GetBytes("signed-msi-payload-v99.0.0");
        var releaseJson = BuildGitHubReleaseListJson("v99.0.0", msiBytes.Length);
        var exitState = new AppExitState();
        var protection = new RecordingProtectionUseCase();

        using var updater = CreateFullFlowUpdater(
            releaseJson,
            msiBytes,
            BuildManifest(msiBytes, "EduFocus-99.0.0-win-x64.msi"),
            exitState,
            _ => true,
            () => throw new InvalidOperationException("Simulated shutdown failure"));

        var settings = CreateProtectionAndUpdateEnabledSettings();
        var vm = new UpdateViewModel(
            updater,
            new StubSettingsRepo(settings),
            new AuthenticatedParentStub(),
            protection,
            exitState,
            new RecordingLogger());

        await vm.CheckForUpdateAsync();
        await vm.DownloadAndInstallAsync();

        exitState.IsExitApproved.Should().BeFalse();
        protection.DisableForExitCalls.Should().Be(1);
        protection.EnableCalls.Should().Be(1);
        vm.HasError.Should().BeTrue();
        vm.IsDownloading.Should().BeFalse();
    }

    [Fact]
    public async Task Service_managed_msi_upgrade_keeps_protection_enabled_fail_closed_and_builds_env_safe_relaunch_process()
    {
        var msiBytes = Encoding.UTF8.GetBytes("signed-service-managed-msi");
        var releaseJson = BuildGitHubReleaseListJson("v99.0.0", msiBytes.Length);
        var exitState = new AppExitState();
        var protection = new RecordingProtectionUseCase();
        var shutdownRequested = false;

        using var updater = CreateFullFlowUpdater(
            releaseJson,
            msiBytes,
            BuildManifest(msiBytes, "EduFocus-99.0.0-win-x64.msi"),
            exitState,
            _ => true,
            () => shutdownRequested = true);

        var settings = CreateProtectionAndUpdateEnabledSettings();
        var vm = new UpdateViewModel(
            updater,
            new StubSettingsRepo(settings),
            new AuthenticatedParentStub(),
            protection,
            exitState,
            new RecordingLogger(),
            new ProtectionHostModeOptions { ServiceManaged = true });

        await vm.CheckForUpdateAsync();
        await vm.DownloadAndInstallAsync();

        shutdownRequested.Should().BeTrue();
        exitState.IsExitApproved.Should().BeTrue();
        protection.DisableForExitCalls.Should().Be(0, "ServiceManaged upgrades must keep AppSettings.ProtectionEnabled = true fail-closed in SQLite");
        settings.ProtectionEnabled.Should().BeTrue();

        var trickyMsiPath = @"C:\ProgramData\EduFocus\Updates\EduFocus-update-$('$(calc)')\EduFocus-99.0.0.msi";
        var startInfo = UpdaterService.BuildInstallerAndRelaunchStartInfo(trickyMsiPath, _appExePath);
        startInfo.UseShellExecute.Should().BeFalse();
        if (startInfo.FileName.EndsWith("powershell.exe", StringComparison.OrdinalIgnoreCase))
        {
            startInfo.CreateNoWindow.Should().BeTrue();
            startInfo.Environment["EDUFOCUS_MSI_PATH"].Should().Be(trickyMsiPath);
            startInfo.Environment["EDUFOCUS_RELAUNCH_EXE"].Should().Be(_appExePath);
            var joinedArgs = string.Join(" ", startInfo.ArgumentList);
            joinedArgs.Should().NotContain("calc", "paths must be passed via environment variables, never interpolated into script text");
            joinedArgs.Should().Contain("'/qb!'", "Basic UI must hide Cancel button so students cannot abort mid-upgrade");
            joinedArgs.Should().Contain("finally", "EduFocus.exe must always be relaunched even if msiexec fails or rolls back");
        }
        else
        {
            startInfo.ArgumentList.Should().Contain("/qb!");
        }
    }

    [Theory]
    [InlineData("v2.7.0-rc.10", "2.7.0-rc.2", true)]
    [InlineData("2.7.0-rc.2", "2.7.0-rc.10", false)]
    [InlineData("v2.7.0", "2.7.0-rc.10", true)]
    [InlineData("v2.7.0-rc.10", "2.7.0", false)]
    [InlineData("v2.7.0-beta.1", "2.7.0-alpha.12", true)]
    [InlineData("v2.7.0-alpha.1", "2.7.0-alpha", true)]
    [InlineData("v2.7.0-alpha", "2.7.0-alpha.1", false)]
    [InlineData("v2.7.0-1", "2.7.0-alpha", false)]
    public void IsNewerVersion_compares_prerelease_identifiers_per_SemVer_2_0_0(
        string candidateTag,
        string currentVersion,
        bool expected)
    {
        UpdaterService.IsNewerVersion(candidateTag, currentVersion, candidateIsPreRelease: candidateTag.Contains('-'))
            .Should()
            .Be(expected);
    }

    private UpdaterTrustOptions CreatePinnedTrustOptions() => new()
    {
        PinnedPublicKeySpkiSha256 = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            _trustedPublisher.PublicKeySpkiSha256,
        },
        PinnedThumbprints = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            _trustedPublisher.CertificateThumbprintSha256,
        },
        InstalledAppExecutablePath = _appExePath,
        InstalledServiceExecutablePath = _serviceExePath,
        RequireSamePublisherAsInstalledBinaries = true,
        RequireSha256Manifest = true,
        EnforceAuthenticode = true,
    };

    private UpdaterService CreateUpdater(
        byte[] msiBytes,
        string manifestContent,
        IUpdatePackageVerifier verifier,
        UpdaterTrustOptions trustOptions,
        Func<string, bool> launcher,
        Action? onShutdown = null,
        RecordingLogger? logger = null)
    {
        var handler = new StubHttpHandler(request =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(manifestContent, Encoding.UTF8, "text/plain"),
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(msiBytes),
            };
        });

        return new UpdaterService(
            logger: logger,
            trustOptions: trustOptions,
            verifier: verifier,
            stagingRootDirectory: _tempRoot,
            messageHandler: handler,
            installerLauncher: launcher,
            requestApplicationShutdown: onShutdown ?? (() => { }));
    }

    private static string BuildManifest(byte[] payload, string fileName) =>
        $"{Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant()}  {fileName}\n";

    private static ReleaseInfo SampleRelease() => new(
        "99.0.0",
        "v99.0.0",
        "Security update",
        "https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/releases/download/v99.0.0/EduFocus-99.0.0-win-x64.msi",
        1024,
        "https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/releases/download/v99.0.0/SHA256SUMS.txt");

    private sealed class StubPackageVerifier : IUpdatePackageVerifier
    {
        public AuthenticodeVerificationResult MsiResult { get; init; } =
            new(AuthenticodeTrustStatus.Unsigned, WindowsAuthenticodePackageVerifier.HrTrustENoSignature, false, null);

        public Dictionary<string, AuthenticodeSignerIdentity> InstalledSigners { get; } =
            new(StringComparer.OrdinalIgnoreCase);

        public AuthenticodeVerificationResult VerifyFile(string filePath, bool allowCachedRevocationFallback) =>
            MsiResult;

        public AuthenticodeSignerIdentity? TryReadSigner(string filePath) =>
            InstalledSigners.GetValueOrDefault(filePath);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }

    private sealed class StubSettingsRepo(AppSettings stored) : IAppSettingsRepository
    {
        public Task<AppSettings?> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<AppSettings?>(stored);

        public Task AddAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task UpdateAsync(AppSettings settings, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    private UpdaterService CreateFullFlowUpdater(
        string releaseJson,
        byte[] msiBytes,
        string manifestContent,
        AppExitState exitState,
        Func<string, bool> launcher,
        Action onShutdown)
    {
        var verifier = new StubPackageVerifier
        {
            MsiResult = new AuthenticodeVerificationResult(
                AuthenticodeTrustStatus.Valid,
                0,
                UsedCachedRevocationFallback: false,
                _trustedPublisher),
            InstalledSigners =
            {
                [_appExePath] = _trustedPublisher,
                [_serviceExePath] = _trustedPublisher,
            },
        };

        var handler = new StubHttpHandler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/releases", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(releaseJson, Encoding.UTF8, "application/json"),
                };
            }

            if (path.EndsWith("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(manifestContent, Encoding.UTF8, "text/plain"),
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(msiBytes),
            };
        });

        return new UpdaterService(
            exitState: exitState,
            trustOptions: CreatePinnedTrustOptions(),
            verifier: verifier,
            stagingRootDirectory: _tempRoot,
            messageHandler: handler,
            installerLauncher: launcher,
            requestApplicationShutdown: onShutdown);
    }

    private static string BuildGitHubReleaseListJson(string tag, int sizeBytes) =>
        $$"""
        [
          {
            "tag_name": "{{tag}}",
            "body": "Test release",
            "draft": false,
            "prerelease": false,
            "assets": [
              {
                "name": "EduFocus-99.0.0-win-x64.msi",
                "browser_download_url": "https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/releases/download/{{tag}}/EduFocus-99.0.0-win-x64.msi",
                "size": {{sizeBytes}}
              },
              {
                "name": "SHA256SUMS.txt",
                "browser_download_url": "https://github.com/Cong-ty-TNNH-Q-Tech/EduFocus/releases/download/{{tag}}/SHA256SUMS.txt",
                "size": 128
              }
            ]
          }
        ]
        """;

    private static AppSettings CreateProtectionAndUpdateEnabledSettings()
    {
        var now = new DateTime(2026, 12, 11, 0, 0, 0, DateTimeKind.Utc);
        var settings = AppSettings.CreateDefault(now);
        settings.UpdateUpdateCheck(true, now);
        settings.EnableProtection(now);
        return settings;
    }

    private sealed class AuthenticatedParentStub : IParentAuthorizer
    {
        public bool IsAuthenticated => true;
        public void EnsureAuthorized(string operation) { }
        public void RecordActivity() { }
        public void Lock() { }
    }

    private sealed class RecordingProtectionUseCase(Action? onDisableForExit = null) : IProtectionUseCase
    {
        public int DisableForExitCalls { get; private set; }
        public int EnableCalls { get; private set; }

        public Task<ProtectionStatus> GetStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionStatus(true, DateTime.UtcNow, true));

        public Task<ProtectionOperationResult> EnableAsync(CancellationToken cancellationToken = default)
        {
            EnableCalls++;
            return Task.FromResult(new ProtectionOperationResult(new ProtectionStatus(true, DateTime.UtcNow, true), true, []));
        }

        public Task<ProtectionOperationResult> DisableAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionOperationResult(new ProtectionStatus(false, null, true), true, []));

        public Task<ProtectionOperationResult> DisableForExitAsync(CancellationToken cancellationToken = default)
        {
            DisableForExitCalls++;
            onDisableForExit?.Invoke();
            return Task.FromResult(new ProtectionOperationResult(new ProtectionStatus(false, null, true), true, []));
        }

        public Task<ProtectionOperationResult> ReconcileAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ProtectionOperationResult(new ProtectionStatus(true, DateTime.UtcNow, true), false, []));

        public Task<ProtectionOperationResult> EnableForScheduleAsync(CancellationToken cancellationToken = default) =>
            EnableAsync(cancellationToken);

        public Task<ProtectionOperationResult> DisableForScheduleAsync(CancellationToken cancellationToken = default) =>
            DisableAsync(cancellationToken);
    }
}
