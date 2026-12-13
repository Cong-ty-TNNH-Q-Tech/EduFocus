using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.Protection;
using EduFocus.Ports.DTOs;
using EduFocus.Ports.Inbound;
using EduFocus.Ports.Outbound.Persistence;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.UseCases.Blocking;

/// <summary>
/// Installs the versioned built-in rule catalog (UC05). Rules are matched by their
/// unique identity, so repeated runs never duplicate rows. User-created rules win,
/// and existing built-in rules keep their enabled/expiry state; only category
/// metadata is refreshed. The version is written into audit metadata.
/// </summary>
public sealed class BlockRuleSeedService : IBlockRuleSeedUseCase
{
    private readonly IBlockRuleRepository _rules;
    private readonly IAuditLogRepository _auditLogs;
    private readonly ICorrelationContext _correlation;
    private readonly IAppLogger _logger;
    private readonly TimeProvider _timeProvider;
    private readonly BuiltInRuleCatalog _catalog;

    public BlockRuleSeedService(
        IBlockRuleRepository rules,
        IAuditLogRepository auditLogs,
        ICorrelationContext correlation,
        IAppLogger logger,
        TimeProvider timeProvider,
        BuiltInRuleCatalog catalog)
    {
        _rules = rules ?? throw new ArgumentNullException(nameof(rules));
        _auditLogs = auditLogs ?? throw new ArgumentNullException(nameof(auditLogs));
        _correlation = correlation ?? throw new ArgumentNullException(nameof(correlation));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    public async Task<BlockRuleSeedResult> EnsureSeededAsync(CancellationToken cancellationToken = default)
    {
        var now = UtcNow();
        var existing = await _rules.ListAsync(cancellationToken);
        var byIdentity = existing.ToDictionary(Identity);

        var added = 0;
        var updated = 0;

        foreach (var definition in _catalog.Rules)
        {
            var candidate = BlockRule.Create(
                definition.RuleType,
                definition.MatchType,
                definition.Value,
                definition.Category,
                definition.Effect,
                now,
                isEnabled: definition.IsEnabledByDefault,
                isBuiltIn: true);

            if (!byIdentity.TryGetValue(Identity(candidate), out var stored))
            {
                var legacyBuiltIn = FindUpgradableBuiltIn(byIdentity.Values, candidate);
                if (legacyBuiltIn is not null)
                {
                    byIdentity.Remove(Identity(legacyBuiltIn));
                    var upgradeAt = now < legacyBuiltIn.UpdatedAtUtc ? legacyBuiltIn.UpdatedAtUtc : now;
                    legacyBuiltIn.UpgradeBuiltInDefinition(definition.MatchType, definition.Category, upgradeAt);
                    await _rules.UpdateAsync(legacyBuiltIn, cancellationToken);
                    byIdentity[Identity(legacyBuiltIn)] = legacyBuiltIn;
                    updated++;
                    continue;
                }

                await _rules.AddAsync(candidate, cancellationToken);
                byIdentity[Identity(candidate)] = candidate;
                added++;
                continue;
            }

            // If a parent custom rule already occupies the upgraded target identity (e.g. Suffix)
            // while an obsolete built-in rule with a legacy MatchType (e.g. Exact) still exists,
            // retire the redundant built-in duplicate while keeping the parent's custom rule intact.
            var obsoleteBuiltIn = FindUpgradableBuiltIn(byIdentity.Values, candidate, excludeId: stored.Id);
            if (obsoleteBuiltIn is not null)
            {
                byIdentity.Remove(Identity(obsoleteBuiltIn));
                await _rules.DeleteAsync(obsoleteBuiltIn.Id, cancellationToken);
                updated++;
            }

            if (!stored.IsBuiltIn || stored.Category == definition.Category)
                continue;

            var effectiveNow = now < stored.UpdatedAtUtc ? stored.UpdatedAtUtc : now;
            stored.SetCategory(definition.Category, effectiveNow);
            await _rules.UpdateAsync(stored, cancellationToken);
            updated++;
        }

        var result = new BlockRuleSeedResult(_catalog.Version, added, updated);
        if (result.Changed)
            await WriteAuditAsync(result, now, cancellationToken);

        return result;
    }

    private static BlockRule? FindUpgradableBuiltIn(
        IEnumerable<BlockRule> rules,
        BlockRule candidate,
        EduFocus.Domain.ValueObjects.BlockRuleId? excludeId = null) =>
        rules.FirstOrDefault(rule =>
            rule.IsBuiltIn
            && (excludeId is null || rule.Id != excludeId.Value)
            && rule.RuleType == candidate.RuleType
            && rule.Effect == candidate.Effect
            && rule.MatchType != candidate.MatchType
            && string.Equals(rule.NormalizedValue, candidate.NormalizedValue, StringComparison.Ordinal));

    private async Task WriteAuditAsync(
        BlockRuleSeedResult result,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        try
        {
            var metadata = FormattableString.Invariant(
                $"{{\"seedVersion\":{result.SeedVersion},\"added\":{result.Added},\"updated\":{result.Updated}}}");

            var auditLog = AuditLog.Record(
                AuditActor.System,
                AuditEventType.BlockRuleChanged,
                FormattableString.Invariant(
                    $"Built-in block rules version {result.SeedVersion} applied: {result.Added} added, {result.Updated} updated."),
                occurredAtUtc,
                metadata,
                _correlation.Current);

            await _auditLogs.AddAsync(auditLog, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Error(LogCategories.Protection, "Could not audit built-in rule seeding.", ex);
        }
    }

    private static (RuleType, RuleMatchType, string, BlockRuleEffect) Identity(BlockRule rule) =>
        (rule.RuleType, rule.MatchType, rule.NormalizedValue, rule.Effect);

    private DateTime UtcNow() => _timeProvider.GetUtcNow().UtcDateTime;
}
