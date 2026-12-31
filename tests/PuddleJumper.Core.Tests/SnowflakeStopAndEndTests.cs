// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// A sharing program that was taken over need not obey a stop: an update, a repair and a removal end it, and where they cannot, nothing is
/// replaced and the person is asked for a restart.
/// </summary>
public sealed class SnowflakeStopAndEndTests
{
    private const string Root = @"C:\ProgramData\SGC Labs\Snowflake", Service = "SgcSnowflake";
    private static readonly byte[] OldProgram = Encoding.ASCII.GetBytes("the program before the upgrade");

    private static Task Now(TimeSpan span, CancellationToken cancel) => Task.CompletedTask;

    private static SnowflakeUpdate Update(FakePc pc) =>
        new(pc, pc, pc, pc, pc, FakePc.ExeSha, pc, pc, pc, Root, Service, Now, stop: pc, limits: pc, home: () => false);

    private static SnowflakeSetup Setup(FakePc pc) =>
        new(pc, pc, pc, pc, pc, FakePc.ExeSha, Root, Service, delay: Now, random: _ => 1, inventory: pc,
            limits: pc, records: pc, home: () => false);

    private static SnowflakeInstall Install(FakePc pc, bool byTheInstaller = false) =>
        new(Setup(pc), Update(pc), pc, pc, pc, pc, pc, pc, Root, Service, pc, Now, () => false, byTheInstaller, pc, pc, home: () => false);

    private static SnowflakeRemove Remove(FakePc pc) => new(pc, pc, pc, Root, Service, Now, pc, records: pc);

    private static Dictionary<string, JsonElement> User() => new() { ["userSid"] = JsonSerializer.SerializeToElement(FakePc.UserSid) };

    private static Task<ElevatedResult> RunAsync(IElevatedOperation op, Dictionary<string, JsonElement>? args = null) =>
        ElevatedRunner.RunAsync(op, new ElevatedRequest(op.Name, args ?? User(), Guid.NewGuid().ToString("D")),
            _ => Task.CompletedTask, CancellationToken.None);

    /// <summary>Sharing set up with the program before the upgrade, in this state, starting with Windows.</summary>
    private static async Task<FakePc> SharingAsync(string state = "RUNNING", bool oldProgram = true)
    {
        FakePc pc = new();
        Dictionary<string, JsonElement> args = User();
        foreach (string number in new[] { "capacity", "capGB", "capDay" }) { args[number] = JsonSerializer.SerializeToElement(10); }
        foreach (string choice in new[] { "pauseOnBattery", "pauseOnMetered" }) { args[choice] = JsonSerializer.SerializeToElement(false); }
        Assert.True((await RunAsync(Setup(pc), args)).Done);
        if (oldProgram) { pc.Folder![SnowflakeLayout.ExeName] = OldProgram; }
        pc.ServiceState = state;
        pc.StartType = "delayed-auto";
        pc.Log.Clear();
        pc.Ended.Clear();
        return pc;
    }

    private static Task StopAsync(FakePc pc, Func<bool>? ours = null) =>
        new SnowflakeService(pc, Now).StopAndEndAsync(Service, Root, ours ?? (() => true), SnowflakeService.StopSeconds,
            CancellationToken.None);

    [Fact]
    public async Task OneThatObeysIsAskedOnceAndLookedAfterOnce()
    {
        FakePc pc = await SharingAsync();
        await StopAsync(pc);
        Assert.Equal("STOPPED", pc.ServiceState);
        Assert.Equal([pc.Pid], pc.Ended);   // its number, asked while it still ran
        Assert.Single(pc.Log, l => l == "sc stop");
    }

    [Theory]
    [InlineData("RUNNING", true)]
    [InlineData("PAUSED", true)]
    [InlineData("PAUSE_PENDING", true)]
    [InlineData("CONTINUE_PENDING", true)]
    [InlineData("START_PENDING", false)]
    [InlineData("STOP_PENDING", false)]
    [InlineData("STOPPED", false)]
    public async Task TheNumberCountsOnlyInTheStatesInWhichWindowsVouchesForIt(string state, bool counts)
    {
        FakePc pc = await SharingAsync(state);
        pc.IgnoresStop = true;
        await StopAsync(pc);
        Assert.Equal([counts ? pc.Pid : 0], pc.Ended);
        Assert.True(pc.MayEnd);
        Assert.Equal("STOPPED", pc.ServiceState);
    }

    [Theory]
    [InlineData("shares its process")]
    [InlineData("in a system process")]
    [InlineData("another command line")]
    public async Task AProcessThatIsNotTheServicesAloneIsNeverEndedByItsNumber(string how)
    {
        FakePc pc = await SharingAsync();
        pc.SharesProcess = how == "shares its process";
        pc.InSystemProcess = how == "in a system process";
        if (how == "another command line")
        {
            pc.ImagePath = @"C:\Other\other.exe";
            _ = await Assert.ThrowsAsync<ElevatedRefusal>(() => StopAsync(pc));
            Assert.Empty(pc.Ended);
        }
        else { await StopAsync(pc); }
        Assert.True(!pc.MayEnd || pc.Ended.SequenceEqual([0]));
    }

    [Fact]
    public async Task OneStartedAgainMeanwhileIsStoppedTheSameWayAndNotForEver()
    {
        FakePc pc = await SharingAsync();
        pc.OnEnding = () => pc.ServiceState = pc.Ended.Count == 1 ? "RUNNING" : pc.ServiceState;
        await StopAsync(pc);
        Assert.Equal(("STOPPED", 2), (pc.ServiceState, pc.Ended.Count));
        pc.Ended.Clear();
        pc.OnEnding = () => pc.ServiceState = "RUNNING";
        _ = await Assert.ThrowsAsync<TimeoutException>(() => StopAsync(pc));
        Assert.Equal(3, pc.Ended.Count);
    }

    [Theory]
    [InlineData("not proven")]
    [InlineData("another command line")]
    public async Task NothingIsEndedOfAServiceNotProvenOurs(string how)
    {
        FakePc pc = await SharingAsync();
        if (how == "another command line") { pc.ImagePath = @"C:\Other\other.exe"; }
        ElevatedRefusal e = await Assert.ThrowsAsync<ElevatedRefusal>(() => StopAsync(pc, () => how != "not proven"));
        Assert.Equal(ElevatedWhy.NotThisProxy, e.Why);
        Assert.Empty(pc.Ended);
    }

    [Theory]
    [InlineData("update")]
    [InlineData("start sharing")]
    [InlineData("setup")]
    public async Task AnUpdateGoesThroughPastAProgramThatIgnoresTheStop(string run)
    {
        FakePc pc = await SharingAsync();
        pc.IgnoresStop = true;
        pc.OnEnding = () => pc.IgnoresStop = false;   // the new program obeys
        ElevatedResult r = run == "update" ? await RunAsync(Update(pc)) : await RunAsync(Install(pc, byTheInstaller: run == "setup"));
        Assert.True(r.Done, r.Reason);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal(("RUNNING", "delayed-auto"), (pc.ServiceState, pc.StartType));
        Assert.DoesNotContain("sc config", pc.Log);   // never switched off: a power cut would leave it so
    }

    [Fact]
    public async Task OneThatSaysItHasStoppedAndRunsOnIsLookedForToo()
    {
        FakePc pc = await SharingAsync("STOPPED");
        Assert.True((await RunAsync(Install(pc))).Done);
        Assert.NotEmpty(pc.Ended);
        FakePc stays = await SharingAsync("STOPPED");
        stays.DoesNotClose = true;
        ElevatedResult r = await RunAsync(Install(stays));
        Assert.Equal((ElevatedRunner.DidNotClose, OldProgram), (r.Reason, stays.ProgramInUse));
        Assert.DoesNotContain("sc start", stays.Log);
    }

    [Theory]
    [InlineData("RUNNING")]
    [InlineData("PAUSED")]
    public async Task OneThatCannotBeEndedLeavesAllAsItWasAndAsksForARestart(string state)
    {
        FakePc pc = await SharingAsync(state);
        (pc.IgnoresStop, pc.DoesNotClose) = (true, true);
        Dictionary<string, byte[]> before = new(pc.Folder!);
        ElevatedResult r = await RunAsync(Update(pc));
        Assert.Equal((false, ElevatedRunner.DidNotClose), (r.Done, r.Reason));
        Assert.Equal(before, pc.Folder);
        Assert.Equal(("STOP_PENDING", "delayed-auto"), (pc.ServiceState, pc.StartType));
        Assert.DoesNotContain("sc start", pc.Log);
        pc.PowerBack();   // the restart
        Assert.True((await RunAsync(Update(pc))).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
    }

    [Theory]
    [InlineData("STOP_PENDING")]
    [InlineData("PAUSE_PENDING")]
    [InlineData("START_PENDING")]
    public async Task OneThatStaysBetweenTwoStatesIsEndedToo(string state)
    {
        FakePc pc = await SharingAsync();
        pc.Settling(state, 0, state);
        pc.IgnoresStop = true;
        pc.OnEnding = () => pc.IgnoresStop = false;
        Assert.True((await RunAsync(Update(pc))).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal(state == "PAUSE_PENDING" ? "PAUSED" : "RUNNING", pc.ServiceState);

        FakePc stays = await SharingAsync();
        (stays.IgnoresStop, stays.DoesNotClose) = (true, true);
        for (int press = 1; press <= 2; press++) { Assert.Equal(ElevatedRunner.DidNotClose, (await RunAsync(Update(stays))).Reason); }
    }

    /// <summary>A service that takes no stop while it starts is asked the moment it runs, not ended unasked.</summary>
    [Fact]
    public async Task OneThatWasStillStartingIsAskedBeforeItIsEnded()
    {
        FakePc pc = await SharingAsync();
        pc.Settling("START_PENDING", 33, "RUNNING");
        int stops = 0;
        pc.Stopped = () => stops++;
        List<string?> whenEnding = [];
        pc.OnEnding = () => whenEnding.Add(pc.ServiceState);
        await new SnowflakeService(pc, delay: (_, _) => Task.CompletedTask)
            .StopAndEndAsync(SnowflakeProxy.ServiceName, pc.FolderRoot!, () => true, 34, CancellationToken.None);
        Assert.Equal(1, stops);
        Assert.Equal("STOPPED", Assert.Single(whenEnding));
    }

    /// <summary>Wherever the power goes, sharing still starts with Windows, and the next run puts the new program in.</summary>
    [Fact]
    public async Task APowerCutAnywhereLeavesNothingSwitchedOff()
    {
        for (int after = 0; ; after++)
        {
            FakePc pc = await SharingAsync();
            pc.IgnoresStop = true;
            pc.OnEnding = () => pc.IgnoresStop = false;
            pc.Log.PowerGoesAfter = after;
            try
            {
                foreach (ElevatedStep step in Install(pc).Plan(User())) { await step.Do(CancellationToken.None); }
            }
            catch (PowerCut) { }
            bool held = !pc.Log.PowerWent;
            pc.PowerBack();
            Assert.Equal("delayed-auto", pc.StartType);
            ElevatedResult next = await RunAsync(Install(pc));
            Assert.True(next.Done, $"cut after {after}: {next.Reason}");
            Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
            if (held) { return; }
        }
    }

    [Fact]
    public async Task ARemovalEndsItAndWhereItCannotKeepsAllAndLeavesItSwitchedOff()
    {
        FakePc pc = await SharingAsync();
        pc.IgnoresStop = true;
        Assert.True((await RunAsync(Remove(pc), FakePc.NoArguments)).Done);
        Assert.Equal((null, null), (pc.ServiceState, pc.Folder));

        FakePc stays = await SharingAsync();
        (stays.IgnoresStop, stays.DoesNotClose) = (true, true);
        SnowflakeRemove remove = Remove(stays);
        Assert.False((await RunAsync(remove, FakePc.NoArguments)).Done);
        Assert.False(remove.AppCanGo);
        Assert.NotNull(stays.Folder);
        // setup tells it by this (SharingOnThisPc.DidNotClose), and Windows does not start it again
        Assert.Equal(("STOP_PENDING", "disabled"), (stays.ServiceState, stays.StartType));
        Assert.DoesNotContain("sc delete", stays.Log);
        stays.PowerBack();
        Assert.True((await RunAsync(Remove(stays), FakePc.NoArguments)).Done);
    }

    [Theory]
    [InlineData("marker", "RUNNING", "RUNNING")]
    [InlineData("stop", "RUNNING", "RUNNING")]
    [InlineData("settings", "RUNNING", "RUNNING")]
    [InlineData("marker", "PAUSED", "STOPPED")]    // the person's stop: not started for them
    [InlineData("marker", "STOPPED", "STOPPED")]
    public async Task WhatHoldsAFileIsEndedSoThatTheNextPressGoesThrough(string held, string state, string after)
    {
        FakePc pc = await SharingAsync(state);
        Dictionary<string, byte[]> before = new(pc.Folder!);
        pc.HeldFile = held;
        pc.OnEnding = () => pc.HeldFile = null;
        ElevatedResult r = await RunAsync(Install(pc));
        Assert.Equal((false, ElevatedRunner.PutBack, true), (r.Done, r.Reason, r.Undone));
        Assert.Equal((after, "delayed-auto"), (pc.ServiceState, pc.StartType));
        Assert.Equal(before, pc.Folder);
        Assert.True((await RunAsync(Install(pc))).Done);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
    }

    [Theory]
    [InlineData("let go")]
    [InlineData("switched off")]
    [InlineData("not proven")]
    public async Task AFileInUseStopsNothingWhereTheHolderNeedNotOrMayNotBeEnded(string found)
    {
        FakePc pc = await SharingAsync();
        pc.HeldFile = "marker";
        if (found == "switched off") { pc.StartType = "disabled"; }
        if (found == "not proven") { pc.ServiceRecord = null; }
        IReadOnlyList<ElevatedStep> planned = Install(pc).Plan(User());
        if (found == "let go") { pc.HeldFile = null; }
        ElevatedRefusal e = await Assert.ThrowsAsync<ElevatedRefusal>(() => planned[0].Do(CancellationToken.None));
        Assert.Equal(ElevatedWhy.FileInUse, e.Why);
        Assert.Equal(("RUNNING", 0), (pc.ServiceState, pc.Ended.Count));
    }

    [Fact]
    public async Task AHolderThatCannotBeEndedAsksForARestart()
    {
        FakePc pc = await SharingAsync();
        (pc.HeldFile, pc.IgnoresStop, pc.DoesNotClose) = ("marker", true, true);
        ElevatedResult r = await RunAsync(Install(pc));
        Assert.Equal((false, ElevatedRunner.DidNotClose, true), (r.Done, r.Reason, r.Undone));
    }

    /// <summary>These steps cannot be undone, and pressing the button again would not close the program either.</summary>
    [Theory]
    [InlineData("damaged settings")]
    [InlineData("a set-up cut short")]
    public async Task ARepairWhoseProgramCannotBeEndedAsksForARestart(string found)
    {
        FakePc pc = await SharingAsync();
        if (found == "damaged settings") { pc.Folder![SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes("not settings"); }
        else { pc.Unfinished = true; }
        (pc.IgnoresStop, pc.DoesNotClose) = (true, true);
        ElevatedResult r = await RunAsync(Install(pc));
        Assert.Equal((false, ElevatedRunner.DidNotClose, false), (r.Done, r.Reason, r.Undone));
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.DoesNotContain("sc delete", pc.Log);
        pc.PowerBack();   // the restart
        ElevatedResult next = await RunAsync(Install(pc));
        Assert.True(next.Done, next.Reason);
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
    }

    /// <summary>
    /// Windows holds sc.exe up while a program does not answer: that time counts, or a removal's would run out first. Where the program
    /// never ends, sharing stays switched off, by which setup asks for a restart.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARemovalComesToAnEndInTimeWhenTheProgramDoesNotAnswer(bool canBeEnded)
    {
        FakePc pc = await SharingAsync();
        pc.DoesNotClose = !canBeEnded;
        TimeSpan now = TimeSpan.Zero;
        pc.NoAnswer = () => now += SnowflakeService.ReadLimit;   // as long as sc.exe may take
        pc.OnLook = () => now += ServiceProcessEnder.Limit;
        SnowflakeService service = new(pc, Wait, elapsed: () => now);
        Task removal = service.DeleteForGoodAsync(Service, Root, () => true, backIfItStays: true, CancellationToken.None);
        if (canBeEnded)
        {
            await removal;
            Assert.Null(pc.ServiceState);
        }
        else
        {
            _ = await Assert.ThrowsAsync<ElevatedNotClosedException>(() => removal);
            Assert.Equal(("RUNNING", "disabled"), (pc.ServiceState, pc.StartType));
            Assert.Equal(SnowflakeService.EndLooks, pc.Ended.Count);
        }
        Assert.Single(pc.Log, l => l == "sc stop");
        Assert.InRange(now, TimeSpan.Zero, SnowflakeOperations.UninstallRemoval.Waits);

        Task Wait(TimeSpan span, CancellationToken cancel)
        {
            now += span;
            return now <= SnowflakeOperations.UninstallRemoval.Waits ? Task.CompletedTask : throw new TimeoutException();
        }
    }

    /// <summary>
    /// Windows calls a service stopped after 30 seconds without an answer, and ends its program only half a minute later: nothing is taken
    /// away or replaced before that.
    /// </summary>
    [Theory]
    [InlineData("removal")]
    [InlineData("update")]
    [InlineData("setup")]
    public async Task OneThatWindowsEndsLateIsWaitedFor(string run)
    {
        FakePc pc = await SharingAsync();
        (pc.NoAnswer, pc.SaysStopped, pc.LivesOn) = (() => { }, true, 3);
        pc.OnLook = () => Assert.Equal((OldProgram, "STOPPED"), (pc.ProgramInUse, pc.ServiceState));
        SnowflakeRemove remove = Remove(pc);
        ElevatedResult r = run switch
        {
            "removal" => await RunAsync(remove, FakePc.NoArguments),
            "update" => await RunAsync(Update(pc)),
            _ => await RunAsync(Install(pc, byTheInstaller: true)),
        };
        Assert.True(r.Done, r.Reason);
        Assert.True(pc.LivesOn < 0);
        if (run == "removal")
        {
            Assert.Equal((null, null, true), (pc.ServiceState, pc.Folder, remove.AppCanGo));
            return;
        }
        Assert.Equal(FakePc.ExeBytes, pc.ProgramInUse);
        Assert.Equal(("RUNNING", "delayed-auto"), (pc.ServiceState, pc.StartType));
    }

    /// <summary>Nothing is replaced or taken away, the person's choices stay, and no second copy starts beside it.</summary>
    [Theory]
    [InlineData("removal")]
    [InlineData("update")]
    [InlineData("setup")]
    public async Task OneThatNeverEndsThoughWindowsCallsItStoppedKeepsItsFiles(string run)
    {
        FakePc pc = await SharingAsync();
        (pc.NoAnswer, pc.SaysStopped, pc.DoesNotClose) = (() => { }, true, true);
        SnowflakeRemove remove = Remove(pc);
        ElevatedResult r = run switch
        {
            "removal" => await RunAsync(remove, FakePc.NoArguments),
            "update" => await RunAsync(Update(pc)),
            _ => await RunAsync(Install(pc, byTheInstaller: true)),
        };
        Assert.Equal((false, ElevatedRunner.DidNotClose), (r.Done, r.Reason));
        Assert.Equal(OldProgram, pc.ProgramInUse);
        Assert.Equal(run == "removal" ? "disabled" : "delayed-auto", pc.StartType);
        Assert.False(remove.AppCanGo);
        Assert.DoesNotContain("sc delete", pc.Log);
        Assert.DoesNotContain("sc start", pc.Log);
    }

    /// <summary>
    /// Each further stop puts off the moment at which Windows ends the program. One that got lost is sent again once Windows would have
    /// given up on it.
    /// </summary>
    [Theory]
    [InlineData(30, 1)]
    [InlineData(1000, 2)]
    public async Task AProgramThatDoesNotAnswerIsAskedAgainOnlyOnceWindowsGaveUp(int stoppedAfter, int asked)
    {
        FakePc pc = await SharingAsync();
        TimeSpan now = TimeSpan.Zero;
        pc.NoAnswer = () => now += SnowflakeService.ReadLimit;
        await new SnowflakeService(pc, Wait, elapsed: () => now)
            .StopAndEndAsync(Service, Root, () => true, SnowflakeService.StopSeconds, CancellationToken.None);
        Assert.Equal(asked, pc.Log.Count(l => l == "sc stop"));
        Assert.Equal("STOPPED", pc.ServiceState);

        Task Wait(TimeSpan span, CancellationToken cancel)
        {
            now += span;
            if (now.TotalSeconds >= stoppedAfter) { pc.ServiceState = "STOPPED"; }
            return Task.CompletedTask;
        }
    }

    /// <summary>Another app's sharing refuses a new set-up, and does not leave whole sharing of ours broken.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WholeSharingIsMadeAgainBesideAnotherApps(bool whole)
    {
        FakePc pc = await SharingAsync();
        pc.OtherProxies.Add("SomeoneElsesSnowflake");
        (pc.Blocked, pc.Unfinished) = (whole, !whole);
        ElevatedResult r = await RunAsync(Install(pc));
        Assert.Equal((whole, whole ? ElevatedWhy.None : ElevatedWhy.OtherProxy), (r.Done, r.Why));
        Assert.Equal(whole, pc.Log.Contains("sc delete"));
    }
}
