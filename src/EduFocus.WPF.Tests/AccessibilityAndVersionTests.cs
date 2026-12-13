using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Xml.Linq;
using EduFocus.Domain.Privacy;
using EduFocus.UseCases.Cloud;
using EduFocus.WPF.Services;
using FluentAssertions;

namespace EduFocus.WPF.Tests;

public sealed class AccessibilityAndVersionTests
{
    [Fact]
    public void DesignSystem_defines_visible_keyboard_focus_style_and_focusable_sidebar()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                _ = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                var dict = new ResourceDictionary
                {
                    Source = new Uri("pack://application:,,,/EduFocus;component/Themes/DesignSystem.xaml", UriKind.Absolute),
                };

                var focusStyle = dict["KeyboardFocusVisual"] as Style;
                focusStyle.Should().NotBeNull();

                var sidebarItemStyle = (Style)dict["SidebarNavItem"];
                var sidebarFocusSetter = sidebarItemStyle.Setters
                    .OfType<Setter>()
                    .FirstOrDefault(s => s.Property == FrameworkElement.FocusVisualStyleProperty);
                sidebarFocusSetter.Should().NotBeNull();
                sidebarFocusSetter!.Value.Should().BeSameAs(focusStyle);

                var sidebarListStyle = (Style)dict["SidebarNavList"];
                var focusableSetter = sidebarListStyle.Setters
                    .OfType<Setter>()
                    .FirstOrDefault(s => s.Property == UIElement.FocusableProperty);
                focusableSetter.Should().BeNull("SidebarNavList must remain keyboard-focusable for Tab/Arrow navigation");

                var tabItemStyle = (Style)dict["NavTabItem"];
                var tabFocusSetter = tabItemStyle.Setters
                    .OfType<Setter>()
                    .FirstOrDefault(s => s.Property == FrameworkElement.FocusVisualStyleProperty);
                tabFocusSetter.Should().NotBeNull();
                tabFocusSetter!.Value.Should().BeSameAs(focusStyle);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
        {
            throw new InvalidOperationException("STA accessibility style verification failed.", failure);
        }
    }

    [Fact]
    public void Wpf_xaml_files_have_no_null_focus_visuals_no_hardcoded_2_0_versions_and_have_automation_labels()
    {
        var wpfDir = ResolveWpfProjectDirectory();
        var xamlFiles = Directory.GetFiles(wpfDir, "*.xaml", SearchOption.AllDirectories);
        xamlFiles.Should().NotBeEmpty();

        foreach (var file in xamlFiles)
        {
            var content = File.ReadAllText(file);
            content.Should().NotContain(
                "FocusVisualStyle=\"{x:Null}\"",
                $"interactive focus ring must not be suppressed in {Path.GetFileName(file)}");
            content.Should().NotContain("EduFocus 2.0.0");
            content.Should().NotContain("\"EduFocus 2.0\"");
        }

        var mainWindowXaml = File.ReadAllText(Path.Combine(wpfDir, "MainWindow.xaml"));
        mainWindowXaml.Should().Contain("StudentSidebarNav");
        mainWindowXaml.Should().Contain("OpenParentModeButton");
        mainWindowXaml.Should().Contain("FocusAudioToggleButton");
        mainWindowXaml.Should().Contain("FocusAudioVolumeSlider");
        mainWindowXaml.Should().Contain("StudentFatiguePromptBanner");
        mainWindowXaml.Should().Contain("DismissFatiguePromptButton");

        var parentModeXaml = File.ReadAllText(Path.Combine(wpfDir, "ParentModeWindow.xaml"));
        parentModeXaml.Should().Contain("ParentSidebarNav");
        parentModeXaml.Should().Contain("ParentLoginPinBox");
        parentModeXaml.Should().Contain("ProtectionTabToggleButton");
        parentModeXaml.Should().Contain("CalibrateGazeButton");
        parentModeXaml.Should().Contain("ResetGazeCalibrationButton");
        parentModeXaml.Should().Contain("AllowNoteTakingDownGazeCheckBox");
        parentModeXaml.Should().Contain("ReportYawnCountTile");
        parentModeXaml.Should().Contain("ReportGazeDistractedTile");
        parentModeXaml.Should().Contain("ReportDrowsyDurationTile");
        parentModeXaml.Should().Contain("ScheduleStartTimeBox");
        parentModeXaml.Should().Contain("BlockRuleValueBox");
        parentModeXaml.Should().Contain("CloudDesktopNameBox");
        parentModeXaml.Should().Contain("PrivacyDeletePinBox");
        parentModeXaml.Should().Contain("PrivacyDeleteConfirmationBox");
        parentModeXaml.Should().Contain("CloudDeleteConfirmationBox");
        parentModeXaml.Should().Contain("IssuedRecoveryCodeBox");
        parentModeXaml.Should().Contain("AcknowledgeRecoveryCodeButton");
        parentModeXaml.Should().Contain("KeyboardNavigation.TabNavigation=\"Local\"");
        parentModeXaml.Should().NotContain("TabIndex=\"20\"");
        parentModeXaml.Should().NotContain("TabIndex=\"21\"");
        parentModeXaml.Should().NotContain("TabIndex=\"22\"");
    }

    [Fact]
    public void TrayIconService_ResolveVisualState_distinguishes_disabled_degraded_and_healthy_states()
    {
        var disabled = TrayIconService.ResolveVisualState(isEnabled: false, isDegraded: false);
        disabled.Icon.Should().BeSameAs(System.Drawing.SystemIcons.Warning);
        disabled.MenuStatusText.Should().Be("Trạng thái: Chưa bảo vệ");

        var degraded = TrayIconService.ResolveVisualState(isEnabled: true, isDegraded: true);
        degraded.Icon.Should().BeSameAs(System.Drawing.SystemIcons.Warning);
        degraded.MenuStatusText.Should().Be("Trạng thái: Bảo vệ gặp sự cố");

        var healthy = TrayIconService.ResolveVisualState(isEnabled: true, isDegraded: false);
        healthy.Icon.Should().BeSameAs(System.Drawing.SystemIcons.Shield);
        healthy.MenuStatusText.Should().Be("Trạng thái: Đang bảo vệ");
    }

    [Fact]
    public void AppVersionInfo_reads_dynamic_assembly_informational_version_without_commit_hash()
    {
        var asmName = new AssemblyName("EduFocus.VersionProbe");
        var builder = AssemblyBuilder.DefineDynamicAssembly(asmName, AssemblyBuilderAccess.Run);
        var attrCtor = typeof(AssemblyInformationalVersionAttribute).GetConstructor([typeof(string)])!;
        builder.SetCustomAttribute(new CustomAttributeBuilder(attrCtor, ["2.5.3-rc.2+9f8e7d6c"]));

        AppVersionInfo.GetDisplayVersion(builder).Should().Be("2.5.3-rc.2");
        AppVersionInfo.BuildOnboardingFooter(builder).Should().Be("EduFocus 2.5.3-rc.2 · Windows 10/11");
        AppVersionInfo.BuildPrivacyNoticeSubtitle(builder).Should().StartWith("EduFocus 2.5.3-rc.2 ·");
    }

    [Fact]
    public void Wpf_and_Service_projects_and_workflows_support_prerelease_SemVer_without_CS7034()
    {
        var wpfDir = ResolveWpfProjectDirectory();
        var repoRoot = Directory.GetParent(Directory.GetParent(wpfDir)!.FullName)!.FullName;

        foreach (var relativeProj in new[]
                 {
                     Path.Combine("src", "EduFocus.WPF", "EduFocus.WPF.csproj"),
                     Path.Combine("src", "EduFocus.Service", "EduFocus.Service.csproj"),
                 })
        {
            var xml = File.ReadAllText(Path.Combine(repoRoot, relativeProj));
            xml.Should().NotContain("<AssemblyVersion>$(Version)</AssemblyVersion>");
            xml.Should().NotContain("<FileVersion>$(Version)</FileVersion>");
        }

        var releaseWorkflow = File.ReadAllText(Path.Combine(repoRoot, ".github", "workflows", "release.yml"));
        releaseWorkflow.Should().Contain("-p:AssemblyVersion=\"${{ steps.ver.outputs.numeric }}\"");
        releaseWorkflow.Should().Contain("-p:FileVersion=\"${{ steps.ver.outputs.numeric }}\"");

        var ciWorkflow = File.ReadAllText(Path.Combine(repoRoot, ".github", "workflows", "ci.yml"));
        ciWorkflow.Should().Contain("id: ci_version");
        ciWorkflow.Should().Contain("git ls-remote --tags");
        ciWorkflow.Should().Contain("-p:Version=${{ steps.ci_version.outputs.version }}");
        ciWorkflow.Should().Contain("$numeric-ci.$($env:RUN_NUMBER)");
        ciWorkflow.Should().NotContain("-p:Version=2.7.0-rc.1");
    }

    [Fact]
    public void Release_workflows_consent_versions_and_documentation_stay_aligned()
    {
        var wpfDir = ResolveWpfProjectDirectory();
        var repoRoot = Directory.GetParent(Directory.GetParent(wpfDir)!.FullName)!.FullName;

        var releaseWorkflow = File.ReadAllText(Path.Combine(repoRoot, ".github", "workflows", "release.yml"));
        releaseWorkflow.Should().Contain("actions/upload-artifact@");
        releaseWorkflow.Should().Contain("edufocus-release-${{ steps.ver.outputs.version }}");
        releaseWorkflow.Should().Contain("actions/download-artifact@");
        releaseWorkflow.Should().Contain("TARGET_COMMIT: ${{ needs.build.outputs.commit }}");
        releaseWorkflow.Should().Contain("--target \"$TARGET_COMMIT\"");
        releaseWorkflow.Should().Contain("group: github-release-publish-${{ needs.build.outputs.tag }}");
        releaseWorkflow.Should().Contain("--draft=false");
        releaseWorkflow.Should().Contain("already exists on commit");
        releaseWorkflow.Should().Contain("-p:UpdaterPinnedThumbprints=\"${{ steps.pins.outputs.pinned_thumbprints }}\"");
        releaseWorkflow.Should().Contain("-p:UpdaterPinnedSpkiSha256=\"${{ steps.pins.outputs.pinned_spki_sha256 }}\"");
        releaseWorkflow.Should().Contain("ALLOW_UNSIGNED_PRERELEASE");
        releaseWorkflow.Should().Contain("$requireSigning -or ($isOfficialRelease");
        releaseWorkflow.Should().Contain("Validate production Cloud Relay URL and Ed25519 license public key");
        releaseWorkflow.Should().Contain(EduFocus.Cloud.Contracts.Billing.Ed25519LicenseTokenVerifier.DefaultDevelopmentPublicKeyBase64);
        releaseWorkflow.Should().Contain("$keyBytes.Length -ne 32");

        var codeqlWorkflow = File.ReadAllText(Path.Combine(repoRoot, ".github", "workflows", "codeql.yml"));
        codeqlWorkflow.Should().Contain("maui-android");
        codeqlWorkflow.Should().Contain("dotnet build mobile/EduFocus.Parent.slnx --configuration Release");

        var mobileReleaseWorkflow = File.ReadAllText(Path.Combine(repoRoot, ".github", "workflows", "mobile-release.yml"));
        mobileReleaseWorkflow.Should().Contain("actions/upload-artifact@");
        mobileReleaseWorkflow.Should().Contain("edufocus-parent-android-${{ steps.ver.outputs.version }}");
        mobileReleaseWorkflow.Should().Contain("actions/download-artifact@");
        mobileReleaseWorkflow.Should().Contain("merge-multiple: true");
        mobileReleaseWorkflow.Should().Contain("sha256sum -c SHA256SUMS-Android.txt");
        mobileReleaseWorkflow.Should().Contain("group: github-release-publish-${{ needs.build.outputs.tag }}");
        mobileReleaseWorkflow.Should().Contain("--draft");
        mobileReleaseWorkflow.Should().NotContain("mobile/README.md");
        mobileReleaseWorkflow.Should().Contain("Validate production Cloud Relay URL");

        var privacyNotice = File.ReadAllText(Path.Combine(repoRoot, "docs", "privacy-notice.md"));
        var noticeMatch = Regex.Match(privacyNotice, @"^Phiên bản\s+(?<ver>[0-9]+\.[0-9]+)", RegexOptions.Multiline);
        noticeMatch.Success.Should().BeTrue();
        var noticeVersion = noticeMatch.Groups["ver"].Value;

        var dpia = File.ReadAllText(Path.Combine(repoRoot, "docs", "dpia.md"));
        var dpiaMatch = Regex.Match(dpia, @"^\|\s*Phiên bản hồ sơ\s*\|\s*(?<ver>[0-9]+\.[0-9]+)\s*\|", RegexOptions.Multiline);
        dpiaMatch.Success.Should().BeTrue();
        dpiaMatch.Groups["ver"].Value.Should().Be(noticeVersion);

        PrivacyNoticeVersion.Current.Should().Be(noticeVersion);
        CloudLinkService.ConsentVersion.Should().Be(noticeVersion);
        CloudLinkService.ActivitySharingConsentVersion.Should().Be(noticeVersion);

        var readmeEn = File.ReadAllText(Path.Combine(repoRoot, "README.en.md"));
        readmeEn.Should().NotContain("version/OS");

        var docFiles = new[]
        {
            Path.Combine(repoRoot, "README.md"),
            Path.Combine(repoRoot, "README.en.md"),
            Path.Combine(repoRoot, "SECURITY.md"),
            Path.Combine(repoRoot, "CHANGELOG.md"),
            Path.Combine(repoRoot, "CONTRIBUTING.md"),
            Path.Combine(repoRoot, "docs", "installer.md"),
            Path.Combine(repoRoot, "docs", "release-checklist.md"),
            Path.Combine(repoRoot, "docs", "release-process.md"),
            Path.Combine(repoRoot, "docs", "system_architecture.md"),
            Path.Combine(repoRoot, "docs", "cloud-backend.md"),
        };
        var linkRegex = new Regex(@"\[[^\]]+\]\((?!https?:|mailto:|#)(?<rel>[^)#]+)(?:#[^)]+)?\)");
        foreach (var docPath in docFiles)
        {
            var text = File.ReadAllText(docPath);
            var baseDir = Path.GetDirectoryName(docPath)!;
            foreach (Match m in linkRegex.Matches(text))
            {
                var rel = m.Groups["rel"].Value;
                var target = Path.GetFullPath(Path.Combine(baseDir, rel));
                (File.Exists(target) || Directory.Exists(target)).Should().BeTrue(
                    $"markdown link '{rel}' in {Path.GetFileName(docPath)} must resolve on disk");
            }
        }
    }

    [Fact]
    public void Installer_wxs_and_wpf_csproj_wire_windows10_build_gate_and_updater_pin_metadata()
    {
        var wpfDir = ResolveWpfProjectDirectory();
        var repoRoot = Directory.GetParent(Directory.GetParent(wpfDir)!.FullName)!.FullName;

        var wxsDoc = XDocument.Load(Path.Combine(repoRoot, "installer", "Product.wxs"));
        XNamespace wixNs = "http://wixtoolset.org/schemas/v4/wxs";
        var properties = wxsDoc.Descendants(wixNs + "Property")
            .Select(p => p.Attribute("Id")?.Value)
            .Where(id => id is not null)
            .ToHashSet(StringComparer.Ordinal);
        properties.Should().Contain("EDUFOCUS_WINDOWS_MAJOR");
        properties.Should().Contain("EDUFOCUS_WINDOWS_BUILD");

        var launchConditions = wxsDoc.Descendants(wixNs + "Launch")
            .Select(l => l.Attribute("Condition")?.Value ?? string.Empty)
            .ToArray();
        launchConditions.Should().Contain(c =>
            c.Contains("EDUFOCUS_WINDOWS_MAJOR", StringComparison.Ordinal) &&
            c.Contains("EDUFOCUS_WINDOWS_BUILD >= \"10240\"", StringComparison.Ordinal));

        var wpfCsproj = File.ReadAllText(Path.Combine(wpfDir, "EduFocus.WPF.csproj"));
        wpfCsproj.Should().Contain("Include=\"UpdaterPinnedThumbprints\"");
        wpfCsproj.Should().Contain("Include=\"UpdaterPinnedSpkiSha256\"");
        wpfCsproj.Should().Contain("Include=\"LicensePinnedPublicKeyBase64\"");

        var serviceCsproj = File.ReadAllText(Path.Combine(repoRoot, "src", "EduFocus.Service", "EduFocus.Service.csproj"));
        serviceCsproj.Should().Contain("Include=\"LicensePinnedPublicKeyBase64\"");
    }

#if !DEBUG
    [Fact]
    public void Release_build_uses_Release_EduFocus_Cloud_Contracts_assembly()
    {
        var contractsAssembly = typeof(EduFocus.Cloud.Contracts.Common.HealthResponse).Assembly;
        var config = contractsAssembly
            .GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration;
        config.Should().Be("Release");

        using var stream = File.OpenRead(contractsAssembly.Location);
        using var pe = new PEReader(stream);
        var md = pe.GetMetadataReader();
        string? metadataConfig = null;
        foreach (var handle in md.GetAssemblyDefinition().GetCustomAttributes())
        {
            var attr = md.GetCustomAttribute(handle);
            if (attr.Constructor.Kind == HandleKind.MemberReference)
            {
                var mr = md.GetMemberReference((MemberReferenceHandle)attr.Constructor);
                if (mr.Parent.Kind == HandleKind.TypeReference)
                {
                    var tr = md.GetTypeReference((TypeReferenceHandle)mr.Parent);
                    if (md.GetString(tr.Name) == nameof(AssemblyConfigurationAttribute))
                    {
                        var br = md.GetBlobReader(attr.Value);
                        _ = br.ReadUInt16();
                        metadataConfig = br.ReadSerializedString();
                    }
                }
            }
        }

        metadataConfig.Should().Be("Release");
    }
#endif

    private static string ResolveWpfProjectDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "EduFocus.WPF");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate src/EduFocus.WPF from test base directory.");
    }
}
