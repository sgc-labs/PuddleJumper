// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>The real PC's home network blocks (Windows Firewall rules, issue #107). Changing them needs an administrator, so those are skipped otherwise; each leaves the PC as it found it.</summary>
public sealed class HomeNetworkBlocksWindowsTests
{
    [Theory]
    [InlineData("SgcLabs")]
    [InlineData("Other-x")]
    [InlineData("SgcLabs-")]
    [InlineData("SgcLabs-a'b")]
    [InlineData("SgcLabs-a b")]
    [InlineData("Other-SgcSnowflake-HomeNetwork")]
    public void OnlySgcLabsNamesAreEverLookedUp(string name) => Assert.Throws<ArgumentException>(() => new WindowsHomeNetworkBlocks().Find(name));

    [Fact]
    public void ARuleThatIsNotThereIsFoundAsNoneWithoutAnAdministrator()
    {
        // Reading the rules needs no administrator. Windows says "not found" with 0x80070002, which late-bound COM gives as a FileNotFoundException.
        WindowsHomeNetworkBlocks blocks = new();
        Assert.Null(blocks.Find("SgcLabs-NoSuchRule" + Guid.NewGuid().ToString("N")[..8]));
    }

    /// <summary>Windows Firewall's policy, in memory: each read gives its HRESULT, as the real one does (issue #108).</summary>
    private sealed class FakePolicy(int profilesHr, int profiles, Dictionary<int, (int Hr, bool On)> enabled, int modifyHr, int modifyState) : IFirewallPolicy
    {
        public List<int> Asked { get; } = [];

        public int CurrentProfileTypes(out int bits)
        {
            bits = profiles;
            return profilesHr;
        }

        public int FirewallEnabled(int profile, out bool on)
        {
            Asked.Add(profile);
            (int hr, on) = enabled.GetValueOrDefault(profile, (unchecked((int)0x80070057), false));
            return hr;
        }

        public int LocalPolicyModifyState(out int state)
        {
            state = modifyState;
            return modifyHr;
        }
    }

    private const int SFalse = 1, Failed = unchecked((int)0x800706BA);   // S_FALSE; RPC_S_SERVER_UNAVAILABLE as an HRESULT

    [Fact]
    public void EachKindOfNetworkThePcIsOnIsAskedAloneAndOneThatFailsIsLeftUnread()
    {
        // CurrentProfileTypes can hold several kinds, and FirewallEnabled takes one (Microsoft Learn); a bit Windows has no kind for is not asked
        FakePolicy policy = new(0, 0x7 | 0x100, new() { [1] = (0, true), [2] = (Failed, false), [4] = (0, false) }, 0, 0);
        FirewallState state = WindowsHomeNetworkBlocks.ReadState(policy);
        Assert.Equal("1 2 4", string.Join(" ", policy.Asked));
        Assert.Equal(FirewallProfiles.Domain | FirewallProfiles.Private | FirewallProfiles.Public, state.Current);
        Assert.Equal(FirewallProfiles.Domain, state.On);
        Assert.Equal(FirewallProfiles.Public, state.Off);
        Assert.Equal(LocalRulesUse.Used, state.LocalRules);

        FakePolicy one = new(0, 2, new() { [2] = (0, false) }, 0, 0);
        Assert.Equal(FirewallProfiles.Private, WindowsHomeNetworkBlocks.ReadState(one).Off);
        Assert.Equal(2, Assert.Single(one.Asked));
    }

    [Theory]
    [InlineData(0, 0, LocalRulesUse.Used)]
    [InlineData(SFalse, 0, LocalRulesUse.UsedOnSome)]
    [InlineData(0, 1, LocalRulesUse.IgnoredByPolicy)]
    [InlineData(SFalse, 1, LocalRulesUse.IgnoredByPolicyOnSome)]
    [InlineData(0, 2, LocalRulesUse.InboundBlocked)]
    [InlineData(SFalse, 2, LocalRulesUse.InboundBlockedOnSome)]
    [InlineData(0, 7, LocalRulesUse.NotKnown)]
    [InlineData(Failed, 0, LocalRulesUse.NotRead)]
    [InlineData(2, 0, LocalRulesUse.NotRead)]
    public void WhetherRulesMadeOnThePcAreUsedKeepsWhetherItHoldsOnAllOrSome(int hr, int modifyState, LocalRulesUse use) =>
        Assert.Equal(use, WindowsHomeNetworkBlocks.ReadState(new FakePolicy(0, 4, new() { [4] = (0, true) }, hr, modifyState)).LocalRules);

    [Fact]
    public void KindsOfNetworkThatCannotBeReadAreNotGuessed()
    {
        FakePolicy policy = new(Failed, 7, new(), 0, 1);
        FirewallState state = WindowsHomeNetworkBlocks.ReadState(policy);
        Assert.Null(state.Current);
        Assert.Empty(policy.Asked);
        Assert.Equal(FirewallProfiles.None, state.On | state.Off);
        Assert.Equal(LocalRulesUse.IgnoredByPolicy, state.LocalRules);
    }

    [Fact]
    public void ThisPcsFirewallIsReadWithoutAnAdministratorAndChangesNothing()
    {
        // Only reads, so it is safe on any PC; what it finds is this PC's and is not checked, only that it is whole and nothing was thrown.
        FirewallState? state = WindowsHomeNetworkBlocks.ReadState();
        if (state?.Current is { } current)
        {
            Assert.Equal(FirewallProfiles.None, (state.On | state.Off) & ~current);
            Assert.Equal(FirewallProfiles.None, state.On & state.Off);
        }
    }

    [ElevatedFact]
    public void ARuleIsMadeAsAskedFoundAndRemovedAndOneMadeTwiceGoesWhole()
    {
        WindowsHomeNetworkBlocks blocks = new();
        string name = "SgcLabs-Test" + Guid.NewGuid().ToString("N")[..8] + "-HomeNetwork";
        const string exe = @"C:\ProgramData\SGC Labs\Test\sgc-snowflake.exe";
        Assert.Null(blocks.Find(name));
        try
        {
            blocks.Create(name, exe);
            Assert.Equal(exe, blocks.Find(name));
            Assert.Throws<InvalidOperationException>(() => blocks.Create(name, exe));   // never a second through this class
            dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!)!;
            dynamic rule = policy.Rules.Item(name);
            Assert.Equal(2, (int)rule.Direction);   // out
            Assert.Equal(0, (int)rule.Action);   // block
            Assert.Equal(256, (int)rule.Protocol);   // any
            Assert.Equal(0x7FFFFFFF, (int)rule.Profiles);
            Assert.True((bool)rule.Enabled);
            string remote = (string)rule.RemoteAddresses;
            foreach (string part in new[] { "LocalSubnet", "10.0.0.0/255.0.0.0", "192.168.0.0/255.255.0.0", "fc00::/7", "fe80::/10" }) { Assert.Contains(part, remote, StringComparison.OrdinalIgnoreCase); }
            // a second rule of the same name, as another tool might make it: the removal takes both
            dynamic twin = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", throwOnError: true)!)!;
            twin.Name = name;
            twin.ApplicationName = exe;
            twin.Direction = 2;
            twin.Action = 0;
            twin.Enabled = false;
            policy.Rules.Add(twin);
        }
        finally
        {
            blocks.Remove(name);
        }
        Assert.Null(blocks.Find(name));
        blocks.Remove(name);   // already gone is fine
    }
}
