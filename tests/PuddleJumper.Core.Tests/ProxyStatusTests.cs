// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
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
        Assert.Equal("Helping 1 person", v.Summary.Headline);
        Assert.Equal(ControlAction.Pause, v.Action);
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
        Assert.True(s.NoteProgramMissing(true));
        Assert.True(s.NoteProgramMissing(true, noCopy: true));   // the copy went since the last look
        ProxyView v = s.Observe(null, T.AddSeconds(1))!;
        Assert.Equal(SnowflakeSummary.ProgramAndCopyMissing, v.Summary);
        Assert.Equal(ControlAction.GetUpdate, v.Action);
        Assert.True(s.NoteProgramMissing(true));   // installed again: it can be put back
        Assert.Equal(ControlAction.PutBack, s.Show(null, T.AddSeconds(2)).Action);
    }

    [Fact]
    public void AMissingProgramOffersPutBackAtOnce()
    {
        // nothing can start until it is put back, so there is no grace and Start is not offered
        ProxyStatus s = new();
        Assert.False(s.NoteProgramMissing(false));
        Assert.True(s.NoteProgramMissing(true));
        Assert.False(s.NoteProgramMissing(true));
        Assert.True(s.IsProgramMissing);
        ProxyView v = s.Observe(null, T.AddSeconds(1))!;
        Assert.Equal(SnowflakeSummary.ProgramMissing, v.Summary);
        Assert.Equal(ControlAction.PutBack, v.Action);
        Assert.Equal(SummaryLevel.Problem, v.Summary.Level);
        s.NoteStopped(true);   // what Windows says of a service whose program is gone changes nothing
        Assert.Equal(ControlAction.PutBack, s.Show(null, T.AddSeconds(2)).Action);
        Assert.Equal(ControlAction.Pause, s.Show(Running(), T.AddSeconds(3)).Action);   // it answers: put back
        Assert.False(s.IsProgramMissing);

        ProxyStatus started = new();
        _ = started.NoteProgramMissing(true);
        started.NoteStartAccepted(T);
        Assert.False(started.IsProgramMissing);

        ProxyStatus notSetUp = new();
        _ = notSetUp.NoteProgramMissing(true);
        notSetUp.NoteNotInstalled();   // nothing set up says more than a missing program
        Assert.Equal(ControlAction.SetUp, notSetUp.Show(null, T).Action);

        ProxyStatus back = new();
        _ = back.NoteProgramMissing(true);
        Assert.True(back.NoteProgramMissing(false));   // a later look found it again
        Assert.NotEqual(ControlAction.PutBack, back.Show(null, T).Action);
    }

    [Fact]
    public void ALeftBehindServiceOffersRemovalAtOnce()
    {
        // The service is there with no folder and no program: nothing can start, and removing what is left is the way back to Set up.
        ProxyStatus s = new();
        Assert.False(s.NoteLeftBehind(false));
        Assert.True(s.NoteLeftBehind(true));
        Assert.False(s.NoteLeftBehind(true));
        Assert.True(s.IsLeftBehind);
        s.NoteStopped(true);   // what Windows says of the service changes nothing
        ProxyView v = s.Observe(null, T.AddSeconds(1))!;
        Assert.Equal(SnowflakeSummary.LeftBehind, v.Summary);
        Assert.Equal(ControlAction.RemoveLeftover, v.Action);
        Assert.Equal(SummaryLevel.Problem, v.Summary.Level);
        Assert.False(v.Summary.HasNoSharingHere);   // Settings stays: it offers the removal too
        Assert.True(v.Summary.IsLeftBehind);

        ProxyStatus missingToo = new();
        _ = missingToo.NoteProgramMissing(true);
        _ = missingToo.NoteLeftBehind(true);   // with no folder there is nothing to put back into
        Assert.Equal(ControlAction.RemoveLeftover, missingToo.Show(null, T).Action);

        ProxyStatus removed = new();
        _ = removed.NoteLeftBehind(true);
        removed.NoteNotInstalled();   // removed: nothing is set up, and that is what is said
        Assert.False(removed.IsLeftBehind);
        Assert.Equal(SnowflakeSummary.NotSetUp, removed.Show(null, T).Summary);
        Assert.Equal(ControlAction.SetUp, removed.Show(null, T).Action);

        ProxyStatus answered = new();
        _ = answered.NoteLeftBehind(true);
        Assert.Equal(ControlAction.Pause, answered.Show(Running(), T).Action);
        Assert.False(answered.IsLeftBehind);

        ProxyStatus started = new();
        _ = started.NoteLeftBehind(true);
        started.NoteStartAccepted(T);
        Assert.False(started.IsLeftBehind);

        ProxyStatus another = new();
        _ = another.NoteLeftBehind(true);
        another.NoteSetUpByAnother();
        Assert.Equal(SnowflakeSummary.SetUpByAnother, another.Show(null, T).Summary);
    }

    [Fact]
    public void LeftBehindAsksStandardAccountForAnAdministrator()
    {
        ProxyStatus s = new() { AccountCanApprove = false };
        _ = s.NoteLeftBehind(true);
        ProxyView v = s.Show(null, T);
        Assert.Equal(ControlAction.None, v.Action);
        Assert.Equal(SnowflakeSummary.LeftBehind.Headline, v.Summary.Headline);
        Assert.Equal("An administrator has to remove it.", v.Summary.Line);
        Assert.EndsWith(SnowflakeSummary.AskAnAdministrator, v.Summary.More, StringComparison.Ordinal);
        Assert.True(v.Summary.IsLeftBehind);
    }

    [Fact]
    public void SharingSetUpByAnotherAccountOffersOnlyRemoval()
    {
        foreach (bool canApprove in new[] { true, false })
        {
            ProxyStatus s = new() { AccountCanApprove = canApprove, MayControl = () => true };
            s.NoteSetUpByAnother();
            Assert.True(s.IsSetUpByAnother);
            ProxyView v = s.Observe(null, T.AddSeconds(1))!;   // no grace: it is not this account's to wait for
            Assert.Equal(canApprove ? SnowflakeSummary.SetUpByAnother : SnowflakeSummary.SetUpByAnotherStandard, v.Summary);
            Assert.Equal(canApprove ? ControlAction.RemoveSharing : ControlAction.None, v.Action);   // an administrator may remove it, as in Settings under 0.9.0
            Assert.Contains(canApprove ? "Remove sharing takes it off this PC" : "An administrator can remove sharing", v.Summary.More, StringComparison.Ordinal);
            Assert.True(v.Summary.HasNoSharingHere);
            Assert.Equal(SummaryLevel.Paused, v.Summary.Level);
            Assert.Equal("Sharing belongs to another account", v.Summary.Headline);
            // the line says what the person can do: use that account, or have it removed (by themselves, or by an administrator)
            Assert.Equal(canApprove ? "Use their Windows account, or remove sharing." : "Use their Windows account, or ask an administrator.", v.Summary.Line);
        }

        ProxyStatus pressed = new();
        pressed.NoteStartAccepted(T);
        pressed.NoteSetUpByAnother();   // what Windows says now outranks a press made before it
        Assert.Equal(SnowflakeSummary.SetUpByAnother, pressed.Show(null, T.AddSeconds(1)).Summary);
        Assert.Equal(ControlAction.RemoveSharing, pressed.Show(null, T.AddSeconds(1)).Action);
    }

    [Fact]
    public void AnyOtherAnswerEndsSetUpByAnotherAccount()
    {
        ProxyStatus removed = new();
        removed.NoteSetUpByAnother();
        removed.NoteNotInstalled();   // the other account removed sharing
        Assert.False(removed.IsSetUpByAnother);
        Assert.Equal(ControlAction.SetUp, removed.Show(null, T).Action);

        ProxyStatus stopped = new();
        stopped.NoteSetUpByAnother();
        stopped.NoteStopped(true);   // this account may read it now (set up again by this account)
        Assert.False(stopped.IsSetUpByAnother);
        Assert.Equal(ControlAction.Start, stopped.Show(null, T).Action);

        ProxyStatus paused = new();
        paused.NoteSetUpByAnother();
        paused.NotePaused();
        Assert.Equal(ControlAction.Continue, paused.Show(null, T).Action);

        ProxyStatus read = new();
        read.NoteSetUpByAnother();
        Assert.Equal(ControlAction.Pause, read.Show(Running(), T).Action);   // a reading says more than any look
        Assert.False(read.IsSetUpByAnother);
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
        Assert.Equal(ControlAction.Pause, read.Show(Running(), T).Action);   // it answers: allowed after all
        Assert.False(read.IsProgramBlocked);

        ProxyStatus started = new();
        _ = started.NoteProgramBlocked(true);
        started.NoteStartAccepted(T);
        Assert.False(started.IsProgramBlocked);

        ProxyStatus gone = new();
        _ = gone.NoteProgramBlocked(true);
        _ = gone.NoteProgramMissing(true);   // then removed: putting it back comes first
        Assert.Equal(ControlAction.PutBack, gone.Show(null, T).Action);

        ProxyStatus notSetUp = new();
        _ = notSetUp.NoteProgramBlocked(true);
        notSetUp.NoteNotInstalled();
        Assert.Equal(ControlAction.SetUp, notSetUp.Show(null, T).Action);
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
    public void StartingSoonWordsAreShortAndNameTheButton()
    {
        SnowflakeSummary s = SnowflakeSummary.StartingSoon;
        Assert.Equal("Starting soon", s.Headline);
        Assert.True(s.Headline.Split(' ').Length <= 5);
        Assert.True(s.Line.Split(' ').Length <= 8);
        Assert.Contains("Start sharing now does not wait.", s.More, StringComparison.Ordinal);   // the main window's button says "Start sharing now" in this state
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
    public void AnUpServiceTakesBackStartAndLaterOffersPause()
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
        Assert.Equal(ControlAction.Pause, after.Action);                                // never Start; Pause, as it may still be sharing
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
        Assert.Equal("Not sharing yet", notSetUp.Observe(null, T)!.Summary.Headline);
    }

    [Fact]
    public void ALateAnswerIsShownAndEndsTheGraceForGood()
    {
        ProxyStatus s = new();
        Assert.Null(s.Observe(null, T));
        Assert.Equal("Helping 1 person", s.Observe(Running(), T.AddSeconds(100))!.Summary.Headline);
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
        Assert.Equal("Helping 1 person", s.Observe(Running(), T.AddMinutes(3).AddSeconds(1))!.Summary.Headline);
    }

    [Fact]
    public void OneMissIsToleratedAndAGoodAnswerResetsIt()
    {
        ProxyStatus s = new();
        Assert.NotNull(s.Observe(Running(), T));
        Assert.Null(s.Observe(null, T.AddSeconds(5)));
        Assert.Equal("Helping 1 person", s.Current!.Summary.Headline);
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
        Assert.Equal(ControlAction.Pause, gone.Action);                 // Start would do nothing; it may still be sharing
        Assert.Equal(TimeSpan.FromMinutes(3), ProxyStatus.StartPatience);
    }

    [Fact]
    public void AnUpButSilentServiceOffersPauseNotStart()
    {
        ProxyStatus s = new();
        _ = s.Observe(Running(), T);
        s.NoteStopped(false);
        ProxyView silent = s.Show(null, T.AddMinutes(10));
        Assert.Equal(SnowflakeSummary.OnButSilent, silent.Summary);
        Assert.Equal(ControlAction.Pause, silent.Action);   // it may still be sharing: Pause is how to be sure it is not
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
    public void APausedServiceOffersContinueAtOnce(bool forWindow)
    {
        ProxyStatus s = new();
        s.NotePaused();
        ProxyView paused = s.Observe(null, T, forWindow)!;                // in the first seconds: what Windows said is known, so there is nothing to wait for
        Assert.Equal(SnowflakeSummary.Of(new SnowflakeReading { State = ProxyState.PausedByUser }), paused.Summary);   // the words its own page would give
        Assert.Equal("Paused", paused.Summary.Headline);
        Assert.Equal(ControlAction.Continue, paused.Action);
        s.NoteContinueAccepted();                                         // Windows took the Continue: it is up, and no longer said to be paused
        ProxyView after = s.Observe(null, T.AddSeconds(2), forWindow)!;
        Assert.NotEqual("Paused", after.Summary.Headline);
        Assert.Equal(ControlAction.None, after.Action);
        Assert.Equal(SnowflakeSummary.OnButSilent, s.Observe(null, T + ProxyStatus.SignInGrace, forWindow)!.Summary);
    }

    [Fact]
    public void APauseIsForgottenWhenAnythingElseIsHeard()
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
        Assert.NotEqual("Paused", s.Show(null, T).Summary.Headline);
        s.NotePaused();
        _ = s.Show(Running(), T);
        Assert.NotEqual("Paused", s.Show(null, T).Summary.Headline);
        s.NotePaused();
        s.NoteStartAccepted(T);
        Assert.Equal("Starting up", s.Show(null, T).Summary.Headline);
        s.NotePaused();                                                   // a start of a paused service changes nothing, and Windows then says it is paused
        Assert.Equal("Paused", s.Show(null, T.AddSeconds(1)).Summary.Headline);
    }

    [Fact]
    public void AStandardAccountSeesPausedWithNoButton()
    {
        ProxyStatus s = new() { AccountCanApprove = false, MayControl = () => false };
        s.NotePaused();
        ProxyView paused = s.Show(null, T);
        Assert.Equal("Paused", paused.Summary.Headline);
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
        Assert.Contains("Start sharing starts it now", a.More, StringComparison.Ordinal);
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
    public void AProxyThatIsNotSetUpOffersToSetItUpUntilItAnswers()
    {
        ProxyStatus s = new();
        s.NoteNotInstalled();
        ProxyView v = s.Show(null, T);
        Assert.Equal("Not sharing yet", v.Summary.Headline);
        Assert.Equal(ControlAction.SetUp, v.Action);   // the one thing that fixes it
        Assert.Equal(ControlAction.Pause, s.Show(Running(), T.AddSeconds(5)).Action);
        Assert.Equal(ControlAction.Start, s.Show(null, T.AddSeconds(10)).Action);
    }

    [Fact]
    public void AStandardAccountIsToldAnAdministratorHasToSetItUpAndIsNotOfferedSetUp()
    {
        ProxyStatus s = new() { AccountCanApprove = false };
        s.NoteNotInstalled();
        ProxyView v = s.Show(null, T);
        Assert.Equal("Not sharing yet", v.Summary.Headline);
        Assert.Equal("An administrator has to start sharing.", v.Summary.Line);
        Assert.Equal(ControlAction.None, v.Action);   // Set up would only refuse
        Assert.True(v.Summary.IsNotSetUp);
        Assert.Equal(ControlAction.Pause, s.Show(Running(), T.AddSeconds(5)).Action);   // once an administrator has set it up, it is as for anyone
        Assert.Equal(ControlAction.Start, s.Show(null, T.AddSeconds(10)).Action);
    }

    // ---- sgc-labs/PuddleJumper#206: a standard account is offered only what will work for it ----

    [Fact]
    public void AStandardAccountIsNotOfferedToSwitchSharingOn()
    {
        ProxyStatus s = new() { AccountCanApprove = false };
        ProxyView v = s.Show(Off(), T);
        Assert.Equal(ControlAction.None, v.Action);
        Assert.Equal("An administrator can start sharing.", v.Summary.Line);
        Assert.Equal(SnowflakeSummary.AskAnAdministrator, v.Summary.More);
    }

    [Fact]
    public void AStandardAccountOnMeteredIsToldToAskAnAdmin()
    {
        ProxyStatus s = new() { AccountCanApprove = false };
        ProxyView v = s.Show(Running() with { State = ProxyState.PausedOnMetered }, T);
        Assert.Contains("an administrator has to switch off Pause on a limited-data connection", v.Summary.More, StringComparison.Ordinal);
        Assert.Contains(SnowflakeSummary.AskAnAdministrator, v.Summary.More, StringComparison.Ordinal);
        Assert.DoesNotContain("in Settings", v.Summary.More, StringComparison.Ordinal);
    }

    [Fact]
    public void AStandardAccountIsNotOfferedToPutSnowflakeBack()
    {
        ProxyStatus s = new() { AccountCanApprove = false };
        Assert.True(s.NoteProgramMissing(true));
        ProxyView v = s.Show(null, T);
        Assert.Equal(ControlAction.None, v.Action);
        Assert.Equal("An administrator has to put it back.", v.Summary.Line);
    }

    [Fact]
    public void NoRightMeansNoButtonAndNoLineNamingOne()
    {
        ProxyStatus s = new() { AccountCanApprove = false, MayControl = () => false };
        ProxyView[] views = [s.Show(Running(), T), s.Show(null, T.AddSeconds(5)), s.Show(Running() with { State = ProxyState.PausedByUser }, T.AddSeconds(10))];
        Assert.All(views, v =>
        {
            Assert.Equal(ControlAction.None, v.Action);
            Assert.DoesNotMatch("(?i)press (start|pause|continue)|start it|continue when|you press", v.Summary.Line + " " + v.Summary.More);
        });
        Assert.Contains("the account that first started sharing should pause it", views[0].Summary.More, StringComparison.Ordinal);   // the VPN advice names who can
        Assert.Equal("Use the Windows account that first started sharing.", views[1].Summary.Line);
        Assert.Equal("Use the Windows account that first started sharing.", views[2].Summary.Line);
        Assert.StartsWith("Anyone who was being helped was moved to another volunteer's computer. After sharing continues,", views[2].Summary.More, StringComparison.Ordinal);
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
        Assert.Equal("Windows starts sharing a minute or two after this PC starts.", SnowflakeSummary.StartingSoon.WithoutTheButtons().More);
        SnowflakeSummary notYet = SnowflakeSummary.NotRunningYet.WithoutTheButtons();
        Assert.Equal("Use the Windows account that first started sharing.", notYet.Line);
        Assert.Equal("If Windows has only just started, sharing may start by itself in a few minutes.", notYet.More);
        Assert.Equal("Use the Windows account that first started sharing.", SnowflakeSummary.NotStaying.WithoutTheButtons().Line);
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
    public void AStandardAccountThatSetUpSharingKeepsPauseAndStart()
    {
        ProxyStatus s = new() { AccountCanApprove = false, MayControl = () => true };
        Assert.Equal(ControlAction.Pause, s.Show(Running(), T).Action);
        Assert.Equal(ControlAction.Start, s.Show(null, T.AddSeconds(5)).Action);
    }

    [Fact]
    public void AnAdministratorGetsEveryButtonUnasked()
    {
        ProxyStatus s = new() { MayControl = () => throw new InvalidOperationException("asked") };
        Assert.Equal(ControlAction.SwitchOn, s.Show(Off(), T).Action);
        Assert.Equal(ControlAction.Pause, s.Show(Running(), T.AddSeconds(5)).Action);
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
}
