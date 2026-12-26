using GameServerBlocker.Core.Models;
using GameServerBlocker.Elevated;
using GameServerBlocker.Infrastructure.Firewall;
using GameServerBlocker.Infrastructure.Ipc;
using Xunit;

namespace GameServerBlocker.Core.Tests.Ipc;

public class ElevatedRequestExecutionTests
{
    private const string ValidOverwatchPath = @"C:\Program Files (x86)\Overwatch\_retail_\Overwatch.exe";

    private sealed class MockAdapter : IFirewallPolicyAdapter
    {
        public bool IsElevated { get; set; } = true;
        public Dictionary<string, InstalledRuleInfo> Rules { get; } = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<InstalledRuleInfo> GetManagedRules() => Rules.Values.ToList();

        public void AddRule(FirewallRuleSpec spec)
        {
            Rules[spec.Name] = new InstalledRuleInfo(
                spec.Name,
                spec.Grouping,
                spec.Direction,
                spec.ProgramPath,
                string.Join(",", spec.RemoteAddresses),
                spec.Enabled,
                spec.Description,
                spec.Metadata);
        }

        public void SetRuleEnabledState(string ruleName, bool enabled)
        {
            if (Rules.TryGetValue(ruleName, out var existing))
            {
                Rules[ruleName] = existing with { Enabled = enabled };
            }
        }

        public void RemoveRule(string ruleName) => Rules.Remove(ruleName);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Overwatch.exe")]
    [InlineData(@"..\Overwatch.exe")]
    [InlineData(@"C:\Windows\System32\cmd.exe")]
    public void ExecuteRequest_ApplyProfile_RejectsMissingRelativeOrUnauthorizedPath(string? programPath)
    {
        var adapter = new MockAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        var response = Program.ExecuteRequest(new IpcRequest
        {
            Command = "ApplyProfile",
            Profile = BlockingProfile.MiddleEast,
            ProgramPath = programPath,
            Prefixes = ["34.166.0.0/16"]
        }, engine);

        Assert.False(response.Success);
        Assert.Contains("Unauthorized", response.Message);
        Assert.Empty(adapter.Rules);
    }

    [Fact]
    public void ExecuteRequest_ApplyProfile_RejectsInvalidPrefix()
    {
        var adapter = new MockAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        var response = Program.ExecuteRequest(new IpcRequest
        {
            Command = "ApplyProfile",
            Profile = BlockingProfile.MiddleEast,
            ProgramPath = ValidOverwatchPath,
            Prefixes = ["34.166.0.0/16", "not-an-ip-prefix"]
        }, engine);

        Assert.False(response.Success);
        Assert.Contains("Invalid server address", response.Message);
        Assert.Empty(adapter.Rules);
    }

    [Fact]
    public void ExecuteRequest_ApplyProfile_ValidRequest_AppliesFirewallRules()
    {
        var adapter = new MockAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        var response = Program.ExecuteRequest(new IpcRequest
        {
            Command = "ApplyProfile",
            Profile = BlockingProfile.MiddleEast,
            ProgramPath = ValidOverwatchPath,
            Prefixes = ["34.166.0.0/16"]
        }, engine);

        Assert.True(response.Success);
        Assert.Equal(BlockingProfile.MiddleEast, response.ActiveProfile);
        Assert.Equal(2, adapter.Rules.Count);
    }

    [Fact]
    public void ExecuteRequest_AllowAll_AllowsNullPathAndRejectsUnauthorizedPath()
    {
        var adapter = new MockAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        Program.ExecuteRequest(new IpcRequest
        {
            Command = "ApplyProfile",
            Profile = BlockingProfile.MiddleEast,
            ProgramPath = ValidOverwatchPath,
            Prefixes = ["34.166.0.0/16"]
        }, engine);
        Assert.Equal(2, adapter.Rules.Count);

        var unauthorized = Program.ExecuteRequest(new IpcRequest
        {
            Command = "AllowAll",
            ProgramPath = @"C:\Temp\notepad.exe"
        }, engine);
        Assert.False(unauthorized.Success);
        Assert.Equal(2, adapter.Rules.Count);

        var clearAll = Program.ExecuteRequest(new IpcRequest
        {
            Command = "AllowAll",
            ProgramPath = null
        }, engine);
        Assert.True(clearAll.Success);
        Assert.Empty(adapter.Rules);
    }

    [Fact]
    public void ExecuteRequest_ApplyProfile_AllowsCounterStrike2Executable()
    {
        var adapter = new MockAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        var response = Program.ExecuteRequest(new IpcRequest
        {
            Command = "ApplyProfile",
            Profile = BlockingProfile.MiddleEast,
            ProgramPath = @"C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe",
            Prefixes = ["185.25.183.163/32"]
        }, engine);

        Assert.True(response.Success);
        Assert.Equal(2, adapter.Rules.Count);
        Assert.All(adapter.Rules.Keys, name => Assert.Contains("Counter-Strike 2", name));
    }

    [Fact]
    public void ExecuteRequest_ApplyProfile_AllowsDeadByDaylightEpicShippingExecutable()
    {
        var adapter = new MockAdapter();
        var engine = new FirewallTransactionEngine(adapter);

        var response = Program.ExecuteRequest(new IpcRequest
        {
            Command = "ApplyProfile",
            Profile = BlockingProfile.Europe,
            ProgramPath = @"E:\Epic Games\DeadByDaylight\DeadByDaylight\Binaries\EGS\DeadByDaylight-EGS-Shipping.exe",
            Prefixes = ["52.0.0.0/16"]
        }, engine);

        Assert.True(response.Success);
        Assert.Equal(2, adapter.Rules.Count);
        Assert.All(adapter.Rules.Keys, name => Assert.Contains("Dead by Daylight", name));
    }
}
