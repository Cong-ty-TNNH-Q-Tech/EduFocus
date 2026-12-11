using EduFocus.Domain.Entities;
using EduFocus.Domain.Enums;
using EduFocus.Domain.Privacy;
using EduFocus.Domain.ValueObjects;

namespace EduFocus.Domain.Protection;

/// <summary>
/// System-level enforcement bounds and effective host expansion shared between
/// blocklist management and <c>ProtectionEngine</c>.
/// </summary>
public static class BlockRuleLimits
{
    public const int MaxEffectiveBlockedDomains = 10_000;

    /// <summary>
    /// Expands effective domain block rules into the deduplicated, sorted list of
    /// hostnames written to the Windows hosts file, honoring effective domain allow
    /// rules (exact, suffix, and contains) and protected study/sign-in domains.
    /// </summary>
    public static EffectiveDomainHosts ResolveEffectiveDomainHosts(
        IEnumerable<BlockRule> rules,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(rules);

        var effectiveDomainRules = rules
            .Where(rule => rule.RuleType == RuleType.Domain && rule.IsEffective(nowUtc))
            .ToList();

        var allowRules = effectiveDomainRules
            .Where(rule => rule.Effect == BlockRuleEffect.Allow)
            .ToList();

        var blockRules = effectiveDomainRules
            .Where(rule => rule.Effect == BlockRuleEffect.Block
                && (rule.MatchType == RuleMatchType.Exact || rule.MatchType == RuleMatchType.Suffix))
            .ToList();

        var allHosts = blockRules
            .SelectMany(ExpandBlockedDomainHosts)
            .Where(host =>
            {
                var parsed = DomainName.Parse(host);
                return !ProtectedDomains.IsProtected(parsed)
                    && !allowRules.Any(allow => allow.Matches(parsed));
            })
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        var blockedSuffixes = blockRules
            .Where(rule => rule.MatchType == RuleMatchType.Suffix)
            .Select(rule => rule.NormalizedValue)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        var allowedExactDomains = allowRules
            .Where(rule => rule.MatchType == RuleMatchType.Exact)
            .Select(rule => rule.NormalizedValue)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        var allowedSuffixes = allowRules
            .Where(rule => rule.MatchType == RuleMatchType.Suffix)
            .Select(rule => rule.NormalizedValue)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();

        var truncated = allHosts.Length > MaxEffectiveBlockedDomains;
        var boundedHosts = truncated
            ? allHosts[..MaxEffectiveBlockedDomains]
            : allHosts;

        return new EffectiveDomainHosts(
            boundedHosts,
            allHosts.Length,
            truncated,
            blockedSuffixes,
            allowedExactDomains,
            allowedSuffixes);
    }

    public static IEnumerable<string> ExpandBlockedDomainHosts(BlockRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        yield return rule.NormalizedValue;

        if (rule.MatchType == RuleMatchType.Suffix
            && !rule.NormalizedValue.StartsWith("www.", StringComparison.Ordinal)
            && DomainName.TryParse("www." + rule.NormalizedValue, out _))
        {
            yield return "www." + rule.NormalizedValue;
        }
    }
}

public sealed record EffectiveDomainHosts(
    IReadOnlyList<string> BoundedHosts,
    int TotalHostCount,
    bool IsTruncated,
    IReadOnlyList<string> BlockedSuffixes,
    IReadOnlyList<string> AllowedExactDomains,
    IReadOnlyList<string> AllowedSuffixes);
