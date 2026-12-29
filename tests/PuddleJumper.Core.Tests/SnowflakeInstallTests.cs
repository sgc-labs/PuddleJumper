// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// Putting sharing right, as the setup program and the app's Start sharing run it: one test or more for each thing it can find on a PC.
/// It asks nothing, never starts sharing that was stopped, names no account on the folders but the one reader, and changes nothing that is
/// not provably Puddle Jumper's.
/// </summary>
public sealed class SnowflakeInstallTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";
    private const string Other = "S-1-5-21-1000000000-2000000000-3000000000-1002";
    private static readonly byte[] OldProgram = Encoding.ASCII.GetBytes("the program before the upgrade");
    private static readonly string ReaderRule = $"(A;;{ServiceSddl.StartStopPauseRights};;;{FakePc.UserSid})";

    private static SnowflakeInstall Install(FakePc pc, bool protection = false, bool byTheInstaller = false, FakeHomeNetworkBlocks? blocks = null)
    {
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1, inventory: pc, limits: pc, blocks: blocks, records: pc, home: () => false);
        SnowflakeUpdate update = new(pc, pc, pc, pc, pc, FakePc.ExeSha, pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, blocks, stop: pc, limits: pc, home: () => false);
        return new SnowflakeInstall(setup, update, pc, pc, pc, pc, pc, pc, Root, Service, pc, (_, _) => Task.CompletedTask, () => protection, byTheInstaller, pc, pc, home: () => false);
    }

    private static Dictionary<string, JsonElement> Args(string? account = FakePc.UserSid) =>
        account is null ? [] : new() { ["userSid"] = JsonSerializer.SerializeToElement(account) };

    private static Task<ElevatedResult> RunAsync(FakePc pc, string? account = FakePc.UserSid, bool protection = false, bool byTheInstaller = false, List<string>? said = null, FakeHomeNetworkBlocks? blocks = null) =>
        ElevatedRunner.RunAsync(Install(pc, protection, byTheInstaller, blocks), new ElevatedRequest(SnowflakeInstall.OperationName, Args(account), Guid.NewGuid().ToString("D")), p => { said?.Add(p.Say); return Task.CompletedTask; }, CancellationToken.None);

    private static readonly byte[] MonthSoFar = Encoding.ASCII.GetBytes("{\"month\":41}");

    /// <summary>A PC with sharing as an earlier version's set-up left it: running, this account its one person, the program before the upgrade.</summary>
    private static async Task<FakePc> WithEarlierSetUpAsync(string state = "RUNNING", bool oldProgram = true)
    {
        FakePc pc = new();
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1, limits: pc, records: pc);
        Dictionary<string, JsonElement> args = new()
        {
            ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = JsonSerializer.SerializeToElement(25), ["capGB"] = JsonSerializer.SerializeToElement(50),
            ["capDay"] = JsonSerializer.SerializeToElement(7), ["pauseOnBattery"] = JsonSerializer.SerializeToElement(false), ["pauseOnMetered"] = JsonSerializer.SerializeToElement(false),
        };
        Assert.True((await ElevatedRunner.RunAsync(setup, new ElevatedRequest(SnowflakeSetup.OperationName, args, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None)).Done);
        if (oldProgram) { pc.Folder![SnowflakeLayout.ExeName] = OldProgram; }
        pc.ServiceState = state;
        pc.Log.Clear();
        return pc;
    }

    // ---- the earlier program still runs

    /// <summary>Setup leaves the new program running, also when the start of the earlier one did not show yet, or a run cut short left it running.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task TheEarlierProgramIsNotLeftRunningByAnInstall(bool cutShort, bool byTheInstaller)
    {
        FakePc pc = await WithEarlierSetUpAsync(cutShort ? "RUNNING" : "STOPPED");
        if (cutShort)
        {
            pc.Folder![SnowflakeLayout.ExeName] = FakePc.ExeBytes;
            pc.Folder[SnowflakeLayout.OldExeName] = OldProgram;
            pc.RunsMovedAside();
        }
        else { pc.ProgramMoving = () => pc.StartedUnseen(4); }
        Assert.True((await RunAsync(pc, byTheInstaller: byTheInstaller)).Done);
        Assert.Equal(("RUNNING", SnowflakeLayout.ExeName, FakePc.ExeBytes), (pc.ServiceState, pc.RunsFrom, pc.ProgramInUse));
        Assert.DoesNotContain(SnowflakeLayout.OldExeName, pc.Folder!.Keys);
    }

    // ---- nothing of ours on the PC

    [Fact]
    public async Task ANewPcIsSetUpAndLeftStopped()
    {
        FakePc pc = new();
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Equal("PAUSED", pc.ServiceState);                      // the program is up and shares nothing
        Assert.Equal("delayed-auto", pc.StartType);
        Assert.Equal(ProxyStop.NoTime, pc.StopContent);               // nobody stopped it: it has not been started
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal(SnowflakeSetup.StartingSettings with { MetricsPort = pc.Settings().MetricsPort }, pc.Settings() with { GeoIP = false, GeoIPv6 = false });
        Assert.Equal(RegistryServiceRecords.RecordValue, pc.ServiceRecord);
        Assert.DoesNotContain("sc pause", pc.Log);                    // it came up stopped by itself
    }

    [Fact]
    public async Task TheStopIsInPlaceBeforeWindowsIsToldToStartItAndBeforeItsFirstStart()
    {
        FakePc pc = new();
        Assert.True((await RunAsync(pc)).Done);
        List<string> order = [.. pc.Log.Where(l => l is "stop make" or "sc config" or "sc start" or "folder create" or "sc create" or "sc sdset")];
        // and the rule that lets everyone signed in start it comes last: until it is up and seen stopped, no other account can start or continue it
        Assert.Equal(["sc create", "folder create", "stop make", "sc config", "sc start", "sc sdset"], order);
    }

    [Fact]
    public async Task TheStartingSettingsAreTheOnesThePersonIsTold()
    {
        SnowflakeSettings s = SnowflakeSetup.StartingSettings;
        Assert.Equal((10, 0, 1, true, true, true), (s.Capacity, s.CapGB, s.CapDay, s.PauseOnBattery, s.PauseOnMetered, s.Enabled));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task TheAccountGivenIsTheOneReaderAndEveryoneMayStartAndStop()
    {
        FakePc pc = new();
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(FakePc.UserSid, pc.FolderReaderSid);
        Assert.Contains(ReaderRule, pc.Sddl, StringComparison.Ordinal);
        Assert.Contains(ServiceSddl.EveryoneRule, pc.Sddl, StringComparison.Ordinal);
        Assert.Equal([FakePc.UserSid], ServiceSddl.PeopleGranted(pc.Sddl));   // the group's rule is never counted as a person
    }

    [Theory]
    [InlineData(null, false)]             // a setup run by the system: no person to name
    [InlineData(FakePc.UserSid, true)]    // administrator protection: the approving account is not the person's
    public async Task WithNoPersonToNameNobodyReadsTheFolders(string? account, bool protection)
    {
        FakePc pc = new();
        Assert.True((await RunAsync(pc, account, protection)).Done);
        Assert.Null(pc.FolderReaderSid);
        Assert.Empty(ServiceSddl.PeopleGranted(pc.Sddl));
        Assert.Equal("PAUSED", pc.ServiceState);
    }

    [Fact]
    public void TheFoldersRulesNameNoGroupAndNoOneWhenThereIsNoReader()
    {
        string sid = ServiceIdentity.Sid(Service);
        foreach (string rules in new[] { SnowflakeLayoutRights.RootSddl(sid, null), SnowflakeLayoutRights.DataSddl(sid, null), SnowflakeLayoutRights.RootFileDacl(sid, null), SnowflakeLayoutRights.DataFileDacl(sid, null) })
        {
            Assert.DoesNotContain("S-1-5-21", rules, StringComparison.Ordinal);
            foreach (string group in new[] { ";IU)", ";AU)", ";BU)", ";WD)", ";S-1-5-4)", ";S-1-1-0)", ";S-1-5-11)", ";S-1-5-32-545)" }) { Assert.DoesNotContain(group, rules, StringComparison.Ordinal); }
        }
        Assert.Equal(SnowflakeLayoutRights.RootSddl(sid, FakePc.UserSid).Replace($"(A;OICI;0x1200a9;;;{FakePc.UserSid})", string.Empty, StringComparison.Ordinal), SnowflakeLayoutRights.RootSddl(sid, null));
    }

    [Fact]
    public async Task ATorBridgeDoesNotRefuseItButAnotherProxyDoes()
    {
        FakePc bridge = new();
        bridge.Tors.Add(new("tor", @"C:\Tor\torrc", "BridgeRelay 1"));
        Assert.True((await RunAsync(bridge)).Done);                   // nothing is shared yet: the app asks when Start sharing is pressed
        Assert.Equal("PAUSED", bridge.ServiceState);

        FakePc other = new();
        other.OtherProxies.Add("SomeoneElsesSnowflake");
        ElevatedResult r = await RunAsync(other);
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.OtherProxy, r.Why);
        Assert.Null(other.ServiceState);
    }

    [Fact]
    public async Task AProgramThatDoesNotStayStoppedLeavesNothingBehind()
    {
        FakePc pc = new() { StopNeverShows = true, PauseNeverShows = true };   // it would be sharing with nobody having pressed Start
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.Folder);
        Assert.Null(pc.StopContent);
    }

    [Fact]
    public async Task AFailedStartLeavesNothingWindowsStartsByItself()
    {
        FakePc pc = new() { Answer = "it did not answer" };
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.Folder);
    }

    // ---- a folder of ours, its service gone

    [Fact]
    public async Task AFolderOfOursWithNoServiceKeepsItsSettingsAndItsSpeedLimit()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        SnowflakeSettings before = pc.Settings();
        pc.Limits[SnowflakeProxy.SpeedLimitName(Service)] = new SpeedLimit(Path.Join(Root, SnowflakeLayout.ExeName), 20_000_000);
        pc.ServiceState = null;   // deleted by hand, or a removal cut short
        pc.ServiceRecord = null;
        pc.Sddl = FakePc.Original;
        Assert.True((await RunAsync(pc)).Done);
        SnowflakeSettings after = pc.Settings();
        Assert.Equal((before.Capacity, before.CapGB, before.CapDay, before.PauseOnBattery, before.PauseOnMetered), (after.Capacity, after.CapGB, after.CapDay, after.PauseOnBattery, after.PauseOnMetered));
        Assert.Equal(20, after.RateMbit);   // the sharing program holds it now
        Assert.Empty(pc.Limits);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.Equal(ProxyStop.NoTime, pc.StopContent);
    }

    [Fact]
    public async Task AFolderThatIsNotOursRefusesItAndIsNotTouched()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        pc.ServiceState = null;
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes("service=SgcSnowflake\r\nkind=snowflake\r\napp=Chappaai\r\n");
        Dictionary<string, byte[]> before = new(pc.Folder);
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.FolderInTheWay, r.Why);
        Assert.Equal(before, pc.Folder);
        Assert.Null(pc.ServiceState);
    }

    // ---- a service of ours, its folder gone

    [Fact]
    public async Task AServiceOfOursWithNoFolderIsClearedThenSetUp()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        pc.ServiceState = "STOPPED";
        pc.FolderRoot = null;
        pc.Folder = null;
        pc.StopContent = null;
        Assert.True((await RunAsync(pc)).Done);
        Assert.True(pc.Log.IndexOf("sc delete") < pc.Log.IndexOf("sc create"));
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal(RegistryServiceRecords.RecordValue, pc.ServiceRecord);
    }

    [Fact]
    public async Task AServiceWithNoFolderAndNoRecordIsNotOursToClear()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        pc.ServiceState = "STOPPED";
        pc.FolderRoot = null;
        pc.Folder = null;
        pc.ServiceRecord = null;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.Equal("STOPPED", pc.ServiceState);
    }

    [Fact]
    public async Task ARecordedServiceWithNoFolderThatRunsAnotherProgramIsNotCleared()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        pc.ServiceState = "RUNNING";
        pc.FolderRoot = null;
        pc.Folder = null;
        pc.ImagePath = "\"C:\\Windows\\System32\\other.exe\"";
        Assert.Equal(RegistryServiceRecords.RecordValue, pc.ServiceRecord);   // so only the program tells it is not ours
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.DoesNotContain("sc stop", pc.Log);
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    // ---- a service and folder of ours

    [Fact]
    public async Task RunningSharingGetsTheNewProgramAndIsRunningAgain()
    {
        FakePc pc = await WithEarlierSetUpAsync("RUNNING");
        Assert.True((await RunAsync(pc, Other)).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Null(pc.StopContent);
        Assert.Equal(25, pc.Settings().Capacity);   // its settings are the person's
    }

    [Fact]
    public async Task StoppedSharingGetsTheNewProgramAndStaysStopped()
    {
        FakePc pc = await WithEarlierSetUpAsync("PAUSED");
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.NotNull(pc.StopContent);
        Assert.DoesNotContain("sc pause", pc.Log);   // never running in between
    }

    [Fact]
    public async Task TheOnePersonAlreadyThereStaysTheReaderWhoeverRunsTheSetup()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        Assert.True((await RunAsync(pc, Other)).Done);
        Assert.Equal((Root, ServiceIdentity.Sid(Service), (string?)FakePc.UserSid), pc.FoldersProtected);
        Assert.Equal([FakePc.UserSid], ServiceSddl.PeopleGranted(pc.Sddl));
        Assert.DoesNotContain(Other, pc.Sddl, StringComparison.Ordinal);
        Assert.Contains(ServiceSddl.EveryoneRule, pc.Sddl, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithNoPersonInTheRulesTheAccountGivenBecomesTheOnlyOne()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        NameNobody(pc);
        Assert.True((await RunAsync(pc, Other)).Done);
        Assert.Equal((Root, ServiceIdentity.Sid(Service), (string?)Other), pc.FoldersProtected);
        Assert.Equal([Other], ServiceSddl.PeopleGranted(pc.Sddl));
    }

    [Fact]
    public async Task WithTwoPeopleInTheRulesOnlyTheAccountGivenIsKept()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        const string third = "S-1-5-21-1000000000-2000000000-3000000000-1003";
        pc.Sddl = ServiceSddl.WithUser(pc.Sddl, third, grant: true, ServiceSddl.StartStopPauseRights);
        Assert.True((await RunAsync(pc, Other)).Done);
        Assert.Equal([Other], ServiceSddl.PeopleGranted(pc.Sddl));
        Assert.Equal((Root, ServiceIdentity.Sid(Service), (string?)Other), pc.FoldersProtected);
    }

    [Fact]
    public async Task TheSetupProgramNamesAReaderOnlyForSharingItSetsUp()
    {
        // nothing there: the account the setup program ran as is the reader of what is set up
        FakePc fresh = new();
        Assert.True((await RunAsync(fresh, byTheInstaller: true)).Done);
        Assert.Equal(FakePc.UserSid, fresh.FolderReaderSid);

        // sharing that is there, with nobody in its rules or with two people: no account is made the reader, whoever the run names
        FakePc nobody = await WithEarlierSetUpAsync();
        NameNobody(nobody);
        Assert.True((await RunAsync(nobody, Other, byTheInstaller: true)).Done);
        Assert.Equal((Root, ServiceIdentity.Sid(Service), (string?)null), nobody.FoldersProtected);
        Assert.Empty(ServiceSddl.PeopleGranted(nobody.Sddl));

        FakePc two = await WithEarlierSetUpAsync();
        two.Sddl = ServiceSddl.WithUser(two.Sddl, "S-1-5-21-1000000000-2000000000-3000000000-1003", grant: true, ServiceSddl.StartStopPauseRights);
        Assert.True((await RunAsync(two, Other, byTheInstaller: true)).Done);
        Assert.Empty(ServiceSddl.PeopleGranted(two.Sddl));

        // the one person already there stays
        FakePc one = await WithEarlierSetUpAsync();
        Assert.True((await RunAsync(one, Other, byTheInstaller: true)).Done);
        Assert.Equal([FakePc.UserSid], ServiceSddl.PeopleGranted(one.Sddl));
        Assert.Equal((Root, ServiceIdentity.Sid(Service), (string?)FakePc.UserSid), one.FoldersProtected);
    }

    [Fact]
    public async Task AFailedUpdateLeavesSharingThePersonHadStoppedNotRunning()
    {
        // the program going back shares as soon as it starts, whatever is on file: it is not started
        FakePc pc = await WithEarlierSetUpAsync("PAUSED");
        pc.BrokenProgram = FakePc.ExeBytes;
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal("STOPPED", pc.ServiceState);
        Assert.Equal(1, pc.Log.Count(l => l == "sc start"));   // the new program's one start, and none of the old one's

        // sharing that was on comes back on, as before
        FakePc on = await WithEarlierSetUpAsync();
        on.BrokenProgram = FakePc.ExeBytes;
        Assert.False((await RunAsync(on)).Done);
        Assert.Equal((OldProgram, "RUNNING"), (on.ProgramInUse!, on.ServiceState));
    }

    [Fact]
    public async Task TheRulesOfSharingThatIsThereAreWrittenOnlyOnceTheNewProgramIsInUse()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(["sc stop", "sc start", "sc sdset"], pc.Log.Where(l => l is "sc stop" or "sc start" or "sc sdset"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SharingWhoseMakingWasCutShortIsMadeAgainWithItsSettings(bool byTheInstaller)
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(SnowflakeConf.Write(pc.Settings() with { CapGB = 77 }));
        pc.Unfinished = true;
        ElevatedResult r = await RunAsync(pc, byTheInstaller: byTheInstaller);
        Assert.True(r.Done);
        Assert.Contains("sc delete", pc.Log);
        Assert.Equal(("PAUSED", "delayed-auto"), (pc.ServiceState, pc.StartType));   // up, and stopped until Start sharing
        Assert.Equal(77, pc.Settings().CapGB);
        Assert.Equal(FakePc.UserSid, pc.FolderReaderSid);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task SharingThatCouldNotStartOnItsDataIsMadeAgainWithItsSettings(bool byTheInstaller, bool onlyAtTheFirstLook)
    {
        FakePc pc = await WithEarlierSetUpAsync();
        pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(SnowflakeConf.Write(pc.Settings() with { CapGB = 77 }));
        pc.Totals["state.json"] = MonthSoFar;
        (pc.Blocked, pc.BlockedOnce) = (true, onlyAtTheFirstLook);
        Assert.True((await RunAsync(pc, byTheInstaller: byTheInstaller)).Done);
        Assert.Contains("sc delete", pc.Log);
        Assert.Equal(("PAUSED", "delayed-auto"), (pc.ServiceState, pc.StartType));
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal((77, FakePc.UserSid), (pc.Settings().CapGB, pc.FolderReaderSid));
        Assert.Equal(MonthSoFar, pc.Totals["state.json"]);
    }

    /// <summary>The program writes its totals as it stops: those are carried over, unless they cannot be read then.</summary>
    [Theory]
    [InlineData("written", "{\"month\":43}")]
    [InlineData("held", "{\"month\":41}")]
    [InlineData("damaged", "{\"month\":41}")]
    [InlineData("gone", "{\"month\":41}")]
    public async Task WhatWasSharedUntilTheStopIsCarriedOver(string atTheStop, string carried)
    {
        FakePc pc = await WithEarlierSetUpAsync();
        pc.Totals["state.json"] = MonthSoFar;
        pc.Blocked = true;
        pc.Stopped = () =>
        {
            pc.Totals["state.json"] = atTheStop == "damaged" ? [] : Encoding.ASCII.GetBytes("{\"month\":43}");
            if (atTheStop == "gone") { pc.Totals.Clear(); }
            if (atTheStop == "held") { pc.HeldFile = "totals"; }
        };
        Assert.True((await RunAsync(pc)).Done);
        Assert.Contains("sc delete", pc.Log);
        Assert.Equal(carried, Encoding.ASCII.GetString(pc.Totals["state.json"]));
    }

    [Fact]
    public async Task TotalsFirstWrittenAtTheStopAreCarriedOverToo()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        (pc.Totals, pc.Blocked) = ([], true);
        pc.Stopped = () => pc.Totals["state.json"] = MonthSoFar;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Contains("sc delete", pc.Log);
        Assert.Equal(MonthSoFar, pc.Totals["state.json"]);
    }

    /// <summary>What was kept for a remake that failed would take the place of the totals and settings of the months after it.</summary>
    [Theory]
    [InlineData("stop", false)]
    [InlineData("delete", false)]
    [InlineData("delete", true)]
    public async Task ARemakeThatFailsWhileSharingStaysKeepsNoCopyOfItsOwn(string fails, bool fromAnEarlierRun)
    {
        FakePc pc = await WithEarlierSetUpAsync();
        pc.Totals["state.json"] = MonthSoFar;
        pc.Blocked = true;
        byte[] earlier = new KeptSharing(pc.Settings(), 0, LimitLost: false, new Dictionary<string, byte[]>(pc.Totals)).ToBytes();
        if (fromAnEarlierRun) { pc.SavedBeside = earlier; }
        pc.FailCommand = fails;
        Assert.False((await RunAsync(pc)).Done);
        Assert.Contains("kept save", pc.Log);
        Assert.NotNull(pc.ServiceState);
        Assert.Equal(MonthSoFar, pc.Totals["state.json"]);
        Assert.Equal(fromAnEarlierRun, pc.SavedBeside is not null);   // an earlier run's may be all there is
    }

    /// <summary>A folder in the stop's place is no stop that waits for the settings: nobody is told that they were reset.</summary>
    [Fact]
    public async Task AFolderInTheStopsPlaceBecomesAnOrdinaryStop()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        (pc.Blocked, pc.StopIsAFolder) = (true, true);
        List<string> said = [];
        Assert.True((await RunAsync(pc, said: said)).Done);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.Equal(ProxyStop.NoTime, pc.StopContent);
        Assert.DoesNotContain(SnowflakeInstall.ResetStep, said);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AServiceWindowsPutBackBareGetsAllItHadAndNothingElseChanges(bool byTheInstaller)
    {
        FakePc pc = await PutBackBareAsync();
        pc.StopContent = Encoding.ASCII.GetBytes("1789000000");
        (pc.StartType, string type) = byTheInstaller ? ("disabled", "disabled") : ("auto", "delayed-auto");   // Windows puts it back without its delay
        Assert.True((await RunAsync(pc, byTheInstaller: byTheInstaller)).Done);
        Assert.Equal(("STOPPED", type, true, RegistryServiceRecords.RecordValue), (pc.ServiceState, pc.StartType, pc.HasIdentity, pc.ServiceRecord));
        Assert.Contains(ServiceSddl.EveryoneRule, pc.Sddl, StringComparison.Ordinal);
        Assert.Equal(["sc description", "sc privs", "sc failure", "sc failureflag", "sc sidtype", "sc sdset"],
            pc.Log.Where(l => l is "sc description" or "sc privs" or "sc failure" or "sc failureflag" or "sc sidtype" or "sc sdset"));   // whoever may start it finds it whole
        Assert.Equal("1789000000", Encoding.ASCII.GetString(pc.StopContent!));
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.DoesNotContain("sc start", pc.Log);
        HasEverything(pc, inWindows: true);   // nothing runs that could report the number yet
    }

    [Fact]
    public async Task ABareServiceThatCameBackWithItsRulesKeepsThem()
    {
        FakePc pc = await PutBackBareAsync();
        pc.HasIdentity = true;
        Assert.True((await RunAsync(pc)).Done);
        (string rules, pc.HasIdentity) = (pc.Sddl, false);
        pc.Log.Clear();
        Assert.True((await RunAsync(pc, account: null, byTheInstaller: true)).Done);
        Assert.Equal((rules, true), (pc.Sddl, pc.HasIdentity));
        Assert.DoesNotContain("sc sdset", pc.Log);
        Assert.Contains(ReaderRule, rules, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpeningTheSettingsOfABareServiceMakesItWholeToo()
    {
        FakePc pc = await PutBackBareAsync();
        Assert.False((await OpenSettingsAsync(pc)).Done);   // the folder names somebody else: their place is not taken
        Assert.Equal((false, FakePc.UserSid), (pc.HasIdentity, pc.FolderReaderSid));
        Assert.True((await OpenSettingsAsync(pc, FakePc.UserSid)).Done);
        Assert.True(pc.HasIdentity);
    }

    [Fact]
    public async Task AServiceThatCouldNotBeMadeWholeIsStillSeenAsBare()
    {
        FakePc pc = await PutBackBareAsync();
        pc.FailCommand = "failureflag";
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal((false, FakePc.Original), (pc.HasIdentity, pc.Sddl));
        pc.FailCommand = null;
        Assert.True((await RunAsync(pc)).Done);
        Assert.True(pc.HasIdentity);
    }

    [Fact]
    public async Task ABareServiceSwitchedOffMeanwhileStaysSwitchedOff()
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        (pc.HasIdentity, pc.ServiceRecord, pc.Sddl, pc.StartType) = (false, null, FakePc.Original, "auto");
        pc.AfterProgramWrite = () => pc.StartType = "disabled";
        Assert.True((await RunAsync(pc, byTheInstaller: true)).Done);
        Assert.Equal((true, "disabled"), (pc.HasIdentity, pc.StartType));
    }

    [Fact]
    public async Task AWholeServiceIsNotGivenItsIdentityAgain()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        Assert.True((await RunAsync(pc)).Done);
        Assert.DoesNotContain("sc sidtype", pc.Log);
    }

    /// <summary>A failed run closes the folders it opened to one person again. A file it cannot close then does not leave sharing off, and the run says that not all was put back.</summary>
    [Fact]
    public async Task SharingIsOnAgainAlsoWhenTheFoldersCannotAllBeClosedAgain()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        NameNobody(pc);
        (pc.BrokenProgram, pc.ClosingFoldersFails) = (FakePc.ExeBytes, true);
        ElevatedResult r = await RunAsync(pc, Other);
        Assert.Equal((false, false), (r.Done, r.Undone));
        Assert.Equal((Root, ServiceIdentity.Sid(Service), (string?)null), pc.FoldersProtected);
        Assert.Equal(("RUNNING", true), (pc.ServiceState, OldProgram.AsSpan().SequenceEqual(pc.ProgramInUse)));
    }

    /// <summary>Neither the service's rules nor the folder's say whose sharing it is.</summary>
    private static void NameNobody(FakePc pc)
    {
        pc.Sddl = FakePc.Original;
        pc.ProtectFolders(Root, ServiceIdentity.Sid(Service), null);
        pc.FoldersProtected = null;
    }

    /// <summary>What a removal leaves that Windows undid after it had deleted the service.</summary>
    private static async Task<FakePc> PutBackBareAsync()
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED", oldProgram: false);
        pc.Totals["state.json"] = MonthSoFar;
        pc.Limits[SnowflakeProxy.SpeedLimitName(Service)] = new SpeedLimit(Path.Join(Root, SnowflakeLayout.ExeName), 5_000_000);
        (pc.HasIdentity, pc.ServiceRecord, pc.Sddl) = (false, null, FakePc.Original);
        return pc;
    }

    /// <summary>With rules that name nobody, the folder still says whose sharing it is: another account's press, or the setup program, does not take it over.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task ThePersonTheFolderNamesIsKeptWhenTheServicesRulesNameNobody(bool bare, bool byTheInstaller)
    {
        FakePc pc = bare ? await PutBackBareAsync() : await WithEarlierSetUpAsync("STOPPED");
        pc.Sddl = FakePc.Original;   // not bare: a set-up cut short before it wrote them
        Assert.True((await RunAsync(pc, Other, byTheInstaller: byTheInstaller)).Done);
        Assert.Equal([FakePc.UserSid], ServiceSddl.PeopleGranted(pc.Sddl));
        Assert.Equal(FakePc.UserSid, pc.FolderReaderSid);
    }

    [Fact]
    public async Task APersonWithTwoRulesIsStillOnePerson()
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        string rule = $"(A;;{ServiceSddl.StartStopRights};;;{FakePc.UserSid})";
        int sacl = pc.Sddl.IndexOf("S:(", StringComparison.Ordinal);
        pc.Sddl = sacl < 0 ? pc.Sddl + rule : pc.Sddl.Insert(sacl, rule);
        Assert.Equal([FakePc.UserSid], ServiceSddl.PeopleNamed(pc.Sddl));
        Assert.True((await RunAsync(pc, Other)).Done);
        Assert.Equal(FakePc.UserSid, pc.FolderReaderSid);
    }

    [Fact]
    public async Task ABareServiceThatRunsAnotherProgramIsLeftAsItIs()
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        (pc.HasIdentity, pc.ImagePath) = (false, "another program");
        Assert.Equal(ElevatedWhy.NotThisProxy, (await RunAsync(pc)).Why);
        Assert.False(pc.HasIdentity);
    }

    [Fact]
    public async Task ARecordAnotherAppWritesMeanwhileIsNotWrittenOver()
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        (pc.HasIdentity, pc.ServiceRecord, pc.Sddl) = (false, null, FakePc.Original);
        string rules = pc.Sddl;
        pc.AfterProgramWrite = () => pc.ServiceRecord = "Chappaai";
        pc.Log.Clear();
        Assert.False((await RunAsync(pc, byTheInstaller: true)).Done);
        Assert.DoesNotContain(pc.Log, l => l is "sc sdset" or "sc sidtype" or "record write");
        Assert.Equal(("Chappaai", false, rules), (pc.ServiceRecord, pc.HasIdentity, pc.Sddl));
    }

    [Theory]
    [InlineData("whole", false)]
    [InlineData("whole", true)]
    [InlineData("bare", false)]
    [InlineData("bare", true)]
    [InlineData("cut short", false)]
    [InlineData("damaged settings", false)]
    public async Task SharingAnotherAppsRecordClaimsIsLeftWhole(string found, bool byTheInstaller)
    {
        FakePc pc = found == "bare" ? await PutBackBareAsync() : await WithEarlierSetUpAsync("STOPPED");
        pc.ServiceRecord = "Chappaai";
        if (found == "cut short") { pc.Unfinished = true; }
        if (found == "damaged settings") { pc.Folder![SnowflakeLayout.ConfName] = [0]; }
        (bool identity, string rules) = (pc.HasIdentity, pc.Sddl);
        pc.Log.Clear();
        Assert.Equal(ElevatedWhy.NotThisProxy, (await RunAsync(pc, byTheInstaller: byTheInstaller)).Why);
        Assert.Equal(("STOPPED", "Chappaai", identity, rules), (pc.ServiceState, pc.ServiceRecord, pc.HasIdentity, pc.Sddl));
        Assert.DoesNotContain(pc.Log, l => l is "sc delete" or "sc config" or "sc sidtype" or "sc sdset" or "record write");
    }

    [Theory]
    [InlineData("a set-up with no service")]
    [InlineData("a set-up cut short")]
    [InlineData("damaged settings")]
    public async Task AMarkerHeldAfterThePlanIsWorthAnotherTry(string found)
    {
        FakePc pc = await WithDamagedSettingsAsync(text => found == "damaged settings" ? null : text);
        pc.Unfinished = found == "a set-up cut short";
        if (found == "a set-up with no service") { (pc.ServiceState, pc.ServiceRecord) = (null, null); }
        IReadOnlyList<ElevatedStep> planned = Install(pc).Plan(Args());
        pc.HeldFile = "marker";
        Assert.Equal(ElevatedWhy.FileInUse, (await Assert.ThrowsAsync<ElevatedRefusal>(() => planned[0].Do(CancellationToken.None))).Why);
        Assert.NotNull(pc.Folder);
    }

    /// <summary>Sharing set up with a 50 GB limit from day 7, whose settings file is then changed by <paramref name="damage"/> (null: deleted).</summary>
    private static async Task<FakePc> WithDamagedSettingsAsync(Func<string, string?> damage, string state = "STOPPED")
    {
        FakePc pc = await WithEarlierSetUpAsync(state);
        pc.Totals["state.json"] = MonthSoFar;
        string text = Encoding.ASCII.GetString(pc.Folder![SnowflakeLayout.ConfName]);
        if (damage(text) is { } left) { pc.Folder[SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(left); }
        else { pc.Folder.Remove(SnowflakeLayout.ConfName); }
        return pc;
    }

    [Fact]
    public async Task DamagedSettingsKeepWhatCanBeReadAndTheTotals()
    {
        FakePc pc = await WithDamagedSettingsAsync(text => text.Replace("Capacity=25", "Capacity=2\u00015", StringComparison.Ordinal));
        List<string> said = [];
        Assert.True((await RunAsync(pc, said: said)).Done);
        SnowflakeSettings s = pc.Settings();
        Assert.Equal((SnowflakeSetup.StartingSettings.Capacity, 50, 7, false, false), (s.Capacity, s.CapGB, s.CapDay, s.PauseOnBattery, s.PauseOnMetered));
        Assert.Equal(MonthSoFar, pc.Totals["state.json"]);
        Assert.Null(pc.StopContent);                                    // the limit is known: Start sharing goes on to start it
        Assert.Contains(SnowflakeInstall.RepairStep, said);
        Assert.DoesNotContain(SnowflakeInstall.ResetStep, said);
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.DoesNotContain("folder remove", pc.Log);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
    }

    [Theory]
    [InlineData(null)]                 // no file
    [InlineData("")]                   // cut to nothing
    [InlineData("not settings")]
    [InlineData("limit")]              // everything but the limit
    [InlineData("cut")]                // cut short at the limit
    public async Task ALimitThatCannotBeReadBackLeavesSharingStoppedAndSaysSo(string? left)
    {
        FakePc pc = await WithDamagedSettingsAsync(text => left switch
        {
            "limit" => text.Replace("CapGB=50", "CapGB=", StringComparison.Ordinal),
            "cut" => text[..(text.IndexOf("CapGB=50", StringComparison.Ordinal) + 4)],
            _ => left,
        });
        List<string> said = [];
        Assert.True((await RunAsync(pc, said: said)).Done);
        Assert.Equal(ProxyStop.SettingsReset, pc.StopContent);
        Assert.Equal(0, pc.Settings().CapGB);
        Assert.Contains(SnowflakeInstall.ResetStep, said);
        int renamed = pc.Log.IndexOf($"program rename {SnowflakeLayout.NewExeName} {SnowflakeLayout.ExeName}");
        Assert.True(pc.Log.IndexOf("stop hold") < renamed && renamed < pc.Log.IndexOf("conf restore"));   // a run cut short in between has no settings to share with
        Assert.Equal(MonthSoFar, pc.Totals["state.json"]);
        Assert.NotEqual("RUNNING", pc.ServiceState);
        Assert.DoesNotContain("sc delete", pc.Log);
    }

    /// <summary>
    /// The settings written again stay when a later step fails, so the person is never told that the changes were undone. Sharing that was on goes on again,
    /// unless its limit was lost: the stop then keeps it from sharing, and the program from before, which does not heed it, is gone.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task AStepThatFailsAfterTheSettingsWereRepairedNeverSaysTheChangesWereUndone(bool limitKnown, bool oldProgram)
    {
        FakePc pc = await WithDamagedSettingsAsync(text => limitKnown ? text.Replace("Capacity=25", "Capacity=2\u00015", StringComparison.Ordinal) : "not settings", "RUNNING");
        if (!oldProgram) { pc.Folder![SnowflakeLayout.ExeName] = FakePc.ExeBytes; }
        pc.StartType = "disabled";
        pc.FailsAfterStartingWithWindows = true;   // the step after the repair
        pc.Log.Clear();
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.False(r.Undone);
        Assert.Equal(ElevatedRunner.CouldNotFinish, r.Reason);
        Assert.Equal(limitKnown ? 50 : 0, pc.Settings().CapGB);
        Assert.Equal(limitKnown ? null : ProxyStop.SettingsReset, pc.StopContent);
        Assert.Equal(limitKnown ? "RUNNING" : "PAUSED", pc.ServiceState);
        Assert.Equal(limitKnown && oldProgram ? OldProgram : FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal("disabled", pc.StartType);
    }

    /// <summary>
    /// The program before 0.9.2 shares whatever the stop says. However short a repair that lost the limit is cut, it is never left beside settings it can start on.
    /// </summary>
    [Theory]
    [InlineData("RUNNING")]
    [InlineData("STOPPED")]
    public async Task ARepairCutShortNeverLeavesTheEarlierProgramWithSettingsItCanShareOn(string state)
    {
        for (int cut = 1; cut <= 3; cut++)
        {
            FakePc pc = await WithDamagedSettingsAsync(_ => "not settings", state);
            (pc.FailProgramWrite, pc.FailProgramRenameNumber, pc.ConfRestoreFails) = (cut == 1, cut == 2 ? pc.ProgramRenames + 1 : 0, cut == 3);
            Assert.False((await RunAsync(pc)).Done);
            Assert.NotEqual("RUNNING", pc.ServiceState);
            Assert.Equal("not settings", Encoding.ASCII.GetString(pc.Folder![SnowflakeLayout.ConfName]));
            Assert.Equal(ProxyStop.SettingsReset, pc.StopContent);
            (pc.FailProgramWrite, pc.FailProgramRenameNumber, pc.ConfRestoreFails) = (false, 0, false);
            Assert.True((await RunAsync(pc)).Done);          // the next run finishes it
            Assert.Equal((FakePc.ExeBytes, 0), (pc.ProgramInUse, pc.Settings().CapGB));
            Assert.Equal(ProxyStop.SettingsReset, pc.StopContent);
            Assert.NotEqual("RUNNING", pc.ServiceState);
        }
    }

    [Fact]
    public async Task WhereTheLimitIsLostAProgramThatIsNotAsBuiltRefusesBeforeAnythingIsChanged()
    {
        FakePc pc = await WithDamagedSettingsAsync(_ => "not settings", "RUNNING");
        pc.ExeUnreadable = true;
        Assert.Equal(ElevatedWhy.ProgramNotAsBuilt, (await RunAsync(pc)).Why);
        Assert.Equal(("RUNNING", OldProgram), (pc.ServiceState, pc.ProgramInUse));
        Assert.Null(pc.StopContent);
    }

    [Fact]
    public async Task ARunningServiceThatIsSwitchedOffIsUpAgainWhenItsSettingsCannotBeWritten()
    {
        FakePc pc = await WithDamagedSettingsAsync(text => text.Replace("Capacity=25", "Capacity=2\u00015", StringComparison.Ordinal), "RUNNING");
        pc.StartType = "disabled";
        pc.ConfRestoreFails = true;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Equal("disabled", pc.StartType);
    }

    [Fact]
    public async Task DamagedTotalsWithSoundSettingsNeedNothingPutRight()
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        byte[] damaged = Encoding.ASCII.GetBytes("{\"month\":");
        pc.Totals["state.json"] = damaged;                               // the sharing program itself finds the damage: with a data limit it then waits for the person
        byte[] settings = pc.Folder![SnowflakeLayout.ConfName];
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(settings, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.Equal(damaged, pc.Totals["state.json"]);
        Assert.Null(pc.StopContent);
        Assert.DoesNotContain("conf restore", pc.Log);
    }

    [Fact]
    public async Task DamagedSettingsAndDamagedTotalsTogetherStillWaitForThePerson()
    {
        FakePc pc = await WithDamagedSettingsAsync(_ => "\0\0\0\0");
        pc.Totals["state.json"] = [0, 0, 0];
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(ProxyStop.SettingsReset, pc.StopContent);
        Assert.Equal([0, 0, 0], pc.Totals["state.json"]);
        Assert.Equal(SnowflakeSetup.StartingSettings.Capacity, pc.Settings().Capacity);
    }

    [Fact]
    public async Task ThePersonsOwnStopBecomesTheOneThatSaysTheSettingsWereReset()
    {
        FakePc pc = await WithDamagedSettingsAsync(_ => null, "PAUSED");
        pc.StopContent = ProxyStop.NoTime;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(ProxyStop.SettingsReset, pc.StopContent);
        Assert.NotEqual("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task TheSetupProgramLeavesDamagedSettingsAlone()
    {
        FakePc pc = await WithDamagedSettingsAsync(_ => "not settings");
        ElevatedResult refused = await RunAsync(pc, byTheInstaller: true);
        Assert.False(refused.Done);
        Assert.Equal(ElevatedWhy.SettingsNotUsable, refused.Why);
        Assert.DoesNotContain("conf restore", pc.Log);
    }

    [Fact]
    public async Task SettingsThatChangedAfterThePlanAreNotWrittenOver()
    {
        FakePc pc = await WithDamagedSettingsAsync(_ => "not settings");
        SnowflakeInstall op = Install(pc);
        IReadOnlyList<ElevatedStep> steps = op.Plan(Args());
        byte[] put = Encoding.ASCII.GetBytes("someone put this back");
        pc.Folder![SnowflakeLayout.ConfName] = put;
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => steps[0].Do(CancellationToken.None));
        Assert.Equal(put, pc.Folder[SnowflakeLayout.ConfName]);
    }

    // ---- made again: what is kept

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithTheServiceGoneTheTotalsAreCarriedOverAndALostLimitIsSaid(bool damaged)
    {
        FakePc pc = await WithDamagedSettingsAsync(text => damaged ? "not settings" : text);
        pc.ServiceState = null;
        pc.ServiceRecord = null;
        pc.Sddl = FakePc.Original;
        List<string> said = [];
        Assert.True((await RunAsync(pc, said: said)).Done);
        Assert.Equal(MonthSoFar, pc.Totals["state.json"]);
        Assert.True(pc.Log.IndexOf("folder create") < pc.Log.IndexOf("totals put"));
        Assert.True(pc.Log.IndexOf("totals put") < pc.Log.IndexOf("sc start"));
        Assert.Equal(damaged ? 0 : 50, pc.Settings().CapGB);
        Assert.Equal(damaged ? ProxyStop.SettingsReset : ProxyStop.NoTime, pc.StopContent);
        Assert.Equal(damaged, said.Contains(SnowflakeInstall.ResetStep));
    }

    [Theory]
    [InlineData("delayed-auto", true, true)]    // it had been started, so it had settings
    [InlineData("delayed-auto", false, true)]
    [InlineData("demand", true, true)]          // the person switched it off
    [InlineData("demand", false, false)]        // a making cut short before Windows was told to start it, or whom to let in
    public async Task WithItsFolderGoneSharingSaysTheSettingsWereResetOnlyWhereItHadSome(string startType, bool named, bool said)
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        if (!named) { pc.Sddl = FakePc.Original; }
        (pc.StartType, pc.FolderRoot, pc.Folder) = (startType, null, null);
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(said ? ProxyStop.SettingsReset : ProxyStop.NoTime, pc.StopContent);
    }

    /// <summary>What a removal leaves when another program holds a file of the data folder: the folder and its marker, with everything that could share gone.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFolderARemovalCouldNotDeleteIsSetUpAsForTheFirstTime(bool byTheInstaller)
    {
        FakePc pc = await AfterARemovalAsync();
        List<string> said = [];
        Assert.True((await RunAsync(pc, byTheInstaller: byTheInstaller, said: said)).Done);
        Assert.Equal(ProxyStop.NoTime, pc.StopContent);
        Assert.DoesNotContain(SnowflakeInstall.ResetStep, said);
        Assert.Equal(SnowflakeSetup.StartingSettings.CapGB, pc.Settings().CapGB);
        Assert.False(pc.Totals.ContainsKey("state.json"));   // the person removed them
        Assert.Null(pc.SavedBeside);
    }

    /// <summary>Sharing was removed, so nobody is the person who was there before: the numbers and settings are for whoever sets it up now.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AfterARemovalWhoeverSetsSharingUpSeesItsNumbers(bool byTheInstaller)
    {
        FakePc pc = await AfterARemovalAsync();
        Assert.Equal(FakePc.UserSid, pc.FolderReaderSid);   // the folder still names the person who removed it
        Assert.True((await RunAsync(pc, Other, byTheInstaller: byTheInstaller)).Done);
        Assert.Equal(Other, pc.FolderReaderSid);
        Assert.DoesNotContain(FakePc.UserSid, pc.Sddl, StringComparison.Ordinal);
    }

    /// <summary>A stop that waits for the settings to be saved is of sharing nobody removed: the person stays.</summary>
    [Fact]
    public async Task WithAResetWaitingInTheFolderThePersonAlreadyThereStaysTheReader()
    {
        FakePc pc = await AfterARemovalAsync();
        pc.StopContent = ProxyStop.SettingsReset;
        Assert.True((await RunAsync(pc, Other)).Done);
        Assert.Equal(ProxyStop.SettingsReset, pc.StopContent);
        OnlyTheFirstPersonSees(pc);
    }

    /// <summary>The real removal and then the real set-up: a person who removed sharing with a file held is not told that settings were reset.</summary>
    [Fact]
    public async Task SetUpAfterARemovalThatMetAHeldFileIsAFirstOne()
    {
        FakePc pc = await WithDamagedSettingsAsync(text => text);
        pc.TotalsFileHeld = true;
        SnowflakeRemove remove = new(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, pc, records: pc, saved: pc);
        ElevatedResult r = await ElevatedRunner.RunAsync(remove, new ElevatedRequest(SnowflakeRemove.OperationName, FakePc.NoArguments, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.Equal(ElevatedRunner.CouldNotFinish, r.Reason);
        Assert.Equal([SnowflakeLayout.MarkerName], pc.Folder!.Keys);   // the settings and the program are gone, and the marker says whose the rest is
        Assert.Null(pc.ServiceState);

        pc.TotalsFileHeld = false;
        List<string> said = [];
        Assert.True((await RunAsync(pc, said: said)).Done);
        Assert.Equal(ProxyStop.NoTime, pc.StopContent);
        Assert.DoesNotContain(SnowflakeInstall.ResetStep, said);
        Assert.Equal(SnowflakeSetup.StartingSettings.CapGB, pc.Settings().CapGB);
    }

    /// <summary>A removal takes the program first. With it still there the settings went some other way, and so may a data limit have.</summary>
    [Theory]
    [InlineData(SnowflakeLayout.ExeName)]
    [InlineData(SnowflakeLayout.OldExeName)]
    [InlineData(SnowflakeLayout.NewExeName)]
    public async Task WithTheProgramStillThereAMissingSettingsFileMeansALostLimit(string name)
    {
        FakePc pc = await AfterARemovalAsync();
        pc.Folder![name] = FakePc.ExeBytes;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(ProxyStop.SettingsReset, pc.StopContent);
    }

    private static async Task<FakePc> AfterARemovalAsync()
    {
        FakePc pc = await WithDamagedSettingsAsync(text => text);
        (pc.ServiceState, pc.ServiceRecord, pc.Sddl) = (null, null, FakePc.Original);
        foreach (string file in pc.Folder!.Keys.Where(k => k != SnowflakeLayout.MarkerName).ToList()) { _ = pc.Folder.Remove(file); }
        Assert.NotEmpty(pc.Totals);
        return pc;
    }

    // ---- made again: what can refuse does so before anything is cleared

    [Theory]
    [InlineData("cut short", ElevatedWhy.OtherProxy, false)]
    [InlineData("cut short", ElevatedWhy.OtherProxy, true)]
    [InlineData("cut short", ElevatedWhy.NameInUse, false)]
    [InlineData("cut short", ElevatedWhy.CouldNotCheckPc, false)]
    [InlineData("cut short", ElevatedWhy.ProgramNotAsBuilt, false)]
    [InlineData("folder gone", ElevatedWhy.OtherProxy, false)]
    [InlineData("folder gone", ElevatedWhy.OtherProxy, true)]
    [InlineData("folder gone", ElevatedWhy.ProgramNotAsBuilt, false)]
    public async Task ARefusalLeavesWhatWasThereAndSaysWhy(string found, ElevatedWhy why, bool byTheInstaller)
    {
        FakePc pc = await WithDamagedSettingsAsync(text => text);
        if (found == "cut short") { pc.Unfinished = true; }
        else { (pc.FolderRoot, pc.Folder) = (null, null); }
        if (why == ElevatedWhy.OtherProxy) { pc.OtherProxies.Add("SomeoneElsesSnowflake"); }
        if (why == ElevatedWhy.NameInUse) { pc.Source = EventSourceKind.Other; }
        if (why == ElevatedWhy.CouldNotCheckPc) { pc.InventoryThrows = new UnauthorizedAccessException(); }
        if (why == ElevatedWhy.ProgramNotAsBuilt) { pc.ExeUnreadable = true; }
        Dictionary<string, byte[]>? before = pc.Folder is null ? null : new(pc.Folder);
        (string? record, string rules, string? type) = (pc.ServiceRecord, pc.Sddl, pc.StartType);
        pc.Log.Clear();
        ElevatedResult r = await RunAsync(pc, byTheInstaller: byTheInstaller);
        Assert.Equal((false, why, true), (r.Done, r.Why, r.Undone));   // with the reason, whose sentence says nothing was changed
        Assert.Equal(("STOPPED", record, rules, type), (pc.ServiceState, pc.ServiceRecord, pc.Sddl, pc.StartType));
        Assert.Equal(before, pc.Folder);
        Assert.Null(pc.SavedBeside);
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.DoesNotContain("folder remove", pc.Log);
    }

    [Theory]
    [InlineData("cut short")]
    [InlineData("folder gone")]
    public async Task AFailureOnceTheOldServiceIsGoneNeverSaysTheChangesWereUndone(string found)
    {
        FakePc pc = await WithDamagedSettingsAsync(text => text);
        if (found == "cut short") { pc.Unfinished = true; }
        else { (pc.FolderRoot, pc.Folder) = (null, null); }
        pc.ThrowOnCreateFolder = true;
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal((false, ElevatedRunner.CouldNotFinish, false), (r.Done, r.Reason, r.Undone));
        Assert.Null(pc.ServiceState);
        pc.ThrowOnCreateFolder = false;
        Assert.True((await RunAsync(pc)).Done);   // the same button finishes it
        Assert.Equal("PAUSED", pc.ServiceState);
        if (found == "cut short") { Assert.Equal(50, pc.Settings().CapGB); Assert.Equal(MonthSoFar, pc.Totals["state.json"]); }
    }

    // ---- made again: a run that fails or is cut short loses nothing

    /// <summary>Sharing with a 50 GB limit, a speed limit and totals, whose service is gone, so that it is made again.</summary>
    private static async Task<FakePc> ToBeMadeAgainAsync()
    {
        FakePc pc = await WithDamagedSettingsAsync(text => text);
        pc.Limits[SnowflakeProxy.SpeedLimitName(Service)] = new SpeedLimit(Path.Join(Root, SnowflakeLayout.ExeName), 5_000_000);
        (pc.ServiceState, pc.ServiceRecord, pc.Sddl) = (null, null, FakePc.Original);
        pc.Log.Clear();
        return pc;
    }

    private static void HasEverything(FakePc pc, int inSettings = 5, bool inWindows = false)
    {
        Assert.Equal(50, pc.Settings().CapGB);
        Assert.Equal(MonthSoFar, pc.Totals["state.json"]);
        Assert.Equal(inSettings, pc.Settings().RateMbit);
        Assert.Equal(inWindows ? 5_000_000 : null, pc.Limits.GetValueOrDefault(SnowflakeProxy.SpeedLimitName(Service))?.BitsPerSecond);   // gone once the program reports the number
        Assert.Null(pc.SavedBeside);
    }

    [Theory]
    [InlineData("folder")]
    [InlineData("totals")]
    [InlineData("start")]
    [InlineData("forget")]
    [InlineData("rules")]
    public async Task ARunThatFailsAfterTheFolderWasClearedLosesNothing(string fails)
    {
        FakePc pc = await ToBeMadeAgainAsync();
        (pc.ThrowOnCreateFolder, pc.FailTotalsPut, pc.FailForget, pc.SdSetNotKept) = (fails == "folder", fails == "totals", fails == "forget", fails == "rules");
        pc.FailCommand = fails == "start" ? "config" : null;
        Assert.Equal(ElevatedRunner.CouldNotFinish, (await RunAsync(pc)).Reason);   // the old folder is gone: not "the changes were undone"
        Assert.Null(pc.FolderRoot);
        Assert.NotNull(pc.SavedBeside);
        (pc.ThrowOnCreateFolder, pc.FailTotalsPut, pc.FailForget, pc.SdSetNotKept, pc.FailCommand) = (false, false, false, false, null);
        Assert.True((await RunAsync(pc)).Done);
        HasEverything(pc);
    }

    /// <summary>Two failures in one run: the rules are not kept, and what was kept cannot be written again. The folder is then all that has the limit.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARunThatCannotWriteItAgainLeavesTheFolder(bool limitLost)
    {
        FakePc pc = await ToBeMadeAgainAsync();
        if (limitLost) { pc.StopContent = ProxyStop.SettingsReset; }
        (pc.SdSetNotKept, pc.FailSaveOnceForgotten) = (true, true);
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.False(r.Undone);
        Assert.Null(pc.SavedBeside);
        Assert.Null(pc.ServiceState);   // nothing is left that could start
        Assert.Equal(50, pc.Settings().CapGB);
        (pc.SdSetNotKept, pc.FailSaveOnceForgotten) = (false, false);
        Assert.True((await RunAsync(pc)).Done);
        HasEverything(pc);
        Assert.Equal(limitLost, ProxyStop.IsSettingsReset(pc.StopContent));
    }

    [Theory]
    [InlineData("settings", false)]
    [InlineData("totals", false)]
    [InlineData("kept", false)]
    [InlineData("stop", false)]
    [InlineData("stop", true)]
    [InlineData("marker", false)]
    [InlineData("marker", true)]
    [InlineData("settings", true)]
    [InlineData("totals", true)]
    [InlineData("kept", true)]
    public async Task AFileAnotherProgramHoldsIsNotTakenForOneThatIsGone(string held, bool serviceThere)
    {
        FakePc pc = await ToBeMadeAgainAsync();
        if (serviceThere) { (pc.ServiceState, pc.ServiceRecord, pc.Unfinished) = ("STOPPED", RegistryServiceRecords.RecordValue, true); }
        Dictionary<string, byte[]> before = new(pc.Folder!);
        pc.HeldFile = held;
        ElevatedResult r = await RunAsync(pc);
        // "Wait a minute, then try again.", or, where a program of the service may be what holds it, everything undone and the same button
        Assert.Equal((false, serviceThere ? ElevatedWhy.None : ElevatedWhy.FileInUse, true), (r.Done, r.Why, r.Undone));
        IReadOnlyList<ElevatedStep> planned = Install(pc).Plan(new Dictionary<string, JsonElement>());
        pc.HeldFile = null;   // let go between the plan and its steps: a plan made without it still clears nothing
        Assert.Equal(ElevatedWhy.FileInUse, (await Assert.ThrowsAsync<ElevatedRefusal>(() => planned[0].Do(CancellationToken.None))).Why);
        Assert.Equal(serviceThere ? 2 : 1, planned.Count);
        Assert.DoesNotContain("folder remove", pc.Log);
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.Equal(before, pc.Folder);
        Assert.Equal(MonthSoFar, pc.Totals["state.json"]);
        pc.HeldFile = null;
        Assert.True((await RunAsync(pc)).Done);
        HasEverything(pc);
    }

    [Fact]
    public async Task ASpeedLimitWindowsDoesNotTellIsLeftInPlace()
    {
        FakePc pc = await ToBeMadeAgainAsync();
        pc.FindLimitFault = new System.Management.ManagementException();
        IReadOnlyList<ElevatedStep> steps = Install(pc).Plan(new Dictionary<string, JsonElement>());
        pc.FindLimitFault = null;   // Windows answers again before the folder is made: a limit taken for none would be cleared there
        foreach (ElevatedStep step in steps) { await step.Do(CancellationToken.None); }
        HasEverything(pc, inSettings: 0, inWindows: true);
    }

    [Fact]
    public async Task NothingIsClearedBeforeWhatIsKeptIsSaved()
    {
        FakePc pc = await ToBeMadeAgainAsync();
        pc.FailSave = true;
        Assert.False((await RunAsync(pc)).Done);
        Assert.DoesNotContain("folder remove", pc.Log);
        Assert.Equal(MonthSoFar, pc.Totals["state.json"]);
        pc.FailSave = false;
        pc.Log.Clear();
        Assert.True((await RunAsync(pc)).Done);
        Assert.True(pc.Log.IndexOf("kept save") < pc.Log.IndexOf("folder remove"));
        Assert.True(pc.Log.IndexOf("sc start") < pc.Log.IndexOf("kept forget"));
        Assert.True(pc.Log.IndexOf("kept forget") < pc.Log.IndexOf("sc sdset"));   // before anyone else can start it
        HasEverything(pc);
    }

    /// <summary>
    /// Set-up clears a folder of ours the way a removal does, so its settings go though another file in it is held. They are saved beside it before each such time,
    /// and the run after it has everything.
    /// </summary>
    [Theory]
    [InlineData(false)]   // the folder is cleared for the new one
    [InlineData(true)]    // the new one is taken away again, as a later step failed
    public async Task WhatIsKeptIsSavedBeforeAFolderWithAHeldFileIsCleared(bool inTheUndo)
    {
        FakePc pc = await ToBeMadeAgainAsync();
        if (inTheUndo)
        {
            pc.FailCommand = "sdset";   // among the last steps: the folder is made and what was saved is put back
            SnowflakeInstall install = Install(pc);
            bool made = false;
            ElevatedResult failed = await ElevatedRunner.RunAsync(install, new ElevatedRequest(install.Name, Args(), Guid.NewGuid().ToString("D")), p =>
            {
                made |= p.Say == SnowflakeSetup.StoppedStep;
                pc.TotalsFileHeld = made;
                return Task.CompletedTask;
            }, CancellationToken.None);
            Assert.False(failed.Done);
            Assert.Equal(2, pc.SavedAtEachRemoval.Count);
        }
        else
        {
            pc.TotalsFileHeld = true;
            Assert.False((await RunAsync(pc)).Done);
        }
        Assert.NotEmpty(pc.SavedAtEachRemoval);
        Assert.DoesNotContain(false, pc.SavedAtEachRemoval);
        Assert.False(pc.Folder!.ContainsKey(SnowflakeLayout.ConfName));
        (pc.TotalsFileHeld, pc.FailCommand) = (false, null);
        Assert.True((await RunAsync(pc)).Done);
        HasEverything(pc);
    }

    [Fact]
    public async Task ARunCutShortWithTheServiceMadeIsFinishedFromWhatWasSaved()
    {
        FakePc pc = await ToBeMadeAgainAsync();
        SnowflakeInstall cut = Install(pc);
        foreach (ElevatedStep step in cut.Plan(Args()))
        {
            await step.Do(CancellationToken.None);
            if (step.Say == SnowflakeSetup.StoppedStep) { break; }   // power goes here: no undo runs
        }
        pc.Totals.Clear();   // and before the totals were on the disk
        Assert.NotNull(pc.ServiceState);
        Assert.NotNull(pc.SavedBeside);
        Assert.True((await RunAsync(pc)).Done);
        HasEverything(pc);
    }

    [Fact]
    public async Task ALostLimitIsStillSaidAfterARunThatFailed()
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        (pc.FolderRoot, pc.Folder, pc.StartType, pc.ThrowOnCreateFolder) = (null, null, "delayed-auto", true);
        Assert.False((await RunAsync(pc)).Done);
        pc.ThrowOnCreateFolder = false;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(ProxyStop.SettingsReset, pc.StopContent);
        Assert.Null(pc.SavedBeside);
    }

    /// <summary>Any account can make an empty folder where ours was: it does not hide that the settings are gone.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnEmptyFolderAnotherAccountMadeDoesNotHideALostLimit(bool byTheInstaller)
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        (pc.Folder, pc.FolderUnsafe, pc.LeftEmpty, pc.StartType) = ([], "others can change it", true, "delayed-auto");
        Assert.True((await RunAsync(pc, byTheInstaller: byTheInstaller)).Done);
        Assert.Equal(ProxyStop.SettingsReset, pc.StopContent);
    }

    /// <summary>The service is then all that says there was a data limit: it stays until that is written down.</summary>
    [Fact]
    public async Task AServiceWithNoFolderStaysUntilWhatWasLostIsSaved()
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        (pc.FolderRoot, pc.Folder, pc.StartType, pc.FailSave) = (null, null, "delayed-auto", true);
        pc.Log.Clear();
        Assert.False((await RunAsync(pc)).Done);
        Assert.NotNull(pc.ServiceState);
        Assert.DoesNotContain("sc delete", pc.Log);
        pc.FailSave = false;
        Assert.True((await RunAsync(pc)).Done);
        Assert.True(pc.Log.LastIndexOf("kept save") < pc.Log.IndexOf("sc delete"));
        Assert.Equal(ProxyStop.SettingsReset, pc.StopContent);
    }

    [Fact]
    public async Task RemovingPuddleJumperAfterARunThatFailedTakesWhatWasSaved()
    {
        FakePc pc = await ToBeMadeAgainAsync();
        pc.ThrowOnCreateFolder = true;
        Assert.False((await RunAsync(pc)).Done);
        SnowflakeRemove remove = new(pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, pc, records: pc, saved: pc);
        Assert.True((await ElevatedRunner.RunAsync(remove, new ElevatedRequest(SnowflakeRemove.OperationName, FakePc.NoArguments, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None)).Done);
        Assert.Null(pc.SavedBeside);
        Assert.True(pc.Log.IndexOf("kept forget") < pc.Log.LastIndexOf("parent remove"));   // the folder above goes only when it is empty
    }

    // ---- made again: the person who sees the numbers and settings stays the same

    private static async Task<FakePc> BrokenAsync(string how)
    {
        if (how == "service gone") { return await ToBeMadeAgainAsync(); }
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        if (how == "folder gone") { (pc.FolderRoot, pc.Folder) = (null, null); }
        else { pc.Unfinished = true; }
        if (how == "cut short before the rules") { pc.Sddl = FakePc.Original; }   // the folder is made first: only it names the person yet
        return pc;
    }

    private static void OnlyTheFirstPersonSees(FakePc pc)
    {
        Assert.Equal(FakePc.UserSid, pc.FolderReaderSid);
        Assert.Equal([FakePc.UserSid], ServiceSddl.PeopleGranted(pc.Sddl));
        Assert.DoesNotContain(Other, pc.Sddl, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("service gone", false, false)]
    [InlineData("service gone", true, false)]
    [InlineData("service gone", false, true)]
    [InlineData("cut short", false, false)]
    [InlineData("cut short", true, false)]
    [InlineData("cut short", false, true)]
    [InlineData("cut short before the rules", false, false)]
    [InlineData("folder gone", false, false)]
    [InlineData("folder gone", true, false)]
    [InlineData("folder gone", false, true)]
    public async Task WhoeverMakesSharingAgainThePersonAlreadyThereStaysTheReader(string how, bool byTheInstaller, bool protection)
    {
        FakePc pc = await BrokenAsync(how);
        Assert.True((await RunAsync(pc, Other, protection, byTheInstaller)).Done);
        OnlyTheFirstPersonSees(pc);
        Assert.Null(pc.SavedBeside);
    }

    [Theory]
    [InlineData("service gone")]
    [InlineData("cut short")]
    [InlineData("folder gone")]
    public async Task ThePersonIsStillKnownAfterARunThatFailed(string how)
    {
        FakePc pc = await BrokenAsync(how);
        pc.ThrowOnCreateFolder = true;
        Assert.False((await RunAsync(pc, Other)).Done);
        Assert.Equal((null, null), (pc.ServiceState, pc.FolderRoot));   // nothing on the PC names the person any more
        pc.ThrowOnCreateFolder = false;
        Assert.True((await RunAsync(pc, Other)).Done);
        OnlyTheFirstPersonSees(pc);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithNobodyOrSeveralNamedTheAccountGivenIsTheReaderOfSharingMadeAgain(bool several)
    {
        FakePc pc = await BrokenAsync("folder gone");
        pc.Sddl = several ? ServiceSddl.WithUser(pc.Sddl, "S-1-5-21-1000000000-2000000000-3000000000-1003", grant: true, ServiceSddl.StartStopPauseRights) : FakePc.Original;
        Assert.True((await RunAsync(pc, Other)).Done);
        Assert.Equal(Other, pc.FolderReaderSid);
        Assert.Contains(Other, ServiceSddl.PeopleGranted(pc.Sddl));
    }

    [Theory]
    [InlineData("cut short")]
    [InlineData("folder gone")]
    public async Task NothingIsClearedWhenTheRulesThatNameThePersonCannotBeRead(string how)
    {
        FakePc pc = await BrokenAsync(how);
        pc.FailCommand = "sdshow";
        pc.Log.Clear();
        ElevatedResult r = await RunAsync(pc, Other);
        Assert.False(r.Done);
        Assert.NotEqual(ElevatedRunner.CouldNotFinish, r.Reason);
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.DoesNotContain("folder remove", pc.Log);
    }

    [Fact]
    public async Task NothingIsClearedWhenTheFoldersRulesCannotBeRead()
    {
        FakePc pc = await BrokenAsync("cut short");
        pc.Sddl = FakePc.Original;   // the service names nobody, so the folder is asked
        pc.FolderRulesNotRead = true;
        pc.Log.Clear();
        ElevatedResult r = await RunAsync(pc, Other);
        Assert.False(r.Done);
        Assert.NotEqual(ElevatedRunner.CouldNotFinish, r.Reason);
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.DoesNotContain("folder remove", pc.Log);
    }

    [Fact]
    public async Task RulesThatAreNotAServicesNameNobody()
    {
        FakePc pc = await BrokenAsync("folder gone");
        pc.Sddl = "not rules";
        Assert.True((await RunAsync(pc, Other)).Done);
        Assert.Equal(Other, pc.FolderReaderSid);
    }

    [Fact]
    public async Task AFirstSetUpSavesNothing()
    {
        FakePc pc = new();
        Assert.True((await RunAsync(pc)).Done);
        Assert.DoesNotContain("kept save", pc.Log);
    }

    [Fact]
    public void WhatIsSavedReadsBackAndAnythingElseIsNotTaken()
    {
        KeptSharing kept = new(SnowflakeSetup.StartingSettings with { CapGB = 50 }, 5, LimitLost: false, new Dictionary<string, byte[]> { ["state.json"] = MonthSoFar });
        KeptSharing back = KeptSharing.From(kept.ToBytes())!;
        Assert.Equal((kept.Settings, 5, false), (back.Settings, back.RateMbit, back.LimitLost));
        Assert.Equal(MonthSoFar, back.Totals["state.json"]);
        KeptSharing lost = KeptSharing.From((kept with { LimitLost = true }).ToBytes())!;
        Assert.Equal((kept.Settings, true), (lost.Settings, lost.LimitLost));   // what else could be read is not lost with the limit
        Assert.Null(KeptSharing.From(null));
        foreach (byte[] damaged in new byte[][] { [], [0, 0, 0], Encoding.ASCII.GetBytes("null") }) { Assert.True(KeptSharing.From(damaged) is { Damaged: true, LimitLost: true }); }
        KeptSharing odd = KeptSharing.From(Encoding.ASCII.GetBytes("{\"Settings\":\"not settings\"}"))!;
        Assert.True(odd.LimitLost);
        Assert.Null(odd.Settings);
        Assert.Empty(KeptSharing.From(Encoding.ASCII.GetBytes("{\"Totals\":{\"state.json\":null}}"))!.Totals);
        Assert.Null(KeptSharing.From((kept with { RateMbit = null }).ToBytes())!.RateMbit);   // still not known, never "none"
        Assert.Null(back.Reader);
        Assert.Equal(FakePc.UserSid, KeptSharing.From((kept with { Reader = FakePc.UserSid }).ToBytes())!.Reader);
        foreach (string nobody in new[] { "BU", "S-1-5-32-545", "S-1-1-0", "", "someone" }) { Assert.Null(KeptSharing.From((kept with { Reader = nobody }).ToBytes())!.Reader); }
        Assert.True((KeptSharing.Nothing(limitLost: false) with { Reader = FakePc.UserSid }).IsWorthSaving);
    }

    // ---- Windows Firewall not running

    /// <summary>Whatever is found, a firewall that is not running is seen before anything is changed, so the refusal names it and holds however often it is pressed.</summary>
    [Theory]
    [InlineData("nothing", false)]
    [InlineData("nothing", true)]
    [InlineData("earlier program", false)]
    [InlineData("earlier program", true)]
    [InlineData("switched off", false)]
    [InlineData("damaged settings", false)]
    [InlineData("no folder", false)]
    [InlineData("no folder", true)]
    [InlineData("unfinished", false)]
    [InlineData("unfinished", true)]
    public async Task AFirewallThatIsNotRunningIsNamedBeforeAnythingIsChanged(string found, bool byTheInstaller)
    {
        FakePc pc = found == "nothing" ? new FakePc() : await WithEarlierSetUpAsync(found == "damaged settings" ? "RUNNING" : "STOPPED");
        switch (found)
        {
            case "switched off":
                pc.StartType = "disabled";
                pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(SnowflakeConf.Write(pc.Settings() with { Enabled = false }));
                break;
            case "damaged settings": pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes("not settings"); break;
            case "no folder": (pc.FolderRoot, pc.Folder, pc.StopContent) = (null, null, null); break;
            case "unfinished": pc.Unfinished = true; break;
            default: break;
        }
        pc.FirewallService = new ServiceStatus(1, 0);
        var before = (pc.ServiceState, pc.StartType, pc.FolderRoot, Stop: pc.StopContent, Files: pc.Folder?.ToDictionary(f => f.Key, f => f.Value));
        for (int press = 1; press <= 2; press++)
        {
            pc.Log.Clear();
            ElevatedResult r = await RunAsync(pc, byTheInstaller: byTheInstaller, blocks: new FakeHomeNetworkBlocks { NotAnswering = true });
            Assert.Equal((false, true, ElevatedWhy.FirewallServiceStopped), (r.Done, r.Undone, r.Why));
            Assert.Equal((before.ServiceState, before.StartType, before.FolderRoot, before.Stop), (pc.ServiceState, pc.StartType, pc.FolderRoot, pc.StopContent));
            Assert.Equal(before.Files, pc.Folder);
            Assert.DoesNotContain(pc.Log, l => l is "sc delete" or "sc create" or "sc stop" or "sc start" or "sc config" or "kept save" or "folder remove");
        }
    }

    // ---- switched off

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartSharingSwitchesItOnAndTheSetupProgramDoesNot(bool byTheInstaller)
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        pc.StartType = "disabled";
        pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(SnowflakeConf.Write(pc.Settings() with { Enabled = false }));
        Assert.True((await RunAsync(pc, byTheInstaller: byTheInstaller)).Done);
        Assert.Equal((byTheInstaller ? "disabled" : "delayed-auto", !byTheInstaller), (pc.StartType, pc.Settings().Enabled));
        Assert.Equal(50, pc.Settings().CapGB);
        Assert.DoesNotContain("sc start", pc.Log);
    }

    [Fact]
    public async Task SwitchingOnIsUndoneWhenALaterStepFails()
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        pc.StartType = "disabled";
        byte[] off = Encoding.ASCII.GetBytes(SnowflakeConf.Write(pc.Settings() with { Enabled = false }));
        pc.Folder![SnowflakeLayout.ConfName] = off;
        pc.SdSetNotKept = true;
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal("disabled", pc.StartType);
        Assert.Equal(off, pc.Folder[SnowflakeLayout.ConfName]);
    }

    /// <summary>A service somebody switched off is not left switched on because the settings could not be put back.</summary>
    [Fact]
    public async Task TheStartTypeIsPutBackEvenWhenTheSettingsCannotBe()
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        pc.StartType = "disabled";
        pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(SnowflakeConf.Write(pc.Settings() with { Enabled = false }));
        pc.SdSetNotKept = true;                                       // a later step fails
        int writes = 0;
        pc.ConfWriting = () => pc.ConfWriteFails = ++writes > 1;      // and the undo cannot write
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal((false, false), (r.Done, r.Undone));
        Assert.True(writes > 1);
        Assert.Equal("disabled", pc.StartType);
    }

    /// <summary>Other accounts tell by everyone's rule that a stop lasts, so an earlier program never comes back under it.</summary>
    [Theory]
    [InlineData("RUNNING", false)]
    [InlineData("PAUSED", false)]
    [InlineData("RUNNING", true)]
    [InlineData("PAUSED", true)]
    public async Task AnUndoneUpdatePutsTheEarlierProgramBackOnlyWithTheEarlierRules(string state, bool rulesStay)
    {
        FakePc pc = await WithEarlierSetUpAsync(state);
        pc.Sddl = ServiceSddl.WithEveryone(pc.Sddl, grant: false);   // as 0.9.1 left them
        (pc.RulesLockOnceSet, pc.FailCommand) = (rulesStay, rulesStay ? null : "sdset");
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal(rulesStay, SnowflakeServiceControl.KeepsStops(() => pc.Sddl));
        Assert.Equal(rulesStay ? FakePc.ExeBytes : OldProgram, pc.ProgramInUse);
        if (rulesStay && state == "PAUSED") { Assert.NotNull(pc.StopContent); }
    }

    [Fact]
    public async Task ASharingFolderOfOursBesideAServiceThatRunsAnotherProgramIsNotCleared()
    {
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        pc.Unfinished = true;
        pc.ImagePath = "another program";
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.NotNull(pc.Folder);
    }

    [Fact]
    public async Task ANewSetUpWhoseRulesCannotBeReadBackLeavesNothing()
    {
        FakePc pc = new() { SdSetNotKept = true };
        Assert.False((await RunAsync(pc)).Done);
        Assert.Null(pc.ServiceState);
        Assert.Null(pc.Folder);
        Assert.Equal(2, pc.Log.Count(l => l == "sc sdset"));   // the new rules, and Windows' own put back before the rest is taken away
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SharingThatIsNotRunningIsNeverStartedEvenWhenItsProgramWasMissing(bool byTheInstaller)
    {
        // what a swap cut short leaves: the service stopped, no program at its name, and no stop on file (an older program kept a pause in memory only)
        FakePc pc = await WithEarlierSetUpAsync("STOPPED");
        pc.Folder!.Remove(SnowflakeLayout.ExeName);
        pc.Folder[SnowflakeLayout.OldExeName] = OldProgram;
        Assert.True((await RunAsync(pc, byTheInstaller: byTheInstaller)).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);     // the program is back, the pinned one
        Assert.Equal("STOPPED", pc.ServiceState);
        Assert.DoesNotContain("sc start", pc.Log);
    }

    [Fact]
    public void TheSetupProgramsInventoryNamesOtherProxiesAndOpensNoFile()
    {
        Inventory pc = new();
        RegistryOnlyInventory only = new(pc);
        Assert.Equal(["another-proxy"], only.SnowflakeServices());
        Assert.Empty(only.TorServices());
        Assert.Empty(only.SnowflakePorts());
        Assert.False(pc.OpenedFiles);
    }

    /// <summary>A PC whose look at Tor's and other proxies' settings, which opens files, is noted.</summary>
    private sealed class Inventory : IPcInventory
    {
        public bool OpenedFiles { get; private set; }

        public IReadOnlyList<TorService> TorServices() { OpenedFiles = true; return []; }

        public IReadOnlyList<string> SnowflakeServices() => ["another-proxy"];

        public IReadOnlyList<int> SnowflakePorts() { OpenedFiles = true; return []; }
    }

    [Fact]
    public async Task WithNoPersonAndNoneGivenTheFoldersAreClosedToEveryAccount()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        NameNobody(pc);
        Assert.True((await RunAsync(pc, account: null)).Done);
        Assert.Equal((Root, ServiceIdentity.Sid(Service), (string?)null), pc.FoldersProtected);
        Assert.Empty(ServiceSddl.PeopleGranted(pc.Sddl));
    }

    [Fact]
    public async Task ThePinnedProgramIsNeitherStoppedNorStarted()
    {
        FakePc pc = await WithEarlierSetUpAsync("RUNNING", oldProgram: false);
        Assert.True((await RunAsync(pc)).Done);
        Assert.DoesNotContain("sc stop", pc.Log);
        Assert.DoesNotContain("sc start", pc.Log);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.NotNull(pc.FoldersProtected);   // the rules are set as this version sets them
    }

    [Fact]
    public async Task ASetUpFromBeforeTheRecordGetsItsRecord()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        pc.ServiceRecord = null;   // the marker's own line proves it
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(RegistryServiceRecords.RecordValue, pc.ServiceRecord);
    }

    [Theory]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\n", false)]                              // names the service, says no app: another app writes that too
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=Chappaai\r\n", false)]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper\r\napp=Chappaai\r\n", false)]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=Chappaai\r\n", true)]                 // the record never outvotes a marker that names another app
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\nAPP=Chappaai\r\n", true)]
    [InlineData("service=SgcSnowflake\r\nkind=snowflake\r\napp=PuddleJumper\r\napp=Chappaai\r\n", true)]
    public async Task SharingThatIsNotProvablyOursIsNotChanged(string marker, bool recorded)
    {
        FakePc pc = await WithEarlierSetUpAsync();
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(marker);
        if (!recorded) { pc.ServiceRecord = null; }
        string rules = pc.Sddl;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal(rules, pc.Sddl);
        Assert.Null(pc.FoldersProtected);
        Assert.DoesNotContain("sc stop", pc.Log);
        Assert.DoesNotContain("record write", pc.Log);
    }

    [Fact]
    public async Task AMarkerThatOnlyNamesTheServiceIsOursWhenTheServiceCarriesTheRecord()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        pc.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes("service=SgcSnowflake\r\nkind=snowflake\r\n");
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
    }

    [Fact]
    public async Task AFolderOthersCanChangeIsNotTouched()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        pc.FolderUnsafe = "others can write here";
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.FolderNotSafe, r.Why);
        Assert.Equal(OldProgram, pc.ProgramInUse);
    }

    [Fact]
    public async Task AFailedSwapPutsTheRulesAndTheProgramBack()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        pc.Sddl = ServiceSddl.WithEveryone(pc.Sddl, grant: false);
        string rules = pc.Sddl;
        pc.BrokenProgram = FakePc.ExeBytes;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal(rules, pc.Sddl);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    /// <summary>A record of ours left with no service is cleared and stays so.</summary>
    [Theory]
    [InlineData(EventSourceKind.Own, ElevatedRunner.PutBackButRepairs)]
    [InlineData(EventSourceKind.None, ElevatedRunner.PutBack)]
    public async Task AFirstSetUpThatFailsSaysWhetherItClearedARecordLeftBehind(EventSourceKind left, string said)
    {
        FakePc pc = new() { Source = left, Answer = "its status page does not answer" };
        Assert.Equal(said, (await RunAsync(pc)).Reason);
        Assert.Equal(EventSourceKind.None, pc.Source);
    }

    /// <summary>What was mended of a service Windows put back without its identity stays, also when the rest could not be.</summary>
    [Fact]
    public async Task AFailedRunThatBeganToMakeTheServiceWholeSaysThatRepairsStay()
    {
        FakePc pc = await PutBackBareAsync();
        pc.FailCommand = "failureflag";
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal((ElevatedRunner.PutBackButRepairs, false, false), (r.Reason, r.Undone, pc.HasIdentity));
    }

    [Fact]
    public async Task RulesChangedBetweenTheCheckAndTheChangeAreNotWrittenOver()
    {
        FakePc pc = await WithEarlierSetUpAsync();
        string changed = ServiceSddl.WithUser(pc.Sddl, Other, grant: true, ServiceSddl.StartStopPauseRights);
        pc.SddlAfterShows = (1, changed);   // an administrator changes them after the check has read them
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(changed, pc.Sddl);
        Assert.DoesNotContain("sc sdset", pc.Log);
        Assert.Equal(OldProgram, pc.ProgramInUse);
    }

    // ---- opening the settings where no account sees them

    private static Task<ElevatedResult> OpenSettingsAsync(FakePc pc, string? account = Other, bool protection = false, bool byTheInstaller = false, bool value = true)
    {
        Dictionary<string, JsonElement> args = Args(account);
        args[SnowflakeInstall.OpenSettingsArgument] = JsonSerializer.SerializeToElement(value);
        return ElevatedRunner.RunAsync(Install(pc, protection, byTheInstaller), new ElevatedRequest(SnowflakeInstall.OperationName, args, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
    }

    [Theory]
    [InlineData("RUNNING")]
    [InlineData("PAUSED")]
    [InlineData("STOPPED")]
    public async Task OpeningSettingsNamesTheAccountAndLeavesSharingAsItWas(string state)
    {
        FakePc pc = await WithEarlierSetUpAsync(state, oldProgram: false);
        NameNobody(pc);
        byte[] settings = [.. pc.Folder![SnowflakeLayout.ConfName]];
        Assert.True((await OpenSettingsAsync(pc)).Done);
        Assert.Equal([Other], ServiceSddl.PeopleGranted(pc.Sddl));
        Assert.Equal((Root, ServiceIdentity.Sid(Service), (string?)Other), pc.FoldersProtected);
        Assert.Equal(state, pc.ServiceState);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("sc start", StringComparison.Ordinal) || l.StartsWith("sc stop", StringComparison.Ordinal) || l.StartsWith("sc pause", StringComparison.Ordinal) || l.StartsWith("sc continue", StringComparison.Ordinal));
        Assert.Equal(settings, pc.Folder![SnowflakeLayout.ConfName]);
        Assert.True((await OpenSettingsAsync(pc)).Done);   // the same account again: nothing left to do
        Assert.Equal([Other], ServiceSddl.PeopleGranted(pc.Sddl));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OpeningSettingsNeverTakesAnotherAccountsPlace(bool two)
    {
        FakePc pc = await WithEarlierSetUpAsync(oldProgram: false);
        if (two) { pc.Sddl = ServiceSddl.WithUser(pc.Sddl, "S-1-5-21-1000000000-2000000000-3000000000-1003", grant: true, ServiceSddl.StartStopPauseRights); }
        string rules = pc.Sddl;
        (string, string, string?)? folders = pc.FoldersProtected;
        ElevatedResult r = await OpenSettingsAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.CouldNotGoAhead, r.Reason);
        Assert.Equal(rules, pc.Sddl);
        Assert.Equal(folders, pc.FoldersProtected);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    /// <summary>"Sign in to that account to open them": said only when there is one account to sign in to.</summary>
    [Theory]
    [InlineData(1, true, ElevatedWhy.AnotherAccountHasSettings)]
    [InlineData(1, false, ElevatedWhy.None)]   // Windows no longer knows it
    [InlineData(2, true, ElevatedWhy.None)]
    public async Task OpeningSettingsNamesTheOneOtherAccountThatHasThem(int others, bool known, ElevatedWhy why)
    {
        const string Third = "S-1-5-21-1000000000-2000000000-3000000000-1003";
        FakePc pc = await WithEarlierSetUpAsync(oldProgram: false);
        if (others == 2) { pc.Sddl = ServiceSddl.WithUser(pc.Sddl, Third, grant: true, ServiceSddl.StartStopPauseRights); }
        if (known) { pc.Accounts.UnionWith([Third, .. ServiceSddl.PeopleNamed(pc.Sddl)]); }
        string rules = pc.Sddl;
        ElevatedResult r = await OpenSettingsAsync(pc);
        Assert.Equal((false, why, rules), (r.Done, r.Why, pc.Sddl));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARunThatFailsAfterOpeningTheFoldersClosesThemAgain(bool openSettings)
    {
        FakePc pc = await WithEarlierSetUpAsync(oldProgram: false);
        NameNobody(pc);
        pc.FailCommand = "sdset";
        ElevatedResult r = openSettings ? await OpenSettingsAsync(pc) : await RunAsync(pc, Other);
        Assert.False(r.Done);
        Assert.Equal(FakePc.Original, pc.Sddl);
        Assert.Equal((Root, ServiceIdentity.Sid(Service), (string?)null), pc.FoldersProtected);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    /// <summary>A run that fails never takes the folder from the person it named.</summary>
    [Fact]
    public async Task ARunThatFailsLeavesTheFolderToThePersonItNamed()
    {
        FakePc pc = await WithEarlierSetUpAsync(oldProgram: false);
        pc.Sddl = FakePc.Original;
        pc.FailCommand = "sdset";
        Assert.False((await RunAsync(pc, Other)).Done);
        Assert.Equal(FakePc.UserSid, pc.FolderReaderSid);
    }

    [Fact]
    public async Task OpeningSettingsSetsNothingUpAndSwitchesNothingOn()
    {
        FakePc bare = new();
        Assert.False((await OpenSettingsAsync(bare)).Done);
        FakePc claimed = await WithEarlierSetUpAsync("STOPPED");
        claimed.ServiceRecord = "Chappaai";
        Assert.Equal(ElevatedWhy.NotThisProxy, (await OpenSettingsAsync(claimed)).Why);
        Assert.Equal("Chappaai", claimed.ServiceRecord);
        Assert.Null(bare.ServiceState);
        Assert.Null(bare.Folder);

        // switched off in its settings: Start sharing switches it on, Settings does not
        FakePc off = await WithEarlierSetUpAsync("RUNNING", oldProgram: false);
        NameNobody(off);
        string text = Encoding.ASCII.GetString(off.Folder![SnowflakeLayout.ConfName]);
        Assert.True(SnowflakeConf.TryParse(text, out SnowflakeSettings? s, out _));
        byte[] switchedOff = Encoding.ASCII.GetBytes(SnowflakeConf.Write(s! with { Enabled = false }));
        off.Folder![SnowflakeLayout.ConfName] = switchedOff;
        Assert.True((await OpenSettingsAsync(off)).Done);
        Assert.Equal(switchedOff, off.Folder![SnowflakeLayout.ConfName]);
    }

    [Fact]
    public async Task OnlyAPersonsOwnRequestOpensTheSettings()
    {
        foreach ((string? account, bool byTheInstaller, bool value) in new (string?, bool, bool)[] { (null, false, true), (Other, true, true), (Other, false, false) })
        {
            FakePc pc = await WithEarlierSetUpAsync(oldProgram: false);
            pc.Sddl = FakePc.Original;
            ElevatedResult r = await OpenSettingsAsync(pc, account, byTheInstaller: byTheInstaller, value: value);
            Assert.False(r.Done);
            Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
            Assert.Equal(FakePc.Original, pc.Sddl);
        }
        // under administrator protection the account that approves is not the person's
        FakePc shadow = await WithEarlierSetUpAsync(oldProgram: false);
        shadow.Sddl = FakePc.Original;
        Assert.False((await OpenSettingsAsync(shadow, protection: true)).Done);
        Assert.Equal(FakePc.Original, shadow.Sddl);
    }

    // ---- what it is given

    [Theory]
    [InlineData("S-1-5-18")]
    [InlineData("S-1-5-32-544")]
    [InlineData("S-1-5-4")]
    [InlineData("not a sid")]
    public async Task AnAccountThatIsNotAPersonsIsNotUnderstoodAndNothingIsDone(string account)
    {
        FakePc pc = new();
        ElevatedResult r = await RunAsync(pc, account);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        Assert.Null(pc.ServiceState);
    }

    [Fact]
    public async Task AnythingElseInTheRequestIsNotUnderstood()
    {
        FakePc pc = new();
        Dictionary<string, JsonElement> args = Args();
        args["capacity"] = JsonSerializer.SerializeToElement(50);
        ElevatedResult r = await ElevatedRunner.RunAsync(Install(pc), new ElevatedRequest(SnowflakeInstall.OperationName, args, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        Assert.Null(pc.ServiceState);
    }

    [Fact]
    public async Task WhenWindowsWillNotSayWhatIsThereNothingIsDone()
    {
        FakePc pc = new() { QueryRefused = 5 };
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.CouldNotGoAhead, r.Reason);
        Assert.DoesNotContain("sc create", pc.Log);
        _ = new Win32Exception(5);
    }

    /// <summary>A set-up that fails while its service will not stop: it says that not everything went back, nothing it left starts with Windows, and the next run puts it right.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASetUpThatFailsAndCannotStopItsServiceIsPutRightByTheNextRun(bool madeAgain)
    {
        FakePc pc = madeAgain ? await ToBeMadeAgainAsync() : new();
        string answers = pc.Answer;
        (pc.Answer, pc.FailRemoveFolder) = ("it did not answer", !madeAgain);   // an older folder has to go first, so there the new one goes too
        pc.FailCommand = "stop";
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(madeAgain ? ElevatedRunner.CouldNotFinish : ElevatedRunner.NotAllPutBack, r.Reason);   // with the old folder gone the next press finishes it
        Assert.NotNull(pc.ServiceState);
        Assert.Equal("demand", pc.StartType);
        (pc.Answer, pc.FailRemoveFolder) = (answers, false);
        pc.FailCommand = null;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
    }
}
