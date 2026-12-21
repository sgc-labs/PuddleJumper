// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// Replacing the sharing program keeps the person's stop: a paused proxy has its stop file in place before the new program starts, so it comes up
/// stopped and no pause has to be sent after it; a running one shares again; a failure leaves the file as it was found.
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
        DateTimeOffset before = DateTimeOffset.UtcNow.AddSeconds(-2);
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal("PAUSED", pc.ServiceState);
        Assert.Equal(["sc stop", "stop make", "sc start"], Moves(pc));   // the file is there before the new program starts, and it pauses by itself
        string text = Encoding.ASCII.GetString(pc.StopContent!);
        Assert.EndsWith("\n", text, StringComparison.Ordinal);
        long since = long.Parse(text.TrimEnd('\n'), CultureInfo.InvariantCulture);
        Assert.InRange(since, before.ToUnixTimeSeconds(), DateTimeOffset.UtcNow.ToUnixTimeSeconds());   // never later than now: the program reads a later time as not known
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

    [Fact]
    public async Task ARunningProxySharesAgainAndAFileLeftFromBeforeIsTakenAway()
    {
        FakePc pc = await WithOldProgramAsync("RUNNING");
        pc.StopContent = Earlier;   // the program before shared with it there; the new one would come up stopped
        Assert.True((await RunAsync(pc)).Done);
        Assert.Equal("RUNNING", pc.ServiceState);
        Assert.Null(pc.StopContent);
        Assert.Equal(["sc stop", "stop delete", "sc start"], Moves(pc));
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
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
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
    public async Task AFailurePutsBackTheFileThisRunTookAway()
    {
        FakePc pc = await WithOldProgramAsync("RUNNING");
        pc.StopContent = Earlier;
        pc.BrokenProgram = FakePc.ExeBytes;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal(Earlier, pc.StopContent);
        Assert.Equal("RUNNING", pc.ServiceState);
    }

    [Fact]
    public async Task AStopFileThatCannotBeMadeLeavesTheOldProgramPausedAndNoFile()
    {
        FakePc pc = await WithOldProgramAsync("PAUSED");
        pc.FailStopMake = true;
        ElevatedResult r = await RunAsync(pc);
        Assert.False(r.Done);
        Assert.Equal(ElevatedRunner.PutBack, r.Reason);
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
        Assert.Equal(32, ProxyStop.MaxBytes);
        Assert.Equal("stopped", ProxyStop.FileName);
    }
}
