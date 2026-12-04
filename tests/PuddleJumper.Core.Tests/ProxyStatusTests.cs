// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>What the window and the tray share about the proxy between readings (issue #170).</summary>
public sealed class ProxyStatusTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 2, 9, 5, 7, TimeSpan.Zero);

    private static SnowflakeReading Running() => new() { State = ProxyState.Running, ClientsNow = 1 };

    [Fact]
    public void AGoodReadingGivesItsSummaryAndAction()
    {
        ProxyView v = new ProxyStatus().Show(Running(), T);
        Assert.Equal("Helping 1 person", v.Summary.Headline);
        Assert.Equal(ControlAction.Pause, v.Action);
        Assert.Equal(T, v.Taken);
    }

    [Fact]
    public void NoAnswerIsStillCheckingForThreeMinutesWhateverTheNumberOfPollsAndThenNotRunningWithStart()
    {
        // A service set to start after Windows does is up a minute or two after sign-in: it is the time since the app started that counts, not a number of misses (#228).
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
    public void AServiceWindowsSaysIsStoppedEndsTheGraceAtOnceAndOneThatIsNotStoppedKeepsIt()
    {
        // The person opened Puddle Jumper by hand while sharing is installed but stopped: no answer is coming by itself, so "Checking" would be false (#274).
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
    public void AnOpenWindowIsToldSharingIsNotAnsweringYetAfterFifteenSecondsWithStartAndTheTrayIsNot()
    {
        ProxyStatus s = new();
        List<ProxyView> seen = [];
        s.Changed += seen.Add;
        Assert.Null(s.Observe(null, T, forWindow: true));                              // the first look: checking
        Assert.Null(s.Observe(null, T.AddSeconds(14), forWindow: true));
        ProxyView v = s.Observe(null, T + ProxyStatus.WindowPatience, forWindow: true)!;
        Assert.Equal("Sharing is not answering yet", v.Summary.Headline);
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
    public void TheNotAnsweringYetLineIsTrueAndWithinTheWordsOfALine()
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
    public void ThereIsNoGraceWhenStartWasJustPressedOrNothingIsSetUp()
    {
        ProxyStatus pressed = new();
        pressed.NoteStartAccepted(T);
        Assert.Equal("Starting up", pressed.Observe(null, T.AddSeconds(1))!.Summary.Headline);   // it already knows what it is waiting for
        ProxyStatus notSetUp = new();
        notSetUp.NoteNotInstalled();
        Assert.Equal("Not set up yet", notSetUp.Observe(null, T)!.Summary.Headline);
    }

    [Fact]
    public void ALateAnswerAfterThreeMinutesOfSilenceIsShownAndOnceThereWasAnAnswerThereIsNoGraceAgain()
    {
        ProxyStatus s = new();
        Assert.Null(s.Observe(null, T));
        Assert.Equal("Helping 1 person", s.Observe(Running(), T.AddSeconds(100))!.Summary.Headline);
        Assert.Null(s.Observe(null, T.AddSeconds(105)));                                       // the one tolerated miss
        Assert.Equal("Not running", s.Observe(null, T.AddSeconds(110))!.Summary.Headline);   // and the grace is not given back: it ran, and it stopped
    }

    [Fact]
    public void AFirstGoodAnswerIsShownAtOnceAndTheFirstMissIsNotGivenBackLater()
    {
        ProxyStatus s = new();
        Assert.NotNull(s.Observe(Running(), T));
        Assert.Null(s.Observe(null, T.AddSeconds(5)));                                       // the usual one tolerated miss after a good reading
        Assert.Equal("Not running", s.Observe(null, T.AddSeconds(10))!.Summary.Headline);
        Assert.Equal("Not running", s.Observe(null, T.AddSeconds(15))!.Summary.Headline);   // and it does not go back to checking
    }

    [Fact]
    public void BeforeTheFirstReadingItIsCheckingWithNothingToPressAndTheFirstAnswerOrTheEndOfTheGraceReplacesIt()
    {
        ProxyStatus s = new();
        List<ProxyView> seen = [];
        s.Changed += seen.Add;
        ProxyView looking = s.ShowLooking(T);
        Assert.Same(looking, s.Current);
        Assert.Equal(SnowflakeSummary.Looking, looking.Summary);
        Assert.Equal("Checking…", looking.Summary.Headline);   // not "not running": nobody has asked yet (#228)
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
    public void OneMissedPollAfterAGoodOneChangesNothingAndTheSecondDoes()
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
    public void AProxyThatIsNotSetUpOffersToSetItUpUntilItAnswers()
    {
        ProxyStatus s = new();
        s.NoteNotInstalled();
        ProxyView v = s.Show(null, T);
        Assert.Equal("Not set up yet", v.Summary.Headline);
        Assert.Equal(ControlAction.SetUp, v.Action);   // the one thing that fixes it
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
}
