// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Core;
using Sgc.Shell;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What the main window says about sharing between a press and its answer: "Starting up" from the Start press (#288), the real reason a run of the helper did not
/// finish kept after the progress window is closed (#259), the tray's Switch sharing on reaching the helper (#236), and a newer sharing program said on the main
/// window with its button, and in Settings away from the Remove buttons (#289).
/// </summary>
public sealed class MainWindowStatusTests
{
    private static readonly DateTimeOffset Taken = new(2026, 12, 2, 9, 5, 7, TimeSpan.Zero);

    private static SnowflakeReading Reading(ProxyState state = ProxyState.Running) => new()
    {
        State = state,
        ClientsNow = 3,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
    };

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private static void Poll(PjWindow w)
    {
        Task poll = w.PollAsync();
        Assert.True(Sta.Until(() => poll.IsCompleted));
        poll.GetAwaiter().GetResult();
    }

    private static void Wait(Task task)
    {
        Assert.True(Sta.Until(() => task.IsCompleted));
        task.GetAwaiter().GetResult();
    }

    private static int Words(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

    // ---- #288: "Starting up" from the press, not two seconds after it ----

    /// <summary>A window that polls with answers of its own (no reading, and Windows saying the service is there and stopped), on a clock of its own.</summary>
    private static (PjWindow Window, Action<TimeSpan> Pass) Stopped(Func<ControlAction, CancellationToken, Task<ControlResult>> run)
    {
        Sta.UseDispatcherContext();
        DateTimeOffset now = Taken;
        var w = new PjWindow
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(ControlResult.NotRunning),
            Clock = () => now,
            Settle = TimeSpan.Zero,
            RunAction = run,
        };
        return (w, by => now += by);
    }

    [Fact]
    public void StartSharingSaysStartingUpFromThePressWhileWindowsIsStillTakingIt() => Sta.Run(() =>
    {
        TaskCompletionSource<ControlResult> held = new();   // sc.exe has not answered yet
        (PjWindow w, Action<TimeSpan> pass) = Stopped((_, _) => held.Task);
        Poll(w);
        Assert.Equal("Not running", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        Click(w.AAction);
        Assert.Equal("Starting up", w.AHero.Headline);              // at once: not "Not running" while Windows is starting the service
        Assert.Equal(Visibility.Collapsed, w.AAction.Visibility);   // and nothing to press twice
        pass(TimeSpan.FromSeconds(5));
        Poll(w);                                                    // a poll meanwhile, and Windows asked again: still "stopped", as it read before it took the press
        Assert.Equal("Starting up", w.AHero.Headline);
        held.SetResult(ControlResult.Done);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Starting up", w.AHero.Headline);
        w.Close();
    });

    [Theory]
    [InlineData(ControlResult.Failed)]
    [InlineData(ControlResult.NotAllowed)]
    [InlineData(ControlResult.Refused)]
    public void AStartThatWindowsDoesNotTakePutsBackWhatWasShownAndSaysWhy(ControlResult result) => Sta.Run(() =>
    {
        TaskCompletionSource<ControlResult> held = new();
        (PjWindow w, _) = Stopped((_, _) => held.Task);
        Poll(w);
        Click(w.AAction);
        Assert.Equal("Starting up", w.AHero.Headline);
        held.SetResult(result);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Not running", w.AHero.Headline);              // no "Starting up" left behind for a press that was not taken
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        Assert.Equal(SnowflakeServiceControl.Sentence(result), w.AHero.Line);   // and what the press came to stays on the line
        w.Close();
    });

    [Fact]
    public void AStartThatThrowsLeavesNoStartingUpBehind() => Sta.Run(() =>
    {
        (PjWindow w, _) = Stopped((_, _) => throw new InvalidOperationException("sc.exe"));
        Poll(w);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Not running", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Failed), w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void TheTraySharesTheStartingUpOfAPressInTheWindow() => Sta.Run(() =>
    {
        TaskCompletionSource<ControlResult> held = new();
        ProxyStatus status = new();
        List<string> seen = [];
        status.Changed += v => seen.Add(v.Summary.Headline);
        Sta.UseDispatcherContext();
        var w = new PjWindow(status) { RunAction = (_, _) => held.Task, Settle = TimeSpan.Zero, Probe = _ => Task.FromResult(ControlResult.Done), Read = _ => Task.FromResult<SnowflakeReading?>(null) };
        w.ApplyView(status.Show(null, Taken));
        Click(w.AAction);
        Assert.Equal("Starting up", seen[^1]);                       // what the tray draws from
        Assert.Equal(ControlAction.None, status.Current!.Action);   // so the tray's Start is turned away meanwhile
        held.SetResult(ControlResult.Failed);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(ControlAction.Start, status.Current!.Action);  // and given back when the press was not taken
        w.Close();
    });

    // ---- #259: the reason a run of the helper did not finish is kept in the main window ----

    private static ElevatedOutcome Failed(string reason, bool undone) => new(new ElevatedResult(false, reason, undone), Declined: false);

    /// <summary>Every sentence a Set up or Switch on that did not finish can come back with: the helper's refusals, the runner's and the launcher's.</summary>
    public static TheoryData<string, bool> RealReasons()
    {
        TheoryData<string, bool> data = [];
        foreach (ElevatedWhy why in ElevatedReasons.All) { data.Add(ElevatedReasons.Say(why), true); }
        data.Add(ElevatedRunner.NotUnderstood, true);
        data.Add(ElevatedRunner.PutBack, true);
        data.Add(ElevatedRunner.Stopped, true);
        data.Add(ElevatedRunner.NotAllPutBack, false);
        data.Add(ElevatedRunner.StoppedNotAllPutBack, false);
        data.Add(ElevatedRunner.CouldNotGoAhead, true);
        data.Add(ElevatedRunner.CouldNotFinish, false);
        data.Add(ElevatedLauncher.NotProtected, true);
        data.Add(ElevatedLauncher.NotProtectedButInstalled, true);
        data.Add(ElevatedLauncher.NeedsAdministrator, true);
        data.Add(ElevatedLauncher.NoAnswer, true);
        data.Add(ElevatedLauncher.NotTheHelper, true);
        data.Add(ElevatedLauncher.LostTouch, false);
        data.Add(ElevatedFlow.DidNotFinish, false);
        return data;
    }

    [Theory]
    [MemberData(nameof(RealReasons))]
    public void EveryRealReasonASetUpCanFailWithIsKeptBehindLearnMoreWithAShortTrueLine(string reason, bool undone) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { Read = _ => Task.FromResult<SnowflakeReading?>(null), Probe = _ => Task.FromResult(ControlResult.NotInstalled), Settle = TimeSpan.Zero, CheckTor = () => null, ConfirmSetUp = () => true, RunSetUp = _ => Task.FromResult(Failed(reason, undone)) };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Not set up yet", w.AHero.Headline);
        Assert.InRange(Words(w.AHero.Line), 1, 8);                                     // a line
        Assert.Equal(undone ? PjWindow.DidNotFinishNothingChanged : PjWindow.DidNotFinishTryAgain, w.AHero.Line);
        Assert.Equal(Visibility.Visible, w.ALearn.Visibility);
        Assert.StartsWith(reason, w.ADetails.Text, StringComparison.Ordinal);          // the whole reason, first, where the person can read it again
        Assert.Contains(SnowflakeSummary.NotSetUp.More, w.ADetails.Text, StringComparison.Ordinal);   // and what Learn more says of the state is still there
        w.Close();
    });

    [Fact]
    public void TheReasonOutlastsTheProgressWindowAndGoesAMinuteAfterItIsClosed() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        TaskCompletionSource closed = new();   // the progress window, which shows how the run ended, is still open
        string reason = ElevatedReasons.Say(ElevatedWhy.Busy);
        var w = new PjWindow
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Read = _ => Task.FromResult<SnowflakeReading?>(Reading(ProxyState.Off)),
            Settle = TimeSpan.Zero,
            RunSwitchOn = _ => Task.FromResult(Failed(reason, undone: true)),
            ProgressClosed = () => closed.Task,
        };
        w.Apply(Reading(ProxyState.Off), Taken);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(PjWindow.DidNotFinishNothingChanged, w.AHero.Line);
        w.Apply(Reading(ProxyState.Off), DateTimeOffset.Now.AddMinutes(5));            // read for five minutes on the progress window
        Assert.Equal(PjWindow.DidNotFinishNothingChanged, w.AHero.Line);                 // and still here
        Assert.StartsWith(reason, w.ADetails.Text, StringComparison.Ordinal);
        closed.SetResult();
        _ = Sta.Until(() => false, TimeSpan.FromMilliseconds(200));                       // the window hears of it on its own thread
        w.Apply(Reading(ProxyState.Off), DateTimeOffset.Now.AddSeconds(40));
        Assert.Equal(PjWindow.DidNotFinishNothingChanged, w.AHero.Line);                 // a minute from the close, so it can be read again
        Assert.StartsWith(reason, w.ADetails.Text, StringComparison.Ordinal);
        w.Apply(Reading(ProxyState.Off), DateTimeOffset.Now.AddMinutes(2));
        Assert.Equal(SnowflakeSummary.Of(Reading(ProxyState.Off)).Line, w.AHero.Line);   // then the state's own line
        Assert.DoesNotContain(reason, w.ADetails.Text, StringComparison.Ordinal);        // and Learn more is the state's own again
        w.Close();
    });

    [Fact]
    public void TheReasonGoesAtOnceWhenTheStateItWasAboutChanges() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string reason = ElevatedReasons.Say(ElevatedWhy.ProxyBusy);
        var w = new PjWindow { Read = _ => Task.FromResult<SnowflakeReading?>(Reading(ProxyState.Off)), Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, RunSwitchOn = _ => Task.FromResult(Failed(reason, undone: true)), ProgressClosed = () => new TaskCompletionSource().Task };
        w.Apply(Reading(ProxyState.Off), Taken);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.StartsWith(reason, w.ADetails.Text, StringComparison.Ordinal);
        w.Apply(Reading(), DateTimeOffset.Now);                                           // sharing came back on by itself
        Assert.Equal("Helping 3 people", w.AHero.Headline);
        Assert.DoesNotContain(reason, w.ADetails.Text, StringComparison.Ordinal);
        w.Close();
    });

    // ---- #236: the tray's Switch sharing on reaches the helper's switch-on, through the real forwarding ----

    [Fact]
    public void TheTraysSwitchSharingOnReachesTheHelpersSwitchOnThroughTheRealWindowHost() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0;
        var w = new PjWindow { Read = _ => Task.FromResult<SnowflakeReading?>(Reading(ProxyState.Off)), Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, RunSwitchOn = _ => { runs++; return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, false), false)); } };
        w.Apply(Reading(ProxyState.Off), Taken);
        new MainWindowHost(w).SwitchOn();                                                 // what AppShell calls for the tray's entry
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        Assert.Equal(1, runs);
        w.Close();
    });

    [Fact]
    public void EveryTrayEntryHasItsOwnHelpAndSwitchSharingOnSaysWindowsAsksFirst()
    {
        TrayCommand[] all = Enum.GetValues<TrayCommand>();
        Assert.Equal(all.Length, all.Select(ShellTrayIcon.HelpFor).Distinct().Count());   // none falls through to another's (Close's) words
        Assert.Equal("Switches sharing on again. Windows asks your permission first.", ShellTrayIcon.HelpFor(TrayCommand.SwitchOn));
    }
}
