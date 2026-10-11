using System.Runtime.InteropServices;

namespace GameServerBlocker.Infrastructure.Firewall;

public enum NET_FW_ACTION
{
    NET_FW_ACTION_BLOCK = 0,
    NET_FW_ACTION_ALLOW = 1,
    NET_FW_ACTION_MAX = 2
}

public enum NET_FW_RULE_DIRECTION
{
    NET_FW_RULE_DIR_IN = 1,
    NET_FW_RULE_DIR_OUT = 2,
    NET_FW_RULE_DIR_MAX = 3
}

public enum NET_FW_PROFILE_TYPE2
{
    NET_FW_PROFILE2_DOMAIN = 0x0001,
    NET_FW_PROFILE2_PRIVATE = 0x0002,
    NET_FW_PROFILE2_PUBLIC = 0x0004,
    NET_FW_PROFILE2_ALL = 0x7FFFFFFF
}

[ComImport]
[Guid("E2B3C97F-6AE1-41AC-817A-F6F92166D7DD")]
public class NetFwPolicy2Class { }

[ComImport]
[Guid("2C3E7713-0707-4DC5-B684-1B6E6F396F7A")]
public class NetFwRuleClass { }

[ComImport]
[Guid("98325047-C671-4174-8D81-DEFCD3F03186")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface INetFwPolicy2
{
    int CurrentProfileTypes { get; }
    bool get_FirewallEnabled(NET_FW_PROFILE_TYPE2 profileType);
    void put_FirewallEnabled(NET_FW_PROFILE_TYPE2 profileType, bool enabled);
    bool get_BlockAllInboundTraffic(NET_FW_PROFILE_TYPE2 profileType);
    void put_BlockAllInboundTraffic(NET_FW_PROFILE_TYPE2 profileType, bool block);
    int get_DefaultInboundAction(NET_FW_PROFILE_TYPE2 profileType);
    void put_DefaultInboundAction(NET_FW_PROFILE_TYPE2 profileType, int action);
    int get_DefaultOutboundAction(NET_FW_PROFILE_TYPE2 profileType);
    void put_DefaultOutboundAction(NET_FW_PROFILE_TYPE2 profileType, int action);
    bool IsRuleGroupCurrentlyEnabled([MarshalAs(UnmanagedType.BStr)] string group);
    void EnableRuleGroup(int profileTypesBitmask, [MarshalAs(UnmanagedType.BStr)] string group, bool enable);
    INetFwRules Rules { get; }
    INetFwServiceRestriction ServiceRestriction { get; }
    void EnableRuleGroup2(int profileTypesBitmask, [MarshalAs(UnmanagedType.BStr)] string group, bool enable);
    bool IsRuleGroupCurrentlyEnabled2(int profileTypesBitmask, [MarshalAs(UnmanagedType.BStr)] string group);
    int LocalPolicyModifyState { get; }
}

[ComImport]
[Guid("9C4C6277-5027-441E-AFAE-CA1F542DA009")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface INetFwRules : System.Collections.IEnumerable
{
    int Count { get; }
    void Add(INetFwRule rule);
    void Remove([MarshalAs(UnmanagedType.BStr)] string name);
    INetFwRule Item([MarshalAs(UnmanagedType.BStr)] string name);
    [DispId(-4)]
    new System.Collections.IEnumerator GetEnumerator();
}

[ComImport]
[Guid("AF230D27-BABA-4E42-ACED-F524F22CFCE2")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface INetFwRule
{
    string Name { get; set; }
    string Description { get; set; }
    string ApplicationName { get; set; }
    string ServiceName { get; set; }
    int Protocol { get; set; }
    string LocalPorts { get; set; }
    string RemotePorts { get; set; }
    string LocalAddresses { get; set; }
    string RemoteAddresses { get; set; }
    string IcmpTypesAndCodes { get; set; }
    NET_FW_RULE_DIRECTION Direction { get; set; }
    object Interfaces { get; set; }
    string InterfaceTypes { get; set; }
    bool Enabled { get; set; }
    string Grouping { get; set; }
    int Profiles { get; set; }
    bool EdgeTraversal { get; set; }
    NET_FW_ACTION Action { get; set; }
}

[ComImport]
[Guid("8267B3BB-36FC-4679-BFC7-5E5DE1A41CA1")]
[InterfaceType(ComInterfaceType.InterfaceIsDual)]
public interface INetFwServiceRestriction { }
