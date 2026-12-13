using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Xml.Linq;
using EduFocus.Domain.Security;
using EduFocus.WPF.Services;
using EduFocus.WPF.ViewModels;
using FluentAssertions;

namespace EduFocus.WPF.Tests;

public sealed class InstallerAndRecoveryResetTests
{
    [Fact]
    public void MainWindow_approves_exit_on_RestartManager_query_and_end_session_and_revokes_on_cancelled_session()
    {
        var exitState = new AppExitState();
        var shutdownCalls = 0;

        var queryHandled = false;
        var queryResult = MainWindow.ProcessSessionWindowMessage(
            MainWindow.WmQueryEndSession,
            IntPtr.Zero,
            exitState,
            () => shutdownCalls++,
            ref queryHandled);

        queryHandled.Should().BeTrue();
        queryResult.Should().Be(new IntPtr(1));
        exitState.IsExitApproved.Should().BeTrue();
        shutdownCalls.Should().Be(0);

        // If another desktop app cancels logoff/restart (wParam == 0), exit approval
        // must be revoked so Alt+F4 cannot close EduFocus without the parent PIN.
        var cancelledHandled = false;
        _ = MainWindow.ProcessSessionWindowMessage(
            MainWindow.WmEndSession,
            IntPtr.Zero,
            exitState,
            () => shutdownCalls++,
            ref cancelledHandled);

        exitState.IsExitApproved.Should().BeFalse();
        shutdownCalls.Should().Be(0);

        // Confirmed WM_ENDSESSION (wParam == 1) approves exit and requests clean shutdown.
        var confirmedHandled = false;
        _ = MainWindow.ProcessSessionWindowMessage(
            MainWindow.WmEndSession,
            new IntPtr(1),
            exitState,
            () => shutdownCalls++,
            ref confirmedHandled);

        confirmedHandled.Should().BeTrue();
        exitState.IsExitApproved.Should().BeTrue();
        shutdownCalls.Should().Be(1);
    }

    [Fact]
    public void InstallerShutdownSignal_restricts_Modify_rights_strictly_to_SYSTEM_and_Administrators()
    {
        var security = InstallerShutdownSignal.BuildRestrictedSecurity();
        security.AreAccessRulesProtected.Should().BeTrue();

        var systemSid = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var adminSid = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

        var rules = security
            .GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .Cast<EventWaitHandleAccessRule>()
            .ToList();

        rules.Should().NotBeEmpty();
        foreach (var rule in rules)
        {
            rule.AccessControlType.Should().Be(AccessControlType.Allow);
            var isPrivileged = rule.IdentityReference.Equals(systemSid) || rule.IdentityReference.Equals(adminSid);
            if (!isPrivileged)
            {
                (rule.EventWaitHandleRights & EventWaitHandleRights.Modify)
                    .Should()
                    .Be(0, "non-admin users must not be able to spoof the installer shutdown signal");
            }
        }
    }

    [Fact]
    public void Product_wxs_avoids_30s_unprivileged_CloseMessage_hang_and_schedules_elevated_SignalInstallerShutdown()
    {
        var repoRoot = ResolveRepoRoot();
        var wxsDoc = XDocument.Load(Path.Combine(repoRoot, "installer", "Product.wxs"));
        XNamespace wixNs = "http://wixtoolset.org/schemas/v4/wxs";
        XNamespace utilNs = "http://wixtoolset.org/schemas/v4/wxs/util";

        var closeApp = wxsDoc.Descendants(utilNs + "CloseApplication").Single();
        closeApp.Attribute("Target")?.Value.Should().Be("EduFocus.exe");
        closeApp.Attribute("CloseMessage")?.Value.Should().Be("no");
        closeApp.Attribute("ElevatedCloseMessage")?.Value.Should().Be("no");
        closeApp.Attribute("Timeout")?.Value.Should().Be("5");

        var signalAction = wxsDoc.Descendants(wixNs + "CustomAction")
            .Single(ca => ca.Attribute("Id")?.Value == "SignalInstallerShutdown");
        signalAction.Attribute("ExeCommand")?.Value.Should().Contain("--installer-shutdown");
        signalAction.Attribute("Impersonate")?.Value.Should().Be("no");

        var sequenceEntry = wxsDoc.Descendants(wixNs + "InstallExecuteSequence")
            .Elements(wixNs + "Custom")
            .Single(c => c.Attribute("Action")?.Value == "SignalInstallerShutdown");
        sequenceEntry.Attribute("After")?.Value.Should().Be("InstallInitialize");
        sequenceEntry.Attribute("Condition")?.Value.Should().Be("Installed");
    }

    [Fact]
    public void Recovery_code_inputs_allow_64_char_whitespace_padded_paste_and_prevalidate_format_before_lockout()
    {
        var repoRoot = ResolveRepoRoot();
        XNamespace xamlNs = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        XNamespace xNs = "http://schemas.microsoft.com/winfx/2006/xaml";

        var parentXaml = XDocument.Load(Path.Combine(repoRoot, "src", "EduFocus.WPF", "ParentModeWindow.xaml"));
        var recoveryBox = parentXaml.Descendants(xamlNs + "PasswordBox")
            .Single(pb => pb.Attribute(xNs + "Name")?.Value == "RecoveryCodeBox");
        recoveryBox.Attribute("MaxLength")?.Value.Should().Be("64");

        var onboardingXaml = XDocument.Load(Path.Combine(repoRoot, "src", "EduFocus.WPF", "OnboardingWindow.xaml"));
        var resumeRecoveryBox = onboardingXaml.Descendants(xamlNs + "PasswordBox")
            .Single(pb => pb.Attribute(xNs + "Name")?.Value == "ResumeRecoveryCodeBox");
        resumeRecoveryBox.Attribute("MaxLength")?.Value.Should().Be("64");

        // Pasted valid code with leading/trailing spaces and spaced hyphens (>16 chars) passes validation.
        const string paddedValidCode = "   ABCD - EFGH - JKLM   ";
        paddedValidCode.Length.Should().BeGreaterThan(16);
        ParentModeViewModel.TryValidateRecoveryCodeInput(paddedValidCode, "Nhập mã khôi phục.", out var validError)
            .Should()
            .BeTrue();
        validError.Should().BeEmpty();
        ParentRecoveryCode.Normalize(paddedValidCode).Should().Be("ABCDEFGHJKLM");

        // Truncated (11 chars) or ambiguous (0/1/I/O) paste fails format check immediately without consuming lockout attempts.
        ParentModeViewModel.TryValidateRecoveryCodeInput("ABCD-EFGH-JKL", "Nhập mã khôi phục.", out var shortError)
            .Should()
            .BeFalse();
        shortError.Should().Contain("12 ký tự");

        ParentModeViewModel.TryValidateRecoveryCodeInput("ABCD-EFGH-01IO", "Nhập mã khôi phục.", out var alphabetError)
            .Should()
            .BeFalse();
        alphabetError.Should().Contain("0, 1, I, O");
    }

    private static string ResolveRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "EduFocus.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate EduFocus.slnx repository root.");
    }
}
