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

/// <summary>Puddle Jumper's main window shows what the proxy says, never more or less (issue #36). Built, never shown.</summary>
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
        Assert.Equal("It will be a moment.", w.AHero.Line);
        Assert.Equal(Visibility.Collapsed, w.AFigures.Visibility);
        Assert.True(w.AHero.Checking);   // the shape-less ring (DESIGN_SYSTEM section 12), not the shape of a pause
        w.Apply(new SnowflakeReading { State = ProxyState.Running, NatType = "open", BrokerOk = true, BridgeOk = true }, Taken);
        Assert.False(w.AHero.Checking);   // an answer shows its state's shape again
        Assert.Equal(SummaryLevel.Good, w.AHero.Level);
        w.Close();
    });

    // ---- a person who opens the window by hand while sharing is stopped or slow to answer (sgc-labs/Chappaai#274): the window path, polled as it polls ----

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
    public void ASharingThatIsInstalledButStoppedOffersStartAtTheFirstLookNotAfterThreeMinutes() => Sta.Run(() =>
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
    public void ASharingThatWindowsStartsByItselfSoonAfterARestartIsStartingSoonWithStartAndThenNotRunning() => Sta.Run(() =>
    {
        bool soon = true;
        (PjWindow w, _, Action<TimeSpan> pass) = Polling(ControlResult.NotRunning);   // Windows: stopped, waiting for its delayed start (#159)
        w.StartsSoon = _ => Task.FromResult(soon);
        Poll(w);
        Assert.Equal("Starting soon", w.AHero.Headline);
        Assert.Equal("Sharing starts by itself shortly.", w.AHero.Line);
        Assert.Equal("Start sharing", w.AAction.Content);                                 // for a person who does not want to wait
        Assert.Equal(System.Windows.Visibility.Visible, w.AAction.Visibility);
        soon = false;                                                                      // minutes on, and still stopped
        pass(TimeSpan.FromMinutes(6));
        Poll(w);
        Assert.Equal("Not running", w.AHero.Headline);
        w.Close();
    });

    [Fact]
    public void ASharingThatDoesNotAnswerStaysCheckingForFifteenSecondsThenSaysSoWithStartAndAfterThreeMinutesSaysNotRunning() => Sta.Run(() =>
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
    public void ASharingWindowsSaysIsUpButDoesNotAnswerIsNotOfferedAStartAndAfterThreeMinutesSaysItsStatusCannotBeRead() => Sta.Run(() =>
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
        Assert.Equal("Sharing's status cannot be read", w.AHero.Headline);                            // the grace is over: Windows says it runs, so it is not "Not running"
        Assert.Equal("Pause sharing", w.AAction.Content);                                             // it may still be sharing: Pause is how to be sure it is not
        Assert.Equal(System.Windows.Visibility.Visible, w.AAction.Visibility);
        w.Close();
    });

    [Fact]
    public void PausingASharingWhoseStatusCannotBeReadPausesItAndOffersContinue() => Sta.Run(() =>
    {
        (PjWindow w, _, Action<TimeSpan> pass) = Polling(ControlResult.Done);
        ControlAction? ran = null;
        w.RunAction = (action, _) => { ran = action; w.Probe = _ => Task.FromResult(ControlResult.Paused); return Task.FromResult(ControlResult.Done); };
        Poll(w);
        pass(TimeSpan.FromMinutes(4));
        Poll(w);
        Assert.Equal("Sharing's status cannot be read", w.AHero.Headline);
        w.AAction.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(Sta.Until(() => w.AHero.Headline == "Paused"));
        Assert.Equal(ControlAction.Pause, ran);
        Assert.Equal("Continue sharing", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void SharingSetUpByAnotherAccountIsSaidInTheWindowWithNoButtonAndNoSettings() => Sta.Run(() =>
    {
        (PjWindow w, _, _) = Polling(ControlResult.SetUpByAnother);
        Poll(w);
        Assert.Equal("Someone else set sharing up", w.AHero.Headline);
        Assert.NotEqual(System.Windows.Visibility.Visible, w.AAction.Visibility);
        Assert.Equal(System.Windows.Visibility.Collapsed, w.ASettings.Visibility);
        w.Close();
    });

    [Fact]
    public void ASharingWindowsSaysIsPausedOffersContinueThoughItsPageDoesNotAnswerAndAnAcceptedContinueEndsThePause() => Sta.Run(() =>
    {
        (PjWindow w, _, Action<TimeSpan> pass) = Polling(ControlResult.Paused);
        ControlAction? ran = null;
        w.RunAction = (action, _) => { ran = action; return Task.FromResult(ControlResult.Done); };
        Poll(w);
        Assert.Equal("Paused", w.AHero.Headline);
        Assert.Equal("Continue sharing", w.AAction.Content);
        Assert.Equal(System.Windows.Visibility.Visible, w.AAction.Visibility);
        w.AAction.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(Sta.Until(() => w.AHero.Headline != "Paused"));
        Assert.Equal(ControlAction.Continue, ran);
        Assert.Equal(System.Windows.Visibility.Hidden, w.AAction.Visibility);
        pass(TimeSpan.FromMinutes(1));
        Poll(w);
        Assert.Equal("Paused", w.AHero.Headline);                                   // Windows is asked again, and says it is paused still
        w.Close();
    });

    [Fact]
    public void StartSharingPressedWhileTheServiceIsStillStartingIsNotFollowedByDidNotStayOnThirtySecondsLaterAndAfterThreeMinutesSaysItsStatusCannotBeRead() => Sta.Run(() =>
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
        Assert.Equal("Sharing's status cannot be read", w.AHero.Headline);                // up for three minutes and silent: it runs and cannot be checked
        Assert.Equal("Pause sharing", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void StartSharingPressedAndThenStoppedAgainSaysDidNotStayOnAtThirtySecondsWithoutWaitingForTheLongerPatience() => Sta.Run(() =>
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
    public void ANotRunningForAStoppedServiceGoesAtTheNextPollOnceWindowsSaysItIsStartingAndAGoodAnswerReplacesItAtOnce() => Sta.Run(() =>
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
    public void AStoppedServiceInTheFirstMinutesHasLearnMoreSayingSharingMayStillStartByItself() => Sta.Run(() =>
    {
        (PjWindow w, _, _) = Polling(ControlResult.NotRunning);
        Poll(w);
        Assert.Contains("may start by itself", w.ADetails.Text, StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void TheNotAnsweringYetLineIsReadByAScreenReaderAsWhatItSaysAndNotAsAClaimAboutHelping() => Sta.Run(() =>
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
    public void ThePatientWindowsViewDoesNotReachTheTrayAndTheTrayKeepsItsOwnWording() => Sta.Run(() =>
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
    public void WhenWindowsSaysThereIsNoSharingTheWindowOffersSetUpAtOnceAndAnAnswerReplacesWhatWasSaid() => Sta.Run(() =>
    {
        (PjWindow none, _, _) = Polling(ControlResult.NotInstalled);
        Poll(none);
        Assert.Equal("Not set up yet", none.AHero.Headline);
        Assert.Equal("Set up", none.AAction.Content);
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
        Assert.Equal("Pause sharing", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void ASwitchOnChosenInTheTrayWhileAPressIsStillWorkingSaysSoAndDoesNothingElse() => Sta.Run(() =>
    {
        TaskCompletionSource<ControlResult> held = new();
        int switchedOn = 0;
        var w = ButtonWindow((_, _) => held.Task);
        w.RunSwitchOn = _ => { switchedOn++; return Task.FromResult(Outcome(done: true)); };
        Click(w);                                        // Pause is working
        Assert.True(w.IsActing);
        Task chosen = w.SwitchOnFromTrayAsync();         // the tray's Switch sharing on, meanwhile
        Assert.True(chosen.IsCompleted);
        Assert.Equal(PjWindow.StillWorking, w.AHero.Line);   // said, not dropped in silence: the person is told to try again
        Assert.Equal(0, switchedOn);                         // and nothing else was started
        Assert.InRange(PjWindow.StillWorking.Split(' ').Length, 1, 8);
        held.SetResult(ControlResult.Done);
        Assert.True(Sta.Until(() => !w.IsActing));
        w.Close();
    });

    [Theory]
    [InlineData("en-US")]
    [InlineData("en-AU")]
    [InlineData("de-DE")]
    public void TheUpdatedTimeIsTheMinuteInThePersonsOwnClockWithNoSeconds(string culture) => Sta.Run(() =>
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
    public void ARunningProxyShowsTheStatementTheTwoFiguresAndWhatIsBehindLearnMore() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        Assert.Equal("Helping 3 people", w.AHero.Headline);
        Assert.Equal(string.Empty, w.AHero.Line);
        Assert.Equal(SummaryLevel.Good, w.AHero.Level);
        Assert.Equal(Visibility.Visible, w.AFigures.Visibility);
        Assert.True(System.Windows.Controls.Grid.GetIsSharedSizeScope(w.AFigures), "the two tiles share their row heights, so their figures stand level");
        Assert.Equal("Connections today", w.AToday.Header);
        Assert.Equal("8", w.AToday.Content);                 // 5 ended and the 3 people connected now (issue #47): never fewer than the headline
        Assert.Equal("350 KB data used", w.AToday.Detail);
        Assert.Equal("8 connections today, 350 KB data used", AutomationProperties.GetName(w.AToday));
        Assert.Equal("Connections this period", w.ASince.Header);   // no date for the start of the period in this reading
        Assert.Equal("44", w.ASince.Content);
        Assert.Equal(Visibility.Visible, w.ALearn.Visibility);
        Assert.False(w.ALearn.IsExpanded);   // closed until the person opens it
        Assert.Contains("Your network does not limit who can connect", w.ADetails.Text, StringComparison.Ordinal);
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
        Assert.Equal("Start it to share again.", w.AHero.Line);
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
    public void EachStateTellsAScreenReaderTheLevelAsWellAsTheShape(ProxyState state, SummaryLevel level, string name) => Sta.Run(() =>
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
    [InlineData(ProxyState.Running, "Pause sharing")]
    [InlineData(ProxyState.Starting, "Pause sharing")]
    [InlineData(ProxyState.PausedByUser, "Continue sharing")]
    [InlineData(ProxyState.PausedOnBattery, null)]
    [InlineData(ProxyState.PausedOnMetered, null)]
    [InlineData(ProxyState.PausedByCap, null)]
    [InlineData(ProxyState.Off, "Switch sharing on")]
    [InlineData(ProxyState.Error, "Save a record for troubleshooting")]   // a problem always has a button (#119)
    public void TheButtonOffersWhatThePersonCanDoInThatState(ProxyState state, string? label) => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(state), Taken);
        Assert.Equal(label is null ? Visibility.Hidden : Visibility.Visible, w.AAction.Visibility);
        if (label is not null) { Assert.Equal(label, w.AAction.Content); }
        Assert.True(w.AAction.IsEnabled);
        w.Close();
    });

    [Fact]
    public void WithNoAnswerTheButtonStartsTheProxy() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        Assert.Equal("Pause sharing", w.AAction.Content);
        w.Apply(null, Taken);
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        Assert.Equal("Start sharing", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void AfterStartIsAcceptedItSaysStartingUpThenDidNotStayOn() => Sta.Run(() =>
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
    public void AProxyThatIsNotSetUpOffersToSetItUp() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.NoteNotInstalled();
        w.Apply(null, Taken);
        Assert.Equal("Not set up yet", w.AHero.Headline);
        Assert.Equal("Set up", w.AAction.Content);
        w.Apply(Reading(), Taken.AddSeconds(5));
        Assert.Equal("Pause sharing", w.AAction.Content);   // once it answers, that is forgotten
        w.Close();
    });

    [Fact]
    public void AStandardAccountIsNotOfferedSetUp() => Sta.Run(() =>
    {
        var w = new PjWindow(new ProxyStatus { AccountCanApprove = false });
        w.NoteNotInstalled();
        w.Apply(null, Taken);
        Assert.Equal("Not set up yet", w.AHero.Headline);
        Assert.Equal("An administrator has to set up sharing.", w.AHero.Line);
        Assert.Equal(Visibility.Hidden, w.AAction.Visibility);   // Set up would only refuse (sgc-labs/PuddleJumper#201)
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
    public void BackOnScreenItShowsWhatTheTrayKnowsNowAtOnceNotWhatItShowedWhenItWent() => Sta.Run(() =>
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
        w.Apply(Reading(), Taken);   // Running: the button says Pause
        return w;
    }

    private static void Click(PjWindow w) => w.AAction.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    [Fact]
    public void PressingPauseAsksForPauseOnceEvenIfPressedAgainWhileItWorks() => Sta.Run(() =>
    {
        List<ControlAction> asked = [];
        TaskCompletionSource<ControlResult> held = new();
        var w = ButtonWindow((action, _) => { asked.Add(action); return held.Task; });
        Click(w);
        Assert.True(w.IsActing);
        Assert.False(w.AAction.IsEnabled);
        Click(w);                                        // pressed again while the first is still working
        Click(w);
        Assert.Equal([ControlAction.Pause], asked);
        held.SetResult(ControlResult.Done);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.True(w.AAction.IsEnabled);
        Assert.Single(asked);
        w.Close();
    });

    [Fact]
    public void WhatAFailedPressCameToStaysOnScreenForTheNextReadingToNotReplace() => Sta.Run(() =>
    {
        var w = ButtonWindow((_, _) => Task.FromResult(ControlResult.Refused));
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Refused), w.AHero.Line);
        Assert.NotEmpty(w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void ARunThatThrowsIsSaidAsFailedNotAnUnhandledException() => Sta.Run(() =>
    {
        var w = ButtonWindow((_, _) => throw new InvalidOperationException("boom"));
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Failed), w.AHero.Line);
        Assert.True(w.AAction.IsEnabled);
        w.Close();
    });

    [Fact]
    public void AcceptedStartSaysStartingUpAndNotInstalledSaysNothingIsSetUp() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { RunAction = (_, _) => Task.FromResult(ControlResult.NotInstalled), Settle = TimeSpan.Zero, Probe = _ => Task.FromResult(ControlResult.NotInstalled) };   // Windows says the same as the press (PuddleJumper#1: never this PC's answer)
        w.Apply(null, DateTimeOffset.Now);               // not running: the button says Start
        Assert.Equal("Start sharing", w.AAction.Content);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Not set up yet", w.AHero.Headline);
        Assert.Equal("Set up", w.AAction.Content);   // a Start that can never work is not offered again: Set up is
        w.Close();
    });

    private static ElevatedOutcome Outcome(bool done, bool declined = false) => new(new ElevatedResult(done, done ? null : "no", Undone: !done), declined);

    [Fact]
    public void TheSetUpButtonRunsTheSetupOnceAndAnAcceptedOneShowsStartingUp() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0;
        TaskCompletionSource<ElevatedOutcome> held = new();
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => null, ConfirmSetUp = () => true, RunSetUp = _ => { runs++; return held.Task; } };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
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
    public void ATorWarningIsShownFirstAndANoSetsNothingUp() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0;
        ConfirmCopy? asked = null;
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => "A Tor bridge runs here.", AskYesNo = t => { asked = t; return false; }, ConfirmSetUp = () => true, RunSetUp = _ => { runs++; return Task.FromResult(Outcome(done: true)); } };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(ConfirmWords.TorOnThisPc("A Tor bridge runs here."), asked);   // the warning whole, then the question, and the two buttons
        Assert.Equal("Set it up anyway", asked!.Yes);
        Assert.Equal(0, runs);
        Assert.Equal("Nothing was changed.", w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void ATorWarningThatIsAnsweredYesGoesAheadAndTellsTheHelper() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0;
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => "A Tor bridge runs here.", AskYesNo = _ => true, ConfirmSetUp = () => true, RunSetUp = _ => { runs++; return Task.FromResult(Outcome(done: true)); } };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        w.Close();
    });

    /// <summary>The ways a read of this PC's services can be refused or fail, which the check of Tor answers with the warning for settings that could not be read.</summary>
    public static TheoryData<Type> UnreadableTor() => new() { typeof(System.Security.SecurityException), typeof(UnauthorizedAccessException), typeof(System.IO.IOException) };

    [Theory]
    [MemberData(nameof(UnreadableTor))]
    public void ATorCheckThatCannotLookAtThisPcGivesTheCouldNotCheckWarningNotNoneAndDoesNotSayTorIsHere(Type failure)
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

    [Theory]
    [MemberData(nameof(UnreadableTor))]
    public void SetUpOnAPcWhoseServicesCannotBeReadAsksFirstAndGoesAheadOnYesInsteadOfSendingThePersonRoundAgain(Type failure) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0;
        ConfirmCopy? asked = null;
        bool yes = false;
        var w = new PjWindow
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
            CheckTor = () => PjWindow.CheckTorOn(() => throw (Exception)Activator.CreateInstance(failure)!),
            AskYesNo = t => { asked = t; return yes; },
            ConfirmSetUp = () => true,
            RunSetUp = _ => { runs++; return Task.FromResult(Outcome(done: true)); },
        };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(ConfirmWords.TorOnThisPc(TorOnPc.CouldNotCheckWarning), asked);   // it asked (before: it went straight to the helper, which refused, and the person was sent round again)
        Assert.Equal(0, runs);                                                  // and a no sets nothing up
        yes = true;
        asked = null;
        Click(w);
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));                 // a yes goes ahead
        Assert.NotNull(asked);
        w.Close();
    });

    private static ElevatedOutcome TorFoundRefusal(ElevatedWhy why = ElevatedWhy.TorBridgeNotConfirmed) =>
        new(new ElevatedResult(false, ElevatedReasons.Say(why), Undone: true, why), Declined: false);

    /// <summary>The helper's refusals for Tor it found, and the warning the question asked again shows for each when the app's own look could not see this PC (sgc-labs/sgc-shared#37).</summary>
    public static TheoryData<ElevatedWhy, string, int, TorYes> TorFoundKinds() => new()
    {
        { ElevatedWhy.TorBridgeFound, TorOnPc.BridgeWarning, 1, TorYes.Bridge },               // the bridge named, as the question would have if the check had worked; no second look
        { ElevatedWhy.TorFoundNotChecked, TorOnPc.FoundAfterAllWarning, 1, TorYes.NotChecked },
        { ElevatedWhy.TorBridgeNotConfirmed, TorOnPc.FoundAfterAllWarning, 2, TorYes.NotChecked },  // an older helper does not say what it found: the app looks again, and this look still cannot see
    };

    [Theory]
    [MemberData(nameof(TorFoundKinds))]
    public void AYesToNotBeingAbleToLookIsNotSentToTheHelperAsAYesToTorAndTheHelperFindingTorAsksAgain(ElevatedWhy why, string warning, int expectedLooks, TorYes secondYes) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<ConfirmCopy> asked = [];
        List<TorYes> told = [];
        bool yesAgain = false;
        int looks = 0;
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => { looks++; return TorOnPc.CouldNotCheckWarning; }, ConfirmSetUp = () => true };
        w.AskYesNo = t => { asked.Add(t); return asked.Count == 1 || yesAgain; };
        w.RunSetUp = _ => { told.Add(w.TorYesPassedOn); return Task.FromResult(told.Count == 1 ? TorFoundRefusal(why) : Outcome(done: true)); };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal([ConfirmWords.TorOnThisPc(TorOnPc.CouldNotCheckWarning), ConfirmWords.TorOnThisPc(warning)], asked);   // asked again, with what the helper found
        Assert.Equal(expectedLooks, looks);
        Assert.Equal([TorYes.None], told);                                            // the yes to "cannot tell" was not passed on as a yes to Tor
        Assert.Equal("Nothing was changed.", w.AHero.Line);                           // and a no to the second question sets nothing up
        asked.Clear();
        told.Clear();
        yesAgain = true;
        Click(w);
        Assert.True(Sta.Until(() => told.Count == 2 && !w.IsActing));
        Assert.Equal([TorYes.None, secondYes], told);                                 // only the yes to the known Tor is passed on, as what it was a yes to
        w.Close();
    });

    [Fact]
    public void WhenAnOlderHelperFindsTorAfterTheFirstLookSawNoneTheAppLooksAgainAndTheQuestionNamesTheBridge() => Sta.Run(() =>
    {
        // sgc-labs/PuddleJumper#2: "with the bridge named, as the question would have if the check had worked"; a helper from before sgc-labs/sgc-shared#37 does not say what it found
        Sta.UseDispatcherContext();
        string bridge = TorOnPc.Warning([new TorService("tor", "C:\\tor\\torrc", "BridgeRelay 1", "C:\\tor\\tor.exe")])!;
        int looks = 0;
        List<ConfirmCopy> asked = [];
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, ConfirmSetUp = () => true };
        w.CheckTor = () => ++looks == 1 ? null : bridge;   // the first look sees nothing; by the second the bridge is there
        w.AskYesNo = t => { asked.Add(t); return false; };
        w.RunSetUp = _ => Task.FromResult(TorFoundRefusal(ElevatedWhy.TorBridgeNotConfirmed));
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal([ConfirmWords.TorOnThisPc(bridge)], asked);   // asked once, naming what is there, and never with the sentence that cannot say what the helper found
        Assert.Equal(2, looks);
        Assert.Equal("Nothing was changed.", w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void WhenTheFirstLookSawNoTorAndTheHelperThenFindsABridgeTheQuestionNamesTheBridgeWithoutLookingAgain() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int looks = 0;
        List<ConfirmCopy> asked = [];
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, ConfirmSetUp = () => true };
        w.CheckTor = () => { looks++; return null; };   // the app's look sees nothing, then or later
        w.AskYesNo = t => { asked.Add(t); return false; };
        w.RunSetUp = _ => Task.FromResult(TorFoundRefusal(ElevatedWhy.TorBridgeFound));
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal([ConfirmWords.TorOnThisPc(TorOnPc.BridgeWarning)], asked);   // the helper's kind names the bridge, though the app could not see it
        Assert.Equal(1, looks);
        Assert.Equal("Nothing was changed.", w.AHero.Line);
        w.Close();
    });

    [Theory]
    [InlineData(ElevatedWhy.TorBridgeFound)]
    [InlineData(ElevatedWhy.TorFoundNotChecked)]
    [InlineData(ElevatedWhy.TorBridgeNotConfirmed)]
    public void AYesToTorBeingHereIsPassedOnAndAHelperRefusalIsNotAskedAboutAgain(ElevatedWhy why) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int asked = 0, runs = 0;
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => TorOnPc.Warning([new TorService("tor", "C:\\tor\\torrc", "BridgeRelay 1", "C:\\tor\\tor.exe")]), ConfirmSetUp = () => true };
        w.AskYesNo = _ => { asked++; return true; };
        w.RunSetUp = _ => { runs++; Assert.Equal(TorYes.Bridge, w.TorYesPassedOn); return Task.FromResult(TorFoundRefusal(why)); };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal((1, 1), (asked, runs));
        w.Close();
    });

    [Fact]
    public void AYesToTorWhoseSettingsCouldNotBeReadIsNotAYesToABridgeTheHelperFinds() => Sta.Run(() =>
    {
        // sgc-labs/PuddleJumper#2: "A yes given to an unknown is never taken as a yes to a known bridge"; the helper, with administrator rights, can read a torrc the app could not
        Sta.UseDispatcherContext();
        List<ConfirmCopy> asked = [];
        List<TorYes> told = [];
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => TorOnPc.UnreadableWarning, ConfirmSetUp = () => true };
        w.AskYesNo = t => { asked.Add(t); return true; };
        w.RunSetUp = _ => { told.Add(w.TorYesPassedOn); return Task.FromResult(told.Count == 1 ? TorFoundRefusal(ElevatedWhy.TorBridgeFound) : Outcome(done: true)); };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => told.Count == 2 && !w.IsActing));
        Assert.Equal([ConfirmWords.TorOnThisPc(TorOnPc.UnreadableWarning), ConfirmWords.TorOnThisPc(TorOnPc.BridgeWarning)], asked);   // asked again, naming the bridge
        Assert.Equal([TorYes.NotChecked, TorYes.Bridge], told);                                                                      // and only that yes is passed on as a yes to a bridge
        w.Close();
    });

    [Theory]
    [InlineData(ElevatedWhy.TorFoundNotChecked)]
    [InlineData(ElevatedWhy.TorBridgeNotConfirmed)]
    public void AYesToTorWhoseSettingsCouldNotBeReadIsNotAskedAboutAgainForTheSameTor(ElevatedWhy why) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int asked = 0, runs = 0;
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => TorOnPc.UnreadableWarning, ConfirmSetUp = () => true };
        w.AskYesNo = _ => { asked++; return true; };
        w.RunSetUp = _ => { runs++; Assert.Equal(TorYes.NotChecked, w.TorYesPassedOn); return Task.FromResult(TorFoundRefusal(why)); };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal((1, 1), (asked, runs));   // the person already said yes to what the helper found: no question round and round
        w.Close();
    });

    [Fact]
    public void TheHelperIsToldOnlyWhenTheWarningWasAcceptedAndWhichWarningItWas()
    {
        const string Sid = "S-1-5-21-1-2-3-1001";
        Dictionary<string, System.Text.Json.JsonElement> none =PjWindow.SetupArguments(Sid), notChecked = PjWindow.SetupArguments(Sid, TorYes.NotChecked), bridge = PjWindow.SetupArguments(Sid, TorYes.Bridge);
        Assert.False(none.ContainsKey("torWarningAccepted") || none.ContainsKey("torNotCheckedAccepted"));
        Assert.False(notChecked.ContainsKey("torWarningAccepted"));   // never a yes to a bridge
        Assert.True(notChecked["torNotCheckedAccepted"].GetBoolean());
        Assert.True(bridge["torWarningAccepted"].GetBoolean());
        Assert.False(bridge.ContainsKey("torNotCheckedAccepted"));
    }

    [Fact]
    public void ADeclinedSetUpSaysNothingWasChangedAndKeepsOfferingIt() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => null, ConfirmSetUp = () => true, RunSetUp = _ => Task.FromResult(Outcome(done: false, declined: true)) };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Not set up yet", w.AHero.Headline);
        Assert.Equal("Set up", w.AAction.Content);
        Assert.Equal("Nothing was changed.", w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void NothingIsSetUpBeforeThePersonHasChosenAfterReadingWhatItShares() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0;
        List<string> order = [];
        var w = new PjWindow
        {
            Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero,
            CheckTor = () => { order.Add("tor"); return "A Tor bridge runs here."; },
            AskYesNo = _ => { order.Add("tor asked"); return true; },
            ConfirmSetUp = () => { order.Add("what it shares"); return false; },
            RunSetUp = _ => { runs++; return Task.FromResult(Outcome(done: true)); },
        };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(0, runs);                                   // Cancel on the confirmation: nothing was asked of Windows
        Assert.Equal("Nothing was changed.", w.AHero.Line);
        Assert.Equal("Set up", w.AAction.Content);
        Assert.Equal(["tor", "tor asked", "what it shares"], order);   // the bridge question first, then the one every person sees
        w.Close();
    });

    [Fact]
    public void TheConfirmationIsShownEveryTimeAndAYesGoesAhead() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0, shown = 0;
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => null, ConfirmSetUp = () => { shown++; return true; }, RunSetUp = _ => { runs++; return Task.FromResult(Outcome(done: true)); } };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        Assert.Equal(1, shown);
        w.Close();
    });

    [Fact]
    public void TheSetUpButtonSaysItShowsWhatTheProxySharesFirst() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Assert.Contains("Shows what Puddle Jumper shares and with whom, then puts it on this PC. Windows asks your permission first.", System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction), StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void TheNoticeSaysWhatTheSetupWillReallyDo()
    {
        string all = string.Join("\n", PuddleJumper.App.SetupNotice.Paragraphs);
        // the numbers it tells are the numbers it sends (one source), and each is in the words
        Dictionary<string, System.Text.Json.JsonElement> args = PjWindow.SetupArguments("S-1-5-21-1-2-3-1001");
        Assert.Equal(10, args["capacity"].GetInt32());
        Assert.Equal(0, args["capGB"].GetInt32());
        Assert.True(args["pauseOnBattery"].GetBoolean());
        Assert.True(args["pauseOnMetered"].GetBoolean());
        Assert.False(args.ContainsKey("rateMbit"));              // no speed limit is sent, so "no speed limit" is true
        Assert.Contains("10 people at once, no monthly limit, no speed limit, and paused while this PC is on battery or a metered connection", all, StringComparison.Ordinal);
        // who sees the address (library names and host.go:583-586) and where the data goes
        Assert.Contains("This PC's network address. The people you help can see it.", all, StringComparison.Ordinal);
        Assert.Contains("Tor Project's servers", all, StringComparison.Ordinal);
        Assert.Contains("Google", all, StringComparison.Ordinal);
        Assert.Contains("BlackBerry", all, StringComparison.Ordinal);
        Assert.Contains("passes through this PC, encrypted, and goes only to the Tor Project's server", all, StringComparison.Ordinal);
        // it starts with Windows (DelayedStart) and how to stop it
        Assert.Contains("starts sharing by itself a short while after Windows starts", all, StringComparison.Ordinal);
        Assert.Contains("press Pause sharing", all, StringComparison.Ordinal);
        Assert.Contains("press Remove Puddle Jumper", all, StringComparison.Ordinal);
        Assert.Contains("Windows will ask for your permission next.", PuddleJumper.App.SetupNotice.Lines, StringComparer.Ordinal);   // on show, once (#119)
        Assert.DoesNotContain("broker", all, StringComparison.OrdinalIgnoreCase);                 // no jargon
        Assert.DoesNotContain("relay", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("service", all, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Stargate", all, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheNoticeWindowShowsItsWordsAndHasTwoButtonsWithEnterAndEscDoingTheRightThing() => Sta.Run(() =>
    {
        var notice = new PuddleJumper.App.SetupNoticeWindow();
        Assert.Equal("Before setting up Puddle Jumper", notice.Title);   // what the window is, not only whose (issue #15)
        Assert.Equal(PuddleJumper.App.SetupNotice.Heading, notice.AHeading.Text);
        Assert.Equal(System.Windows.Automation.AutomationHeadingLevel.Level2, System.Windows.Automation.AutomationProperties.GetHeadingLevel(notice.AHeading));
        Assert.Equal(PuddleJumper.App.SetupNotice.Lines, notice.ALines.Children.OfType<System.Windows.Controls.TextBlock>().Select(t => t.Text));
        Assert.Equal(PuddleJumper.App.SetupNotice.Paragraphs, PjSetupNoticeTests.Shown(notice));   // the whole account, behind "Exactly what is shared"
        Assert.Equal("Set up", notice.ASetUp.Content);
        Assert.Equal("Cancel", notice.ACancel.Content);
        Assert.False(notice.ASetUp.IsDefault);   // no first Enter agrees: the keyboard starts on the question (PjSetupNoticeTests holds the keyboard)
        Assert.True(notice.ACancel.IsCancel);   // Esc does not
        Assert.False(notice.Chosen);
        notice.ASetUp.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(notice.Chosen);
    });

    [Fact]
    public void ASwitchedOffProxyShowsASwitchOnButtonThatAsksForExactlyThat() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Dictionary<string, System.Text.Json.JsonElement> sent = PjWindow.SwitchOnArguments();
        Assert.Equal("enabled", Assert.Single(sent).Key);   // that setting and nothing else
        Assert.True(sent["enabled"].GetBoolean());
        int runs = 0;
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, RunSwitchOn = _ => { runs++; return Task.FromResult(Outcome(done: true)); } };
        w.Apply(Reading(ProxyState.Off), Taken);
        Assert.Equal("Switched off", w.AHero.Headline);
        Assert.Equal("Switch sharing on", w.AAction.Content);
        Assert.Equal(System.Windows.Visibility.Visible, w.AAction.Visibility);
        Assert.Equal("Switch sharing on", System.Windows.Automation.AutomationProperties.GetName(w.AAction));
        Assert.Contains("Switch it on", w.AHero.Line, StringComparison.Ordinal);   // the line says what to do, in the words of the button that is there
        Click(w);
        Click(w);   // pressed again while it works
        Assert.True(Sta.Until(() => runs >= 1 && !w.IsActing));
        Assert.Equal(1, runs);
        w.Close();
    });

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
    [InlineData("set up", true)]
    [InlineData("set up", false)]
    [InlineData("switch on", true)]
    [InlineData("switch on", false)]
    public void AnUpdateWhileTheWindowWasOpenStopsSetUpAndSwitchOnBeforeAnythingIsAskedOfWindowsAndAYesOpensTheNewVersion(string which, bool yes) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int helper = 0, confirmed = 0, offered = 0, opened = 0;
        ReplacedOrNot program = new(replaced: true);
        var w = new PjWindow
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
            CheckTor = () => null,
            ConfirmSetUp = () => { confirmed++; return true; },
            RunSetUp = _ => { helper++; return Task.FromResult(Outcome(done: true)); },
            RunSwitchOn = _ => { helper++; return Task.FromResult(Outcome(done: true)); },
            ProgramCheck = program,
            OfferNewVersion = () => { offered++; return yes; },
            OpenNewVersion = () => opened++,
        };
        if (which == "set up")
        {
            w.NoteNotInstalled();
            w.Apply(null, DateTimeOffset.Now);
        }
        else { w.Apply(Reading(ProxyState.Off), Taken); }
        Click(w);
        Assert.True(Sta.Until(() => offered == 1 && !w.IsActing));
        Assert.Equal(0, helper);                 // the helper of this copy is not started: it would find nothing to run
        Assert.Equal(0, confirmed);              // and the person is not asked a question about something that cannot happen
        Assert.Equal(yes ? 1 : 0, opened);
        Assert.Equal("Nothing was changed.", w.AHero.Line);
        Assert.True(w.AAction.IsEnabled);        // the button is back: a person who says Not now is not stuck
        Assert.Equal(1, program.Looks);
        w.Close();
    });

    [Theory]
    [InlineData("set up")]
    [InlineData("switch on")]
    public void AProgramThatWasNotReplacedGoesAheadAsBefore(string which) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int helper = 0, offered = 0;
        ReplacedOrNot program = new(replaced: false);
        var w = new PjWindow
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
            CheckTor = () => null,
            ConfirmSetUp = () => true,
            RunSetUp = _ => { helper++; return Task.FromResult(Outcome(done: true)); },
            RunSwitchOn = _ => { helper++; return Task.FromResult(Outcome(done: true)); },
            ProgramCheck = program,
            OfferNewVersion = () => { offered++; return true; },
        };
        if (which == "set up")
        {
            w.NoteNotInstalled();
            w.Apply(null, DateTimeOffset.Now);
        }
        else { w.Apply(Reading(ProxyState.Off), Taken); }
        Click(w);
        Assert.True(Sta.Until(() => helper == 1 && !w.IsActing));
        Assert.Equal(0, offered);
        w.Close();
    });

    [Fact]
    public void AnUpdateWhileTheWindowWasOpenDoesNotStopPauseBecausePausingNeedsNoHelperOfThisCopy() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<ControlAction> done = [];
        var w = new PjWindow
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
            ProgramCheck = new ReplacedOrNot(replaced: true),
            OfferNewVersion = () => throw new InvalidOperationException("pause must never ask about a new version"),
            RunAction = (action, _) => { done.Add(action); return Task.FromResult(ControlResult.Done); },
        };
        w.Apply(Reading(ProxyState.Running), Taken);
        Click(w);
        Assert.True(Sta.Until(() => done.Count == 1 && !w.IsActing));
        Assert.Equal(ControlAction.Pause, done.Single());
        w.Close();
    });

    [Fact]
    public void ASwitchOnThePersonDeclinedSaysNothingWasChanged() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, RunSwitchOn = _ => Task.FromResult(Outcome(done: false, declined: true)) };
        w.Apply(Reading(ProxyState.Off), Taken);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Nothing was changed.", w.AHero.Line);
        w.Close();
    });

    [Theory]
    [InlineData("open", "Your network does not limit who can connect.")]
    [InlineData("unrestricted", "Your network does not limit who can connect.")]
    [InlineData("moderate", "Your router only lets in connections it is expecting, as most home routers do. So Puddle Jumper can help some people but not others. Nothing is wrong, and nothing needs changing.")]
    [InlineData("strict", "Your router only lets in connections it is expecting, as most home routers do. So Puddle Jumper can help some people but not others. Nothing is wrong, and nothing needs changing.")]
    [InlineData("restricted", "Your router only lets in connections it is expecting, as most home routers do. So Puddle Jumper can help some people but not others. Nothing is wrong, and nothing needs changing.")]
    [InlineData("unknown", "Puddle Jumper does not know yet what your network allows.")]
    public void TheNetworkLineSaysWhatTheLibrarysWordMeans(string nat, string sentence) => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading() with { NatType = nat, Version = string.Empty }, Taken);
        Assert.Equal(sentence + SnowflakeSummary.WorkingMore, w.ADetails.Text);
        Assert.DoesNotContain("works with everyone", w.ADetails.Text, StringComparison.Ordinal);   // an open network can serve any visitor; it does not mean everyone is sent
        w.Close();
    });

    [Fact]
    public void PauseAndContinueSayWhatTheyDoToAScreenReader() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        Assert.Equal("Stops sharing until you continue or restart this PC. Anyone being helped is moved to another volunteer.", System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
        w.Apply(Reading(ProxyState.PausedByUser), Taken);
        Assert.Equal("Starts sharing again. It can take a few minutes to start.", System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
        Assert.Equal(SnowflakeSummary.Of(Reading(ProxyState.PausedByUser)).Line, w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void AFailedSetUpLeavesTheSetUpButton() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => null, ConfirmSetUp = () => true, RunSetUp = _ => Task.FromResult(Outcome(done: false)) };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Not set up yet", w.AHero.Headline);
        Assert.Equal("Set up", w.AAction.Content);
        w.Close();
    });

    private const string ShortReason = "Use the Windows account that set up sharing.";   // eight words: a line
    private const string LongReason = "Windows did not let the setup finish. Nothing was changed.";   // ten: more than a line

    private static ElevatedOutcome Failed(string? reason, bool undone = true) => new(new ElevatedResult(false, reason, undone), Declined: false);

    [Theory]
    [InlineData(ShortReason, true, ShortReason)]   // a reason that is a line is said as it is
    [InlineData(LongReason, true, ElevatedProgressModel.NothingChangedLine)]   // a longer one is on the progress window; the line says what is true of the PC
    [InlineData(LongReason, false, ElevatedProgressModel.PartDoneLine)]
    [InlineData(null, true, ElevatedProgressModel.NothingChangedLine)]
    [InlineData("  ", false, ElevatedProgressModel.PartDoneLine)]
    public void WhenSetUpFailsTheMainWindowSaysSoInALineAfterTheProgressWindowIsGone(string? reason, bool undone, string line) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => null, ConfirmSetUp = () => true, RunSetUp = _ => Task.FromResult(Failed(reason, undone)) };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Not set up yet", w.AHero.Headline);
        Assert.Equal(line, w.AHero.Line);   // not a bare "Not set up yet"
        Assert.InRange(w.AHero.Line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 1, 8);   // a line: the design's eight words
        w.Apply(null, DateTimeOffset.Now.AddSeconds(30));   // the next readings do not wipe it for a minute
        Assert.Equal(line, w.AHero.Line);
        w.Apply(null, DateTimeOffset.Now.AddMinutes(5));    // but it does not stay for ever
        Assert.NotEqual(line, w.AHero.Line);
        w.Close();
    });

    [Theory]
    [InlineData("check")]     // reading the registry and tor's settings
    [InlineData("confirm")]   // the window that says what is shared
    [InlineData("helper")]    // the run itself
    public void WhenSomethingInSetUpThrowsTheWindowSaysItDidNotFinishAndOnlySaysNothingWasChangedIfTheHelperWasNeverAsked(string where) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
            CheckTor = () => where == "check" ? throw new InvalidOperationException("registry") : null,
            ConfirmSetUp = () => where == "confirm" ? throw new InvalidOperationException("window") : true,
            RunSetUp = _ => where == "helper" ? throw new System.IO.IOException("pipe") : Task.FromResult(Outcome(done: true)),
        };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);   // an exception here would reach the dispatcher and end the test host
        Assert.True(Sta.Until(() => !w.IsActing));
        // before the helper was asked, nothing can have been changed; once it was asked and then threw (the pipe broke), what it did is not known
        Assert.Equal(where == "helper" ? ElevatedProgressModel.PartDoneLine + " Try again." : ElevatedProgressModel.NothingChangedLine + " Try again.", w.AHero.Line);   // the progress window's own lines
        Assert.True(w.AAction.IsEnabled);
        Assert.Equal("Set up", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void WhenSwitchingOnFailsTheWindowSaysSoAndWhenItThrowsItDoesToo() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, RunSwitchOn = _ => Task.FromResult(Failed(ShortReason)) };
        w.Apply(Reading(ProxyState.Off), Taken);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(ShortReason, w.AHero.Line);
        w.Close();

        var t = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, RunSwitchOn = _ => throw new System.IO.IOException("pipe") };
        t.Apply(Reading(ProxyState.Off), Taken);
        Click(t);
        Assert.True(Sta.Until(() => !t.IsActing));
        Assert.Equal(ElevatedProgressModel.PartDoneLine + " Try again.", t.AHero.Line);   // the helper was asked: nothing is said about what it changed
        Assert.True(t.AAction.IsEnabled);
        t.Close();
    });

    [Fact]
    public void AProxyThatIsNotThereIsFoundByAskingWindowsAndOffersSetUp() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.NotInstalled) };
        w.Apply(null, DateTimeOffset.Now);
        Assert.Equal("Start sharing", w.AAction.Content);   // until Windows has been asked
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Assert.Equal("Set up", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void TheSettingsButtonIsThereOnceTheProxyIsSetUpAndNotBefore() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.NoteNotInstalled();
        w.Apply(null, Taken);
        Assert.Equal(Visibility.Collapsed, w.ASettings.Visibility);
        w.Apply(Reading(), Taken.AddSeconds(5));
        Assert.Equal(Visibility.Visible, w.ASettings.Visibility);
        w.Close();
    });

    [Fact]
    public void TheSettingsButtonOpensTheSettingsInUseAndARemovalMakesItNotSetUp() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SnowflakeSettings? shown = null;
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.NotInstalled), ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true), ShowSettings = (s, _) => { shown = s; return true; }, ReadSpeedMbit = () => 0 };
        w.Apply(Reading(), Taken);
        w.ASettings.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(Sta.Until(() => shown is not null));
        Assert.Equal(7, shown!.Capacity);
        w.Apply(null, Taken.AddSeconds(5));
        Assert.Equal("Set up", w.AAction.Content);   // removed through the window: nothing is set up now
        w.Close();
    });

    [Fact]
    public void SettingsThatCannotBeReadAreSaidAndNoWindowOpens() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        bool opened = false;
        var w = new PjWindow { ReadSettings = () => null, ShowSettings = (_, _) => { opened = true; return false; } };
        w.Apply(Reading(), Taken);
        w.ASettings.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.False(opened);
        Assert.Equal("Settings could not be read.", w.AHero.Line);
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

    [Fact]
    public void TheSetupAsksForTheNumbersANewProxyStartsWithAndNothingElse()
    {
        var args = PjWindow.SetupArguments("S-1-5-21-1-2-3-1001");
        Assert.Equal(["capDay", "capGB", "capacity", "pauseOnBattery", "pauseOnMetered", "userSid"], args.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(10, args["capacity"].GetInt32());
        Assert.True(args["pauseOnBattery"].GetBoolean());
        Assert.Equal("S-1-5-21-1-2-3-1001", args["userSid"].GetString());
        // and they are ones the setup accepts
        Assert.Equal(6, new SnowflakeSetup(null!, null!, null!, null!, null!, new string('a', 64), @"C:ProgramDataSgcSnowflake").Plan(args).Count);
    }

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
                return false;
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
    public void SettingsFromTheTrayWhileTheFirstLookIsStillCheckingAsksAndSaysItIsStillWorking() => Sta.Run(() =>
    {
        (PjWindow w, _, _) = Polling(ControlResult.Done);   // Windows: the service is there and not stopped, yet nothing answers: still Checking
        int shown = 0;
        w.ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true);
        w.ReadSpeedMbit = () => 0;
        w.ShowSettings = (_, _) => { shown++; return false; };
        Assert.NotEqual(Visibility.Visible, w.ASettings.Visibility);   // the first look has not answered: the window's own Settings button is not there either
        Task checking = w.OpenSettingsAsync();                          // the tray's Settings, from a menu that was open when the window began to look
        Assert.True(Sta.Until(() => checking.IsCompleted));
        Assert.Equal(0, shown);
        Assert.Equal(PjWindow.StillWorking, w.AHero.Line);              // never a menu item that does nothing and says nothing
        w.Close();
    });

    [Fact]
    public void SettingsFromTheTrayWhenNothingIsSetUpDoNotOpenAndTheWindowOffersToSetUp() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int shown = 0;
        var w = new PjWindow { ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true), ReadSpeedMbit = () => 0, ShowSettings = (_, _) => { shown++; return false; } };
        w.NoteNotInstalled();                                           // nothing is set up: the window offers to set it up, and has no Settings button
        w.Apply(null, Taken);
        Assert.Equal("Set up", w.AAction.Content);
        Assert.Equal(Visibility.Collapsed, w.ASettings.Visibility);
        Task notSetUp = w.OpenSettingsAsync();
        Assert.True(Sta.Until(() => notSetUp.IsCompleted));
        Assert.Equal(0, shown);
        w.Apply(Reading(), Taken.AddSeconds(5));                        // once sharing is known to be set up the same call opens them
        Task known = w.OpenSettingsAsync();
        Assert.True(Sta.Until(() => known.IsCompleted));
        Assert.Equal(1, shown);
        w.Close();
    });

    [Fact]
    public void SettingsFromTheTrayOpenOnAHiddenWindowWhoseSharedStateAlreadyHoldsARealReading() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ProxyStatus status = new();
        _ = status.Show(Reading(), Taken);                              // what the tray read at sign-in: the window has not looked itself
        int shown = 0;
        var w = new PjWindow(status) { ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true), ReadSpeedMbit = () => 0, ShowSettings = (_, _) => { shown++; return false; } };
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
        var w = new PjWindow { ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true), ReadSpeedMbit = () => 0, ShowSettings = (_, _) => { shown++; return fail ? throw new InvalidOperationException("no window") : false; } };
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
        var w = new PjWindow { RunAction = (_, _) => held.Task, Settle = TimeSpan.Zero, Probe = _ => Task.FromResult(ControlResult.Done), ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true), ReadSpeedMbit = () => 0, ShowSettings = (_, _) => { shown++; return false; } };
        w.Apply(Reading(), Taken);
        w.AAction.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(w.IsActing);
        Task asked = w.OpenSettingsAsync();           // chosen in the tray while Pause is working
        Assert.True(asked.IsCompleted);
        Assert.Equal(0, shown);
        held.SetResult(ControlResult.Done);
        Assert.True(Sta.Until(() => !w.IsActing));
        w.Close();
    });

    [Fact]
    public void AboutOpenedAgainWhileOpenBringsTheOpenOneForwardNotASecond() => Sta.Run(() =>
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

    [Fact]
    public void ANetworkNotTestedYetIsSaidSo() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading() with { NatType = "unknown", Version = string.Empty }, Taken);
        Assert.Equal("Puddle Jumper does not know yet what your network allows." + SnowflakeSummary.WorkingMore, w.ADetails.Text);
        w.Close();
    });
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void AStricterNetworkIsACalmNoteInTheGoodStateWhetherOrNotSomeoneIsConnectedAndNoVersionIsShown(int people) => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading() with { NatType = "strict", ClientsNow = people, Version = "1" }, Taken);
        Assert.Equal(SummaryLevel.Good, w.AHero.Level);   // never the amber triangle: it is a limit, not a fault
        Assert.Equal("Your network limits who you can help.", w.AHero.Line);
        Assert.Equal(people == 0 ? "Ready to share" : "Helping 3 people", w.AHero.Headline);
        Assert.Contains("Nothing is wrong, and nothing needs changing.", w.ADetails.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("ersion", w.ADetails.Text, StringComparison.Ordinal);   // "Proxy version 1" meant nothing to a person (sgc-labs/Chappaai#220); the app's own version is in About
        Assert.DoesNotContain("ersion", w.AHero.Line, StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void TheLongestStateFitsTheWindowAndWhatDoesNotFitScrollsInsteadOfBeingCutOff() => Sta.Run(() =>
    {
        var w = new PjWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false };
        w.Apply(Reading() with { BrokerOk = false, ClientsNow = 0 }, Taken);   // a warning with its line, the two figures and the longest explanation
        w.Show();
        w.UpdateLayout();
        System.Windows.Controls.ScrollViewer scroll = w.AScroll;
        Point bottom = w.AFigures.TranslatePoint(new Point(0, w.AFigures.ActualHeight), scroll);
        Assert.True(bottom.Y <= scroll.ViewportHeight + 0.5, "the figures are inside the window at its usual size");
        Assert.True(w.ALearn.IsVisible);   // and so is the way to the explanation
        Assert.True(scroll.ScrollableHeight <= ScrollAccess.ScrollTolerance, $"{scroll.ScrollableHeight} is hidden");   // a fraction of a pixel of rounding is not something to scroll to (sgc-labs/Chappaai#256)
        Assert.False(scroll.IsTabStop);
        Assert.Equal(Visibility.Collapsed, scroll.ComputedVerticalScrollBarVisibility);   // and shows no scroll bar
        w.ALearn.IsExpanded = true;       // opened: it may be longer than the window, and is then reached by scrolling
        w.UpdateLayout();
        bool scrolls = ScrollAccess.NeedsScrolling(scroll.ScrollableHeight);   // the rule the window uses, not "anything above 0" (sgc-labs/Chappaai#256)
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
    public void TheMainWindowAPixelTooShortForWhatItShowsHasNoScrollStopAndAFewUnitsTooShortItHasOne(int percent) => Sta.Run(() =>
    {
        // The main window is where a scroll bar and a tab stop were seen for about a pixel of rounding (sgc-labs/Chappaai#256). Its height is made to the pixel here, from what it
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
