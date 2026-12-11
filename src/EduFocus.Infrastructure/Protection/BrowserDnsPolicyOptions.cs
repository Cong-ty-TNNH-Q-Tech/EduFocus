using System.Runtime.Versioning;
using Microsoft.Win32;

namespace EduFocus.Infrastructure.Protection;

/// <summary>
/// Machine policy locations used to turn off browser Secure DNS. Defaults cover
/// Chrome, Edge, Brave, and Firefox under <c>HKLM\SOFTWARE\Policies</c> and keep the
/// previous value in EduFocus's own key so protection OFF/uninstall can restore it.
/// Tests target a unique HKCU tree and need no elevation.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed record BrowserDnsPolicyOptions
{
    public const string PolicyValueName = "DnsOverHttpsMode";
    public const string FirefoxPolicyValueName = "Enabled";
    public const string DisabledValue = "off";
    public const int FirefoxDisabledValue = 0;
    public const string DefaultBackupRootPath = @"SOFTWARE\EduFocus\BrowserDnsPolicy";

    public RegistryHive Hive { get; init; } = RegistryHive.LocalMachine;

    public string BackupRootPath { get; init; } = DefaultBackupRootPath;

    public IReadOnlyList<BrowserDnsPolicyTarget> Targets { get; init; } =
        BrowserDnsPolicyTarget.Defaults;
}

/// <summary>
/// One browser's machine policy key. <see cref="Name"/> identifies the backup
/// entry and must stay stable; <see cref="PolicyKeyPath"/> is created when the
/// browser has no policy key yet.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed record BrowserDnsPolicyTarget
{
    public BrowserDnsPolicyTarget(
        string name,
        string policyKeyPath,
        string valueName = BrowserDnsPolicyOptions.PolicyValueName,
        object? disabledValue = null,
        RegistryValueKind valueKind = RegistryValueKind.String)
    {
        Name = name;
        PolicyKeyPath = policyKeyPath;
        ValueName = valueName;
        DisabledValue = disabledValue ?? BrowserDnsPolicyOptions.DisabledValue;
        ValueKind = valueKind;
    }

    public string Name { get; init; }

    public string PolicyKeyPath { get; init; }

    public string ValueName { get; init; }

    public object DisabledValue { get; init; }

    public RegistryValueKind ValueKind { get; init; }

    public static IReadOnlyList<BrowserDnsPolicyTarget> Defaults { get; } =
    [
        new("Chrome", @"SOFTWARE\Policies\Google\Chrome"),
        new("Edge", @"SOFTWARE\Policies\Microsoft\Edge"),
        new("Brave", @"SOFTWARE\Policies\BraveSoftware\Brave"),
        new(
            "Firefox",
            @"SOFTWARE\Policies\Mozilla\Firefox\DNSOverHTTPS",
            BrowserDnsPolicyOptions.FirefoxPolicyValueName,
            BrowserDnsPolicyOptions.FirefoxDisabledValue,
            RegistryValueKind.DWord)
    ];
}
