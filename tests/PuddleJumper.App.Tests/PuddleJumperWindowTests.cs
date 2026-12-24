// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper's main window shows what the proxy says, never more or less. Built, never shown.</summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed class PuddleJumperWindowTests
{
    private static readonly DateTimeOffset Taken = new(2026, 12, 2, 9, 5, 7, TimeSpan.Zero);

    private static SnowflakeReading Reading(ProxyState state = ProxyState.Running) => new()
    {
        State = state,
        ClientsNow = 3,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
        DayKB = 350,
        PeriodKB = 4600,
        DayConnections = 5,
        PeriodConnections = 41,
        Version = "0.9.0",
    };

    [Fact]
    public void ABuiltWindowIsLookingUntilItHasAnAnswer() => Sta.Run(() =>
    {
        var w = new PjWindow();
        Assert.Equal("Checking…", w.AHero.Headline);   // not "not running": nothing has been asked yet
        Assert.Empty(w.AHero.Line);
        Assert.Equal(Visibility.Collapsed, w.AFigures.Visibility);
        Assert.True(w.AHero.Checking);   // the shape-less ring (DESIGN_SYSTEM section 12), not the shape of a pause
        w.Apply(new SnowflakeReading { State = ProxyState.Running, NatType = "open", BrokerOk = true, BridgeOk = true }, Taken);
        Assert.False(w.AHero.Checking);   // an answer shows its state's shape again
        Assert.Equal(SummaryLevel.Good, w.AHero.Level);
        w.Close();
    });

    // ---- a person who opens the window by hand while sharing is stopped or slow to answer: the window path, polled as it polls ----

    /// <summary>A window that polls with an answer of its own and a clock of its own: nothing real is asked.</summary>
    private static (PjWindow Window, Func<DateTimeOffset> Now, Action<TimeSpan> Pass) Polling(ControlResult probed, ProxyStatus? status = null, Func<SnowflakeReading?>? answer = null)
    {
        Sta.UseDispatcherContext();
        DateTimeOffset now = Taken;
        var w = new PjWindow(status ?? new ProxyStatus())
        {
            Read = _ => Task.FromResult(answer?.Invoke()),
            Probe = _ => Task.FromResult(probed),
            Clock = () => now,
            Settle = TimeSpan.Zero,
        };
        return (w, () => now, by => now += by);
    }

    private static void Poll(PjWindow w)
    {
        Task poll = w.PollAsync();
        Assert.True(Sta.Until(() => poll.IsCompleted));
        poll.GetAwaiter().GetResult();
    }

    [Fact]
    public void StoppedSharingOffersStartAtFirstLook() => Sta.Run(() =>
    {
        (PjWindow w, _, _) = Polling(ControlResult.NotRunning);   // Windows: the service is there and stopped
        Poll(w);
        Assert.Equal("Not running", w.AHero.Headline);            // not "Checking…", whose "It will be a moment." would not be true
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(System.Windows.Visibility.Visible, w.AAction.Visibility);
        Assert.Equal(System.Windows.Visibility.Visible, w.ASettings.Visibility);
        w.Close();
    });

    [Fact]
    public void DelayedStartSaysStartingSoonThenNotRunning() => Sta.Run(() =>
    {
        bool soon = true;
        (PjWindow w, _, Action<TimeSpan> pass) = Polling(ControlResult.NotRunning);   // Windows: stopped, waiting for its delayed start
        w.Details = (_, _) => Task.FromResult(new ServiceDetails(StartsSoon: soon));
        Poll(w);
        Assert.Equal("Starting soon", w.AHero.Headline);
        Assert.Equal("Windows will start sharing soon.", w.AHero.Line);
        Assert.Equal("Start sharing now", w.AAction.Content);                             // for a person who does not want to wait
        Assert.Equal("Start sharing now", System.Windows.Automation.AutomationProperties.GetName(w.AAction));
        Assert.Equal(System.Windows.Visibility.Visible, w.AAction.Visibility);
        soon = false;                                                                      // minutes on, and still stopped
        pass(TimeSpan.FromMinutes(6));
        Poll(w);
        Assert.Equal("Not running", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);                                 // nothing starts it by itself now
        Assert.Equal("Start sharing", System.Windows.Automation.AutomationProperties.GetName(w.AAction));
        w.Close();
    });

    [Fact]
    public void SilentSharingChecksThenOffersStartThenNotRunning() => Sta.Run(() =>
    {
        (PjWindow w, _, Action<TimeSpan> pass) = Polling(ControlResult.Failed);   // Windows gives no answer either
        Poll(w);
        Assert.Equal("Checking…", w.AHero.Headline);
        Assert.Equal(System.Windows.Visibility.Hidden, w.AAction.Visibility);   // nothing to press while it is only a moment
        pass(TimeSpan.FromSeconds(10));
        Poll(w);
        Assert.Equal("Checking…", w.AHero.Headline);
        pass(TimeSpan.FromSeconds(10));                                            // twenty seconds on
        Poll(w);
        Assert.Equal("Sharing is not ready yet", w.AHero.Headline);
        Assert.Equal("Wait a minute, or press Start sharing.", w.AHero.Line);
        Assert.Equal("Start sharing", w.AAction.Content);                          // the button the person was missing
        Assert.Contains((string)w.AAction.Content, w.AHero.Line, StringComparison.Ordinal);   // and the line names it by the name it has
        Assert.Equal(System.Windows.Visibility.Visible, w.AAction.Visibility);
        Assert.True(w.AAction.IsEnabled);
        Assert.Equal("Start sharing", System.Windows.Automation.AutomationProperties.GetName(w.AAction));
        Assert.Equal(System.Windows.Visibility.Visible, w.ASettings.Visibility);
        pass(TimeSpan.FromMinutes(3));
        Poll(w);
        Assert.Equal("Not running", w.AHero.Headline);
        w.Close();
    });

    [Fact]
    public void SharingUpButSilentOffersNoStartThenStatusUnreadable() => Sta.Run(() =>
    {
        (PjWindow w, _, Action<TimeSpan> pass) = Polling(ControlResult.Done);   // Windows: the service is there and not stopped, yet nothing answers
        Poll(w);
        Assert.Equal("Checking…", w.AHero.Headline);
        pass(TimeSpan.FromSeconds(20));
        Poll(w);
        Assert.Equal("Sharing is not ready yet", w.AHero.Headline);
        Assert.Equal("Wait a minute.", w.AHero.Line);
        Assert.Equal(System.Windows.Visibility.Hidden, w.AAction.Visibility);   // Windows says it is up: nothing for Start to do, and the tray offers none
        pass(TimeSpan.FromMinutes(3));
        Poll(w);
        Assert.Equal("Cannot check sharing", w.AHero.Headline);                            // the grace is over: Windows says it runs, so it is not "Not running"
        Assert.Equal("Stop sharing", w.AAction.Content);                                              // it may still be sharing: Stop is how to be sure it is not
        Assert.Equal(System.Windows.Visibility.Visible, w.AAction.Visibility);
        w.Close();
    });

    [Fact]
    public void StoppingUnreadableSharingOffersStart() => Sta.Run(() =>
    {
        (PjWindow w, _, Action<TimeSpan> pass) = Polling(ControlResult.Done);
        ControlAction? ran = null;
        w.RunAction = (action, _) => { ran = action; w.Probe = _ => Task.FromResult(ControlResult.Paused); return Task.FromResult(ControlResult.Done); };
        Poll(w);
        pass(TimeSpan.FromMinutes(4));
        Poll(w);
        Assert.Equal("Cannot check sharing", w.AHero.Headline);
        w.AAction.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(Sta.Until(() => w.AHero.Headline == "Stopped"));
        Assert.Equal(ControlAction.Stop, ran);
        Assert.Equal("Start sharing", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void StoppedSharingOffersStartThoughSilent() => Sta.Run(() =>
    {
        (PjWindow w, _, Action<TimeSpan> pass) = Polling(ControlResult.Paused);
        ControlAction? ran = null;
        w.RunAction = (action, _) => { ran = action; w.Probe = _ => Task.FromResult(ControlResult.Done); return Task.FromResult(ControlResult.Done); };   // Start answers once sharing is on
        Poll(w);
        Assert.Equal("Stopped", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(System.Windows.Visibility.Visible, w.AAction.Visibility);
        w.AAction.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(Sta.Until(() => w.AHero.Headline != "Stopped"));
        Assert.Equal(ControlAction.Start, ran);
        Assert.Equal(System.Windows.Visibility.Hidden, w.AAction.Visibility);
        w.Probe = _ => Task.FromResult(ControlResult.Paused);   // someone else stopped it
        pass(TimeSpan.FromMinutes(1));
        Poll(w);
        Assert.Equal("Stopped", w.AHero.Headline);                                  // Windows is asked again, and says so
        w.Close();
    });

    [Fact]
    public void StartWhileStartingDoesNotSayDidNotStayOn() => Sta.Run(() =>
    {
        (PjWindow w, Func<DateTimeOffset> now, Action<TimeSpan> pass) = Polling(ControlResult.Done);   // Windows: START_PENDING or RUNNING, yet nothing answers
        Poll(w);
        pass(TimeSpan.FromSeconds(20));
        Poll(w);
        Assert.Equal("Sharing is not ready yet", w.AHero.Headline);
        int asked = 0;
        w.Probe = _ => { asked++; return Task.FromResult(ControlResult.Done); };
        w.NoteStartAccepted(now());                                      // sc start said 1056 (already starting): accepted
        pass(TimeSpan.FromSeconds(5));
        Poll(w);                                                        // Windows is asked at once after a press, not thirty seconds on
        Assert.Equal(1, asked);
        Assert.Equal("Starting up", w.AHero.Headline);
        pass(TimeSpan.FromSeconds(40));                                 // past the thirty seconds that used to end it
        Poll(w);
        Assert.Equal("Starting up", w.AHero.Headline);
        Assert.NotEqual("Did not stay on", w.AHero.Headline);
        Assert.Equal(System.Windows.Visibility.Hidden, w.AAction.Visibility);
        pass(TimeSpan.FromMinutes(3));
        Poll(w);
        Assert.Equal("Cannot check sharing", w.AHero.Headline);                // up for three minutes and silent: it runs and cannot be checked
        Assert.Equal("Stop sharing", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void StartThatStopsAgainSaysDidNotStayOn() => Sta.Run(() =>
    {
        (PjWindow w, Func<DateTimeOffset> now, Action<TimeSpan> pass) = Polling(ControlResult.Done);
        Poll(w);
        w.NoteStartAccepted(now());
        w.Probe = _ => Task.FromResult(ControlResult.NotRunning);       // it started and stopped again
        pass(TimeSpan.FromSeconds(31));
        Poll(w);
        Assert.Equal("Did not stay on", w.AHero.Headline);
        w.Close();
    });

    [Fact]
    public void NotRunningClearsOnceWindowsStartsIt() => Sta.Run(() =>
    {
        SnowflakeReading? answer = null;
        (PjWindow w, _, Action<TimeSpan> pass) = Polling(ControlResult.NotRunning, answer: () => answer);   // a delayed-start service: stopped until its delay is over
        Poll(w);
        Assert.Equal("Not running", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        w.Probe = _ => Task.FromResult(ControlResult.Done);             // Windows has begun to start it
        pass(TimeSpan.FromSeconds(5));                                  // one poll on, not thirty seconds
        Poll(w);
        Assert.Equal("Checking…", w.AHero.Headline);
        Assert.Equal(System.Windows.Visibility.Hidden, w.AAction.Visibility);
        w.Probe = _ => Task.FromResult(ControlResult.NotRunning);
        pass(TimeSpan.FromSeconds(31));
        Poll(w);
        Assert.Equal("Not running", w.AHero.Headline);
        answer = Reading();
        pass(TimeSpan.FromSeconds(5));
        Poll(w);
        Assert.Equal("Helping 3 people", w.AHero.Headline);
        w.Close();
    });

    [Fact]
    public void EarlyStoppedServiceMayStartByItself() => Sta.Run(() =>
    {
        (PjWindow w, _, _) = Polling(ControlResult.NotRunning);
        Poll(w);
        Assert.Contains("may start by itself", w.ADetails.Text, StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void ScreenReaderHearsNotReadyAsNotHelping() => Sta.Run(() =>
    {
        (PjWindow w, _, Action<TimeSpan> pass) = Polling(ControlResult.Failed);
        Poll(w);
        pass(TimeSpan.FromSeconds(20));
        Poll(w);
        System.Windows.Automation.Peers.AutomationPeer peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AHero)!;
        Assert.Contains("Sharing is not ready yet", peer.GetName(), StringComparison.Ordinal);
        Assert.Contains("Wait a minute, or press Start sharing.", peer.GetName(), StringComparison.Ordinal);
        Assert.Equal("Not helping right now", peer.GetItemStatus());   // no longer only "Checking", and true: nobody is being helped
        w.Close();
    });

    [Fact]
    public void WindowsPatienceDoesNotReachTheTray() => Sta.Run(() =>
    {
        ProxyStatus shared = new();
        List<ProxyView> trayHeard = [];
        shared.Changed += trayHeard.Add;
        (PjWindow w, _, Action<TimeSpan> pass) = Polling(ControlResult.Done, shared);
        _ = shared.ShowLooking(Taken);                 // what the tray does when the app starts
        int before = trayHeard.Count;
        Poll(w);
        pass(TimeSpan.FromSeconds(20));
        Poll(w);
        Assert.Equal("Sharing is not ready yet", w.AHero.Headline);
        Assert.Equal(before, trayHeard.Count);          // the tray was told nothing
        Assert.Equal("Checking…", shared.Current!.Summary.Headline);
        Assert.Equal(ControlAction.None, shared.Current.Action);   // so the tray still offers nothing to press
        w.Close();
    });

    [Fact]
    public void NoSharingOffersStartAndTheAnswerReplacesTheText() => Sta.Run(() =>
    {
        (PjWindow none, _, _) = Polling(ControlResult.NotInstalled);
        Poll(none);
        Assert.Equal("Ready to start", none.AHero.Headline);
        Assert.Equal("Start sharing", none.AAction.Content);
        none.Close();
        SnowflakeReading? answer = null;
        (PjWindow w, _, Action<TimeSpan> pass) = Polling(ControlResult.Done, answer: () => answer);
        Poll(w);
        pass(TimeSpan.FromSeconds(20));
        Poll(w);
        Assert.Equal("Sharing is not ready yet", w.AHero.Headline);
        answer = Reading();
        Poll(w);
        Assert.Equal("Helping 3 people", w.AHero.Headline);   // what the proxy says replaces it
        Assert.Equal("Stop sharing", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void TrayPutRightWhileBusySaysStillWorking() => Sta.Run(() =>
    {
        TaskCompletionSource<ControlResult> held = new();
        int runs = 0;
        var w = ButtonWindow((_, _) => held.Task);
        w.RunPutRight = (_, _) => { runs++; return Task.FromResult(Outcome(done: true)); };
        Click(w);                                        // Stop is working
        Assert.True(w.IsActing);
        Task chosen = w.PutRightFromTrayAsync();         // the tray's Start sharing (where something has to be put right first), meanwhile
        Assert.True(chosen.IsCompleted);
        Assert.Equal(PjWindow.StillWorking, w.AHero.Line);   // said, not dropped in silence: the person is told to try again
        Assert.Equal(0, runs);                               // and nothing else was started
        Assert.InRange(PjWindow.StillWorking.Split(' ').Length, 1, 8);
        held.SetResult(ControlResult.Done);
        Assert.True(Sta.Until(() => !w.IsActing));
        w.Close();
    });

    [Theory]
    [InlineData("en-US")]
    [InlineData("en-AU")]
    [InlineData("de-DE")]
    public void UpdatedTimeShowsTheLocalMinuteNoSeconds(string culture) => Sta.Run(() =>
    {
        System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(culture);
        try
        {
            var w = new PjWindow();
            // a reading taken at 10:42 and 37 seconds, local time: this PC's offset on that day, not today's (a zone with summer time has another one in June)
            DateTime day = new(2026, 12, 2, 10, 42, 37, DateTimeKind.Unspecified);
            DateTimeOffset local = new(day, TimeZoneInfo.Local.GetUtcOffset(day));
            w.Apply(Reading(), local);
            Assert.StartsWith("Checked ", w.AUpdated.Text, StringComparison.Ordinal);
            Assert.Matches(@"(10|22):42", w.AUpdated.Text);          // the minute, in a 12-hour or a 24-hour clock
            Assert.DoesNotMatch(@":\d\d:\d\d", w.AUpdated.Text);   // never "10:42:37"
            w.Close();
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    });

    [Fact]
    public void ARunningProxyShowsHelpingTheTwoTilesAndLearnMore() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        Assert.Equal("Helping 3 people", w.AHero.Headline);
        Assert.Equal("Sharing is working.", w.AHero.Line);
        Assert.Equal(SummaryLevel.Good, w.AHero.Level);
        Assert.Equal(Visibility.Visible, w.AFigures.Visibility);
        Assert.True(System.Windows.Controls.Grid.GetIsSharedSizeScope(w.AFigures), "the two tiles share their row heights, so their figures stand level");
        Assert.Equal("Connections today", w.AToday.Header);
        Assert.Equal("8", w.AToday.Content);                 // 5 ended and the 3 people connected now: never fewer than the headline
        Assert.Equal("350 KB data used", w.AToday.Detail);
        Assert.Equal("8 connections today, 350 KB data used", AutomationProperties.GetName(w.AToday));
        Assert.Equal("Connections this month", w.ASince.Header);   // counting from the period start, which is the month
        Assert.Equal("44", w.ASince.Content);
        Assert.Equal(Visibility.Visible, w.ALearn.Visibility);
        Assert.False(w.ALearn.IsExpanded);   // closed until the person opens it
        Assert.Equal(SnowflakeSummary.WorkingMore, w.ADetails.Text);
        Assert.StartsWith("Checked ", w.AUpdated.Text, StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void NoAnswerShowsTheProblemItsNextStepAndNoFigures() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        w.Apply(null, Taken);
        Assert.Equal("Not running", w.AHero.Headline);
        Assert.Equal("Press Start sharing.", w.AHero.Line);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(Visibility.Collapsed, w.AFigures.Visibility);
        Assert.Equal(SummaryLevel.Problem, w.AHero.Level);
        w.Close();
    });

    [Theory]
    [InlineData(ProxyState.PausedByUser, SummaryLevel.Paused, "Not helping right now")]
    [InlineData(ProxyState.PausedOnBattery, SummaryLevel.Paused, "Not helping right now")]
    [InlineData(ProxyState.PausedOnMetered, SummaryLevel.Paused, "Not helping right now")]
    [InlineData(ProxyState.Error, SummaryLevel.Problem, "Not working")]
    public void EachStateGivesAScreenReaderItsLevel(ProxyState state, SummaryLevel level, string name) => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(state), Taken);
        Assert.Equal(level, w.AHero.Level);
        Assert.Equal(name, System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(w.AHero).GetItemStatus());
        w.Close();
    });

    [Fact]
    public void TheHeroChangesLevelWithTheState() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        Assert.Equal(SummaryLevel.Good, w.AHero.Level);
        Assert.True(w.AHero.Breathes);   // the halo breathes only while it is working
        w.Apply(Reading(ProxyState.Error), Taken);
        Assert.Equal(SummaryLevel.Problem, w.AHero.Level);
        Assert.False(w.AHero.Breathes);
        w.Close();
    });

    [Theory]
    [InlineData(ProxyState.Running, "Stop sharing")]
    [InlineData(ProxyState.Starting, "Stop sharing")]
    [InlineData(ProxyState.PausedByUser, "Start sharing")]
    [InlineData(ProxyState.PausedOnBattery, "Stop sharing")]   // it goes on by itself, so stopping it is still a choice to make
    [InlineData(ProxyState.PausedOnMetered, "Stop sharing")]
    [InlineData(ProxyState.PausedByCap, "Stop sharing")]
    [InlineData(ProxyState.PausedUntilSaved, "Stop sharing")]
    [InlineData(ProxyState.PausedForLostTotals, "Start sharing")]
    [InlineData(ProxyState.Off, "Start sharing")]
    [InlineData(ProxyState.Error, "Stop sharing")]   // it is on, and tries again by itself
    public void TheButtonOffersWhatThePersonCanDoInThatState(ProxyState state, string label) => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(state), Taken);
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        Assert.Equal(label, w.AAction.Content);
        Assert.True(w.AAction.IsEnabled);
        w.Close();
    });

    [Fact]
    public void WithNoAnswerTheButtonStartsTheProxy() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        Assert.Equal("Stop sharing", w.AAction.Content);
        w.Apply(null, Taken);
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        Assert.Equal("Start sharing", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void AcceptedStartSaysStartingUpThenDidNotStayOn() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.NoteStartAccepted(Taken);
        w.Apply(null, Taken.AddSeconds(5));
        Assert.Equal("Starting up", w.AHero.Headline);
        Assert.Equal(Visibility.Hidden, w.AAction.Visibility);
        w.Apply(null, Taken.AddSeconds(31));
        Assert.Equal("Did not stay on", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        w.Apply(Reading(), Taken.AddSeconds(40));
        w.Apply(null, Taken.AddSeconds(50));
        Assert.Equal("Not running", w.AHero.Headline);   // an answer ended the story of that start
        w.Close();
    });

    [Fact]
    public void SharingThatIsNotThereIsOfferedLikeAnyFirstStart() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.NoteNotInstalled();
        w.Apply(null, Taken);
        Assert.Equal("Ready to start", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        w.Apply(Reading(), Taken.AddSeconds(5));
        Assert.Equal("Stop sharing", w.AAction.Content);   // once it answers, that is forgotten
        w.Close();
    });

    [Fact]
    public void AStandardAccountIsNotOfferedWhatNeedsAnAdministrator() => Sta.Run(() =>
    {
        var w = new PjWindow(new ProxyStatus { AccountCanApprove = false });
        w.NoteNotInstalled();
        w.Apply(null, Taken);
        Assert.Equal("Not sharing yet", w.AHero.Headline);
        Assert.Equal("An administrator has to start sharing.", w.AHero.Line);
        Assert.Equal(Visibility.Hidden, w.AAction.Visibility);   // Windows' prompt would only turn it away
        Assert.Equal(Visibility.Collapsed, w.ASettings.Visibility);
        Assert.Equal(string.Empty, w.AUpdated.Text);
        w.Close();
    });

    [Fact]
    public void ItAsksTheProxyOnlyWhileItIsOnScreenAndNotMinimised() => Sta.Run(() =>
    {
        var w = new PjWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false };
        Assert.False(w.IsPolling);   // built but not shown: no asking
        w.Show();
        Assert.True(w.IsPolling);
        w.WindowState = WindowState.Minimized;
        Assert.False(w.IsPolling);   // minimised: nobody is looking
        w.WindowState = WindowState.Normal;
        Assert.True(w.IsPolling);
        w.Hide();
        Assert.False(w.IsPolling);   // hidden to the tray
        w.Show();
        Assert.True(w.IsPolling);
        w.Close();
        Assert.False(w.IsPolling);
    });

    [Fact]
    public void BackOnScreenItShowsTheTraysLatestReading() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ProxyStatus status = new();
        var w = new PjWindow(status)
        {
            Read = _ => new TaskCompletionSource<SnowflakeReading?>().Task,   // no answer of its own: what it shows is what the tray knows
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false,
        };
        w.Apply(Reading(ProxyState.Error), Taken);
        w.Show();
        Assert.Equal(SummaryLevel.Problem, w.AHero.Level);
        w.Hide();
        _ = status.Show(Reading(), Taken.AddMinutes(5));   // the tray's own look, while the window was hidden
        Assert.Equal(SummaryLevel.Problem, w.AHero.Level);   // nothing updates a hidden window
        w.Show();
        Assert.Equal(SummaryLevel.Good, w.AHero.Level);
        Assert.Equal("Checked " + Taken.AddMinutes(5).ToLocalTime().ToString("t", System.Globalization.CultureInfo.CurrentCulture), w.AUpdated.Text);
        w.Close();
    });

    private static PjWindow ButtonWindow(Func<ControlAction, CancellationToken, Task<ControlResult>> run)
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { RunAction = run, Settle = TimeSpan.Zero, Probe = _ => Task.FromResult(ControlResult.Done) };   // Windows is not asked whether a service exists: a press is about what the test says
        w.Apply(Reading(), Taken);   // Running: the button says Stop
        return w;
    }

    private static void Click(PjWindow w) => w.AAction.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    [Fact]
    public void StopIsAskedOnceThoughPressedAgain() => Sta.Run(() =>
    {
        List<ControlAction> asked = [];
        TaskCompletionSource<ControlResult> held = new();
        var w = ButtonWindow((action, _) => { asked.Add(action); return held.Task; });
        Click(w);
        Assert.True(w.IsActing);
        Assert.False(w.AAction.IsEnabled);
        Click(w);                                        // pressed again while the first is still working
        Click(w);
        Assert.Equal([ControlAction.Stop], asked);
        held.SetResult(ControlResult.Done);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.True(w.AAction.IsEnabled);
        Assert.Single(asked);
        w.Close();
    });

    [Fact]
    public void ARefusedPressLeavesItsSentenceOnScreen() => Sta.Run(() =>
    {
        var w = ButtonWindow((_, _) => Task.FromResult(ControlResult.Refused));
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Sharing was not stopped. Try again shortly.", w.AHero.Line);   // the button said Stop: the line names the stop that did not happen
        Assert.NotEmpty(w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void AThrowingPressIsSaidAsFailed() => Sta.Run(() =>
    {
        var w = ButtonWindow((_, _) => throw new InvalidOperationException("boom"));
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Failed), w.AHero.Line);
        Assert.True(w.AAction.IsEnabled);
        w.Close();
    });

    [Fact]
    public void StartWhenNotInstalledMakesTheButtonPutItRight() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { RunAction = (_, _) => Task.FromResult(ControlResult.NotInstalled), Settle = TimeSpan.Zero, Probe = _ => Task.FromResult(ControlResult.NotInstalled) };   // Windows says the same as the press (PuddleJumper#1: never this PC's answer)
        w.Apply(null, DateTimeOffset.Now);               // not running: the button says Start
        Assert.Equal("Start sharing", w.AAction.Content);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Ready to start", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(SwitchNotes.PutRightHelp, AutomationProperties.GetHelpText(w.AAction));   // a Start that can never work is not offered again: this one puts sharing there
        w.Close();
    });

    private static ElevatedOutcome Outcome(bool done, bool declined = false) => new(new ElevatedResult(done, done ? null : "no", Undone: !done), declined);

    /// <summary>A window where sharing is not there yet, so Start sharing puts it there first, on an account that has never shared (or has).</summary>
    private static PjWindow NotThere(Func<Task<ElevatedOutcome>> run, bool shared = false)
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow(new ProxyStatus { HasShared = () => shared }) { Probe = _ => Task.FromResult(ControlResult.NotInstalled), Settle = TimeSpan.Zero, CheckTor = () => null, RunPutRight = (_, _) => run() };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        return w;
    }

    [Fact]
    public void StartRunsTheHelperOnceThenSaysStartingUp() => Sta.Run(() =>
    {
        int runs = 0;
        TaskCompletionSource<ElevatedOutcome> held = new();
        PjWindow w = NotThere(() => held.Task);
        w.RunPutRight = async (start, cancel) => { runs++; return await RefusalFixes.ThenStart(await held.Task, start, cancel); };
        w.RunAction = (_, _) => { w.Probe = _ => Task.FromResult(ControlResult.Done); return Task.FromResult(ControlResult.Done); };
        Click(w);
        Click(w);   // pressed again while it works
        Assert.True(w.IsActing);
        Assert.False(w.AAction.IsEnabled);
        held.SetResult(Outcome(done: true));
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(1, runs);
        Assert.Equal("Starting up", w.AHero.Headline);
        w.Close();
    });

    [Fact]
    public void ATorWarningIsShownFirstAndANoStartsNothing() => Sta.Run(() =>
    {
        int runs = 0;
        ConfirmCopy? asked = null;
        PjWindow w = NotThere(() => { runs++; return Task.FromResult(Outcome(done: true)); });
        w.CheckTor = () => TorOnPc.BridgeWarning;
        w.AskYesNo = t => { asked = t; return false; };
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(ConfirmWords.TorOnThisPc(TorOnPc.BridgeWarning, asksForPermission: true), asked);   // what was found, the warning whole, and the two buttons
        Assert.Equal("Start sharing anyway", asked!.Yes);
        Assert.Equal(0, runs);
        Assert.Equal("Nothing was changed.", w.AHero.Line);
        w.AskYesNo = _ => true;
        Click(w);
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));   // a yes goes ahead
        w.Close();
    });

    [Fact]
    public void AStartThatNeedsNoPermissionAsksAboutTorFirstTooAndOnlyOnce() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        bool shared = false, yes = false;
        int looks = 0, starts = 0;
        List<ConfirmCopy> asked = [];
        var w = new PjWindow(new ProxyStatus { HasShared = () => shared, RememberStarted = () => shared = true })
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(ControlResult.Paused),
            Settle = TimeSpan.Zero,
            CheckTor = () => { looks++; return TorOnPc.UnreadableWarning; },
            AskYesNo = t => { asked.Add(t); return yes; },
            RunAction = (action, _) => { if (action == ControlAction.Start) { starts++; } return Task.FromResult(ControlResult.Done); },
        };
        Poll(w);
        Assert.Equal("Ready to start", w.AHero.Headline);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal([ConfirmWords.TorOnThisPc(TorOnPc.UnreadableWarning)], asked);
        Assert.Equal(0, starts);
        Assert.Equal("Nothing was changed.", w.AHero.Line);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.True(w.AAction.IsEnabled);
        yes = true;
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal((2, 1), (asked.Count, starts));
        Assert.True(shared);
        w.NoteStartAccepted(DateTimeOffset.Now.AddHours(-1));   // long ago
        Poll(w);
        Assert.Equal("Stopped", w.AHero.Headline);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal((2, 2, 2), (asked.Count, looks, starts));   // this account has shared: it is not asked again, nor is the PC looked at again
        w.Close();
    });

    /// <summary>A Stop is not a Start: the account that only pressed Stop was never asked.</summary>
    [Fact]
    public void AStopBeforeTheFirstStartDoesNotSkipTheQuestionAboutTor() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        bool stopped = false, started = false;
        List<ConfirmCopy> asked = [];
        ControlResult now = ControlResult.Done;
        var w = new PjWindow(new ProxyStatus { HasShared = () => stopped || started, HasStarted = () => started, RememberStarted = () => started = true, RememberStopped = () => stopped = true })
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(now),
            Settle = TimeSpan.Zero,
            CheckTor = () => TorOnPc.BridgeWarning,
            AskYesNo = t => { asked.Add(t); return true; },
            RunAction = (action, _) => { now = action == ControlAction.Stop ? ControlResult.Paused : ControlResult.Done; return Task.FromResult(ControlResult.Done); },
        };
        w.NoteStartAccepted(DateTimeOffset.Now.AddHours(-1));   // long ago, by another account
        started = false;
        Poll(w);
        Assert.Equal("Stop sharing", w.AAction.Content);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal((true, false, 0), (stopped, started, asked.Count));
        Assert.Equal("Stopped", w.AHero.Headline);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal((true, 1), (started, asked.Count));
        w.Close();
    });

    /// <summary>The ways a read of this PC's services can be refused or fail, which the check of Tor answers with the warning for settings that could not be read.</summary>
    public static TheoryData<Type> UnreadableTor() => new() { typeof(System.Security.SecurityException), typeof(UnauthorizedAccessException), typeof(System.IO.IOException) };

    [Theory]
    [MemberData(nameof(UnreadableTor))]
    public void AnUnreadableTorCheckSaysItCouldNotCheck(Type failure)
    {
        Func<IReadOnlyList<TorService>> refused = () => throw (Exception)Activator.CreateInstance(failure)!;
        string? warning = PjWindow.CheckTorOn(refused);
        Assert.Equal(TorOnPc.CouldNotCheckWarning, warning);
        Assert.DoesNotContain("Tor is set up", warning, StringComparison.Ordinal);                                  // it could not look: it does not say what it does not know
        Assert.NotEqual(TorOnPc.Warning([new TorService("tor", "C:\\tor\\torrc", null, "C:\\tor\\tor.exe")]), warning);   // the warning for a torrc that could not be read does say Tor is here
        Assert.Throws<InvalidOperationException>(() => PjWindow.CheckTorOn(() => throw new InvalidOperationException("a bug is not a refusal")));   // nothing else is taken for one
        Assert.Null(PjWindow.CheckTorOn(() => []));                                                       // and a PC with no Tor still gets no warning
        Assert.NotNull(PjWindow.CheckTorOn(() => [new TorService("tor", "C:\\tor\\torrc", "BridgeRelay 1", "C:\\tor\\tor.exe")]));   // a bridge still gets its own
    }

    [Fact]
    public void ADeclinedPromptChangesNothingAndStaysOffered() => Sta.Run(() =>
    {
        PjWindow w = NotThere(() => Task.FromResult(Outcome(done: false, declined: true)));
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Ready to start", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal("Nothing was changed.", w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void SwitchedOffSharingIsSwitchedOnByStart() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0;
        TaskCompletionSource<ElevatedOutcome> held = new();
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, RunPutRight = (_, _) => { runs++; return held.Task; } };
        w.Apply(Reading(ProxyState.Off), Taken);
        Assert.Equal("Switched off", w.AHero.Headline);
        Assert.Equal("Sharing is switched off on this PC.", w.AHero.Line);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        Assert.Equal("Start sharing", AutomationProperties.GetName(w.AAction));
        Click(w);
        Click(w);   // pressed again while it works
        held.SetResult(Outcome(done: true));
        Assert.True(Sta.Until(() => runs >= 1 && !w.IsActing));
        Assert.Equal(1, runs);
        w.Close();
    });

    [Fact]
    public void TheHelperIsToldTheAccountAndNothingElse()
    {
        Dictionary<string, System.Text.Json.JsonElement> sent = PjWindow.PutRightArguments("S-1-5-21-1-2-3-1001");
        Assert.Equal(["userSid"], sent.Keys);   // no limits, no switches: those are the settings file's and the installer's
        Assert.Equal("S-1-5-21-1-2-3-1001", sent["userSid"].GetString());
    }

    /// <summary>What says whether this copy was replaced while it was open; the real one reads the file on disk, so a test says it.</summary>
    private sealed class ReplacedOrNot(bool replaced) : PuddleJumper.App.IProgramReplaced
    {
        public int Looks { get; private set; }

        public Task<bool> HasBeenReplacedAsync()
        {
            Looks++;
            return Task.FromResult(replaced);
        }
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void AReplacedCopyStartsNothingAndAYesOpensTheNewVersion(bool switchedOff, bool yes) => Sta.Run(() =>
    {
        int helper = 0, asked = 0, offered = 0, opened = 0;
        ReplacedOrNot program = new(replaced: true);
        PjWindow w = NotThere(() => { helper++; return Task.FromResult(Outcome(done: true)); });
        w.CheckTor = () => TorOnPc.BridgeWarning;
        w.AskYesNo = _ => { asked++; return true; };
        w.ProgramCheck = program;
        w.OfferNewVersion = () => { offered++; return yes; };
        w.OpenNewVersion = () => opened++;
        if (switchedOff) { w.Apply(Reading(ProxyState.Off), Taken); }
        Click(w);
        Assert.True(Sta.Until(() => offered == 1 && !w.IsActing));
        Assert.Equal(0, helper);                 // the helper of this copy is not started: it would find nothing to run
        Assert.Equal(0, asked);                  // and the person is not asked a question about something that cannot happen
        Assert.Equal(yes ? 1 : 0, opened);
        Assert.Equal("Nothing was changed.", w.AHero.Line);
        Assert.True(w.AAction.IsEnabled);        // the button is back: a person who says Not now is not stuck
        Assert.Equal(1, program.Looks);
        w.Close();
    });

    [Fact]
    public void ACopyThatWasNotReplacedGoesAhead() => Sta.Run(() =>
    {
        int helper = 0, offered = 0;
        PjWindow w = NotThere(() => { helper++; return Task.FromResult(Outcome(done: true)); });
        w.ProgramCheck = new ReplacedOrNot(replaced: false);
        w.OfferNewVersion = () => { offered++; return true; };
        Click(w);
        Assert.True(Sta.Until(() => helper == 1 && !w.IsActing));
        Assert.Equal(0, offered);
        w.Close();
    });

    [Fact]
    public void AnUpdateWhileOpenDoesNotStopAStop() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<ControlAction> done = [];
        var w = new PjWindow
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
            ProgramCheck = new ReplacedOrNot(replaced: true),
            OfferNewVersion = () => throw new InvalidOperationException("Stop must never ask about a new version"),
            RunAction = (action, _) => { done.Add(action); return Task.FromResult(ControlResult.Done); },
        };
        w.Apply(Reading(ProxyState.Running), Taken);
        Click(w);
        Assert.True(Sta.Until(() => done.Count == 1 && !w.IsActing));
        Assert.Equal(ControlAction.Stop, done.Single());
        w.Close();
    });

    [Theory]
    [InlineData("open", "")]
    [InlineData("unrestricted", "")]
    [InlineData("moderate", "Most home routers do this. You can still help some people, and nothing needs changing.")]
    [InlineData("strict", "Most home routers do this. You can still help some people, and nothing needs changing.")]
    [InlineData("restricted", "Most home routers do this. You can still help some people, and nothing needs changing.")]
    [InlineData("unknown", "")]
    public void OnlyANetworkThatLimitsHasASentenceOfItsOwn(string nat, string sentence) => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading() with { NatType = nat, Version = string.Empty }, Taken);
        Assert.Equal((sentence.Length == 0 ? string.Empty : sentence + "\r\n\r\n") + SnowflakeSummary.WorkingMore, w.ADetails.Text);
        Assert.DoesNotContain("works with everyone", w.ADetails.Text, StringComparison.Ordinal);   // an open network can serve any visitor; it does not mean everyone is sent
        w.Close();
    });

    [Fact]
    public void StopAndStartSayWhatTheyDoToAScreenReader() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        Assert.Equal("Nobody can connect until it starts again.", System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));   // true of an earlier sharing program too, which forgets a stop at a restart
        w.Apply(Reading(ProxyState.PausedByUser), Taken);
        Assert.Equal("It can take a few minutes to start.", System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
        Assert.Equal(SnowflakeSummary.Of(Reading(ProxyState.PausedByUser)).Line, w.AHero.Line);
        w.Close();
    });

    private const string ShortReason = "Use the Windows account that first started sharing.";   // nine words: still a line
    private const string LongReason = "Windows did not let the setup finish. Nothing was changed.";   // ten: more than a line

    private static ElevatedOutcome Failed(string? reason, bool undone = true) => new(new ElevatedResult(false, reason, undone), Declined: false);

    [Theory]
    [InlineData(ShortReason, true, ShortReason)]   // a reason that is a line is said as it is
    [InlineData(LongReason, true, ElevatedProgressModel.NothingChangedLine)]   // a longer one is on the progress window; the line says what is true of the PC
    [InlineData(LongReason, false, ElevatedProgressModel.PartDoneLine)]
    [InlineData(null, true, ElevatedProgressModel.NothingChangedLine)]
    [InlineData("  ", false, ElevatedProgressModel.PartDoneLine)]
    public void AFailedStartLineSaysTheReasonOrWhatWasUndone(string? reason, bool undone, string line) => Sta.Run(() =>
    {
        PjWindow w = NotThere(() => Task.FromResult(Failed(reason, undone)));
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Ready to start", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(line, w.AHero.Line);   // not a bare "Ready to start"
        Assert.InRange(w.AHero.Line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 1, 8);   // a line: the design's eight words
        w.Apply(null, DateTimeOffset.Now.AddSeconds(30));   // the next readings do not wipe it for a minute
        Assert.Equal(line, w.AHero.Line);
        w.Apply(null, DateTimeOffset.Now.AddMinutes(5));    // but it does not stay for ever
        Assert.NotEqual(line, w.AHero.Line);
        w.Close();
    });

    [Theory]
    [InlineData("check")]     // reading the registry and tor's settings
    [InlineData("ask")]       // the question about it
    [InlineData("helper")]    // the run itself
    public void AStartThatThrowsSaysWhetherAnythingChanged(string where) => Sta.Run(() =>
    {
        PjWindow w = NotThere(() => where == "helper" ? throw new System.IO.IOException("pipe") : Task.FromResult(Outcome(done: true)));
        w.CheckTor = () => where == "check" ? throw new InvalidOperationException("registry") : TorOnPc.BridgeWarning;
        w.AskYesNo = _ => where == "ask" ? throw new InvalidOperationException("window") : true;
        Click(w);   // an exception here would reach the dispatcher and end the test host
        Assert.True(Sta.Until(() => !w.IsActing));
        // before the helper was asked, nothing can have been changed; once it was asked and then threw (the pipe broke), what it did is not known
        Assert.Equal(where == "helper" ? ElevatedProgressModel.PartDoneLine : ElevatedProgressModel.NothingChangedLine, w.AHero.Line);   // the progress window's line is over the hero's eight words: what is true of the PC
        Assert.True(w.AAction.IsEnabled);
        Assert.Equal("Start sharing", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void SettingsButtonAppearsOnceSharingIsThere() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.NoteNotInstalled();
        w.Apply(null, Taken);
        Assert.Equal(Visibility.Collapsed, w.ASettings.Visibility);
        w.Apply(Reading(), Taken.AddSeconds(5));
        Assert.Equal(Visibility.Visible, w.ASettings.Visibility);
        w.Close();
    });

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(8, 0, 8)]
    [InlineData(8, 5, 5)]   // an earlier version's limit in Windows still holds too: the lower is what sharing gets
    [InlineData(0, 5, 5)]
    [InlineData(8, null, null)]   // Windows does not say, so no number is shown as if it were in force
    public void SettingsOpensWithTheSpeedInForce(int program, int? old, int? shows) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        (bool Opened, int? Speed) got = default;
        var w = new PjWindow { ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true, RateMbit: program), ShowSettings = (_, speed) => got = (true, speed), ReadSpeedMbit = () => old };
        w.Apply(Reading(), Taken);
        Task opening = w.OpenSettingsAsync();
        Assert.True(Sta.Until(() => opening.IsCompleted));
        Assert.Equal((true, shows), got);
        w.Close();
    });

    [Fact]
    public void SettingsButtonOpensSettings() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SnowflakeSettings? shown = null;
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.NotInstalled), ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true), ShowSettings = (s, _) => shown = s, ReadSpeedMbit = () => 0 };
        w.Apply(Reading(), Taken);
        w.ASettings.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(Sta.Until(() => shown is not null));
        Assert.Equal(7, shown!.Capacity);
        w.Close();
    });

    [Fact]
    public void SettingsThatCannotBeReadAreSaidAndNoWindowOpens() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        bool opened = false;
        var w = new PjWindow { ReadSettings = () => null, ShowSettings = (_, _) => opened = true };
        w.Apply(Reading(), Taken);
        w.ASettings.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.False(opened);
        Assert.Equal("Settings could not be read. Try again.", w.AHero.Line);
        Assert.StartsWith("If it happens again, save a log file from About.", w.ADetails.Text, StringComparison.Ordinal);   // Learn more says what to do next
        Assert.Equal(Visibility.Visible, w.ALearn.Visibility);
        w.Close();
    });

    [Fact]
    public void AboutIsAlwaysThereAndOpensTheAboutWindow() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int opened = 0;
        var w = new PjWindow { ShowAbout = () => opened++ };
        Assert.Equal(Visibility.Visible, w.AAbout.Visibility);   // before any reading, and whatever the proxy is doing
        w.AAbout.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(1, opened);
        w.Close();
    });

    private static PjWindow OffScreen(PjWindow w)
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = -20000;
        w.Top = -20000;
        w.ShowActivated = false;
        w.ShowInTaskbar = false;
        return w;
    }

    [Fact]
    public void SettingsFromTheTrayOrTheButtonAreNeverOpenTwice() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int shown = 0;
        Task? again = null;
        PjWindow? w = null;
        w = new PjWindow
        {
            ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true),
            ReadSpeedMbit = () => 0,
            ShowSettings = (_, _) =>
            {
                shown++;
                again = w!.OpenSettingsAsync();   // the tray's Settings chosen while the settings are open
            },
        };
        w.Apply(Reading(), Taken);
        Task first = w.OpenSettingsAsync();
        Assert.True(Sta.Until(() => first.IsCompleted));
        Assert.NotNull(again);
        Assert.True(Sta.Until(() => again!.IsCompleted));
        Assert.Equal(1, shown);                       // the second did nothing
        Task later = w.OpenSettingsAsync();           // once closed, they can be opened again
        Assert.True(Sta.Until(() => later.IsCompleted));
        Assert.Equal(2, shown);
        w.Close();
    });

    [Fact]
    public void TraySettingsWhileCheckingSaysStillWorking() => Sta.Run(() =>
    {
        (PjWindow w, _, _) = Polling(ControlResult.Done);   // Windows: the service is there and not stopped, yet nothing answers: still Checking
        int shown = 0;
        w.ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true);
        w.ReadSpeedMbit = () => 0;
        w.ShowSettings = (_, _) => shown++;
        Assert.NotEqual(Visibility.Visible, w.ASettings.Visibility);   // the first look has not answered: the window's own Settings button is not there either
        Task checking = w.OpenSettingsAsync();                          // the tray's Settings, from a menu that was open when the window began to look
        Assert.True(Sta.Until(() => checking.IsCompleted));
        Assert.Equal(0, shown);
        Assert.Equal(PjWindow.StillWorking, w.AHero.Line);              // never a menu item that does nothing and says nothing
        w.Close();
    });

    [Fact]
    public void TraySettingsWaitUntilSharingIsThere() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int shown = 0;
        var w = new PjWindow { ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true), ReadSpeedMbit = () => 0, ShowSettings = (_, _) => shown++ };
        w.NoteNotInstalled();                                           // sharing is not there: the window offers Start sharing, and has no Settings button
        w.Apply(null, Taken);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(Visibility.Collapsed, w.ASettings.Visibility);
        Task notSetUp = w.OpenSettingsAsync();
        Assert.True(Sta.Until(() => notSetUp.IsCompleted));
        Assert.Equal(0, shown);
        w.Apply(Reading(), Taken.AddSeconds(5));                        // once sharing is known to be there the same call opens them
        Task known = w.OpenSettingsAsync();
        Assert.True(Sta.Until(() => known.IsCompleted));
        Assert.Equal(1, shown);
        w.Close();
    });

    [Fact]
    public void TraySettingsOpenHiddenWhenTrayAlreadyHasAReading() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ProxyStatus status = new();
        _ = status.Show(Reading(), Taken);                              // what the tray read at sign-in: the window has not looked itself
        int shown = 0;
        var w = new PjWindow(status) { ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true), ReadSpeedMbit = () => 0, ShowSettings = (_, _) => shown++ };
        Assert.False(w.IsVisible);
        Assert.NotEqual(Visibility.Visible, w.ASettings.Visibility);    // its own band has not caught up with the tray's state
        Task opened = w.OpenSettingsAsync();
        Assert.True(Sta.Until(() => opened.IsCompleted));
        Assert.Equal(1, shown);                                         // the tray offered Settings from that state, so it opens
        w.Close();
    });

    [Fact]
    public void TheSettingsButtonGoesWhenTheWindowIsLookingAgain() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        Assert.Equal(Visibility.Visible, w.ASettings.Visibility);
        w.ApplyView(new ProxyView(null, SnowflakeSummary.Looking, ControlAction.None, Taken.AddSeconds(5)));
        Assert.Equal(Visibility.Collapsed, w.ASettings.Visibility);     // Checking offers no Settings, as the tray's menu does not
        w.Close();
    });

    [Fact]
    public void SettingsThatFailToOpenAreSaidAndCanBeTriedAgain() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        bool fail = true;
        int shown = 0;
        var w = new PjWindow { ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true), ReadSpeedMbit = () => 0, ShowSettings = (_, _) => { shown++; if (fail) { throw new InvalidOperationException("no window"); } } };
        w.Apply(Reading(), Taken);
        Task first = w.OpenSettingsAsync();
        Assert.True(Sta.Until(() => first.IsCompleted));
        Assert.Equal("Settings did not open. Try again.", w.AHero.Line);
        fail = false;
        Task second = w.OpenSettingsAsync();
        Assert.True(Sta.Until(() => second.IsCompleted));
        Assert.Equal(2, shown);                       // not left thinking they are open
        w.Close();
    });

    [Fact]
    public void SettingsWaitForAPressThatIsStillWorking() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        TaskCompletionSource<ControlResult> held = new();
        int shown = 0;
        var w = new PjWindow { RunAction = (_, _) => held.Task, Settle = TimeSpan.Zero, Probe = _ => Task.FromResult(ControlResult.Done), ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true), ReadSpeedMbit = () => 0, ShowSettings = (_, _) => shown++ };
        w.Apply(Reading(), Taken);
        w.AAction.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(w.IsActing);
        Task asked = w.OpenSettingsAsync();           // chosen in the tray while Stop is working
        Assert.True(asked.IsCompleted);
        Assert.Equal(0, shown);
        held.SetResult(ControlResult.Done);
        Assert.True(Sta.Until(() => !w.IsActing));
        w.Close();
    });

    /// <summary>What Settings shows can take seconds to read: the window's button works meanwhile, and Settings opens once its press is done, with what is true then.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]   // the press is over before the read is
    public void APressWhileSettingsIsBeingReadIsNotLostAndSettingsOpensAfterIt(bool pressEndsFirst) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using ManualResetEventSlim read = new();
        TaskCompletionSource<ControlResult> held = new();
        int presses = 0, capacity = 7;
        List<int> shown = [];
        var w = new PjWindow
        {
            RunAction = (_, _) => { presses++; return held.Task; },
            Settle = TimeSpan.Zero,
            Probe = _ => Task.FromResult(ControlResult.Done),
            ReadSettings = () => new SnowflakeSettings(capacity, 1234, 0, 1, false, true),
            ReadSpeedMbit = () => { read.Wait(TimeSpan.FromSeconds(30)); return 0; },
            ShowSettings = (now, _) => shown.Add(now.Capacity),
        };
        w.Apply(Reading(), Taken);
        Task asked = w.OpenSettingsAsync();
        w.AAction.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(1, presses);
        Task again = w.OpenSettingsAsync();            // on its way already: never two
        Assert.True(again.IsCompleted);
        if (!pressEndsFirst)
        {
            read.Set();
            Assert.False(Sta.Until(() => asked.IsCompleted, TimeSpan.FromMilliseconds(400)));
        }
        Assert.Empty(shown);                           // never over a press that is still working
        capacity = 9;
        held.SetResult(ControlResult.Done);
        Assert.True(Sta.Until(() => !w.IsActing));
        read.Set();
        Assert.True(Sta.Until(() => asked.IsCompleted));
        Assert.Equal([9], shown);
        w.Close();
    });

    /// <summary>A window on screen with Settings on its way, held at its slow read until the test lets it go.</summary>
    private static (PjWindow Window, Task Asked) SettingsOnItsWay(ManualResetEventSlim read, Action shown, Func<PjWindow, ControlResult> press, bool looks = true)
    {
        PjWindow w = null!;
        w = new PjWindow
        {
            RunAction = (_, _) => Task.FromResult(press(w)),
            Settle = TimeSpan.Zero,
            Probe = _ => Task.FromResult(ControlResult.Done),
            ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true),
            ReadSpeedMbit = () => { read.Wait(TimeSpan.FromSeconds(30)); return 0; },
            ShowSettings = (_, _) => shown(),
        };
        if (!looks) { w.Read = _ => new TaskCompletionSource<SnowflakeReading?>().Task; }   // its own look never ends, so what the test shows stays
        Looks.ShowOutOfSight(w);
        w.Apply(Reading(), Taken);
        return (w, w.OpenSettingsAsync());
    }

    /// <summary>A run's result window stays up after its press is done: Settings opens once the person has closed it.</summary>
    [Fact]
    public void SettingsOnItsWayWaitsForTheResultWindowOfARunAndThenOpens() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using ManualResetEventSlim read = new();
        int shown = 0;
        ProgressWindow? result = null;
        (PjWindow w, Task asked) = SettingsOnItsWay(read, () => shown++, owner =>
        {
            result = new ProgressWindow("Puddle Jumper") { Owner = owner };
            Looks.ShowOutOfSight(result);
            result.End(new ElevatedResult(true, null, Undone: false), null, null);
            return ControlResult.Done;
        });
        w.AAction.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(Sta.Until(() => !w.IsActing));
        read.Set();
        Assert.False(Sta.Until(() => asked.IsCompleted, TimeSpan.FromMilliseconds(400)));
        Assert.Equal(0, shown);
        result!.Close();
        Assert.True(Sta.Until(() => asked.IsCompleted));
        Assert.Equal(1, shown);
        w.Close();
    });

    /// <summary>A press that failed says so in the window, and Settings does not open over it.</summary>
    [Fact]
    public void SettingsOnItsWayDoesNotCoverWhatAFailedPressSays() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using ManualResetEventSlim read = new();
        int shown = 0;
        (PjWindow w, Task asked) = SettingsOnItsWay(read, () => shown++, _ => throw new InvalidOperationException("Windows would not"));
        w.AAction.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(Sta.Until(() => !w.IsActing));
        read.Set();
        Assert.True(Sta.Until(() => asked.IsCompleted));
        Assert.Equal(0, shown);
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Failed), w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void SettingsOnItsWayDoesNotOpenOnceTheWindowIsClosedToTheTray() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using ManualResetEventSlim read = new();
        int shown = 0;
        (PjWindow w, Task asked) = SettingsOnItsWay(read, () => shown++, _ => ControlResult.Done);
        w.Hide();
        read.Set();
        Assert.True(Sta.Until(() => asked.IsCompleted));
        Assert.Equal(0, shown);
        w.Close();
    });

    /// <summary>The window's other buttons work too while Settings is on its way: About opened meanwhile stays alone.</summary>
    [Fact]
    public void SettingsOnItsWayDoesNotOpenBesideAbout() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using ManualResetEventSlim read = new();
        int shown = 0, abouts = 0;
        (PjWindow w, Task asked) = SettingsOnItsWay(read, () => shown++, _ => ControlResult.Done);
        w.ShowModal = _ =>
        {
            abouts++;
            read.Set();                                                // About is open from here until this returns
            Assert.True(Sta.Until(() => asked.IsCompleted));
            return true;
        };
        w.ShowAbout();
        Assert.Equal((1, 0), (abouts, shown));
        Task again = w.OpenSettingsAsync();                            // About is closed: asked for again, it opens
        Assert.True(Sta.Until(() => again.IsCompleted));
        Assert.Equal(1, shown);
        w.Close();
    });

    [Fact]
    public void SettingsOnItsWaySaysStillWorkingWhenTheWindowIsCheckingAgain() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using ManualResetEventSlim read = new();
        int shown = 0;
        (PjWindow w, Task asked) = SettingsOnItsWay(read, () => shown++, _ => ControlResult.Done, looks: false);
        w.ApplyView(new ProxyView(null, SnowflakeSummary.Looking, ControlAction.None, Taken.AddSeconds(5)));
        read.Set();
        Assert.True(Sta.Until(() => asked.IsCompleted));
        Assert.Equal(0, shown);
        Assert.Equal(PjWindow.StillWorking, w.AHero.Line);
        w.Close();
    });

    /// <summary>Only a window that was closed ends a press without a word: any other cancellation is a press that failed, and says so.</summary>
    [Fact]
    public void APressThatIsCancelledFromInsideSaysSo() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { RunAction = (_, _) => Task.FromException<ControlResult>(new OperationCanceledException()), Settle = TimeSpan.Zero, Probe = _ => Task.FromResult(ControlResult.Done) };
        w.Apply(Reading(), Taken);
        w.AAction.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Failed), w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void AboutTwiceBringsTheOpenOneForward() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = OffScreen(new PjWindow());
        w.Show();
        List<Window> shown = [];
        w.ShowModal = about =>
        {
            shown.Add(about);
            if (shown.Count == 1) { w.ShowAbout(); }   // the tray's About chosen while the About window is open
            about.Close();
            return true;
        };
        w.ShowAbout();
        Assert.Single(shown);                          // the second brought the first forward
        w.ShowAbout();                                 // closed: a new one opens
        Assert.Equal(2, shown.Count);
        Assert.NotSame(shown[0], shown[1]);
        w.Close();
    });

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void AStricterNetworkIsACalmNoteWithNoVersion(int people) => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading() with { NatType = "strict", ClientsNow = people, Version = "1" }, Taken);
        Assert.Equal(SummaryLevel.Good, w.AHero.Level);   // never the amber triangle: it is a limit, not a fault
        Assert.Equal("Your network limits who you can help.", w.AHero.Line);
        Assert.Equal(people == 0 ? "Sharing" : "Helping 3 people", w.AHero.Headline);
        Assert.Contains("nothing needs changing.", w.ADetails.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("ersion", w.ADetails.Text, StringComparison.Ordinal);   // "Proxy version 1" meant nothing to a person; the app's own version is in About
        Assert.DoesNotContain("ersion", w.AHero.Line, StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void TheLongestStateFitsAndTheRestScrolls() => Sta.Run(() =>
    {
        PjWindow w = new();
        w.Apply(Reading() with { BrokerOk = false, ClientsNow = 0 }, Taken);   // a warning with its line, the two figures and the longest explanation
        Looks.ShowOutOfSight(w);   // at its usual size: a small real screen would hold it to less
        System.Windows.Controls.ScrollViewer scroll = w.AScroll;
        Point bottom = w.AFigures.TranslatePoint(new Point(0, w.AFigures.ActualHeight), scroll);
        Assert.True(bottom.Y <= scroll.ViewportHeight + 0.5, "the figures are inside the window at its usual size");
        Assert.True(w.ALearn.IsVisible);   // and so is the way to the explanation
        Assert.True(scroll.ScrollableHeight <= ScrollAccess.ScrollTolerance, $"{scroll.ScrollableHeight} is hidden");   // a fraction of a pixel of rounding is not something to scroll to
        Assert.False(scroll.IsTabStop);
        Assert.Equal(Visibility.Collapsed, scroll.ComputedVerticalScrollBarVisibility);   // and shows no scroll bar
        w.ALearn.IsExpanded = true;       // opened: it may be longer than the window, and is then reached by scrolling
        w.UpdateLayout();
        bool scrolls = ScrollAccess.NeedsScrolling(scroll.ScrollableHeight);   // the rule the window uses, not "anything above 0"
        Assert.Equal(scrolls, scroll.IsTabStop);
        Assert.Equal(scrolls, scroll.Focusable);
        Assert.Equal(scrolls ? Visibility.Visible : Visibility.Collapsed, scroll.ComputedVerticalScrollBarVisibility);
        w.Height = w.MinHeight;   // the smallest the window can be: the rest is reached by scrolling, never lost
        w.UpdateLayout();
        Assert.Equal(System.Windows.Controls.ScrollBarVisibility.Auto, scroll.VerticalScrollBarVisibility);   // there is something out of view now, so the bar is allowed
        Assert.True(scroll.ScrollableHeight > ScrollAccess.ScrollTolerance);
        w.Close();
    });

    [Theory]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(225)]
    public void APixelShortHasNoScrollStopAFewUnitsDo(int percent) => Sta.Run(() =>
    {
        // The main window is where a scroll bar and a tab stop were seen for about a pixel of rounding. Its height is made to the pixel here, from what it
        // holds, so the case happens on any PC: one pixel short is not something to scroll to, a few units short is.
        using IDisposable text = TextScale.Force(percent);
        Rect area = new(-20000, -20000, 1920, 4000);   // a screen with room for the window at any of these heights, so only the height set here decides
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => area);
        var w = new PjWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = area.Left, Top = area.Top, ShowActivated = false, ShowInTaskbar = false };
        w.Apply(Reading() with { BrokerOk = false, ClientsNow = 0 }, Taken);   // the longest state, its explanation open: taller than the window at most text sizes
        w.ALearn.IsExpanded = true;
        w.Show();
        Looks.Settle(w);
        System.Windows.Controls.ScrollViewer scroll = w.AScroll;
        double pixel = 1 / VisualTreeHelper.GetDpi(w).DpiScaleY;   // one pixel of the screen in the window's units: layout rounds to these

        w.Height = w.ActualHeight + scroll.ScrollableHeight + 100;   // room for all of it (with no bar the text is wider, so it needs no more than this)
        Looks.Settle(w);
        Assert.True(scroll.ScrollableHeight < 0.01, $"{scroll.ScrollableHeight} out of view in a window {w.ActualHeight} tall");
        double fits = w.ActualHeight - (scroll.ViewportHeight - scroll.ExtentHeight);   // the window's height when what it shows just fits

        w.Height = fits - pixel;   // one pixel too short
        Looks.Settle(w);
        double hidden = scroll.ExtentHeight - scroll.ViewportHeight;   // worked out from what is laid out, not from the property the rule reads
        Assert.True(hidden > pixel / 2 && hidden <= ScrollAccess.ScrollTolerance + ScrollAccess.ScrollEpsilon, $"{hidden} units out of view: the test is only worth something if a pixel is");
        Assert.False(scroll.IsTabStop);
        Assert.False(scroll.Focusable);
        Assert.Equal(Visibility.Collapsed, scroll.ComputedVerticalScrollBarVisibility);

        w.Height = fits - 6;   // a few units too short: the foot of a line is out of view, and the keyboard must reach it
        Looks.Settle(w);
        hidden = scroll.ExtentHeight - scroll.ViewportHeight;
        Assert.True(hidden > 3, $"{hidden} units out of view");
        Assert.True(scroll.IsTabStop);
        Assert.True(scroll.Focusable);
        Assert.Equal(Visibility.Visible, scroll.ComputedVerticalScrollBarVisibility);
        w.Close();
    });
}
