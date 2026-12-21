// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjSettings = PuddleJumper.App.SettingsWindow;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What the main window says about sharing between a press and its answer: "Starting up" from the Start press, the real reason a run of the helper did not
/// finish kept after the progress window is closed, the tray's Start sharing (when sharing is off) reaching the helper, and a newer sharing program said on the main
/// window with its button, and in Settings away from the Remove buttons.
/// </summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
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

    [Fact]
    public void TestWindowsNeverReadTheRealSharingProgram() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjWindow main = new();
        PjSettings settings = new(new SnowflakeSettings(7, 1234, 0, 1, false, true), 0);
        Looks.ShowOutOfSight(main);
        Assert.True(Sta.Until(() => main.CheckSharingAsync().IsCompleted));
        Assert.Equal(SharingProgramState.UpToDate, main.ReadSharingProgram(CancellationToken.None).GetAwaiter().GetResult());
        Assert.Equal(SharingProgramState.UpToDate, settings.ReadSharingProgram(CancellationToken.None).GetAwaiter().GetResult());
        Assert.Equal(0, SharingProgramReader.RealReads);   // the real reader is what the app uses, and no test reaches it
        main.Close();
    });
    /// <summary>
    /// Issue 12: "the window's height changes between states (a state without a second line is shorter)". The window has a fixed height (no SizeToContent), the headline and line sit in the
    /// part that scrolls and the footer is fixed to the bottom, so no state moves the window or its footer: a state with less to say leaves room, it does not shrink the window. Checked on the
    /// real window, for every state the sharing program can be in.
    /// </summary>
    [Fact]
    public void LearnMoreIsCentredUnderTheCentredHero() => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 13 #8, #119: a left-aligned Learn more under a centred headline read as belonging to nothing
        Sta.UseDispatcherContext();
        PjWindow w = new();
        Looks.ShowOutOfSight(w);
        w.Apply(Reading(ProxyState.Error), Taken);   // a state with something to explain
        Looks.Settle(w);
        Assert.Equal(Visibility.Visible, w.ALearn.Visibility);
        // the control stretches so its text can open full width without moving it; its header, what a person sees and clicks, is centred
        FrameworkElement header = (FrameworkElement)w.ALearn.Template.FindName("AHeader", w.ALearn);
        double Centre(FrameworkElement e) => e.TranslatePoint(new System.Windows.Point(e.ActualWidth / 2, 0), w).X;
        Assert.InRange(Centre(header) - Centre(w.AHero), -1, 1);
        Assert.True(header.ActualWidth < w.AHero.ActualWidth, "Learn more's header is as wide as its words, not stretched across the window");
        w.Close();
    });

    [Fact]
    public void WindowHeightAndFooterHoldInEveryState() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjWindow w = new();
        Looks.ShowOutOfSight(w);
        w.Apply(Reading(ProxyState.Running), Taken);
        Looks.Settle(w);
        double height = w.ActualHeight;
        double footerTop = w.AUpdated.TranslatePoint(new System.Windows.Point(0, 0), w).Y;
        foreach (ProxyState state in Enum.GetValues<ProxyState>())
        {
            w.Apply(Reading(state), Taken);
            Looks.Settle(w);
            Assert.True(height == w.ActualHeight, $"{state}: the window is {w.ActualHeight} high, not {height}");
            Assert.True(footerTop == w.AUpdated.TranslatePoint(new System.Windows.Point(0, 0), w).Y, $"{state}: the footer moved");
        }
        w.Apply(null, Taken);   // and when nothing could be read
        Looks.Settle(w);
        Assert.Equal(height, w.ActualHeight);
        Assert.Equal(footerTop, w.AUpdated.TranslatePoint(new System.Windows.Point(0, 0), w).Y);
        w.Close();
    });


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

    // ---- "Starting up" from the press, not two seconds after it ----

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
    public void AnErrorsFooterButtonSavesATroubleshootingRecord() => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 12: a problem has a button that fixes it or says what to do; the error retries by itself, so the button is the record its Learn more names
        int saves = 0;
        var w = new PjWindow { SaveRecord = () => saves++ };
        w.Apply(Reading(ProxyState.Error), Taken);
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        Assert.Equal("Save a log file", w.AAction.Content);
        Assert.Equal("Save a log file", System.Windows.Automation.AutomationProperties.GetName(w.AAction));
        Assert.Contains("press Save a log file", SnowflakeSummary.Of(Reading(ProxyState.Error)).More, StringComparison.Ordinal);
        Click(w.AAction);
        Assert.Equal(1, saves);
        w.Close();
    });

    [Fact]
    public void NeedsAnUpdateButtonOpensTheDownloadPage() => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 12: "Needs an update" is a problem, so it has the button that fixes it: the page the newer version is downloaded from, as the refused-permission fix opens
        int opened = 0;
        var w = new PjWindow { OpenDownloadPage = () => opened++ };
        w.Apply(Reading(ProxyState.Unknown), Taken);
        Assert.Equal("Needs an update", w.AHero.Headline);
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        Assert.Equal("Open the download page", w.AAction.Content);
        Assert.Equal(RefusalFixes.InstallAgain.ButtonText, w.AAction.Content);
        Assert.Equal("Open the download page", System.Windows.Automation.AutomationProperties.GetName(w.AAction));
        Assert.Equal(PjWindow.DownloadPageHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
        Click(w.AAction);
        Assert.Equal(1, opened);
        w.Close();
    });

    [Fact]
    public void ANoteIsTimedByTheWindowsOwnClock() => Sta.Run(() =>
    {
        // every time the window keeps (a note's end, a start Windows took, when it last looked at the counts) comes from Clock, never the PC's clock
        (PjWindow w, Action<TimeSpan> pass) = Stopped((_, _) => Task.FromResult(ControlResult.Done));
        pass(TimeSpan.FromDays(400));   // far from the PC's own time, so a mix of the two shows
        DateTimeOffset now = w.Clock();
        w.Note("A note.");
        Assert.Equal(now + TimeSpan.FromSeconds(10), w.NoteUntil);
        w.Close();
    });

    [Fact]
    public void StartSaysStartingUpWhileWindowsIsTakingIt() => Sta.Run(() =>
    {
        TaskCompletionSource<ControlResult> held = new();   // Windows has not answered yet
        (PjWindow w, Action<TimeSpan> pass) = Stopped((_, _) => held.Task);
        Poll(w);
        Assert.Equal("Not running", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        Click(w.AAction);
        Assert.Equal("Starting up", w.AHero.Headline);              // at once: not "Not running" while Windows is starting the service
        Assert.Equal(Visibility.Hidden, w.AAction.Visibility);   // and nothing to press twice
        pass(TimeSpan.FromSeconds(5));
        Poll(w);                                                    // a poll meanwhile, and Windows asked again: still "stopped", as it read before it took the press
        Assert.Equal("Starting up", w.AHero.Headline);
        held.SetResult(ControlResult.Done);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Starting up", w.AHero.Headline);
        pass(TimeSpan.FromSeconds(31));
        Poll(w);                                                    // the grace, counted on the same clock as the press, is over and Windows still says stopped
        Assert.Equal("Did not stay on", w.AHero.Headline);
        w.Close();
    });

    [Fact]
    public void ARefusedWindowStartKeepsTheTraysStartingUp() => Sta.Run(() =>
    {
        TaskCompletionSource<ControlResult> held = new();
        ProxyStatus status = new();
        Sta.UseDispatcherContext();
        // A long settle: what is shown straight after the refusal, before the poll that follows it, is what is checked.
        var w = new PjWindow(status) { RunAction = (_, _) => held.Task, Settle = TimeSpan.FromHours(1), Probe = _ => Task.FromResult(ControlResult.NotRunning), Read = _ => Task.FromResult<SnowflakeReading?>(null) };
        w.ApplyView(status.Show(null, Taken));
        Assert.Equal("Start sharing", w.AAction.Content);
        _ = status.NoteStartPressed(Taken);                           // the tray's Start: Windows has not answered it (the window does not follow the tray, so its Start is still there)
        Click(w.AAction);
        held.SetResult(ControlResult.Refused);                       // the window's own press is turned away
        Assert.True(Sta.Until(() => w.AHero.Line == SnowflakeServiceControl.Sentence(ControlResult.Refused, ControlAction.Start)));
        Assert.Equal("Starting up", w.AHero.Headline);               // the tray's press still waits: not "Not running" with a Start to press again
        Assert.Equal(Visibility.Hidden, w.AAction.Visibility);
        Assert.Equal("Starting up", status.Current!.Summary.Headline);
        w.Close();
    });

    [Theory]
    [InlineData(ControlResult.Failed)]
    [InlineData(ControlResult.NotAllowed)]
    [InlineData(ControlResult.Refused)]
    public void AStartNotTakenRestoresTheViewAndSaysWhy(ControlResult result) => Sta.Run(() =>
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
        Assert.Equal(SnowflakeServiceControl.Sentence(result, ControlAction.Start), w.AHero.Line);   // and what the press came to stays on the line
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

    // ---- the reason a run of the helper did not finish is kept in the main window ----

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
        data.Add(ElevatedLauncher.AdministratorProtection, true);   // #5
        data.Add(ElevatedLauncher.UnsupportedAccount, true);        // refused before Windows asks
        data.Add(ElevatedLauncher.RefusedAfterApproval, true);      // the helper ended before it was asked anything
        data.Add(ElevatedLauncher.DidNotStart, true);
        data.Add(ElevatedLauncher.NoAnswer, true);
        data.Add(ElevatedLauncher.NotTheHelper, true);
        data.Add(ElevatedLauncher.LostTouch, false);
        data.Add(ElevatedFlow.DidNotFinish, false);
        return data;
    }

    [Theory]
    [MemberData(nameof(RealReasons))]
    public void EverySetUpFailureGetsAShortLineAndLearnMore(string reason, bool undone) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { Read = _ => Task.FromResult<SnowflakeReading?>(null), Probe = _ => Task.FromResult(ControlResult.NotInstalled), Settle = TimeSpan.Zero, CheckTor = () => null, ConfirmSetUp = () => true, RunSetUp = _ => Task.FromResult(Failed(reason, undone)) };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Not sharing yet", w.AHero.Headline);
        Assert.InRange(Words(w.AHero.Line), 1, 8);                                     // a line
        ElevatedProgressModel progress = new();
        progress.End(Failed(reason, undone).Result);   // what the progress window said of the same run
        string consequence = undone ? ElevatedProgressModel.NothingChangedLine : ElevatedProgressModel.PartDoneLine;
        Assert.Equal(Words(progress.OnShow) <= 8 ? progress.OnShow : consequence, w.AHero.Line);   // the same line, or what is true of the PC when the line holds fewer words than that
        Assert.Equal(Visibility.Visible, w.ALearn.Visibility);
        if (w.AHero.Line == reason) { Assert.DoesNotContain(reason, w.ADetails.Text, StringComparison.Ordinal); }   // a reason short enough to be the line is not said twice
        else { Assert.StartsWith(reason, w.ADetails.Text, StringComparison.Ordinal); }   // the whole reason, first, where the person can read it again
        Assert.Contains(SnowflakeSummary.NotSetUp.More, w.ADetails.Text, StringComparison.Ordinal);   // and what Learn more says of the state is still there
        w.Close();
    });

    [Fact]
    public void TheReasonStaysAMinuteAfterProgressCloses() => Sta.Run(() =>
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
        Assert.Equal(ElevatedProgressModel.NothingChangedLine, w.AHero.Line);
        w.Apply(Reading(ProxyState.Off), DateTimeOffset.Now.AddMinutes(5));            // read for five minutes on the progress window
        Assert.Equal(ElevatedProgressModel.NothingChangedLine, w.AHero.Line);                 // and still here
        Assert.StartsWith(reason, w.ADetails.Text, StringComparison.Ordinal);
        closed.SetResult();
        Assert.True(Sta.Until(() => w.NoteUntil != DateTimeOffset.MaxValue));            // the window hears of it on its own thread, and the minute starts
        w.Apply(Reading(ProxyState.Off), DateTimeOffset.Now.AddSeconds(40));
        Assert.Equal(ElevatedProgressModel.NothingChangedLine, w.AHero.Line);                 // a minute from the close, so it can be read again
        Assert.StartsWith(reason, w.ADetails.Text, StringComparison.Ordinal);
        w.Apply(Reading(ProxyState.Off), DateTimeOffset.Now.AddMinutes(2));
        Assert.Equal(SnowflakeSummary.Of(Reading(ProxyState.Off)).Line, w.AHero.Line);   // then the state's own line
        Assert.DoesNotContain(reason, w.ADetails.Text, StringComparison.Ordinal);        // and Learn more is the state's own again
        w.Close();
    });

    /// <summary>
    /// Issue 18: the whole reason a run did not finish is on the progress window and, once that is closed, behind Learn more for a minute. After that the way back to it is the log file in About,
    /// not a Details button: what a person does after a failure is press the same button again (which gives the reason again), or give someone the record, and the reasons that need that say so by the
    /// button's name. This holds the pieces together on the real window: the reason names the button, the minute ends, About is still on the window and the button it names is in About.
    /// </summary>
    [Fact]
    public void AfterTheMinuteTheReasonGoesAndAboutHasTheRecord() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        string reason = Sgc.Core.ElevatedRunner.NotAllPutBack;
        Assert.Contains(PuddleJumper.App.SupportReportFile.ButtonLabel + " from About", reason, StringComparison.OrdinalIgnoreCase);
        TaskCompletionSource closed = new();
        var w = new PjWindow
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Read = _ => Task.FromResult<SnowflakeReading?>(Reading(ProxyState.Off)),
            Settle = TimeSpan.Zero,
            RunSwitchOn = _ => Task.FromResult(Failed(reason, undone: false)),
            ProgressClosed = () => closed.Task,
        };
        w.Apply(Reading(ProxyState.Off), Taken);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        closed.SetResult();
        Assert.True(Sta.Until(() => w.NoteUntil != DateTimeOffset.MaxValue));
        w.Apply(Reading(ProxyState.Off), DateTimeOffset.Now.AddSeconds(40));
        Assert.StartsWith(reason, w.ADetails.Text, StringComparison.Ordinal);               // a minute from the close: the whole reason, with the way to the record in it
        w.Apply(Reading(ProxyState.Off), DateTimeOffset.Now.AddMinutes(2));
        Assert.DoesNotContain(reason, w.ADetails.Text, StringComparison.Ordinal);           // then it is gone from the window, as before
        Assert.Equal(Visibility.Visible, w.AAbout.Visibility);                               // and About, where the record is saved, is one press away
        Assert.True(w.AAbout.IsEnabled);
        Assert.Equal("About", w.AAbout.Content);
        string about = System.IO.File.ReadAllText(Repo.File("src/PuddleJumper.App/AboutWindow.xaml"));
        Assert.Contains("Content=\"" + PuddleJumper.App.SupportReportFile.ButtonLabel + "\"", about, StringComparison.Ordinal);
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

    // ---- the tray's Start sharing (when sharing is off) reaches the helper's switch-on, through the real forwarding ----

    [Fact]
    public void TraySwitchOnReachesTheHelperThroughTheHost() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        int runs = 0;
        var w = new PjWindow { Read = _ => Task.FromResult<SnowflakeReading?>(Reading(ProxyState.Off)), Probe = _ => Task.FromResult(ControlResult.Done), Settle = TimeSpan.Zero, RunSwitchOn = _ => { runs++; return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, false), false)); } };
        w.Apply(Reading(ProxyState.Off), Taken);
        new MainWindowHost(w).SwitchOn();                                                 // what the shell calls for the tray's entry
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        Assert.Equal(1, runs);
        w.Close();
    });

    [Fact]
    public void TrayHelpIsDistinctAndSwitchOnSaysWindowsAsks()
    {
        TrayCommand[] all = Enum.GetValues<TrayCommand>();
        Assert.Equal(all.Length, all.Select(ShellTrayIcon.HelpFor).Distinct().Count());   // none falls through to another's (Close's) words
        Assert.Equal("Starts sharing again. Windows asks for your permission first.", ShellTrayIcon.HelpFor(TrayCommand.SwitchOn));
    }

    // ---- a newer sharing program waits ----

    private static PjWindow Updating(Func<SharingProgramState> state, Func<CancellationToken, Task<ElevatedOutcome>>? run = null, Func<bool>? confirm = null)
    {
        Sta.UseDispatcherContext();
        return new PjWindow
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
            Read = _ => Task.FromResult<SnowflakeReading?>(Reading()),
            ReadSharingProgram = _ => Task.FromResult(state()),
            ConfirmUpdate = confirm ?? (() => true),
            RunUpdate = run ?? (_ => Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, false), false))),
        };
    }

    [Fact]
    public void OnlyAnUpdateThatIsReadyCanBePutAwayWithLater() => Sta.Run(() =>
    {
        // a repair or a replacement is what lets sharing run, so it keeps its card; an update that is ready may wait
        foreach (SharingProgramState state in new[] { SharingProgramState.NeedsRepair, SharingProgramState.Different })
        {
            PjWindow other = Updating(() => state);
            other.Apply(Reading(), Taken);
            Wait(other.CheckSharingAsync());
            Assert.Equal(Visibility.Visible, other.AUpdate.Visibility);
            Assert.Equal(Visibility.Collapsed, other.AUpdateLater.Visibility);
            other.Close();
        }
        PjWindow w = Updating(() => SharingProgramState.UpdateReady);
        w.Apply(Reading(), Taken);
        Wait(w.CheckSharingAsync());
        Assert.Equal(Visibility.Visible, w.AUpdateLater.Visibility);
        Assert.Equal("Later", w.AUpdateLater.Content);
        Assert.Equal("Puts this note away for now.", System.Windows.Automation.AutomationProperties.GetHelpText(w.AUpdateLater));
        w.AUpdateLater.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(Visibility.Collapsed, w.AUpdate.Visibility);
        Assert.True(w.News.SharingUpdatePutAway);   // kept with the news, so a window opened later leaves it away too
        Wait(w.CheckSharingAsync());   // a look that finds the same update does not bring the card back
        Assert.Equal(Visibility.Collapsed, w.AUpdate.Visibility);
        w.Close();
    });

    [Theory]
    [InlineData(SharingProgramState.UpdateReady, PjWindow.SharingUpdateLine)]
    [InlineData(SharingProgramState.NeedsRepair, PjWindow.SharingRepairLine)]
    [InlineData(SharingProgramState.Different, PjWindow.SharingDifferentLine)]
    [InlineData(SharingProgramState.UpToDate, null)]
    [InlineData(SharingProgramState.NotSetUp, null)]
    [InlineData(SharingProgramState.Unknown, null)]
    public void TheUpdateCardShowsOnlyWhileAnUpdateWaits(SharingProgramState state, string? line) => Sta.Run(() =>
    {
        PjWindow w = Updating(() => state);
        w.Apply(Reading(), Taken);
        Wait(w.CheckSharingAsync());
        Assert.Equal(line is null ? Visibility.Collapsed : Visibility.Visible, w.AUpdate.Visibility);
        if (line is not null)
        {
            Assert.Equal(line, w.AUpdateText.Text);
            Assert.InRange(Words(line), 1, 8);
            Assert.Equal(state == SharingProgramState.Different ? "Replace Snowflake…" : "Update Snowflake…", w.AUpdateNow.Content);   // a different version may be newer: putting the app's back is not an update
            Assert.Equal(PjWindow.SharingHelp(state), System.Windows.Automation.AutomationProperties.GetHelpText(w.AUpdateNow));
            Assert.Contains("Windows asks for your permission", System.Windows.Automation.AutomationProperties.GetHelpText(w.AUpdateNow), StringComparison.Ordinal);
            Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(w.AUpdateText));
        }
        w.Close();
    });

    [Theory]
    [InlineData(SharingProgramState.UpdateReady, "An administrator has to update Snowflake (the program that does the sharing).")]
    [InlineData(SharingProgramState.NeedsRepair, "An administrator has to repair Snowflake (the program that does the sharing).")]
    [InlineData(SharingProgramState.Different, "An administrator has to replace Snowflake (the program that does the sharing).")]
    public void AStandardAccountIsToldWhoCanUpdateWithNoButton(SharingProgramState state, string line) => Sta.Run(() =>
    {
        // the helper would only refuse it
        Sta.UseDispatcherContext();
        int runs = 0;
        PjWindow w = new(new ProxyStatus { AccountCanApprove = false })
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
            Read = _ => Task.FromResult<SnowflakeReading?>(Reading()),
            ReadSharingProgram = _ => Task.FromResult(state),
            ConfirmUpdate = () => true,
            RunUpdate = _ => { runs++; return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, false), false)); },
        };
        w.Apply(Reading(), Taken);
        Wait(w.CheckSharingAsync());
        Assert.Equal(Visibility.Visible, w.AUpdate.Visibility);
        Assert.Equal(line, w.AUpdateText.Text);
        Assert.InRange(Words(line), 1, 12);   // six more, to say what Snowflake is
        Assert.Equal(Visibility.Collapsed, w.AUpdateNow.Visibility);
        Wait(w.UpdateSharingAsync());
        Assert.Equal(0, runs);
        w.Close();
    });

    [Fact]
    public void ReplacingSnowflakeSaysPutBackNotUpToDate() => Sta.Run(() =>
    {
        // the version that comes with the app may be older than the different one it replaced
        SharingProgramState state = SharingProgramState.Different;
        int runs = 0;
        PjWindow w = Updating(() => state, _ => { runs++; state = SharingProgramState.UpToDate; return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, false), false)); });
        w.Apply(Reading(), Taken);
        Wait(w.CheckSharingAsync());
        Assert.Equal("Replace Snowflake…", w.AUpdateNow.Content);
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        Assert.Equal(Visibility.Collapsed, w.AUpdate.Visibility);
        Assert.Equal(PjWindow.SharingPutBack, w.AHero.Line);
        Assert.Contains(PjWindow.SharingPutBack, PjWindow.AllNotes);
        Assert.Same(ConfirmWords.ReplaceSharing, ConfirmWords.ForSharing(SharingProgramState.Different));
        Assert.Same(ConfirmWords.UpdateSharing, ConfirmWords.ForSharing(SharingProgramState.UpdateReady));
        Assert.Same(ConfirmWords.FinishUpdate, ConfirmWords.ForSharing(SharingProgramState.NeedsRepair));
        foreach (ConfirmCopy copy in new[] { ConfirmWords.UpdateSharing, ConfirmWords.FinishUpdate, ConfirmWords.ReplaceSharing, ConfirmWords.PutBackSharing })
        {
            Assert.Contains(ConfirmWords.OnlyThisAccount, copy.More, StringComparison.Ordinal);   // other accounts lose sight of it afterwards
        }
        w.Close();
    });

    [Fact]
    public void AMissingProgramOffersPutBackOnce() => Sta.Run(() =>
    {
        // an antivirus took the program; Windows says the service is stopped, and a look at the folder finds it gone
        SharingProgramState state = SharingProgramState.Missing;
        int runs = 0, asked = 0;
        (PjWindow w, _) = Stopped((_, _) => Task.FromResult(ControlResult.Done));
        w.ReadSharingProgram = _ => Task.FromResult(state);
        w.ConfirmUpdate = () => { asked++; return true; };
        w.RunUpdate = _ => { runs++; state = SharingProgramState.UpToDate; return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, false), false)); };
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.ProgramMissing.Headline));
        Assert.Equal("Put back Snowflake…", w.AAction.Content);
        Assert.Equal(PjWindow.PutBackHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
        Assert.Equal(Visibility.Collapsed, w.AUpdate.Visibility);   // said once, in the hero, not again in the strip
        Assert.Same(ConfirmWords.PutBackSharing, ConfirmWords.ForSharing(SharingProgramState.Missing));
        Click(w.AAction);
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        Assert.Equal(1, asked);
        Assert.NotEqual(SnowflakeSummary.ProgramMissing.Headline, w.AHero.Headline);   // looked at again: it is back
        Assert.Equal(PjWindow.SharingBack, w.AHero.Line);
        Assert.Contains(PjWindow.SharingBack, PjWindow.AllNotes);
        w.Close();
    });

    [Fact]
    public void PutBackLooksAgainSoAProgramAlreadyBackIsNotPutBack() => Sta.Run(() =>
    {
        SharingProgramState state = SharingProgramState.Missing;
        int asked = 0;
        (PjWindow w, _) = Stopped((_, _) => Task.FromResult(ControlResult.Done));
        w.ReadSharingProgram = _ => Task.FromResult(state);
        w.ConfirmUpdate = () => { asked++; return true; };
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.ProgramMissing.Headline));
        state = SharingProgramState.UpToDate;   // put back from the antivirus while the window stayed open
        Click(w.AAction);
        Assert.True(Sta.Until(() => w.AHero.Headline != SnowflakeSummary.ProgramMissing.Headline));
        Assert.Equal(0, asked);
        w.Close();
    });

    [Fact]
    public void AnOpenWindowSeesTheFolderGoAfterTheStop() => Sta.Run(() =>
    {
        // Sharing stopped first and its folder went a moment later: the look at the stop found the program, and the next poll sees it gone.
        SharingProgramState state = SharingProgramState.UpToDate;
        SharingProgramPresence presence = SharingProgramPresence.Program;
        int looks = 0;
        (PjWindow w, Action<TimeSpan> pass) = Stopped((_, _) => Task.FromResult(ControlResult.Done));
        w.ReadSharingProgram = _ => { looks++; return Task.FromResult(state); };
        w.ProgramPresence = () => presence;
        Poll(w);
        Assert.True(Sta.Until(() => looks == 1 && !w.IsActing));
        Assert.NotEqual(SnowflakeSummary.LeftBehind.Headline, w.AHero.Headline);
        pass(TimeSpan.FromSeconds(31));   // the next time Windows is asked
        Poll(w);
        Assert.Equal(1, looks);   // nothing came or went: the program is not read again
        state = SharingProgramState.NotSetUp;
        presence = SharingProgramPresence.NoFolder;
        pass(TimeSpan.FromSeconds(31));   // the next time Windows is asked
        Poll(w);   // one refresh
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.LeftBehind.Headline));
        Assert.Equal(2, looks);
        Assert.Equal(PjWindow.AsksFirst(PjWindow.RemoveLeftoverLabel), w.AAction.Content);
        pass(TimeSpan.FromSeconds(31));   // the next time Windows is asked
        Poll(w);
        Assert.Equal(2, looks);
        w.Close();
    });

    [Fact]
    public void AnOpenWindowSeesTheProgramGoAfterTheStop() => Sta.Run(() =>
    {
        SharingProgramState state = SharingProgramState.UpToDate;
        SharingProgramPresence presence = SharingProgramPresence.Program;
        (PjWindow w, Action<TimeSpan> pass) = Stopped((_, _) => Task.FromResult(ControlResult.Done));
        w.ReadSharingProgram = _ => Task.FromResult(state);
        w.ProgramPresence = () => presence;
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline != SnowflakeSummary.ProgramMissing.Headline));
        state = SharingProgramState.Missing;   // removed by an antivirus, say, after the stop
        presence = SharingProgramPresence.NoProgram;
        pass(TimeSpan.FromSeconds(31));   // the next time Windows is asked
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.ProgramMissing.Headline));
        w.Close();
    });

    // ---- part of sharing left behind: Windows has the service, and sharing's folder is gone ----

    private static readonly ElevatedOutcome RemovedOutcome = new(new ElevatedResult(true, null, false), false);

    /// <summary>A window whose service is there and stopped until <paramref name="removed"/> says it was removed, and whose look at sharing's folder finds none.</summary>
    private static PjWindow LeftBehind(Func<bool> removed, ProxyStatus? status = null)
    {
        Sta.UseDispatcherContext();
        return new PjWindow(status ?? new ProxyStatus())
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(removed() ? ControlResult.NotInstalled : ControlResult.NotRunning),
            Clock = () => Taken,
            Settle = TimeSpan.Zero,
            ReadSharingProgram = _ => Task.FromResult(SharingProgramState.NotSetUp),
            RunAction = (_, _) => Task.FromResult(ControlResult.Done),
        };
    }

    [Fact]
    public void LeftoverIsRemovedThenSetUpIsOffered() => Sta.Run(() =>
    {
        bool removed = false;
        int runs = 0, asked = 0;
        PjWindow w = LeftBehind(() => removed);
        ConfirmCopy? question = null;
        SnowflakeRemoveMode? asked4 = null;
        w.ConfirmRemoval = copy => { asked++; question = copy; return true; };
        w.RunRemoval = (mode, _) => { runs++; asked4 = mode; removed = true; return Task.FromResult(RemovedOutcome); };
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.LeftBehind.Headline));
        Assert.Equal(SnowflakeSummary.LeftBehind.Line, w.AHero.Line);
        Assert.Equal(PjWindow.AsksFirst(PjWindow.RemoveLeftoverLabel), w.AAction.Content);
        Assert.Same(w.FindResource("Brand.Style.Button.QuietDanger"), w.AAction.Style);   // a removal is never the filled main button
        Assert.Equal(PjWindow.RemoveLeftoverLabel, System.Windows.Automation.AutomationProperties.GetName(w.AAction));
        Assert.Equal(PjWindow.RemoveLeftoverHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
        Assert.Equal(Visibility.Collapsed, w.AUpdate.Visibility);
        Assert.Equal(Visibility.Visible, w.ASettings.Visibility);   // Settings opens too, with its own Remove
        Click(w.AAction);
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        Assert.Equal(1, asked);
        Assert.Equal(ConfirmWords.RemoveLeftover, question);
        Assert.Equal(SnowflakeRemoveMode.PersonRemovingTheirOwn, asked4);   // what is left of this account's own setup
        Assert.Equal(SnowflakeSummary.NotSetUp.Headline, w.AHero.Headline);   // the first-time state, with its own button
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.AAction.Style);   // and that one is the main button again
        w.Close();
    });

    [Fact]
    public void LeftoverStaysAfterNoDeclineOrFailure() => Sta.Run(() =>
    {
        foreach ((bool yes, ElevatedOutcome outcome, string line) in new[]
        {
            (false, RemovedOutcome, PjWindow.NothingChanged),
            (true, new ElevatedOutcome(new ElevatedResult(false, null, true), Declined: true), PjWindow.NothingChanged),
            (true, Failed("Access is denied.", undone: true), "Access is denied."),
        })
        {
            int runs = 0;
            PjWindow w = LeftBehind(() => false);
            w.ConfirmRemoval = _ => yes;
            w.RunRemoval = (_, _) => { runs++; return Task.FromResult(outcome); };
            w.ProgressClosed = () => Task.CompletedTask;
            Poll(w);
            Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.LeftBehind.Headline));
            Click(w.AAction);
            Assert.True(Sta.Until(() => !w.IsActing && w.AHero.Line == line));
            Assert.Equal(yes ? 1 : 0, runs);
            Assert.Equal(SnowflakeSummary.LeftBehind.Headline, w.AHero.Headline);   // still there, with its button
            Assert.Equal(PjWindow.AsksFirst(PjWindow.RemoveLeftoverLabel), w.AAction.Content);
            Assert.True(w.AAction.IsEnabled);
            w.Close();
        }
    });

    [Fact]
    public void StandardAccountIsToldAnAdministratorRemovesIt() => Sta.Run(() =>
    {
        int runs = 0;
        PjWindow w = LeftBehind(() => false, new ProxyStatus { AccountCanApprove = false });
        w.ConfirmRemoval = _ => true;
        w.RunRemoval = (_, _) => { runs++; return Task.FromResult(RemovedOutcome); };
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.LeftBehind.Headline));
        Assert.Equal("An administrator has to remove it.", w.AHero.Line);
        Assert.Equal(Visibility.Hidden, w.AAction.Visibility);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(0, runs);
        w.Close();
    });

    // ---- sharing set up under another Windows account: an administrator may remove it ----

    /// <summary>A window whose service another account set up, until <paramref name="removed"/> says it was removed.</summary>
    private static PjWindow ByAnother(Func<bool> removed, ProxyStatus? status = null)
    {
        PjWindow w = LeftBehind(removed, status);
        w.Probe = _ => Task.FromResult(removed() ? ControlResult.NotInstalled : ControlResult.SetUpByAnother);
        return w;
    }

    [Fact]
    public void AnotherAccountsSharingIsRemovedThenSetUpIsOffered() => Sta.Run(() =>
    {
        bool removed = false;
        int runs = 0;
        ConfirmCopy? question = null;
        SnowflakeRemoveMode? asked4 = null;
        PjWindow w = ByAnother(() => removed);
        w.ConfirmRemoval = copy => { question = copy; return true; };
        w.RunRemoval = (mode, _) => { runs++; asked4 = mode; removed = true; return Task.FromResult(RemovedOutcome); };
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.SetUpByAnother.Headline));
        Assert.Equal(PjWindow.AsksFirst(PjWindow.RemoveSharingLabel), w.AAction.Content);
        Assert.Same(w.FindResource("Brand.Style.Button.QuietDanger"), w.AAction.Style);   // a removal is never the filled main button
        Assert.Equal(PjWindow.RemoveSharingLabel, System.Windows.Automation.AutomationProperties.GetName(w.AAction));
        Assert.Equal(PjWindow.RemoveSharingHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
        Assert.Equal(Visibility.Collapsed, w.ASettings.Visibility);   // its settings are closed to this account
        Click(w.AAction);
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        Assert.Equal(ConfirmWords.RemoveOthersSharing, question);   // says it goes for every account
        Assert.Equal(SnowflakeRemoveMode.AdministratorRemovingForEveryone, asked4);   // and asks the helper for exactly that
        Assert.Equal(SnowflakeSummary.NotSetUp.Headline, w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.AAction.Style);
        w.Close();
    });

    [Fact]
    public void AnotherAccountsSharingStaysAfterNo() => Sta.Run(() =>
    {
        int runs = 0;
        PjWindow w = ByAnother(() => false);
        w.ConfirmRemoval = _ => false;
        w.RunRemoval = (_, _) => { runs++; return Task.FromResult(RemovedOutcome); };
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.SetUpByAnother.Headline));
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing && w.AHero.Line == PjWindow.NothingChanged));
        Assert.Equal(0, runs);
        Assert.Equal(PjWindow.AsksFirst(PjWindow.RemoveSharingLabel), w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void AnotherAccountsSharingStaysAfterDeclineOrFailure() => Sta.Run(() =>
    {
        foreach ((ElevatedOutcome outcome, string line) in new[]
        {
            (new ElevatedOutcome(new ElevatedResult(false, null, true), Declined: true), PjWindow.NothingChanged),
            (Failed("Access is denied.", undone: true), "Access is denied."),
        })
        {
            int runs = 0;
            PjWindow w = ByAnother(() => false);
            w.ConfirmRemoval = _ => true;
            w.RunRemoval = (_, _) => { runs++; return Task.FromResult(outcome); };
            w.ProgressClosed = () => Task.CompletedTask;
            Poll(w);
            Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.SetUpByAnother.Headline));
            Click(w.AAction);
            Assert.True(Sta.Until(() => !w.IsActing && w.AHero.Line == line));
            Assert.Equal(1, runs);
            Assert.Equal(SnowflakeSummary.SetUpByAnother.Headline, w.AHero.Headline);   // still there, with its button
            Assert.Equal(PjWindow.AsksFirst(PjWindow.RemoveSharingLabel), w.AAction.Content);
            Assert.True(w.AAction.IsEnabled);
            w.Close();
        }
    });

    [Fact]
    public void StandardAccountIsToldAnAdministratorCanRemoveOthersSharing() => Sta.Run(() =>
    {
        int runs = 0;
        PjWindow w = ByAnother(() => false, new ProxyStatus { AccountCanApprove = false });
        w.ConfirmRemoval = _ => true;
        w.RunRemoval = (_, _) => { runs++; return Task.FromResult(RemovedOutcome); };
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.SetUpByAnother.Headline));
        Assert.Equal(Visibility.Hidden, w.AAction.Visibility);
        Assert.Equal(Visibility.Collapsed, w.ASettings.Visibility);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(0, runs);
        w.Close();
    });

    [Fact]
    public void SettingsOpensWhenLeftBehindAndRemovalResets() => Sta.Run(() =>
    {
        bool removed = false;
        SnowflakeSettings? shown = null;
        PjWindow w = LeftBehind(() => removed);
        w.ReadSettings = () => null;   // its folder and its settings are gone with it
        w.ReadSpeedMbit = () => 0;
        w.ShowSettings = (s, _) => { shown = s; removed = true; return true; };
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.LeftBehind.Headline));
        Wait(w.OpenSettingsAsync());
        Assert.Equal(SnowflakeSettings.Default(SnowflakePorts.Lowest), shown);
        Assert.NotEqual(PjWindow.SettingsUnreadable, w.AHero.Line);
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.NotSetUp.Headline));
        w.Close();
    });

    [Fact]
    public void TheSettingsWindowIsMadeForWhatIsLeftBehind() => Sta.Run(() =>
    {
        PjWindow w = LeftBehind(() => false);
        w.NewSettingsWindow = (current, speed) => new PjSettings(current, speed, false, false, true) { ReadSharingProgram = _ => Task.FromResult(SharingProgramState.NotSetUp) };
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.LeftBehind.Headline));
        PjSettings settings = w.MakeSettingsWindow(SnowflakeSettings.Default(SnowflakePorts.Lowest), 0);
        Assert.Equal(PjSettings.LeftBehindText, settings.AStandardNote.Text);
        Assert.Equal(Visibility.Collapsed, settings.ALimitsCard.Visibility);
        settings.Close();
        w.Close();
    });

    [Fact]
    public void AStandardAccountGetsNoMadeUpLimitsWhenLeftBehind() => Sta.Run(() =>
    {
        PjWindow w = LeftBehind(() => false, new ProxyStatus { AccountCanApprove = false });
        w.NewSettingsWindow = (current, speed) => new PjSettings(current, speed, false, false, true) { ReadSharingProgram = _ => Task.FromResult(SharingProgramState.NotSetUp) };
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline == SnowflakeSummary.LeftBehind.Headline));
        PjSettings settings = w.MakeSettingsWindow(SnowflakeSettings.Default(SnowflakePorts.Lowest), 0);
        Assert.StartsWith(PjSettings.LeftBehindStandardText, settings.AStandardNote.Text, StringComparison.Ordinal);
        Assert.Equal(Visibility.Collapsed, settings.ALimitsCard.Visibility);
        Assert.Equal(Visibility.Collapsed, settings.ARemoveTitle.Visibility);
        settings.Close();
        w.Close();
    });

    [Fact]
    public void UnreadableSettingsAreSaidWhenNothingIsLeft() => Sta.Run(() =>
    {
        bool opened = false;
        (PjWindow w, _) = Stopped((_, _) => Task.FromResult(ControlResult.Done));
        w.ReadSharingProgram = _ => Task.FromResult(SharingProgramState.UpToDate);   // its folder is there: the file is what could not be read
        w.ReadSettings = () => null;
        w.ShowSettings = (_, _) => { opened = true; return false; };
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline != SnowflakeSummary.Looking.Headline));
        Wait(w.OpenSettingsAsync());
        Assert.False(opened);
        Assert.Equal(PjWindow.SettingsUnreadable, w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void AStartWindowsCannotFindTheProgramForSaysSoAndOffersToPutItBackWhenItCan() => Sta.Run(() =>
    {
        foreach (SharingProgramState found in new[] { SharingProgramState.Missing, SharingProgramState.NoCopy, SharingProgramState.Unknown })
        {
            SharingProgramState state = SharingProgramState.UpToDate;
            (PjWindow w, _) = Stopped((_, _) => { state = found; return Task.FromResult(ControlResult.ProgramMissing); });
            w.ReadSharingProgram = _ => Task.FromResult(state);
            Poll(w);
            Assert.Equal("Start sharing", w.AAction.Content);
            Click(w.AAction);
            Assert.True(Sta.Until(() => !w.IsActing));
            if (found == SharingProgramState.Missing)
            {
                Assert.Equal(SnowflakeSummary.ProgramMissing.Headline, w.AHero.Headline);   // the headline says it: the note does not say it again
                Assert.Equal("Put back Snowflake…", w.AAction.Content);
            }
            else if (found == SharingProgramState.NoCopy)
            {
                // the app's own copy is gone too: installing again is offered, never Start
                Assert.Equal(SnowflakeSummary.ProgramAndCopyMissing.Headline, w.AHero.Headline);
                Assert.Equal(SnowflakeSummary.ProgramAndCopyMissing.Line, w.AHero.Line);
                Assert.Equal(RefusalFixes.InstallAgain.ButtonText, w.AAction.Content);
            }
            else
            {
                // it could not be told: no button for putting it back, but what Windows found is said
                Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.ProgramMissing), w.AHero.Line);
                Assert.NotEqual("Put back Snowflake…", w.AAction.Content);
            }
            w.Close();
        }
    });

    [Fact]
    public void ALookThatCannotTellLeavesAMissingProgramSaid() => Sta.Run(() =>
    {
        SharingProgramState state = SharingProgramState.UpToDate;
        (PjWindow w, _) = Stopped((_, _) => { state = SharingProgramState.Missing; return Task.FromResult(ControlResult.ProgramMissing); });
        w.ReadSharingProgram = _ => Task.FromResult(state);
        Poll(w);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(SnowflakeSummary.ProgramMissing.Headline, w.AHero.Headline);
        state = SharingProgramState.Unknown;   // the next look fails: that is no news that it is back
        Wait(w.CheckSharingAsync());
        Poll(w);
        Assert.Equal(SnowflakeSummary.ProgramMissing.Headline, w.AHero.Headline);
        Assert.Equal("Put back Snowflake…", w.AAction.Content);
        w.Close();
    });

    [Fact]
    public void AStartAnAntivirusStoppedOffersWindowsSecurity() => Sta.Run(() =>
    {
        // Windows answered ERROR_VIRUS_INFECTED
        int opened = 0;
        (PjWindow w, _) = Stopped((_, _) => Task.FromResult(ControlResult.ProgramBlocked));
        bool opens = false;
        w.OpenWindowsSecurity = () => { opened++; return opens; };
        Poll(w);
        Assert.Equal("Start sharing", w.AAction.Content);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing && w.AHero.Headline == SnowflakeSummary.ProgramBlocked.Headline));
        Assert.Equal(SnowflakeSummary.ProgramBlocked.Line, w.AHero.Line);   // the headline says it: the note does not say it again
        Assert.Equal(PjWindow.OpenSecurityLabel, w.AAction.Content);
        Assert.Equal(PjWindow.OpenSecurityLabel, System.Windows.Automation.AutomationProperties.GetName(w.AAction));
        Assert.Equal(PjWindow.OpenSecurityHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
        Assert.Equal(SummaryLevel.Problem, w.AHero.Level);
        Click(w.AAction);
        Assert.Equal(1, opened);
        Assert.Equal(SnowflakeSummary.ProgramBlocked.Headline, w.AHero.Headline);   // it did not open: what to do stays on show
        Assert.Equal(PjWindow.OpenSecurityLabel, w.AAction.Content);
        opens = true;
        Click(w.AAction);
        Assert.Equal(2, opened);
        Assert.Equal("Start sharing", w.AAction.Content);   // for once it is allowed
        Assert.NotEqual(SnowflakeSummary.ProgramBlocked.Headline, w.AHero.Headline);
        Assert.Equal("ms-settings:windowsdefender", PjWindow.WindowsSecurityAddress);
        w.Close();
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void AFooterWithNothingInItIsNotDrawn(int which) => Sta.Run(() =>
    {
        // no button and no time: not set up (a standard account), set up by another account (a standard account); the bar would be empty
        SnowflakeSummary summary = which switch { 0 => SnowflakeSummary.NeedsAdministrator, 1 => SnowflakeSummary.SetUpByAnotherStandard, _ => SnowflakeSummary.SetUpByAnother };
        var w = new PjWindow();
        Looks.ShowOutOfSight(w);
        w.ApplyView(new ProxyView(null, summary, which == 2 ? ControlAction.RemoveSharing : ControlAction.None, Taken));
        Looks.Settle(w);
        Assert.Equal(string.Empty, w.AUpdated.Text);
        if (which == 2)
        {
            Assert.Equal(Visibility.Visible, w.AFooter.Visibility);   // an administrator can remove it: the bar has its button
            Assert.True(w.AAction.IsVisible);
        }
        else
        {
            Assert.Equal(Visibility.Collapsed, w.AFooter.Visibility);
            Assert.Equal(0, w.AFooter.ActualHeight);
        }
        w.Apply(Reading(ProxyState.Running), Taken);   // and it comes back when the state has a button
        Looks.Settle(w);
        Assert.Equal(Visibility.Visible, w.AFooter.Visibility);
        Assert.True(w.AFooter.ActualHeight > 0);
        w.Close();
    });

    [Fact]
    public void TheAntivirusStateNamesTheFileAndOffersCheckAgain() => Sta.Run(() =>
    {
        var w = new PjWindow();
        Looks.ShowOutOfSight(w);
        w.ApplyView(new ProxyView(null, SnowflakeSummary.ProgramBlocked, ControlAction.OpenSecurity, Taken));
        Looks.Settle(w);
        Assert.Contains(SnowflakeLayout.ExeName, w.AHero.Line, StringComparison.Ordinal);   // the file to allow is on the page, not only behind Learn more
        Assert.Equal(PjWindow.OpenSecurityLabel, w.AAction.Content);
        Assert.Equal(Visibility.Visible, w.ACheckAgain.Visibility);
        Assert.Equal(PjWindow.CheckAgainLabel, w.ACheckAgain.Content);
        Assert.Equal(PjWindow.CheckAgainHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.ACheckAgain));
        Assert.True(w.ACheckAgain.IsVisible);
        w.ApplyView(new ProxyView(null, SnowflakeSummary.Of(null), ControlAction.Start, Taken));   // any other state has no such button
        Looks.Settle(w);
        Assert.Equal(Visibility.Collapsed, w.ACheckAgain.Visibility);
        w.Close();
    });

    [Fact]
    public void CheckAgainForgetsTheBlockAndOffersStartAgain() => Sta.Run(() =>
    {
        int reads = 0, looks = 0;
        (PjWindow w, _) = Stopped((_, _) => Task.FromResult(ControlResult.ProgramBlocked));
        w.ReadSharingProgram = _ => { looks++; return Task.FromResult(SharingProgramState.UpToDate); };
        w.Read = _ => { reads++; return Task.FromResult<SnowflakeReading?>(null); };
        Poll(w);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing && w.AHero.Headline == SnowflakeSummary.ProgramBlocked.Headline));
        Assert.Equal(Visibility.Visible, w.ACheckAgain.Visibility);
        int readsBefore = reads, looksBefore = looks;
        Click(w.ACheckAgain);
        Assert.True(Sta.Until(() => !w.IsActing && w.AHero.Headline != SnowflakeSummary.ProgramBlocked.Headline));
        Assert.True(looks > looksBefore);   // it looked at the program again
        Assert.True(reads > readsBefore);   // and at what sharing says
        Assert.Equal("Start sharing", w.AAction.Content);   // for the person to try once more
        Assert.Equal(Visibility.Collapsed, w.ACheckAgain.Visibility);
        Assert.True(w.AAction.IsEnabled);
        w.Close();
    });

    [Fact]
    public void CheckAgainSaysSoWhenTheAntivirusTookTheProgramAway() => Sta.Run(() =>
    {
        SharingProgramState state = SharingProgramState.UpToDate;
        (PjWindow w, _) = Stopped((_, _) => Task.FromResult(ControlResult.ProgramBlocked));
        w.ReadSharingProgram = _ => Task.FromResult(state);
        Poll(w);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing && w.AHero.Headline == SnowflakeSummary.ProgramBlocked.Headline));
        state = SharingProgramState.Missing;   // quarantined while the window was open
        Click(w.ACheckAgain);
        Assert.True(Sta.Until(() => !w.IsActing && w.AHero.Headline == SnowflakeSummary.ProgramMissing.Headline));
        Assert.Equal(Visibility.Collapsed, w.ACheckAgain.Visibility);
        w.Close();
    });

    [Theory]
    [InlineData(SharingProgramState.UpdateReady)]
    [InlineData(SharingProgramState.NeedsRepair)]
    [InlineData(SharingProgramState.Different)]
    public void WhileAnUpdateWaitsItIsTheMainButtonAndPauseGivesWay(SharingProgramState waiting) => Sta.Run(() =>
    {
        // DESIGN_SYSTEM.md section 5: one main button, and it is what the state asks for (sgc-labs/PuddleJumper#255)
        SharingProgramState state = waiting;
        int runs = 0;
        PjWindow w = Updating(() => state, _ => { runs++; state = SharingProgramState.UpToDate; return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, false), false)); });
        w.Apply(Reading(), Taken);
        Assert.Equal("Pause sharing", w.AAction.Content);
        Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.AAction.Style);   // before it is known that an update waits, Pause is the main button
        Wait(w.CheckSharingAsync());
        Assert.True(w.UpdateLeads);
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        Assert.Equal("Pause sharing", w.AAction.Content);
        Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.AUpdateNow.Style);
        Assert.Same(w.FindResource("Brand.Style.Button.Secondary"), w.AAction.Style);
        w.Apply(Reading(), Taken);   // a new reading while the update still waits keeps it so
        Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.AUpdateNow.Style);
        Assert.Same(w.FindResource("Brand.Style.Button.Secondary"), w.AAction.Style);
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        Assert.False(w.UpdateLeads);   // done: the update's button went, and Pause is the main button again
        Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.AAction.Style);
        Assert.Same(w.FindResource("Brand.Style.Button.Secondary"), w.AUpdateNow.Style);
        w.Close();
    });

    [Fact]
    public void TheNewVersionCardLeadsUnlessASnowflakeUpdateWaits() => Sta.Run(() =>
    {
        // DESIGN_SYSTEM.md section 5: one main button, and it is what the window asks for. The card for a newer Puddle Jumper asks for something, so its
        // button leads and Pause gives way; a waiting Snowflake update leads over it; Later stays quiet, and once both cards are put away Pause leads again
        Sta.UseDispatcherContext();
        ReleaseNews news = new(ReleaseVersion.TryParse("0.9.0", out ReleaseVersion? running) ? running! : throw new InvalidOperationException());
        SharingProgramState state = SharingProgramState.UpToDate;
        PjWindow w = new(new ProxyStatus(), news)
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
            Read = _ => Task.FromResult<SnowflakeReading?>(Reading()),
            ReadSharingProgram = _ => Task.FromResult(state),
        };
        Style main = (Style)w.FindResource("Brand.Style.Button.Primary"), second = (Style)w.FindResource("Brand.Style.Button.Secondary"), quiet = (Style)w.FindResource("Brand.Style.Button.Quiet");
        try
        {
            w.Apply(Reading(), Taken);
            Assert.False(w.ReleaseLeads);
            Assert.Same(main, w.AAction.Style);
            Assert.True(news.Offer(ReleaseVersion.TryParse("0.9.1", out ReleaseVersion? newer) ? newer! : throw new InvalidOperationException()));
            Assert.True(w.ReleaseLeads);   // the card alone: Open the download page is the main button
            Assert.Same(main, w.AReleaseGet.Style);
            Assert.Same(second, w.AAction.Style);
            Assert.Same(quiet, w.AReleaseLater.Style);
            w.Apply(Reading(), Taken);   // a new reading keeps it so
            Assert.Same(main, w.AReleaseGet.Style);
            Assert.Same(second, w.AAction.Style);
            state = SharingProgramState.UpdateReady;
            Wait(w.CheckSharingAsync());
            Assert.True(w.UpdateLeads);   // both cards: the Snowflake update leads, and the release card's button gives way with Pause
            Assert.False(w.ReleaseLeads);
            Assert.Same(main, w.AUpdateNow.Style);
            Assert.Same(second, w.AReleaseGet.Style);
            Assert.Same(second, w.AAction.Style);
            Assert.Same(quiet, w.AUpdateLater.Style);
            Assert.Same(quiet, w.AReleaseLater.Style);
            Click(w.AUpdateLater);
            Assert.True(w.ReleaseLeads);   // the update put away: the release card leads again
            Assert.Same(main, w.AReleaseGet.Style);
            Assert.Same(second, w.AUpdateNow.Style);
            Assert.Same(second, w.AAction.Style);
            Click(w.AReleaseLater);
            Assert.False(w.ReleaseLeads);   // both put away: Pause is the main button again
            Assert.Same(main, w.AAction.Style);
            Assert.Same(second, w.AReleaseGet.Style);
        }
        finally
        {
            w.Close();
        }
    });

    [Fact]
    public void AStandardAccountWithNoUpdateButtonKeepsPauseAsTheMainButton() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjWindow w = new(new ProxyStatus { AccountCanApprove = false })
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
            Read = _ => Task.FromResult<SnowflakeReading?>(Reading()),
            ReadSharingProgram = _ => Task.FromResult(SharingProgramState.UpdateReady),
        };
        w.Apply(Reading(), Taken);
        Wait(w.CheckSharingAsync());
        Assert.Equal(Visibility.Visible, w.AUpdate.Visibility);   // told, with no button
        Assert.False(w.UpdateLeads);
        Assert.Same(w.FindResource("Brand.Style.Button.Primary"), w.AAction.Style);
        w.Close();
    });

    [Fact]
    public void UpdateSharingAsksRunsOnceAndSaysUpToDate() => Sta.Run(() =>
    {
        SharingProgramState state = SharingProgramState.UpdateReady;
        int runs = 0, asked = 0;
        PjWindow w = Updating(() => state, _ => { runs++; state = SharingProgramState.UpToDate; return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, false), false)); }, () => { asked++; return true; });
        w.Apply(Reading(), Taken);
        Wait(w.CheckSharingAsync());
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        Assert.Equal(1, asked);
        Assert.Equal(Visibility.Collapsed, w.AUpdate.Visibility);   // looked at again: it is the new one
        Assert.Equal(PjWindow.SharingUpToDate, w.AHero.Line);
        Assert.Contains(PjWindow.SharingUpToDate, PjWindow.AllNotes);   // counted with the other notes in every state
        w.Close();
    });

    [Fact]
    public void AnUpdateLooksAgainAfterAStaleLook() => Sta.Run(() =>
    {
        SharingProgramState state = SharingProgramState.UpdateReady;
        TaskCompletionSource<SharingProgramState> slow = new();   // a look begun as the window came back on screen, before the update: it read the old program
        int reads = 0, runs = 0;
        PjWindow w = Updating(() => state, _ => { runs++; state = SharingProgramState.UpToDate; return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, false), false)); });
        w.ReadSharingProgram = _ => ++reads == 2 ? slow.Task : Task.FromResult(state);
        w.Apply(Reading(), Taken);
        Wait(w.CheckSharingAsync());
        Task stale = w.CheckSharingAsync();                       // still looking
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => runs == 1));
        slow.SetResult(SharingProgramState.UpdateReady);          // what it read before the update
        Wait(stale);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(3, reads);                                   // looked again after it
        Assert.Equal(Visibility.Collapsed, w.AUpdate.Visibility);
        Assert.Equal(PjWindow.SharingUpToDate, w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void TheUpdateLineIsSaidOnAppearingOrChanging() => Sta.Run(() =>
    {
        SharingProgramState state = SharingProgramState.UpdateReady;
        PjWindow w = Updating(() => state);
        w.Apply(Reading(), Taken);
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            Wait(w.CheckSharingAsync());
            Assert.Single(said, e => e == w.AUpdateText);         // it appeared: said
            for (int i = 0; i < 3; i++) { Wait(w.CheckSharingAsync()); }   // the window minimised and restored three times
            Assert.Single(said, e => e == w.AUpdateText);         // the same line: not said again
            state = SharingProgramState.NeedsRepair;
            Wait(w.CheckSharingAsync());
            Assert.Equal(2, said.Count(e => e == w.AUpdateText)); // it changed: said
            state = SharingProgramState.Unknown;
            Wait(w.CheckSharingAsync());
            state = SharingProgramState.NeedsRepair;
            Wait(w.CheckSharingAsync());
            Assert.Equal(3, said.Count(e => e == w.AUpdateText)); // gone and back, with the same words: said again, since it appeared again
        }
        w.Close();
    });

    [Fact]
    public void ACutShortUpdateSaysSharingCannotStart() => Sta.Run(() =>
    {
        SharingProgramState state = SharingProgramState.NeedsRepair;
        PjWindow w = Updating(() => state);
        w.Apply(Reading(), Taken);
        Wait(w.CheckSharingAsync());
        Assert.StartsWith("Sharing cannot start", w.AUpdateText.Text, StringComparison.Ordinal);   // what it means for the person, on the line itself
        string help = System.Windows.Automation.AutomationProperties.GetHelpText(w.AUpdateNow);
        Assert.Contains("Finishes the cut-short update", help, StringComparison.Ordinal);   // why sharing waits is the line on show
        Assert.DoesNotContain("newer sharing program", help, StringComparison.Ordinal);            // not the help of an update that is merely ready
        state = SharingProgramState.UpdateReady;
        Wait(w.CheckSharingAsync());
        Assert.Equal(PjWindow.SharingUpdateHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AUpdateNow));
        w.Close();
    });

    [Fact]
    public void NotNowDoesNothingAFailedUpdateKeepsButtonAndSaysWhy() => Sta.Run(() =>
    {
        int runs = 0;
        PjWindow w = Updating(() => SharingProgramState.UpdateReady, _ => { runs++; return Task.FromResult(Failed(ElevatedRunner.PutBack, undone: true)); }, () => false);
        w.Apply(Reading(), Taken);
        Wait(w.CheckSharingAsync());
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(0, runs);
        Assert.Equal(PjWindow.NothingChanged, w.AHero.Line);
        w.ConfirmUpdate = () => true;
        Click(w.AUpdateNow);
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        Assert.Equal(ElevatedProgressModel.NothingChangedLine, w.AHero.Line);                 // the reason is longer than the hero's line: what is true of the PC
        Assert.Contains(ElevatedRunner.PutBack, w.ADetails.Text, StringComparison.Ordinal);    // and the whole reason is behind Learn more
        Assert.Equal(Visibility.Visible, w.AUpdate.Visibility);
        Assert.True(w.AUpdateNow.IsEnabled);
        w.Close();
    });

    [Fact]
    public void UpdateSharingDoesNothingWhileAnotherPressIsWorking() => Sta.Run(() =>
    {
        TaskCompletionSource<ControlResult> held = new();
        int runs = 0;
        PjWindow w = Updating(() => SharingProgramState.UpdateReady, _ => { runs++; return Task.FromResult(new ElevatedOutcome(new ElevatedResult(true, null, false), false)); });
        w.RunAction = (_, _) => held.Task;
        w.Apply(Reading(), Taken);
        Wait(w.CheckSharingAsync());
        Click(w.AAction);                                    // Pause is working
        Assert.False(w.AUpdateNow.IsEnabled);
        Wait(w.UpdateSharingAsync());
        Assert.Equal(0, runs);
        held.SetResult(ControlResult.Done);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.True(w.AUpdateNow.IsEnabled);
        w.Close();
    });

    private static Rect Box(FrameworkElement e, Window w) => e.TransformToAncestor((Visual)w.Content).TransformBounds(new Rect(e.RenderSize));

    private static bool InsideScroller(DependencyObject e)
    {
        for (DependencyObject? p = VisualTreeHelper.GetParent(e); p is not null; p = VisualTreeHelper.GetParent(p))
        {
            if (p is ScrollViewer) { return true; }
        }
        return false;
    }

    [Theory]
    [InlineData(100, BrandMode.Light)]
    [InlineData(150, BrandMode.Dark)]
    [InlineData(225, BrandMode.Light)]
    [InlineData(225, BrandMode.Dark)]
    [InlineData(100, BrandMode.HighContrast)]
    [InlineData(225, BrandMode.HighContrast)]
    public void UpdateCardScrollsWholeUnderHeadlineAtEveryTextSize(int percent, BrandMode theme) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        using IDisposable look = PjLooks.Force(theme);
        PjWindow w = Updating(() => SharingProgramState.UpdateReady);
        PjLooks.Dress(w, theme);
        w.Height = 480;   // a small window (PuddleJumper#21: the card is inside the part that scrolls, so it never takes the room the headline needs)
        Looks.ShowOutOfSight(w);                                      // coming on screen is what makes it look
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
        Looks.Settle(w);
        string where = percent + "% " + theme + ": ";
        Size client = ((FrameworkElement)w.Content).RenderSize;
        Assert.True(InsideScroller(w.AUpdate) && InsideScroller(w.AUpdateNow), where + "the card is not in the part that scrolls");
        Assert.True(Box(w.AHero, w).Bottom <= Box(w.AUpdate, w).Top + 0.5, where + "the card is not under the headline");
        w.AUpdate.BringIntoView();
        w.UpdateLayout();
        Rect view = Box(w.AScroll, w);
        foreach (FrameworkElement e in new FrameworkElement[] { w.AUpdate, w.AUpdateText, w.AUpdateNow })
        {
            Rect box = Box(e, w);
            Assert.True(box.Left >= -0.5 && box.Right <= client.Width + 0.5 && box.Top >= view.Top - 0.5 && box.Bottom <= view.Bottom + 0.5, where + e.Name + " is cut off once scrolled to (" + box + " in " + view + ")");
        }
        Assert.True(view.Bottom <= Box(w.AUpdated, w).Top + 0.5, where + "the part that scrolls is not over the footer");
        Assert.True(w.AUpdateText.ActualHeight >= w.AUpdateText.FontSize, where + "the line is squeezed to nothing");
        Assert.Contains(w.AUpdateNow, Looks.TabStops(w).OfType<Button>());           // the keyboard can reach it
        List<IInputElement> order = Looks.TabStops(w);
        // the keyboard goes in the order the window shows: the band's buttons, the card's button, Learn more's own control, then the footer's button (the card used to come after Learn more,
        // below the scrolling part). The headline is not a tab stop, and Learn more is a container whose header takes the keyboard, so that is the stop inside it.
        Assert.Equal(Visibility.Visible, w.ALearn.Visibility);
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        int learn = order.FindIndex(e => e is DependencyObject d && (d == w.ALearn || w.ALearn.IsAncestorOf(d)));
        int[] at = [order.IndexOf(w.AAbout), order.IndexOf(w.AUpdateNow), learn, order.IndexOf(w.AAction)];
        Assert.True(at[0] >= 0 && at[0] < at[1] && at[1] < at[2] && at[2] < at[3], where + "the tab order is not the band, Update Snowflake, Learn more, the footer's button (places " + string.Join(", ", at) + ")");
        w.Close();
    });

    /// <summary>
    /// PuddleJumper#21: at the window's own size (512 x 580 at 100% text, bigger with bigger text) a person who opens it sees the update notice without scrolling, in the state that is running and in the one with a warning (the
    /// headline that takes most room). The card is under the headline in the part that scrolls, so this is what holds that it is not below the fold at the normal size.
    /// </summary>
    [Theory]
    [InlineData(100, false)]
    [InlineData(100, true)]
    [InlineData(150, false)]
    [InlineData(150, true)]
    public void TheUpdateCardIsInViewWithoutScrolling(int percent, bool warning) => Sta.Run(() => PjLooks.Each(mode =>
    {
        using IDisposable size = TextScale.Force(percent);
        PjWindow w = Updating(() => SharingProgramState.UpdateReady);
        w.Read = _ => Task.FromResult<SnowflakeReading?>(warning ? Reading() with { ClientsNow = 0, BrokerOk = false } : Reading());
        PjLooks.Dress(w, mode);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
        Looks.Settle(w);
        string where = percent + "% " + (warning ? "warning" : "running") + ": ";
        if (percent == 100) { Assert.Equal(512, w.ActualWidth, 0.5); Assert.Equal(580, w.ActualHeight, 0.5); }   // the window's own size; with bigger text it opens bigger
        w.AScroll.ScrollToTop();
        w.UpdateLayout();
        Rect view = Box(w.AScroll, w);
        Rect card = Box(w.AUpdate, w);
        Assert.True(card.Top >= view.Top - 0.5 && card.Bottom <= view.Bottom + 0.5, where + $"the window is {w.ActualWidth:0}x{w.ActualHeight:0}, the update card " + card + " is not in view of the part that scrolls " + view + " before any scrolling");
        w.Close();
    }));

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void InSettingsUpdateSharingComesFirst(int percent) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        PjSettings w = new(new SnowflakeSettings(7, 1234, 0, 1, false, true), 0) { ReadSharingProgram = _ => Task.FromResult(SharingProgramState.UpdateReady) };
        w.MaxHeight = 720;
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AUpdate.Visibility == Visibility.Visible));
        Looks.Settle(w);
        Rect update = Box(w.AUpdate, w), view = Box(w.AScroll, w);
        Assert.True(update.Top >= view.Top - 0.5 && update.Bottom <= view.Bottom + 0.5, percent + "%: Update Snowflake is not in sight as Settings opens (" + update + " in " + view + ")");
        Assert.True(update.Bottom < Box(w.ALimitPeople, w).Top, "Update Snowflake is not above the choices");
        Assert.True(update.Bottom < Box(w.ARemove, w).Top, "Update Snowflake is not above Remove sharing");
        Assert.Contains(w.AUpdateNow, Looks.TabStops(w).OfType<Button>());                    // the keyboard reaches it
        List<Button> order = [.. Looks.Walk(w).OfType<Button>()];                                // and Tab, which goes in this order, comes to it before the Remove buttons
        Assert.True(order.IndexOf(w.AUpdateNow) < order.IndexOf(w.ARemove), "Update Snowflake comes after the Remove buttons");
        w.Close();
    });
}
