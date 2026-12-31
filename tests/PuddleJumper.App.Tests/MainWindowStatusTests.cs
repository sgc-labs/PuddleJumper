// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjSettings = PuddleJumper.App.SettingsWindow;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// What the main window says about sharing between a press and its answer: "Starting up" from the Start press, a Stop that is kept, Start sharing where something has to be put
/// right first (one press, one Windows prompt, then it starts), and the real reason a run of the helper did not finish, kept after the progress window is closed.
/// </summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed partial class MainWindowStatusTests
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
    /// Issue 12: "the window's height changes between states (a state without a second line is shorter)". The window has a fixed height (no SizeToContent), and the button and the bar are
    /// fixed to its bottom, so no state moves them: a state with less to say leaves room to the picture. Checked on the real window, for every state the sharing program can be in.
    /// </summary>
    [Fact]
    public void LearnMoreIsCentredUnderTheCentredHero() => Sta.Run(() =>
    {
        // #119: a left-aligned Learn more under a centred headline read as belonging to nothing. The line and its links are one row, centred under the headline
        Sta.UseDispatcherContext();
        PjWindow w = new();
        Looks.ShowOutOfSight(w);
        w.Apply(Reading(ProxyState.Error), Taken);   // a state with something to explain
        Looks.Settle(w);
        Assert.NotEmpty(w.AHero.About);
        FrameworkElement line = (FrameworkElement)w.AHero.Template.FindName("ALine", w.AHero), more = (FrameworkElement)w.AHero.Template.FindName("AMore", w.AHero);
        Rect words = Box(line, w), link = Box(more, w), hero = Box(w.AHero, w);
        Assert.InRange(((words.Left + link.Right) / 2) - ((hero.Left + hero.Right) / 2), -1.5, 1.5);
        Assert.True(link.Left >= words.Right + 15.5 && link.Top < words.Bottom, $"Learn more is not beside the line it explains ({words}, {link})");
        w.Close();
    });

    [Fact]
    public void TheWindowsHeightTheButtonAndTheBarHoldInEveryState() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        PjWindow w = new();
        Looks.ShowOutOfSight(w);
        w.Apply(Reading(ProxyState.Running), Taken);
        Looks.Settle(w);
        double height = w.ActualHeight;
        Rect bar = Box(w.ABar, w), button = Box(w.AButtons, w);
        foreach (ProxyState state in Enum.GetValues<ProxyState>())
        {
            w.Apply(Reading(state), Taken);
            Looks.Settle(w);
            Assert.Equal((state, height), (state, w.ActualHeight));
            Assert.True((bar, button) == (Box(w.ABar, w), Box(w.AButtons, w)), $"{state}: the button or the bar moved");
        }
        w.Apply(null, Taken);   // and when nothing could be read
        Looks.Settle(w);
        Assert.Equal(height, w.ActualHeight);
        Assert.Equal((bar, button), (Box(w.ABar, w), Box(w.AButtons, w)));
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
    public void SharingThatKeepsTryingCanBeStopped() => Sta.Run(() =>
    {
        // it is on and tries again by itself, so Stop sharing is the way to switch it off here too; Learn more names the record, in About
        ControlAction? ran = null;
        var w = new PjWindow { RunAction = (action, _) => { ran = action; return Task.FromResult(ControlResult.Done); }, Settle = TimeSpan.Zero };
        w.Apply(Reading(ProxyState.Error), Taken);
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        Assert.Equal("Stop sharing", w.AAction.Content);
        Assert.Contains("save a log file from About", SnowflakeSummary.Of(Reading(ProxyState.Error)).More, StringComparison.Ordinal);
        Click(w.AAction);
        Assert.Equal(ControlAction.Stop, ran);
        w.Close();
    });

    [Fact]
    public void NeedsAnUpdateButtonOpensTheDownloadPage() => Sta.Run(() =>
    {
        // DESIGN_SYSTEM section 12: a state this version does not know has the button that fixes it: the page the newer version is downloaded from, as the refused-permission fix opens
        int opened = 0;
        var w = new PjWindow { OpenDownloadPage = () => opened++ };
        w.Apply(Reading(ProxyState.Unknown), Taken);
        Assert.Equal(("Cannot check sharing", "It may still be on. Update Puddle Jumper to see."), (w.AHero.Headline, w.AHero.Line));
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
    public void ADownloadPageThatDoesNotOpenIsSaidUnderTheHeadlineEachTime() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { OpenDownloadPage = () => throw new InvalidOperationException("no browser") };
        w.Apply(Reading(ProxyState.Unknown), Taken);
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        List<UIElement> said = [];
        using IDisposable listening = LiveRegion.Watch(said);
        for (int tries = 1; tries <= 2; tries++)
        {
            Click(w.AAction);
            Assert.True(Sta.Until(() => said.Count(e => ReferenceEquals(e, w.AHero.Statement)) == tries), $"try {tries} was not said");
            Assert.Equal(("Cannot check sharing", PjWindow.DownloadPageNotOpened), (w.AHero.Headline, w.AHero.Line));
        }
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

    /// <summary>Windows took the Start and the sharing program did not: the window says so, never "Try again", and keeps saying it until the next press.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStartTheSharingProgramDoesNotTakeIsSaid(bool afterAReset) => Sta.Run(() =>
    {
        SnowflakeReading stopped = Reading(ProxyState.PausedByUser) with { Stop = afterAReset ? new StopFound(true, SettingsReset: true) : new StopFound(true, Taken.AddDays(-1)) };
        (PjWindow w, _) = Stopped((_, _) => Task.FromResult(ControlResult.DidNotStart));
        SnowflakeReading known = Reading(ProxyState.PausedByUser) with { Stop = new StopFound(true, Taken.AddDays(-1)) };
        w.Read = _ => Task.FromResult<SnowflakeReading?>(known);   // the reset is not known yet, or there would be no Start to press
        Poll(w);
        Assert.Equal("Start sharing", w.AAction.Content);
        known = stopped;
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(afterAReset ? "Settings were reset" : "Sharing did not start", w.AHero.Headline);
        Assert.Equal(afterAReset ? "Sharing did not start." : "Puddle Jumper cannot tell why.", w.AHero.Line);   // where the reason is known, the note stands in its line for a moment
        Assert.Equal(Visibility.Visible, w.AAction.Visibility);
        Poll(w);
        Assert.Equal(afterAReset ? "Settings were reset" : "Sharing did not start", w.AHero.Headline);
        w.Close();
    });

    [Fact]
    public void AStartStillOnItsWayStaysStartingUpWithNoWordOfAFailure() => Sta.Run(() =>
    {
        (PjWindow w, _) = Stopped((_, _) => Task.FromResult(ControlResult.Changing));
        Poll(w);
        w.Probe = _ => Task.FromResult(ControlResult.Changing);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal((SnowflakeSummary.StartingUp.Headline, SnowflakeSummary.StartingUp.Line), (w.AHero.Headline, w.AHero.Line));
        w.Close();
    });

    /// <summary>A helper's work that is done is not said to be undone, nor that sharing has started.</summary>
    [Fact]
    public async Task AfterPuttingRightAStartThatIsStillOnItsWayIsNeitherStartedNorFailed()
    {
        ElevatedOutcome outcome = await RefusalFixes.ThenStart(PutRightDone, _ => Task.FromResult(ControlResult.Changing), CancellationToken.None);
        Assert.Equal((true, "Sharing has not started yet", "Everything else is done. It may still start."), (outcome.Result.Done, outcome.Headline, outcome.Note));
    }

    [Fact]
    public async Task AfterPuttingRightAStartThatWasNotTakenLeavesTheWorkDone()
    {
        ElevatedOutcome outcome = await RefusalFixes.ThenStart(PutRightDone, _ => Task.FromResult(ControlResult.DidNotStart), CancellationToken.None);
        Assert.False(outcome.Result.Done);   // so the headline is "Sharing did not start"
        Assert.StartsWith("Everything else is done.", outcome.Result.Reason, StringComparison.Ordinal);
        Assert.DoesNotContain("ry again", outcome.Result.Reason, StringComparison.Ordinal);
        Assert.Equal(outcome.Result.Reason, PjWindow.FailureLine(outcome.Result));   // short enough for the window's line, which would otherwise say "only part done"
    }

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

    // ---- Stop sharing ----

    [Fact]
    public void AStopIsSaidWithItsDayAndStaysAfterTheNextLook() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SnowflakeReading? answer = Reading();
        List<ControlAction> asked = [];
        ProxyStatus status = new();
        _ = status.NoteProgram(SharingProgramState.UpToDate);
        var w = new PjWindow(status)
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(answer),
            Probe = _ => Task.FromResult(ControlResult.Paused),
            Details = (_, _) => Task.FromResult(new ServiceDetails(Stop: new StopFound(true, Taken))),
            Clock = () => Taken,
            Settle = TimeSpan.Zero,
            RunAction = (action, _) => { asked.Add(action); answer = null; return Task.FromResult(ControlResult.Done); },
        };
        w.Apply(answer, Taken);
        Assert.Equal("Stop sharing", w.AAction.Content);
        Assert.Equal("Stop sharing", System.Windows.Automation.AutomationProperties.GetName(w.AAction));
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal([ControlAction.Stop], asked);
        Poll(w);   // one missed poll keeps what is shown; the next says what Windows does
        Assert.Equal("Stopped", w.AHero.Headline);
        Assert.Equal(SnowflakeSummary.Stopped(new StopFound(true, Taken)).Line, w.AHero.Line);
        Assert.Contains("It stays off until you start it.", w.AHero.Line, StringComparison.Ordinal);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Null(w.AAction.ContentTemplate);   // Windows asks nothing, so no shield
        w.Close();
    });

    // ---- Start sharing where something has to be put right first ----

    private static readonly ElevatedOutcome PutRightDone = new(new ElevatedResult(true, null, false), Declined: false);

    private static ElevatedOutcome Failed(string reason, bool undone) => new(new ElevatedResult(false, reason, undone), Declined: false);

    /// <summary>A window on sharing that cannot run as it is: Windows has the service, stopped, and a look at its program finds it as given.</summary>
    private static PjWindow ToPutRight(Func<SharingProgramState> state, Func<Func<CancellationToken, Task<ControlResult>>, CancellationToken, Task<ElevatedOutcome>> run, ProxyStatus? status = null)
    {
        Sta.UseDispatcherContext();
        PjWindow w = new(status ?? new ProxyStatus())
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(ControlResult.NotRunning),
            Settle = TimeSpan.Zero,
            ReadSharingProgram = _ => Task.FromResult(state()),
            RunPutRight = run,
            RunAction = (_, _) => throw new InvalidOperationException("nothing starts sharing but the run"),
        };
        Poll(w);
        return w;
    }

    /// <summary>The run closes sharing's folder to an account that could read it, so no later look tells it that the new program, which keeps a stop, is in use.</summary>
    [Theory]
    [InlineData(ControlResult.Done)]
    [InlineData(ControlResult.Refused)]   // sharing was updated, and only the start did not go ahead
    public void AfterAStartThatUpdatedSharingAStopIsNotSaidToEndAtARestart(ControlResult answer) => Sta.Run(() =>
    {
        SharingProgramState state = SharingProgramState.UpdateReady;
        ProxyStatus status = new() { MayControl = () => true };
        PjWindow w = ToPutRight(() => state, async (start, cancel) => { state = SharingProgramState.Unknown; return await RefusalFixes.ThenStart(PutRightDone, start, cancel); }, status);
        w.RunAction = (_, _) => Task.FromResult(answer);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        status.NoteDetails(new ServiceDetails(Closed: true));
        status.NotePaused();
        Assert.Equal("It stays off until you start it.", status.Show(null, DateTimeOffset.UtcNow).Summary.Line);
        w.Close();
    });

    [Theory]
    [InlineData(SharingProgramState.NeedsRepair, "Not running", "Start sharing puts this right.")]
    [InlineData(SharingProgramState.NotSetUp, "Not running", "Start sharing puts this right.")]
    [InlineData(SharingProgramState.Missing, "Snowflake is missing", "Start sharing puts it back.")]
    [InlineData(SharingProgramState.UpdateReady, "Not running", null)]   // an earlier program: nothing is wrong, and nothing is said of it
    [InlineData(SharingProgramState.Different, "Not running", null)]
    public void OnePressPutsItRightThenStartsIt(SharingProgramState found, string headline, string? line) => Sta.Run(() =>
    {
        SharingProgramState state = found;
        List<string> order = [];
        PjWindow w = ToPutRight(() => state, async (start, cancel) =>
        {
            order.Add("put right");
            state = SharingProgramState.UpToDate;
            return await RefusalFixes.ThenStart(PutRightDone, start, cancel);
        });
        w.RunAction = (action, _) => { order.Add(action.ToString()); return Task.FromResult(ControlResult.Done); };
        w.AskYesNo = _ => throw new InvalidOperationException("no question comes before Windows' own");
        Assert.Equal(headline, w.AHero.Headline);
        if (line is not null) { Assert.Equal(line, w.AHero.Line); }
        Assert.Equal("Start sharing", w.AAction.Content);   // the one button there is, whatever has to be done first
        Assert.Equal(SwitchNotes.PutRightHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
        Assert.Equal(UacShield.Picture is not null, w.AAction.ContentTemplate is not null);
        Click(w.AAction);
        Click(w.AAction);   // pressed again while it works
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(["put right", "Start"], order);
        Assert.Equal("Starting up", w.AHero.Headline);
        w.Close();
    });

    /// <summary>
    /// The helper would refuse the run, so Windows is not asked. Looked at on each press: a folder that was mended is seen.
    /// </summary>
    [Theory]
    [InlineData(SharingProgramState.UpToDate, true)]
    [InlineData(SharingProgramState.NeedsRepair, true)]
    [InlineData(SharingProgramState.UpToDate, false)]
    public void StartSaysThatOthersCanChangeTheFolderUntilItIsMended(SharingProgramState found, bool administrator) => Sta.Run(() =>
    {
        bool open = true;
        List<string> order = [];
        PjWindow w = ToPutRight(() => found, async (start, cancel) =>
        {
            order.Add("put right");
            return await RefusalFixes.ThenStart(PutRightDone, start, cancel);
        }, new ProxyStatus { AccountCanApprove = administrator });
        w.IsFolderOpen = helperFollows =>
        {
            Assert.Equal(found == SharingProgramState.NeedsRepair, helperFollows);
            return Task.FromResult(open);
        };
        w.RunAction = (action, _) => { order.Add(action.ToString()); return Task.FromResult(ControlResult.Done); };
        w.AskYesNo = _ => throw new InvalidOperationException("nothing is asked for a start that cannot be");
        for (int press = 1; press <= 2; press++)
        {
            Click(w.AAction);
            Assert.True(Sta.Until(() => !w.IsActing));
            Assert.Equal(("Not running", PjWindow.FolderNeedsChecking), (w.AHero.Headline, w.AHero.Line));
            Assert.Contains("Ask whoever looks after this PC", w.AHero.Details, StringComparison.Ordinal);
            Assert.True(w.AAction.IsEnabled);
        }
        Assert.Empty(order);
        open = false;
        w.AskYesNo = _ => true;
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Start", order[^1]);
        w.Close();
    });

    /// <summary>The run it asks for is what mends the settings, whoever was refused: the window itself or its Settings.</summary>
    [Fact]
    public void ASaveRefusedForDamagedSettingsMakesStartPutThemRight() => Sta.Run(() =>
    {
        ProxyStatus status = new();
        PjWindow w = ToPutRight(
            () => SharingProgramState.UpToDate, (start, cancel) => RefusalFixes.ThenStart(PutRightDone, start, cancel), status);
        w.RunAction = (_, _) => Task.FromResult(ControlResult.Refused);   // sharing was put right, and only the start did not go ahead
        Assert.Equal(ControlAction.Start, status.Current!.Action);
        SettingsWindow settings = w.MakeSettingsWindow(SnowflakeSettings.Default(20000), () => Task.FromResult<int?>(0));
        settings.HelperEnded(new ElevatedResult(false, "x", Undone: true, ElevatedWhy.SettingsNotUsable));
        Poll(w);
        Assert.Equal(ControlAction.PutRight, status.Current.Action);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(ControlAction.Start, status.Current.Action);
        w.Close();
    });

    [Fact]
    public void ANoToWindowsStartsNothing() => Sta.Run(() =>
    {
        PjWindow w = ToPutRight(() => SharingProgramState.NeedsRepair, (start, cancel) => RefusalFixes.ThenStart(new ElevatedOutcome(new ElevatedResult(false, null, true), Declined: true), start, cancel));
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));   // RunAction would have thrown, and the line would not be this one
        Assert.Equal(PjWindow.NothingChanged, w.AHero.Line);
        Assert.Equal("Not running", w.AHero.Headline);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.True(w.AAction.IsEnabled);
        w.Close();
    });

    [Fact]
    public void PutRightButNotStartedIsSaidAndCanBePressedAgain() => Sta.Run(() =>
    {
        SharingProgramState state = SharingProgramState.NeedsRepair;
        PjWindow w = ToPutRight(() => state, async (start, cancel) => { state = SharingProgramState.UpToDate; return await RefusalFixes.ThenStart(PutRightDone, start, cancel); });
        w.RunAction = (_, _) => Task.FromResult(ControlResult.Refused);
        w.ProgressClosed = () => Task.CompletedTask;
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Not running", w.AHero.Headline);                // not "Starting up": Windows did not take it
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.True(w.AAction.IsEnabled);
        w.Close();
    });

    /// <summary>Settings that had to be reset may have held a data limit: the same press does not go on to share, and the window says so where Settings is.</summary>
    [Fact]
    public void SettingsThatHadToBeResetAreSaidAndNothingIsStarted() => Sta.Run(() =>
    {
        SharingProgramState state = SharingProgramState.NeedsRepair;
        StopFound? stop = null;
        PjWindow w = ToPutRight(() => state, async (start, cancel) =>
        {
            RefusalFixes.SettingsResetWatch watch = new(_ => { });
            watch.Report(new ElevatedProgress(0, 0, SnowflakeInstall.ResetStep));
            (state, stop) = (SharingProgramState.UpToDate, new StopFound(true, null, SettingsReset: true));
            return await RefusalFixes.ThenStart(PutRightDone, start, cancel, () => watch.Seen);
        });
        w.RunAction = (_, _) => throw new InvalidOperationException("nothing is started");
        w.ProgressClosed = () => Task.CompletedTask;
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.NotNull(stop);
        w.ApplyView(new ProxyStatus { HasShared = () => true }.Show(new SnowflakeReading { State = ProxyState.PausedByUser, Stop = stop }, Taken));
        Assert.Equal(("Settings were reset", "Sharing waits until they are saved."), (w.AHero.Headline, w.AHero.Line));
        Assert.Equal("Open Settings", w.AAction.Content);   // the one button there is: a Start would not be taken
        Assert.Equal(Visibility.Collapsed, w.ASecond.Visibility);
        Assert.Equal(Visibility.Visible, w.ASettings.Visibility);
        int asked = 0;
        w.ReadSettings = () => SnowflakeSettings.Default(20000);
        w.ReadSpeedMbit = () => 0;
        w.ShowSettings = (_, _) => asked++;
        Click(w.AAction);
        Assert.True(Sta.Until(() => asked == 1));
        w.Close();
    });

    [Fact]
    public async Task TheRunsProgressSaysWhetherTheSettingsWereReset()
    {
        List<string> passed = [];
        RefusalFixes.SettingsResetWatch watch = new(p => passed.Add(p.Say));
        watch.Report(new ElevatedProgress(1, 3, SnowflakeInstall.RepairStep));
        Assert.False(watch.Seen);
        ElevatedOutcome started = await RefusalFixes.ThenStart(PutRightDone, _ => Task.FromResult(ControlResult.Done), CancellationToken.None, () => watch.Seen);
        Assert.True(started.Result.Done);
        watch.Report(new ElevatedProgress(2, 3, SnowflakeInstall.ResetStep));
        Assert.True(watch.Seen);
        ElevatedOutcome waits = await RefusalFixes.ThenStart(PutRightDone, _ => throw new InvalidOperationException("nothing is started"), CancellationToken.None, () => watch.Seen);
        Assert.Equal((false, SnowflakeSummary.SettingsWereResetSentence), (waits.Result.Done, waits.Result.Reason));
        Assert.Equal([SnowflakeInstall.RepairStep, SnowflakeInstall.ResetStep], passed);
    }

    [Fact]
    public void AStandardAccountIsToldWhoStartsItAndGetsNoButton() => Sta.Run(() =>
    {
        foreach (SharingProgramState state in new[] { SharingProgramState.NeedsRepair, SharingProgramState.NotSetUp, SharingProgramState.Missing })
        {
            int runs = 0;
            PjWindow w = ToPutRight(() => state, (_, _) => { runs++; return Task.FromResult(PutRightDone); }, new ProxyStatus { AccountCanApprove = false });
            Assert.Equal("An administrator of this PC has to start it.", w.AHero.Line);
            Assert.Contains(SnowflakeSummary.AskAnAdministrator, w.AHero.Details, StringComparison.Ordinal);
            Assert.Equal(Visibility.Hidden, w.AAction.Visibility);
            Click(w.AAction);
            Wait(w.PollAsync());
            Assert.Equal(0, runs);
            w.Close();
        }
    });

    /// <summary>
    /// Sharing runs on beside the line. Its button replaces the program: the line is away while that goes, and back after a no or a failure.
    /// </summary>
    [Theory]
    [InlineData("done")]
    [InlineData("no")]
    [InlineData("failed")]
    public void AnEarlierProgramThatRunsIsUpdatedFromTheStrip(string how) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SharingProgramState state = SharingProgramState.UpdateReady;
        SnowflakeReading? reading = Reading();
        TaskCompletionSource<ElevatedOutcome> held = new();
        int runs = 0, starts = 0;
        PjWindow w = new(new ProxyStatus { MayControl = () => true, HasShared = () => true })
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(reading),
            Probe = _ => Task.FromResult(reading is null ? ControlResult.NotRunning : ControlResult.Done),
            ReadSharingProgram = _ => Task.FromResult(state),
            Settle = TimeSpan.Zero,
            RunPutRight = async (start, cancel) => { runs++; return await RefusalFixes.ThenStart(await held.Task, start, cancel); },
            RunAction = (_, _) => { starts++; reading = Reading(); return Task.FromResult(ControlResult.Done); },
        };
        w.Apply(Reading(), Taken);
        Assert.Equal(string.Empty, w.Notice());
        Wait(w.CheckSharingAsync());
        Looks.ShowOutOfSight(w);
        Assert.Equal(("Helping 3 people now", "Stop sharing"), (w.AHero.Headline, w.AAction.Content));
        Assert.Equal(("Sharing is not up to date.", "Update sharing"), (w.Notice(), w.AStrip.Line.First.Content));
        Click(w.AStrip.Line.First);
        Assert.True(w.IsActing);
        reading = null;   // the run stops sharing
        Poll(w);
        Assert.Equal(string.Empty, w.Notice());
        Assert.False(w.AAction.IsEnabled);
        (state, reading) = how == "done" ? (SharingProgramState.UpToDate, null) : (state, Reading());
        held.SetResult(how switch
        {
            "done" => PutRightDone,
            "no" => new(new ElevatedResult(false, "no", Undone: true), Declined: true),
            _ => Failed("It could not be stopped.", undone: true),
        });
        Assert.True(Sta.Until(() => !w.IsActing));
        Poll(w);
        Assert.Equal((1, how == "done" ? 1 : 0), (runs, starts));
        Assert.Equal(how == "done" ? string.Empty : "Sharing is not up to date.", w.Notice());
        if (how != "done") { Assert.Equal(how == "no" ? "Nothing was changed." : "It could not be stopped.", w.AHero.Line); }
        Assert.Equal(("Helping 3 people now", "Stop sharing"), (w.AHero.Headline, w.AAction.Content));
        w.Close();
    });

    // ---- the first Start of a Windows account ----

    [Fact]
    public void BeforeTheFirstStartTheWindowSaysWhatSharingMeans() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        bool shared = false;
        List<ControlAction> asked = [];
        ControlResult windows = ControlResult.Paused;
        PjWindow w = new(new ProxyStatus { HasShared = () => shared, RememberStarted = () => shared = true })
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(windows),
            Details = (_, _) => Task.FromResult(windows == ControlResult.Paused ? new ServiceDetails(Stop: new StopFound(true)) : ServiceDetails.None),   // the setup program's own stop: it says no time
            Settle = TimeSpan.Zero,
            RunAction = (action, _) => { asked.Add(action); windows = ControlResult.Done; return Task.FromResult(ControlResult.Done); },
            AskYesNo = _ => throw new InvalidOperationException("there is no Tor here, so nothing is asked"),
        };
        Poll(w);
        Assert.Equal("Ready to start", w.AHero.Headline);
        Assert.Equal("People whose internet is censored will connect through this PC. They can see its internet address.", w.AHero.Line);
        Assert.Equal(SnowflakeSummary.ReadyToStart.More, w.AHero.Details);
        Assert.NotEmpty(w.AHero.About);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Null(w.AAction.ContentTemplate);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal([ControlAction.Start], asked);   // one press, and nothing between it and Windows
        Assert.True(shared);
        Assert.Equal("Starting up", w.AHero.Headline);
        w.Close();
    });

    /// <summary>What Settings asks the helper where nobody is named: this account, and to open the settings, with nothing else changed.</summary>
    [Fact]
    public void SettingsAsksTheHelperOnlyToOpenThem()
    {
        Dictionary<string, System.Text.Json.JsonElement> sent = PjWindow.OpenSettingsArguments("S-1-5-21-1-2-3-1001");
        Assert.Equal([SnowflakeInstall.OpenSettingsArgument, "userSid"], sent.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("S-1-5-21-1-2-3-1001", sent["userSid"].GetString());
        Assert.True(sent[SnowflakeInstall.OpenSettingsArgument].GetBoolean());
    }

    // ---- an account whose numbers and settings are closed ----

    [Fact]
    public void AnotherAccountSeesOnOrOffAndTheButtonAndNoNumbers() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ControlResult now = ControlResult.Done;
        DateTimeOffset clock = Taken;
        List<ControlAction> asked = [];
        PjWindow w = new(new ProxyStatus { AccountCanApprove = false })
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(now),
            Details = (_, _) => Task.FromResult(new ServiceDetails(Closed: true, KeepsStops: true)),
            Clock = () => clock,
            Settle = TimeSpan.Zero,
            RunAction = (action, _) => { asked.Add(action); now = action == ControlAction.Stop ? ControlResult.Paused : ControlResult.Done; return Task.FromResult(ControlResult.Done); },
            ShowSettings = (_, _) => throw new InvalidOperationException("its settings are closed to this account"),
        };
        Poll(w);
        Assert.Equal("Switched on", w.AHero.Headline);
        Assert.Equal("It may be paused.", w.AHero.Line);
        Assert.Empty(w.ABar.Figure);
        Assert.Equal(Visibility.Collapsed, w.ASettings.Visibility);
        Wait(w.OpenSettingsAsync());
        Assert.Equal("Stop sharing", w.AAction.Content);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Stopped", w.AHero.Headline);
        Assert.Equal("It stays off until you start it.", w.AHero.Line);
        Assert.Equal(Visibility.Collapsed, w.ASettings.Visibility);
        Assert.Equal("Start sharing", w.AAction.Content);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal([ControlAction.Stop, ControlAction.Start], asked);
        clock += TimeSpan.FromSeconds(31);
        Poll(w);
        Assert.Equal("Switched on", w.AHero.Headline);
        w.Close();
    });

    [Fact]
    public void AnotherAccountSeesTheHourlyNumbersAndTheyGoWhenSharingStops() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        ControlResult now = ControlResult.Done;
        SharedNumbers? hourly = null;
        DateTimeOffset clock = Taken;
        PjWindow w = new(new ProxyStatus { AccountCanApprove = false })
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(now),
            Details = (_, _) => Task.FromResult(new ServiceDetails(Closed: true, Numbers: now == ControlResult.Done ? hourly : null)),
            Clock = () => clock,
            Settle = TimeSpan.Zero,
            RunAction = (_, _) => { now = ControlResult.Paused; return Task.FromResult(ControlResult.Done); },
        };
        Poll(w);
        Assert.Empty(w.ABar.Figure);
        hourly = new SharedNumbers(Taken, 5, 350, DateOnly.FromDateTime(Taken.LocalDateTime), 41, 4600);
        clock += TimeSpan.FromSeconds(31);   // Windows is asked again every half minute
        Poll(w);
        Assert.Equal("Switched on", w.AHero.Headline);
        Assert.Equal("It may be paused.", w.AHero.Line);
        Assert.StartsWith("Numbers up to ", w.AHero.Details, StringComparison.Ordinal);
        Assert.NotEmpty(w.ABar.Figure);
        Assert.Equal(Visibility.Collapsed, w.ASettings.Visibility);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Stopped", w.AHero.Headline);
        Assert.Empty(w.ABar.Figure);
        w.Close();
    });

    // ---- where no account sees the numbers and settings ----

    /// <summary>A window on an administrator's account where nobody is named, with a helper that answers this.</summary>
    private static PjWindow Unnamed(Func<ElevatedOutcome> helper, List<string> did, bool administrator = true, bool nobody = true)
    {
        bool open = false;
        return new(new ProxyStatus { AccountCanApprove = administrator, AccountCanBeNamed = administrator })
        {
            Read = _ => Task.FromResult(open ? Reading() : null),
            Probe = _ => Task.FromResult(ControlResult.Done),
            Details = (_, _) => Task.FromResult(new ServiceDetails(Closed: !open, NobodyNamed: nobody && !open)),
            RunOpenSettings = _ => { did.Add("asked"); ElevatedOutcome o = helper(); open = o.Result.Done; return Task.FromResult(o); },
            ReadSettings = () => { did.Add("read"); return SnowflakeSettings.Default(20000); },
            ReadSpeedMbit = () => 0,
            ShowSettings = (_, _) => did.Add("shown"),
            ProgressClosed = () => Task.CompletedTask,
        };
    }

    [Fact]
    public void WithNobodyNamedAnAdministratorsSettingsAskWindowsOnceThenOpen() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<string> did = [];
        PjWindow w = Unnamed(() => new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false), did);
        Poll(w);
        Assert.Equal("Switched on", w.AHero.Headline);
        Assert.Equal(Visibility.Visible, w.ASettings.Visibility);
        Assert.True(w.ABar.SettingsAsks);      // the shield: this press ends in Windows' prompt
        Assert.StartsWith("Open Settings to see the numbers", w.AHero.Details, StringComparison.Ordinal);   // and Learn more says what it is for
        Assert.Equal("Windows asks for your permission.", System.Windows.Automation.AutomationProperties.GetHelpText(w.ASettings));
        Wait(w.OpenSettingsAsync());
        Assert.Equal(["asked", "read", "shown"], did);
        Poll(w);
        Assert.Equal(Visibility.Visible, w.ASettings.Visibility);
        Assert.False(w.ABar.SettingsAsks);
        Assert.NotEmpty(w.ABar.Figure);   // and the numbers are there
        Wait(w.OpenSettingsAsync());
        Assert.Equal(["asked", "read", "shown", "read", "shown"], did);   // never asked again
        w.Close();
    });

    /// <summary>Settings that cannot be read are put right by the helper, which a plain start never asks: the Start sharing that the sentence names goes through it.</summary>
    [Theory]
    [InlineData(ElevatedWhy.SettingsNotUsable, true)]
    [InlineData(ElevatedWhy.Busy, false)]
    public void AfterSettingsThatCannotBeUsedStartSharingPutsThemRight(ElevatedWhy why, bool putsRight) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        bool stopped = false;
        PjWindow w = Unnamed(() => new ElevatedOutcome(new ElevatedResult(false, "It could not go ahead.", Undone: true, why), Declined: false), []);
        DateTimeOffset now = Taken;
        w.Clock = () => now;
        w.ReadSharingProgram = _ => Task.FromResult(SharingProgramState.Unknown);   // its folder is closed to this account
        w.Probe = _ => Task.FromResult(stopped ? ControlResult.NotRunning : ControlResult.Done);
        Poll(w);
        Wait(w.OpenSettingsAsync());
        stopped = true;
        now += TimeSpan.FromHours(1);   // past the first minutes, and Windows is asked again
        Poll(w);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(putsRight ? SwitchNotes.PutRightHelp : SwitchNotes.StartHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
        w.Close();
    });

    /// <summary>An administrator who may not read the settings is shown, after a reset, the ones the reset leaves.</summary>
    [Fact]
    public void AfterAResetSettingsNobodyCanReadAreTheOnesTheResetLeaves() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SnowflakeSettings? shown = null;
        PjWindow w = Unnamed(() => throw new InvalidOperationException("the helper is not needed"), [], nobody: false);
        w.Details = (_, _) => Task.FromResult(new ServiceDetails(Closed: true, Stop: new StopFound(true, null, SettingsReset: true)));
        w.Probe = _ => Task.FromResult(ControlResult.NotRunning);
        w.ReadSettings = () => null;
        w.ShowSettings = (settings, _) => shown = settings;
        Poll(w);
        Assert.Equal(PjWindow.OpenSettingsLabel, w.AAction.Content);
        Wait(w.OpenSettingsAsync());
        Assert.Equal(SnowflakeSetup.StartingSettings, shown);
        SettingsWindow notSaved = w.MakeSettingsWindow(shown!, () => Task.FromResult<int?>(0)), saved = w.MakeSettingsWindow(SnowflakeSettings.Default(20000), () => Task.FromResult<int?>(0));
        Assert.Equal((true, false), (notSaved.NotTheSavedOnes, saved.NotTheSavedOnes));   // the window can say that these are not what is saved
        notSaved.Close();
        saved.Close();
        w.Close();
    });

    /// <summary>Sharing ends the wait after a reset some seconds after the save, and this account hears of it only from Windows.</summary>
    [Fact]
    public void AfterSettingsClosesTheEndOfAResetIsSeenAtTheNextLook() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        DateTimeOffset now = Taken;
        int asked = 0;
        ServiceDetails reset = new(Closed: true, Stop: new StopFound(true, null, SettingsReset: true));
        PjWindow w = Unnamed(() => throw new InvalidOperationException("the helper is not needed"), [], nobody: false);
        w.Clock = () => now;
        w.Details = (_, _) => Task.FromResult(reset);
        w.Probe = _ => { asked++; return Task.FromResult(ControlResult.NotRunning); };
        w.ReadSettings = () => null;
        Poll(w);
        now += TimeSpan.FromMinutes(10);   // past the first minutes, when it asks often anyway
        Poll(w);
        asked = 0;
        now += TimeSpan.FromSeconds(5);
        Poll(w);
        Assert.Equal(0, asked);
        Wait(w.OpenSettingsAsync());
        Poll(w);
        asked = 0;
        now += TimeSpan.FromSeconds(5);
        Poll(w);
        Assert.Equal(1, asked);
        now += TimeSpan.FromMinutes(1);
        Poll(w);
        asked = 0;
        now += TimeSpan.FromSeconds(5);
        Poll(w);
        Assert.Equal(0, asked);            // and not for ever
        w.Close();
    });

    [Fact]
    public void TheProgressWindowOfARunThatWorkedGivesWayToSettings() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<string> did = [];
        PjWindow w = Unnamed(() => throw new InvalidOperationException("swapped below"), did);
        Looks.ShowOutOfSight(w);
        ProgressWindow? progress = null;
        ElevatedResult done = new(true, null, Undone: false);
        w.RunOpenSettings = _ =>
        {
            progress = new ProgressWindow("Puddle Jumper") { Owner = w };
            Looks.ShowOutOfSight(progress);
            progress.End(done, null, null);
            return Task.FromResult(new ElevatedOutcome(done, Declined: false));
        };
        w.ShowSettings = (_, _) => did.Add(progress!.IsVisible ? "over it" : "alone");
        Poll(w);
        Wait(w.OpenSettingsAsync());
        Assert.Equal(["read", "alone"], did);
        w.Close();
    });

    [Theory]
    [InlineData(ElevatedWhy.AnotherAccountHasSettings, false)]
    [InlineData(ElevatedWhy.None, true)]   // the others are worth another try
    [InlineData(ElevatedWhy.Busy, true)]
    [InlineData(ElevatedWhy.SettingsNotUsable, true)]
    public void OnlySettingsThatAnotherAccountHasAreNoLongerOffered(ElevatedWhy why, bool offered) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<string> did = [];
        PjWindow w = Unnamed(() => new ElevatedOutcome(new ElevatedResult(false, "It could not go ahead.", Undone: true, why), Declined: false), did);
        Poll(w);
        Wait(w.OpenSettingsAsync());
        Assert.Equal(["asked"], did);
        Poll(w);
        Assert.Equal(offered ? Visibility.Visible : Visibility.Collapsed, w.ASettings.Visibility);
        w.Close();
    });

    [Fact]
    public void WindowsPromptRefusedOpensNothingAndSaysSo() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<string> did = [];
        PjWindow w = Unnamed(() => new ElevatedOutcome(new ElevatedResult(false, "Nothing was changed.", Undone: true), Declined: true), did);
        Poll(w);
        Wait(w.OpenSettingsAsync());
        Assert.Equal(["asked"], did);
        Assert.Equal("Nothing was changed.", w.AHero.Line);
        Assert.Equal(Visibility.Visible, w.ASettings.Visibility);
        Assert.False(w.IsActing);
        w.Close();
    });

    [Theory]
    [InlineData(false, true)]   // nobody named, a standard account
    [InlineData(true, false)]   // an administrator, and somebody is named already
    public void NobodyElseIsOfferedSettingsOrAsked(bool administrator, bool nobody) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<string> did = [];
        PjWindow w = Unnamed(() => throw new InvalidOperationException("nothing is asked for this account"), did, administrator, nobody);
        Poll(w);
        Assert.Equal(Visibility.Collapsed, w.ASettings.Visibility);
        Wait(w.OpenSettingsAsync());
        Assert.Empty(did);
        w.Close();
    });

    /// <summary>After a reset any administrator may end the wait, also one who may not read the settings: the button opens them, and nothing is asked before they are saved.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AfterAResetEveryAdministratorsButtonOpensSettings(bool nobodyNamed) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        List<string> did = [];
        PjWindow w = Unnamed(() => throw new InvalidOperationException("nothing is asked before Save"), did, nobody: nobodyNamed);
        w.Probe = _ => Task.FromResult(ControlResult.Paused);
        w.Details = (_, _) => Task.FromResult(new ServiceDetails(Closed: true, NobodyNamed: nobodyNamed, Stop: new StopFound(true, SettingsReset: true)));
        w.ReadSettings = () => null;
        SnowflakeSettings? shown = null;
        w.ShowSettings = (settings, _) => shown = settings;
        Poll(w);
        Assert.Equal(("Settings were reset", PjWindow.OpenSettingsLabel), (w.AHero.Headline, w.AAction.Content));
        Assert.False(w.ABar.SettingsAsks);   // no shield where Windows does not ask
        Assert.Equal(Visibility.Visible, w.ASettings.Visibility);
        Click(w.AAction);
        Assert.True(Sta.Until(() => shown is not null));
        Assert.Equal(0, shown!.CapGB);
        w.Close();
    });

    /// <summary>What was counted is still there to see while sharing waits for a person, unless the count itself was lost.</summary>
    [Fact]
    public void AfterAResetTheFigureStaysAndAfterALostCountThereIsNone() => Sta.Run(() =>
    {
        PjWindow w = new(new ProxyStatus { HasShared = () => true });
        w.Apply(Reading(ProxyState.PausedByUser) with { Stop = new StopFound(true, SettingsReset: true) }, Taken);
        Assert.NotEmpty(w.ABar.Figure);
        w.Apply(Reading(ProxyState.PausedForLostTotals), Taken);
        Assert.Empty(w.ABar.Figure);
        w.Close();
    });

    /// <summary>"Starting up" has no button until sharing answers: the keyboard waits on the statement and goes on to the button when it comes, never to nothing.</summary>
    [Fact]
    public void AfterASlowStartTheKeyboardWaitsOnTheStatementAndGoesToTheButton() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        (PjWindow w, _) = Stopped((_, _) => Task.FromResult(ControlResult.Done));
        Looks.ShowOutOfSight(w);
        Poll(w);
        Assert.True(w.AAction.Focus());
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Looks.Settle(w);
        Assert.Equal(("Starting up", false), (w.AHero.Headline, w.AAction.IsVisible));
        Assert.Same(w.AHero.Statement, Looks.Focused(w));
        w.Apply(Reading(ProxyState.Running), DateTimeOffset.Now);
        Looks.Settle(w);
        Assert.Equal("Stop sharing", w.AAction.Content);
        Assert.Same(w.AAction, Looks.Focused(w));
        Assert.False(w.AHero.Alone);
        w.Close();
    });

    /// <summary>Back from the tray the statement is a stop for the keyboard only while there is no button.</summary>
    [Fact]
    public void BackOnScreenTheStatementIsNoStopBesideAButton() => Sta.Run(() =>
    {
        (PjWindow w, _) = Stopped((_, _) => Task.FromResult(ControlResult.Done));
        Looks.ShowOutOfSight(w);
        Poll(w);
        w.Hide();
        w.Show();
        Assert.False(w.AHero.Alone);
        w.Close();
    });

    // ---- the reason a run of the helper did not finish is kept in the main window ----

    /// <summary>Every sentence a Start sharing that did not finish can come back with: the helper's refusals, the runner's and the launcher's.</summary>
    public static TheoryData<string, bool> RealReasons()
    {
        TheoryData<string, bool> data = [];
        foreach (ElevatedWhy why in ElevatedReasons.All) { data.Add(ElevatedReasons.Say(why), true); }
        data.Add(ElevatedRunner.NotUnderstood, true);
        data.Add(ElevatedRunner.PutBack, true);
        data.Add(ElevatedRunner.PutBackButRepairs, false);
        data.Add(ElevatedRunner.Stopped, true);
        data.Add(ElevatedRunner.NotAllPutBack, false);
        data.Add(ElevatedRunner.StoppedNotAllPutBack, false);
        data.Add(ElevatedRunner.CouldNotGoAhead, true);
        data.Add(ElevatedRunner.CouldNotFinish, false);
        data.Add(ElevatedRunner.DidNotClose, true);
        data.Add(ElevatedRunner.DidNotClose, false);
        data.Add(ElevatedLauncher.NotProtected, true);
        data.Add(ElevatedLauncher.NotProtectedButInstalled, true);
        data.Add(ElevatedLauncher.NeedsAdministrator, true);
        data.Add(ElevatedLauncher.AdministratorProtection, true);   // #5
        data.Add(ElevatedLauncher.UnsupportedAccount, true);        // refused before Windows asks
        data.Add(ElevatedLauncher.RefusedAfterApproval, true);      // the helper ended before it was asked anything
        data.Add(ElevatedLauncher.DidNotStart, true);
        data.Add(ElevatedLauncher.CouldNotStart, true);
        data.Add(ElevatedLauncher.ApprovedByAnother, true);
        data.Add(ElevatedLauncher.NotTheHelper, true);
        data.Add(ElevatedLauncher.FileGone, true);
        data.Add(ElevatedLauncher.LostTouch, false);
        data.Add(ElevatedFlow.DidNotFinish, false);
        return data;
    }

    [Theory]
    [MemberData(nameof(RealReasons))]
    public void EveryFailureGetsAShortLineAndLearnMore(string reason, bool undone) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        var w = new PjWindow { Read = _ => Task.FromResult<SnowflakeReading?>(null), Probe = _ => Task.FromResult(ControlResult.NotInstalled), Settle = TimeSpan.Zero, RunPutRight = (_, _) => Task.FromResult(Failed(reason, undone)) };
        w.NoteNotInstalled();
        w.Apply(null, DateTimeOffset.Now);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Ready to start", w.AHero.Headline);
        Assert.InRange(Words(w.AHero.Line), 1, 8);                                     // a line
        ElevatedProgressModel progress = new();
        progress.End(Failed(reason, undone).Result);   // what the progress window said of the same run
        string consequence = undone ? ElevatedProgressModel.NothingChangedLine : ElevatedProgressModel.PartDoneLine;
        Assert.Equal(Words(progress.OnShow) <= 8 ? progress.OnShow : consequence, w.AHero.Line);   // the same line, or what is true of the PC when the line holds fewer words than that
        Assert.NotEmpty(w.AHero.About);
        if (w.AHero.Line == reason) { Assert.DoesNotContain(reason, w.AHero.Details, StringComparison.Ordinal); }   // a reason short enough to be the line is not said twice
        else { Assert.StartsWith(reason, w.AHero.Details, StringComparison.Ordinal); }   // the whole reason, first, where the person can read it again
        Assert.Contains(SnowflakeSummary.ReadyToStart.More, w.AHero.Details, StringComparison.Ordinal);   // and what Learn more says of the state is still there
        w.Close();
    });

    [Fact]
    public void TheReasonStaysAMinuteAfterProgressCloses() => Sta.Run(() =>
    {
        TaskCompletionSource closed = new();   // the progress window, which shows how the run ended, is still open
        string reason = ElevatedReasons.Say(ElevatedWhy.Busy);
        PjWindow w = ToPutRight(() => SharingProgramState.NeedsRepair, (_, _) => Task.FromResult(Failed(reason, undone: true)));
        w.ProgressClosed = () => closed.Task;
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(ElevatedProgressModel.NothingChangedLine, w.AHero.Line);
        w.Apply(null, DateTimeOffset.Now.AddMinutes(5));                                      // read for five minutes on the progress window
        Assert.Equal(ElevatedProgressModel.NothingChangedLine, w.AHero.Line);                 // and still here
        Assert.StartsWith(reason, w.AHero.Details, StringComparison.Ordinal);
        closed.SetResult();
        Assert.True(Sta.Until(() => w.NoteUntil != DateTimeOffset.MaxValue));            // the window hears of it on its own thread, and the minute starts
        w.Apply(null, DateTimeOffset.Now.AddSeconds(40));
        Assert.Equal(ElevatedProgressModel.NothingChangedLine, w.AHero.Line);                 // a minute from the close, so it can be read again
        Assert.StartsWith(reason, w.AHero.Details, StringComparison.Ordinal);
        w.Apply(null, DateTimeOffset.Now.AddMinutes(2));
        Assert.Equal(SnowflakeSummary.NeedsPuttingRight.Line, w.AHero.Line);             // then the state's own line
        Assert.DoesNotContain(reason, w.AHero.Details, StringComparison.Ordinal);        // and Learn more is the state's own again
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
        string reason = Sgc.Core.ElevatedRunner.NotAllPutBack;
        Assert.Contains(PuddleJumper.App.SupportReportFile.ButtonLabel + " from About", reason, StringComparison.OrdinalIgnoreCase);
        TaskCompletionSource closed = new();
        PjWindow w = ToPutRight(() => SharingProgramState.NeedsRepair, (_, _) => Task.FromResult(Failed(reason, undone: false)));
        w.ProgressClosed = () => closed.Task;
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        closed.SetResult();
        Assert.True(Sta.Until(() => w.NoteUntil != DateTimeOffset.MaxValue));
        w.Apply(null, DateTimeOffset.Now.AddSeconds(40));
        Assert.StartsWith(reason, w.AHero.Details, StringComparison.Ordinal);               // a minute from the close: the whole reason, with the way to the record in it
        w.Apply(null, DateTimeOffset.Now.AddMinutes(2));
        Assert.DoesNotContain(reason, w.AHero.Details, StringComparison.Ordinal);           // then it is gone from the window, as before
        Assert.Equal(Visibility.Visible, w.AAbout.Visibility);                               // and About, where the record is saved, is one press away
        Assert.True(w.AAbout.IsEnabled);
        Assert.Equal("About", System.Windows.Automation.AutomationProperties.GetName(w.AAbout));
        string about = System.IO.File.ReadAllText(Repo.File("src/PuddleJumper.App/AboutWindow.xaml"));
        Assert.Contains("Content=\"" + PuddleJumper.App.SupportReportFile.ButtonLabel + "…\"", about, StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void TheReasonGoesAtOnceWhenTheStateItWasAboutChanges() => Sta.Run(() =>
    {
        string reason = ElevatedReasons.Say(ElevatedWhy.ProxyBusy);
        PjWindow w = ToPutRight(() => SharingProgramState.NeedsRepair, (_, _) => Task.FromResult(Failed(reason, undone: true)));
        w.ProgressClosed = () => new TaskCompletionSource().Task;
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.StartsWith(reason, w.AHero.Details, StringComparison.Ordinal);
        w.Apply(Reading(), DateTimeOffset.Now);                                           // sharing came back on by itself
        Assert.Equal("Helping 3 people now", w.AHero.Headline);
        Assert.DoesNotContain(reason, w.AHero.Details, StringComparison.Ordinal);
        w.Close();
    });

    // ---- the tray's Start sharing (where something has to be put right first) reaches the helper, through the real forwarding ----

    [Fact]
    public void TrayPutRightReachesTheHelperThroughTheHost() => Sta.Run(() =>
    {
        int runs = 0;
        PjWindow w = ToPutRight(() => SharingProgramState.NeedsRepair, (_, _) => { runs++; return Task.FromResult(PutRightDone); });
        new MainWindowHost(w).PutRight();                                                 // what the shell calls for the tray's entry
        Assert.True(Sta.Until(() => runs == 1 && !w.IsActing));
        Assert.Equal(1, runs);
        w.Close();
    });

    [Fact]
    public void TrayHelpIsDistinctAndPutRightSaysWindowsAsks()
    {
        TrayCommand[] all = Enum.GetValues<TrayCommand>();
        Assert.Equal(all.Length, all.Select(PjTrayIcon.HelpFor).Distinct().Count());   // none falls through to another's (Close's) words
        Assert.Equal("Windows asks for your permission.", PjTrayIcon.HelpFor(TrayCommand.PutRight));
    }

    // ---- the sharing program is gone, or an antivirus stops it ----

    [Fact]
    public void AProgramPutBackByHandIsSeenAtTheNextPress() => Sta.Run(() =>
    {
        SharingProgramState state = SharingProgramState.Missing;
        PjWindow w = ToPutRight(() => state, (_, _) => Task.FromResult(new ElevatedOutcome(new ElevatedResult(false, null, true), Declined: true)));
        Assert.Equal(SnowflakeSummary.ProgramMissing.Headline, w.AHero.Headline);
        state = SharingProgramState.UpToDate;   // put back from the antivirus while the window stayed open
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Not running", w.AHero.Headline);
        Assert.Null(w.AAction.ContentTemplate);   // a plain Start does now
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
        Assert.NotEqual(SnowflakeSummary.NeedsPuttingRight.Line, w.AHero.Line);
        pass(TimeSpan.FromSeconds(31));   // the next time Windows is asked
        Poll(w);
        Assert.Equal(1, looks);   // nothing came or went: the program is not read again
        state = SharingProgramState.NotSetUp;
        presence = SharingProgramPresence.NoFolder;
        pass(TimeSpan.FromSeconds(31));   // the next time Windows is asked
        Poll(w);   // one refresh
        Assert.True(Sta.Until(() => w.AHero.Line == SnowflakeSummary.NeedsPuttingRight.Line));
        Assert.Equal(2, looks);
        Assert.Equal("Start sharing", w.AAction.Content);
        Assert.Equal(SwitchNotes.PutRightHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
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

    [Fact]
    public void UnreadableSettingsAreSaidWhileStopped() => Sta.Run(() =>
    {
        bool opened = false;
        (PjWindow w, _) = Stopped((_, _) => Task.FromResult(ControlResult.Done));
        w.ReadSharingProgram = _ => Task.FromResult(SharingProgramState.UpToDate);   // its folder is there: the file is what could not be read
        w.ReadSettings = () => null;
        w.ShowSettings = (_, _) => { opened = true; };
        Poll(w);
        Assert.True(Sta.Until(() => w.AHero.Headline != SnowflakeSummary.Looking.Headline));
        Wait(w.OpenSettingsAsync());
        Assert.False(opened);
        Assert.Equal(PjWindow.SettingsUnreadable, w.AHero.Line);
        w.Close();
    });

    [Fact]
    public void AStartWindowsCannotFindTheProgramForSaysSoAndOffersWhatFixesIt() => Sta.Run(() =>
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
                Assert.Equal("Start sharing", w.AAction.Content);
                Assert.Equal(SwitchNotes.PutRightHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));   // and it puts it back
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
                // it could not be told: what Windows found is said, and Start stays a plain one
                Assert.Equal(SnowflakeServiceControl.Sentence(ControlResult.ProgramMissing), w.AHero.Line);
                Assert.Equal(SwitchNotes.StartHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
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
        Assert.Equal(SwitchNotes.PutRightHelp, System.Windows.Automation.AutomationProperties.GetHelpText(w.AAction));
        w.Close();
    });

    [Fact]
    public void AStartAnAntivirusStoppedOffersWindowsSecurity() => Sta.Run(() =>
    {
        // Windows answered ERROR_VIRUS_INFECTED
        int opened = 0;
        (PjWindow w, Action<TimeSpan> pass) = Stopped((_, _) => Task.FromResult(ControlResult.ProgramBlocked));
        bool opens = false;
        w.OpenWindowsSecurity = () => { opened++; return opens; };
        Poll(w);
        Assert.Equal("Start sharing", w.AAction.Content);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing && w.AHero.Headline == SnowflakeSummary.ProgramBlocked.Headline));
        Assert.Equal(SnowflakeSummary.ProgramBlocked.Line, w.AHero.Line);   // the headline says it: the note does not say it again
        Assert.Equal(PjWindow.OpenSecurityLabel, w.AAction.Content);
        Assert.Equal(PjWindow.OpenSecurityLabel, System.Windows.Automation.AutomationProperties.GetName(w.AAction));
        Assert.Equal(SummaryLevel.Problem, w.AHero.Level);
        Click(w.AAction);
        Assert.Equal(1, opened);
        Assert.Equal((SnowflakeSummary.ProgramBlocked.Headline, "Windows Security did not open. Try again."), (w.AHero.Headline, w.AHero.Line));   // what to do stays on show, behind Learn more too
        Assert.Equal(PjWindow.OpenSecurityLabel, w.AAction.Content);
        opens = true;
        Click(w.AAction);
        Assert.Equal(2, opened);
        Assert.Equal((SnowflakeSummary.ProgramBlocked.Headline, "Allow it under history or quarantine."), (w.AHero.Headline, w.AHero.Line));   // where to look, now that it is open
        Assert.Equal((PjWindow.CheckAgainLabel, PjWindow.OpenSecurityLabel), (w.AAction.Content, w.ASecond.Content));   // and the look comes next
        Poll(w);
        Assert.Equal(PjWindow.CheckAgainLabel, w.AAction.Content);   // the next look at sharing leaves it so
        pass(UpdateNotice.SettleTime - TimeSpan.FromMilliseconds(1));
        Click(w.AAction);   // the second half of a double click on Open Windows Security, which stood here
        Assert.Equal((false, PjWindow.CheckAgainLabel, "Allow it under history or quarantine."), (w.IsActing, w.AAction.Content, w.AHero.Line));
        pass(TimeSpan.FromMilliseconds(1));
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal("Start sharing", w.AAction.Content);   // for once it is allowed
        Assert.NotEqual(SnowflakeSummary.ProgramBlocked.Headline, w.AHero.Headline);
        Assert.Equal("ms-settings:windowsdefender", PjWindow.WindowsSecurityAddress);
        w.Close();
    });

    /// <summary>Where this account can start nothing the button's place stays, the keyboard has the statement to stand on, and About is there.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithoutAButtonItsPlaceIsKeptAndTheKeyboardStartsOnTheStatement(bool approves) => Sta.Run(() =>
    {
        var w = new PjWindow(new ProxyStatus { AccountCanApprove = approves });
        Looks.ShowOutOfSight(w);
        w.NoteNotInstalled();
        w.Apply(null, Taken);
        Looks.Settle(w);
        Rect place = Box(w.AButtons, w);
        Assert.Equal(approves, w.AAction.IsVisible);
        Assert.Equal(!approves, w.AHero.Alone);
        Assert.Equal(approves, !Looks.TabStops(w).Contains(w.AHero.Statement!));
        Assert.True(w.AAbout.IsVisible && !w.ASettings.IsVisible && !w.AFigure.IsVisible);
        w.Apply(Reading(ProxyState.Running), Taken);   // and the button comes to the same place
        Looks.Settle(w);
        Assert.Equal(place, Box(w.AButtons, w));
        Assert.True(w.AAction.IsVisible);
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
        Assert.Equal(Visibility.Visible, w.ASecond.Visibility);
        Assert.Equal(PjWindow.CheckAgainLabel, w.ASecond.Content);
        Assert.True(w.ASecond.IsVisible);
        w.ApplyView(new ProxyView(null, SnowflakeSummary.Of(null), ControlAction.Start, Taken));   // any other state has no such button
        Looks.Settle(w);
        Assert.Equal(Visibility.Collapsed, w.ASecond.Visibility);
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
        Assert.Equal(Visibility.Visible, w.ASecond.Visibility);
        int readsBefore = reads, looksBefore = looks;
        Looks.ShowOutOfSight(w);
        Assert.True(w.ASecond.Focus());
        Click(w.ASecond);
        Assert.True(Sta.Until(() => !w.IsActing && w.AHero.Headline != SnowflakeSummary.ProgramBlocked.Headline));
        Assert.True(looks > looksBefore);   // it looked at the program again
        Assert.True(reads > readsBefore);   // and at what sharing says
        Assert.Equal("Start sharing", w.AAction.Content);   // for the person to try once more
        Assert.Equal(Visibility.Collapsed, w.ASecond.Visibility);
        Assert.Same(w.AAction, Looks.Focused(w));   // a key still held down on Check again does not press it (HeldEnterTests)
        Assert.True(w.AAction.IsEnabled);
        w.Close();
    });

    [Fact]
    public void CheckAgainLeavesTheKeyboardWhereThePersonPutItMeanwhile() => Sta.Run(() =>
    {
        TaskCompletionSource<SharingProgramState> look = new();
        bool wait = false;
        (PjWindow w, _) = Stopped((_, _) => Task.FromResult(ControlResult.ProgramBlocked));
        w.ReadSharingProgram = _ => wait ? look.Task : Task.FromResult(SharingProgramState.UpToDate);
        Poll(w);
        Click(w.AAction);
        Assert.True(Sta.Until(() => !w.IsActing && w.AHero.Headline == SnowflakeSummary.ProgramBlocked.Headline));
        Looks.ShowOutOfSight(w);
        Assert.True(w.ASecond.Focus());
        wait = true;
        Click(w.ASecond);
        Assert.True(w.IsActing);
        Assert.True(w.ASettings.Focus());
        look.SetResult(SharingProgramState.UpToDate);
        Assert.True(Sta.Until(() => !w.IsActing));
        Assert.Equal(Visibility.Collapsed, w.ASecond.Visibility);
        Assert.Same(w.ASettings, Looks.Focused(w));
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
        Click(w.ASecond);
        Assert.True(Sta.Until(() => !w.IsActing && w.AHero.Headline == SnowflakeSummary.ProgramMissing.Headline));
        Assert.Equal(Visibility.Collapsed, w.ASecond.Visibility);
        w.Close();
    });

    /// <summary>A window that knows of a newer Puddle Jumper, so its line is there.</summary>
    private static PjWindow WithNews(Func<SnowflakeReading> reading)
    {
        Sta.UseDispatcherContext();
        return new PjWindow(new ProxyStatus(), PjUpdates.Found())
        {
            Probe = _ => Task.FromResult(ControlResult.Done),
            Settle = TimeSpan.Zero,
            Read = _ => Task.FromResult<SnowflakeReading?>(reading()),
        };
    }

    [Fact]
    public void StopSharingKeepsItsPlaceWhileANewVersionIsOutAndAfterItIsPutAway() => Sta.Run(() =>
    {
        // DESIGN_SYSTEM.md section 5: a waiting update is a line in the strip with small buttons and never takes the button's place
        PjWindow w = WithNews(() => Reading());
        Style main = (Style)w.FindResource("Brand.Style.Button.Secondary"), small = (Style)w.FindResource("Brand.Style.Button.Small");
        try
        {
            for (int i = 0; i < 2; i++)   // a new reading keeps it so
            {
                w.Apply(Reading(), Taken);
                Assert.Same(main, w.AAction.Style);
                Assert.Same(small, w.AStrip.Line.First.Style);
                Assert.Same(small, w.AStrip.Line.Second.Style);
            }
            PjUpdates.Settle();
            Click(w.AStrip.Line.Second);
            Assert.Same(main, w.AAction.Style);
            Assert.Empty(w.Notice());
        }
        finally
        {
            w.Close();
        }
    });

    [Fact]
    public void WithTheNewVersionLineTheButtonFollowsTheStateAndTheKeyboardKeepsItsPlace() => Sta.Run(() =>
    {
        PjWindow w = WithNews(() => Reading());
        Style main = (Style)w.FindResource("Brand.Style.Button.Primary"), quiet = (Style)w.FindResource("Brand.Style.Button.Secondary");
        try
        {
            w.Apply(Reading(), Taken);
            Looks.ShowOutOfSight(w);
            FocusManager.SetFocusedElement(w, w.AStrip.Line.First);
            List<object> says = [];
            int seconds = 0;
            foreach (ProxyState state in new[] { ProxyState.Running, ProxyState.PausedByUser, ProxyState.PausedOnBattery, ProxyState.Running })
            {
                w.Apply(Reading(state), Taken.AddSeconds(seconds += 10));
                Assert.True(w.ShowsVersion());
                Assert.Same(state == ProxyState.PausedByUser ? main : quiet, w.AAction.Style);   // Start is blue, Stop is outlined
                Assert.True(w.AStrip.Line.First.IsFocused, $"{state}: the keyboard is not on the line's first link any more");
                says.Add(w.AAction.Content);
            }
            Assert.NotEqual(says[0], says[1]);
            Assert.Equal(says[0], says[3]);
            FocusManager.SetFocusedElement(w, w.AStrip.Line.Second);
            PjUpdates.Settle();
            Click(w.AStrip.Line.Second);
            Assert.Empty(w.Notice());
            Assert.True(w.AAction.IsFocused, "the keyboard is not on the button");   // an Enter still held down does not press it (HeldEnterTests)
        }
        finally
        {
            w.Close();
        }
    });

    public static TheoryData<string> EveryState() => Design.RealMainPicturesTests.States();

    [Theory]
    [MemberData(nameof(EveryState))]
    public void WithTheNewVersionLineOneButtonIsTheMainOneAndNoTwoSayTheSame(string name) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Design.MainMockState state = Design.MainMockState.All.Single(s => s.Name == name);
        for (int turn = 0; turn < 2; turn++)
        {
            bool before = turn == 0;   // the news can be there before the state, or come while it is on show
            UpdateStandIn update = PjUpdates.StandIn();
            if (before) { update.GoTo(UpdateStep.Found); }
            PjWindow w = Design.RealMainPicturesTests.Built(state, new ReleaseNews(update.Update));
            Looks.ShowOutOfSight(w);
            if (!before) { update.GoTo(UpdateStep.Found); }
            w.UpdateLayout();
            Assert.Equal(!w.AHero.Checking && state.Level != SummaryLevel.Problem, w.ShowsVersion());   // what is wrong is read first and alone
            object main = w.FindResource(ActionButton.MainStyleKey);
            Button[] shown = [.. Looks.Walk(w).OfType<Button>().Where(b => b.IsVisible && b.Content is string)];
            Button[] lead = [.. shown.Where(b => ReferenceEquals(b.Style, main))];
            if (state.Action is null or "Stop sharing") { Assert.Empty(lead); }   // nothing to press, or Stop sharing alone, which is outlined
            else { Assert.Same(w.AAction, Assert.Single(lead)); }
            Assert.Equal(shown.Length, shown.Select(b => (string)b.Content).Distinct().Count());
            w.Close();
        }
    });

    private static Rect Box(FrameworkElement e, Window w) => e.TransformToAncestor((Visual)VisualTreeHelper.GetChild(w, 0)).TransformBounds(new Rect(e.RenderSize));

    private static readonly string[] BarColours = ["TitleBar", "TitleBarSky", "TitleBarNotice"];

    private static string BarOf(Window w)
    {
        Color bar = ((SolidColorBrush)WindowBar.GetBar(w)!.Background).Color;
        return BarColours.Single(token => ((SolidColorBrush)w.FindResource("Brand." + token)).Color == bar);
    }

    /// <summary>The picture, then a notice over it, then a page with the picture gone.</summary>
    [Fact]
    public void TheTitleBarHasTheColourOfWhatTouchesIt() => Sta.Run(() =>
    {
        using IDisposable look = PjLooks.Force(BrandMode.Light);
        PjWindow w = WithNews(() => Reading());
        PjLooks.Dress(w, BrandMode.Light);
        w.AStrip.Follow(null);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AAction.IsVisible));
        Assert.True(Sta.Until(() => !w.AStrip.IsVisible));
        Looks.Settle(w);
        Assert.Equal("TitleBarSky", BarOf(w));
        w.ARoom.GivesWay = true;
        Looks.Settle(w);
        Assert.Equal("TitleBar", BarOf(w));
        w.Close();

        PjWindow news = WithNews(() => Reading());
        PjLooks.Dress(news, BrandMode.Light);
        Looks.ShowOutOfSight(news);
        Assert.True(Sta.Until(() => news.AAction.IsVisible && news.AStrip.ActualHeight > 0));
        Looks.Settle(news);
        Assert.Equal("TitleBarNotice", BarOf(news));
        news.Close();

        PuddleJumper.App.AboutWindow about = new(_ => null, System.IO.Path.GetTempPath());
        PjLooks.Dress(about, BrandMode.Light);
        Looks.ShowOutOfSight(about);
        (about.SizeToContent, about.Height) = (SizeToContent.Manual, 300);
        Looks.Settle(about);
        Assert.Equal(("TitleBarSky", false), (BarOf(about), WindowBar.GetScrolled(about)));
        about.ASafe.IsChecked = true;   // long enough for the whole band to scroll away
        Looks.Settle(about);
        Assert.True(about.AScroll.ScrollableHeight > about.ABanner.ActualHeight);
        about.AScroll.ScrollToBottom();
        Looks.Settle(about);
        Assert.Equal(("TitleBar", true), (BarOf(about), WindowBar.GetScrolled(about)));
        about.Close();
    });

    [Theory]
    [InlineData(100, BrandMode.Light)]
    [InlineData(150, BrandMode.Dark)]
    [InlineData(225, BrandMode.Light)]
    [InlineData(225, BrandMode.Dark)]
    [InlineData(100, BrandMode.HighContrast)]
    [InlineData(225, BrandMode.HighContrast)]
    public void TheNewVersionStripIsWholeAndMetBeforeTheStateAtEveryTextSize(int percent, BrandMode theme) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        using IDisposable look = PjLooks.Force(theme);
        PjWindow w = WithNews(() => Reading());
        PjLooks.Dress(w, theme);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AAction.IsVisible));
        Looks.Settle(w);
        string where = percent + "% " + theme + ": ";
        Size client = ((FrameworkElement)VisualTreeHelper.GetChild(w, 0)).RenderSize;
        Rect strip = Box(w.AStrip, w);
        Assert.True(strip.Top >= Box(WindowBar.GetBar(w)!, w).Bottom - 0.5 && strip.Bottom <= Box(w.ARoom, w).Top + 0.5, where + "the strip is not between the title bar and the picture");
        foreach (FrameworkElement e in new FrameworkElement[] { w.AStrip.Line.Text, w.AStrip.Line.First, w.AStrip.Line.Second })
        {
            Rect box = Box(e, w);
            Assert.True(box.Left >= -0.5 && box.Right <= client.Width + 0.5 && box.Top >= strip.Top - 0.5 && box.Bottom <= strip.Bottom + 0.5, where + e.Name + " is cut off (" + box + " in " + strip + ")");
        }
        Assert.True(w.AStrip.Line.Text.ActualHeight >= w.AStrip.Line.Text.FontSize, where + "the words are squeezed to nothing");
        Assert.Contains(w.AStrip.Line.First, Looks.TabStops(w).OfType<Button>());           // the keyboard can reach it
        List<IInputElement> order = Looks.TabStops(w);
        // the keyboard goes in the order the window shows: the strip's links, Learn more, the button, then the bar, and the title bar's own button last
        Assert.NotEmpty(w.AHero.About);
        int start = order.IndexOf(w.AStrip.Line.First);
        order = [.. order.Skip(start), .. order.Take(start)];   // from the strip on: the walk begins where the keyboard is, on the button
        int[] at = [order.IndexOf(w.AStrip.Line.First), order.IndexOf((IInputElement)w.AHero.Template.FindName("AMore", w.AHero)), order.IndexOf(w.AAction), order.IndexOf(w.AFigure), order.IndexOf(w.ASettings), order.IndexOf(w.AAbout)];
        Assert.True(at[0] >= 0 && at.SequenceEqual(at.Order()) && at.Distinct().Count() == at.Length, where + "the tab order is not the strip, Learn more, the button, the figure, Settings, About (places " + string.Join(", ", at) + ")");
        w.Close();
    });

    /// <summary>
    /// PuddleJumper#21: at the window's own size (420 x 376 at 100% text, bigger with bigger text) a person who opens it sees the note of a newer version without scrolling, in the state that is running and in the one with a warning (the
    /// headline that takes most room), and the button and the bar under it too.
    /// </summary>
    [Theory]
    [InlineData(100, false)]
    [InlineData(100, true)]
    [InlineData(150, false)]
    [InlineData(150, true)]
    public void TheNewVersionLineIsInViewWithoutScrolling(int percent, bool warning) => Sta.Run(() => PjLooks.Each(mode =>
    {
        using IDisposable size = TextScale.Force(percent);
        PjWindow w = WithNews(() => warning ? Reading() with { ClientsNow = 0, BrokerOk = false } : Reading());
        PjLooks.Dress(w, mode);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.AAction.IsVisible));
        Looks.Settle(w);
        string where = percent + "% " + (warning ? "warning" : "running") + ": ";
        if (percent == 100) { Assert.Equal(420, w.ActualWidth, 0.5); Assert.Equal(376, w.ActualHeight, 0.5); }   // the window's own size; with bigger text it opens bigger
        Rect client = new(((FrameworkElement)VisualTreeHelper.GetChild(w, 0)).RenderSize), line = Box(w.AStrip, w);
        Assert.True(w.ShowsVersion() && line.Height > 0 && client.Contains(line), where + $"the window is {w.ActualWidth:0}x{w.ActualHeight:0}, the new version's strip is at {line}");
        Assert.True(w.AScroll.ScrollableHeight < 1, where + $"what the window says scrolls by {w.AScroll.ScrollableHeight:0.0}");
        w.Close();
    }));
}
