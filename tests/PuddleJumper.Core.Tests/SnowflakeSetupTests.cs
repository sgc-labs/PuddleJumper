// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>The Snowflake setup, run through the elevated runner against an in-memory PC: what it makes, and that every failure leaves the PC as it was.</summary>
public sealed class SnowflakeSetupTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";

    private static SnowflakeSetup Make(FakePc pc) =>
        new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, now: () => new DateTime(2026, 12, 2, 10, 30, 0, DateTimeKind.Utc), delay: (_, _) => Task.CompletedTask, random: n => 5, inventory: pc);

    private static Dictionary<string, JsonElement> Args(Action<Dictionary<string, object?>>? change = null)
    {
        Dictionary<string, object?> values = new() { ["userSid"] = FakePc.UserSid, ["capacity"] = 10, ["capGB"] = 0, ["capDay"] = 1, ["pauseOnBattery"] = false };
        change?.Invoke(values);
        return values.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value));
    }

    private static async Task<(ElevatedResult Result, List<string> Said)> RunAsync(FakePc pc, Dictionary<string, JsonElement>? args = null)
    {
        List<string> said = [];
        ElevatedResult result = await ElevatedRunner.RunAsync(Make(pc), new ElevatedRequest(SnowflakeSetup.OperationName, args ?? Args(), Guid.NewGuid().ToString("D")),
            p => { said.Add(p.Say); return Task.CompletedTask; }, CancellationToken.None);
        return (result, said);
    }

    private static void AssertPcAsFound(FakePc pc)
    {
        Assert.Null(pc.ServiceState);
        Assert.Equal(EventSourceKind.None, pc.Source);
        Assert.Null(pc.FolderRoot);
    }

    [Fact]
    public async Task ASetupMakesTheServiceTheSourceAndTheFolderAndStartsIt()
    {
        FakePc pc = new();
        (ElevatedResult r, List<string> said) = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Equal(EventSourceKind.Own, pc.Source);
        Assert.Equal(Root, pc.FolderRoot);
        Assert.Equal(FakePc.ServiceSid, pc.FolderOwnerSid);
        Assert.Equal(6, said.Count);
        Assert.All(said, s => Assert.DoesNotContain("\\", s, StringComparison.Ordinal));
        Assert.Equal("delayed-auto", pc.StartType);
        Assert.Equal(SnowflakeLayout.ImagePath(Root), pc.ImagePath);
    }

    [Fact]
    public async Task SharingIsSetToStartWithWindowsOnceItsFilesAreThereAndBeforeItIsStarted()
    {
        // A set-up cut short by power or a restart must never leave a service Windows starts by itself with no folder (another account could make one), and one cut
        // short while it starts or is waited for must not leave sharing that does not start with Windows: set-up again refuses, and nothing else sets it.
        FakePc pc = new();
        _ = await RunAsync(pc);
        int delayed = pc.Log.IndexOf("sc config");
        Assert.True(pc.Log.IndexOf("folder create") < delayed);
        Assert.True(pc.Log.IndexOf("sc sdset") < delayed);
        Assert.True(delayed < pc.Log.IndexOf("sc start"));
        Assert.Equal(delayed, pc.Log.LastIndexOf("sc config"));
        Assert.Equal("delayed-auto", pc.StartType);
    }

    [Fact]
    public async Task AStartWithWindowsThatIsReportedFailedAfterItTookIsSetBackToStartByHand()
    {
        FakePc pc = new() { FailsAfterStartingWithWindows = true };
        (ElevatedResult r, _) = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal("demand", pc.StartType);
        AssertPcAsFound(pc);
    }

    [Fact]
    public async Task AProxyThatDoesNotAnswerIsSetBackToStartByHandBeforeItsFolderIsTakenAway()
    {
        FakePc pc = new() { Answer = "nothing listens on its port" };
        _ = await RunAsync(pc);
        Assert.Equal("demand", pc.StartType);   // so the folder is never taken away from a service that Windows would start
        Assert.True(pc.Log.LastIndexOf("sc config") < pc.Log.IndexOf("folder remove"));
        AssertPcAsFound(pc);
    }

    [Fact]
    public async Task TheFolderHoldsTheCheckedProgramAConfThatTheHostWouldReadAndAMarkerForThisService()
    {
        FakePc pc = new();
        _ = await RunAsync(pc);
        Dictionary<string, byte[]> folder = pc.Folder!;
        Assert.Equal(new[] { SnowflakeLayout.ExeName, SnowflakeLayout.ConfName, SnowflakeLayout.MarkerName }.Order(StringComparer.Ordinal), folder.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(FakePc.ExeBytes, folder[SnowflakeLayout.ExeName]);
        byte[] conf = folder[SnowflakeLayout.ConfName];
        Assert.NotEqual(0xEF, conf[0]);   // no byte-order mark: the proxy refuses one
        Assert.True(SnowflakeConf.TryParse(Encoding.ASCII.GetString(conf), out SnowflakeSettings? s, out string why), why);
        Assert.Equal((10, 0, 1, false, true), (s!.Capacity, s.CapGB, s.CapDay, s.PauseOnBattery, s.Enabled));
        Assert.InRange(s.MetricsPort, SnowflakePorts.Lowest, SnowflakePorts.Highest);
        Assert.True(SnowflakeLayout.MarkerIsFor(pc.ReadMarker(Root), Service));
        Assert.Contains("set up=2026-12-02 10:30 UTC", pc.ReadMarker(Root), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ThePersonMayStartStopPauseAndContinueAndEveryOtherRuleStays()
    {
        FakePc pc = new();
        _ = await RunAsync(pc);
        Assert.Contains($"(A;;{ServiceSddl.StartStopPauseRights};;;{FakePc.UserSid})", pc.Sddl, StringComparison.Ordinal);
        foreach (string rule in new[] { "(A;;CCLCSWRPWPDTLOCRRC;;;SY)", "(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)", "(A;;CCLCSWLOCRRC;;;IU)", "(A;;CCLCSWLOCRRC;;;SU)" })
        {
            Assert.Contains(rule, pc.Sddl, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ThePortChosenIsNeverOneInUseOrReserved()
    {
        FakePc pc = new();
        for (int p = SnowflakePorts.Lowest; p <= SnowflakePorts.Highest; p++) { if (p != 12345) { _ = pc.Listening.Add(p); } }
        _ = await RunAsync(pc);
        Assert.True(SnowflakeConf.TryParse(Encoding.ASCII.GetString(pc.Folder![SnowflakeLayout.ConfName]), out SnowflakeSettings? s, out _));
        Assert.Equal(12345, s!.MetricsPort);
    }

    [Theory]
    [InlineData("create")]
    [InlineData("description")]
    [InlineData("sidtype")]
    [InlineData("privs")]
    [InlineData("failure")]
    [InlineData("failureflag")]
    [InlineData("config")]
    [InlineData("sdset")]
    public async Task AServiceCommandThatFailsLeavesTheServiceTheSourceAndTheFolderUnmade(string command)
    {
        FakePc pc = new() { FailCommand = command };
        (ElevatedResult r, _) = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        AssertPcAsFound(pc);
    }

    [Fact]
    public async Task ASourceLeftHalfMadeByAFailureIsRemovedAgainAndTheServiceToo()
    {
        FakePc pc = new() { SourceCreateFails = true };
        (ElevatedResult r, _) = await RunAsync(pc);
        Assert.True(r.Undone);
        AssertPcAsFound(pc);
    }

    [Fact]
    public async Task AFailedCheckIsSaidAsNothingChangedNotAsChangesPutBack()
    {
        FakePc pc = new() { ServiceState = "RUNNING" };
        (ElevatedResult r, _) = await RunAsync(pc);
        Assert.Equal(ElevatedWhy.ProxyExists, r.Why);
        Assert.Equal(ElevatedReasons.Say(ElevatedWhy.ProxyExists), r.Reason);   // the person is told why, in a plain sentence
    }

    [Fact]
    public async Task AFolderThatCannotBeMadePutsBackTheServiceAndTheSource()
    {
        FakePc pc = new() { ThrowOnCreateFolder = true };
        (ElevatedResult r, _) = await RunAsync(pc);
        Assert.True(r.Undone);
        AssertPcAsFound(pc);
        Assert.DoesNotContain("folder remove", pc.Log);   // nothing was made, so nothing is deleted
    }

    [Fact]
    public async Task AProxyThatDoesNotAnswerIsStoppedAndEverythingIsPutBackInOrder()
    {
        FakePc pc = new() { Answer = "nothing listens on its port" };
        (ElevatedResult r, _) = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        AssertPcAsFound(pc);
        List<string> after = pc.Log[pc.Log.IndexOf("wait up")..];
        Assert.True(after.IndexOf("sc stop") < after.IndexOf("folder remove"), "the proxy must let go of its files before the folder is deleted");
        Assert.True(after.IndexOf("folder remove") < after.IndexOf("source remove"));
        Assert.True(after.IndexOf("source remove") < after.IndexOf("sc delete"));
    }

    [Fact]
    public async Task AServiceThatIsThereAlreadyIsNeverReusedOrTouched()
    {
        FakePc pc = new() { ServiceState = "RUNNING" };
        (ElevatedResult r, _) = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.DoesNotContain("sc create", pc.Log);
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.DoesNotContain("sc stop", pc.Log);
    }

    [Fact]
    public async Task AFolderThatIsThereAlreadyIsNeverUsedOrDeleted()
    {
        FakePc pc = new() { FolderRoot = Root };
        (ElevatedResult r, _) = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(Root, pc.FolderRoot);
        Assert.DoesNotContain("sc create", pc.Log);
        Assert.DoesNotContain("folder remove", pc.Log);
    }

    [Theory]
    [InlineData(EventSourceKind.Own)]
    [InlineData(EventSourceKind.Other)]
    public async Task AnEventSourceThatIsThereAlreadyIsNeverReusedOrRemoved(EventSourceKind kind)
    {
        FakePc pc = new() { Source = kind };
        (ElevatedResult r, _) = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(kind, pc.Source);
        Assert.DoesNotContain("source remove", pc.Log);
        Assert.DoesNotContain("sc create", pc.Log);
    }

    [Fact]
    public async Task AParentFolderOthersCanChangeStopsTheSetupBeforeAnythingIsMade()
    {
        FakePc pc = new() { Parent = "the folder can be changed by Users" };
        (ElevatedResult r, _) = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.DoesNotContain("sc create", pc.Log);
        AssertPcAsFound(pc);
    }

    [Fact]
    public async Task AProgramThatIsNotThePinnedOneIsNeverUsed()
    {
        FakePc pc = new();
        SnowflakeSetup other = new(pc, pc, pc, pc, pc, new string('0', 64), Root, Service, delay: (_, _) => Task.CompletedTask);
        ElevatedResult r = await ElevatedRunner.RunAsync(other, new ElevatedRequest(SnowflakeSetup.OperationName, Args(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.False(r.Done);
        Assert.DoesNotContain("sc create", pc.Log);
        AssertPcAsFound(pc);
    }

    [Fact]
    public async Task AProgramThatCannotBeReadStopsTheSetupBeforeAnythingIsMade()
    {
        FakePc pc = new() { ExeUnreadable = true };
        (ElevatedResult r, _) = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.DoesNotContain("sc create", pc.Log);
    }

    public static TheoryData<string, object?> BadArguments => new()
    {
        { "capacity", -1 }, { "capacity", 201 }, { "capGB", 1_000_000 }, { "capacity", "ten" }, { "capGB", -1 }, { "capDay", 0 }, { "capDay", 29 },
        { "pauseOnBattery", 1 }, { "userSid", "S-1-5-18" }, { "userSid", "S-1-5-21-1-2-3-4\n" }, { "userSid", "" }, { "userSid", 5 },
        // A yes to a warning about Tor is true or false and nothing else: text, a number or null is never read as a yes (sgc-labs/PuddleJumper#2).
        { "torNotCheckedAccepted", "true" }, { "torNotCheckedAccepted", 1 }, { "torNotCheckedAccepted", null },
        { "torWarningAccepted", "true" }, { "torWarningAccepted", 1 }, { "torWarningAccepted", null },
    };

    /// <summary>A yes sent as false is no yes: the setup still refuses beside the Tor it was about, with the kind it found, before anything changes.</summary>
    [Theory]
    [InlineData("torNotCheckedAccepted", null, ElevatedWhy.TorFoundNotChecked)]       // Tor whose torrc could not be read
    [InlineData("torWarningAccepted", null, ElevatedWhy.TorFoundNotChecked)]
    [InlineData("torWarningAccepted", "BridgeRelay 1", ElevatedWhy.TorBridgeFound)]
    [InlineData("torNotCheckedAccepted", "BridgeRelay 1", ElevatedWhy.TorBridgeFound)]
    public async Task AYesToTorSentAsFalseIsNoYes(string key, string? torrc, ElevatedWhy expected)
    {
        FakePc pc = new();
        pc.Tors.Add(new("tor", @"C:\Tor\torrc", torrc));
        (ElevatedResult r, _) = await RunAsync(pc, Args(a => a[key] = false));
        Assert.False(r.Done);
        Assert.True(r.Undone);
        Assert.Equal(expected, r.Why);
        Assert.DoesNotContain("sc create", pc.Log);
        AssertPcAsFound(pc);
    }

    [Theory]
    [MemberData(nameof(BadArguments))]
    public async Task AnArgumentOutOfRangeOrOfTheWrongKindIsRefusedAndNothingIsDone(string key, object? value)
    {
        FakePc pc = new();
        (ElevatedResult r, _) = await RunAsync(pc, Args(a => a[key] = value));
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        Assert.Empty(pc.Log);
    }

    [Fact]
    public async Task AMissingOrExtraArgumentIsRefusedAndNothingIsDone()
    {
        FakePc pc = new();
        Assert.Equal(ElevatedRunner.NotUnderstood, (await RunAsync(pc, Args(a => a.Remove("capDay")))).Result.Reason);
        Assert.Equal(ElevatedRunner.NotUnderstood, (await RunAsync(pc, Args(a => a["root"] = @"C:\Windows"))).Result.Reason);
        Assert.Empty(pc.Log);
    }

    // ---- issue 23: a new proxy pauses on a metered connection unless the request says otherwise

    [Fact]
    public async Task ANewProxyPausesOnAMeteredConnectionUnlessTheRequestSaysNot()
    {
        FakePc pc = new();
        Assert.True((await RunAsync(pc)).Result.Done);   // an app from before the setting
        string conf = Encoding.ASCII.GetString(pc.Folder![SnowflakeLayout.ConfName]);
        Assert.Contains("PauseOnMetered=1\r\n", conf, StringComparison.Ordinal);
        Assert.True(SnowflakeConf.TryParse(conf, out SnowflakeSettings? s, out _) && s!.PauseOnMetered);

        FakePc off = new();
        Assert.True((await RunAsync(off, Args(a => a["pauseOnMetered"] = false))).Result.Done);
        Assert.DoesNotContain("PauseOnMetered", Encoding.ASCII.GetString(off.Folder![SnowflakeLayout.ConfName]), StringComparison.Ordinal);

        FakePc bad = new();
        (ElevatedResult r, _) = await RunAsync(bad, Args(a => a["pauseOnMetered"] = 1));
        Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        Assert.Empty(bad.Log);
    }
}
