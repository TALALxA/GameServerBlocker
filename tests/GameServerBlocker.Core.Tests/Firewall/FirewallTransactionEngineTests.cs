using System.Net;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Firewall;
using Xunit;

namespace GameServerBlocker.Core.Tests.Firewall;

public class FirewallTransactionEngineTests
{
    private const string DummyExe = @"C:\Program Files (x86)\Overwatch\_retail_\Overwatch.exe";

    private class MockRule
    {
        public required string Name { get; set; }
        public required string Grouping { get; set; }
        public required RuleDirection Direction { get; set; }
        public required string ProgramPath { get; set; }
        public required string RemoteAddresses { get; set; }
        public required bool Enabled { get; set; }
        public required string Description { get; set; }
        public FirewallRuleMetadata? Metadata { get; set; }
    }

    private class MockFirewallPolicyAdapter : IFirewallPolicyAdapter
    {
        public bool IsElevated { get; set; } = true;
        public Dictionary<string, MockRule> Rules { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool ThrowOnAdd { get; set; }

        public IReadOnlyList<InstalledRuleInfo> GetManagedRules()
        {
            return Rules.Values.Select(r => new InstalledRuleInfo(
                Name: r.Name,
                Grouping: r.Grouping,
                Direction: r.Direction,
                ProgramPath: r.ProgramPath,
                RemoteAddressesString: r.RemoteAddresses,
                Enabled: r.Enabled,
                Description: r.Description,
                Metadata: r.Metadata)).ToList();
        }

        public void AddRule(FirewallRuleSpec spec)
        {
            if (ThrowOnAdd)
                throw new InvalidOperationException("Simulated COM failure adding rule.");

            Rules[spec.Name] = new MockRule
            {
                Name = spec.Name,
                Grouping = spec.Grouping,
                Direction = spec.Direction,
                ProgramPath = spec.ProgramPath,
                RemoteAddresses = string.Join(",", spec.RemoteAddresses),
                Enabled = spec.Enabled,
                Description = spec.Description,
                Metadata = spec.Metadata
            };
        }

        public void SetRuleEnabledState(string ruleName, bool enabled)
        {
            if (Rules.TryGetValue(ruleName, out var rule))
            {
                rule.Enabled = enabled;
            }
        }

        public void RemoveRule(string ruleName)
        {
            Rules.Remove(ruleName);
        }
    }

    [Fact]
    public void ApplyProfile_ElevationMissing_ReturnsRequiresElevation()
    {
        var adapter = new MockFirewallPolicyAdapter { IsElevated = false };
        var engine = new FirewallTransactionEngine(adapter);

        var prefixes = new List<CloudPrefix>
        {
            new(IPNetwork.Parse("34.166.0.0/16"), "me-central2", "Google", false)
        };

        var result = engine.ApplyProfile(BlockingProfile.MiddleEast, prefixes, DummyExe);

        Assert.False(result.Success);
        Assert.True(result.RequiresElevation);
    }

    [Fact]
    public void ApplyProfile_EmptyPrefixes_ReturnsFailureAndPreservesRules()
    {
        var adapter = new MockFirewallPolicyAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        var initialPrefixes = new List<CloudPrefix>
        {
            new(IPNetwork.Parse("34.166.0.0/16"), "me-central2", "Google", false)
        };
        var initialResult = engine.ApplyProfile(BlockingProfile.MiddleEast, initialPrefixes, DummyExe);
        Assert.True(initialResult.Success);
        Assert.Equal(2, adapter.Rules.Count);

        // Attempting to apply MiddleEast with 0 target prefixes must fail safely
        var emptyResult = engine.ApplyProfile(BlockingProfile.MiddleEast, Array.Empty<CloudPrefix>(), DummyExe);
        Assert.False(emptyResult.Success);
        Assert.Equal(BlockingProfile.MiddleEast, emptyResult.ActiveProfile);
        Assert.Equal(0, emptyResult.RulesCreated);
        Assert.Equal(0, emptyResult.RulesDeleted);
        Assert.Equal(2, adapter.Rules.Count); // Existing rules were preserved!
    }

    [Fact]
    public void ApplyProfile_Success_CreatesAndEnablesRules()
    {
        var adapter = new MockFirewallPolicyAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        var prefixes = new List<CloudPrefix>
        {
            new(IPNetwork.Parse("34.166.0.0/16"), "me-central2", "Google", false),
            new(IPNetwork.Parse("34.166.32.0/20"), "me-central2", "Google", false)
        };

        var result = engine.ApplyProfile(BlockingProfile.MiddleEast, prefixes, DummyExe);

        Assert.True(result.Success);
        Assert.Equal(BlockingProfile.MiddleEast, result.ActiveProfile);
        Assert.Equal(2, result.RulesCreated); // 1 chunk * 2 directions = 2 rules

        // Rules in adapter should be enabled
        Assert.Equal(2, adapter.Rules.Count);
        Assert.All(adapter.Rules.Values, r => Assert.True(r.Enabled));
    }

    [Fact]
    public void ApplyProfile_ConsecutiveCalls_ShortCircuitsWhenIdentical()
    {
        var adapter = new MockFirewallPolicyAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        var prefixes = new List<CloudPrefix>
        {
            new(IPNetwork.Parse("34.166.0.0/16"), "me-central2", "Google", false)
        };

        var first = engine.ApplyProfile(BlockingProfile.MiddleEast, prefixes, DummyExe);
        Assert.True(first.Success);
        Assert.Equal(2, first.RulesCreated);

        // Apply same profile again
        var second = engine.ApplyProfile(BlockingProfile.MiddleEast, prefixes, DummyExe);
        Assert.True(second.Success);
        Assert.Equal(0, second.RulesCreated); // Short-circuited!
        Assert.Equal(0, second.RulesDeleted);
        Assert.Contains("already up to date", second.Message);
    }

    [Fact]
    public void ApplyProfile_SwitchingProfile_SwapsGenerationsCleanly()
    {
        var adapter = new MockFirewallPolicyAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        var mePrefixes = new List<CloudPrefix> { new(IPNetwork.Parse("34.166.0.0/16"), "me-central2", "Google", false) };
        var asiaPrefixes = new List<CloudPrefix> { new(IPNetwork.Parse("35.187.0.0/16"), "asia-east1", "Google", false) };

        // 1. Apply Middle East
        engine.ApplyProfile(BlockingProfile.MiddleEast, mePrefixes, DummyExe);
        Assert.Equal(2, adapter.Rules.Count);
        Assert.Equal(BlockingProfile.MiddleEast, engine.DetectCurrentProfile());

        // 2. Switch to Asia
        var swapResult = engine.ApplyProfile(BlockingProfile.Asia, asiaPrefixes, DummyExe);
        Assert.True(swapResult.Success);
        Assert.Equal(BlockingProfile.Asia, swapResult.ActiveProfile);
        Assert.Equal(2, swapResult.RulesCreated);
        Assert.Equal(2, swapResult.RulesDeleted); // Old ME rules deleted

        Assert.Equal(2, adapter.Rules.Count);
        Assert.All(adapter.Rules.Values, r => Assert.Equal(BlockingProfile.Asia, r.Metadata?.Profile));
    }

    [Fact]
    public void ApplyProfile_FailureDuringCreation_RollsBackNewRulesAndPreservesOld()
    {
        var adapter = new MockFirewallPolicyAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        // Establish active generation
        var mePrefixes = new List<CloudPrefix> { new(IPNetwork.Parse("34.166.0.0/16"), "me-central2", "Google", false) };
        engine.ApplyProfile(BlockingProfile.MiddleEast, mePrefixes, DummyExe);
        var originalRuleNames = adapter.Rules.Keys.ToList();

        // Simulate failure on next add
        adapter.ThrowOnAdd = true;
        var asiaPrefixes = new List<CloudPrefix> { new(IPNetwork.Parse("35.187.0.0/16"), "asia-east1", "Google", false) };

        var failedResult = engine.ApplyProfile(BlockingProfile.Asia, asiaPrefixes, DummyExe);

        Assert.False(failedResult.Success);
        // Original rules preserved
        Assert.Equal(originalRuleNames.Count, adapter.Rules.Count);
        Assert.True(originalRuleNames.SequenceEqual(adapter.Rules.Keys));
    }

    [Fact]
    public void ClearAllRules_RemovesAllGameServerBlockerRules()
    {
        var adapter = new MockFirewallPolicyAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        var prefixes = new List<CloudPrefix> { new(IPNetwork.Parse("34.166.0.0/16"), "me-central2", "Google", false) };
        engine.ApplyProfile(BlockingProfile.MiddleEast, prefixes, DummyExe);
        Assert.Equal(2, adapter.Rules.Count);

        var clearResult = engine.ClearAllRules();

        Assert.True(clearResult.Success);
        Assert.Equal(BlockingProfile.AllowAll, clearResult.ActiveProfile);
        Assert.Empty(adapter.Rules);
    }

    [Fact]
    public void ReconcileStartupState_CleansDisabledAndStaleGenerations()
    {
        var adapter = new MockFirewallPolicyAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        // Add an orphaned disabled rule
        var metaDisabled = new FirewallRuleMetadata(BlockingProfile.MiddleEast, "orphan", 1, 1, RuleDirection.Outbound);
        adapter.Rules["GSB-Orphan"] = new MockRule
        {
            Name = "GSB-Orphan",
            Grouping = "GameServerBlocker",
            Direction = RuleDirection.Outbound,
            ProgramPath = DummyExe,
            RemoteAddresses = "34.166.0.0/16",
            Enabled = false,
            Description = metaDisabled.Format(),
            Metadata = metaDisabled
        };

        // Add active generation
        var metaActive = new FirewallRuleMetadata(BlockingProfile.OutsideEurope, "gen_active", 1, 1, RuleDirection.Outbound);
        adapter.Rules["GSB-Active"] = new MockRule
        {
            Name = "GSB-Active",
            Grouping = "GameServerBlocker",
            Direction = RuleDirection.Outbound,
            ProgramPath = DummyExe,
            RemoteAddresses = "34.166.0.0/16",
            Enabled = true,
            Description = metaActive.Format(),
            Metadata = metaActive
        };

        engine.ReconcileStartupState();

        // Orphaned disabled rule should be cleaned, active rule retained
        Assert.Single(adapter.Rules);
        Assert.True(adapter.Rules.ContainsKey("GSB-Active"));
    }

    [Fact]
    public void ReconcileStartupState_PreservesActiveGenerationsAcrossDifferentGames()
    {
        var adapter = new MockFirewallPolicyAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        const string owExe = @"C:\Games\Overwatch\Overwatch.exe";
        const string dbdExe = @"C:\Games\DeadByDaylight\DeadByDaylight.exe";

        var metaOw = new FirewallRuleMetadata(BlockingProfile.MiddleEast, "gen_ow", 1, 1, RuleDirection.Outbound);
        adapter.Rules["GSB-OW"] = new MockRule
        {
            Name = "GSB-OW",
            Grouping = "GameServerBlocker",
            Direction = RuleDirection.Outbound,
            ProgramPath = owExe,
            RemoteAddresses = "34.166.0.0/16",
            Enabled = true,
            Description = metaOw.Format(),
            Metadata = metaOw
        };

        var metaDbd = new FirewallRuleMetadata(BlockingProfile.Europe, "gen_dbd", 1, 1, RuleDirection.Outbound);
        adapter.Rules["GSB-DBD"] = new MockRule
        {
            Name = "GSB-DBD",
            Grouping = "GameServerBlocker",
            Direction = RuleDirection.Outbound,
            ProgramPath = dbdExe,
            RemoteAddresses = "52.0.0.0/16",
            Enabled = true,
            Description = metaDbd.Format(),
            Metadata = metaDbd
        };

        engine.ReconcileStartupState();

        // Both rules should remain active since they belong to different program paths
        Assert.Equal(2, adapter.Rules.Count);
        Assert.True(adapter.Rules.ContainsKey("GSB-OW"));
        Assert.True(adapter.Rules.ContainsKey("GSB-DBD"));
    }

    [Fact]
    public void ApplyProfile_WhenExceptionOccurs_ScopesActiveProfileToProgramPath()
    {
        var adapter = new MockFirewallPolicyAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        const string owExe = @"C:\Games\Overwatch\Overwatch.exe";
        const string dbdExe = @"C:\Games\DeadByDaylight\DeadByDaylight.exe";

        // Pre-existing active rule for Dead by Daylight
        var metaDbd = new FirewallRuleMetadata(BlockingProfile.Europe, "gen_dbd", 1, 1, RuleDirection.Outbound);
        adapter.Rules["GSB-DBD"] = new MockRule
        {
            Name = "GSB-DBD",
            Grouping = "GameServerBlocker",
            Direction = RuleDirection.Outbound,
            ProgramPath = dbdExe,
            RemoteAddresses = "52.0.0.0/16",
            Enabled = true,
            Description = metaDbd.Format(),
            Metadata = metaDbd
        };

        // Simulate failure during rule addition for Overwatch
        adapter.ThrowOnAdd = true;

        var prefixes = new List<CloudPrefix>
        {
            new(IPNetwork.Parse("34.166.0.0/16"), "me-central1", "Google", false)
        };

        var result = engine.ApplyProfile(BlockingProfile.MiddleEast, prefixes, owExe);

        Assert.False(result.Success);
        // ActiveProfile returned for Overwatch must be AllowAll, not Dead by Daylight's Europe profile!
        Assert.Equal(BlockingProfile.AllowAll, result.ActiveProfile);
    }
}

