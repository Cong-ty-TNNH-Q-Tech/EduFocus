using System.Globalization;
using System.Runtime.Versioning;
using EduFocus.Ports.Outbound.Services;
using Microsoft.Win32;

namespace EduFocus.Infrastructure.Protection;

/// <summary>
/// Writes <c>DnsOverHttpsMode=off</c> to the Chrome/Edge machine policies while
/// protection is ON. Secure DNS is what lets a browser bypass the Windows hosts
/// file, so this turns the hosts block back into the effective layer.
/// The previous policy value (or its absence) is stored under
/// <c>HKLM\SOFTWARE\EduFocus\BrowserDnsPolicy</c> before the policy changes, so
/// restore is exact even after a crash between the two steps. Browsers read the
/// policy at startup and when it changes; a running browser may keep DoH until
/// it is restarted. Failure is a warning, never a reason to leave protection
/// OFF, because hosts and the other adapters still apply.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class BrowserDnsPolicy : IBrowserDnsPolicyPort
{
    public const string ApplyWarning =
        "Không thể tắt Secure DNS của Chrome/Edge; trình duyệt có thể bỏ qua hosts. " +
        "Hãy chạy EduFocus với quyền quản trị và khởi động lại trình duyệt.";

    public const string RestoreWarning =
        "Không thể khôi phục policy Secure DNS trước đó của trình duyệt; " +
        "policy sẽ được thử lại ở lần khởi động sau.";

    private const string BackupExistedValue = "Existed";
    private const string BackupKindValue = "Kind";
    private const string BackupDataValue = "Value";

    private static readonly RegistryView[] Views =
    [
        RegistryView.Registry64,
        RegistryView.Registry32
    ];

    private readonly BrowserDnsPolicyOptions _options;
    private readonly IAppLogger _logger;
    private readonly object _gate = new();

    public BrowserDnsPolicy(BrowserDnsPolicyOptions options, IAppLogger logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        if (string.IsNullOrWhiteSpace(options.BackupRootPath))
            throw new ArgumentException("A backup registry path is required.", nameof(options));
        if (options.Targets is null || options.Targets.Count == 0)
            throw new ArgumentException("At least one browser policy target is required.", nameof(options));

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var target in options.Targets)
        {
            if (target is null)
                throw new ArgumentException("Browser policy targets cannot be null.", nameof(options));
            if (string.IsNullOrWhiteSpace(target.Name) || target.Name.Contains('\\', StringComparison.Ordinal))
                throw new ArgumentException("Browser policy target names must be simple identifiers.", nameof(options));
            if (string.IsNullOrWhiteSpace(target.PolicyKeyPath))
                throw new ArgumentException("Browser policy target keys are required.", nameof(options));
            if (string.IsNullOrWhiteSpace(target.ValueName))
                throw new ArgumentException("Browser policy target value names are required.", nameof(options));
            if (target.ValueKind is not (RegistryValueKind.String or RegistryValueKind.ExpandString or RegistryValueKind.DWord))
                throw new ArgumentException($"Unsupported browser policy value kind '{target.ValueKind}'.", nameof(options));
            if (!names.Add(target.Name))
                throw new ArgumentException($"Duplicate browser policy target '{target.Name}'.", nameof(options));
        }

        _options = options;
    }

    public Task<IReadOnlyList<string>> ApplyAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            var failed = false;
            var pending = new List<(BrowserDnsPolicyTarget Target, RegistryView View, bool CreatedBackup)>();

            // Back up every view before changing any policy. Some Windows
            // builds expose the same physical key through both views; writing
            // first would make the second backup capture our own "off" value.
            foreach (var target in _options.Targets)
            {
                foreach (var view in Views)
                {
                    try
                    {
                        using var root = RegistryKey.OpenBaseKey(_options.Hive, view);
                        var createdBackup = EnsureBackup(root, target, view);
                        pending.Add((target, view, createdBackup));
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        failed = true;
                        LogFailure("back up", target, view, ex);
                    }
                }
            }

            var applied = 0;
            foreach (var (target, view, createdBackup) in pending)
            {
                try
                {
                    using var root = RegistryKey.OpenBaseKey(_options.Hive, view);
                    WriteDisabledPolicy(root, target);
                    applied++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    failed = true;
                    LogFailure("disable", target, view, ex);
                    if (createdBackup)
                    {
                        try
                        {
                            using var root = RegistryKey.OpenBaseKey(_options.Hive, view);
                            root.DeleteSubKeyTree(GetBackupPath(target, view), throwOnMissingSubKey: false);
                        }
                        catch (Exception cleanupEx) when (cleanupEx is not OperationCanceledException)
                        {
                        }
                    }
                }
            }

            if (applied > 0)
            {
                _logger.Info(
                    LogCategories.Protection,
                    $"Browser Secure DNS policy set to '{BrowserDnsPolicyOptions.DisabledValue}' " +
                    $"for {applied} policy target(s).");
            }

            return Task.FromResult<IReadOnlyList<string>>(failed ? [ApplyWarning] : []);
        }
    }

    public Task<IReadOnlyList<string>> RestoreAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            var restored = 0;
            var failed = false;

            foreach (var target in _options.Targets)
            {
                foreach (var view in Views)
                {
                    try
                    {
                        if (RestoreCore(target, view))
                            restored++;
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        failed = true;
                        LogFailure("restore", target, view, ex);
                    }
                }
            }

            if (restored > 0)
            {
                _logger.Info(
                    LogCategories.Protection,
                    $"Browser Secure DNS policy restored for {restored} policy target(s).");
            }

            return Task.FromResult<IReadOnlyList<string>>(failed ? [RestoreWarning] : []);
        }
    }

    private static void WriteDisabledPolicy(RegistryKey root, BrowserDnsPolicyTarget target)
    {
        using var policy = root.CreateSubKey(target.PolicyKeyPath, writable: true)
            ?? throw new InvalidOperationException(
                $"Cannot create the browser policy key '{target.PolicyKeyPath}'.");
        policy.SetValue(
            target.ValueName,
            target.DisabledValue,
            target.ValueKind);
    }

    private void LogFailure(
        string action,
        BrowserDnsPolicyTarget target,
        RegistryView view,
        Exception exception) =>
        _logger.Warning(
            LogCategories.Protection,
            $"Could not {action} the Secure DNS policy for {target.Name} ({view}): " +
            $"{exception.GetType().Name}.");

    private bool EnsureBackup(
        RegistryKey root,
        BrowserDnsPolicyTarget target,
        RegistryView view)
    {
        var backupPath = GetBackupPath(target, view);
        using (var existing = root.OpenSubKey(backupPath, writable: false))
        {
            // The original value is already recorded when Existed (written last) is present.
            if (existing is not null && existing.GetValue(BackupExistedValue) is not null)
                return false;
        }

        var exists = false;
        var kind = target.ValueKind;
        object? previous = null;

        using (var policy = root.OpenSubKey(target.PolicyKeyPath, writable: false))
        {
            if (policy is not null)
            {
                var value = policy.GetValue(
                    target.ValueName,
                    defaultValue: null,
                    RegistryValueOptions.DoNotExpandEnvironmentNames);

                if (value is not null)
                {
                    kind = policy.GetValueKind(target.ValueName);
                    if (!IsCompatibleValueKind(target.ValueKind, kind))
                    {
                        // A value we cannot reproduce exactly is left untouched
                        // so restore never destroys an administrator's policy.
                        throw new InvalidOperationException(
                            $"The existing Secure DNS policy for {target.Name} has type {kind}.");
                    }

                    previous = kind == RegistryValueKind.DWord
                        ? Convert.ToInt32(value, CultureInfo.InvariantCulture)
                        : (string)value;
                    exists = true;
                }
            }
        }

        if (view == RegistryView.Registry32
            && exists
            && MatchesDisabledValue(target, previous)
            && TryReadBackupFromView(RegistryView.Registry64, target, out var existed64, out var kind64, out var previous64))
        {
            exists = existed64;
            kind = kind64;
            previous = previous64;
        }

        using var backup = root.CreateSubKey(backupPath, writable: true)
            ?? throw new InvalidOperationException($"Cannot create the policy backup '{backupPath}'.");

        if (exists)
        {
            backup.SetValue(BackupKindValue, (int)kind, RegistryValueKind.DWord);
            backup.SetValue(
                BackupDataValue,
                previous!,
                kind == RegistryValueKind.DWord ? RegistryValueKind.DWord : RegistryValueKind.String);
        }

        // Write Existed last as the commit marker so partial backups are re-created.
        backup.SetValue(BackupExistedValue, exists ? 1 : 0, RegistryValueKind.DWord);
        return true;
    }

    private bool RestoreCore(BrowserDnsPolicyTarget target, RegistryView view)
    {
        using var root = RegistryKey.OpenBaseKey(_options.Hive, view);
        var backupPath = GetBackupPath(target, view);

        bool existed;
        RegistryValueKind kind = target.ValueKind;
        object? previous = null;

        using (var backup = root.OpenSubKey(backupPath, writable: false))
        {
            if (backup is null)
                return false;

            var existedRaw = backup.GetValue(BackupExistedValue);
            if (existedRaw is null)
                return false;

            existed = Convert.ToInt32(existedRaw, CultureInfo.InvariantCulture) == 1;

            if (existed)
            {
                kind = (RegistryValueKind)Convert.ToInt32(
                    backup.GetValue(BackupKindValue, (int)target.ValueKind),
                    CultureInfo.InvariantCulture);
                if (!IsCompatibleValueKind(target.ValueKind, kind))
                    throw new InvalidOperationException(
                        $"The browser Secure DNS policy backup has unsupported kind {kind}.");

                var rawData = backup.GetValue(BackupDataValue);
                if (kind == RegistryValueKind.DWord)
                {
                    if (rawData is null)
                        throw new InvalidOperationException(
                            "The browser Secure DNS policy backup has no value.");
                    previous = Convert.ToInt32(rawData, CultureInfo.InvariantCulture);
                }
                else
                {
                    previous = rawData as string
                        ?? throw new InvalidOperationException(
                            "The browser Secure DNS policy backup has no value.");
                }
            }
        }

        if (existed)
        {
            using var policy = root.CreateSubKey(target.PolicyKeyPath, writable: true)
                ?? throw new InvalidOperationException(
                    $"Cannot create the browser policy key '{target.PolicyKeyPath}'.");
            policy.SetValue(target.ValueName, previous!, kind);
        }
        else
        {
            using var policy = root.OpenSubKey(target.PolicyKeyPath, writable: true);
            policy?.DeleteValue(target.ValueName, throwOnMissingValue: false);
        }

        root.DeleteSubKeyTree(backupPath, throwOnMissingSubKey: false);
        return true;
    }

    private bool TryReadBackupFromView(
        RegistryView view,
        BrowserDnsPolicyTarget target,
        out bool existed,
        out RegistryValueKind kind,
        out object? previous)
    {
        existed = false;
        kind = target.ValueKind;
        previous = null;

        using var root = RegistryKey.OpenBaseKey(_options.Hive, view);
        using var backup = root.OpenSubKey(GetBackupPath(target, view), writable: false);
        if (backup is null)
            return false;

        existed = Convert.ToInt32(
            backup.GetValue(BackupExistedValue, 0),
            CultureInfo.InvariantCulture) == 1;

        if (!existed)
            return true;

        kind = (RegistryValueKind)Convert.ToInt32(
            backup.GetValue(BackupKindValue, (int)target.ValueKind),
            CultureInfo.InvariantCulture);
        var rawData = backup.GetValue(BackupDataValue);
        if (rawData is null)
            return false;

        previous = kind == RegistryValueKind.DWord
            ? Convert.ToInt32(rawData, CultureInfo.InvariantCulture)
            : rawData as string;
        return previous is not null;
    }

    private static bool IsCompatibleValueKind(RegistryValueKind expected, RegistryValueKind actual) =>
        expected == RegistryValueKind.DWord
            ? actual == RegistryValueKind.DWord
            : actual is RegistryValueKind.String or RegistryValueKind.ExpandString;

    private static bool MatchesDisabledValue(BrowserDnsPolicyTarget target, object? value) =>
        target.ValueKind == RegistryValueKind.DWord
            ? value is int intValue
              && intValue == Convert.ToInt32(target.DisabledValue, CultureInfo.InvariantCulture)
            : value is string strValue
              && string.Equals(strValue, target.DisabledValue as string, StringComparison.Ordinal);

    private string GetBackupPath(BrowserDnsPolicyTarget target, RegistryView view) =>
        $@"{_options.BackupRootPath}\{target.Name}-{ViewSuffix(view)}";

    private static string ViewSuffix(RegistryView view) =>
        view == RegistryView.Registry64 ? "64" : "32";
}
