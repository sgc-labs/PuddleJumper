// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The home network block through setup, update and removal: made with the proxy, given to a proxy set up before there was one, taken away
/// with it, never a rule of the name for another program, and a removal never held up by Windows Firewall.
/// </summary>
public sealed class SnowflakeHomeNetworkBlockTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";
    private const string Name = "SgcLabs-SgcSnowflake-HomeNetwork";
    private const string Other = @"C:\Other\other.exe";
    private static readonly string Exe = Path.Combine(Root, SnowflakeLayout.ExeName);

    private static Dictionary<string, JsonElement> Args(params (string Key, object Value)[] values) =>
        values.ToDictionary(v => v.Key, v => JsonSerializer.SerializeToElement(v.Value));

    private static Task<ElevatedResult> RunAsync(IElevatedOperation op, params (string Key, object Value)[] values) =>
        ElevatedRunner.RunAsync(op, new ElevatedRequest(op.Name, Args(values), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    private static Task<ElevatedResult> SetUpAsync(FakePc pc, FakeHomeNetworkBlocks? blocks) =>
        RunAsync(
            new SnowflakeSetup(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1, inventory: pc, limits: pc, blocks: blocks),
            ("userSid", FakePc.UserSid), ("capacity", 10), ("capGB", 0), ("capDay", 1), ("pauseOnBattery", false));

    private static Task<ElevatedResult> UpdateAsync(FakePc pc, FakeHomeNetworkBlocks blocks) =>
        RunAsync(new SnowflakeUpdate(pc, pc, pc, pc, pc, FakePc.ExeSha, pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, blocks), ("userSid", FakePc.UserSid));

    private static Task<ElevatedResult> RemoveAsync(FakePc pc, FakeHomeNetworkBlocks blocks) =>
        RunAsync(new SnowflakeRemove(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, pc, blocks: blocks));

    /// <summary>A proxy set up before there was a block, running the program before the upgrade.</summary>
    private static async Task<FakePc> SetUpBeforeBlocksAsync()
    {
        FakePc pc = new();
        Assert.True((await SetUpAsync(pc, null)).Done);
        pc.Folder![SnowflakeLayout.ExeName] = Encoding.ASCII.GetBytes("the program before the upgrade");
        pc.Log.Clear();
        return pc;
    }

    [Fact]
    public async Task SetupBlocksTheHomeNetworkInItsOwnStep()
    {
        FakePc pc = new();
        FakeHomeNetworkBlocks blocks = new();
        Assert.True((await SetUpAsync(pc, blocks)).Done);
        Assert.Equal(Exe, blocks.Rules[Name]);
        Assert.Single(blocks.Rules);
        IReadOnlyList<ElevatedStep> steps = new SnowflakeSetup(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, blocks: blocks)
            .Plan(Args(("userSid", FakePc.UserSid), ("capacity", 10), ("capGB", 0), ("capDay", 1), ("pauseOnBattery", false)));
        List<string> says = [.. steps.Select(s => s.Say)];
        Assert.Contains("Keeping it off your home network", says);
        Assert.True(says.IndexOf("Keeping it off your home network") < says.IndexOf("Starting sharing"));   // in place before the program first runs
        Assert.Equal(SupportStep.MakeHomeNetworkBlock, SupportVocabulary.StepOf("Keeping it off your home network"));
    }

    [Fact]
    public async Task AFailedSetupTakesTheBlockAwayAgainEvenAHalfMadeOne()
    {
        FakePc late = new() { FailCommand = "sdset" };
        FakeHomeNetworkBlocks lateBlocks = new();
        ElevatedResult r = await SetUpAsync(late, lateBlocks);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Empty(lateBlocks.Rules);

        FakePc pc = new();
        FakeHomeNetworkBlocks half = new() { FailCreate = true };
        ElevatedResult h = await SetUpAsync(pc, half);
        Assert.False(h.Done);
        Assert.True(h.Undone);
        Assert.Empty(half.Rules);
        Assert.Null(pc.ServiceState);
    }

    [Fact]
    public async Task SetupRefusesAnotherProgramsRuleAndChangesNothing()
    {
        FakePc pc = new();
        FakeHomeNetworkBlocks blocks = new();
        blocks.Rules[Name] = Other;
        ElevatedResult r = await SetUpAsync(pc, blocks);
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NameInUse, r.Why);
        Assert.Equal(Other, blocks.Rules[Name]);
        Assert.Null(pc.ServiceState);
        Assert.DoesNotContain("block create", blocks.Log);
        Assert.DoesNotContain("block remove", blocks.Log);
    }

    [Fact]
    public async Task ABlockLeftByARemovalCutShortIsMadeAgainAndOnlyOnce()
    {
        FakePc pc = new();
        FakeHomeNetworkBlocks blocks = new();
        blocks.Rules[Name] = Exe.ToUpperInvariant();   // Windows paths are compared as Windows compares them
        Assert.True((await SetUpAsync(pc, blocks)).Done);
        Assert.Equal(Exe, blocks.Rules[Name]);
        Assert.Single(blocks.Rules);
    }

    [Fact]
    public async Task UpdateAddsTheBlockToAnOlderProxy()
    {
        FakePc pc = await SetUpBeforeBlocksAsync();
        FakeHomeNetworkBlocks blocks = new();
        Assert.True((await UpdateAsync(pc, blocks)).Done);
        Assert.Equal(Exe, blocks.Rules[Name]);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
    }

    [Fact]
    public async Task UpdatesButLeavesOurBlockOrAnotherProgramsRuleAlone()
    {
        foreach (string there in new[] { Exe, Other })
        {
            FakePc pc = await SetUpBeforeBlocksAsync();
            FakeHomeNetworkBlocks blocks = new();
            blocks.Rules[Name] = there;
            Assert.True((await UpdateAsync(pc, blocks)).Done);
            Assert.Equal(there, blocks.Rules[Name]);
            Assert.DoesNotContain("block create", blocks.Log);
            Assert.DoesNotContain("block remove", blocks.Log);
            Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        }
    }

    [Fact]
    public async Task AnUpdateThatFailsAfterwardsTakesAwayTheBlockItMade()
    {
        FakePc pc = await SetUpBeforeBlocksAsync();
        byte[] before = pc.ProgramInUse!;
        pc.BrokenProgram = FakePc.ExeBytes;   // the new program does not answer, after the block is made
        FakeHomeNetworkBlocks blocks = new();
        ElevatedResult r = await UpdateAsync(pc, blocks);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Empty(blocks.Rules);   // put back as it was, as the result says
        Assert.Equal(before, pc.ProgramInUse);
    }

    [Fact]
    public async Task AnUpdateThatFailsTakesAwayAHalfMadeBlock()
    {
        FakePc pc = await SetUpBeforeBlocksAsync();
        FakeHomeNetworkBlocks blocks = new() { FailCreate = true };
        ElevatedResult r = await UpdateAsync(pc, blocks);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Empty(blocks.Rules);
    }

    [Fact]
    public async Task AnUpdateThatFailsLeavesABlockOrRuleThatWasThere()
    {
        foreach (string there in new[] { Exe, Other })
        {
            FakePc pc = await SetUpBeforeBlocksAsync();
            pc.BrokenProgram = FakePc.ExeBytes;
            FakeHomeNetworkBlocks blocks = new();
            blocks.Rules[Name] = there;
            ElevatedResult r = await UpdateAsync(pc, blocks);
            Assert.True(r.Undone);
            Assert.Equal(there, blocks.Rules[Name]);
            Assert.DoesNotContain("block create", blocks.Log);
            Assert.DoesNotContain("block remove", blocks.Log);
        }
    }

    [Fact]
    public async Task UpdateChangesNothingWhenFirewallDoesNotAnswer()
    {
        FakePc pc = await SetUpBeforeBlocksAsync();
        byte[] before = pc.ProgramInUse!;
        string? state = pc.ServiceState;
        FakeHomeNetworkBlocks blocks = new() { NotAnswering = true };
        ElevatedResult r = await UpdateAsync(pc, blocks);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.CouldNotGoAhead, r.Reason);   // as set-up: refused while it only looked
        Assert.Equal(before, pc.ProgramInUse);
        Assert.Equal(state, pc.ServiceState);   // sharing was never stopped
        Assert.Equal(["block find"], blocks.Log);
        Assert.Empty(blocks.Rules);
    }

    /// <summary>What Windows says of the firewall's service: its state (null for no service), or the error it answers with.</summary>
    [Theory]
    [InlineData(1, null, true)]
    [InlineData(null, null, true)]     // there is none
    [InlineData(2, null, false)]       // starting: another try will do
    [InlineData(3, null, false)]
    [InlineData(4, null, false)]       // it runs, so something else is wrong
    [InlineData(99, null, false)]      // a state Windows does not document
    [InlineData(null, 5, false)]       // Windows does not say
    public async Task AFirewallThatDoesNotAnswerIsNamedOnlyWhenItsServiceIsStopped(int? state, int? error, bool named)
    {
        foreach (bool update in new[] { false, true })
        {
            FakePc pc = update ? await SetUpBeforeBlocksAsync() : new FakePc();
            byte[]? before = pc.ProgramInUse;
            string? service = pc.ServiceState;
            pc.FirewallService = state is { } s ? new ServiceStatus(s, 0) : null;
            pc.FirewallQueryRefused = error;
            FakeHomeNetworkBlocks blocks = new() { NotAnswering = true };
            ElevatedResult r = update ? await UpdateAsync(pc, blocks) : await SetUpAsync(pc, blocks);
            Assert.False(r.Done);
            Assert.True(r.Undone);
            Assert.Equal(named ? ElevatedWhy.FirewallServiceStopped : ElevatedWhy.None, r.Why);
            Assert.Equal(named ? ElevatedReasons.Say(ElevatedWhy.FirewallServiceStopped) : ElevatedRunner.CouldNotGoAhead, r.Reason);
            Assert.Equal(["block find"], blocks.Log);
            Assert.Equal(before, pc.ProgramInUse);
            Assert.Equal(service, pc.ServiceState);
            Assert.Equal(update, pc.Folder is not null);
        }
    }

    /// <summary>A stopped service is no reason to refuse where Windows Firewall answers all the same.</summary>
    [Fact]
    public async Task AFirewallThatAnswersIsNotAskedAboutItsService()
    {
        FakePc pc = new() { FirewallService = new ServiceStatus(1, 0) };
        FakeHomeNetworkBlocks blocks = new();
        Assert.True((await SetUpAsync(pc, blocks)).Done);
        Assert.Equal(Exe, blocks.Rules[Name]);
    }

    /// <summary>The name is the one Windows knows, and this account, whatever it is, is told of it.</summary>
    [Fact]
    public void WindowsKnowsTheFirewallsServiceByThatName() => Assert.NotNull(new WindowsServiceQuery().Status(FirewallService.Name));

    [Fact]
    public async Task UpdateBlocksAfterReplacingBeforeStarting()
    {
        FakePc pc = new();
        List<string> says = [.. new SnowflakeUpdate(pc, pc, pc, pc, pc, FakePc.ExeSha, pc, pc, pc, Root, Service, blocks: new FakeHomeNetworkBlocks()).Plan(Args(("userSid", FakePc.UserSid))).Select(s => s.Say)];
        int block = says.IndexOf("Keeping it off your home network");
        Assert.True(says.IndexOf("Replacing the sharing program") < block && block < says.IndexOf("Starting sharing again, if it was running"));
    }

    [Fact]
    public void ARemovalLiftsTheBlockOnceTheProgramHasStoppedAndItsFilesHadTheirTurn()
    {
        FakePc pc = new();
        List<string> says = [.. new SnowflakeRemove(pc, pc, pc, Root, Service, blocks: new FakeHomeNetworkBlocks()).Plan(FakePc.NoArguments).Select(s => s.Say)];
        int rule = says.IndexOf("Removing the sharing program's home network rule");
        Assert.True(says.IndexOf("Stopping sharing and removing it from Windows") < says.IndexOf("Removing its files") && says.IndexOf("Removing its files") < rule);
        Assert.Equal(rule + 1, says.IndexOf("Removing its record of what happens"));   // then what does no harm by staying
    }

    [Fact]
    public async Task ARuleOfTheNameForEveryProgramIsNotOurs()
    {
        FakePc pc = new();
        FakeHomeNetworkBlocks blocks = new();
        blocks.Rules[Name] = string.Empty;   // what the real class gives for a rule with no program
        ElevatedResult r = await SetUpAsync(pc, blocks);
        Assert.Equal(ElevatedWhy.NameInUse, r.Why);
        Assert.Null(pc.ServiceState);
    }

    [Fact]
    public async Task ARemovalTakesTheBlockAwayWithAStepOfItsOwn()
    {
        FakePc pc = new();
        FakeHomeNetworkBlocks blocks = new();
        Assert.True((await SetUpAsync(pc, blocks)).Done);
        Assert.True((await RemoveAsync(pc, blocks)).Done);
        Assert.Empty(blocks.Rules);
        Assert.Null(pc.ServiceState);
        Assert.Contains("Removing the sharing program's home network rule", new SnowflakeRemove(pc, pc, pc, Root, Service, blocks: blocks).Plan(FakePc.NoArguments).Select(s => s.Say));
        Assert.Equal(SupportStep.RemoveHomeNetworkBlock, SupportVocabulary.StepOf("Removing the sharing program's home network rule"));
        Assert.Equal(SupportStep.RemoveHomeNetworkBlock, SupportVocabulary.StepOf("Removing your home network protection"));   // a log written by an earlier version
    }

    [Fact]
    public async Task RemovalKeepsAnotherProgramsRuleButRemovesTheProxy()
    {
        FakePc pc = new();
        FakeHomeNetworkBlocks blocks = new();
        Assert.True((await SetUpAsync(pc, blocks)).Done);
        blocks.Rules[Name] = Other;
        blocks.Log.Clear();
        Assert.True((await RemoveAsync(pc, blocks)).Done);
        Assert.Equal(Other, blocks.Rules[Name]);
        Assert.Null(pc.ServiceState);
        Assert.DoesNotContain("block remove", blocks.Log);
    }

    [Fact]
    public async Task RemovalGoesOnWhenFirewallDoesNotAnswer()
    {
        FakePc pc = new();
        FakeHomeNetworkBlocks blocks = new();
        Assert.True((await SetUpAsync(pc, blocks)).Done);
        blocks.NotAnswering = true;
        Assert.Equal(ElevatedRunner.CouldNotFinish, (await RemoveAsync(pc, blocks)).Reason);   // it may be there still, and the log says so
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
    }

    [Fact]
    public async Task RemovalGoesOnWhenLiftingTheBlockIsRefused()
    {
        FakePc pc = new();
        FakeHomeNetworkBlocks blocks = new();
        Assert.True((await SetUpAsync(pc, blocks)).Done);
        blocks.RemoveRefused = true;
        Assert.Equal(ElevatedRunner.CouldNotFinish, (await RemoveAsync(pc, blocks)).Reason);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.FolderRoot);
        Assert.Equal(Exe, blocks.Rules[Name]);   // left: it names a program that is gone
    }

    [Theory]
    [InlineData(typeof(System.Runtime.InteropServices.COMException), true)]
    [InlineData(typeof(FileNotFoundException), true)]
    [InlineData(typeof(UnauthorizedAccessException), true)]
    [InlineData(typeof(ArgumentException), true)]
    [InlineData(typeof(InvalidOperationException), false)]
    [InlineData(typeof(OperationCanceledException), false)]
    public void WhatCountsAsWindowsFirewallFailing(Type kind, bool counts) =>
        Assert.Equal(counts, WindowsHomeNetworkBlocks.IsFirewallFailure((Exception)Activator.CreateInstance(kind)!));

    [Fact]
    public void TheRuleBlocksTheHomeNetworkAndNothingPublic()
    {
        string[] ranges = SnowflakeProxy.HomeNetworkAddresses.Split(',');
        Assert.Contains("LocalSubnet", ranges);
        foreach (string range in new[] { "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16", "fc00::/7", "fe80::/10" }) { Assert.Contains(range, ranges); }
        foreach (string range in ranges.Where(r => r != "LocalSubnet"))
        {
            string[] parts = range.Split('/');
            System.Net.IPAddress first = System.Net.IPAddress.Parse(parts[0]);
            Assert.True(
                first.IsIPv6LinkLocal || first.IsIPv6UniqueLocal || first.IsIPv6SiteLocal || first.IsIPv6Multicast || first.Equals(System.Net.IPAddress.Broadcast) || IsPrivateOrSpecialV4(first)
                    || range == "64:ff9b:1::/48",   // local-use NAT64 (RFC 8215), never the well-known prefix that reaches public IPv4
                $"{range} is not a home network or special range");
        }
    }

    [Fact]
    public void TheRuleNameIsOneTheFirewallClassTakes()
    {
        Assert.Equal(Name, SnowflakeProxy.HomeNetworkBlockName(Service));
        Assert.Throws<ArgumentException>(() => new WindowsHomeNetworkBlocks().Find("Not ours"));
        foreach (string bad in new[] { @"relative\x.exe", @"\\server\share\x.exe", @"\\?\C:\x.exe", @"C:\a\..\x.exe", "C:/a/x.exe" })
        {
            Assert.Throws<ArgumentException>(() => new WindowsHomeNetworkBlocks().Create(Name, bad));
        }
        Assert.Equal("SgcLabs-" + new string('a', 64) + "-HomeNetwork", SnowflakeProxy.HomeNetworkBlockName(new string('a', 64)));
        Assert.Throws<ArgumentException>(() => new WindowsHomeNetworkBlocks().Find("SgcLabs-a-HomeNetwork-HomeNetwork" + new string('a', 60)));
        Assert.Null(new WindowsHomeNetworkBlocks().Find(SnowflakeProxy.HomeNetworkBlockName(new string('a', 64))));   // the longest service name's rule is a name it takes (read without an administrator)
    }

    private static bool IsPrivateOrSpecialV4(System.Net.IPAddress a)
    {
        if (a.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) { return false; }
        byte[] b = a.GetAddressBytes();
        return b[0] is 0 or 10 || (b[0] == 172 && b[1] is >= 16 and < 32) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] is >= 64 and < 128) || b[0] is >= 224 and < 240;
    }
}
