using EduFocus.Domain.Enums;
using EduFocus.Domain.Protection;
using EduFocus.Ports.Security;
using EduFocus.UseCases.Tests.TestSupport;
using FluentAssertions;

namespace EduFocus.UseCases.Tests.Blocking;

public sealed class BlockRuleServiceTests
{
    [Fact]
    public async Task List_requires_parent_mode()
    {
        var harness = new BlockingHarness();

        var act = () => harness.Service.ListAsync();

        await act.Should().ThrowAsync<ParentAuthorizationException>();
    }

    [Fact]
    public async Task List_returns_rules_grouped_by_category_order()
    {
        var harness = new BlockingHarness();
        await harness.Seed.EnsureSeededAsync();
        harness.Authenticate();

        var rules = await harness.Service.ListAsync();

        rules.Should().HaveCount(BuiltInRuleCatalog.Default.Rules.Count);
        rules.Should().BeInAscendingOrder(rule => rule.Category);
        rules[0].Category.Should().Be(BlockRuleCategory.Chatbot);
        rules[^1].Category.Should().Be(BlockRuleCategory.Study);
        rules.Should().OnlyContain(rule => rule.IsBuiltIn);
        rules.Should().Contain(rule => rule.Value == "meet.google.com" && rule.Effect == BlockRuleEffect.Allow);
    }

    [Fact]
    public async Task Toggle_requires_parent_mode()
    {
        var harness = new BlockingHarness();
        await harness.Seed.EnsureSeededAsync();
        var rule = harness.Rules.Rules[0];

        var act = () => harness.Service.SetEnabledAsync(rule.Id.Value, false);

        await act.Should().ThrowAsync<ParentAuthorizationException>();
        rule.IsEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task Toggle_disables_a_built_in_rule_and_audits_it()
    {
        var harness = new BlockingHarness();
        await harness.Seed.EnsureSeededAsync();
        harness.Authenticate();
        var chatgpt = harness.Rules.Rules.Single(rule => rule.NormalizedValue == "chatgpt.com");

        var result = await harness.Service.SetEnabledAsync(chatgpt.Id.Value, false);

        result.Changed.Should().BeTrue();
        result.Rule.IsEnabled.Should().BeFalse();
        chatgpt.IsEnabled.Should().BeFalse();
        harness.Rules.UpdateCount.Should().Be(1);

        harness.Audits.Entries.Should().HaveCount(2);
        var audit = harness.Audits.Entries[^1];
        audit.Actor.Should().Be(AuditActor.Parent);
        audit.EventType.Should().Be(AuditEventType.BlockRuleChanged);
        audit.Description.Should().Contain("disabled built-in domain rule chatgpt.com");
    }

    [Fact]
    public async Task Toggle_to_the_same_state_is_a_no_op()
    {
        var harness = new BlockingHarness();
        await harness.Seed.EnsureSeededAsync();
        harness.Authenticate();
        var chatgpt = harness.Rules.Rules.Single(rule => rule.NormalizedValue == "chatgpt.com");

        var result = await harness.Service.SetEnabledAsync(chatgpt.Id.Value, true);

        result.Changed.Should().BeFalse();
        result.Rule.IsEnabled.Should().BeTrue();
        harness.Rules.UpdateCount.Should().Be(0);
        harness.Audits.Entries.Should().ContainSingle();
    }

    [Fact]
    public async Task Toggle_unknown_rule_throws()
    {
        var harness = new BlockingHarness();
        harness.Authenticate();

        var act = () => harness.Service.SetEnabledAsync(Guid.NewGuid(), false);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task AddCustom_creates_rule_and_audits_it()
    {
        var harness = new BlockingHarness();
        harness.Authenticate();

        var result = await harness.Service.AddCustomAsync(
            new EduFocus.Ports.DTOs.CreateBlockRuleRequest(
                RuleType.Domain,
                "example-game.com",
                BlockRuleCategory.Custom,
                BlockRuleEffect.Block));

        result.Changed.Should().BeTrue();
        result.Rule.Value.Should().Be("example-game.com");
        result.Rule.IsBuiltIn.Should().BeFalse();
        result.Rule.IsEnabled.Should().BeTrue();
        harness.Audits.Entries.Should().ContainSingle();
    }

    [Fact]
    public async Task DeleteCustom_removes_custom_rule_but_rejects_built_in_rules()
    {
        var harness = new BlockingHarness();
        await harness.Seed.EnsureSeededAsync();
        harness.Authenticate();

        var builtIn = harness.Rules.Rules.First(r => r.IsBuiltIn);
        var deleteBuiltIn = () => harness.Service.DeleteCustomAsync(builtIn.Id.Value);
        await deleteBuiltIn.Should().ThrowAsync<InvalidOperationException>();

        var custom = await harness.Service.AddCustomAsync(
            new EduFocus.Ports.DTOs.CreateBlockRuleRequest(
                RuleType.App,
                "mygame.exe"));

        var deleted = await harness.Service.DeleteCustomAsync(custom.Rule.Id);
        deleted.Should().BeTrue();
        harness.Rules.Rules.Should().NotContain(r => r.Id.Value == custom.Rule.Id);
    }

    [Fact]
    public async Task AddCustom_and_SetEnabled_reject_exceeding_effective_domain_limit()
    {
        var harness = new BlockingHarness();
        harness.Authenticate();
        var now = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

        // 5,000 suffix rules expand to 10,000 hosts (base + www.<base>).
        for (var i = 0; i < 5_000; i++)
        {
            harness.Rules.Rules.Add(EduFocus.Domain.Entities.BlockRule.Create(
                RuleType.Domain,
                RuleMatchType.Suffix,
                $"site{i}.example.com",
                BlockRuleCategory.Custom,
                BlockRuleEffect.Block,
                now));
        }

        var addOverLimit = () => harness.Service.AddCustomAsync(
            new EduFocus.Ports.DTOs.CreateBlockRuleRequest(
                RuleType.Domain,
                "overflow.example.com",
                BlockRuleCategory.Custom,
                BlockRuleEffect.Block));

        await addOverLimit.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*10*000*");

        var disabledRule = EduFocus.Domain.Entities.BlockRule.Create(
            RuleType.Domain,
            RuleMatchType.Exact,
            "disabled-extra.example.com",
            BlockRuleCategory.Custom,
            BlockRuleEffect.Block,
            now,
            isEnabled: false);
        harness.Rules.Rules.Add(disabledRule);

        var enableOverLimit = () => harness.Service.SetEnabledAsync(disabledRule.Id.Value, true);

        await enableOverLimit.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*10*000*");
        disabledRule.IsEnabled.Should().BeFalse();
    }
}
