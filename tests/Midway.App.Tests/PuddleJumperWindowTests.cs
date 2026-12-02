// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using Midway.Core;
using PjWindow = PuddleJumper.App.MainWindow;

namespace Midway.App.Tests;

/// <summary>Puddle Jumper's main window shows what the proxy says, never more or less (issue #169). Built, never shown.</summary>
public sealed class PuddleJumperWindowTests
{
    private static readonly DateTimeOffset Taken = new(2026, 12, 2, 9, 5, 7, TimeSpan.Zero);

    private static SnowflakeReading Reading(ProxyState state = ProxyState.Running) => new()
    {
        State = state,
        ClientsNow = 3,
        NatType = "unrestricted",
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
        Assert.Equal("Looking for the proxy…", w.AHeadline.Text);
        Assert.Equal(string.Empty, w.ATotals.Text);
        w.Close();
    });

    [Fact]
    public void ARunningProxyShowsTheSentenceTheTotalsAndTheDetails() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        Assert.Equal("Helping 3 people right now.", w.AHeadline.Text);
        Assert.Equal(Visibility.Collapsed, w.ANextStep.Visibility);
        Assert.Equal(SnowflakeSummary.Totals(Reading()), w.ATotals.Text);
        Assert.Contains("Your network works with everyone", w.ADetails.Text, StringComparison.Ordinal);
        Assert.Contains("Proxy version 0.9.0", w.ADetails.Text, StringComparison.Ordinal);
        Assert.StartsWith("Updated ", w.AUpdated.Text, StringComparison.Ordinal);
        Assert.Equal("Working", AutomationProperties.GetName(w.ADot));
        w.Close();
    });

    [Fact]
    public void NoAnswerShowsTheProblemItsNextStepAndNoTotals() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        w.Apply(null, Taken);
        Assert.Equal("The proxy is not running.", w.AHeadline.Text);
        Assert.Equal(Visibility.Visible, w.ANextStep.Visibility);
        Assert.Equal("Press Start to turn it on.", w.ANextStep.Text);
        Assert.Equal("Start", w.AAction.Content);
        Assert.Equal(string.Empty, w.ATotals.Text);
        Assert.Equal(string.Empty, w.ADetails.Text);
        Assert.Equal("Not working", AutomationProperties.GetName(w.ADot));
        w.Close();
    });

    [Theory]
    [InlineData(ProxyState.PausedByUser, "Not helping right now")]
    [InlineData(ProxyState.PausedOnBattery, "Not helping right now")]
    [InlineData(ProxyState.Error, "Not working")]
    public void EachStateTellsAScreenReaderTheLevelAsWellAsTheColour(ProxyState state, string name) => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(state), Taken);
        Assert.Equal(name, AutomationProperties.GetName(w.ADot));
        w.Close();
    });

    [Fact]
    public void TheDotChangesColourWithTheLevelOutsideHighContrast() => Sta.Run(() =>
    {
        if (SystemParameters.HighContrast) { return; }   // in high contrast the dot is one system colour by design
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        Color good = ((SolidColorBrush)w.ADot.Fill).Color;
        w.Apply(Reading(ProxyState.Error), Taken);
        Color problem = ((SolidColorBrush)w.ADot.Fill).Color;
        Assert.NotEqual(good, problem);
        w.Close();
    });

    [Theory]
    [InlineData(ProxyState.Running, "Pause")]
    [InlineData(ProxyState.Starting, "Pause")]
    [InlineData(ProxyState.PausedByUser, "Continue")]
    [InlineData(ProxyState.PausedOnBattery, null)]
    [InlineData(ProxyState.PausedByCap, null)]
    [InlineData(ProxyState.Off, null)]
    [InlineData(ProxyState.Error, null)]
    public void TheButtonOffersWhatThePersonCanDoInThatState(ProxyState state, string? label) => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(state), Taken);
        Assert.Equal(label is null ? Visibility.Collapsed : Visibility.Visible, w.AAction.Visibility);
        if (label is not null) { Assert.Equal(label, w.AAction.Content); }
        Assert.True(w.AAction.IsEnabled);
        w.Close();
    });

    [Fact]
    public void WithNoAnswerTheButtonStartsTheProxy() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.Apply(Reading(), Taken);
        Assert.Equal("Pause", w.AAction.Content);
        w.Apply(null, Taken);
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        Assert.Equal("Start", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void AfterStartIsAcceptedItSaysStartingUpThenDidNotStayOn() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.NoteStartPressed(Taken);
        w.Apply(null, Taken.AddSeconds(5));
        Assert.Equal("Starting up.", w.AHeadline.Text);
        Assert.Equal(Visibility.Collapsed, w.AAction.Visibility);
        w.Apply(null, Taken.AddSeconds(31));
        Assert.Equal("The proxy did not stay on.", w.AHeadline.Text);
        Assert.Equal("Start", w.AAction.Content);
        w.Apply(Reading(), Taken.AddSeconds(40));
        w.Apply(null, Taken.AddSeconds(50));
        Assert.Equal("The proxy is not running.", w.AHeadline.Text);   // an answer ended the story of that start
        w.Close();
    });

    [Fact]
    public void AProxyThatIsNotSetUpOffersToSetItUp() => Sta.Run(() =>
    {
        var w = new PjWindow();
        w.NoteNotInstalled();
        w.Apply(null, Taken);
        Assert.Equal("The proxy is not set up on this PC yet.", w.AHeadline.Text);
        Assert.Equal("Set up", w.AAction.Content);
        w.Apply(Reading(), Taken.AddSeconds(5));
        Assert.Equal("Pause", w.AAction.Content);   // once it answers, that is forgotten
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

    private static PjWindow ButtonWindow(Func<ControlAction, CancellationToken, Task<ControlResult>> run)
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { RunAction = run, Settle = TimeSpan.Zero };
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
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Refused), w.ANextStep.Text);
        Assert.Equal(Visibility.Visible, w.ANextStep.Visibility);
        w.Close();
    });

    [Fact]
    public void ARunThatThrowsIsSaidAsFailedNotAnUnhandledException() => Sta.Run(() =>
    {
        var w = ButtonWindow((_, _) => throw new InvalidOperationException("boom"));
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Failed), w.ANextStep.Text);
        Assert.True(w.AAction.IsEnabled);
        w.Close();
    });

    [Fact]
    public void AcceptedStartSaysStartingUpAndNotInstalledSaysNothingIsSetUp() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { RunAction = (_, _) => Task.FromResult(ControlResult.NotInstalled), Settle = TimeSpan.Zero };
        w.Apply(null, DateTimeOffset.Now);               // not running: the button says Start
        Assert.Equal("Start", w.AAction.Content);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("The proxy is not set up on this PC yet.", w.AHeadline.Text);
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
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => null, RunSetUp = _ => { runs++; return held.Task; } };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Click(w);   // pressed again while it works
        Assert.True(w.IsActing);
        Assert.False(w.AAction.IsEnabled);
        held.SetResult(Outcome(done: true));
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(1, runs);
        Assert.Equal("Starting up.", w.AHeadline.Text);
        w.Close();
    });

    [Fact]
    public void ATorWarningIsShownFirstAndANoSetsNothingUp() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0;
        string? asked = null;
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => "A Tor bridge runs here.", AskYesNo = t => { asked = t; return false; }, RunSetUp = _ => { runs++; return Task.FromResult(Outcome(done: true)); } };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Contains("A Tor bridge runs here.", asked, StringComparison.Ordinal);
        Assert.Contains("set it up anyway", asked, StringComparison.Ordinal);
        Assert.Equal(0, runs);
        Assert.Equal("Nothing was changed.", w.ANextStep.Text);
        w.Close();
    });

    [Fact]
    public void ATorWarningThatIsAnsweredYesGoesAheadAndTellsTheHelper() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0;
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => "A Tor bridge runs here.", AskYesNo = _ => true, RunSetUp = _ => { runs++; return Task.FromResult(Outcome(done: true)); } };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        w.Close();
    });

    [Fact]
    public void TheHelperIsToldOnlyWhenTheWarningWasAccepted()
    {
        Assert.False(PjWindow.SetupArguments("S-1-5-21-1-2-3-1001").ContainsKey("torWarningAccepted"));
        Assert.True(PjWindow.SetupArguments("S-1-5-21-1-2-3-1001", torWarningAccepted: true)["torWarningAccepted"].GetBoolean());
    }

    [Fact]
    public void ADeclinedSetUpSaysNothingWasChangedAndKeepsOfferingIt() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => null, RunSetUp = _ => Task.FromResult(Outcome(done: false, declined: true)) };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("The proxy is not set up on this PC yet.", w.AHeadline.Text);
        Assert.Equal("Set up", w.AAction.Content);
        Assert.Equal("Nothing was changed.", w.ANextStep.Text);
        w.Close();
    });

    [Fact]
    public void AFailedSetUpLeavesTheSetUpButton() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, CheckTor = () => null, RunSetUp = _ => Task.FromResult(Outcome(done: false)) };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("The proxy is not set up on this PC yet.", w.AHeadline.Text);
        Assert.Equal("Set up", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void AProxyThatIsNotThereIsFoundByAskingWindowsAndOffersSetUp() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { Probe = _ => Task.FromResult(ControlResult.NotInstalled) };
        w.Apply(null, DateTimeOffset.Now);
        Assert.Equal("Start", w.AAction.Content);   // until Windows has been asked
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
        Assert.Equal("The proxy's settings could not be read.", w.ANextStep.Text);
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
        Assert.Equal(["capDay", "capGB", "capacity", "pauseOnBattery", "userSid"], args.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(10, args["capacity"].GetInt32());
        Assert.True(args["pauseOnBattery"].GetBoolean());
        Assert.Equal("S-1-5-21-1-2-3-1001", args["userSid"].GetString());
        // and they are ones the setup accepts
        Assert.Equal(6, new SnowflakeSetup(null!, null!, null!, null!, null!, new string('a', 64), @"C:ProgramDataMidwaySnowflake").Plan(args).Count);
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
    public void SettingsThatFailToOpenAreSaidAndCanBeTriedAgain() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        bool fail = true;
        int shown = 0;
        var w = new PjWindow { ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true), ReadSpeedMbit = () => 0, ShowSettings = (_, _) => { shown++; return fail ? throw new InvalidOperationException("no window") : false; } };
        w.Apply(Reading(), Taken);
        Task first = w.OpenSettingsAsync();
        Assert.True(Sta.Until(() => first.IsCompleted));
        Assert.Equal("The settings could not be opened. Try again in a moment.", w.ANextStep.Text);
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
        var w = new PjWindow { RunAction = (_, _) => held.Task, Settle = TimeSpan.Zero, ReadSettings = () => new SnowflakeSettings(7, 1234, 0, 1, false, true), ReadSpeedMbit = () => 0, ShowSettings = (_, _) => { shown++; return false; } };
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
        Assert.Equal("Your network has not been checked yet", w.ADetails.Text);
        w.Close();
    });
    [Fact]
    public void TheLongestStateFitsTheWindowAndWhatDoesNotFitScrollsInsteadOfBeingCutOff() => Sta.Run(() =>
    {
        var w = new PjWindow { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false };
        w.Apply(Reading() with { BrokerOk = false, ClientsNow = 0 }, Taken);   // a two-line headline, a next step, totals and details
        w.Show();
        w.UpdateLayout();
        System.Windows.Controls.ScrollViewer scroll = Assert.IsType<System.Windows.Controls.ScrollViewer>(w.ADetails.Parent is System.Windows.Controls.Panel p ? p.Parent : null);
        Point bottom = w.ADetails.TranslatePoint(new Point(0, w.ADetails.ActualHeight), scroll);
        Assert.True(bottom.Y <= scroll.ViewportHeight + 0.5, "the last line is inside the window at its usual size");
        Assert.Equal(0, scroll.ScrollableHeight, 0.5);
        w.Height = w.MinHeight;   // the smallest the window can be: the rest is reached by scrolling, never lost
        w.UpdateLayout();
        Assert.Equal(System.Windows.Controls.ScrollBarVisibility.Auto, scroll.VerticalScrollBarVisibility);
        Assert.True(scroll.ScrollableHeight >= 0);
        w.Close();
    });
}
