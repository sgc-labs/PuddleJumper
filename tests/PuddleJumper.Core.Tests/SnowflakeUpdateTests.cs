// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>Replacing the sharing program of a proxy that is set up: only by the pinned one, only for this person's own proxy, the old one kept until the new one answers, every failure putting the old one back and started.</summary>
public sealed class SnowflakeUpdateTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";
    private static readonly byte[] OldProgram = Encoding.ASCII.GetBytes("the program before the upgrade");
    private static readonly DateTime When = new(2026, 11, 13, 4, 47, 8, DateTimeKind.Utc);

    private static SnowflakeUpdate Update(FakePc pc, string? pin = null) =>
        new(pc, pc, pc, pc, pc, pin ?? FakePc.ExeSha, pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, limits: pc, home: () => false);

    private static Dictionary<string, JsonElement> Args(string userSid = FakePc.UserSid) => new() { ["userSid"] = JsonSerializer.SerializeToElement(userSid) };

    private static Task<ElevatedResult> RunAsync(FakePc pc, Dictionary<string, JsonElement>? args = null, string? pin = null) =>
        ElevatedRunner.RunAsync(Update(pc, pin), new ElevatedRequest(SnowflakeUpdate.OperationName, args ?? Args(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    /// <summary>A PC with a running proxy set up by the program before the upgrade (so the pinned program is not the one in use).</summary>
    private static async Task<FakePc> WithOldProgramAsync()
    {
        FakePc pc = new();
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1, limits: pc);
        Dictionary<string, JsonElement> args = new()
        {
            ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = JsonSerializer.SerializeToElement(10), ["capGB"] = JsonSerializer.SerializeToElement(0),
            ["capDay"] = JsonSerializer.SerializeToElement(1), ["pauseOnBattery"] = JsonSerializer.SerializeToElement(false), ["rateMbit"] = JsonSerializer.SerializeToElement(0),
            ["pauseOnMetered"] = JsonSerializer.SerializeToElement(false),   // an earlier version's set-up writes no such line
        };
        Assert.True((await ElevatedRunner.RunAsync(setup, new ElevatedRequest(SnowflakeSetup.OperationName, args, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None)).Done);
        pc.Folder![SnowflakeLayout.ExeName] = OldProgram;
        pc.Log.Clear();
        return pc;
    }

    private static List<string> Moves(FakePc pc) =>
        [.. pc.Log.Where(l => l is "sc stop" or "sc start" or "sc pause" or "conf write" or "wait up" || l.StartsWith("program ", StringComparison.Ordinal) || l.StartsWith("list ", StringComparison.Ordinal))];

    private static void AssertNothingBesideTheProgram(FakePc pc) =>
        Assert.Equal([SnowflakeLayout.ExeName], pc.Folder!.Keys.Where(k => k.StartsWith(SnowflakeLayout.ExeName, StringComparison.Ordinal)).ToList());

    [Fact]
    public async Task RunningProxyIsStoppedSwappedStartedThenCleaned()
    {
        FakePc pc = await WithOldProgramAsync();
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        AssertNothingBesideTheProgram(pc);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Equal(
            ["sc stop", "program write sgc-snowflake.exe.new", "program rename sgc-snowflake.exe sgc-snowflake.exe.old", "program rename sgc-snowflake.exe.new sgc-snowflake.exe",
                "sc start", "wait up", "program delete sgc-snowflake.exe.old", "program delete sgc-snowflake.exe.new"],
            Moves(pc));
    }

    [Fact]
    public async Task OnlyThisPersonsRequestClosesTheFolders()
    {
        FakePc pc = await WithOldProgramAsync();
        Assert.False((await RunAsync(pc, Args("S-1-5-21-9-9-9-1009"))).Done);
        Assert.Null(pc.FoldersProtected);
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal((Root, ServiceIdentity.Sid(Service), FakePc.UserSid), pc.FoldersProtected);
    }

    [Fact]
    public async Task ARefusedUpdateLeavesTheFoldersAsTheyWere()
    {
        FakePc pc = await WithOldProgramAsync();
        ElevatedResult notAsBuilt = await RunAsync(pc, pin: SnowflakeLayout.Sha256(Encoding.ASCII.GetBytes("another program")));
        Assert.Equal(ElevatedWhy.ProgramNotAsBuilt, notAsBuilt.Why);
        Assert.Contains("nothing was changed", notAsBuilt.Reason, StringComparison.Ordinal);
        Assert.Null(pc.FoldersProtected);

        FakePc other = await WithOldProgramAsync();
        other.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(other.Folder[SnowflakeLayout.ConfName]) + "AKeyAnOlderProgramKnew=1\r\n");
        ElevatedResult notUsable = await RunAsync(other);
        Assert.Equal(ElevatedWhy.SettingsNotUsable, notUsable.Why);
        Assert.Contains("nothing was changed", notUsable.Reason, StringComparison.Ordinal);
        Assert.Null(other.FoldersProtected);
    }

    [Fact]
    public async Task FoldersAreClosedEvenWithNothingToReplace()
    {
        FakePc pc = await WithOldProgramAsync();
        Assert.True((await RunAsync(pc)).Done);
        pc.FoldersProtected = null;
        Assert.True((await RunAsync(pc)).Done);   // the program is now the pinned one: nothing to replace
        Assert.Equal((Root, ServiceIdentity.Sid(Service), FakePc.UserSid), pc.FoldersProtected);
    }

    [Fact]
    public async Task SettingsRightsAndPathAreUntouched()
    {
        FakePc pc = await WithOldProgramAsync();
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        byte[] marker = pc.Folder[SnowflakeLayout.MarkerName];
        string sddl = pc.Sddl, startType = pc.StartType, image = pc.ImagePath!;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Same(conf, pc.Folder[SnowflakeLayout.ConfName]);
        Assert.Same(marker, pc.Folder[SnowflakeLayout.MarkerName]);
        Assert.Equal(sddl, pc.Sddl);
        Assert.Equal(startType, pc.StartType);
        Assert.Equal(image, pc.ImagePath);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("limit-", StringComparison.Ordinal) || l is "conf write" or "sc sdset" or "sc config" or "sc create" or "sc delete" or "folder create" or "folder remove");
    }

    [Fact]
    public async Task AnUpToDateProgramIsLeftAndNotStopped()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Folder![SnowflakeLayout.ExeName] = FakePc.ExeBytes;
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Empty(Moves(pc));
        Assert.DoesNotContain("sc stop", pc.Log);
    }

    [Fact]
    public async Task ALeftoverOldFileGoesWithoutAStop()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Folder![SnowflakeLayout.ExeName] = FakePc.ExeBytes;
        pc.Folder[SnowflakeLayout.OldExeName] = OldProgram;
        Assert.True((await RunAsync(pc)).Done);
        AssertNothingBesideTheProgram(pc);
        Assert.DoesNotContain("sc stop", pc.Log);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
    }

    [Fact]
    public async Task PausedStaysPausedAndStoppedStaysStopped()
    {
        FakePc paused = await WithOldProgramAsync();
        paused.ServiceState = "PAUSED";
        Assert.True((await RunAsync(paused)).Done);
        Assert.Equal("PAUSED", paused.ServiceState);
        Assert.Equal(FakePc.ExeBytes, paused.ProgramInUse);
        List<string> moves = Moves(paused);
        Assert.True(moves.IndexOf("wait up") < moves.IndexOf("sc pause"));   // paused only once the new program has answered
        Assert.True(moves.IndexOf("sc stop") < moves.IndexOf("program write sgc-snowflake.exe.new"));   // never swapped while it runs

        FakePc stopped = await WithOldProgramAsync();
        stopped.ServiceState = "STOPPED";
        Assert.True((await RunAsync(stopped)).Done);
        Assert.Equal("STOPPED", stopped.ServiceState);
        Assert.Equal(FakePc.ExeBytes, stopped.ProgramInUse);
        Assert.DoesNotContain("sc start", stopped.Log);
        Assert.DoesNotContain("sc stop", stopped.Log);
        Assert.Equal(OldProgram, stopped.Folder![SnowflakeLayout.OldExeName]);   // the new program has not run: the old one is kept
        Assert.False(stopped.Folder.ContainsKey(SnowflakeLayout.NewExeName));
    }

    [Fact]
    public async Task OldProgramIsKeptUntilTheServiceRuns()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.ServiceState = "STOPPED";
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(OldProgram, pc.Folder![SnowflakeLayout.OldExeName]);
        pc.Log.Clear();
        Assert.True((await RunAsync(pc)).Done);   // still stopped: nothing to take it away for yet, and it is not an error
        Assert.Equal(OldProgram, pc.Folder[SnowflakeLayout.OldExeName]);
        Assert.DoesNotContain("sc start", pc.Log);   // a service that was stopped without a run cut short is left stopped
        pc.ServiceState = "RUNNING";   // the person switched it on, and the new program answers
        Assert.True((await RunAsync(pc)).Done);
        AssertNothingBesideTheProgram(pc);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task SilentPinnedProgramKeepsOldFileAndIsNotStopped()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Folder![SnowflakeLayout.ExeName] = FakePc.ExeBytes;   // the right program in place, and a file beside it
        pc.Folder[SnowflakeLayout.OldExeName] = OldProgram;
        pc.BrokenProgram = FakePc.ExeBytes;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(OldProgram, pc.Folder[SnowflakeLayout.OldExeName]);   // running, but the page does not answer: it is not taken away
        Assert.DoesNotContain("sc stop", pc.Log);
    }

    [Fact]
    public async Task AfterBothRenamesStaysStoppedOldFileGoesOnceRunning()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Folder![SnowflakeLayout.ExeName] = FakePc.ExeBytes;   // both renames done, the service never started
        pc.Folder[SnowflakeLayout.OldExeName] = OldProgram;
        pc.ServiceState = "STOPPED";
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(OldProgram, pc.Folder[SnowflakeLayout.OldExeName]);   // the new program has not run: not taken away
        Assert.Equal("STOPPED", pc.ServiceState);
        pc.ServiceState = "RUNNING";
        Assert.True((await RunAsync(pc)).Done);
        AssertNothingBesideTheProgram(pc);
    }

    [Fact]
    public async Task ASilentProgramIsSwappedBackAndStarted()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.BrokenProgram = FakePc.ExeBytes;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        AssertNothingBesideTheProgram(pc);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Equal(2, pc.Log.Count(l => l == "wait up"));   // the new one did not answer, the old one did
        Assert.Equal(2, pc.Log.Count(l => l == "sc start"));
    }

    [Fact]
    public async Task ASilentProgramOnAPausedProxyGoesBackPaused()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.ServiceState = "PAUSED";
        pc.BrokenProgram = FakePc.ExeBytes;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal("PAUSED", pc.ServiceState);
    }

    [Fact]
    public async Task PauseNeverShowsFailsOldProgramBackAndStopped()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.ServiceState = "PAUSED";
        pc.PauseNeverShows = true;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        AssertNothingBesideTheProgram(pc);
        Assert.Equal("STOPPED", pc.ServiceState);   // it could not be paused again, so it is not left sharing
    }

    [Fact]
    public async Task BothProgramsSilentLeavesAPausedProxyPaused()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.ServiceState = "PAUSED";
        pc.Answer = "it did not answer";   // neither program's page answers
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.False(r.Undone);
        Assert.Equal(ElevatedRunner.NotAllPutBack, r.Reason);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal("PAUSED", pc.ServiceState);
    }

    [Fact]
    public async Task APausedProxyThatWillNotPauseIsLeftStopped()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.ServiceState = "PAUSED";
        pc.Answer = "it did not answer";
        pc.PauseNeverShows = true;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.NotAllPutBack, r.Reason);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal("STOPPED", pc.ServiceState);
    }

    [Fact]
    public async Task AnOldProgramThatWillNotStopIsNotSwapped()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.FailCommand = "stop";
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("program ", StringComparison.Ordinal));
    }

    /// <summary>A stop the run gave up on may still end: sharing that was on is then started again, and one that never ends is not called put back.</summary>
    [Theory]
    [InlineData(130, "RUNNING", true)]
    [InlineData(100_000, "STOP_PENDING", false)]
    public async Task AStopThatEndsLateIsWaitedForBeforeSharingIsPutBack(int questions, string state, bool undone)
    {
        FakePc pc = await WithOldProgramAsync();
        pc.StopTakesQueries = questions;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal((state, undone ? ElevatedRunner.PutBack : ElevatedRunner.NotAllPutBack), (pc.ServiceState, r.Reason));
        Assert.Equal(OldProgram, pc.ProgramInUse);
    }

    /// <summary>Switched off in Windows while it is up: once stopped it could not be started again, so its program is not replaced.</summary>
    [Fact]
    public async Task ARunningServiceThatIsDisabledIsNotStopped()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.StartType = "disabled";
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(("RUNNING", OldProgram), (pc.ServiceState, pc.ProgramInUse!));
        Assert.DoesNotContain("sc stop", pc.Log);
        pc.ServiceState = "STOPPED";
        Assert.True((await RunAsync(pc)).Done);   // not running: replaced, and left off
        Assert.Equal((FakePc.ExeBytes, "STOPPED"), (pc.ProgramInUse!, pc.ServiceState));
    }

    [Fact]
    public async Task AFailedWriteLeavesTheOldProgramRunning()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.FailProgramWrite = true;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        AssertNothingBesideTheProgram(pc);   // the half-written file is gone
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("program rename", StringComparison.Ordinal));
    }

    /// <summary>
    /// Folders an earlier version left open stay closed, so not everything was undone; folders that were as they should be leave nothing
    /// to say.
    /// </summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task AFailedRunSaysThatRepairsStayOnlyWhenThereWereAny(bool open, bool stopped)
    {
        FakePc pc = await WithOldProgramAsync();
        (pc.FoldersLetEveryoneIn, pc.FailProgramWrite) = (open, !stopped);
        ElevatedRequest request = new(SnowflakeUpdate.OperationName, Args(), Guid.NewGuid().ToString("D"));
        Func<ElevatedProgress, Task> report = p => stopped && p.Step == 5 ? throw new IOException("the app closed") : Task.CompletedTask;
        ElevatedResult r = await ElevatedRunner.RunAsync(Update(pc), request, report, CancellationToken.None);
        string said = (stopped, open) switch
        {
            (true, true) => ElevatedRunner.StoppedButRepairs,
            (true, false) => ElevatedRunner.Stopped,
            (false, true) => ElevatedRunner.PutBackButRepairs,
            _ => ElevatedRunner.PutBack,
        };
        Assert.Equal((false, said, !open), (r.Done, r.Reason, r.Undone));
        Assert.Equal(("RUNNING", OldProgram, false), (pc.ServiceState, pc.ProgramInUse!, pc.FoldersLetEveryoneIn));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AFailedRenameRestoresAndStartsTheOldProgram(int which)
    {
        FakePc pc = await WithOldProgramAsync();
        pc.FailProgramRenameNumber = which;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        AssertNothingBesideTheProgram(pc);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task ARunCutShortMidSwapIsFinishedByTheNext()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Folder!.Remove(SnowflakeLayout.ExeName);   // what a crash leaves: the program is not at its name, the old one and the new one are beside
        pc.Folder[SnowflakeLayout.OldExeName] = OldProgram;
        pc.Folder[SnowflakeLayout.NewExeName] = FakePc.ExeBytes;
        pc.ServiceState = "STOPPED";
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        AssertNothingBesideTheProgram(pc);   // that run had stopped a running service and sharing was on: it is started, and has answered, so the old program goes
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Equal("program rename sgc-snowflake.exe.old sgc-snowflake.exe", Moves(pc).First(m => m.StartsWith("program rename", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task RecoveryDoesNotStartAnOffOrDisabledService()
    {
        foreach ((string what, Action<FakePc> change) in new (string, Action<FakePc>)[]
        {
            ("switched off in the settings", pc => pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(SnowflakeConf.Write(pc.Settings() with { Enabled = false }))),
            ("disabled service", pc => pc.StartType = "disabled"),
        })
        {
            FakePc pc = await WithOldProgramAsync();
            pc.Folder!.Remove(SnowflakeLayout.ExeName);
            pc.Folder[SnowflakeLayout.OldExeName] = OldProgram;
            pc.ServiceState = "STOPPED";
            change(pc);
            Assert.True((await RunAsync(pc)).Done, what);
            Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
            Assert.Equal("STOPPED", pc.ServiceState);
            Assert.DoesNotContain("sc start", pc.Log);
            Assert.Equal(OldProgram, pc.Folder[SnowflakeLayout.OldExeName]);   // not run, so kept
        }
    }

    [Fact]
    public async Task NoAnswerAfterRecoveryPutsTheOldProgramBack()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Folder!.Remove(SnowflakeLayout.ExeName);
        pc.Folder[SnowflakeLayout.OldExeName] = OldProgram;
        pc.ServiceState = "STOPPED";
        pc.BrokenProgram = FakePc.ExeBytes;
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal("STOPPED", pc.ServiceState);   // as it was found
    }

    [Fact]
    public async Task ACutShortRunThatFailsAgainKeepsTheOldProgram()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Folder!.Remove(SnowflakeLayout.ExeName);
        pc.Folder[SnowflakeLayout.OldExeName] = OldProgram;
        pc.ServiceState = "STOPPED";
        pc.FailProgramWrite = true;
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal(OldProgram, pc.ProgramInUse);   // recovered, and not lost
        AssertNothingBesideTheProgram(pc);
    }

    [Fact]
    public async Task ALeftoverNewFileFromAnEarlierRunIsReplacedAndALeftoverOldFileIsNotMistakenForTheProgramInUse()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Folder![SnowflakeLayout.NewExeName] = Encoding.ASCII.GetBytes("half");
        pc.Folder[SnowflakeLayout.OldExeName] = Encoding.ASCII.GetBytes("some other old one");
        pc.FailProgramRenameNumber = 2;   // and the run fails: what goes back is the program that was in use, not the leftover
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        pc.FailProgramRenameNumber = 0;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        AssertNothingBesideTheProgram(pc);
    }

    [Fact]
    public async Task AnOldFileThatWillNotGoIsRemovedNextRun()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.FailProgramDelete = true;
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal("RUNNING", pc.ServiceState);
        pc.FailProgramDelete = false;
        pc.Log.Clear();
        Assert.True((await RunAsync(pc)).Done);
        AssertNothingBesideTheProgram(pc);
        Assert.DoesNotContain("sc stop", pc.Log);
    }

    [Fact]
    public async Task CountryListsComeWithTheSameStop()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Offered = GeoIpTestLists.Pair(When);
        Assert.False(pc.Settings().GeoIP);
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal(pc.Offered.V4, pc.Folder![GeoIpLists.V4Name]);
        Assert.Equal(pc.Offered.V6, pc.Folder[GeoIpLists.V6Name]);
        Assert.True(pc.Settings().GeoIP);
        Assert.True(pc.Settings().GeoIPv6);
        Assert.Equal(1, pc.Log.Count(l => l == "sc stop"));   // one stop, one start
        Assert.Equal(1, pc.Log.Count(l => l == "sc start"));
    }

    [Fact]
    public async Task WithoutListsTheProgramIsStillReplaced()
    {
        foreach (Exception? throws in new Exception?[] { null, new InvalidOperationException("not the pinned pair") })
        {
            FakePc pc = await WithOldProgramAsync();
            pc.Offered = null;
            pc.SourceThrows = throws;
            Assert.True((await RunAsync(pc)).Done);
            Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
            Assert.DoesNotContain("conf write", pc.Log);
            Assert.DoesNotContain(pc.Log, l => l.StartsWith("list write", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task UnreadableServicesFallBackToTheAppsLists()
    {
        foreach (Exception e in new Exception[] { new UnauthorizedAccessException("services"), new System.Security.SecurityException("services") })
        {
            FakePc pc = await WithOldProgramAsync();
            pc.Offered = GeoIpTestLists.Pair(When);   // the copy that comes with the app, after the relays' lists
            pc.InventoryThrows = e;
            SnowflakeUpdate update = new(pc, pc, pc, pc, pc, FakePc.ExeSha, pc, new FirstGeoIpSource(new RelayGeoIpSource(pc, new NoFiles()), pc), pc, Root, Service, (_, _) => Task.CompletedTask);
            ElevatedResult r = await ElevatedRunner.RunAsync(update, new ElevatedRequest(SnowflakeUpdate.OperationName, Args(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);
            Assert.True(r.Done);
            Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
            Assert.Equal(pc.Offered.V4, pc.Folder![GeoIpLists.V4Name]);
            Assert.True(pc.Settings().GeoIP);
        }
    }

    private sealed class NoFiles : IGeoIpFileReader
    {
        public byte[]? Read(string path) => null;
    }

    [Fact]
    public async Task NoAnswerAlsoPutsListsAndSettingsBack()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Offered = GeoIpTestLists.Pair(When);
        pc.BrokenProgram = FakePc.ExeBytes;
        byte[] conf = pc.Folder![SnowflakeLayout.ConfName];
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Same(conf, pc.Folder[SnowflakeLayout.ConfName]);
        // The program that is put back may be one that refuses a line it does not know: the file it gets has none.
        Assert.DoesNotContain("PauseOnMetered", Encoding.ASCII.GetString(conf), StringComparison.Ordinal);
        Assert.False(pc.Folder.ContainsKey(GeoIpLists.V4Name));
        Assert.False(pc.Folder.ContainsKey(GeoIpLists.V6Name));
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task ListsThatAreNotNewerAreLeftAlone()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Offered = GeoIpTestLists.Pair(When);
        Assert.True((await RunAsync(pc)).Done);
        byte[] v4 = pc.Folder![GeoIpLists.V4Name];
        pc.Folder[SnowflakeLayout.ExeName] = OldProgram;   // an old program again, the same lists on offer
        pc.Log.Clear();
        Assert.True((await RunAsync(pc)).Done);
        Assert.Same(v4, pc.Folder[GeoIpLists.V4Name]);
        Assert.DoesNotContain(pc.Log, l => l.StartsWith("list write", StringComparison.Ordinal));
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
    }

    /// <summary>A start, a stop or a pause the person or Windows began is waited for, and what it ends as is what the update leaves.</summary>
    [Theory]
    [InlineData("STOP_PENDING", "STOPPED", 3)]
    [InlineData("START_PENDING", "RUNNING", 3)]
    [InlineData("PAUSE_PENDING", "PAUSED", 30)]
    [InlineData("CONTINUE_PENDING", "RUNNING", 1)]
    public async Task AServiceStillChangingIsWaitedFor(string pending, string end, int questions)
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Settling(pending, questions, end);
        ElevatedResult result = await RunAsync(pc);
        Assert.True(result.Done, result.Reason);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal(end, pc.ServiceState);
    }

    [Fact]
    public async Task NothingIsChangedForAProxyThatIsNotThisAppsOwn()
    {
        FakePc noProxy = await WithOldProgramAsync();
        noProxy.ServiceState = null;
        Assert.Equal(ElevatedWhy.NoProxy, (await RunAsync(noProxy)).Why);

        FakePc busy = await WithOldProgramAsync();
        busy.Folder![SnowflakeLayout.ExeName] = FakePc.ExeBytes;   // nothing to replace, so nothing to end it for
        busy.Settling("START_PENDING", 0, "RUNNING");   // for longer than an update waits
        Assert.Equal(ElevatedWhy.ProxyBusy, (await RunAsync(busy)).Why);

        FakePc held = await WithOldProgramAsync();
        held.HeldFile = "marker";   // another program holds it just now
        Assert.Equal(ElevatedWhy.FileInUse, (await RunAsync(held)).Why);
        Assert.NotEqual(FakePc.ExeBytes, held.ProgramInUse);

        FakePc heldSettings = await WithOldProgramAsync();
        heldSettings.HeldFile = "settings";   // they are sound, so stopping sharing would help nobody
        Assert.Equal(ElevatedWhy.FileInUse, (await RunAsync(heldSettings)).Why);
        Assert.NotEqual(FakePc.ExeBytes, heldSettings.ProgramInUse);
        heldSettings.Folder![SnowflakeLayout.ExeName] = FakePc.ExeBytes;
        Assert.True((await RunAsync(heldSettings)).Done);   // nothing to replace, so they are not needed

        FakePc otherImage = await WithOldProgramAsync();
        otherImage.ImagePath = "\"C:\\Tools\\other.exe\"";
        Assert.Equal(ElevatedWhy.NotThisProxy, (await RunAsync(otherImage)).Why);

        FakePc unsafeFolder = await WithOldProgramAsync();
        unsafeFolder.FolderUnsafe = "others can change it";
        Assert.Equal(ElevatedWhy.FolderNotSafe, (await RunAsync(unsafeFolder)).Why);

        FakePc noMarker = await WithOldProgramAsync();
        noMarker.Folder!.Remove(SnowflakeLayout.MarkerName);
        Assert.Equal(ElevatedWhy.NotThisProxy, (await RunAsync(noMarker)).Why);

        FakePc otherMarker = await WithOldProgramAsync();
        otherMarker.Folder![SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes("service=SomethingElse\r\nkind=snowflake\r\n");
        Assert.Equal(ElevatedWhy.NotThisProxy, (await RunAsync(otherMarker)).Why);

        foreach (FakePc pc in new[] { noProxy, busy, otherImage, unsafeFolder, noMarker, otherMarker })
        {
            Assert.DoesNotContain(pc.Log, l => l is "sc stop" or "sc start" || l.StartsWith("program ", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task OnlyTheOwnerMayUpdateTheProxy()
    {
        FakePc pc = await WithOldProgramAsync();
        ElevatedResult r = await RunAsync(pc, Args("S-1-5-21-1000000000-2000000000-3000000000-1002"));   // another account: the service does not let it start, stop or pause
        Assert.False(r.Done);
        Assert.Equal(ElevatedWhy.NotThisProxy, r.Why);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.DoesNotContain("sc stop", pc.Log);

        _ = pc.Accounts.Add(FakePc.UserSid);
        Assert.Equal(ElevatedWhy.AnotherAccountHasSettings, (await RunAsync(pc, Args("S-1-5-21-1000000000-2000000000-3000000000-1002"))).Why);
        Assert.Equal(OldProgram, pc.ProgramInUse);

        FakePc noRights = await WithOldProgramAsync();
        noRights.Sddl = FakePc.Original;   // the person's rights are gone
        Assert.Equal(ElevatedWhy.NotThisProxy, (await RunAsync(noRights)).Why);
    }

    [Fact]
    public async Task AnUnpinnedOrUnreadableProgramIsNeverPutIn()
    {
        FakePc pc = await WithOldProgramAsync();
        Assert.Equal(ElevatedWhy.ProgramNotAsBuilt, (await RunAsync(pc, pin: SnowflakeLayout.Sha256(Encoding.ASCII.GetBytes("another program")))).Why);
        pc.ExeUnreadable = true;
        Assert.Equal(ElevatedWhy.ProgramNotAsBuilt, (await RunAsync(pc)).Why);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.DoesNotContain(pc.Log, l => l is "sc stop" || l.StartsWith("program ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnreadableSettingsAreRefusedBeforeAnyStop()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(pc.Folder[SnowflakeLayout.ConfName]) + "AKeyAnOlderProgramKnew=1\r\n");
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal(ElevatedWhy.SettingsNotUsable, r.Why);
        Assert.True(r.Undone);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.DoesNotContain("sc stop", pc.Log);
    }

    [Fact]
    public async Task UnreadableSettingsPassWhenNothingToSwap()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Folder![SnowflakeLayout.ExeName] = FakePc.ExeBytes;
        pc.Folder[SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(pc.Folder[SnowflakeLayout.ConfName]) + "AKeyAnOlderProgramKnew=1\r\n");
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Equal(ElevatedWhy.None, r.Why);
        Assert.Empty(Moves(pc));
    }

    /// <summary>A proxy whose program has gone with nothing beside it (an antivirus took it, say): Windows has stopped the service, since it could not run.</summary>
    private static async Task<FakePc> WithProgramGoneAsync()
    {
        FakePc pc = await WithOldProgramAsync();
        pc.Folder!.Remove(SnowflakeLayout.ExeName);
        pc.ServiceState = "STOPPED";
        pc.Log.Clear();
        return pc;
    }

    [Fact]
    public async Task AMissingProgramIsRestoredAndStarted()
    {
        FakePc pc = await WithProgramGoneAsync();
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        AssertNothingBesideTheProgram(pc);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Equal(   // not stopped (it could not run), nothing kept or put back first, started once in place; then the usual tidying of both names
            ["program write sgc-snowflake.exe.new", "program rename sgc-snowflake.exe.new sgc-snowflake.exe", "sc start", "wait up", "program delete sgc-snowflake.exe.old", "program delete sgc-snowflake.exe.new"],
            Moves(pc));
    }

    [Fact]
    public async Task AMissingProgramIsRestoredButLeftStopped()
    {
        foreach ((string what, Action<FakePc> change) in new (string, Action<FakePc>)[]
        {
            ("switched off in the settings", pc => pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(SnowflakeConf.Write(pc.Settings() with { Enabled = false }))),
            ("disabled service", pc => pc.StartType = "disabled"),
        })
        {
            FakePc pc = await WithProgramGoneAsync();
            change(pc);
            Assert.True((await RunAsync(pc)).Done, what);
            Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
            AssertNothingBesideTheProgram(pc);
            Assert.Equal("STOPPED", pc.ServiceState);
            Assert.DoesNotContain("sc start", pc.Log);
        }
    }

    [Fact]
    public async Task AProgramPutBackStaysEvenWhenSharingDoesNotAnswer()
    {
        FakePc pc = await WithProgramGoneAsync();
        pc.BrokenProgram = FakePc.ExeBytes;
        ElevatedResult r = await RunAsync(pc);
        Assert.True(r.Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.False(pc.Folder!.ContainsKey(SnowflakeLayout.NewExeName));
    }

    [Fact]
    public async Task AProgramThatCannotBeWrittenBackLeavesNothingBehind()
    {
        FakePc pc = await WithProgramGoneAsync();
        pc.FailProgramWrite = true;
        Assert.False((await RunAsync(pc)).Done);
        Assert.Null(pc.ProgramInUse);
        Assert.DoesNotContain(pc.Folder!.Keys, k => k.StartsWith(SnowflakeLayout.ExeName, StringComparison.Ordinal));
        Assert.DoesNotContain("sc start", pc.Log);
    }

    [Fact]
    public async Task ARestoreWhoseRenameErrsIsUndone()
    {
        FakePc pc = await WithProgramGoneAsync();
        pc.ProgramRenameFailsOnceMade = true;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Null(pc.ProgramInUse);   // as it was found
        Assert.DoesNotContain(pc.Folder!.Keys, k => k.StartsWith(SnowflakeLayout.ExeName, StringComparison.Ordinal));   // and nothing left beside its name
        Assert.DoesNotContain("sc start", pc.Log);
    }

    [Fact]
    public async Task ProgramBackMidRestoreIsKeptAndNewFileCleanedUp()
    {
        // An antivirus restoring it from quarantine between the look and the rename, say
        FakePc pc = await WithProgramGoneAsync();
        byte[] theirs = [1, 2, 3];
        pc.AfterProgramWrite = () => pc.Folder![SnowflakeLayout.ExeName] = theirs;
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal(theirs, pc.ProgramInUse);
        Assert.False(pc.Folder!.ContainsKey(SnowflakeLayout.NewExeName));
        Assert.DoesNotContain("sc start", pc.Log);
    }

    [Fact]
    public async Task AProgramThatComesBackWhileTheNewFileIsTakenAwayIsNotTakenAway()
    {
        // An antivirus taking the file this run wrote, with the old program back at its name: the rename is never made
        FakePc pc = await WithProgramGoneAsync();
        byte[] theirs = [1, 2, 3];
        pc.AfterProgramWrite = () =>
        {
            pc.Folder![SnowflakeLayout.ExeName] = theirs;
            pc.Folder.Remove(SnowflakeLayout.NewExeName);
        };
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal(theirs, pc.ProgramInUse);
        Assert.DoesNotContain("sc start", pc.Log);
    }

    [Fact]
    public async Task AnEmptyFolderNotThisProxysIsLeftAlone()
    {
        FakePc pc = await WithProgramGoneAsync();
        pc.Folder!.Remove(SnowflakeLayout.MarkerName);
        Assert.Equal(ElevatedWhy.NotThisProxy, (await RunAsync(pc)).Why);
        Assert.DoesNotContain(pc.Log, l => l is "sc stop" or "sc start" || l.StartsWith("program ", StringComparison.Ordinal));
        Assert.False(pc.Folder.ContainsKey(SnowflakeLayout.ExeName));
    }

    [Fact]
    public async Task AMalformedRequestIsNotUnderstood()
    {
        FakePc pc = await WithOldProgramAsync();
        Dictionary<string, JsonElement>[] bad =
        [
            [],
            new() { ["userSid"] = JsonSerializer.SerializeToElement("S-1-5-18") },   // not a person's account
            new() { ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["path"] = JsonSerializer.SerializeToElement(@"C:\evil.exe") },
            new() { ["userSid"] = JsonSerializer.SerializeToElement(5) },
        ];
        foreach (Dictionary<string, JsonElement> args in bad)
        {
            ElevatedResult r = await RunAsync(pc, args);
            Assert.False(r.Done);
            Assert.Equal(ElevatedRunner.NotUnderstood, r.Reason);
        }
        Assert.Empty(pc.Log);
    }

    [Fact]
    public void TheOperationIsAllowlistedAndItsStepsNamed()
    {
        Assert.Equal("snowflake-update", SnowflakeUpdate.OperationName);
        FakePc pc = new();
        Assert.Equal(SnowflakeUpdate.OperationName, Update(pc).Name);
        Assert.Equal(SupportOp.SnowflakeUpdate, SupportVocabulary.OpOf(SnowflakeUpdate.OperationName));
        IReadOnlyList<ElevatedStep> steps = Update(pc).Plan(Args());
        Assert.All(steps, s => Assert.NotEqual(SupportStep.Unnamed, SupportVocabulary.StepOf(s.Say)));
        Assert.Equal(3, steps.Count(s => s.Checks));
        Assert.Single(steps, s => s.Irreversible);
        Assert.Equal("Removing the old sharing program", steps[^1].Say);   // the one step that cannot be put back is the last
        Assert.Empty(pc.Log);   // planning touches nothing
    }
}
