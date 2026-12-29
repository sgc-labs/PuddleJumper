// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class WindowAccessTests
{
    [Fact]
    public void TheHeroSaysItsLevelInWordsAndHidesItsPicture() => Sta.Run(() =>
    {
        ProxyStatus status = new();
        _ = status.NoteProgram(SharingProgramState.UpToDate);
        PjMain w = new(status);
        w.Apply(Running, DateTimeOffset.Now);
        Assert.Equal("Helping 3 people now. " + SnowflakeSummary.HelpingLine, Peer(w.AHero.Statement!).GetName());
        Assert.Equal("AHero", Peer(w.AHero.Statement!).GetAutomationId());   // the installer test finds the state by it (docs/audit/lifecycle.json)
        Assert.Equal(("ASettings", "Settings"), (Peer(w.ASettings).GetAutomationId(), Peer(w.ASettings).GetName()));   // and it opens Settings, then presses the button, by theirs
        Assert.Equal("AAction", Peer(w.AAction).GetAutomationId());
        Assert.Equal("Working", Peer(w.AHero.Statement!).GetItemStatus());   // the shape is a picture: the level is said in words
        Assert.Empty(Peer(w.AHero.Statement!).GetChildren() ?? []);
        w.Apply(Running with { State = ProxyState.PausedByUser, Stop = new StopFound(true, TimeNotKnown: true) }, DateTimeOffset.Now);
        Assert.Equal("Stopped. It stays off until you start it.", Peer(w.AHero.Statement!).GetName());
        Assert.Equal("Not helping right now", Peer(w.AHero.Statement!).GetItemStatus());
        w.Close();
    });

    /// <summary>Another account whose sharing is on, with or without servers that did not answer up to an hour ago: neither "not helping right now" nor "working" is known.</summary>
    [Fact]
    public void SharingThatIsOnElsewhereIsNeverCalledNotHelping() => Sta.Run(() =>
    {
        PjMain w = new();
        SharedNumbers numbers = new(DateTimeOffset.UtcNow, 8, 350, new DateOnly(2026, 12, 1), 44, 4600) { ServersAnswered = false };
        ProxyView silent = new(null, SnowflakeSummary.WithNumbers(SnowflakeSummary.SharingWithoutNumbers, numbers), ControlAction.Stop, DateTimeOffset.Now);
        ProxyView old = silent with { Summary = SnowflakeSummary.SharingWithoutNumbers };
        w.ApplyView(silent);
        Assert.Equal("Switched on", Peer(w.AHero.Statement!).GetItemStatus());
        Assert.True(w.HelpingNow());   // a removal still warns
        w.ApplyView(old);
        Assert.Equal("Switched on", Peer(w.AHero.Statement!).GetItemStatus());

        Assert.Equal(RingState.Off, w.APicture.State);   // it may be paused, so the ring is never lit for it
        w.Close();
    });

    [Fact]
    public void TodayReadsFigureFirstAndThePictureIsNotMet() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        w.Apply(Running with { DayConnections = 5, DayKB = 350, PeriodConnections = 41, PeriodKB = 4600 }, DateTimeOffset.Now);
        Assert.Equal("8 connections today", Peer(w.AFigure).GetName());   // 5 ended and the 3 connected now
        Looks.ShowOutOfSight(w);
        Assert.DoesNotContain(Looks.ControlView(w), p => p is UIElementAutomationPeer { Owner: RingPicture });   // the words under it say the same
        w.Close();
    });

    [Fact]
    public void TheMainButtonNamesAndExplainsItsAction() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        Assert.Equal("Stop sharing", Peer(w.AAction).GetName());
        Assert.Equal(SwitchNotes.StopHelp, AutomationProperties.GetHelpText(w.AAction));
        w.Apply(null, DateTimeOffset.Now);
        Assert.Equal("Start sharing", Peer(w.AAction).GetName());
        Assert.Equal(SwitchNotes.StartHelp, AutomationProperties.GetHelpText(w.AAction));
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Assert.Equal("Start sharing", Peer(w.AAction).GetName());
        Assert.Contains("Windows asks for your permission", AutomationProperties.GetHelpText(w.AAction), StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void TabGoesLearnMoreTheButtonThenTheBar() => Sta.Run(() =>
    {
        PjMain w = new() { Probe = _ => Task.FromResult(ControlResult.NotAllowed) };   // shown, it asks Windows about sharing and learns nothing
        w.Apply(Running, DateTimeOffset.Now);
        Looks.ShowOutOfSight(w);
        ((UIElement)w.AHero.Template.FindName("AMore", w.AHero)).Focus();
        Assert.Equal(["Stop sharing", "3 connections today", "Settings", "About"], TabOrder(w).Where(NotTheScrollArea).Take(4));   // the button under the words, then the bar
        w.Apply(null, DateTimeOffset.Now);                                             // no reading: still an explanation to open, and the action is Start
        w.ASettings.Focus();
        Assert.Equal(["About", "Move window", "Learn more about the problem", "Start sharing"], TabOrder(w).Where(NotTheScrollArea).Take(4));   // round the end of the window
        w.Close();
    });

    [Fact]
    public void TheMainWindowTakesTheKeyboardOnlyIfFree() => Sta.Run(() =>
    {
        PjMain w = new();
        Looks.ShowOutOfSight(w);
        Assert.Same(w.AHero.Statement, Looks.Focused(w));    // before any answer there is nothing to press: it starts on what the window says
        w.Apply(Running, DateTimeOffset.Now);
        Assert.Same(w.AAction, Looks.Focused(w));            // the button that acts has it: Space or Enter does it
        w.ASettings.Focus();
        w.Apply(null, DateTimeOffset.Now);
        Assert.Same(w.ASettings, Looks.Focused(w));          // never taken from where the person put it
        w.Close();
    });

    [Fact]
    public void TheKeyboardMovesOnWhenTheButtonItWasOnGoesAway() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        Looks.ShowOutOfSight(w);
        _ = w.AAction.Focus();
        // Start was accepted: "starting up" offers nothing, so the button is hidden
        w.NoteStartAccepted(DateTimeOffset.Now);
        w.Apply(null, DateTimeOffset.Now);
        Assert.False(w.AAction.IsVisible);
        Assert.Same(w.AHero.Statement, Looks.Focused(w));
        w.Close();
    });

    /// <summary>A state with neither a button nor Settings: the keyboard goes to the statement, not to a Settings that is hidden in the same moment.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheKeyboardGoesToTheStatementWhenSettingsGoesAwayToo(bool fromTheAction) => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        Looks.ShowOutOfSight(w);
        Assert.True((fromTheAction ? w.AAction : w.ASettings).Focus());
        w.ApplyView(new ProxyView(null, SnowflakeSummary.StartingUp with { HasNoSharingHere = true }, ControlAction.None, DateTimeOffset.Now));
        Assert.False(w.AAction.IsVisible);
        Assert.False(w.ASettings.IsVisible);
        Assert.Same(w.AHero.Statement, Looks.Focused(w));
        w.Close();
    });

    // ---- live regions in the main and progress windows ----

    [Fact]
    public void TheHeroAnnouncesOnlyRealChangesPolitely() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjMain w = new();
        Looks.ShowOutOfSight(w);   // a hero that is not on screen says nothing
        Settle();                  // what showing the window itself said is over before the watching starts
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(w.AHero.Statement!));
        AutomationPeer peer = Peer(w.AHero.Statement!);   // a screen reader has asked about it
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        w.Apply(Running, DateTimeOffset.Now);
        Assert.True(Sta.Until(() => said.Count == 1), Said(said));   // the level, the line and the headline are set one after the other: one announcement, not three
        Assert.Same(w.AHero.Statement, said[0]);
        Assert.False(Sta.Until(() => said.Count > 1, TimeSpan.FromMilliseconds(200)), Said(said));   // and nothing else in the window spoke
        string first = peer.GetName();
        w.Apply(Running, DateTimeOffset.Now.AddSeconds(5));          // the same statement, a new poll: the same words, and nothing said
        Assert.Equal(first, peer.GetName());
        Assert.False(Sta.Until(() => said.Count > 1, TimeSpan.FromMilliseconds(400)), Said(said));
        w.Apply(Running with { State = ProxyState.PausedByUser, Stop = new StopFound(true, TimeNotKnown: true) }, DateTimeOffset.Now);
        Assert.True(Sta.Until(() => said.Count == 2), Said(said));
        Assert.NotEqual(first, peer.GetName());
        Assert.Contains("It stays off until you start it.", peer.GetName(), StringComparison.Ordinal);   // stopped has a line to say
        w.Close();
    });

    [Fact]
    public void AMainWindowStateIsAnnouncedOnceAndARepeatIsNot() => Sta.Run(() =>
    {
        PjMain w = new() { Probe = _ => Task.FromResult(ControlResult.Done) };
        w.Apply(Running, DateTimeOffset.Now);
        Looks.ShowOutOfSight(w);
        Settle();
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            // a new state sets the level, the line and the headline one after the other: one announcement once they are all in, not three
            w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now);
            Assert.True(Sta.Until(() => heard.Contains(w.AHero.Statement!)), "a new state was not announced");
            Settle();
            Assert.Equal(1, heard.Count(e => ReferenceEquals(e, w.AHero.Statement)));
            heard.Clear();
            w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now.AddSeconds(30));   // the next poll says the same
            Settle();
            Assert.DoesNotContain(w.AHero.Statement!, heard);
            w.Apply(Running, DateTimeOffset.Now);                                                           // and back: told again
            Assert.True(Sta.Until(() => heard.Contains(w.AHero.Statement!)));
        }
        w.Close();
    });

    [Fact]
    public void AWindowNotOnScreenAnnouncesNothing() => Sta.Run(() =>
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now);
            Settle();
        }
        Assert.Empty(heard);   // built but not shown (or hidden to the tray): nobody is looking at it
        w.Close();
    });

    [Fact]
    public void WhileCheckingTheHeroIsNamedWithoutADoubledStopAndItsStatusIsCheckingNotAClaimAboutHelping() => Sta.Run(() =>
    {
        PjMain w = new();
        AutomationPeer peer = Peer(w.AHero.Statement!);
        Assert.Equal("Checking…", peer.GetName());
        Assert.Equal("Checking", peer.GetItemStatus());   // nothing is known yet: not "Not helping right now", which says something about sharing
        Assert.NotEqual(StatusHero.LevelName(SummaryLevel.Paused), peer.GetItemStatus());
        w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now);
        Assert.Equal("Not helping right now", peer.GetItemStatus());   // a real pause has the words for a pause again
        w.Apply(null, DateTimeOffset.Now);
        Assert.Equal("Not working", peer.GetItemStatus());
        // "Working, with a warning" only of sharing that is
        w.Apply(Running with { BrokerOk = false }, DateTimeOffset.Now);
        Assert.Equal((SummaryLevel.Warning, "Working, with a warning"), (w.AHero.Level, peer.GetItemStatus()));
        foreach (SnowflakeSummary said in new[] { SnowflakeSummary.OnButSilent, SnowflakeSummary.SettingsWereReset, SnowflakeSummary.TotalsWereLost })
        {
            w.ApplyView(new ProxyView(null, said, ControlAction.None, DateTimeOffset.Now));
            Assert.Equal((SummaryLevel.Warning, said.Headline), (w.AHero.Level, peer.GetItemStatus()));
        }
        w.Close();
    });

    [Fact]
    public void AnExpiredNoteRevertsQuietlyToTheStateLine() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjMain w = new() { Probe = _ => Task.FromResult(ControlResult.Done) };
        w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now);
        Looks.ShowOutOfSight(w);
        Settle();
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            w.Note(SnowflakeServiceControl.Sentence(ControlResult.Failed));
            Assert.True(Sta.Until(() => heard.Contains(w.AHero.Statement!)), "what the press came to was not announced");
            Settle();
            heard.Clear();
            Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.Failed), w.AHero.Line);
            w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now.AddSeconds(11));   // the ten seconds are over, the state is the same
            Settle();
            Assert.Equal("It stays off until you start it.", w.AHero.Line);   // the line is the state's again...
            Assert.DoesNotContain(w.AHero.Statement!, heard);                          // ...and nobody is read the whole statement a second time
            w.Apply(Running, DateTimeOffset.Now.AddSeconds(16));            // a real change is still announced
            Assert.True(Sta.Until(() => heard.Contains(w.AHero.Statement!)));
        }
        w.Close();
    });

    [Fact]
    public void ARepeatedFailureIsAnnouncedAgain() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjMain w = new() { Probe = _ => Task.FromResult(ControlResult.Done) };
        w.Apply(Running with { State = ProxyState.Off }, DateTimeOffset.Now);
        Looks.ShowOutOfSight(w);
        Settle();
        List<UIElement> heard = [];
        using (LiveRegion.Watch(heard))
        {
            ElevatedResult failed = new(false, SnowflakeServiceControl.Sentence(ControlResult.NotAllowed), Undone: true);
            w.Note(PjMain.FailureLine(failed), TimeSpan.FromMinutes(1));
            Assert.True(Sta.Until(() => heard.Count == 1));
            Settle();
            w.Note(PjMain.FailureLine(failed), TimeSpan.FromMinutes(1));   // the second try fails for the same reason: the line is the very same words
            Assert.True(Sta.Until(() => heard.Count == 2), "the same failure the second time was not announced");
            Settle();
            Assert.Equal(2, heard.Count);   // once each, not more
        }
        w.Close();
    });

    [Fact]
    public void AFailureNoteGoesAtOnceWhenTheLevelOrTheButtonChangesNotOnlyAtItsTime() => Sta.Run(() =>
    {
        PjMain w = new() { Probe = _ => Task.FromResult(ControlResult.Done) };
        w.Apply(Running with { State = ProxyState.Off }, DateTimeOffset.Now);
        w.Note("Use the Windows account that first started sharing.", TimeSpan.FromMinutes(1));
        w.Apply(Running with { State = ProxyState.Off }, DateTimeOffset.Now.AddSeconds(5));
        Assert.Equal("Use the Windows account that first started sharing.", w.AHero.Line);   // the same state: the reason stays for the minute
        w.Apply(Running, DateTimeOffset.Now.AddSeconds(10));                           // the person fixed it, and sharing is back
        Assert.Equal(SnowflakeSummary.HelpingLine, w.AHero.Line);                      // the reason is not said over "Helping 3 people now"
        Assert.DoesNotContain("Use the Windows account", Peer(w.AHero.Statement!).GetName(), StringComparison.Ordinal);
        w.Apply(Running with { State = ProxyState.Off }, DateTimeOffset.Now.AddSeconds(15));
        Assert.Equal(SnowflakeSummary.SwitchedOff.Line, w.AHero.Line);                 // and it does not come back with the old state
        w.Close();
    });

    [Fact]
    public void WhatAButtonPressCameToIsAnnouncedAtOnce() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjMain w = new() { RunAction = (_, _) => Task.FromResult(ControlResult.Failed), Settle = TimeSpan.Zero };
        w.Apply(Running, DateTimeOffset.Now);
        Click(w.AAction);
        Assert.True(Sta.Until(() => w.AHero.Line == SnowflakeServiceControl.Sentence(ControlResult.Failed)));   // in the hero, which is the live region
        Assert.Contains(SnowflakeServiceControl.Sentence(ControlResult.Failed), Peer(w.AHero.Statement!).GetName(), StringComparison.Ordinal);
        w.Close();
    });
}
