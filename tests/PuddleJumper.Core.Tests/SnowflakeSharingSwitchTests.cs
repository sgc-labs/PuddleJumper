// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;

namespace PuddleJumper.Core.Tests;

/// <summary>
/// The person's Start sharing and Stop sharing in every state of the service: paused, running, not running (with and without a kept stop),
/// switched off in Windows, gone, and closed to this account. No real service is touched: the service here is a stand-in that behaves as the
/// sharing program does (it says Running first, then Paused when it kept a stop).
/// </summary>
public sealed class SnowflakeSharingSwitchTests
{
    private const string Service = "SgcSnowflake";
    private const int Stopped = 1, StartPending = 2, Running = 4, ContinuePending = 5, Paused = 7;

    private static Task<ControlResult> StartAsync(Standin pc, CancellationToken cancel = default) =>
        SnowflakeServiceControl.SwitchSharingAsync(on: true, pc, pc.Send, Service, (_, _) => Task.CompletedTask, cancel);

    private static Task<ControlResult> StopAsync(Standin pc, CancellationToken cancel = default) =>
        SnowflakeServiceControl.SwitchSharingAsync(on: false, pc, pc.Send, Service, (_, _) => Task.CompletedTask, cancel);

    [Fact]
    public async Task StartContinuesAPausedService()
    {
        Standin pc = new(Paused) { StopKept = true };
        Assert.Equal(ControlResult.Done, await StartAsync(pc));
        Assert.Equal(["continue"], pc.Sent);
        Assert.Equal(Running, pc.State);
        Assert.False(pc.StopKept);
    }

    [Fact]
    public async Task StartLeavesARunningServiceAlone()
    {
        Standin pc = new(Running);
        Assert.Equal(ControlResult.Done, await StartAsync(pc));
        Assert.Empty(pc.Sent);
    }

    [Fact]
    public async Task StartStartsAServiceThatIsNotRunning()
    {
        Standin pc = new(Stopped);
        Assert.Equal(ControlResult.Done, await StartAsync(pc));
        Assert.Equal(["start"], pc.Sent);
        Assert.Equal(Running, pc.State);
    }

    [Fact]
    public async Task StartContinuesAServiceThatComesUpStopped()
    {
        Standin pc = new(Stopped) { StopKept = true };   // as the setup program leaves it, or after a Stop and a restart of the PC
        Assert.Equal(ControlResult.Done, await StartAsync(pc));
        Assert.Equal(["start", "continue"], pc.Sent);
        Assert.Equal(Running, pc.State);
        Assert.False(pc.StopKept);
    }

    [Fact]
    public async Task StartIsNotDoneOnTheFirstRunningOfAProgramItStarted()
    {
        // the program says Running, then Paused: the first Running is not yet the answer
        Standin pc = new(Stopped) { StopKept = true, LooksWhileRunningBeforePaused = 1 };
        Assert.Equal(ControlResult.Done, await StartAsync(pc));
        Assert.Equal(["start", "continue"], pc.Sent);
        Assert.False(pc.StopKept);
    }

    [Theory]
    [InlineData(true, Stopped, ServiceRequest.Start)]
    [InlineData(false, Stopped, ServiceRequest.StartStopped)]
    [InlineData(true, Paused, ServiceRequest.Continue)]
    [InlineData(false, Running, ServiceRequest.Pause)]
    [InlineData(true, 0, null)]
    [InlineData(false, 0, null)]
    public async Task AnErrorWithNoResultOfItsOwnIsToldWithWhatWasTried(bool on, int state, object? tried)
    {
        async Task<(ControlResult Result, List<(object?, int)> Told)> Press(int error)
        {
            Standin pc = new(state == 0 ? Running : state) { StartError = error, ControlError = error, StatusError = state == 0 ? error : 0 };
            List<(object?, int)> told = [];
            ControlResult result = await SnowflakeServiceControl.SwitchSharingAsync(
                on, pc, pc.Send, Service, (_, _) => Task.CompletedTask, CancellationToken.None, (request, number) => told.Add((request, number)));
            return (result, told);
        }
        (ControlResult result, List<(object?, int)> told) = await Press(1053);
        Assert.Equal(ControlResult.Failed, result);
        Assert.Equal([(tried, 1053)], told);
        (result, told) = await Press(5);
        Assert.Equal(ControlResult.NotAllowed, result);   // the window says this one
        Assert.Empty(told);
    }

    [Fact]
    public async Task StartSaysWhenTheServiceIsSwitchedOffInWindows()
    {
        Standin pc = new(Stopped) { StartError = 1058 };
        Assert.Equal(ControlResult.SwitchedOff, await StartAsync(pc));
        Assert.Equal(SnowflakeSummary.SwitchedOffLine, SnowflakeServiceControl.Sentence(ControlResult.SwitchedOff));
    }

    [Theory]
    [InlineData(5, ControlResult.NotAllowed)]
    [InlineData(2, ControlResult.ProgramMissing)]
    [InlineData(225, ControlResult.ProgramBlocked)]
    [InlineData(1053, ControlResult.Failed)]
    public async Task StartGivesWindowsAnswerWhenTheStartIsRefused(int error, ControlResult expected)
    {
        Standin pc = new(Stopped) { StartError = error };
        Assert.Equal(expected, await StartAsync(pc));
        Assert.Equal(["start"], pc.Sent);
    }

    [Fact]
    public async Task StartSaysWhenThereIsNoServiceOrWindowsWillNotSay()
    {
        Assert.Equal(ControlResult.NotInstalled, await StartAsync(new Standin(null)));
        Assert.Equal(ControlResult.NotAllowed, await StartAsync(new Standin(Running) { StatusError = 5 }));
    }

    [Fact]
    public async Task AProgramThatEndsAgainAfterItsStartIsAFailure()
    {
        Standin pc = new(Stopped) { EndsAfterStart = true };
        Assert.Equal(ControlResult.Failed, await StartAsync(pc));
        Assert.Equal(["start"], pc.Sent);
    }

    [Fact]
    public async Task AStartThatNeverFinishesIsAFailureAfterTheTimeWindowsGives()
    {
        Standin pc = new(Stopped) { NeverLeavesStartPending = true };
        Assert.Equal(ControlResult.Failed, await StartAsync(pc));
        Assert.Equal(SnowflakeServiceControl.SwitchSteps, pc.Looks);
        Assert.Equal(TimeSpan.FromSeconds(30), SnowflakeServiceControl.SwitchStep * SnowflakeServiceControl.SwitchSteps);
    }

    [Fact]
    public async Task AContinueThatNeverMovesTheServiceIsAStartThatWasNotTaken()
    {
        Standin pc = new(Paused) { StopKept = true, ContinueIgnored = true };
        Assert.Equal(ControlResult.DidNotStart, await StartAsync(pc));
        Assert.Equal(["continue"], pc.Sent);   // sent once, not on every look
        Assert.InRange(pc.Looks, SnowflakeServiceControl.LooksForContinue, SnowflakeServiceControl.LooksForContinue + 1);   // and not told from the first look, which can be from before it was taken
    }

    [Theory]
    [InlineData(Paused)]
    [InlineData(Stopped)]   // as the PC starts, or after an update: it comes up stopped, and then turns the Continue down
    public async Task AProgramThatGoesBackToPausedDidNotStart(int state)
    {
        Standin pc = new(state) { StopKept = true, LooksPendingAfterContinue = 2, ContinueTurnedDown = true };
        Assert.Equal(ControlResult.DidNotStart, await StartAsync(pc));
        Assert.Single(pc.Sent, "continue");
        Assert.True(pc.StopKept);
        Assert.InRange(pc.Looks, 1, 8);   // said as soon as it is known, not after half a minute
    }

    [Theory]
    [InlineData(1)]
    [InlineData(60)]   // 15 seconds on its way
    public async Task ASlowStartIsWaitedForAndIsNotOneThatWasTurnedDown(int looks)
    {
        Standin pc = new(Paused) { StopKept = true, LooksPendingAfterContinue = looks };
        Assert.Equal(ControlResult.Done, await StartAsync(pc));
        Assert.Equal(Running, pc.State);
    }

    [Fact]
    public async Task AStartStillOnItsWayAfterHalfAMinuteIsNeitherAFailureNorSharing()
    {
        Standin pc = new(Paused) { StopKept = true, LooksPendingAfterContinue = 1000 };
        Assert.Equal(ControlResult.Changing, await StartAsync(pc));
        Assert.Equal(SnowflakeServiceControl.SwitchSteps, pc.Looks);
    }

    [Fact]
    public void AStartThatWasNotTakenNeverSaysToTryAgain() => Assert.Equal("Sharing did not start.", SnowflakeServiceControl.Sentence(ControlResult.DidNotStart, ControlAction.Start));

    [Fact]
    public async Task StopPausesARunningService()
    {
        Standin pc = new(Running);
        Assert.Equal(ControlResult.Done, await StopAsync(pc));
        Assert.Equal(["pause"], pc.Sent);
        Assert.Equal(Paused, pc.State);
        Assert.True(pc.StopKept);
    }

    [Fact]
    public async Task StopLeavesAPausedServiceAlone()
    {
        Standin pc = new(Paused) { StopKept = true };
        Assert.Equal(ControlResult.Done, await StopAsync(pc));
        Assert.Empty(pc.Sent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task StopOnAServiceThatIsNotRunningStartsItStopped(int looksWhileRunning)
    {
        // nothing is running to pause, and Windows would start it again by itself: it is started with the argument that keeps the stop
        Standin pc = new(Stopped) { LooksWhileRunningBeforePaused = looksWhileRunning };
        Assert.Equal(ControlResult.Done, await StopAsync(pc));
        Assert.Equal("start stopped", pc.Sent[0]);
        Assert.DoesNotContain("start", pc.Sent);
        Assert.DoesNotContain("continue", pc.Sent);
        Assert.Equal(Paused, pc.State);
        Assert.True(pc.StopKept);
    }

    [Fact]
    public async Task StopOnAServiceSwitchedOffInWindowsSaysSoBecauseNoStopIsKept()
    {
        Standin pc = new(Stopped) { StartError = 1058 };
        Assert.Equal(ControlResult.SwitchedOff, await StopAsync(pc));   // nothing shares, but nothing says it stays stopped once it is switched on again
        Assert.False(pc.StopKept);
    }

    [Theory]
    [InlineData(StartPending, 1)]   // Windows is starting it as the PC starts: Running, then Paused a moment later
    [InlineData(StartPending, 0)]
    [InlineData(Running, 1)]        // the first look lands between its Running and its Paused
    public async Task StartIsNotDoneOnTheFirstRunningOfAProgramSomethingElseStarted(int state, int looksWhileRunning)
    {
        Standin pc = new(state) { StopKept = true, LooksWhileRunningBeforePaused = looksWhileRunning, RunningLooksLeft = state == Running ? looksWhileRunning : -1 };
        Assert.Equal(ControlResult.Done, await StartAsync(pc));
        Assert.Equal(["continue"], pc.Sent);   // it never said sharing had started before the stop was taken away
        Assert.Equal(Running, pc.State);
        Assert.False(pc.StopKept);
    }

    [Fact]
    public async Task ARunningServiceIsLookedAtTwiceBeforeStartSaysItIsSharing()
    {
        Standin pc = new(Running);
        Assert.Equal(ControlResult.Done, await StartAsync(pc));
        Assert.Equal(2, pc.Looks);
    }

    [Fact]
    public async Task APauseSentBetweenStatesIsSentAgain()
    {
        Standin pc = new(Running) { BusyForControls = 2 };
        Assert.Equal(ControlResult.Done, await StopAsync(pc));
        Assert.Equal(["pause", "pause", "pause"], pc.Sent);
        Assert.True(pc.StopKept);
    }

    [Fact]
    public async Task APauseWindowsRefusesGivesItsAnswer()
    {
        Standin pc = new(Running) { ControlError = 5 };
        Assert.Equal(ControlResult.NotAllowed, await StopAsync(pc));
    }

    [Fact]
    public async Task ACancelIsTheCallersToSee()
    {
        using CancellationTokenSource cancel = new();
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => StartAsync(new Standin(Stopped), cancel.Token));
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    public async Task ADisabledServiceIsRecognisedBeforeAPress(int startCode, bool switchedOff)
    {
        Standin pc = new(Stopped) { Configured = new ServiceConfig(@"C:\x.exe", startCode, false) };
        Assert.Equal(switchedOff, await SnowflakeServiceControl.IsSwitchedOffAsync(pc, Service, CancellationToken.None));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AServiceWithoutItsIdentityIsRecognisedBeforeAPress(bool whole)
    {
        Standin pc = new(Stopped) { Configured = new ServiceConfig(@"C:\x.exe", 2, true) { HasIdentity = whole } };
        Assert.Equal(!whole, await SnowflakeServiceControl.HasNoIdentityAsync(pc, Service, CancellationToken.None));
        Assert.False(await SnowflakeServiceControl.HasNoIdentityAsync(new Standin(null), Service, CancellationToken.None));
        Assert.False(await SnowflakeServiceControl.HasNoIdentityAsync(new Standin(Stopped) { StatusError = 5 }, Service, CancellationToken.None));
    }

    [Fact]
    public async Task NotBeingAbleToTellIsNotSwitchedOff()
    {
        Assert.False(await SnowflakeServiceControl.IsSwitchedOffAsync(new Standin(null), Service, CancellationToken.None));
        Assert.False(await SnowflakeServiceControl.IsSwitchedOffAsync(new Standin(Stopped) { StatusError = 5 }, Service, CancellationToken.None));
    }

    [Fact]
    public void TheStartArgumentIsTheSharingProgramsOwn()
    {
        // snowflake\host\choice.go: const startStoppedArg = "stopped"
        Assert.Equal("stopped", ServiceControlCalls.StartStoppedArgument);
        Assert.Contains("startStoppedArg = \"" + ServiceControlCalls.StartStoppedArgument + "\"", File.ReadAllText(Path.Combine(RepoRoot(), "snowflake", "host", "choice.go")), StringComparison.Ordinal);
    }

    private static string RepoRoot()
    {
        DirectoryInfo? d = new(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "PuddleJumper.sln"))) { d = d.Parent; }
        return d?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    /// <summary>A service that behaves as the sharing program does.</summary>
    private sealed class Standin(int? state) : IServiceQuery
    {
        private int _runningLooksLeft = -1;
        private int _busyLeft = -1;

        public int? State { get; private set; } = state;

        public bool StopKept { get; set; }

        public List<string> Sent { get; } = [];

        public int Looks { get; private set; }

        public int StartError { get; init; }

        public int ControlError { get; init; }

        public int StatusError { get; init; }

        public bool EndsAfterStart { get; init; }

        public bool NeverLeavesStartPending { get; init; }

        public bool ContinueIgnored { get; init; }

        /// <summary>How many looks show the service on its way after a Continue.</summary>
        public int LooksPendingAfterContinue { get; init; }

        /// <summary>The program goes back to Paused, as after a settings reset.</summary>
        public bool ContinueTurnedDown { get; init; }

        private int _pendingLooksLeft;

        /// <summary>How many looks show Running before a program that kept a stop shows Paused.</summary>
        public int LooksWhileRunningBeforePaused { get; init; }

        /// <summary>For a service that is Running at the first look: how many looks show Running before it shows Paused (-1: it stays Running).</summary>
        public int RunningLooksLeft { init => _runningLooksLeft = value; }

        /// <summary>How many controls are answered "cannot accept a control now" (1061) first.</summary>
        public int BusyForControls { get; init; }

        public ServiceConfig? Configured { get; init; }

        public ServiceStatus? Status(string name)
        {
            Looks++;
            if (StatusError != 0) { throw new Win32Exception(StatusError); }
            if (State is null) { return null; }
            int shown = State.Value;
            if (shown == StartPending && !NeverLeavesStartPending)
            {
                if (EndsAfterStart) { State = Stopped; }
                else if (StopKept && LooksWhileRunningBeforePaused == 0) { State = Paused; }
                else
                {
                    State = Running;
                    _runningLooksLeft = StopKept ? LooksWhileRunningBeforePaused : -1;
                }
            }
            else if (shown == ContinuePending && --_pendingLooksLeft <= 0) { State = ContinueTurnedDown ? Paused : Running; }
            else if (shown == Running && _runningLooksLeft > 0 && --_runningLooksLeft == 0)
            {
                State = Paused;
            }
            return new ServiceStatus(shown, shown is Running or Paused ? 4321 : 0);
        }

        public ServiceConfig? Config(string name) => StatusError != 0 ? throw new Win32Exception(StatusError) : Configured;

        public int Send(string service, ServiceRequest request)
        {
            Sent.Add(request switch { ServiceRequest.Start => "start", ServiceRequest.StartStopped => "start stopped", ServiceRequest.Pause => "pause", _ => "continue" });
            if (request is ServiceRequest.Start or ServiceRequest.StartStopped)
            {
                if (StartError != 0) { return StartError; }
                if (State != Stopped) { return 1056; }
                StopKept |= request == ServiceRequest.StartStopped;
                State = StartPending;
                return 0;
            }
            if (ControlError != 0) { return ControlError; }
            if (_busyLeft < 0) { _busyLeft = BusyForControls; }
            if (_busyLeft > 0) { _busyLeft--; return 1061; }
            if (State is not (Running or Paused)) { return State == Stopped ? 1062 : 1061; }
            if (request == ServiceRequest.Pause) { StopKept = true; State = Paused; _runningLooksLeft = -1; }
            else if (!ContinueIgnored)
            {
                StopKept &= ContinueTurnedDown;
                _runningLooksLeft = -1;
                _pendingLooksLeft = LooksPendingAfterContinue;
                State = LooksPendingAfterContinue > 0 ? ContinuePending : ContinueTurnedDown ? Paused : Running;
            }
            return 0;
        }
    }
}
