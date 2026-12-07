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
