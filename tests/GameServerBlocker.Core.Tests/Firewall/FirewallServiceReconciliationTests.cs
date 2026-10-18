using GameServerBlocker.Core.Interfaces;
using GameServerBlocker.Core.Models;
using GameServerBlocker.Infrastructure.Firewall;
using Xunit;

namespace GameServerBlocker.Core.Tests.Firewall;

public class FirewallServiceReconciliationTests
{
    private class MockAdapter : IFirewallPolicyAdapter
    {
        public bool IsElevated { get; set; } = false;
        public List<InstalledRuleInfo> Rules { get; } = new();

        public IReadOnlyList<InstalledRuleInfo> GetManagedRules() => Rules;
        public void AddRule(FirewallRuleSpec spec) { }
        public void RemoveRule(string ruleName) { Rules.RemoveAll(r => r.Name == ruleName); }
        public void SetRuleEnabledState(string ruleName, bool enabled) { }
        public void ClearAllManagedRules() => Rules.Clear();
    }

    private class MockWorkerClient : IElevatedWorkerClient
    {
        public bool IsElevatedProcessAvailable => true;
        public bool ReconcileCalled { get; private set; }

        public Task<FirewallApplyResult> ExecuteFirewallTransactionAsync(BlockingProfile profile, IReadOnlyList<FirewallRuleSpec> newRules, string oldGenerationToRetainOrClean, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new FirewallApplyResult(true, profile, newRules.Count, 0, "OK"));
        }

        public Task<FirewallApplyResult> ExecuteCleanupAsync(CancellationToken cancellationToken = default) =>
            ExecuteCleanupAsync(null, cancellationToken);

        public Task<FirewallApplyResult> ExecuteCleanupAsync(string? programPath, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new FirewallApplyResult(true, BlockingProfile.AllowAll, 0, 0, "OK"));
        }

        public Task<FirewallApplyResult> ExecuteReconcileAsync(CancellationToken cancellationToken = default)
        {
            ReconcileCalled = true;
            return Task.FromResult(new FirewallApplyResult(true, BlockingProfile.AllowAll, 0, 0, "Reconciled"));
        }
    }

    [Fact]
    public async Task ReconcileStartupStateAsync_WhenDisabledRulesPresent_InvokesElevatedReconcile()
    {
        var adapter = new MockAdapter { IsElevated = false };
        var worker = new MockWorkerClient();
        var service = new FirewallService(adapter, worker);

        // Add orphaned disabled rule
        adapter.Rules.Add(new InstalledRuleInfo(
            Name: "GameServerBlocker - Orphaned",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: "Overwatch.exe",
            RemoteAddressesString: "34.166.0.0/16",
            Enabled: false,
            Description: "[gsb:v1;profile=MiddleEast;gen=orphan;chunk=1/1;dir=Out]",
            Metadata: new FirewallRuleMetadata(BlockingProfile.MiddleEast, "orphan", 1, 1, RuleDirection.Outbound)));

        await service.ReconcileStartupStateAsync();

        Assert.True(worker.ReconcileCalled);
    }

    [Fact]
    public async Task ReconcileStartupStateAsync_WhenMultipleGenerationsPresent_InvokesElevatedReconcile()
    {
        var adapter = new MockAdapter { IsElevated = false };
        var worker = new MockWorkerClient();
        var service = new FirewallService(adapter, worker);

        // Add rules from two different generations
        adapter.Rules.Add(new InstalledRuleInfo(
            Name: "Rule-Gen1",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: "Overwatch.exe",
            RemoteAddressesString: "34.166.0.0/16",
            Enabled: true,
            Description: "[gsb:v1;profile=MiddleEast;gen=gen1;chunk=1/1;dir=Out]",
            Metadata: new FirewallRuleMetadata(BlockingProfile.MiddleEast, "gen1", 1, 1, RuleDirection.Outbound)));

        adapter.Rules.Add(new InstalledRuleInfo(
            Name: "Rule-Gen2",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: "Overwatch.exe",
            RemoteAddressesString: "34.166.0.0/16",
            Enabled: true,
            Description: "[gsb:v1;profile=MiddleEast;gen=gen2;chunk=1/1;dir=Out]",
            Metadata: new FirewallRuleMetadata(BlockingProfile.MiddleEast, "gen2", 1, 1, RuleDirection.Outbound)));

        await service.ReconcileStartupStateAsync();

        Assert.True(worker.ReconcileCalled);
    }

    [Fact]
    public async Task ReconcileStartupStateAsync_WhenRulesClean_DoesNotInvokeElevatedReconcile()
    {
        var adapter = new MockAdapter { IsElevated = false };
        var worker = new MockWorkerClient();
        var service = new FirewallService(adapter, worker);

        // Add rules from a single valid generation, all enabled
        adapter.Rules.Add(new InstalledRuleInfo(
            Name: "Rule-Gen1-Inbound",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Inbound,
            ProgramPath: "Overwatch.exe",
            RemoteAddressesString: "34.166.0.0/16",
            Enabled: true,
            Description: "[gsb:v1;profile=MiddleEast;gen=gen1;chunk=1/1;dir=In]",
            Metadata: new FirewallRuleMetadata(BlockingProfile.MiddleEast, "gen1", 1, 1, RuleDirection.Inbound)));

        adapter.Rules.Add(new InstalledRuleInfo(
            Name: "Rule-Gen1-Outbound",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: "Overwatch.exe",
            RemoteAddressesString: "34.166.0.0/16",
            Enabled: true,
            Description: "[gsb:v1;profile=MiddleEast;gen=gen1;chunk=1/1;dir=Out]",
            Metadata: new FirewallRuleMetadata(BlockingProfile.MiddleEast, "gen1", 1, 1, RuleDirection.Outbound)));

        await service.ReconcileStartupStateAsync();

        Assert.False(worker.ReconcileCalled);
    }

    [Fact]
    public async Task ReconcileStartupStateAsync_WhenDifferentGamesHaveGenerations_DoesNotInvokeElevatedReconcile()
    {
        var adapter = new MockAdapter { IsElevated = false };
        var worker = new MockWorkerClient();
        var service = new FirewallService(adapter, worker);

        // Game 1: Overwatch has gen1
        adapter.Rules.Add(new InstalledRuleInfo(
            Name: "Rule-OW",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: "Overwatch.exe",
            RemoteAddressesString: "34.166.0.0/16",
            Enabled: true,
            Description: "[gsb:v1;profile=MiddleEast;gen=gen1;chunk=1/1;dir=Out]",
            Metadata: new FirewallRuleMetadata(BlockingProfile.MiddleEast, "gen1", 1, 1, RuleDirection.Outbound)));

        // Game 2: Dead by Daylight has gen2
        adapter.Rules.Add(new InstalledRuleInfo(
            Name: "Rule-DBD",
            Grouping: "GameServerBlocker",
            Direction: RuleDirection.Outbound,
            ProgramPath: "DeadByDaylight.exe",
            RemoteAddressesString: "52.0.0.0/16",
            Enabled: true,
            Description: "[gsb:v1;profile=Europe;gen=gen2;chunk=1/1;dir=Out]",
            Metadata: new FirewallRuleMetadata(BlockingProfile.Europe, "gen2", 1, 1, RuleDirection.Outbound)));

        await service.ReconcileStartupStateAsync();

        Assert.False(worker.ReconcileCalled);
    }
}
