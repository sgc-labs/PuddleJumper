// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// Replacing the sharing program keeps the person's stop: a paused proxy has its stop file in place before the new program starts, so it comes up
/// stopped and no pause has to be sent after it; a running one shares again unless a stop is there, which nothing here ever ends; a failure leaves the file as it was found.
/// </summary>
public sealed class SnowflakeUpdateStopTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake";
    private const string Service = "SgcSnowflake";
    private static readonly byte[] OldProgram = Encoding.ASCII.GetBytes("the program before the upgrade");
    private static readonly byte[] Earlier = ProxyStop.Since(new DateTimeOffset(2026, 12, 20, 9, 30, 0, TimeSpan.Zero));

    private static SnowflakeUpdate Update(FakePc pc, bool withStop = true) =>
        new(pc, pc, pc, pc, pc, FakePc.ExeSha, pc, pc, pc, Root, Service, (_, _) => Task.CompletedTask, stop: withStop ? pc : null);

    private static Dictionary<string, JsonElement> Args() => new() { ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid) };

    private static Task<ElevatedResult> RunAsync(FakePc pc) =>
        ElevatedRunner.RunAsync(Update(pc), new ElevatedRequest(SnowflakeUpdate.OperationName, Args(), Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None);

    /// <summary>A PC with a proxy set up by the program before the upgrade, in this state.</summary>
    private static async Task<FakePc> WithOldProgramAsync(string state)
    {
        FakePc pc = new();
        SnowflakeSetup setup = new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: (_, _) => Task.CompletedTask, random: _ => 1, limits: pc);
        Dictionary<string, JsonElement> args = new()
        {
            ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid), ["capacity"] = JsonSerializer.SerializeToElement(10), ["capGB"] = JsonSerializer.SerializeToElement(0),
            ["capDay"] = JsonSerializer.SerializeToElement(1), ["pauseOnBattery"] = JsonSerializer.SerializeToElement(false), ["pauseOnMetered"] = JsonSerializer.SerializeToElement(false),
        };
        Assert.True((await ElevatedRunner.RunAsync(setup, new ElevatedRequest(SnowflakeSetup.OperationName, args, Guid.NewGuid().ToString("D")), _ => Task.CompletedTask, CancellationToken.None)).Done);
        pc.Folder![SnowflakeLayout.ExeName] = OldProgram;
        pc.ServiceState = state;
        pc.Log.Clear();
        return pc;
    }

    private static List<string> Moves(FakePc pc) => [.. pc.Log.Where(l => l is "sc stop" or "sc start" or "sc pause" or "stop make" or "stop delete")];

    [Fact]
    public async Task APausedProxyComesUpStoppedAndNoPauseIsSent()
    {
        FakePc pc = await WithOldProgramAsync("PAUSED");
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.Equal(["sc stop", "stop make", "sc start"], Moves(pc));   // the file is there before the new program starts, and it pauses by itself
        Assert.Equal(ProxyStop.TimeNotKnown, pc.StopContent);   // nobody wrote down when: "Stopped since" the day of the update would be untrue
    }

    [Fact]
    public async Task APausedProxyWhoseProgramMadeTheFileKeepsItsTime()
    {
        FakePc pc = await WithOldProgramAsync("PAUSED");
        pc.StopContent = Earlier;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.Equal(Earlier, pc.StopContent);
        Assert.Equal(["sc stop", "sc start"], Moves(pc));
    }

    public static TheoryData<string> Stops => ["", "1766223000\n", "stopped\n", "totals-lost\n", "settings-reset\n"];

    /// <summary>The program before shared with it there; the new one comes up stopped.</summary>
    [Theory]
    [MemberData(nameof(Stops))]
    public async Task AStopFoundBesideRunningSharingIsKeptWhateverItSays(string says)
    {
        FakePc pc = await WithOldProgramAsync("RUNNING");
        byte[] there = Encoding.ASCII.GetBytes(says);
        pc.StopContent = there;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.Equal(there, pc.StopContent);
        Assert.Equal(["sc stop", "sc start"], Moves(pc));
    }

    [Fact]
    public async Task ASlowProgramWithAStopBesideItIsWaitedForUntilItShowsPaused()
    {
        FakePc pc = await WithOldProgramAsync("RUNNING");
        (pc.StopContent, pc.StopShowsAfterQueries) = (ProxyStop.SettingsReset, 3);
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.DoesNotContain("sc pause", pc.Log);
    }

    [Fact]
    public async Task AFailureLeavesAStopSomebodyElseMadeMeanwhile()
    {
        FakePc pc = await WithOldProgramAsync("PAUSED");
        pc.StopMadeMeanwhile = Earlier;
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal(Earlier, pc.StopContent);
        Assert.DoesNotContain("stop delete", pc.Log);
    }

    /// <summary>Any account may start sharing that was found stopped. What it starts before the swap is the earlier program: it is started again, with the new one.</summary>
    [Theory]
    [InlineData("RUNNING", 0)]
    [InlineData("RUNNING", 3)]   // the start was still going on
    [InlineData("PAUSED", 0)]
    public async Task SharingSomebodyStartsJustBeforeTheSwapRunsTheNewProgram(string becomes, int queries)
    {
        FakePc pc = await WithOldProgramAsync("STOPPED");
        pc.ProgramMoving = () => { if (queries > 0) { pc.StartedElsewhere(queries, becomes); } else { pc.ServiceState = becomes; } };
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(becomes == "PAUSED" ? ["stop make", "sc stop", "sc start"] : ["sc stop", "sc start"], Moves(pc));   // the stop is written before the new program starts
        Assert.Equal((becomes, FakePc.ExeBytes), (pc.ServiceState, pc.ProgramInUse));
        Assert.DoesNotContain(SnowflakeLayout.OldExeName, pc.Folder!.Keys);
    }

    /// <summary>The earlier program can run for a moment before Windows shows its service as started: its file, which is in use, tells.</summary>
    [Theory]
    [InlineData("STOPPED", "RUNNING")]
    [InlineData("STOPPED", "PAUSED")]
    [InlineData("RUNNING", "RUNNING")]   // stopped by the run, and started by somebody since
    public async Task AStartOfTheEarlierProgramThatDoesNotShowYetIsWaitedFor(string found, string becomes)
    {
        FakePc pc = await WithOldProgramAsync(found);
        pc.ProgramMoving = () => pc.StartedUnseen(4, becomes);
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(["sc stop", "sc start"], Moves(pc).Where(m => m.StartsWith("sc", StringComparison.Ordinal)).TakeLast(2));
        Assert.Equal((becomes, SnowflakeLayout.ExeName, FakePc.ExeBytes), (pc.ServiceState, pc.RunsFrom, pc.ProgramInUse));
        Assert.DoesNotContain(SnowflakeLayout.OldExeName, pc.Folder!.Keys);
    }

    /// <summary>A virus scan that holds the earlier program is no reason to start sharing, or to fail.</summary>
    [Theory]
    [InlineData("STOPPED")]
    [InlineData("RUNNING")]
    public async Task AnEarlierProgramHeldByAScanEndsTheWait(string state)
    {
        FakePc pc = await WithOldProgramAsync(state);
        pc.ProgramMoving = () => pc.ScannedProgram = SnowflakeLayout.OldExeName;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(state == "STOPPED" ? [] : ["sc stop", "sc start"], Moves(pc));
        Assert.Equal((state, FakePc.ExeBytes), (pc.ServiceState, pc.ProgramInUse));
    }

    /// <summary>A run cut short after the swap left the earlier program running: the next run starts the new one.</summary>
    [Theory]
    [InlineData("RUNNING")]
    [InlineData("PAUSED")]
    public async Task AnEarlierProgramThatStillRunsIsReplacedByTheNextRun(string state)
    {
        FakePc pc = await CutShortAsync(state);
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(state == "PAUSED" ? ["stop make", "sc stop", "sc start"] : ["sc stop", "sc start"], Moves(pc));
        Assert.Equal((state, SnowflakeLayout.ExeName), (pc.ServiceState, pc.RunsFrom));
        Assert.DoesNotContain(SnowflakeLayout.OldExeName, pc.Folder!.Keys);
    }

    /// <summary>With settings the new program does not read, or a service that cannot be started again, nothing is stopped.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]   // its start does not show yet
    public async Task AnEarlierProgramThatStillRunsIsLeftWhereTheNewOneCouldNotStart(bool badSettings, bool shows)
    {
        FakePc pc = await CutShortAsync(shows ? "RUNNING" : "STOPPED");
        if (!shows) { pc.StartedUnseen(4, runsFrom: SnowflakeLayout.OldExeName); }
        if (badSettings) { pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes("Nonsense=1"); } else { pc.StartType = "disabled"; }
        Assert.False((await RunAsync(pc)).Done);
        Assert.Empty(Moves(pc));
        Assert.Equal(("RUNNING", SnowflakeLayout.OldExeName), (pc.ServiceState, pc.RunsFrom));
    }

    private static async Task<FakePc> CutShortAsync(string state)
    {
        FakePc pc = await WithOldProgramAsync(state);
        pc.Folder![SnowflakeLayout.ExeName] = FakePc.ExeBytes;
        pc.Folder[SnowflakeLayout.OldExeName] = OldProgram;
        pc.RunsMovedAside();
        return pc;
    }

    /// <summary>Somebody presses Stop while the new program is waited for, and it does not answer: the earlier one, which may keep no stop, comes back stopped.</summary>
    [Fact]
    public async Task AStopPressedWhileTheNewProgramIsWaitedForOutlivesTheFailure()
    {
        FakePc pc = await WithOldProgramAsync("RUNNING");
        pc.BrokenProgram = FakePc.ExeBytes;
        pc.WaitedFor = () => pc.Send(Service, ServiceRequest.Pause);
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal((false, ElevatedRunner.PutBackButRepairs), (r.Done, r.Reason));
        Assert.Equal(("PAUSED", OldProgram), (pc.ServiceState, pc.ProgramInUse));
        Assert.NotNull(pc.StopContent);
    }

    /// <summary>Windows does not replace a program that runs: one started just as the earlier program goes back is stopped first, and sharing is left on.</summary>
    [Theory]
    [InlineData("RUNNING")]
    [InlineData("STOPPED")]
    public async Task ANewProgramStartedDuringTheUndoDoesNotKeepTheEarlierOneOut(string found)
    {
        FakePc pc = await WithOldProgramAsync(found);
        pc.BrokenProgram = FakePc.ExeBytes;
        if (found == "STOPPED") { pc.ProgramMoving = () => pc.ServiceState = "RUNNING"; }
        pc.Stopped = () => pc.Stopped = () => pc.StartedUnseen(3);   // the second stop is the undo's
        ElevatedResult r = await RunAsync(pc);
        Assert.Equal((false, ElevatedRunner.PutBackButRepairs), (r.Done, r.Reason));
        Assert.Equal(("RUNNING", OldProgram), (pc.ServiceState, pc.ProgramInUse));
    }

    [Fact]
    public async Task AStopPressedBetweenTheLookAndTheStartStays()
    {
        FakePc pc = await WithOldProgramAsync("STOPPED");
        pc.ProgramMoving = pc.StartedThenPaused;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(["stop make", "sc stop", "sc start"], Moves(pc));
        Assert.Equal(("PAUSED", FakePc.ExeBytes), (pc.ServiceState, pc.ProgramInUse));
    }

    [Fact]
    public async Task SharingSomebodyStartedIsLeftOnWithTheEarlierProgramWhenTheNewOneDoesNotStart()
    {
        FakePc pc = await WithOldProgramAsync("STOPPED");
        pc.BrokenProgram = FakePc.ExeBytes;
        pc.ProgramMoving = () => pc.ServiceState = "RUNNING";
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal(("RUNNING", OldProgram), (pc.ServiceState, pc.ProgramInUse));
    }

    [Fact]
    public async Task SharingNobodyStartsStaysStopped()
    {
        FakePc pc = await WithOldProgramAsync("STOPPED");
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(("STOPPED", FakePc.ExeBytes), (pc.ServiceState, pc.ProgramInUse));
        Assert.Empty(Moves(pc));
    }

    [Fact]
    public async Task ARunningProxyWithNoFileIsLeftWithNone()
    {
        FakePc pc = await WithOldProgramAsync("RUNNING");
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Null(pc.StopContent);
        Assert.Equal(["sc stop", "sc start"], Moves(pc));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AStoppedServiceIsLeftWithWhatItHas(bool fileThere)
    {
        FakePc pc = await WithOldProgramAsync("STOPPED");
        pc.StopContent = fileThere ? Earlier : null;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("STOPPED", pc.ServiceState);
        Assert.Equal(fileThere ? Earlier : null, pc.StopContent);
        Assert.Empty(Moves(pc));
    }

    [Fact]
    public async Task AProgramThatShowsPausedAMomentLaterIsWaitedForNotPaused()
    {
        FakePc pc = await WithOldProgramAsync("PAUSED");
        pc.StopShowsAfterQueries = 3;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.DoesNotContain("sc pause", pc.Log);   // a pause sent while it is pausing itself would be refused
    }

    [Fact]
    public async Task AProgramThatDoesNotPauseByItselfIsPausedAsBefore()
    {
        FakePc pc = await WithOldProgramAsync("PAUSED");
        pc.StopNeverShows = true;
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.Equal(["sc stop", "stop make", "sc start", "sc pause"], Moves(pc));
        Assert.NotNull(pc.StopContent);   // the stop is still kept for the next start
    }

    [Fact]
    public async Task AFailureTakesAwayTheFileThisRunMade()
    {
        FakePc pc = await WithOldProgramAsync("PAUSED");
        pc.BrokenProgram = FakePc.ExeBytes;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBackButRepairs, r.Reason);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Null(pc.StopContent);
        Assert.Equal("PAUSED", pc.ServiceState);   // the program that went back keeps a pause only in memory: started, then paused again
    }

    [Fact]
    public async Task AFailureKeepsAFileTheProgramMade()
    {
        FakePc pc = await WithOldProgramAsync("PAUSED");
        pc.StopContent = Earlier;
        pc.BrokenProgram = FakePc.ExeBytes;
        Assert.False((await RunAsync(pc)).Done);
        Assert.Equal(Earlier, pc.StopContent);
        Assert.Equal("PAUSED", pc.ServiceState);
    }

    [Fact]
    public async Task AFailurePutsBackRunningSharingWithTheFileStillThere()
    {
        FakePc pc = await WithOldProgramAsync("RUNNING");
        pc.StopContent = Earlier;
        pc.BrokenProgram = FakePc.ExeBytes;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBackButRepairs, r.Reason);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal(Earlier, pc.StopContent);
        Assert.Equal("RUNNING", pc.ServiceState);   // as it was found: the old program shares with it there
    }

    [Fact]
    public async Task AStopFileThatCannotBeMadeLeavesTheOldProgramPausedAndNoFile()
    {
        FakePc pc = await WithOldProgramAsync("PAUSED");
        pc.FailStopMake = true;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBackButRepairs, r.Reason);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Null(pc.StopContent);   // the half-made file is taken away
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.DoesNotContain("sc start", pc.Log.TakeWhile(l => l != "stop make"));   // the new program was never started without it
    }

    [Fact]
    public void TheStepIsThereOnlyWithAStopFileAndComesBeforeTheStart()
    {
        FakePc pc = new();
        List<string> with = [.. Update(pc).Plan(Args()).Select(s => s.Say)];
        Assert.Equal(with.IndexOf("Starting sharing again, if it was running") - 1, with.IndexOf(SnowflakeUpdate.KeepStep));
        Assert.DoesNotContain(SnowflakeUpdate.KeepStep, Update(pc, withStop: false).Plan(Args()).Select(s => s.Say));
    }

    [Fact]
    public void AStopsTimeIsWrittenAsTheSharingProgramWritesIt()
    {
        // snowflake\host\choice.go, writeStopped: strconv.FormatInt(since, 10) + "\n"; readStopped reads no more than maxStoppedSize (32) bytes' worth.
        Assert.Equal("1767225600\n", Encoding.ASCII.GetString(ProxyStop.Since(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero))));
        Assert.Empty(ProxyStop.NoTime);
        Assert.Equal("stopped\n", Encoding.ASCII.GetString(ProxyStop.TimeNotKnown));
        Assert.Equal(32, ProxyStop.MaxBytes);
        Assert.Equal("stopped", ProxyStop.FileName);
    }
}
