using System.Collections.Concurrent;
using System.Threading.Channels;
using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.Privacy;
using EduFocus.Domain.Protection;
using EduFocus.Domain.ValueObjects;
using EduFocus.Infrastructure.Protection.Certificates;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;
using EduFocus.Ports.Protection;

namespace EduFocus.Infrastructure.Protection;

/// <summary>
/// Coordinates hosts, block page and process watcher (UC03, UC04, architecture
/// §6). Apply order is block page → hosts → watcher so loopback is already
/// serving before domains point at it. Any failure rolls every step back and
/// surfaces as <see cref="ProtectionEngineException"/>, except the block page
/// reporting that its port is busy, which is a degraded-but-active warning.
/// Remove reverses the order and clears rules before stopping adapters so a
/// failed stop cannot keep closing apps. Blocked attempts from both channels
/// are debounced here and persisted off the adapter threads.
/// </summary>
public sealed class ProtectionEngine : IProtectionEnginePort, IAsyncDisposable
{
    private const int MaxDomains = BlockRuleLimits.MaxEffectiveBlockedDomains;

    public const string DomainLimitExceededWarning =
        "Số lượng tên miền bị chặn vượt giới hạn 10.000 mục của tệp hosts; chỉ 10.000 mục đầu tiên được áp dụng ở tầng hệ thống.";

    public const string WatcherStopWarning =
        "Không thể dừng process watcher; các rule đã được gỡ để không tiếp tục đóng ứng dụng.";

    public const string PageStopWarning =
        "Không thể dừng block page; listener có thể vẫn mở nhưng không còn domain bị chặn.";

    public const string BrowserDnsPolicyWarning =
        "Không thể tắt Secure DNS của Chrome/Edge; trình duyệt có thể bỏ qua hosts. " +
        "Hãy chạy EduFocus với quyền quản trị và khởi động lại trình duyệt.";

    public const string BrowserDnsPolicyRestoreWarning =
        "Không thể khôi phục policy Secure DNS trước đó của trình duyệt; " +
        "policy sẽ được thử lại ở lần khởi động sau.";

    public const string CertificateAuthorityRemoveWarning =
        "Không thể gỡ chứng chỉ cục bộ khỏi kho tin cậy khi tắt bảo vệ; " +
        "hãy kiểm tra Certificate Manager (Local Computer → Trusted Root).";

    private readonly IBlockRuleRepository _rules;
    private readonly IHostsFileBlocker _hosts;
    private readonly IBlockPageServer _blockPage;
    private readonly IProcessWatcher _watcher;
    private readonly IBlockedAttemptRepository _attempts;
    private readonly IStudySessionRepository _sessions;
    private readonly IMonotonicClockPort _clock;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly ProtectionEngineOptions _options;
    private readonly IBrowserDnsPolicyPort? _browserDnsPolicy;
    private readonly ILocalCertificateAuthority? _certificateAuthority;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ConcurrentDictionary<string, TimeSpan> _lastRecorded =
        new(StringComparer.Ordinal);

    private Channel<AttemptRecord>? _queue;
    private Task? _writer;
    private volatile bool _accepting;
    private volatile bool _hostsApplied;
    private volatile bool _rulesConfigured;
    private volatile bool _blockPagePortBusy;
    private volatile bool _dnsPolicyApplied;
    private volatile bool _caTrustApplied;

    private bool IsAttemptPipelineRunning =>
        _accepting && Volatile.Read(ref _queue) is not null && _writer is not null;

    private bool HasActiveEnforcement =>
        _hostsApplied || (_rulesConfigured && (_watcher.IsRunning || _blockPage.IsRunning));

    public bool IsFullyActive =>
        _hostsApplied
        && _rulesConfigured
        && _watcher.IsRunning
        && (_blockPage.IsRunning || _blockPagePortBusy)
        && IsAttemptPipelineRunning;

    public bool IsPartiallyActive => HasActiveEnforcement && !IsFullyActive;

    public bool? IsActive => HasActiveEnforcement;

    public ProtectionEngine(
        IBlockRuleRepository rules,
        IHostsFileBlocker hosts,
        IBlockPageServer blockPage,
        IProcessWatcher watcher,
        IBlockedAttemptRepository attempts,
        IStudySessionRepository sessions,
        IMonotonicClockPort clock,
        IAppLogger logger,
        TimeProvider timeProvider,
        ProtectionEngineOptions options,
        IBrowserDnsPolicyPort? browserDnsPolicy = null,
        ILocalCertificateAuthority? certificateAuthority = null)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _hosts = hosts ?? throw new ArgumentNullException(nameof(hosts));
        _blockPage = blockPage ?? throw new ArgumentNullException(nameof(blockPage));
        _watcher = watcher ?? throw new ArgumentNullException(nameof(watcher));
        _attempts = attempts ?? throw new ArgumentNullException(nameof(attempts));
        _sessions = sessions ?? throw new ArgumentNullException(nameof(sessions));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));

        if (options is null)
            throw new ArgumentNullException(nameof(options));
        if (options.Debounce < TimeSpan.Zero || options.Debounce > TimeSpan.FromDays(1))
            throw new ArgumentOutOfRangeException(nameof(options), "Debounce must be between 0 and 1 day.");

        _options = options;
        _browserDnsPolicy = browserDnsPolicy;
        _certificateAuthority = certificateAuthority;

        _blockPage.BlockedRequestObserved += OnBlockPageHit;
        _watcher.ProcessBlockedObserved += OnProcessBlocked;
    }

    public async Task<IReadOnlyList<string>> ApplyAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ApplyCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<string>> RemoveAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await RemoveCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<string>> ReconcileAsync(
        bool shouldBeActive,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (shouldBeActive)
            {
                return IsFullyActive
                    ? await ReloadRulesCoreAsync(cancellationToken).ConfigureAwait(false)
                    : await ApplyCoreAsync(cancellationToken).ConfigureAwait(false);
            }

            try
            {
                await _hosts.SelfHealAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new ProtectionEngineException(
                    "reconcile",
                    "Could not repair the hosts file state at startup.",
                    ex);
            }

            return await RemoveCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<string>> ReloadRulesAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsFullyActive)
                return await ReloadRulesCoreAsync(cancellationToken).ConfigureAwait(false);

            return IsPartiallyActive
                ? await ApplyCoreAsync(cancellationToken).ConfigureAwait(false)
                : [];
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<IReadOnlyList<string>> ReloadRulesCoreAsync(CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var effective = await LoadRulesAsync(nowUtc, cancellationToken).ConfigureAwait(false);
        var warnings = new List<string>();
        if (effective.IsDomainListTruncated)
        {
            warnings.Add(DomainLimitExceededWarning);
            _logger.Warning(
                LogCategories.Protection,
                $"Blocked domain count ({effective.TotalDomainCount}) exceeds the hosts limit ({MaxDomains}); truncated to {MaxDomains}.");
        }

        try
        {
            _blockPage.ConfigureDomainRules(
                effective.BlockedSuffixDomains,
                effective.AllowedExactDomains,
                effective.AllowedSuffixDomains);
            _blockPage.UpdateDomains(effective.Domains);
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Protection,
                $"Could not update block page domains during live reload ({ex.GetType().Name}).");
        }

        try
        {
            await _hosts.ApplyAsync(effective.Domains, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Protection, "Could not update hosts file during live reload.", ex);
            throw new ProtectionEngineException("reload", "Could not update the hosts file.", ex);
        }

        try
        {
            _watcher.UpdateRules(effective.BlockedApps, effective.AllowedApps);
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Protection,
                $"Could not update process watcher rules during live reload ({ex.GetType().Name}).");
        }

        _logger.Info(
            LogCategories.Protection,
            $"Protection engine rules reloaded: {effective.Domains.Count} blocked domains, {effective.BlockedApps.Count} blocked apps.");
        return warnings;
    }

    public async ValueTask DisposeAsync()
    {
        _blockPage.BlockedRequestObserved -= OnBlockPageHit;
        _watcher.ProcessBlockedObserved -= OnProcessBlocked;

        _accepting = false;

        var queue = Interlocked.Exchange(ref _queue, null);
        await DrainAsync(queue, _writer).ConfigureAwait(false);
        _writer = null;
        _gate.Dispose();
    }

    private async Task<IReadOnlyList<string>> ApplyCoreAsync(CancellationToken cancellationToken)
    {
        if (IsFullyActive)
            return [];

        var repairingPartialState = HasActiveEnforcement;

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        EffectiveRules effective;
        try
        {
            effective = await LoadRulesAsync(nowUtc, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ProtectionEngineException("apply", "Could not load block rules.", ex);
        }

        var queue = Volatile.Read(ref _queue);
        if (!IsAttemptPipelineRunning || queue is null)
        {
            var staleQueue = Interlocked.Exchange(ref _queue, null);
            var staleWriter = _writer;
            _writer = null;
            await DrainAsync(staleQueue, staleWriter).ConfigureAwait(false);

            queue = Channel.CreateUnbounded<AttemptRecord>(new UnboundedChannelOptions
            {
                SingleReader = true,
                SingleWriter = false
            });

            _queue = queue;
            _writer = Task.Run(() => WriteLoopAsync(queue.Reader));
            _accepting = true;
            _lastRecorded.Clear();
        }

        var warnings = new List<string>();
        if (effective.IsDomainListTruncated)
        {
            warnings.Add(DomainLimitExceededWarning);
            _logger.Warning(
                LogCategories.Protection,
                $"Blocked domain count ({effective.TotalDomainCount}) exceeds the hosts limit ({MaxDomains}); truncated to {MaxDomains}.");
        }

        if (!_dnsPolicyApplied)
        {
            try
            {
                // Secure DNS must be off before traffic is pointed at loopback,
                // otherwise a Chromium browser can resolve the real address.
                warnings.AddRange(
                    await ApplyBrowserDnsPolicyAsync(cancellationToken).ConfigureAwait(false));
                _dnsPolicyApplied = true;
            }
            catch (OperationCanceledException)
            {
                if (!repairingPartialState)
                    await AbortApplyAsync(queue).ConfigureAwait(false);
                throw;
            }
        }

        // The HTTPS listener is only started when the root is trusted, so the
        // trust step must finish before the block page binds port 443.
        if (!_caTrustApplied)
        {
            try
            {
                warnings.AddRange(
                    await EnsureCertificateAuthorityAsync(cancellationToken).ConfigureAwait(false));
                _caTrustApplied = true;
            }
            catch (OperationCanceledException)
            {
                if (!repairingPartialState)
                    await AbortApplyAsync(queue).ConfigureAwait(false);
                throw;
            }
        }

        try
        {
            _blockPage.ConfigureDomainRules(
                effective.BlockedSuffixDomains,
                effective.AllowedExactDomains,
                effective.AllowedSuffixDomains);

            if (_blockPage.IsRunning)
            {
                _blockPage.UpdateDomains(effective.Domains);
                _blockPagePortBusy = false;
            }
            else
            {
                var page = await _blockPage
                    .StartAsync(effective.Domains, cancellationToken)
                    .ConfigureAwait(false);
                _blockPagePortBusy = !page.Started;

                if (!page.Started)
                {
                    warnings.Add(page.Warning
                        ?? "Block page không khả dụng; trạng thái bảo vệ vẫn được giữ.");
                }
                else if (!string.IsNullOrWhiteSpace(page.Warning))
                {
                    warnings.Add(page.Warning);
                }
            }
        }
        catch (OperationCanceledException)
        {
            if (!repairingPartialState)
                await AbortApplyAsync(queue).ConfigureAwait(false);
            throw;
        }
        catch (Exception ex)
        {
            if (!repairingPartialState)
                await AbortApplyAsync(queue).ConfigureAwait(false);
            throw new ProtectionEngineException(
                "apply",
                "Could not start the block page listener.",
                ex);
        }

        try
        {
            await _hosts.ApplyAsync(effective.Domains, cancellationToken).ConfigureAwait(false);
            _hostsApplied = true;

            if (_watcher.IsRunning)
            {
                _watcher.UpdateRules(effective.BlockedApps, effective.AllowedApps);
            }
            else
            {
                await _watcher
                    .StartAsync(effective.BlockedApps, effective.AllowedApps, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            if (!repairingPartialState)
                await AbortApplyAsync(queue).ConfigureAwait(false);
            throw;
        }
        catch (Exception ex)
        {
            if (!repairingPartialState)
                await AbortApplyAsync(queue).ConfigureAwait(false);
            throw new ProtectionEngineException(
                "apply",
                "Could not apply the hosts file or the process watcher.",
                ex);
        }

        _rulesConfigured = true;
        _logger.Info(
            LogCategories.Protection,
            $"Protection engine applied: {effective.Domains.Count} blocked domains, " +
            $"{effective.BlockedApps.Count} blocked apps.");
        return warnings;
    }

    private async Task AbortApplyAsync(Channel<AttemptRecord> queue)
    {
        _accepting = false;
        _rulesConfigured = false;
        _blockPagePortBusy = false;

        await TryAsync(() => _watcher.UpdateRules([], []), "clear watcher rules").ConfigureAwait(false);
        await TryAsync(() => _watcher.StopAsync(CancellationToken.None), "stop the process watcher")
            .ConfigureAwait(false);
        await TryAsync(() =>
        {
            _blockPage.ConfigureDomainRules([], [], []);
            _blockPage.UpdateDomains([]);
        }, "clear block page domains").ConfigureAwait(false);
        await TryAsync(() => _blockPage.StopAsync(CancellationToken.None), "stop the block page listener")
            .ConfigureAwait(false);
        await TryAsync(
                async () =>
                {
                    await _hosts.RestoreAsync(CancellationToken.None).ConfigureAwait(false);
                    _hostsApplied = false;
                },
                "restore the hosts file")
            .ConfigureAwait(false);
        await RestoreBrowserDnsPolicyAsync(CancellationToken.None).ConfigureAwait(false);
        _dnsPolicyApplied = false;
        await TryAsync(
                async () =>
                {
                    await RemoveCertificateAuthorityTrustAsync(CancellationToken.None)
                        .ConfigureAwait(false);
                    _caTrustApplied = false;
                },
                "remove the block-page root certificate")
            .ConfigureAwait(false);

        await DrainAsync(queue, _writer).ConfigureAwait(false);
        _writer = null;
        _queue = null;
        _lastRecorded.Clear();
    }

    private async Task<IReadOnlyList<string>> RemoveCoreAsync(CancellationToken cancellationToken)
    {
        _accepting = false;
        _rulesConfigured = false;
        _blockPagePortBusy = false;

        var queue = Interlocked.Exchange(ref _queue, null);
        var writer = _writer;
        _writer = null;

        var warnings = new List<string>();
        try
        {
            try
            {
                _watcher.UpdateRules([], []);
            }
            catch (Exception ex)
            {
                _logger.Warning(
                    LogCategories.Protection,
                    $"Could not clear watcher rules ({ex.GetType().Name}).");
            }

            try
            {
                _blockPage.ConfigureDomainRules([], [], []);
                _blockPage.UpdateDomains([]);
            }
            catch (Exception ex)
            {
                _logger.Warning(
                    LogCategories.Protection,
                    $"Could not clear block page domains ({ex.GetType().Name}).");
            }

            try
            {
                await _watcher.StopAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Warning(
                    LogCategories.Protection,
                    $"Could not stop the process watcher ({ex.GetType().Name}).");
                warnings.Add(WatcherStopWarning);
            }

            try
            {
                await _blockPage.StopAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Warning(
                    LogCategories.Protection,
                    $"Could not stop the block page ({ex.GetType().Name}).");
                warnings.Add(PageStopWarning);
            }

            Exception? hostsFailure = null;
            try
            {
                await _hosts.RestoreAsync(cancellationToken).ConfigureAwait(false);
                _hostsApplied = false;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error(LogCategories.Protection, "Could not remove the hosts block section.", ex);
                hostsFailure = ex;
            }

            if (hostsFailure is not null)
            {
                // Hosts entries still redirect domains to loopback; keep IsActive = true
                // (partially active / degraded) and retain DNS/CA state until hosts restores
                // or Apply/Reconcile repairs the stopped adapters (#176).
                throw new ProtectionEngineException(
                    "remove",
                    "Could not restore the hosts file; protection stays ON.",
                    hostsFailure);
            }

            warnings.AddRange(
                await RestoreBrowserDnsPolicyAsync(CancellationToken.None).ConfigureAwait(false));
            _dnsPolicyApplied = false;

            // Protection is OFF and the HTTPS listener has stopped, so the root no
            // longer needs to be trusted on this machine.
            warnings.AddRange(
                await RemoveCertificateAuthorityTrustAsync(CancellationToken.None).ConfigureAwait(false));
            _caTrustApplied = false;

            _logger.Info(LogCategories.Protection, "Protection engine removed.");
            return warnings;
        }
        finally
        {
            await DrainAsync(queue, writer).ConfigureAwait(false);
            _lastRecorded.Clear();
        }
    }

    private async Task<EffectiveRules> LoadRulesAsync(
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var all = await _rules.ListAsync(cancellationToken).ConfigureAwait(false);
        var domainHosts = BlockRuleLimits.ResolveEffectiveDomainHosts(all, nowUtc);

        var effectiveApps = all
            .Where(rule => rule.RuleType == RuleType.App
                && rule.MatchType == RuleMatchType.Exact
                && rule.IsEffective(nowUtc))
            .ToList();

        var allowedApps = effectiveApps
            .Where(rule => rule.Effect == BlockRuleEffect.Allow)
            .Select(rule => rule.NormalizedValue)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var allowedAppSet = allowedApps.ToHashSet(StringComparer.Ordinal);

        var blockedApps = effectiveApps
            .Where(rule => rule.Effect == BlockRuleEffect.Block
                && !allowedAppSet.Contains(rule.NormalizedValue))
            .Select(rule => rule.NormalizedValue)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        return new EffectiveRules(
            domainHosts.BoundedHosts,
            domainHosts.TotalHostCount,
            domainHosts.IsTruncated,
            domainHosts.BlockedSuffixes,
            domainHosts.AllowedExactDomains,
            domainHosts.AllowedSuffixes,
            blockedApps,
            allowedApps);
    }

    private void OnBlockPageHit(BlockPageHit hit)
    {
        if (hit is null || !_accepting)
            return;

        TryEnqueue(hit.Domain, hit.ObservedAtUtc, BlockedAttemptTargetType.Domain);
    }

    private void OnProcessBlocked(ProcessBlockedObservation observation)
    {
        if (observation is null || !_accepting)
            return;

        TryEnqueue(observation.ProcessName, observation.ObservedAtUtc, BlockedAttemptTargetType.App);
    }

    private void TryEnqueue(string value, DateTimeOffset observedAtUtc, BlockedAttemptTargetType targetType)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        var queue = Volatile.Read(ref _queue);
        if (queue is null)
            return;

        var prefix = targetType == BlockedAttemptTargetType.Domain ? "d:" : "a:";

        var key = prefix + value.Trim().ToLowerInvariant();
        var now = _clock.GetTickCount();
        if (_lastRecorded.TryGetValue(key, out var last) && now - last < _options.Debounce)
            return;

        var record = new AttemptRecord(value, observedAtUtc.UtcDateTime, targetType);
        if (!queue.Writer.TryWrite(record))
            return;

        _lastRecorded[key] = now;
    }

    private async Task WriteLoopAsync(ChannelReader<AttemptRecord> reader)
    {
        await foreach (var record in reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                await PersistAsync(record).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.Error(LogCategories.Protection, "Could not record a blocked attempt.", ex);
            }
        }
    }

    private async Task PersistAsync(AttemptRecord record)
    {
        var session = await _sessions.GetActiveAsync(CancellationToken.None).ConfigureAwait(false);

        var attempt = record.TargetType switch
        {
            BlockedAttemptTargetType.Domain => BlockedAttempt.Record(
                record.OccurredAtUtc,
                BlockedAttemptTargetType.Domain,
                record.Value,
                BlockedAttemptObservedVia.BlockPage,
                session?.Id),
            BlockedAttemptTargetType.App => BlockedAttempt.Record(
                record.OccurredAtUtc,
                BlockedAttemptTargetType.App,
                record.Value,
                BlockedAttemptObservedVia.ProcessWatcher,
                session?.Id,
                processName: record.Value),
            _ => throw new InvalidOperationException("Unknown blocked attempt target type.")
        };

        await _attempts.AddAsync(attempt, CancellationToken.None).ConfigureAwait(false);

        if (session is null)
            return;

        try
        {
            // Targeted update: a full-entity write here could overwrite a
            // heartbeat that landed while the active session was being read.
            await _sessions
                .IncrementBlockedAttemptCountAsync(
                    session.Id,
                    _timeProvider.GetUtcNow().UtcDateTime,
                    count: 1,
                    CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Protection, "Could not update the session blocked count.", ex);
        }
    }

    private async Task DrainAsync(Channel<AttemptRecord>? queue, Task? writer)
    {
        if (queue is null || writer is null)
            return;

        queue.Writer.TryComplete();
        try
        {
            await writer.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _logger.Warning(LogCategories.Protection, "Blocked attempt writer did not stop in time.");
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Protection, "Blocked attempt writer faulted.", ex);
        }
    }

    private async Task TryAsync(Func<Task> action, string description)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Protection,
                $"Could not {description} during rollback ({ex.GetType().Name}).");
        }
    }

    private Task TryAsync(Action action, string description) =>
        TryAsync(
            () =>
            {
                action();
                return Task.CompletedTask;
            },
            description);

    private async Task<IReadOnlyList<string>> ApplyBrowserDnsPolicyAsync(
        CancellationToken cancellationToken)
    {
        if (_browserDnsPolicy is null)
            return [];

        try
        {
            return await _browserDnsPolicy.ApplyAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Protection, "Could not disable browser Secure DNS.", ex);
            return [BrowserDnsPolicyWarning];
        }
    }

    private async Task<IReadOnlyList<string>> RestoreBrowserDnsPolicyAsync(
        CancellationToken cancellationToken)
    {
        if (_browserDnsPolicy is null)
            return [];

        try
        {
            return await _browserDnsPolicy.RestoreAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Protection,
                $"Could not restore the browser Secure DNS policy ({ex.GetType().Name}).");
            return [BrowserDnsPolicyRestoreWarning];
        }
    }

    private async Task<IReadOnlyList<string>> EnsureCertificateAuthorityAsync(
        CancellationToken cancellationToken)
    {
        if (_certificateAuthority is null)
            return [];

        try
        {
            var result = await _certificateAuthority
                .EnsureTrustedAsync(cancellationToken)
                .ConfigureAwait(false);

            return result.Warning is null ? [] : [result.Warning];
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Error(
                LogCategories.Protection,
                "Could not trust the local block-page certificate authority.",
                ex);
            return [LocalCertificateAuthority.TrustWarning];
        }
    }

    private async Task<IReadOnlyList<string>> RemoveCertificateAuthorityTrustAsync(
        CancellationToken cancellationToken)
    {
        if (_certificateAuthority is null)
            return [];

        try
        {
            var result = await _certificateAuthority
                .RemoveTrustAsync(cancellationToken)
                .ConfigureAwait(false);

            return result.Warning is null ? [] : [result.Warning];
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                LogCategories.Protection,
                $"Could not remove the local block-page certificate authority ({ex.GetType().Name}).");
            return [CertificateAuthorityRemoveWarning];
        }
    }

    private sealed record EffectiveRules(
        IReadOnlyCollection<string> Domains,
        int TotalDomainCount,
        bool IsDomainListTruncated,
        IReadOnlyCollection<string> BlockedSuffixDomains,
        IReadOnlyCollection<string> AllowedExactDomains,
        IReadOnlyCollection<string> AllowedSuffixDomains,
        IReadOnlyCollection<string> BlockedApps,
        IReadOnlyCollection<string> AllowedApps);

    private readonly record struct AttemptRecord(
        string Value,
        DateTime OccurredAtUtc,
        BlockedAttemptTargetType TargetType);
}
