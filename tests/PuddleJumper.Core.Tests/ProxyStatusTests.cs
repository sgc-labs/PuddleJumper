// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace PuddleJumper.Core.Tests;

/// <summary>What the window and the tray share about the proxy between readings.</summary>
public sealed class ProxyStatusTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 2, 9, 5, 7, TimeSpan.Zero);

    private static SnowflakeReading Running() => new() { State = ProxyState.Running, ClientsNow = 1 };

    private static SnowflakeReading Off() => new() { State = ProxyState.Off };

    [Fact]
    public void AGoodReadingGivesItsSummaryAndAction()
    {
        ProxyView v = new ProxyStatus().Show(Running(), T);
        Assert.Equal("Helping 1 person now", v.Summary.Headline);
        Assert.Equal(ControlAction.Stop, v.Action);
        Assert.Equal(T, v.Taken);
    }

    [Fact]
    public void SilenceIsCheckingForThreeMinutesThenNotRunning()
    {
        // A service set to start after Windows does is up a minute or two after sign-in: it is the time since the app started that counts, not a number of misses.
        ProxyStatus s = new();
        Assert.Null(s.Observe(null, T));   // whatever is shown (checking) stays
        Assert.Null(s.Current);            // nothing was shown in its place
        for (int seconds = 5; seconds <= 175; seconds += 5) { Assert.Null(s.Observe(null, T.AddSeconds(seconds))); }   // the window's pace for most of three minutes
        Assert.Null(s.Current);
        ProxyView v = s.Observe(null, T + ProxyStatus.SignInGrace)!;
        Assert.Equal("Not running", v.Summary.Headline);
        Assert.Equal(ControlAction.Start, v.Action);
        Assert.Equal(TimeSpan.FromMinutes(3), ProxyStatus.SignInGrace);
    }

    [Fact]
    public void OnlyAStoppedServiceEndsTheGraceAtOnce()
    {
        // The person opened Puddle Jumper by hand while sharing is installed but stopped: nothing is answering now, so "Checking" would be false.
        ProxyStatus stopped = new();
        stopped.NoteStopped(true);
        ProxyView v = stopped.Observe(null, T.AddSeconds(1))!;
        Assert.Equal("Not running", v.Summary.Headline);
        Assert.Equal(ControlAction.Start, v.Action);
        ProxyStatus starting = new();
        starting.NoteStopped(true);
        starting.NoteStopped(false);   // a later query says it is starting
        Assert.Null(starting.Observe(null, T.AddSeconds(1)));
        ProxyStatus answered = new();
        answered.NoteStopped(true);
        Assert.NotNull(answered.Observe(Running(), T));
        Assert.Null(answered.Observe(null, T.AddSeconds(1)));   // the one tolerated miss
        ProxyStatus ran = new();
        ran.NoteStopped(true);
        _ = ran.Show(Running(), T);   // an answer forgets it was stopped: a later silence is judged on its own
        Assert.Null(ran.Observe(null, T.AddSeconds(5)));
    }

    [Fact]
    public void AMissingProgramWithNoCopyOffersReinstall()
    {
        // #192
        ProxyStatus s = new();
        Assert.True(s.NoteProgram(SharingProgramState.Missing));
        Assert.True(s.NoteProgram(SharingProgramState.NoCopy));   // the copy went since the last look
        ProxyView v = s.Observe(null, T.AddSeconds(1))!;
        Assert.Equal(SnowflakeSummary.ProgramAndCopyMissing, v.Summary);
        Assert.Equal(ControlAction.GetUpdate, v.Action);
        Assert.True(s.NoteProgram(SharingProgramState.Missing));   // installed again: it can be put back
        Assert.Equal(ControlAction.PutRight, s.Show(null, T.AddSeconds(2)).Action);
    }

    [Fact]
    public void AMissingProgramIsPutBackByStartSharing()
    {
        // nothing can start until it is put back, so there is no grace, and Start sharing asks Windows first
        ProxyStatus s = new();
        Assert.False(s.NoteProgram(SharingProgramState.Unknown));   // a look that could not tell changes nothing
        Assert.True(s.NoteProgram(SharingProgramState.Missing));
        Assert.False(s.NoteProgram(SharingProgramState.Missing));
        Assert.False(s.NoteProgram(SharingProgramState.Unknown));
        Assert.True(s.IsProgramMissing);
        ProxyView v = s.Observe(null, T.AddSeconds(1))!;
        Assert.Equal(SnowflakeSummary.ProgramMissing, v.Summary);
        Assert.Equal(ControlAction.PutRight, v.Action);
        Assert.Equal(SummaryLevel.Problem, v.Summary.Level);
        s.NoteStopped(true);   // what Windows says of a service whose program is gone changes nothing
        Assert.Equal(SnowflakeSummary.ProgramMissing, s.Show(null, T.AddSeconds(2)).Summary);
        Assert.Equal(ControlAction.Stop, s.Show(Running(), T.AddSeconds(3)).Action);   // it answers: it is back
        Assert.False(s.IsProgramMissing);

        ProxyStatus started = new();
        _ = started.NoteProgram(SharingProgramState.Missing);
        started.NoteStartAccepted(T);
        Assert.False(started.IsProgramMissing);

        ProxyStatus notThere = new();
        _ = notThere.NoteProgram(SharingProgramState.Missing);
        notThere.NoteNotInstalled();   // no service at all says more than a missing program
        Assert.Equal("Ready to start", notThere.Show(null, T).Summary.Headline);

        ProxyStatus back = new();
        _ = back.NoteProgram(SharingProgramState.Missing);
        Assert.True(back.NoteProgram(SharingProgramState.UpToDate));   // a later look found it again
        Assert.Equal(ControlAction.Start, back.Show(null, T).Action);
    }

    [Theory]
    [InlineData(SharingProgramState.NotSetUp)]      // the service is there with no folder
    [InlineData(SharingProgramState.NeedsRepair)]   // a replacement of the program was cut short
    public void WhatCannotRunAsItIsIsPutRightByStartSharing(SharingProgramState state)
    {
        ProxyStatus s = new();
        s.NoteStopped(true);
        _ = s.NoteProgram(state);
        ProxyView v = s.Observe(null, T.AddSeconds(1))!;
        Assert.Equal("Not running", v.Summary.Headline);
        Assert.Equal("Start sharing puts this right.", v.Summary.Line);
        Assert.Equal(SummaryLevel.Problem, v.Summary.Level);
        Assert.Equal(ControlAction.PutRight, v.Action);

        ProxyView standard = Standard(p => { p.NoteStopped(true); _ = p.NoteProgram(state); }).Show(null, T);
        Assert.Equal(ControlAction.None, standard.Action);
        Assert.Equal("An administrator of this PC has to start it.", standard.Summary.Line);
        Assert.EndsWith(SnowflakeSummary.AskAnAdministrator, standard.Summary.More, StringComparison.Ordinal);

        s.NoteNotInstalled();   // the service has gone too
        Assert.False(s.IsLeftBehind);
        Assert.Equal("Ready to start", s.Show(null, T).Summary.Headline);

        ProxyStatus answered = new();
        answered.NoteStopped(true);
        _ = answered.NoteProgram(state);
        Assert.Equal(ControlAction.Stop, answered.Show(Running(), T).Action);
    }

    private static ProxyStatus Standard(Action<ProxyStatus> given, bool mayControl = true)
    {
        ProxyStatus s = new() { AccountCanApprove = false, MayControl = () => mayControl };
        given(s);
        return s;
    }

    // ---- a Stop that stays off, and what is said of it (#278) ----

    private static readonly DateTimeOffset StoppedAt = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    /// <summary>With the program that comes with this version in use, which keeps a stop.</summary>
    private static ProxyStatus UpToDate(ProxyStatus s)
    {
        _ = s.NoteProgram(SharingProgramState.UpToDate);
        return s;
    }

    private static SnowflakeReading StoppedReading(StopFound? stop) => new() { State = ProxyState.PausedByUser, Stop = stop };

    [Fact]
    public void AStopSaysSinceWhenAndThatItStaysOff()
    {
        ProxyStatus s = UpToDate(new() { HasShared = () => false });   // a time on the stop is a person's: never "Ready to start"
        ProxyView v = s.Show(StoppedReading(new StopFound(true, StoppedAt)), T);
        Assert.Equal("Stopped", v.Summary.Headline);
        Assert.StartsWith("Since ", v.Summary.Line, StringComparison.Ordinal);
        Assert.Contains(StoppedAt.ToLocalTime().Day.ToString(System.Globalization.CultureInfo.InvariantCulture), v.Summary.Line, StringComparison.Ordinal);
        Assert.EndsWith(". It stays off until you start it.", v.Summary.Line, StringComparison.Ordinal);
        Assert.Equal(ControlAction.Start, v.Action);
        Assert.False(v.Summary.HasNoSharingHere);   // its numbers and settings are there
    }

    [Fact]
    public void AStopWithNoTimeIsTheFirstStartOnlyForAnAccountThatNeverShared()
    {
        SnowflakeReading reading = StoppedReading(new StopFound(true));
        ProxyView never = new ProxyStatus { HasShared = () => false }.Show(reading, T);
        Assert.Equal("Ready to start", never.Summary.Headline);
        Assert.Equal(SnowflakeSummary.FirstStartLine, never.Summary.Line);
        Assert.Equal(ControlAction.Start, never.Action);
        Assert.True(never.Summary.StartsInWindow);
        ProxyView before = UpToDate(new() { HasShared = () => true }).Show(reading, T);
        Assert.Equal("Stopped", before.Summary.Headline);
        Assert.Equal("It stays off until you start it.", before.Summary.Line);
    }

    [Fact]
    public void AStopThatIsNotOnFileSaysWhenItEnds()
    {
        ProxyView v = new ProxyStatus { HasShared = () => false }.Show(StoppedReading(new StopFound(false)), T);   // an earlier sharing program
        Assert.Equal("Stopped", v.Summary.Headline);
        Assert.Equal("Stopped until this PC restarts.", v.Summary.Line);
    }

    [Theory]
    [InlineData(SharingProgramState.UpdateReady)]
    [InlineData(SharingProgramState.UpdateReadyKeepsStop)]
    [InlineData(SharingProgramState.Different)]
    [InlineData(SharingProgramState.NeedsRepair)]
    public void AnEarlierProgramIsReplacedByTheNextStartAndNothingIsSaidWhileItRuns(SharingProgramState state)
    {
        ProxyStatus s = new();
        _ = s.NoteProgram(state);
        ProxyView running = s.Show(Running(), T);
        Assert.Equal((ControlAction.Stop, "Helping 1 person now"), (running.Action, running.Summary.Headline));
        Assert.Equal(ControlAction.PutRight, s.Show(StoppedReading(new StopFound(true)), T).Action);
        _ = s.NoteProgram(SharingProgramState.UpToDate);
        Assert.Equal(ControlAction.Start, s.Show(StoppedReading(new StopFound(true)), T).Action);
        // a standard account cannot replace it, and starts what is there
        Assert.Equal(ControlAction.Start, Standard(p => _ = p.NoteProgram(state)).Show(StoppedReading(new StopFound(true)), T).Action);
    }

    [Theory]
    [InlineData(SharingProgramState.UpdateReady, true)]
    [InlineData(SharingProgramState.UpdateReadyKeepsStop, true)]
    [InlineData(SharingProgramState.Different, false)]   // it may be a newer app's
    [InlineData(SharingProgramState.NeedsRepair, false)]
    [InlineData(SharingProgramState.UpToDate, false)]
    [InlineData(SharingProgramState.Unknown, false)]
    public void OnlyAnEarlierProgramOfOursThatRunsIsSpokenOfAndOnlyToWhoCanReplaceIt(SharingProgramState program, bool spokenOf)
    {
        foreach (bool canApprove in new[] { true, false })
        {
            ProxyStatus s = new() { AccountCanApprove = canApprove, MayControl = () => true };
            _ = s.Show(Running(), T);
            Assert.False(s.RunsEarlierProgram);   // not looked at yet
            _ = s.NoteProgram(program);
            Assert.Equal(spokenOf && canApprove, s.RunsEarlierProgram);
            _ = s.Show(StoppedReading(new StopFound(true)), T);
            Assert.False(s.RunsEarlierProgram);
        }
    }

    /// <summary>
    /// Setup's update may have to leave an earlier program running that does not close. Whatever Windows then says of its service, the app
    /// offers the run that ends it and puts the new one in: from the notice while sharing is on, else with Start sharing.
    /// </summary>
    [Theory]
    [InlineData("answers", true)]
    [InlineData("runs and does not answer", true)]
    [InlineData("is still stopping", false)]
    [InlineData("has stopped", false)]
    [InlineData("is gone", false)]
    public void AnEarlierProgramThatSetupCouldNotEndIsOfferedItsUpdate(string service, bool fromTheNotice)
    {
        ProxyStatus s = new() { MayControl = () => true };
        switch (service)
        {
            case "answers": break;
            case "runs and does not answer": s.NoteStopped(false); break;
            case "is still stopping": s.NoteChanging(); break;
            case "has stopped": s.NoteStopped(true); break;
            default: s.NoteNotInstalled(); break;
        }
        _ = s.NoteProgram(SharingProgramState.UpdateReady);
        ProxyView view = s.Show(service == "answers" ? Running() : null, T);
        WindowNotices notices = NoticeRules.Pick(view.Summary, update: null, updated: null, s.RunsEarlierProgram);
        Assert.Equal(fromTheNotice ? NoticeAction.UpdateSharing : null, notices.Notice?.First?.Does);
        Assert.Equal(fromTheNotice ? ControlAction.Stop : ControlAction.PutRight, view.Action);
    }

    /// <summary>
    /// A program that read them earlier goes on with damaged settings, so nothing but the helper's own word leads to the run that writes
    /// them again.
    /// </summary>
    [Fact]
    public void SettingsTheHelperCouldNotReadAreWrittenAgainByTheNextStart()
    {
        ElevatedResult refused = new(false, "x", Undone: true, ElevatedWhy.SettingsNotUsable);
        ElevatedResult held = refused with { Why = ElevatedWhy.FileInUse };
        ProxyStatus s = new();
        s.NoteSettings(held);
        Assert.Equal(ControlAction.Start, Stopped());
        s.NoteSettings(refused);
        Assert.Equal(ControlAction.Stop, s.Show(Running(), T).Action);
        Assert.Equal(ControlAction.PutRight, Stopped());
        _ = s.NoteProgram(SharingProgramState.UpToDate);   // a look at the program says nothing of the settings
        s.NoteSettings(held);
        Assert.Equal(ControlAction.PutRight, Stopped());
        s.NoteSettings(new ElevatedResult(true, null, Undone: false));
        Assert.Equal(ControlAction.Start, Stopped());

        ControlAction Stopped() => s.Show(StoppedReading(new StopFound(true)), T).Action;
    }

    [Fact]
    public void AnAdministratorWithNoRightIsPutRight()
    {
        ProxyStatus noRight = new() { MayControl = () => false };
        Assert.Equal(ControlAction.PutRight, noRight.Show(StoppedReading(new StopFound(true)), T).Action);   // sharing an earlier version set up from another account
    }

    [Fact]
    public void SharingThatIsReadyIsStartedPlainlyWhoeverMayReadTheNumbers()
    {
        ProxyStatus s = new();
        s.NoteDetails(new ServiceDetails(Closed: true));   // the numbers and the settings are not this account's to read, or nobody's
        s.NotePaused();
        Assert.Equal(ControlAction.Start, s.Show(null, T).Action);
    }

    [Fact]
    public void SettingsTheProgramCannotReadArePutRightAndNoOtherAccountsAreCalledDamaged()
    {
        ProxyStatus s = new();
        s.NoteDetails(new ServiceDetails(SettingsDamaged: true));
        s.NoteStopped(true);
        ProxyView v = s.Observe(null, T.AddSeconds(1), forWindow: true)!;
        Assert.Equal((SnowflakeSummary.NeedsPuttingRight.Line, ControlAction.PutRight), (v.Summary.Line, v.Action));

        ProxyStatus up = new();
        up.NoteDetails(new ServiceDetails(SettingsDamaged: true));
        Assert.Equal(ControlAction.Stop, up.Show(Running(), T).Action);   // it runs on settings it read before
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AServiceWindowsPutBackWithoutItsIdentityIsPutRightBeforeAnythingElse(bool mayControl)
    {
        ProxyStatus s = new() { MayControl = () => mayControl };
        s.NoteDetails(new ServiceDetails(Closed: true, NobodyNamed: true, NoIdentity: true));
        s.NoteStopped(true);
        ProxyView v = s.Observe(null, T.AddSeconds(1), forWindow: true)!;
        Assert.Equal((SnowflakeSummary.NeedsPuttingRight.Line, ControlAction.PutRight, false), (v.Summary.Line, v.Action, v.Summary.SettingsAskFirst));

        ProxyStatus standard = new() { AccountCanApprove = false, MayControl = () => mayControl };
        standard.NoteDetails(new ServiceDetails(NoIdentity: true));
        standard.NoteStopped(true);
        ProxyView asks = standard.Observe(null, T.AddSeconds(1), forWindow: true)!;
        Assert.Equal((SnowflakeSummary.NeedsPuttingRight.NeedingAnAdministrator().Line, ControlAction.None), (asks.Summary.Line, asks.Action));
    }

    [Fact]
    public void AServiceThatNeedsPuttingRightIsSaidBeforeAResetSoTheWordsAndTheButtonAgree()
    {
        ProxyStatus s = new() { HasShared = () => true };
        s.NoteDetails(new ServiceDetails(Stop: new StopFound(true, null, SettingsReset: true), NoIdentity: true));
        s.NoteStopped(true);
        ProxyView v = s.Observe(null, T.AddSeconds(1), forWindow: true)!;
        Assert.Equal((SnowflakeSummary.NeedsPuttingRight.Line, ControlAction.PutRight), (v.Summary.Line, v.Action));
        Assert.True(s.WaitsForSettings);   // so that press starts nothing
        s.NoteDetails(new ServiceDetails(Stop: new StopFound(true, null, SettingsReset: true)));   // put right
        v = s.Observe(null, T.AddSeconds(2), forWindow: true)!;
        Assert.Equal((SnowflakeSummary.SettingsWereReset.Line, ControlAction.OpenSettings, false), (v.Summary.Line, v.Action, v.Summary.HasNoSharingHere));   // and Settings is there to check them in
    }

    [Fact]
    public void SettingsThatWereResetAreSaidAndSharingWaitsForThePerson()
    {
        StopFound reset = new(true, null, SettingsReset: true);
        ProxyView v = new ProxyStatus { HasShared = () => true }.Show(StoppedReading(reset), T);
        Assert.Equal((SnowflakeSummary.SettingsWereReset, ControlAction.OpenSettings), (v.Summary, v.Action));
        Assert.True(v.Summary.StartsInWindow);   // the tray opens the window, where the line is
        SnowflakeSummary first = new ProxyStatus { HasShared = () => false }.Show(StoppedReading(reset), T).Summary;
        Assert.Equal(SnowflakeSummary.SettingsWereReset.Line, first.Line);
        Assert.StartsWith("A data limit may be gone.", first.More, StringComparison.Ordinal);   // the limit was perhaps somebody else's, and this account may be the one that saves
        Assert.Contains(SnowflakeSummary.FirstStartLine, first.More, StringComparison.Ordinal);
    }

    /// <summary>Lost totals are said the same from the program's own state and from the stop it left on file, which is all there is once it has ended.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LostTotalsAreSaidAndSharingWaitsForThePerson(bool fromTheState)
    {
        SnowflakeReading reading = fromTheState ? new() { State = ProxyState.PausedForLostTotals } : StoppedReading(new StopFound(true, null, TotalsLost: true));
        ProxyView v = new ProxyStatus { HasShared = () => true }.Show(reading, T);
        Assert.Equal((SnowflakeSummary.TotalsWereLost, ControlAction.Start), (v.Summary, v.Action));
        Assert.True(v.Summary.StartsInWindow);   // the tray opens the window, where the line is
        SnowflakeSummary first = new ProxyStatus { HasShared = () => false }.Show(reading, T).Summary;
        Assert.Equal((SnowflakeSummary.TotalsWereLost.Headline, SnowflakeSummary.TotalsWereLost.Line), (first.Headline, first.Line));
        Assert.StartsWith(SnowflakeSummary.TotalsWereLost.More, first.More, StringComparison.Ordinal);
        Assert.Contains(SnowflakeSummary.FirstStartLine, first.More, StringComparison.Ordinal);
        ProxyView noRight = Standard(_ => { }, mayControl: false).Show(reading, T);
        Assert.Equal((SnowflakeSummary.TotalsWereLost.Headline, "Windows does not let this account start sharing.", ControlAction.None), (noRight.Summary.Headline, noRight.Summary.Line, noRight.Action));
    }

    /// <summary>An account that may not open the folder has only Windows' word that the service is paused, and the reason every account may read.</summary>
    [Fact]
    public void AnAccountThatSeesNoNumbersIsToldWhySharingWaits()
    {
        foreach ((StopFound stop, SnowflakeSummary said) in new[] { (new StopFound(true, SettingsReset: true), SnowflakeSummary.SettingsWereReset), (new StopFound(true, TotalsLost: true), SnowflakeSummary.TotalsWereLost) })
        {
            ProxyStatus s = new() { HasShared = () => true };
            s.NoteDetails(new ServiceDetails(Closed: true, Stop: stop));
            s.NotePaused();
            ProxyView v = s.Observe(null, T.AddSeconds(1), forWindow: true)!;
            bool reset = stop.SettingsReset;
            Assert.Equal((said.Headline, said.Line, reset ? ControlAction.OpenSettings : ControlAction.Start), (v.Summary.Headline, v.Summary.Line, v.Action));
            Assert.Equal((reset, false), (v.Summary.OffersSettings, v.Summary.SettingsAskFirst));   // any administrator may end a reset, whoever is named for sharing
            Assert.True(v.Summary.StartsInWindow);   // so the tray opens the window and starts nothing
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStartTheProgramDidNotTakeIsSaidUntilTheNextPressOrAChange(bool numbers)
    {
        ProxyStatus s = new() { HasShared = () => true };
        SnowflakeReading? stopped = numbers ? StoppedReading(new StopFound(true, T.AddDays(-1))) : null;
        ProxyView Look(int seconds, SnowflakeReading? reading)
        {
            if (reading is null) { s.NoteDetails(new ServiceDetails(Closed: true)); s.NotePaused(); }
            return s.Observe(reading, T.AddSeconds(seconds), forWindow: true) ?? s.Current!;
        }
        Assert.Equal("Stopped", Look(1, stopped).Summary.Headline);
        Assert.Equal(SnowflakeSummary.StartingUp.Headline, s.NoteStartPressed(T.AddSeconds(2)).Summary.Headline);
        s.NoteStartNotAccepted();
        ProxyView v = s.NoteDidNotStart(T.AddSeconds(3))!;
        Assert.Equal((SnowflakeSummary.DidNotStart.Headline, "Puddle Jumper cannot tell why.", ControlAction.Start), (v.Summary.Headline, v.Summary.Line, v.Action));
        Assert.Equal(SnowflakeSummary.DidNotStart.Headline, Look(8, stopped).Summary.Headline);   // the next looks find the same
        Assert.Equal(SnowflakeSummary.DidNotStart.Headline, Look(60, stopped).Summary.Headline);
        Assert.Equal(SnowflakeSummary.StartingUp.Headline, s.NoteStartPressed(T.AddSeconds(70)).Summary.Headline);
        s.NoteStartNotAccepted();
        Assert.Equal("Stopped", Look(80, stopped).Summary.Headline);   // that press came to something else
        _ = s.NoteDidNotStart(T.AddSeconds(81));
        Assert.NotEqual(SnowflakeSummary.DidNotStart.Headline, Look(90, new SnowflakeReading { State = ProxyState.Running }).Summary.Headline);
        Assert.Equal("Stopped", Look(100, stopped ?? StoppedReading(new StopFound(true, T.AddDays(-1)))).Summary.Headline);   // an ordinary stop, once it was running
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AfterASettingsResetTheReasonIsSaidAndNotThatItIsNotKnown(bool numbers)
    {
        StopFound reset = new(true, SettingsReset: true);
        ProxyStatus s = new() { HasShared = () => true };
        if (numbers) { _ = s.Show(StoppedReading(reset), T); }
        else { s.NoteDetails(new ServiceDetails(Closed: true, Stop: reset)); s.NotePaused(); _ = s.Observe(null, T, forWindow: true); }
        _ = s.NoteStartPressed(T.AddSeconds(1));
        s.NoteStartNotAccepted();
        Assert.Equal(SnowflakeSummary.SettingsWereReset.Headline, s.NoteDidNotStart(T.AddSeconds(2))!.Summary.Headline);
    }

    [Fact]
    public void AStartTurnedDownWhileAnotherPressWaitsLeavesThatOneItsAnswer()
    {
        ProxyStatus s = new() { HasShared = () => true };
        _ = s.Show(StoppedReading(new StopFound(true, T.AddDays(-1))), T);
        _ = s.NoteStartPressed(T);
        _ = s.NoteStartPressed(T);   // the tray's and the window's
        s.NoteStartNotAccepted();
        Assert.Equal(SnowflakeSummary.StartingUp.Headline, s.NoteDidNotStart(T)!.Summary.Headline);
        s.NoteStartAccepted(T);
        Assert.Equal(SnowflakeSummary.StartingUp.Headline, s.Show(null, T.AddSeconds(1)).Summary.Headline);
    }

    [Fact]
    public void AStartPressedOverLostTotalsIsStartingUpAndKeepsTheNumbers()
    {
        ProxyStatus s = new() { HasShared = () => true };
        SnowflakeReading reading = new() { State = ProxyState.PausedForLostTotals, PeriodConnections = 3 };
        _ = s.Show(reading, T);
        ProxyView pressed = s.NoteStartPressed(T);
        Assert.Equal(("Starting up", ControlAction.None), (pressed.Summary.Headline, pressed.Action));
        Assert.Same(reading, pressed.Reading);
        Assert.Equal("Starting up", s.Observe(reading, T.AddSeconds(1), forWindow: true)!.Summary.Headline);   // read before the program took the press
    }

    [Fact]
    public void AServiceThatHasNotStartedYetWithAStopOnFileIsStoppedNotStartingSoon()
    {
        ProxyStatus s = new();
        s.NoteDetails(new ServiceDetails(StartsSoon: true, Stop: new StopFound(true, StoppedAt)));
        s.NoteStopped(true, startsSoon: true);
        ProxyView v = s.Observe(null, T.AddSeconds(1), forWindow: true)!;
        Assert.Equal("Stopped", v.Summary.Headline);
        Assert.Equal(ControlAction.Start, v.Action);
    }

    [Fact]
    public void SwitchedOffInWindowsIsSwitchedOnByStartSharing()
    {
        ProxyStatus s = new();
        s.NoteDetails(new ServiceDetails(SwitchedOff: true, Stop: new StopFound(true, StoppedAt)));
        s.NoteStopped(true);
        ProxyView v = s.Observe(null, T.AddSeconds(1))!;
        Assert.Equal(SnowflakeSummary.SwitchedOff, v.Summary);
        Assert.Equal(ControlAction.PutRight, v.Action);
        ProxyStatus pressed = new();
        _ = pressed.NoteStartPressed(T);
        pressed.NoteStartNotAccepted();
        pressed.NoteSwitchedOff();   // what Windows said to the press
        Assert.Equal(SnowflakeSummary.SwitchedOff, pressed.Show(null, T).Summary);
        Assert.Equal(ControlAction.None, Standard(p => p.NoteSwitchedOff()).Show(null, T).Action);
    }

    // ---- sharing whose numbers are closed to this Windows account (#278) ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnotherAccountSeesWhetherSharingIsOnAndGetsTheButton(bool admin)
    {
        ProxyStatus s = new() { AccountCanApprove = admin, HasShared = () => true };
        s.NoteDetails(new ServiceDetails(Closed: true));
        s.NoteStopped(false);
        ProxyView on = s.Observe(null, T.AddSeconds(1), forWindow: true)!;   // no grace: no reading can come
        Assert.Equal(SnowflakeSummary.SharingWithoutNumbers, on.Summary);
        Assert.Equal("Switched on", on.Summary.Headline);
        Assert.NotEqual(SummaryLevel.Good, on.Summary.Level);   // it may be paused by itself, and this account cannot see that: nothing is green
        Assert.Equal("It may be paused.", on.Summary.Line);
        TrayModel tray = TrayModel.Of(on);
        Assert.NotEqual(SummaryLevel.Good, tray.Level);
        Assert.Equal("Puddle Jumper - Switched on", tray.Tooltip);
        Assert.Equal(ControlAction.Stop, on.Action);
        Assert.True(on.Summary.HasNoSharingHere);
        Assert.True(s.IsClosed);
        s.NoteDetails(new ServiceDetails(Closed: true));
        s.NotePaused();
        ProxyView off = s.Observe(null, T.AddSeconds(2), forWindow: true)!;
        Assert.Equal("Stopped", off.Summary.Headline);
        Assert.Equal(ControlAction.Start, off.Action);
        Assert.True(off.Summary.HasNoSharingHere);
    }

    [Fact]
    public void WhatWindowsIsAboutToStartClaimsNothingWhereItsStopCannotBeSeen()
    {
        ProxyStatus s = new();
        s.NoteDetails(new ServiceDetails(Closed: true, StartsSoon: true));
        s.NoteStopped(true, startsSoon: true);
        ProxyView v = s.Observe(null, T.AddSeconds(1), forWindow: true)!;
        Assert.True(v.Summary.IsLooking);
        Assert.Equal(ControlAction.None, v.Action);
    }

    [Fact]
    public void AReadingOrNoServiceEndsAClosedAccount()
    {
        ProxyStatus read = new();
        read.NoteDetails(new ServiceDetails(Closed: true));
        read.NoteStopped(false);
        Assert.Equal(ControlAction.Stop, read.Show(Running(), T).Action);
        Assert.False(read.IsClosed);
        ProxyStatus removed = new();
        removed.NoteDetails(new ServiceDetails(Closed: true));
        removed.NoteNotInstalled();
        Assert.False(removed.IsClosed);
        Assert.Equal("Ready to start", removed.Show(null, T).Summary.Headline);
    }

    /// <summary>Someone who upgraded and pressed Stop first was never asked about Tor: their Start stays in the window, and the tray offers none.</summary>
    [Fact]
    public void AnAccountThatOnlyStoppedStillStartsInTheWindow()
    {
        bool started = false;
        ProxyStatus s = new() { HasShared = () => true, HasStarted = () => started };
        ProxyView v = s.Show(StoppedReading(new StopFound(true, StoppedAt)), T);
        Assert.Equal((ControlAction.Start, "Stopped", true), (v.Action, v.Summary.Headline, v.StartsInWindow));
        Assert.DoesNotContain(TrayModel.Of(v).Menu, m => m.Command is TrayCommand.Start or TrayCommand.PutRight);
        Assert.False(s.Show(new SnowflakeReading { State = ProxyState.Running }, T).StartsInWindow);   // Stop is for the tray too
        started = true;
        v = s.Show(StoppedReading(new StopFound(true, StoppedAt)), T);
        Assert.False(v.StartsInWindow);
        Assert.Contains(TrayModel.Of(v).Menu, m => m.Command == TrayCommand.Start);
    }

    /// <summary>A stop is promised to last only where the program that keeps it is known to be in use.</summary>
    [Theory]
    [InlineData(SharingProgramState.UpToDate, false, "It stays off until you start it.")]
    [InlineData(SharingProgramState.Unknown, true, "It stays off until you start it.")]      // another account's sharing, which it may start and stop: only the new program's set-up allows that
    [InlineData(SharingProgramState.Unknown, false, "")]
    [InlineData(SharingProgramState.UpdateReadyKeepsStop, false, "It stays off until you start it.")]
    [InlineData(SharingProgramState.Different, false, "Stopped until this PC restarts.")]     // one the app does not know may forget it
    [InlineData(SharingProgramState.UpdateReady, false, "Stopped until this PC restarts.")]
    public void AStopThisAccountCannotReadPromisesOnlyWhatIsKnown(SharingProgramState program, bool rulesSayIt, string line)
    {
        ProxyStatus s = new();   // it may start and stop sharing, which proves nothing
        _ = s.NoteProgram(program);
        s.NoteDetails(new ServiceDetails(Closed: true, KeepsStops: rulesSayIt));
        s.NotePaused();
        SnowflakeSummary said = s.Show(null, T).Summary;
        Assert.Equal("Stopped", said.Headline);
        Assert.StartsWith(line, said.Line, StringComparison.Ordinal);
        if (line.Length == 0) { Assert.DoesNotContain("stays off", said.Line, StringComparison.Ordinal); }
    }

    /// <summary>A stop on file is kept only by a program that reads the file: with any other, the day is all that is known.</summary>
    [Theory]
    [InlineData(SharingProgramState.UpToDate, "Since 21 Dec. It stays off until you start it.", "It stays off until you start it.")]
    [InlineData(SharingProgramState.UpdateReadyKeepsStop, "Since 21 Dec. It stays off until you start it.", "It stays off until you start it.")]
    [InlineData(SharingProgramState.UpdateReady, "Stopped until this PC restarts.", "Stopped until this PC restarts.")]
    [InlineData(SharingProgramState.Different, "Stopped until this PC restarts.", "Stopped until this PC restarts.")]
    [InlineData(SharingProgramState.Unknown, "Since 21 Dec.", "")]
    public void AStopOnFileIsPromisedOnlyWithAProgramKnownToKeepIt(SharingProgramState program, string withADay, string without)
    {
        System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-AU");
        try
        {
            ProxyStatus s = new();
            _ = s.NoteProgram(program);
            Assert.Equal(withADay, s.Show(StoppedReading(new StopFound(true, StoppedAt)), T).Summary.Line.Replace((char)0xA0, ' '));
            Assert.Equal(without, s.Show(StoppedReading(new StopFound(true, TimeNotKnown: true)), T).Summary.Line);
            Assert.Equal(SnowflakeSummary.SettingsWereReset, s.Show(StoppedReading(new StopFound(true, SettingsReset: true)), T).Summary);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Theory]
    [InlineData(SharingProgramState.UpToDate, "Since ")]
    [InlineData(SharingProgramState.UpdateReadyKeepsStop, "Since ")]
    [InlineData(SharingProgramState.UpdateReady, "Stopped until this PC restarts.")]   // the earlier program forgets it at a restart
    [InlineData(SharingProgramState.Different, "Stopped until this PC restarts.")]
    [InlineData(SharingProgramState.Unknown, "")]
    public void AStopJustPressedSaysAtOnceWhetherItLasts(SharingProgramState program, string line)
    {
        ProxyStatus s = new();
        _ = s.NoteProgram(program);
        s.NoteStopDone(T);
        string said = s.Show(null, T).Summary.Line;
        Assert.StartsWith(line, said, StringComparison.Ordinal);
        Assert.Equal(line.Length == 0, said.Length == 0);
    }

    /// <summary>A stop carried over from an earlier version is a person's, so it is never "Ready to start", and it names no day.</summary>
    [Fact]
    public void AStopWithoutAKnownTimeIsAPersonsAndNamesNoDay()
    {
        SnowflakeSummary said = UpToDate(new() { HasShared = () => false }).Show(StoppedReading(new StopFound(true, TimeNotKnown: true)), T).Summary;
        Assert.Equal(("Stopped", "It stays off until you start it."), (said.Headline, said.Line));
    }

    [Fact]
    public void AStartOrStopWindowsTookIsRemembered()
    {
        List<string> remembered = [];
        ProxyStatus s = new() { RememberStarted = () => remembered.Add("started"), RememberStopped = () => remembered.Add("stopped") };
        _ = s.NoteProgram(SharingProgramState.UpToDate);
        _ = s.NoteStartPressed(T);
        s.NoteStartNotAccepted();
        Assert.Empty(remembered);   // a press Windows did not take is not a start
        s.NoteStartAccepted(T);
        Assert.Equal(["started"], remembered);
        s.NoteStopDone(T);
        Assert.Equal(["started", "stopped"], remembered);
        ProxyView v = s.Show(null, T.AddSeconds(1));
        Assert.Equal("Stopped", v.Summary.Headline);
        Assert.StartsWith("Since ", v.Summary.Line, StringComparison.Ordinal);
    }

    [Fact]
    public void AReadingOfTheStopDoesNotEndThePressThatIsEndingIt()
    {
        ProxyStatus s = new();
        Assert.Equal("Stopped", s.Show(StoppedReading(new StopFound(true, StoppedAt)), T).Summary.Headline);
        _ = s.NoteStartPressed(T);
        ProxyView v = s.Show(StoppedReading(new StopFound(true, StoppedAt)), T.AddSeconds(1));   // read before Windows took the press
        Assert.Equal("Starting up", v.Summary.Headline);
        Assert.Equal(ControlAction.None, v.Action);
        s.NoteStartNotAccepted();
        Assert.Equal("Stopped", s.Show(StoppedReading(new StopFound(true, StoppedAt)), T.AddSeconds(2)).Summary.Headline);
    }

    [Fact]
    public void ABlockedProgramOffersWindowsSecurity()
    {
        // an antivirus would not let it run; allowing it is the fix, then Start
        ProxyStatus s = new();
        Assert.False(s.NoteProgramBlocked(false));
        Assert.True(s.NoteProgramBlocked(true));
        Assert.False(s.NoteProgramBlocked(true));
        Assert.True(s.IsProgramBlocked);
        ProxyView v = s.Observe(null, T.AddSeconds(1))!;   // no grace: it will not start by itself
        Assert.Equal(SnowflakeSummary.ProgramBlocked, v.Summary);
        Assert.Equal(ControlAction.OpenSecurity, v.Action);
        Assert.Equal(SummaryLevel.Problem, v.Summary.Level);
        Assert.True(s.NoteProgramBlocked(false));   // Open Windows Security was pressed
        Assert.Equal(ControlAction.Start, s.Show(null, T.AddSeconds(2)).Action);

        ProxyStatus read = new();
        _ = read.NoteProgramBlocked(true);
        Assert.Equal(ControlAction.Stop, read.Show(Running(), T).Action);   // it answers: allowed after all
        Assert.False(read.IsProgramBlocked);

        ProxyStatus started = new();
        _ = started.NoteProgramBlocked(true);
        started.NoteStartAccepted(T);
        Assert.False(started.IsProgramBlocked);

        ProxyStatus gone = new();
        _ = gone.NoteProgramBlocked(true);
        _ = gone.NoteProgram(SharingProgramState.Missing);   // then removed: putting it back comes first
        Assert.Equal(ControlAction.PutRight, gone.Show(null, T).Action);

        ProxyStatus notSetUp = new();
        _ = notSetUp.NoteProgramBlocked(true);
        notSetUp.NoteNotInstalled();
        Assert.Equal(ControlAction.PutRight, notSetUp.Show(null, T).Action);
    }

    [Fact]
    public void AServiceDueToStartSoonIsStartingSoon()
    {
        // After a restart the service waits for its delayed start and reads as stopped: nothing is wrong.
        foreach (TimeSpan since in new[] { TimeSpan.FromSeconds(2), ProxyStatus.SignInGrace + TimeSpan.FromMinutes(1) })   // inside the app's own grace, and after it
        {
            ProxyStatus s = new();
            _ = s.ShowLooking(T);
            s.NoteStopped(true, startsSoon: true);
            ProxyView v = s.Observe(null, T + since, forWindow: true)!;
            Assert.Same(SnowflakeSummary.StartingSoon, v.Summary);
            Assert.Equal(SummaryLevel.Paused, v.Summary.Level);
            Assert.Equal(ControlAction.Start, v.Action);
            Assert.True(s.WatchesForStart(T + since));   // asked again at every poll until it starts
            s.NoteStopped(true);                          // the PC has been up for a while now: stopped for good
            Assert.Equal("Not running", s.Observe(null, T + since + TimeSpan.FromSeconds(5), forWindow: true)!.Summary.Headline);
        }
    }

    [Fact]
    public void StartsSoonOnlyAppliesToAStillStoppedService()
    {
        ProxyStatus up = new();
        up.NoteStopped(false, startsSoon: true);   // not stopped: the grace stays, nothing to say yet
        Assert.Null(up.Observe(null, T.AddSeconds(1)));
        Assert.False(up.WatchesForStart(T.AddMinutes(10)));
        ProxyStatus answered = new();
        answered.NoteStopped(true, startsSoon: true);
        _ = answered.Show(Running(), T);
        Assert.False(answered.WatchesForStart(T.AddMinutes(10)));
        ProxyStatus pressed = new();
        pressed.NoteStopped(true, startsSoon: true);
        pressed.NoteStartAccepted(T);
        Assert.Equal("Starting up", pressed.Observe(null, T.AddSeconds(1))!.Summary.Headline);
    }

    [Fact]
    public void StartingSoonSaysWindowsStartsItInItsShortLine()
    {
        SnowflakeSummary s = SnowflakeSummary.StartingSoon;
        Assert.Equal("Starting soon", s.Headline);
        Assert.True(s.Headline.Split(' ').Length <= 5);
        Assert.True(s.Line.Split(' ').Length <= 8);
        Assert.Equal("You can also start it now.", s.Line);
        Assert.Equal("Windows will start sharing soon.", s.WithoutTheButtons().Line);   // true where there is nothing to press
        Assert.Empty(s.More);
    }

    [Fact]
    public void TheWindowNotTheTrayOffersStartAfterFifteenSeconds()
    {
        ProxyStatus s = new();
        List<ProxyView> seen = [];
        s.Changed += seen.Add;
        Assert.Null(s.Observe(null, T, forWindow: true));                              // the first look: checking
        Assert.Null(s.Observe(null, T.AddSeconds(14), forWindow: true));
        ProxyView v = s.Observe(null, T + ProxyStatus.WindowPatience, forWindow: true)!;
        Assert.Equal("Sharing is not ready yet", v.Summary.Headline);
        Assert.Equal(ControlAction.Start, v.Action);                                    // the button the person was missing
        Assert.Null(v.Reading);
        Assert.Equal(TimeSpan.FromSeconds(15), ProxyStatus.WindowPatience);
        Assert.Empty(seen);                                                             // not the tray's: it keeps its own wording
        Assert.Null(s.Current);
        Assert.Null(s.Observe(null, T.AddSeconds(60)));                                 // the tray's own poll, a minute in: still checking
        Assert.Equal("Not running", s.Observe(null, T + ProxyStatus.SignInGrace, forWindow: true)!.Summary.Headline);   // and the grace ends for the window too
        Assert.Equal(ControlAction.Start, s.Current!.Action);
    }

    [Fact]
    public void AnUpServiceTakesBackStartAndLaterOffersStop()
    {
        ProxyStatus s = new();
        Assert.Null(s.Observe(null, T, forWindow: true));
        ProxyView offered = s.Observe(null, T + ProxyStatus.WindowPatience, forWindow: true)!;
        Assert.Equal(ControlAction.Start, offered.Action);
        s.NoteStopped(false);                                                           // Windows now says it is up, only not answering
        ProxyView up = s.Observe(null, T.AddSeconds(61), forWindow: true)!;
        Assert.Equal("Sharing is not ready yet", up.Summary.Headline);
        Assert.Equal("Wait a minute.", up.Summary.Line);                                // the offer is taken back: there is nothing to start
        Assert.Equal(ControlAction.None, up.Action);
        Assert.Null(s.Observe(null, T.AddSeconds(62)));                                 // the tray's wording is its own: still checking
        ProxyView after = s.Observe(null, T + ProxyStatus.SignInGrace, forWindow: true)!;
        Assert.Equal(SnowflakeSummary.OnButSilent, after.Summary);
        Assert.Equal(ControlAction.Stop, after.Action);                                // never Start; Stop, as it may still be sharing
    }

    [Fact]
    public void TheNotAnsweringYetWordsAreShortAndPlain()
    {
        SnowflakeSummary n = SnowflakeSummary.NotAnsweringYet;
        Assert.InRange(n.Headline.Split(' ').Length, 1, 5);
        Assert.InRange(n.Line.Split(' ').Length, 1, 8);
        Assert.DoesNotContain("proxy", n.Headline + n.Line, StringComparison.OrdinalIgnoreCase);
        Assert.False(n.IsLooking);
    }

    [Fact]
    public void TheCountOfMissesDoesNotMatterOnlyTheClockDoes()
    {
        ProxyStatus s = new();
        Assert.Null(s.Observe(null, T));
        Assert.Equal("Not running", s.Observe(null, T.AddMinutes(10))!.Summary.Headline);   // one more poll, ten minutes on (the PC was asleep): the first miss ever seen after the grace says so
    }

    [Fact]
    public void NoGraceAfterAStartPressOrWhenNotSetUp()
    {
        ProxyStatus pressed = new();
        pressed.NoteStartAccepted(T);
        Assert.Equal("Starting up", pressed.Observe(null, T.AddSeconds(1))!.Summary.Headline);   // it already knows what it is waiting for
        ProxyStatus notSetUp = new();
        notSetUp.NoteNotInstalled();
        Assert.Equal("Ready to start", notSetUp.Observe(null, T)!.Summary.Headline);
    }

    [Fact]
    public void ALateAnswerIsShownAndEndsTheGraceForGood()
    {
        ProxyStatus s = new();
        Assert.Null(s.Observe(null, T));
        Assert.Equal("Helping 1 person now", s.Observe(Running(), T.AddSeconds(100))!.Summary.Headline);
        Assert.Null(s.Observe(null, T.AddSeconds(105)));                                       // the one tolerated miss
        Assert.Equal("Not running", s.Observe(null, T.AddSeconds(110))!.Summary.Headline);   // and the grace is not given back: it ran, and it stopped
    }

    [Fact]
    public void AfterAGoodAnswerTwoMissesStayNotRunning()
    {
        ProxyStatus s = new();
        Assert.NotNull(s.Observe(Running(), T));
        Assert.Null(s.Observe(null, T.AddSeconds(5)));                                       // the usual one tolerated miss after a good reading
        Assert.Equal("Not running", s.Observe(null, T.AddSeconds(10))!.Summary.Headline);
        Assert.Equal("Not running", s.Observe(null, T.AddSeconds(15))!.Summary.Headline);   // and it does not go back to checking
    }

    [Fact]
    public void CheckingWithNoButtonUntilAnAnswerOrTheGraceEnds()
    {
        ProxyStatus s = new();
        List<ProxyView> seen = [];
        s.Changed += seen.Add;
        ProxyView looking = s.ShowLooking(T);
        Assert.Same(looking, s.Current);
        Assert.Equal(SnowflakeSummary.Looking, looking.Summary);
        Assert.Equal("Checking…", looking.Summary.Headline);   // not "not running": nobody has asked yet
        Assert.Equal(ControlAction.None, looking.Action);       // so there is nothing to start, pause or continue
        Assert.Null(looking.Reading);
        Assert.Single(seen);                                    // the tray is told, so it draws it
        Assert.Null(s.Observe(null, T.AddSeconds(1)));                                     // asked, and no answer: sharing may still be starting, so still checking
        Assert.Same(looking, s.Current);
        Assert.Equal("Not running", s.Observe(null, T.AddMinutes(3))!.Summary.Headline);   // three minutes on, and no answer: now it can say so
        Assert.Equal(ControlAction.Start, s.Current!.Action);
        s.ShowLooking(T.AddMinutes(3));
        Assert.Equal("Helping 1 person now", s.Observe(Running(), T.AddMinutes(3).AddSeconds(1))!.Summary.Headline);
    }

    [Fact]
    public void OneMissIsToleratedAndAGoodAnswerResetsIt()
    {
        ProxyStatus s = new();
        Assert.NotNull(s.Observe(Running(), T));
        Assert.Null(s.Observe(null, T.AddSeconds(5)));
        Assert.Equal("Helping 1 person now", s.Current!.Summary.Headline);
        Assert.Equal("Not running", s.Observe(null, T.AddSeconds(10))!.Summary.Headline);
        Assert.NotNull(s.Observe(Running(), T.AddSeconds(15)));
        Assert.Null(s.Observe(null, T.AddSeconds(20)));   // and a good reading gives back the one miss
    }

    [Fact]
    public void AfterStartIsAcceptedItIsStartingUpThenDidNotStayOn()
    {
        ProxyStatus s = new();
        s.NoteStartAccepted(T);
        ProxyView starting = s.Show(null, T.AddSeconds(5));
        Assert.Equal("Starting up", starting.Summary.Headline);
        Assert.Equal(ControlAction.None, starting.Action);
        ProxyView gone = s.Show(null, T.AddSeconds(31));
        Assert.Equal("Did not stay on", gone.Summary.Headline);
        Assert.Equal(ControlAction.Start, gone.Action);
        s.Show(Running(), T.AddSeconds(40));
        Assert.Equal("Not running", s.Show(null, T.AddSeconds(50)).Summary.Headline);   // an answer ended that start's story
    }

    /// <summary>This account cannot see that the settings are damaged, and a plain start would end the same way each time: the helper looks and mends them.</summary>
    [Fact]
    public void AStartThatEndedOnAnAccountThatSeesNoSettingsGoesThroughTheHelperNext()
    {
        ProxyStatus s = new() { MayControl = () => true };
        s.NoteStartAccepted(T);
        s.NoteDetails(new ServiceDetails(Closed: true));
        ProxyView gone = s.Show(null, T.AddSeconds(31));
        Assert.Equal(("Did not stay on", ControlAction.PutRight), (gone.Summary.Headline, gone.Action));
        s.NoteDetails(new ServiceDetails(Closed: false));
        Assert.Equal(ControlAction.Start, s.Show(null, T.AddSeconds(32)).Action);
    }

    [Fact]
    public void AStartStillPendingAtThreeMinutesDidNotStayOn()
    {
        ProxyStatus s = new();
        s.NoteStartAccepted(T);
        s.NoteChanging();                                                // START_PENDING
        Assert.Equal("Starting up", s.Observe(null, T.AddSeconds(170))!.Summary.Headline);
        ProxyView gone = s.Observe(null, T + ProxyStatus.StartPatience)!;
        Assert.Equal("Did not stay on", gone.Summary.Headline);
        Assert.Equal(ControlAction.Start, gone.Action);
        s.NoteStopped(false);                                            // then it is running, and silent
        Assert.Equal("Cannot check sharing", s.Observe(null, T + ProxyStatus.StartPatience)!.Summary.Headline);
        s.NoteChanging();                                                // stopping: no longer said to be up
        Assert.NotEqual("Cannot check sharing", s.Show(null, T + ProxyStatus.StartPatience).Summary.Headline);
    }

    [Fact]
    public void StartingUpOutlastsThirtySecondsWhileWindowsSaysUp()
    {
        // sc start on a service that is already starting returns 1056, which counts as done: the press is accepted and the service can take longer than 30 seconds to answer.
        ProxyStatus s = new();
        s.NoteStartAccepted(T);
        s.NoteStopped(false);                                            // Windows, after the press: START_PENDING (or RUNNING)
        Assert.Equal("Starting up", s.Observe(null, T.AddSeconds(31))!.Summary.Headline);
        Assert.Equal(ControlAction.None, s.Current!.Action);
        Assert.Equal("Starting up", s.Observe(null, T.AddSeconds(170))!.Summary.Headline);
        ProxyView gone = s.Observe(null, T + ProxyStatus.StartPatience)!;
        Assert.Equal("Cannot check sharing", gone.Summary.Headline);           // up for three minutes and still silent: it runs and cannot be checked
        Assert.Equal(ControlAction.Stop, gone.Action);                 // Start would do nothing; it may still be sharing
        Assert.Equal(TimeSpan.FromMinutes(3), ProxyStatus.StartPatience);
    }

    [Fact]
    public void AnUpButSilentServiceOffersStopNotStart()
    {
        ProxyStatus s = new();
        _ = s.Observe(Running(), T);
        s.NoteStopped(false);
        ProxyView silent = s.Show(null, T.AddMinutes(10));
        Assert.Equal(SnowflakeSummary.OnButSilent, silent.Summary);
        Assert.Equal(ControlAction.Stop, silent.Action);   // it may still be sharing: Stop is how to be sure it is not
        s.NoteStopped(true);
        Assert.Equal("Not running", s.Show(null, T.AddMinutes(11)).Summary.Headline);
    }

    [Fact]
    public void AServiceWhoseStatusCannotBeReadIsNeverSaidToBeOn()
    {
        ProxyStatus s = new();
        s.NoteStopped(false);
        ProxyView silent = s.Show(null, T);
        Assert.Equal("Cannot check sharing", silent.Summary.Headline);
        Assert.Equal("It may still be on.", silent.Summary.Line);
        Assert.DoesNotContain("is on", silent.Summary.Headline + silent.Summary.Line + silent.Summary.More, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStoppedServiceOffersStartAtOnce(bool forWindow)
    {
        ProxyStatus s = new();
        _ = s.NoteProgram(SharingProgramState.UpToDate);
        s.NotePaused();
        ProxyView paused = s.Observe(null, T, forWindow)!;                // in the first seconds: what Windows said is known, so there is nothing to wait for
        Assert.Equal(SnowflakeSummary.Of(new SnowflakeReading { State = ProxyState.PausedByUser }), paused.Summary);   // the words its own page would give
        Assert.Equal("Stopped", paused.Summary.Headline);
        Assert.Equal(ControlAction.Start, paused.Action);
        s.NoteStartAccepted(T.AddSeconds(1));                             // Windows took the Start: it is up, and no longer said to be stopped
        s.NoteStopped(false);
        ProxyView after = s.Observe(null, T.AddSeconds(2), forWindow)!;
        Assert.Equal("Starting up", after.Summary.Headline);
        Assert.Equal(ControlAction.None, after.Action);
        Assert.Equal(SnowflakeSummary.OnButSilent, s.Observe(null, T.AddSeconds(1) + ProxyStatus.StartPatience, forWindow)!.Summary);
    }

    [Fact]
    public void AStopIsForgottenWhenAnythingElseIsHeard()
    {
        ProxyStatus s = new();
        s.NotePaused();
        s.NoteStopped(false);
        Assert.Equal(SnowflakeSummary.OnButSilent, s.Show(null, T).Summary);
        s.NotePaused();
        s.NoteStopped(true);
        Assert.Equal("Not running", s.Show(null, T).Summary.Headline);
        s.NotePaused();
        s.NoteChanging();
        Assert.NotEqual("Stopped", s.Show(null, T).Summary.Headline);
        s.NotePaused();
        _ = s.Show(Running(), T);
        Assert.NotEqual("Stopped", s.Show(null, T).Summary.Headline);
        s.NotePaused();
        s.NoteStartAccepted(T);
        Assert.Equal("Starting up", s.Show(null, T).Summary.Headline);
        s.NotePaused();                                                   // a start of a paused service changes nothing, and Windows then says it is paused
        Assert.Equal("Stopped", s.Show(null, T.AddSeconds(1)).Summary.Headline);
    }

    [Fact]
    public void AnAccountWithNoRightSeesStoppedWithNoButton()
    {
        ProxyStatus s = new() { AccountCanApprove = false, MayControl = () => false };
        s.NotePaused();
        ProxyView paused = s.Show(null, T);
        Assert.Equal("Stopped", paused.Summary.Headline);
        Assert.Equal(ControlAction.None, paused.Action);
        Assert.DoesNotContain("Start sharing", paused.Summary.More, StringComparison.Ordinal);
    }

    [Fact]
    public void AStartThatStopsOrGoesUnheardDidNotStayOn()
    {
        ProxyStatus stopped = new();
        stopped.NoteStartAccepted(T);
        stopped.NoteStopped(false);
        stopped.NoteStopped(true);                                       // it started and stopped again
        Assert.Equal("Did not stay on", stopped.Observe(null, T.AddSeconds(31))!.Summary.Headline);
        ProxyStatus asked = new();
        asked.NoteStopped(false);                                        // what Windows said BEFORE the press is not an answer to it
        asked.NoteStartAccepted(T);
        Assert.Equal("Did not stay on", asked.Observe(null, T.AddSeconds(31))!.Summary.Headline);   // (nothing Windows said after the press: thirty seconds)
    }

    [Fact]
    public void NotRunningTurnsToCheckingOnceWindowsSaysNotStopped()
    {
        // A service set to start after Windows does reads as stopped until its delay is over: "Not running" must not stay up while it starts.
        foreach (bool forWindow in new[] { true, false })
        {
            ProxyStatus s = new();
            s.NoteStopped(true);
            Assert.Equal("Not running", s.Observe(null, T.AddSeconds(2), forWindow)!.Summary.Headline);
            s.NoteStopped(false);                                          // the next query: starting
            ProxyView v = s.Observe(null, T.AddSeconds(7), forWindow)!;
            Assert.Equal("Checking…", v.Summary.Headline);
            Assert.Equal(ControlAction.None, v.Action);
            Assert.Null(s.Observe(null, T.AddSeconds(12), forWindow));    // and then what is shown stays
        }
        ProxyStatus patient = new();
        patient.NoteStopped(true);
        _ = patient.Observe(null, T.AddSeconds(2), forWindow: true);
        patient.NoteStopped(false);
        Assert.Equal("Sharing is not ready yet", patient.Observe(null, T.AddSeconds(20), forWindow: true)!.Summary.Headline);
    }

    [Fact]
    public void TheTraysNotRunningClearsInCurrentToo()
    {
        ProxyStatus s = new();
        s.NoteStopped(true);
        _ = s.Observe(null, T.AddSeconds(2));                              // the tray's poll
        s.NoteStopped(false);                                              // the window's probe, later
        _ = s.Observe(null, T.AddSeconds(7));
        Assert.Equal("Checking…", s.Current!.Summary.Headline);
    }

    [Fact]
    public void OnlyAnEarlyStopSaysSharingMayStartByItself()
    {
        ProxyStatus early = new();
        early.NoteStopped(true);
        SnowflakeSummary a = early.Observe(null, T.AddSeconds(1))!.Summary;
        Assert.Equal("Not running", a.Headline);
        Assert.Contains("may start by itself", a.More, StringComparison.Ordinal);   // a delayed-start service reads as stopped until its delay is over
        Assert.Equal("Press Start sharing.", a.Line);   // and what starts it now
        ProxyStatus late = new();
        late.NoteStopped(true);
        _ = late.Observe(null, T.AddSeconds(-1));                          // the clock starts here
        SnowflakeSummary b = late.Observe(null, T + ProxyStatus.SignInGrace)!.Summary;
        Assert.Equal("Not running", b.Headline);
        Assert.DoesNotContain("by itself", b.More, StringComparison.Ordinal);       // Puddle Jumper has been up for the whole delay: nothing is coming
        ProxyStatus pressed = new();
        pressed.NoteStartAccepted(T);
        pressed.NoteStopped(true);
        Assert.DoesNotContain("by itself", pressed.Show(null, T.AddSeconds(40)).Summary.More, StringComparison.Ordinal);
    }

    [Fact]
    public void SharingThatIsNotThereIsPutThereByStartSharing()
    {
        ProxyStatus s = new();
        s.NoteNotInstalled();
        ProxyView v = s.Show(null, T);
        Assert.Equal("Ready to start", v.Summary.Headline);
        Assert.Equal(ControlAction.PutRight, v.Action);
        Assert.True(v.Summary.HasNoSharingHere);
        Assert.Equal(ControlAction.Stop, s.Show(Running(), T.AddSeconds(5)).Action);
        Assert.Equal(ControlAction.Start, s.Show(null, T.AddSeconds(10)).Action);
    }

    [Fact]
    public void AStandardAccountIsToldThatAnAdministratorHasToStartItWhereItIsNotThere()
    {
        ProxyStatus s = new() { AccountCanApprove = false };
        s.NoteNotInstalled();
        ProxyView v = s.Show(null, T);
        Assert.Equal("An administrator of this PC has to start it.", v.Summary.Line);
        Assert.Equal(ControlAction.None, v.Action);   // the helper would only refuse
        Assert.Equal(ControlAction.Stop, s.Show(Running(), T.AddSeconds(5)).Action);
        Assert.Equal(ControlAction.Start, s.Show(null, T.AddSeconds(10)).Action);
    }

    // ---- sgc-labs/PuddleJumper#206: a standard account is offered only what will work for it ----

    [Fact]
    public void AStandardAccountIsNotOfferedToSwitchSharingOn()
    {
        ProxyStatus s = new() { AccountCanApprove = false };
        ProxyView v = s.Show(Off(), T);
        Assert.Equal(ControlAction.None, v.Action);
        Assert.Equal("An administrator of this PC has to start it.", v.Summary.Line);
        Assert.Equal(SnowflakeSummary.AskAnAdministrator, v.Summary.More);
    }

    [Fact]
    public void AStandardAccountOnMeteredIsToldAnAdminHasToChangeIt()
    {
        ProxyStatus s = new() { AccountCanApprove = false };
        ProxyView v = s.Show(Running() with { State = ProxyState.PausedOnMetered }, T);
        Assert.Contains("an administrator has to switch off Pause on a limited-data connection", v.Summary.More, StringComparison.Ordinal);
        Assert.DoesNotContain("in Settings", v.Summary.More, StringComparison.Ordinal);
    }

    [Fact]
    public void AStandardAccountIsNotOfferedToPutSnowflakeBack()
    {
        ProxyStatus s = new() { AccountCanApprove = false };
        Assert.True(s.NoteProgram(SharingProgramState.Missing));
        ProxyView v = s.Show(null, T);
        Assert.Equal(ControlAction.None, v.Action);
        Assert.Equal("An administrator of this PC has to start it.", v.Summary.Line);
    }

    [Fact]
    public void NoRightMeansNoButtonAndNoLineNamingOne()
    {
        ProxyStatus s = new() { AccountCanApprove = false, MayControl = () => false };
        ProxyView[] views = [s.Show(Running(), T), s.Show(null, T.AddSeconds(5)), s.Show(Running() with { State = ProxyState.PausedByUser }, T.AddSeconds(10))];
        Assert.All(views, v =>
        {
            Assert.Equal(ControlAction.None, v.Action);
            Assert.DoesNotMatch("(?i)press (start|stop)|until you start it|you press", v.Summary.Line + " " + v.Summary.More);
        });
        Assert.DoesNotContain("VPN", views[0].Summary.More, StringComparison.Ordinal);   // the advice names a button this account does not have
        Assert.Equal(SnowflakeSummary.NoRightLine, views[1].Summary.Line);
        Assert.Equal(SnowflakeSummary.NoRightLine, views[2].Summary.Line);
    }

    [Fact]
    public void AStandardAccountWithoutTheRightIsNotToldToPressAButtonBeforeTheFirstAnswer()
    {
        ProxyStatus s = new() { AccountCanApprove = false, MayControl = () => false };
        Assert.Null(s.Observe(null, T, forWindow: true)?.Summary.Line);
        ProxyView v = s.Observe(null, T + ProxyStatus.WindowPatience, forWindow: true)!;
        Assert.Equal(ControlAction.None, v.Action);
        Assert.Equal("Sharing is not ready yet", v.Summary.Headline);
        Assert.Equal("Wait a minute.", v.Summary.Line);
    }

    [Fact]
    public void WordsWithoutButtonsNameNoButton()
    {
        Assert.Equal("Wait a minute.", SnowflakeSummary.NotAnsweringYet.WithoutTheButtons().Line);
        Assert.Equal("Windows will start sharing soon.", SnowflakeSummary.StartingSoon.WithoutTheButtons().Line);
        SnowflakeSummary notYet = SnowflakeSummary.NotRunningYet.WithoutTheButtons();
        Assert.Equal(SnowflakeSummary.NoRightLine, notYet.Line);
        Assert.Equal("If Windows has just started, sharing may start by itself soon.", notYet.More);
        Assert.Equal(SnowflakeSummary.NoRightLine, SnowflakeSummary.NotStaying.WithoutTheButtons().Line);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(5, false)]   // access denied: Windows refuses the right itself
    [InlineData(1060, true)]   // no such service: not being able to tell keeps the button
    public void TheRightToStartAndPauseIsRefusedOnlyByAccessDenied(int code, bool held) =>
        Assert.Equal(held, new SnowflakeServiceControl.ControlRight(() => code, TimeSpan.FromSeconds(30)).Held());

    [Fact]
    public void SlowRightCheckAsksOnceAndUsesTheLateAnswer()
    {
        using ManualResetEventSlim started = new();
        using ManualResetEventSlim answer = new();
        int asked = 0;
        SnowflakeServiceControl.ControlRight right = new(() =>
        {
            Interlocked.Increment(ref asked);
            started.Set();
            answer.Wait(TimeSpan.FromSeconds(30));
            return 5;
        }, TimeSpan.FromMilliseconds(20));
        Assert.True(right.Held());
        Assert.True(right.Held());
        Assert.True(started.Wait(TimeSpan.FromSeconds(30)));
        Assert.Equal(1, Volatile.Read(ref asked));   // the second look did not ask again
        answer.Set();
        Assert.True(SpinWait.SpinUntil(() => !right.Held(), TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void AnAnswerAboutTheRightIsKeptForAMinute()
    {
        long now = 0;
        int asked = 0, code = 5;
        SnowflakeServiceControl.ControlRight right = new(() => { asked++; return code; }, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1), () => now);
        Assert.False(right.Held());
        code = 0;
        now = 59_000;
        Assert.False(right.Held());   // within the minute: Windows is not asked again
        Assert.Equal(1, asked);
        now = 60_000;
        Assert.True(right.Held());
        Assert.Equal(2, asked);
    }

    [Fact]
    public void AStandardAccountWithTheRightHasStartAndStop()
    {
        ProxyStatus s = new() { AccountCanApprove = false, MayControl = () => true };
        Assert.Equal(ControlAction.Stop, s.Show(Running(), T).Action);
        Assert.Equal(ControlAction.Start, s.Show(null, T.AddSeconds(5)).Action);
    }

    [Fact]
    public void AnAdministratorGetsEveryButton()
    {
        ProxyStatus s = new();
        Assert.Equal(ControlAction.PutRight, s.Show(Off(), T).Action);
        Assert.Equal(ControlAction.Stop, s.Show(Running(), T.AddSeconds(5)).Action);
        Assert.Equal(ControlAction.Start, s.Show(null, T.AddSeconds(10)).Action);
    }

    [Fact]
    public void AcceptingStartForgetsNotSetUp()
    {
        ProxyStatus s = new();
        s.NoteNotInstalled();
        s.NoteStartAccepted(T);
        Assert.Equal("Starting up", s.Show(null, T.AddSeconds(1)).Summary.Headline);
    }

    [Fact]
    public void EveryViewIsAnnouncedToWhoeverIsListening()
    {
        ProxyStatus s = new();
        List<ProxyView> seen = [];
        s.Changed += seen.Add;
        s.Observe(Running(), T);
        s.Observe(null, T.AddSeconds(5));   // a tolerated miss is not a change
        s.Show(null, T.AddSeconds(10));
        Assert.Equal(2, seen.Count);
        Assert.Same(s.Current, seen[^1]);
    }

    [Fact]
    public void WatchesForStartOnlyEarlyInAStoppedService()
    {
        ProxyStatus s = new();
        Assert.False(s.WatchesForStart(T));            // nothing is known yet
        s.Observe(null, T);
        s.NoteStopped(true);
        Assert.True(s.WatchesForStart(T.AddSeconds(5)));
        Assert.True(s.WatchesForStart(T + ProxyStatus.SignInGrace - TimeSpan.FromSeconds(1)));
        Assert.False(s.WatchesForStart(T + ProxyStatus.SignInGrace));   // stopped for good: the usual pace, not a process every few seconds for ever
        s.NoteStopped(false);
        Assert.False(s.WatchesForStart(T.AddSeconds(5)));
    }

    // ---- a Start press that Windows has not answered yet ----

    [Fact]
    public void AStartPressIsStartingUpEvenIfLastStopped()
    {
        ProxyStatus s = new();
        s.NoteStopped(true);                                       // what Windows said before the press
        ProxyView shown = s.Show(null, T);
        Assert.Equal("Not running", shown.Summary.Headline);
        List<ProxyView> changed = [];
        s.Changed += changed.Add;
        ProxyView pressed = s.NoteStartPressed(T);
        Assert.Equal("Starting up", pressed.Summary.Headline);
        Assert.Equal(ControlAction.None, pressed.Action);
        Assert.Same(pressed, s.Current);
        Assert.Same(pressed, Assert.Single(changed));              // the tray is told at once
        s.NoteStopped(true);                                       // Windows asked again before it took the press: still stopped
        Assert.Equal("Starting up", s.Observe(null, T.AddSeconds(2), forWindow: true)!.Summary.Headline);
        Assert.Equal("Starting up", s.Observe(null, T.AddSeconds(3))!.Summary.Headline);
    }

    [Fact]
    public void ARefusedPressPutsBackTheViewAndATakenOneStartsUp()
    {
        ProxyStatus s = new();
        ProxyView before = s.Show(null, T);
        _ = s.NoteStartPressed(T);
        List<ProxyView> changed = [];
        s.Changed += changed.Add;
        s.NoteStartNotAccepted();
        Assert.Same(before, s.Current);
        Assert.Same(before, Assert.Single(changed));
        s.NoteStartNotAccepted();                                  // twice: nothing more
        Assert.Single(changed);
        Assert.Equal("Not running", s.Show(null, T.AddSeconds(1)).Summary.Headline);

        ProxyStatus t = new();
        _ = t.Show(null, T);
        _ = t.NoteStartPressed(T);
        t.NoteStartAccepted(T.AddSeconds(2));
        t.NoteStartNotAccepted();                                  // a late "not taken" after it was taken changes nothing
        Assert.Equal("Starting up", t.Show(null, T.AddSeconds(10)).Summary.Headline);
        Assert.Equal("Did not stay on", t.Show(null, T.AddSeconds(40)).Summary.Headline);
    }

    [Fact]
    public void AnAnswerDuringAPressOutlivesARefusal()
    {
        ProxyStatus s = new();
        _ = s.Show(null, T);
        _ = s.NoteStartPressed(T);
        ProxyView answered = s.Show(Running(), T.AddSeconds(1));   // it was already running
        s.NoteStartNotAccepted();                                  // and then sc.exe said it did not take the press (failed, or no right)
        Assert.Same(answered, s.Current);
        Assert.Equal("Not running", s.Show(null, T.AddSeconds(60)).Summary.Headline);   // no press is still under way
    }

    [Fact]
    public void TwoPressesStayStartingUpUntilBothAreAnswered()
    {
        // The tray's Start and the open window's Start are separate buttons: the second can be pressed while Windows has not answered the first.
        ProxyStatus s = new();
        s.NoteStopped(true);
        ProxyView before = s.Show(null, T);
        Assert.Equal("Not running", before.Summary.Headline);
        _ = s.NoteStartPressed(T);
        ProxyView second = s.NoteStartPressed(T.AddSeconds(1));
        Assert.Equal("Starting up", second.Summary.Headline);
        s.NoteStartNotAccepted();                                  // the second is turned away while the first still waits
        Assert.True(s.IsStartWaiting);
        Assert.Equal("Starting up", s.Current!.Summary.Headline);  // not "Not running" while Windows may still be starting it
        Assert.Equal("Starting up", s.Observe(null, T.AddSeconds(2))!.Summary.Headline);
        s.NoteStartNotAccepted();                                  // and the first too
        Assert.False(s.IsStartWaiting);
        Assert.Same(before, s.Current);                            // what was shown before the presses, not the "Starting up" of the first
    }

    [Fact]
    public void NotInstalledLastsUntilAReadingOrAcceptedStart()
    {
        ProxyStatus s = new();
        Assert.False(s.IsNotInstalled);
        s.NoteNotInstalled();
        Assert.True(s.IsNotInstalled);
        _ = s.Show(Running(), T);
        Assert.False(s.IsNotInstalled);
        s.NoteNotInstalled();
        s.NoteStartAccepted(T);
        Assert.False(s.IsNotInstalled);
    }

    [Fact]
    public void SettingsTheHelperCouldNotOpenAreNotOfferedAgain()
    {
        ProxyStatus s = new() { AccountCanBeNamed = true };
        s.NoteDetails(new ServiceDetails(Closed: true, NobodyNamed: true));
        s.NoteStopped(false);
        Assert.True(s.Show(null, DateTimeOffset.Now).Summary.OffersSettings);
        s.NoteSettingsRefused();
        s.NoteDetails(new ServiceDetails(Closed: true, NobodyNamed: true));   // the next look says the same of the service
        ProxyView view = s.Show(null, DateTimeOffset.Now);
        Assert.False(view.Summary.OffersSettings);
        Assert.Equal("It may be paused.", view.Summary.Line);
    }

    [Theory]
    [InlineData(true, true, true, false)]     // nobody named, an administrator
    [InlineData(true, false, false, false)]   // nobody named, a standard account
    [InlineData(false, true, false, false)]   // somebody named already
    [InlineData(true, true, true, true)]      // the same, where no hourly numbers will come
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, true)]
    public void SettingsAreOfferedWhereNobodyIsNamedToAnAdministratorOnly(bool nobody, bool administrator, bool offered, bool noPlace)
    {
        foreach (bool stopped in new[] { false, true })
        {
            ProxyStatus s = new() { AccountCanApprove = administrator, AccountCanBeNamed = administrator };
            s.NoteDetails(new ServiceDetails(Closed: true, NobodyNamed: nobody, NoPlaceForNumbers: noPlace, KeepsStops: true));
            if (stopped) { s.NotePaused(); } else { s.NoteStopped(false); }
            ProxyView view = s.Show(null, DateTimeOffset.Now);
            Assert.Equal(offered, view.Summary.OffersSettings);
            Assert.Equal(offered, view.Summary.SettingsAskFirst);
            Assert.Equal(stopped ? "Stopped" : "Switched on", view.Summary.Headline);
            Assert.Equal(stopped ? "It stays off until you start it." : "It may be paused.", view.Summary.Line);
            if (!stopped) { Assert.StartsWith(offered ? "Open Settings to see the numbers on this Windows account." : noPlace ? "Numbers are not shown on this Windows account." : "How many people you help right now is not shown on this Windows account.", view.Summary.More, StringComparison.Ordinal); }
            Assert.True(view.Summary.HasNoSharingHere);
            Assert.Equal(stopped ? ControlAction.Start : ControlAction.Stop, view.Action);
            Assert.Equal(offered, TrayModel.Of(view).Menu.Any(m => m.Command == TrayCommand.Settings));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnotherAccountSeesTheHourlyNumbersOnlyWhileSharingIsOn(bool offered)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
        try
        {
            DateTimeOffset hour = new(new DateTime(2026, 12, 23, 14, 0, 0, DateTimeKind.Local));
            SharedNumbers numbers = new(hour.ToUniversalTime(), 8, 350, new DateOnly(2026, 12, 1), 44, 4600);
            ProxyStatus s = new() { AccountCanApprove = offered, AccountCanBeNamed = offered };
            s.NoteDetails(new ServiceDetails(Closed: true, NobodyNamed: offered, Numbers: numbers, KeepsStops: true));
            s.NoteStopped(false);
            ProxyView on = s.Show(null, hour);
            Assert.Equal("Switched on", on.Summary.Headline);
            Assert.Equal("It may be paused.", on.Summary.Line);
            Assert.StartsWith("Numbers up to 14:00.", on.Summary.More, StringComparison.Ordinal);
            Assert.Equal(offered, on.Summary.SettingsAskFirst);
            Assert.True(on.Summary.HasNoSharingHere);
            Assert.Equal(["Today", "This month"], on.Figures!.Select(f => f.Label));
            Assert.Equal(["8", "44"], on.Figures!.Select(f => f.Number));
            Assert.Equal(SnowflakeSummary.Figures(numbers), on.Figures);
            TrayModel tray = TrayModel.Of(on);
            Assert.Equal([new TrayNumber("Connections", "8"), new TrayNumber("Data used", "350 KB")], tray.Today!);   // the hourly numbers, on the card and behind Connections
            Assert.Contains(tray.Menu, m => m.Command == TrayCommand.Connections);

            s.NotePaused();   // stopped: they would stand still, then go
            ProxyView off = s.Show(null, hour);
            Assert.Equal("It stays off until you start it.", off.Summary.Line);
            Assert.Null(off.Figures);

            s.NoteDetails(new ServiceDetails(Numbers: numbers));   // the folder is open to this account: its own numbers are the ones to show
            s.NoteStopped(false);
            Assert.Null(s.Show(null, hour).Figures);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>The servers' answer is up to an hour old, so it is told in the past and never as sharing that works.</summary>
    [Theory]
    [InlineData(null, "It may be paused.")]
    [InlineData(true, "It may be paused.")]
    [InlineData(false, "The server was not answering at 14:00.")]
    public void AnotherAccountIsToldWhenTheServerWasNotAnswering(bool? answered, string line)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-GB");
        try
        {
            DateTimeOffset hour = new(new DateTime(2026, 12, 23, 14, 0, 0, DateTimeKind.Local));
            SharedNumbers numbers = new(hour.ToUniversalTime(), 8, 350, new DateOnly(2026, 12, 1), 44, 4600) { ServersAnswered = answered };
            ProxyStatus s = new();
            s.NoteDetails(new ServiceDetails(Closed: true, Numbers: numbers, KeepsStops: true));
            s.NoteStopped(false);
            ProxyView on = s.Show(null, hour);
            Assert.Equal(("Switched on", line, SummaryLevel.Paused), (on.Summary.Headline, on.Summary.Line, on.Summary.Level));
            Assert.Null(on.Summary.Fix);   // nothing here to put right
            Assert.Equal((ControlAction.Stop, true, true), (on.Action, on.Summary.HasNoSharingHere, on.Summary.IsOnElsewhere));
            Assert.Equal(SnowflakeSummary.Figures(numbers), on.Figures);

            s.NotePaused();
            ProxyView off = s.Show(null, hour);
            Assert.Equal(("Stopped", "It stays off until you start it.", false), (off.Summary.Headline, off.Summary.Line, off.Summary.IsOnElsewhere));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void WhereSomethingHasToBePutRightSettingsWait()
    {
        ProxyStatus off = new() { AccountCanBeNamed = true };
        off.NoteDetails(new ServiceDetails(Closed: true, SwitchedOff: true, NobodyNamed: true));
        off.NoteStopped(true);
        Assert.False(off.Show(null, DateTimeOffset.Now).Summary.OffersSettings);

        ProxyStatus missing = new() { AccountCanBeNamed = true };
        missing.NoteDetails(new ServiceDetails(Closed: true, NobodyNamed: true));
        missing.NoteStopped(true);
        _ = missing.NoteProgram(SharingProgramState.Missing);
        Assert.False(missing.Show(null, DateTimeOffset.Now).Summary.OffersSettings);
    }

    [Fact]
    public void NobodyIsNamedOnlyWhereTheRulesSaySo()
    {
        const string windows = "D:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCLCSWLOCRRC;;;IU)";
        Assert.True(SnowflakeServiceControl.NobodyNamed(() => windows));
        Assert.True(SnowflakeServiceControl.NobodyNamed(() => ServiceSddl.WithEveryone(windows, grant: true)));   // everyone's rule names nobody
        Assert.False(SnowflakeServiceControl.NobodyNamed(() => ServiceSddl.WithUser(windows, "S-1-5-21-1-2-3-1001", grant: true, ServiceSddl.StartStopPauseRights)));
        Assert.False(SnowflakeServiceControl.NobodyNamed(() => null));
        Assert.False(SnowflakeServiceControl.NobodyNamed(() => "no rules"));
        Assert.False(SnowflakeServiceControl.NobodyNamed(() => throw new System.ComponentModel.Win32Exception(5)));
        Assert.True(SnowflakeServiceControl.KeepsStops(() => ServiceSddl.WithEveryone(windows, grant: true)));
        Assert.False(SnowflakeServiceControl.KeepsStops(() => windows));   // as 0.9.1 and before left it: only the person's own rule
        Assert.False(SnowflakeServiceControl.KeepsStops(() => null));
        Assert.False(SnowflakeServiceControl.KeepsStops(() => throw new System.ComponentModel.Win32Exception(5)));
    }
}
