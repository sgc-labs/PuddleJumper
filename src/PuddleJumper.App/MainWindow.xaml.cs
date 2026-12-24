// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App;

/// <summary>
/// The main window: what Puddle Jumper is doing, in a picture and in words, the state's one action, and today's figure, which leads to the others. It polls the local proxy every few seconds while on screen, and not while minimised or hidden.
/// </summary>
public partial class MainWindow : Window
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan NoteDuration = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan FailureNoteDuration = TimeSpan.FromMinutes(1);   // the reason something did not work stays long enough to be read, and read again, once the progress window is closed
    private static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ProbeWhileStopped = TimeSpan.FromSeconds(4);   // every poll in the first minutes: "Not running" must not outlast a service that has begun to start; after them the usual pace
    private static readonly TimeSpan CountsEvery = TimeSpan.FromSeconds(60);

    private readonly DispatcherTimer _timer = new() { Interval = PollInterval };
    private readonly CancellationToken _closed;
    private readonly ProxyStatus _status;
    private bool _asking;
    private bool _acting;
    private ControlAction _action;
    private string _note = string.Empty;
    private DateTimeOffset _probedAt = DateTimeOffset.MinValue;
    private DateTimeOffset _noteUntil = DateTimeOffset.MinValue;

    /// <summary>Creates the window with a status of its own, and shows "looking" until the first answer.</summary>
    public MainWindow()
        : this(new ProxyStatus())
    {
    }

    /// <summary>Creates the window on a status the tray shares, so the two never disagree.</summary>
    /// <param name="status">What is known about the proxy between readings.</param>
    public MainWindow(ProxyStatus status)
        : this(status, new ReleaseNews())
    {
    }

    /// <summary>Creates the window on the tray's shared status and the app's news of a newer version.</summary>
    internal MainWindow(ProxyStatus status, ReleaseNews news)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(news);
        _status = status;
        News = news;
        BrandWindow.Prepare(this);   // a window with no application look (a test) wears one of its own
        MainNotice notice = new(News, () => OpenDownloadPage(), Do);   // let go of as the window closes
        _notice = notice;   // before anything is shown: Learn more asks it what waits
        InitializeComponent();
        WindowBar.Give(this, PuddleJumperMark.Image, over: BarOver.Picture);
        APicture.Craft = PuddleJumperCraft.Draw;
        AutomationProperties.SetAutomationId(AHero.Statement!, nameof(AHero));   // the installer test finds the statement by it
        AskYesNo = AskInWindow;
        RunPutRight = PutRightWithHelper;
        RunOpenSettings = OpenSettingsWithHelper;
        OfferNewVersion = () => ConfirmWindow.Ask(AppName, this, ConfirmWords.OpenNewVersion);
        ShowSettings = ShowSettingsWindow;
        ShowAbout = ShowAboutWindow;
        ShowConnections = OpenConnections;
        ProgressClosed = WhenProgressClosed;
        CancellationTokenSource cancel = new();
        _closed = cancel.Token;
        ScrollAccess.KeyboardReachable(AScroll, "Status, scrolling text");
        ShowSummary(SnowflakeSummary.Looking, SnowflakeSummary.Looking.Line);   // until the first answer it is looking, not "not running"
        _timer.Tick += async (_, _) => await AskAsync();
        IsVisibleChanged += (_, _) => { Resume(); NoteSeen(); };
        StateChanged += (_, _) => Resume();
        _notice.Changed += (_, _) => { ShowMore(); NoteSeen(); };
        AStrip.KeyboardLeft += (_, _) => FocusAfterItsButton();
        AStrip.Follow(_notice);
        ShowButtons();
        Loaded += (_, _) => KeepFocus(actionHadFocus: false, settingsHadFocus: false);
        Closed += (_, _) =>
        {
            AStrip.Follow(null);
            notice.Dispose();   // a download goes on without the window
            _timer.Stop();
            cancel.Cancel();
            cancel.Dispose();
        };
    }

    private readonly MainNotice _notice;
    private bool _focused;
    private ProxyView? _shown;
    private bool _wasWatching;   // the window was on screen, then hidden or minimised

    /// <summary>
    /// Refuses to close while a progress window is up over this window or Settings, since closing would hide that run's result with it.
    /// App shutdown still closes it.
    /// </summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (ProgressIsUp(this)) { e.Cancel = true; return; }   // before the tray hides it
        base.OnClosing(e);
    }

    private static bool ProgressIsUp(Window w) => ProgressIn(w) is not null;

    /// <summary>The progress window on screen over <paramref name="w"/> or over a window it owns (Settings), or null.</summary>
    private static ProgressWindow? ProgressIn(Window w)
    {
        foreach (Window owned in w.OwnedWindows.OfType<Window>().Where(o => o.IsVisible).Reverse())
        {
            ProgressWindow? progress = owned as ProgressWindow ?? ProgressIn(owned);
            if (progress is not null) { return progress; }
        }
        return null;
    }

    /// <summary>
    /// Brings a helper run's progress window forward and returns true when one is up over this window or Settings.
    /// The tray's Start sharing (where something has to be put right first), Settings and About reach this window without its buttons, which the progress window holds off,
    /// so each calls this first and does nothing else when it returns true.
    /// That prevents a second run (and a second permission question) and any window that could switch the run off under itself.
    /// </summary>
    internal bool BringProgressForward()
    {
        if (ProgressIn(this) is not { } progress) { return false; }
        if (progress.WindowState == WindowState.Minimized) { progress.WindowState = WindowState.Normal; }
        _ = progress.Activate();
        return true;
    }

    /// <summary>The bar's Settings and About, which are there once the bar is drawn; for the keyboard, and for a test.</summary>
    internal Button ASettings => BarLink("ASettings");

    /// <inheritdoc cref="ASettings" />
    internal Button AAbout => BarLink("AAbout");

    /// <summary>Today's figure in the bar, which opens Connections.</summary>
    internal Button AFigure => BarLink("AFigure");

    private Button BarLink(string name)
    {
        _ = ABar.ApplyTemplate();
        return (Button)ABar.Template.FindName(name, ABar);
    }

    /// <summary>Shows a reading (or, when null, that the proxy did not answer). The time is when it was taken.</summary>
    internal void Apply(SnowflakeReading? reading, DateTimeOffset taken) => ApplyView(_status.Show(reading, taken));

    internal void ApplyView(ProxyView view)
    {
        ProxyView? before = _shown;
        _shown = view;
        SnowflakeReading? reading = view.Reading;
        SnowflakeSummary summary = view.Summary;
        DateTimeOffset taken = view.Taken;
        _action = view.Action;
        // A note on a button press stays a few seconds so it can be read, but only while the level and the button are unchanged.
        // Once either changes, the note is no longer true and goes at once.
        bool noted = _note.Length > 0 && taken < _noteUntil && summary.Level == _noteLevel && view.Action == _noteAction;
        bool noteEnded = _note.Length > 0 && !noted;
        if (noteEnded) { _note = string.Empty; _noteMore = string.Empty; _noteUntil = DateTimeOffset.MinValue; }
        // The line going back to the state's own, with the state itself unchanged, is not news: the screen reader was told the note, and the state before it.
        bool quiet = noteEnded && AHero.Level == summary.Level && AHero.Headline == summary.Headline;
        ShowSummary(summary, noted ? _note : summary.Line, quiet, noted ? _noteMore : string.Empty);
        ShowPicture(before, view);
        ConnectionNumbers numbers = ConnectionNumbers.Of(view, CountsOn);
        ShowToday(numbers);
        _connections?.Apply(numbers);
        _notice.Follow(summary);
        bool actionHadFocus = AAction.IsKeyboardFocused || ASecond.IsKeyboardFocused;
        ShowButtons();
        bool settingsHadFocus = ASettings.IsKeyboardFocused;
        ABar.HasSettings = summary.OffersSettings;   // nothing to change before it is set up, nor while it is still checking whether it is (the tray's menu has no Settings then either)
        ABar.SettingsAsks = summary.SettingsAskFirst;
        AutomationProperties.SetHelpText(ASettings, summary.SettingsAskFirst ? SwitchNotes.PutRightHelp : string.Empty);
        KeepFocus(actionHadFocus, settingsHadFocus);   // last: only once every button is there or gone is it known where the keyboard can go
    }

    /// <summary>
    /// True while the proxy counts connections by country (it has a country list it can read); countries are shown only then.
    /// Read again about once a minute and after Settings closes.
    /// </summary>
    internal bool CountsOn { get; set; }

    /// <summary>Whether the proxy counts by country, read from its settings file and the start of its two lists (a few KB); a test swaps it.</summary>
    internal Func<bool> ReadCountsOn { get; set; } = () =>
    {
        if (TestReadCountsOn is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.CountsOn);
        try
        {
            SnowflakeSettings? settings = ReadSettingsFile();
            return settings is not null && GeoIpReport.Read(new ProxyLists(), SnowflakeProxy.RootPath, settings, available: null, DateTime.UtcNow).CountsOn;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return false;   // not known: nothing is shown rather than a guess
        }
    };

    /// <summary>Test override for <see cref="ReadCountsOn"/> in every window unless a test sets its own; null in the app.</summary>
    internal static Func<bool>? TestReadCountsOn { get; set; }

    private DateTimeOffset _countsAt = DateTimeOffset.MinValue;

    /// <summary>Shows the state in the hero and behind Learn more.</summary>
    /// <param name="line">The summary's own line, or a note on a button press.</param>
    /// <param name="quiet">True when the line only returns to the state's own, so a screen reader is not told again.</param>
    /// <param name="why">A note's longer reason, shown behind Learn more before the state's own, or empty.</param>
    private void ShowSummary(SnowflakeSummary summary, string line, bool quiet = false, string why = "")
    {
        AHero.Level = summary.Level;
        // While checking, the hero shows the shape-less ring (DESIGN_SYSTEM section 12) and a screen reader hears "Checking",
        // not the ring's words ("Not helping right now"), which would be a claim.
        AHero.Checking = summary.IsLooking;
        // Nor are they known to be true of sharing that is on and tells this account no more: the headline is all that is known.
        bool working = _shown?.Reading is { State: ProxyState.Running };   // "Working, with a warning" is said only of sharing that is
        AHero.Status = summary.IsLooking ? CheckingStatus : summary.IsOnElsewhere || (summary.Level == SummaryLevel.Warning && !working) ? summary.Headline : string.Empty;
        if (quiet) { AHero.SetLineQuietly(line); }
        else { AHero.Line = line; }
        AHero.Headline = summary.Headline;   // last: the hero tells a screen reader about each change, and the headline is what it should end on
        _why = why;
        ShowMore();
    }

    private string _why = string.Empty;   // what a note adds to Learn more while it stays

    /// <summary>
    /// What Learn more opens: what a note adds, the state's reason and what to do about it, and a new version that the strip does not say while something is wrong. It stays
    /// open while there is something to say.
    /// </summary>
    private void ShowMore()
    {
        SnowflakeSummary summary = _shown?.Summary ?? SnowflakeSummary.Looking;
        string waiting = _notice.Waiting.Length == 0 || summary.IsLooking ? string.Empty : _notice.Waiting + " " + FromAbout;
        string more = string.Join(Environment.NewLine + Environment.NewLine, new[] { _why, summary.More, waiting }.Where(part => part.Length > 0));
        AHero.About = more.Length == 0 ? string.Empty : summary.About;
        AHero.Details = more;
    }

    /// <summary>Where a new version is while the strip does not offer it.</summary>
    internal const string FromAbout = "Get it from About.";

    /// <summary>
    /// The picture of the state: the craft comes through while people are helped, stands by the lit ring while nobody has come yet, and by the dark ring in every other state,
    /// offline and blocked among them. What the window opened on is there at once. The first time people come through after sharing was off is the app's one signature
    /// moment (DESIGN_SYSTEM.md section 9.3); people who come and go after that only fade.
    /// </summary>
    private void ShowPicture(ProxyView? before, ProxyView now)
    {
        RingState state = PictureOf(now);
        if (!now.Summary.IsLooking && now.Reading is not { State: ProxyState.Running }) { APicture.Signature = true; }   // off, not only a server that does not answer
        if (before is null or { Summary.IsLooking: true })
        {
            APicture.Put(state);
            if (state != RingState.Off) { APicture.Signature = false; }   // it was on before the window looked
            return;
        }
        APicture.State = state;
        if (state == RingState.On) { APicture.Signature = false; }
    }

    /// <summary>What the picture shows for a state.</summary>
    internal static RingState PictureOf(ProxyView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view.Reading is not { State: ProxyState.Running } reading || view.Summary.Fix is not null) { return RingState.Off; }
        return reading.ClientsNow > 0 ? RingState.On : view.Summary.Level == SummaryLevel.Good ? RingState.Lit : RingState.Off;
    }

    /// <summary>Shows today's figure in the bar, or none while there is none (the numbers of a proxy that did not answer would be a guess).</summary>
    private void ShowToday(ConnectionNumbers numbers)
    {
        string number = numbers.Figures?[0].Number ?? string.Empty;
        ABar.FigureWords = number == "1" ? "connection today" : "connections today";
        ABar.Figure = number;
    }

    /// <summary>Puts a figure into its tile, here and in Connections.</summary>
    internal static void Fill(StatTile tile, SnowflakeSummary.Figure figure)
    {
        tile.Header = figure.Label;
        tile.Content = figure.Number;
        tile.Detail = figure.Detail;
        AutomationProperties.SetName(tile, figure.Spoken);   // "5 connections today, 350 KB data used": the number and its unit are one phrase
    }

    /// <summary>
    /// Keeps the keyboard somewhere useful when what it was on is gone: on the button, or on the statement while there is no button. The first time there is a button,
    /// and the keyboard is on the statement or nowhere, it goes to the button, so Enter or Space presses it.
    /// </summary>
    private void KeepFocus(bool actionHadFocus, bool settingsHadFocus)
    {
        bool onStatement = AHero.Statement is { IsKeyboardFocused: true }, ready = _main is not null && AAction.IsEnabled;
        AHero.Alone = _main is null || (onStatement && !ready);   // not from what is drawn: a window coming back on screen is asked before its parts are visible
        if (onStatement && ready)
        {
            _focused = true;
            _ = AAction.Focus();
            return;
        }
        if ((actionHadFocus && _main is null) || (settingsHadFocus && !ASettings.IsVisible))
        {
            FocusAfterItsButton();
            return;
        }
        if (AHero.Alone && FocusManager.GetFocusedElement(this) is null) { _ = AHero.Statement?.Focus(); }   // with nothing to press yet, the keyboard starts on what the window says
        if (_focused || !ready || !AAction.IsVisible) { return; }
        _focused = true;   // once: never take the focus from where the person has since put it
        if (Keyboard.FocusedElement is null || Keyboard.FocusedElement == this) { _ = AAction.Focus(); }
    }

    /// <summary>A button of the window: its words, what a screen reader adds, and what a press does.</summary>
    /// <param name="Label">The words, which are its name too.</param>
    /// <param name="Help">What the press does, where the words do not say it.</param>
    /// <param name="Does">What the press does, or <see cref="ControlAction.None"/> where it opens a page of Windows'.</param>
    /// <param name="Page">That page.</param>
    private sealed record Offer(string Label, string Help, ControlAction Does, NoticeAction Page = NoticeAction.None);

    private Offer? _main, _second;

    /// <summary>
    /// The state's buttons. Where the state needs something put right in Windows, the button for that leads and Stop sharing stands before it. Windows Security and Check
    /// again change places once Windows Security was opened.
    /// </summary>
    private static (Offer? Main, Offer? Second) Offers(ProxyView? view)
    {
        if (view is null) { return (null, null); }
        Offer? main = Of(view.Action);
        return view.Action switch
        {
            ControlAction.OpenSecurity => (main, Of(ControlAction.CheckAgain)),
            ControlAction.CheckAgain => (main, Of(ControlAction.OpenSecurity)),
            _ when view.Summary.Fix is { } page && page != NoticeAction.WindowsSecurity && NoticeRules.PcButton(page) is { } button => (new(button.Label, button.Help, ControlAction.None, page), main),
            _ => (main, null),
        };

        static Offer? Of(ControlAction action) => action switch
        {
            ControlAction.None => null,
            ControlAction.Stop => new(TrayModel.StopSharing, SwitchNotes.StopHelp, action),
            ControlAction.PutRight => new(TrayModel.StartSharing, SwitchNotes.PutRightHelp, action),
            ControlAction.GetUpdate => new(RefusalFixes.InstallAgain.ButtonText, DownloadPageHelp, action),
            ControlAction.OpenSecurity => new(OpenSecurityLabel, string.Empty, action),
            ControlAction.CheckAgain => new(CheckAgainLabel, string.Empty, action),
            ControlAction.OpenSettings => new(OpenSettingsLabel, string.Empty, action),
            _ => new(TrayModel.StartSharing, SwitchNotes.StartHelp, action),
        };
    }

    /// <summary>
    /// Shows the state's buttons. One leads (<c>DESIGN_SYSTEM.md</c> section 5), but for Stop sharing alone, which is outlined: stopping is never the loudest thing here. The
    /// button's place is kept while there is none.
    /// </summary>
    private void ShowButtons()
    {
        (_main, _second) = Offers(_shown);
        if (_main is { } main)
        {
            Put(AAction, main);
            ActionButton.Dress(AAction, removes: false, asksForPermission: main.Does == ControlAction.PutRight, givesWay: main.Does == ControlAction.Stop);
        }
        if (_second is { } second) { Put(ASecond, second); }
        AAction.IsEnabled = ASecond.IsEnabled = !_acting;
        AAction.Visibility = _main is null ? Visibility.Hidden : Visibility.Visible;
        ASecond.Visibility = _second is null ? Visibility.Collapsed : Visibility.Visible;

        static void Put(Button button, Offer offer)
        {
            button.Content = offer.Label;
            AutomationProperties.SetName(button, offer.Label);
            AutomationProperties.SetHelpText(button, offer.Help);
        }
    }

    /// <summary>The button that opens Settings after a reset.</summary>
    internal const string OpenSettingsLabel = "Open Settings";

    private async void OnAction(object sender, RoutedEventArgs e) => await PressedAsync(_main);

    private async void OnSecond(object sender, RoutedEventArgs e) => await PressedAsync(_second);

    private async Task PressedAsync(Offer? offer)
    {
        if (_acting || offer is null) { return; }
        if (offer.Page != NoticeAction.None) { Do(offer.Page); return; }
        switch (offer.Does)
        {
            case ControlAction.GetUpdate: OpenDownloadPage(); return;
            case ControlAction.OpenSecurity: OpenSecurityPressed(); return;
            case ControlAction.CheckAgain:
                TimeSpan since = Clock() - _securityOpened;
                if (since >= TimeSpan.Zero && since < SecondPress) { return; }   // the second half of a double click on Open Windows Security
                await CheckAgainAsync();
                return;
            case ControlAction.OpenSettings: await OpenSettingsAsync(); return;
            case ControlAction.PutRight: await PutRightAsync(); return;
            default: await SwitchAsync(offer.Does); return;
        }
    }

    /// <summary>Start sharing or Stop sharing, where Windows asks nothing.</summary>
    private Task SwitchAsync(ControlAction action) => PressAsync(async press =>
    {
        if (action == ControlAction.Start)
        {
            if (!await TorAgreedAsync(asksForPermission: false)) { Note(NothingChanged); return; }
            press.Starting();
        }
        ControlResult result = await RunAction(action, _closed);
        await TakeAsync(result, action, press);
        Note(HeroSays(result) ? string.Empty : SnowflakeServiceControl.Sentence(result, action));
        await Task.Delay(Settle, _closed);   // the service takes a moment to change what its page says
        await AskAsync(waitIfBusy: true);
        if (result == ControlResult.DidNotStart && _note.Length == 0 && !HeroSays(result)) { Note(SnowflakeServiceControl.Sentence(result, action)); }   // the look gave the reason, as a new state, and took the note with the old one: it stands in the new state's line first
    }, _ => Note(SnowflakeServiceControl.Sentence(ControlResult.Failed)));

    /// <summary>
    /// Start sharing where something has to be put right first: Windows asks for permission once, the helper puts sharing right and leaves it stopped, then it is started as
    /// any Start is, all behind one progress window. A no, a declined prompt or a failed run starts nothing.
    /// </summary>
    private async Task PutRightAsync()
    {
        Helper helper = Helper.NotAsked;
        await PressAsync(async press =>
        {
            if (await StopIfReplacedAsync()) { return; }   // nothing is started that the helper of this copy could not finish
            if (!await TorAgreedAsync(asksForPermission: true)) { Note(NothingChanged); return; }
            helper = Helper.Asked;
            ControlResult? started = null;
            ElevatedOutcome outcome = await RunPutRight(async cancel =>
            {
                _ = _status.NoteProgram(SharingProgramState.UpToDate);   // the helper is done, so this version's program is in use, and its folder may now be closed to this account: no later look would say so
                press.Starting();
                ControlResult result = await RunAction(ControlAction.Start, cancel);
                started = result;
                return result;
            }, _closed);
            helper = Helper.Answered;
            if (started is { } answer) { await TakeAsync(answer, ControlAction.Start, press); }
            else { await LookAgainAtSharingAsync(); }   // looked at again, not assumed: a run cut short may have changed what is there
            NoteHowItEnded(outcome);
            _probedAt = DateTimeOffset.MinValue;   // whatever it came to, Windows is asked at once
            await Task.Delay(Settle, _closed);
            await AskAsync(waitIfBusy: true);
        }, _ => NoteFailedBefore(helper));
    }

    /// <summary>What a press has shown so far: "Starting up" from the moment it starts sharing, taken back unless Windows accepts it.</summary>
    private sealed class Press(MainWindow window)
    {
        private readonly ProxyView? _before = window._shown;
        private bool _starting;

        /// <summary>Shows "Starting up" from the press itself: Windows' answer and the wait after it take a few seconds, while the service is already starting.</summary>
        internal void Starting()
        {
            _starting = true;
            window.ApplyView(window._status.NoteStartPressed(window.Clock()));
        }

        /// <summary>Windows took the start.</summary>
        internal void Accepted()
        {
            _starting = false;
            window.StartAccepted(window.Clock());   // the clock the press was noted by
        }

        /// <summary>Drops "Starting up" if it is still said. A window that is closed meanwhile shows nothing, and only the tray is told.</summary>
        internal void End(bool closed = false)
        {
            if (!_starting) { return; }
            _starting = false;
            if (closed) { window._status.NoteStartNotAccepted(); }
            else { window.NotStarted(_before); }
        }
    }

    /// <summary>One press at a time: the button is off while <paramref name="work"/> runs, nothing it throws goes unhandled, and the keyboard stays on the window's button.</summary>
    private async Task PressAsync(Func<Press, Task> work, Action<Exception> failed)
    {
        _acting = true;
        bool hadFocus = AAction.IsKeyboardFocused || ASecond.IsKeyboardFocused;
        AAction.IsEnabled = ASecond.IsEnabled = false;
        _presses++;
        Press press = new(this);
        try { await work(press); }
        catch (OperationCanceledException) when (_closed.IsCancellationRequested)
        {
            // the window was closed while it worked
        }
        catch (Exception e)
        {
            press.End();
            failed(e);   // never an unhandled exception from a button
        }
        finally
        {
            press.End(closed: true);   // the tray is not left saying "Starting up" for a press nobody saw end
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                AAction.IsEnabled = ASecond.IsEnabled = true;
                hadFocus |= AHero.Statement is { IsKeyboardFocused: true };
                AHero.Alone = _main is null;
                if (hadFocus) { RefusalFixes.FocusAfterProgress(this, () => _main is null ? AHero.Statement! : AAction); }   // a disabled button loses the keyboard focus: it goes to the button there is now, or to the statement, once a progress window is closed
            }
        }
    }

    /// <summary>Tells the status what Windows answered to a Start or a Stop.</summary>
    private async Task TakeAsync(ControlResult result, ControlAction action, Press press)
    {
        bool first = !_status.HasStarted();
        if (action == ControlAction.Start && result is ControlResult.Done or ControlResult.Changing)   // Changing: taken, and still on its way on a slow PC
        {
            press.Accepted();
            if (first) { _ = SignInStart.TurnOnAfterFirstStart(); }   // the app is in the tray after a restart too; Settings turns it off
            return;
        }
        press.End();
        switch (result)
        {
            case ControlResult.Done: _status.NoteStopDone(Clock()); break;   // a silent service then says "Stopped", until Windows says otherwise
            case ControlResult.NotInstalled: _status.NoteNotInstalled(); break;
            case ControlResult.SwitchedOff: _status.NoteSwitchedOff(); break;
            case ControlResult.ProgramMissing: await LookAgainAtSharingAsync(); break;   // whether the one that comes with the app can be put back
            case ControlResult.ProgramBlocked: ShowProgramBlocked(); break;   // an antivirus would not let it run, and the window offers Windows Security
            case ControlResult.DidNotStart when _status.NoteDidNotStart(Clock()) is { } view: ApplyView(view); break;   // said until the next press
            default: break;
        }
    }

    /// <summary>Whether the hero itself says what a press came to, so that no note is needed: sharing missing, switched off, not started, its program gone, or blocked.</summary>
    private bool HeroSays(ControlResult result) => result is ControlResult.NotInstalled or ControlResult.SwitchedOff
        || (result == ControlResult.DidNotStart && _shown?.Summary.Headline == SnowflakeSummary.DidNotStart.Headline)
        || (result == ControlResult.ProgramMissing && _status.IsProgramMissing)
        || (result == ControlResult.ProgramBlocked && _shown?.Action == ControlAction.OpenSecurity);

    /// <summary>
    /// Asks whether to go ahead beside Tor, the first time sharing is started from this Windows account; true when there is no Tor here, or the person says yes.
    /// </summary>
    private async Task<bool> TorAgreedAsync(bool asksForPermission)
    {
        if (_status.HasStarted()) { return true; }
        string? warning = await Task.Run(CheckTor, _closed);   // reads the registry and Tor's settings: never on the window's thread
        return warning is null || AskYesNo(ConfirmWords.TorOnThisPc(warning, asksForPermission));
    }

    /// <summary>Tells whether an upgrade replaced this copy while it was open; a test swaps it.</summary>
    internal IProgramReplaced ProgramCheck { get; set; } = ThisProgram.Check;

    /// <summary>Asks, in an app window, whether to open the new version (the one button that fixes it); true for yes. A test swaps it.</summary>
    internal Func<bool> OfferNewVersion { get; set; } = null!;

    /// <summary>What a yes does: opens the installed copy and ends this one. A test swaps it.</summary>
    internal Action OpenNewVersion { get; set; } = UpdatedWhileOpen.OpenNew;

    /// <summary>
    /// True when an upgrade replaced this copy while it was open; it then says so and offers the new version.
    /// A replaced copy cannot start the helper, so no change starts and no permission prompt is shown for nothing.
    /// The check runs off the UI thread, and a failed check counts as not replaced.
    /// </summary>
    private async Task<bool> StopIfReplacedAsync()
    {
        bool replaced;
        try { replaced = await ProgramCheck.HasBeenReplacedAsync(); }
        catch (Exception e) when (e is not OutOfMemoryException) { replaced = false; }
        if (!replaced) { return false; }
        Note("Nothing was changed.");
        if (OfferNewVersion()) { OpenNewVersion(); }
        return true;
    }

    /// <summary>What <see cref="ControlAction.PutRight"/> does: the helper puts sharing right, then what it is given starts it. A test swaps it for one that touches nothing.</summary>
    internal Func<Func<CancellationToken, Task<ControlResult>>, CancellationToken, Task<ElevatedOutcome>> RunPutRight { get; set; } = null!;

    private Task<ElevatedOutcome> PutRightWithHelper(Func<CancellationToken, Task<ControlResult>> start, CancellationToken cancel)
    {
        string helper = System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeInstall.OperationName, PutRightArguments(RealPc.UserSid()), cancel, RefusalFixes.StartSharing, start, _status.WaitsForSettings);
    }

    /// <summary>What the helper is told: the account the app runs as, which sees the numbers if no account does yet.</summary>
    internal static Dictionary<string, JsonElement> PutRightArguments(string userSid) => new() { ["userSid"] = JsonSerializer.SerializeToElement(userSid) };

    /// <summary>The name on the progress window and the questions the app asks.</summary>
    internal const string AppName = "Puddle Jumper";

    /// <summary>The warning to show before sharing beside Tor, or null; the real one reads this PC. A test swaps it.</summary>
    internal Func<string?> CheckTor { get; set; } = () =>
    {
        if (TestCheckTor is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.TorServices);
        return CheckTorOn(() => new WindowsPcInventory().TorServices());
    };

    /// <summary>Test override for <see cref="CheckTor"/> in every window unless a test sets its own; null in the app.</summary>
    internal static Func<string?>? TestCheckTor { get; set; }

    /// <summary>
    /// The warning for the Tor services found, or null for none. When the services cannot be read it returns <see cref="TorOnPc.CouldNotCheckWarning"/>, not null:
    /// what could not be looked at is said, not passed over.
    /// </summary>
    internal static string? CheckTorOn(Func<IReadOnlyList<TorService>> services)
    {
        ArgumentNullException.ThrowIfNull(services);
        try { return TorOnPc.Warning(services()); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return TorOnPc.CouldNotCheckWarning;
        }
    }

    /// <summary>Asks a yes-or-no question in an app window (the keyboard is on the no button); a test swaps it.</summary>
    internal Func<ConfirmCopy, bool> AskYesNo { get; set; } = null!;

    private bool AskInWindow(ConfirmCopy copy) => ConfirmWindow.Ask(AppName, this, copy);

    /// <summary>Whether the proxy's service exists; the real one asks Windows. A test swaps it.</summary>
    internal Func<CancellationToken, Task<ControlResult>> Probe { get; set; } = cancel =>
    {
        if (TestProbe is { } fake) { return fake(cancel); }
        RealPc.Counts.Reached(RealPcSeam.ServiceProbe);
        return SnowflakeServiceControl.ProbeAsync(cancel: cancel);
    };

    /// <summary>
    /// Test override for <see cref="Probe"/> and <see cref="Read"/> in every window unless a test sets its own; null in the app.
    /// Test start-up sets them to a PC with no sharing set up, so no test depends on the PC it runs on.
    /// </summary>
    internal static Func<CancellationToken, Task<ControlResult>>? TestProbe { get; set; }

    /// <summary>What more there is to know about the service in the state <see cref="Probe"/> found: switched off, about to start, stopped by a person, closed to this account. A test swaps it.</summary>
    internal Func<ControlResult, CancellationToken, Task<ServiceDetails>> Details { get; set; } = (probed, cancel) =>
    {
        if (TestDetails is { } fake) { return fake(probed, cancel); }
        RealPc.Counts.Reached(RealPcSeam.ServiceProbe);
        return SnowflakeServiceControl.DetailsAsync(probed, cancel);
    };

    /// <summary>See <see cref="TestProbe"/>.</summary>
    internal static Func<ControlResult, CancellationToken, Task<ServiceDetails>>? TestDetails { get; set; }

    /// <summary>See <see cref="TestProbe"/>.</summary>
    internal static Func<CancellationToken, Task<SnowflakeReading?>>? TestRead { get; set; }

    private async void OnSettings(object? sender, EventArgs e) => await OpenSettingsAsync();

    // another press or the tray may have got in while Settings waited for an answer
    private bool TakenWhileAsking() => _acting || _settingsOpen || _closed.IsCancellationRequested || BringProgressForward();

    /// <summary>
    /// Opens Settings from the window or the tray menu, never twice and not while a button press is working; brings a run's progress window forward instead when one is up.
    /// Settings is offered only where there are settings this account may see, by the tray menu's rule (<see cref="SettingsOffered"/>).
    /// When nothing is known yet (the tray just showed the window at sign-in), it asks once and waits. "Still working" answers it while a look or a press runs.
    /// Where there are none, the window says how sharing is and offers its own button.
    /// </summary>
    internal async Task OpenSettingsAsync()
    {
        if (BringProgressForward() || _settingsOpen || _settingsComing) { return; }
        if (_acting) { Note(StillWorking); return; }   // sharing is starting or stopping, which can change what Settings shows
        if (!SettingsOffered(out bool unknown))
        {
            if (!unknown) { return; }
            try { await AskAsync(waitIfBusy: true); }
            catch (OperationCanceledException) { return; }   // the window was closed while it waited
            if (_acting || _settingsOpen || _settingsComing || _closed.IsCancellationRequested || BringProgressForward()) { return; }
            if (!SettingsOffered(out unknown))
            {
                if (unknown) { Note(StillWorking); }
                return;
            }
        }
        if (NewestView()?.Summary.SettingsAskFirst == true && !await OpenToThisAccountAsync()) { return; }
        try
        {
            SnowflakeSettings? current = SettingsToShow();
            if (current is null)
            {
                Note(SettingsUnreadable, why: SettingsUnreadableWhy);
                return;
            }
            int? speed;
            int presses = _presses, notes = _noteNumber;
            bool onScreen = IsVisible;
            _settingsComing = true;
            try
            {
                speed = await Task.Run(ReadSpeedMbit);   // Windows' management interface can take seconds: never on the window's thread, and the window's button works meanwhile
                while (_acting || ProgressIsUp(this)) { await Task.Delay(AfterAPress, _closed); }   // Settings, asked for first, opens once that press is done and its result window is closed
                if (_closed.IsCancellationRequested || (onScreen && !IsVisible)) { return; }   // closed to the tray meanwhile: nothing opens by itself
                if (_about is not null) { return; }   // the person went on to About: never a second window beside it
                if (_noteNumber != notes && _note.Length > 0) { return; }   // what that press came to is on show: Settings would cover it
                if (!SettingsOffered(out bool checking))
                {
                    if (checking) { Note(StillWorking); }
                    return;
                }
            }
            finally { _settingsComing = false; }
            if (_presses != presses && (current = SettingsToShow()) is null)   // a press made meanwhile, also one that is done already, may have changed them
            {
                Note(SettingsUnreadable, why: SettingsUnreadableWhy);
                return;
            }
            _settingsOpen = true;
            try
            {
                ShowSettings(current, speed is { } old ? SnowflakeProxy.SpeedInForce(current.RateMbit, old) : null);   // while both apply the lower holds, so that is the one shown
            }
            finally { _settingsOpen = false; }
            _probedAt = DateTimeOffset.MinValue;   // a save may have ended the wait after a reset: Windows is asked at once
            _countsAt = DateTimeOffset.MinValue;   // the lists may have been added or changed: look again at the next answer
            _ = AskAsync();
        }
        catch (OperationCanceledException) when (_closed.IsCancellationRequested) { }   // the window was closed while it waited
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Note(SettingsNotOpened);   // never an unhandled exception from a button
        }
    }

    /// <summary>The settings to open the window with; after a reset an administrator who may not read them gets the ones a reset leaves, to check and save.</summary>
    private SnowflakeSettings? SettingsToShow() => ReadSettings() ?? (NewestView()?.Action == ControlAction.OpenSettings ? SnowflakeSetup.StartingSettings : null);

    /// <summary>
    /// Whether Settings is offered, by the tray's rule (<see cref="TrayModel.Of"/>): a set-up proxy, past the first look.
    /// Uses the newer of this window's view and the shared one, since a window the tray just showed has not looked yet.
    /// </summary>
    /// <param name="unknown">True when nothing is known yet or it is still the first look, so a look may change the answer.</param>
    private bool SettingsOffered(out bool unknown)
    {
        ProxyView? view = NewestView();
        unknown = view is null || view.Summary.IsLooking;
        return !unknown && view!.Summary.OffersSettings;
    }

    private ProxyView? NewestView()
    {
        ProxyView? shared = _status.Current;
        return _shown is { } mine && (shared is null || mine.Taken >= shared.Taken) ? mine : shared;
    }

    /// <summary>
    /// Where no account sees the numbers and settings: Windows asks for permission once and the helper opens them to this account, which is the one that approved.
    /// The helper looks again itself and never takes another account's place.
    /// </summary>
    /// <returns>True when Settings can be opened now. A no, a declined prompt or a failed run is said in the window.</returns>
    private async Task<bool> OpenToThisAccountAsync()
    {
        Helper helper = Helper.NotAsked;
        bool opened = false;
        await PressAsync(async _ =>
        {
            if (await StopIfReplacedAsync()) { return; }
            helper = Helper.Asked;
            ElevatedOutcome outcome = await RunOpenSettings(_closed);
            helper = Helper.Answered;
            opened = outcome.Result.Done;
            if (opened) { CloseEndedProgress(); }   // Settings itself says that it worked
            else if (!outcome.Declined)
            {
                if (outcome.Result.Why == ElevatedWhy.AnotherAccountHasSettings) { _status.NoteSettingsRefused(); }   // the one answer that asking again cannot change
                else if (outcome.Result.Why == ElevatedWhy.SettingsNotUsable) { _status.NoteProgram(SharingProgramState.Different); }   // so that Start sharing goes through the helper, which repairs them
            }
            NoteHowItEnded(outcome);
            _probedAt = DateTimeOffset.MinValue;
            await AskAsync(waitIfBusy: true);
        }, _ => NoteFailedBefore(helper));
        return opened && !_closed.IsCancellationRequested;
    }

    /// <summary>Has the helper open the numbers and settings to this account, behind Windows' prompt. A test swaps it.</summary>
    internal Func<CancellationToken, Task<ElevatedOutcome>> RunOpenSettings { get; set; } = null!;

    private Task<ElevatedOutcome> OpenSettingsWithHelper(CancellationToken cancel)
    {
        string helper = System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeInstall.OperationName, OpenSettingsArguments(RealPc.UserSid()), cancel, RefusalFixes.OpenSettings);
    }

    /// <summary>What the helper is told: this account, and that nothing else is asked for.</summary>
    internal static Dictionary<string, JsonElement> OpenSettingsArguments(string userSid) =>
        new() { ["userSid"] = JsonSerializer.SerializeToElement(userSid), [SnowflakeInstall.OpenSettingsArgument] = JsonSerializer.SerializeToElement(true) };

    /// <summary>Closes the progress window of a run that has ended. One still working does not close.</summary>
    private void CloseEndedProgress()
    {
        foreach (ProgressWindow done in OwnedWindows.OfType<ProgressWindow>().Where(p => p.IsVisible).ToList()) { done.Close(); }
    }

    private bool _settingsOpen;

    /// <summary>Settings was asked for and is not on show yet: what it shows is still being read, or a press made meanwhile is not done.</summary>
    private bool _settingsComing;

    /// <summary>How many presses have begun: a Settings on its way tells by it that one was made meanwhile.</summary>
    private int _presses;

    /// <summary>How often a Settings that is ready looks whether a press made meanwhile is done.</summary>
    private static readonly TimeSpan AfterAPress = TimeSpan.FromMilliseconds(100);

    /// <summary>Whether Settings is open now (it is not once it is closed, however it was closed); a test reads it.</summary>
    internal bool SettingsIsOpen => _settingsOpen;

    private AboutWindow? _about;

    /// <summary>The settings the proxy uses, from its settings file (a few hundred bytes; the person may read it), or null.</summary>
    internal Func<SnowflakeSettings?> ReadSettings { get; set; } = () =>
    {
        if (TestReadSettings is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.SettingsFile);
        return ReadSettingsFile();
    };

    /// <summary>Test override for <see cref="ReadSettings"/> in every window unless a test sets its own; null in the app.</summary>
    internal static Func<SnowflakeSettings?>? TestReadSettings { get; set; }

    private static SnowflakeSettings? ReadSettingsFile()
    {
        try
        {
            System.IO.FileInfo file = new(SnowflakeProxy.ConfPath);
            if (!file.Exists || file.Length > SnowflakeConf.MaxBytes) { return null; }
            return SnowflakeConf.TryParse(System.IO.File.ReadAllText(file.FullName), out SnowflakeSettings? s, out _) ? s : null;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The number an earlier version's Windows speed limit still holds sharing to (<see cref="SnowflakeProxy.OldSpeedMbit"/>), or null when it cannot be read; a test swaps it.</summary>
    internal Func<int?> ReadSpeedMbit { get; set; } = () =>
    {
        if (TestReadSpeedMbit is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.SpeedLimit);
        try
        {
            return SnowflakeProxy.OldSpeedMbit(new WindowsSpeedLimits(), RealPc.HomeEdition());
        }
        catch (Exception e) when (WindowsSpeedLimits.IsLookupFailure(e) || e is InvalidOperationException)
        {
            return null;   // not "no limit": the window then says the limit cannot be read
        }
    };

    /// <summary>Test override for <see cref="ReadSpeedMbit"/> in every window unless a test sets its own; null in the app.</summary>
    internal static Func<int?>? TestReadSpeedMbit { get; set; }

    /// <summary>Shows the settings window; a test swaps it.</summary>
    internal Action<SnowflakeSettings, int?> ShowSettings { get; set; } = null!;

    /// <summary>Shows the About window; a test swaps it.</summary>
    internal Action ShowAbout { get; set; } = null!;

    private void OnAbout(object? sender, EventArgs e) => ShowAbout();

    private ConnectionsWindow? _connections;

    /// <summary>Shows the Connections window; a test swaps it for one that opens nothing.</summary>
    internal Action ShowConnections { get; set; } = null!;

    private void OnConnections(object? sender, EventArgs e) => ShowConnections();

    private void OpenConnections()
    {
        if (_connections is { } open)
        {
            if (open.WindowState == WindowState.Minimized) { open.WindowState = WindowState.Normal; }
            _ = open.Activate();   // already open: bring it forward, never a second
            return;
        }
        _connections = new ConnectionsWindow { Owner = this };
        if (_shown is { } view) { _connections.Apply(ConnectionNumbers.Of(view, CountsOn)); }
        try { _ = ShowModal(_connections); }
        finally { _connections = null; }
    }

    /// <summary>
    /// Opens the download page in the browser: the button of a state this version does not know, since only a newer version can read a state this one does not know.
    /// Same page and words as <see cref="RefusalFixes.InstallAgain"/>; a test swaps it.
    /// </summary>
    internal Action OpenDownloadPage { get; set; } = OpenTheDownloadPage;

    /// <summary>What <see cref="OpenDownloadPage"/> does unless a test sets its own; About's button for a newer version does the same.</summary>
    internal static void OpenTheDownloadPage()
    {
        if (TestOpenDownloadPage is { } fake) { fake(); return; }
        RealPc.Counts.Reached(RealPcSeam.DownloadPage);
        RefusalFixes.Apply(RefusalFixes.InstallAgain);
    }

    /// <summary>What a screen reader says the download page button does.</summary>
    internal const string DownloadPageHelp = "Opens in your browser.";

    /// <summary>Test override for <see cref="OpenDownloadPage"/> in every window unless a test sets its own; null in the app.</summary>
    internal static Action? TestOpenDownloadPage { get; set; }

    /// <summary>The newer version found while the app runs and its update, shared with the timed check, the tray and About.</summary>
    internal ReleaseNews News { get; }

    /// <summary>
    /// Where the keyboard goes when what it was on goes: to the button, or to the statement while there is none. A key that is still held down does not press it: the
    /// library passes over the repeats (<see cref="BrandWindow.Prepare"/>).
    /// </summary>
    private void FocusAfterItsButton()
    {
        AHero.Alone = _main is null || !AAction.IsEnabled;   // a button that is working takes no keyboard: it waits on the statement and goes on to the button after
        _ = AAction is { IsVisible: true, IsEnabled: true } ? AAction.Focus() : AHero.Statement?.Focus();
    }

    /// <summary>Once the note after an update has been in a window on screen, the version is remembered, so the next start does not show it again.</summary>
    private void NoteSeen()
    {
        if (IsVisible && _notice.IsUpdatedNote) { _ = News.UpdatedNoteSeen(); }
    }

    /// <summary>What a link of the strip or a button of the state does that is not sharing's, nor the update's own.</summary>
    private void Do(NoticeAction action)
    {
        switch (action)
        {
            case NoticeAction.Hide: PutAwayUpdatedNote(); break;
            case NoticeAction.WhatsNew:
                if (AStrip.IsKeyboardFocusWithin) { _ = AAbout.Focus(); }   // or it would land on Stop sharing when About closes
                PutAwayUpdatedNote();
                OpenAbout(showNews: true);
                break;
            case NoticeAction.WindowsSecurity: OpenSecurityPressed(); break;
            case NoticeAction.FirewallSettings or NoticeAction.FirewallRules or NoticeAction.NetworkSettings:
                _status.Pc?.Soon(Clock());   // the PC is looked at more often for a while, so what is said goes soon after the setting is changed
                OpenPcSettings(action);
                break;
            default: break;
        }
    }

    /// <summary>The note after an update goes away for good.</summary>
    private void PutAwayUpdatedNote()
    {
        _ = News.UpdatedNoteSeen();
        News.PutAwayUpdatedNote();
        _notice.Look();
    }

    /// <summary>The network page of Windows' Settings (Microsoft Learn, "Launch Windows Settings").</summary>
    internal const string NetworkSettingsAddress = "ms-settings:network-status";

    /// <summary>Opens Windows' own page for a notice; a test sets its own. When nothing opens, nothing more is said: the words on show say what to change.</summary>
    internal Action<NoticeAction> OpenPcSettings { get; set; } = action =>
    {
        if (TestOpenPcSettings is { } fake) { fake(action); return; }
        RealPc.Counts.Reached(RealPcSeam.PcSettings);
        if (action != NoticeAction.NetworkSettings) { _ = Task.Run(ElevatedFix.FirewallSettings.OpenAsThePerson); return; }   // off the window's thread, as it asks
        try { _ = AsThePerson.Start(new ProcessStartInfo(NetworkSettingsAddress) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
    };

    /// <summary>Test override for <see cref="OpenPcSettings"/> in every window unless a test sets its own; null in the app.</summary>
    internal static Action<NoticeAction>? TestOpenPcSettings { get; set; }

    /// <summary>
    /// Windows Security's address, where a file an antivirus stopped can be allowed (Microsoft Learn, "Launch the Windows Settings app").
    /// It names the antivirus in use, Windows' own or another. No documented address opens its list of stopped files, so the words say where that is.
    /// </summary>
    internal const string WindowsSecurityAddress = "ms-settings:windowsdefender";

    /// <summary>The button offered when an antivirus blocked Snowflake.</summary>
    internal const string OpenSecurityLabel = NoticeRules.OpenSecurityLabel;

    /// <summary>The second button while an antivirus blocked Snowflake.</summary>
    internal const string CheckAgainLabel = "Check again";

    /// <summary>Opens Windows Security and says whether it did; a test sets its own. On failure nothing more is said, since the words on show already say where to go.</summary>
    internal Func<bool> OpenWindowsSecurity { get; set; } = () =>
    {
        if (TestOpenWindowsSecurity is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.WindowsSecurity);
        try
        {
            _ = AsThePerson.Start(new ProcessStartInfo(WindowsSecurityAddress) { UseShellExecute = true });   // as the person, never with administrator rights a copy may carry on with
            return true;
        }
        catch (InvalidOperationException) { return false; }   // the shell could not open it: no handler for the address on this PC
    };

    /// <summary>Test override for <see cref="OpenWindowsSecurity"/> in every window unless a test sets its own; null in the app.</summary>
    internal static Func<bool>? TestOpenWindowsSecurity { get; set; }

    /// <summary>An antivirus stopped a Start: the hero says so and offers Windows Security at once, because the proxy will never answer a start that did not happen.</summary>
    private void ShowProgramBlocked()
    {
        if (_status.NoteProgramBlocked(true) && _shown is { Reading: null } && !_asking) { ApplyView(_status.Show(null, Clock())); }
    }

    /// <summary>Opens Windows Security; Check again then leads, and the line says where to allow it. If it does not open, the window says so and the advice stays on show.</summary>
    private void OpenSecurityPressed()
    {
        if (!OpenWindowsSecurity()) { Note(SecurityNotOpened); return; }
        _securityOpened = Clock();
        if (_status.NoteSecurityOpened() && _shown is { Reading: null } && !_asking) { ApplyView(_status.Show(null, Clock())); }
    }

    private DateTimeOffset _securityOpened = DateTimeOffset.MinValue;

    /// <summary>How long after a button took another's place a press is still the one before's (<c>DESIGN_SYSTEM.md</c> section 6).</summary>
    internal static readonly TimeSpan SecondPress = TimeSpan.FromMilliseconds(500);

    /// <summary>What the window says when Windows Security did not open.</summary>
    internal const string SecurityNotOpened = "Windows Security did not open. Try again.";

    /// <summary>
    /// Check again, after an antivirus blocked Snowflake: forgets the block and looks at sharing as it is now. A program the antivirus took away is then
    /// said to be missing; otherwise Start sharing is offered, and a start that is blocked again says so again.
    /// </summary>
    private async Task CheckAgainAsync()
    {
        _acting = true;
        ASecond.IsEnabled = AAction.IsEnabled = false;
        try
        {
            _ = _status.NoteProgramBlocked(false);
            await LookAgainAtSharingAsync();
            await AskAsync(waitIfBusy: true);
        }
        catch (OperationCanceledException)
        {
            // the window was closed while it looked
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // a look that fails changes nothing: the next one shows what is true
        }
        finally
        {
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                if (_shown is { } view) { ApplyView(view); }   // the buttons as the state now has them, enabled again
                bool moved = FocusManager.GetFocusedElement(this) is UIElement { IsEnabled: true, IsVisible: true } now && now != this && now != AScroll && now != AAction && now != ASecond;   // by the person, while it looked
                if (!moved) { FocusAfterItsButton(); }   // Windows took the keyboard off it while it was off
            }
        }
    }

    private void ShowAboutWindow() => OpenAbout();

    private void OpenAbout(bool showNews = false)
    {
        if (_about is { } open)
        {
            if (open.WindowState == WindowState.Minimized) { open.WindowState = WindowState.Normal; }
            _ = open.Activate();   // already open (the tray's About, pressed again): bring it forward, never a second
            return;
        }
        _about = new AboutWindow(News) { Owner = this, OpensWhatsNew = showNews, OpenDownloadPage = () => OpenDownloadPage() };
        if (!_status.AccountCanApprove) { _about.ForStandardAccount(); }   // no answer names a button this account does not have
        try { _ = ShowModal(_about); }
        finally { _about = null; }
    }

    /// <summary>Shows a window and waits until it is closed; a test swaps it for one that does not block.</summary>
    internal Func<Window, bool?> ShowModal { get; set; } = window =>
    {
        using (ModalOwner.Hold(window.Owner)) { return window.ShowDialog(); }   // the window under it is off while it is up
    };

    /// <summary>Makes the settings window the Settings button shows; a test swaps it for one that touches nothing on this PC.</summary>
    internal Func<SnowflakeSettings, int?, SettingsWindow> NewSettingsWindow { get; set; } = (current, speed) => new SettingsWindow(current, speed, SignInStart.Read(), ReleaseChoice.Read());

    private void ShowSettingsWindow(SnowflakeSettings current, int? speed)
    {
        SettingsWindow window = MakeSettingsWindow(current, speed);
        window.Owner = this;
        window.Closed += (_, _) => _settingsOpen = false;   // however it closes, Settings can be opened again
        using (ModalOwner.Hold(this)) { _ = window.ShowDialog(); }   // the main window is off under it
    }

    /// <summary>The settings window for what is on this PC now, not yet shown.</summary>
    internal SettingsWindow MakeSettingsWindow(SnowflakeSettings current, int? speed)
    {
        SettingsWindow window = NewSettingsWindow(current, speed);
        if (!_status.AccountCanApprove) { window.ForStandardAccount(); }   // nothing in it that only an administrator can do, Remove included
        if (NewestView()?.Action == ControlAction.OpenSettings) { window.AfterReset(); }   // sharing waits for this save, also with nothing changed
        window.ShowCost(_shown?.Reading?.ConnectionCost ?? ConnectionCost.NotReported);
        window.HelpingNow = HelpingNow;   // read when a removal is asked, not when the window opens: sharing can pause or continue while it is open
        return window;
    }

    /// <summary>
    /// Whether removing sharing now would move anyone to another volunteer's computer: it is running, or nothing has said it is not (then the question still says so).
    /// A pause, a stop, one starting or gone wrong, and sharing Windows says is not there or not running (no status page: a problem shown, or Start sharing offered) help nobody.
    /// One that has not answered yet, or that is starting while Windows says its service is up, may be sharing.
    /// </summary>
    internal bool HelpingNow() => _shown switch
    {
        { Reading: { } reading } => reading.State == ProxyState.Running,
        { Summary.IsOnElsewhere: true } => true,   // on, whether or not its servers answered an hour ago
        { Summary: { } known } when known.Headline == SnowflakeSummary.NotAnsweringYet.Headline => true,   // it has not answered, and nothing says it is off
        { Summary.Level: SummaryLevel.Problem } or { Action: ControlAction.Start or ControlAction.PutRight or ControlAction.OpenSettings } => false,   // no status page, and Windows says it is stopped, missing or blocked
        { Summary: { Level: SummaryLevel.Paused, IsLooking: false } known } => known.Headline == SnowflakeSummary.StartingUp.Headline && _status.IsServiceUp,   // stopped, on an account with no button for it, or starting; one Windows says is up may be sharing already
        _ => true,
    };

    /// <summary>What a button press came to when nothing was done (the person said no, or Windows' question was declined).</summary>
    internal const string NothingChanged = "Nothing was changed.";

    /// <summary>What Settings says when its file could not be read (missing, too large, not readable as settings, or Windows would not let it be read).</summary>
    internal const string SettingsUnreadable = "Settings could not be read. Try again.";

    /// <summary>What Learn more says behind <see cref="SettingsUnreadable"/>.</summary>
    internal const string SettingsUnreadableWhy = "If it happens again, save a log file from About.";

    /// <summary>What Settings says when something went wrong opening it.</summary>
    internal const string SettingsNotOpened = "Settings did not open. Try again.";

    /// <summary>
    /// Every note a button press can leave in the hero's line: the service's answers (<see cref="SnowflakeServiceControl.Sentence"/>) and the window's own.
    /// A note takes the line's place for a few seconds, so each is held to the line's eight words (all but the refused start, which says in full what to do); a test counts them in every state.
    /// </summary>
    internal static IEnumerable<string> AllNotes =>
        Enum.GetValues<ControlResult>().SelectMany(r => Enum.GetValues<ControlAction>().Select(a => SnowflakeServiceControl.Sentence(r, a))).Where(s => s.Length > 0).Distinct().Concat([NothingChanged, SettingsUnreadable, SettingsNotOpened, StillWorking, SecurityNotOpened, ElevatedProgressModel.NothingChangedLine, ElevatedProgressModel.PartDoneLine]);

    /// <summary>Notes that Windows accepted a Start at <paramref name="at"/>, as a press does when Windows says so (a test calls it without a press).</summary>
    internal void NoteStartAccepted(DateTimeOffset at) => StartAccepted(at);

    /// <summary>
    /// A Start that Windows refused: drops "Starting up" and shows the view from before the press again, before saying what the press came to.
    /// If the tray's press is still waiting for Windows, it stays "Starting up", as the tray says.
    /// </summary>
    private void NotStarted(ProxyView? before)
    {
        _status.NoteStartNotAccepted();
        if (_status.IsStartWaiting && _status.Current is { } waiting) { ApplyView(waiting); }
        else if (before is not null) { ApplyView(before); }
    }

    /// <summary>Shows "starting up" until the proxy answers, and asks Windows at the next poll, so a slow start is not taken for a failed one.</summary>
    private void StartAccepted(DateTimeOffset at)
    {
        _status.NoteStartAccepted(at);
        _probedAt = DateTimeOffset.MinValue;
    }

    /// <summary>What the window says when a choice from the tray's menu arrives while a button press is still working (one thing at a time).</summary>
    internal const string StillWorking = "Still working. Try again in a moment.";

    /// <summary>
    /// The tray's Start sharing where something has to be put right first. Brings an open progress window forward instead (<see cref="BringProgressForward"/>),
    /// and says "Still working" while another press is busy.
    /// </summary>
    internal async Task PutRightFromTrayAsync()
    {
        if (BringProgressForward()) { return; }
        if (_acting) { Note(StillWorking); return; }
        await PutRightAsync();
    }

    /// <summary>The tray's About: while a run's progress window is up it brings that forward instead (<see cref="BringProgressForward"/>), as About over it would switch it off.</summary>
    internal void ShowAboutFromTray()
    {
        if (BringProgressForward()) { return; }
        ShowAbout();
    }

    /// <summary>Connections asked for from the tray: a run's progress window comes forward instead, as for About.</summary>
    internal void ShowConnectionsFromTray()
    {
        if (BringProgressForward()) { return; }
        ShowConnections();
    }

    internal void NoteNotInstalled() => _status.NoteNotInstalled();

    /// <summary>
    /// Puts how a helper run ended in the status line, so it is still there after the progress window closes.
    /// Nothing when it worked, and that nothing was changed when the person said no.
    /// When it did not finish: the progress window's short line if the hero's line has room for it, else what is true of the PC (<see cref="FailureLine"/>).
    /// The whole reason is on the progress window.
    /// </summary>
    private void NoteHowItEnded(ElevatedOutcome outcome)
    {
        if (outcome.Result.Done || outcome.Result.Reason == SnowflakeSummary.SettingsWereResetSentence) { Note(string.Empty); }   // the hero itself says that the settings were reset
        else if (outcome.Declined) { Note(NothingChanged); }
        else
        {
            string line = FailureLine(outcome.Result);
            string reason = outcome.Result.Reason?.Trim() ?? string.Empty;
            // The line is a short true sentence. The full reason is always longer, so it goes behind Learn more, where it can be read after the progress window closes.
            // The note stays until then; its minute starts when that window closes, not when the run ended.
            Note(line, Timeout.InfiniteTimeSpan, reason == line ? string.Empty : reason);
            int kept = _noteNumber;
            Task closed;
            try { closed = ProgressClosed(); }
            catch (InvalidOperationException) { closed = Task.CompletedTask; }
            if (closed.IsCompleted) { KeepFailureFor(kept); }
            else { _ = closed.ContinueWith(_ => Dispatcher.InvokeAsync(() => KeepFailureFor(kept)), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default); }
        }
    }

    /// <summary>Until when the note on the line stays (<see cref="DateTimeOffset.MaxValue"/> while it waits for the progress window to close); a test waits on it.</summary>
    internal DateTimeOffset NoteUntil => _noteUntil;

    /// <summary>The failure note said as number <paramref name="kept"/> stays for <see cref="FailureNoteDuration"/> from now, unless another note has taken its place.</summary>
    private void KeepFailureFor(int kept)
    {
        if (kept == _noteNumber && _note.Length > 0) { _noteUntil = Clock() + FailureNoteDuration; }
    }

    /// <summary>
    /// Completes when the progress window a helper run left on screen is closed, or at once if there is none. A test swaps it.
    /// That window shows how the run ended until the person closes it. It belongs to this window when this window is on screen, as it is for Start sharing where something has to be put right first.
    /// </summary>
    internal Func<Task> ProgressClosed { get; set; } = null!;

    private Task WhenProgressClosed()
    {
        ProgressWindow? open = OwnedWindows.OfType<ProgressWindow>().LastOrDefault(p => p.IsVisible);
        if (open is null) { return Task.CompletedTask; }
        TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        open.Closed += (_, _) => closed.TrySetResult();
        return closed.Task;
    }

    /// <summary>
    /// The hero's line for a run that did not finish: the progress window's line if it fits the hero's line (<see cref="HeroLineWords"/>),
    /// else "Nothing was changed." or "It may be only part done."
    /// </summary>
    internal static string FailureLine(ElevatedResult result) => ElevatedProgressModel.FailureLine(result, HeroLineWords);

    /// <summary>The most words the hero's line holds (the design's rule, counted by <c>WordBudgetTests</c>).</summary>
    internal const int HeroLineWords = 8;

    /// <summary>How far a press got with the helper, which is what decides what can truthfully be said when something throws.</summary>
    private enum Helper
    {
        /// <summary>The helper has not been asked to do anything: nothing can have been changed.</summary>
        NotAsked,

        /// <summary>It was asked and has not answered: what it did is not known.</summary>
        Asked,

        /// <summary>It answered, and the outcome was handled; what failed after that was only the look at the result, which the next reading shows.</summary>
        Answered,
    }

    /// <summary>
    /// Notes an unexpected failure in a press. Says "Nothing was changed" only if the helper was never asked; after that, it may be only part done.
    /// The failure's own text, folders and accounts are never shown or kept.
    /// </summary>
    private void NoteFailedBefore(Helper helper)
    {
        if (helper == Helper.Answered) { return; }
        ElevatedResult result = helper == Helper.NotAsked
            ? new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true)
            : new ElevatedResult(false, ElevatedFlow.DidNotFinish, Undone: false);
        NoteHowItEnded(new ElevatedOutcome(result, Declined: false));
    }

    /// <summary>What a screen reader hears as the hero's status while nothing is known yet.</summary>
    internal const string CheckingStatus = "Checking";

    /// <summary>
    /// Shows <paramref name="text"/> in place of the state's line (empty clears it), and <paramref name="why"/> behind Learn more for as long as the note stays.
    /// It stays ten seconds by default; <see cref="Timeout.InfiniteTimeSpan"/> keeps it until it is given a time.
    /// </summary>
    internal void Note(string text, TimeSpan? keep = null, string why = "")
    {
        _noteNumber++;
        _note = text;
        _noteMore = text.Length == 0 ? string.Empty : why;
        _noteUntil = text.Length == 0 ? DateTimeOffset.MinValue : keep == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : Clock() + (keep ?? NoteDuration);
        _noteLevel = AHero.Level;   // what it was said about: it goes when this changes
        _noteAction = _action;
        _why = _noteMore;
        ShowMore();   // the reason behind Learn more at once too (or gone with the note), with the state that is on show
        if (text.Length == 0) { return; }
        AHero.Line = text;   // shown at once, not at the next reading, and the hero tells a screen reader
        AHero.AnnounceAgain();   // ...even if it is the very same words as before: a second try that fails for the same reason is still news
    }

    private SummaryLevel _noteLevel;
    private ControlAction _noteAction;
    private string _noteMore = string.Empty;
    private int _noteNumber;

    /// <summary>What a button press does to the service; the real one asks Windows. A test swaps it for one that touches nothing.</summary>
    internal Func<ControlAction, CancellationToken, Task<ControlResult>> RunAction { get; set; } = (action, cancel) =>
    {
        if (TestRunAction is { } fake) { return fake(action, cancel); }
        RealPc.Counts.Reached(RealPcSeam.ServiceAction);
        return SnowflakeServiceControl.SwitchAsync(action, cancel);
    };

    /// <summary>Test override for <see cref="RunAction"/> on every window a test builds; null in the app.</summary>
    internal static Func<ControlAction, CancellationToken, Task<ControlResult>>? TestRunAction { get; set; }

    /// <summary>How long to wait after a press before asking the proxy what it did (the service takes a moment to change its page).</summary>
    internal TimeSpan Settle { get; set; } = TimeSpan.FromMilliseconds(1500);

    /// <summary>True from a button press until what it did has been shown.</summary>
    internal bool IsActing => _acting;

    /// <summary>Whether the window is asking the proxy every few seconds (only while it is visible and not minimised).</summary>
    internal bool IsPolling => _timer.IsEnabled;

    private void Resume()
    {
        bool watching = IsVisible && WindowState != WindowState.Minimized;
        if (!watching)
        {
            _wasWatching |= _timer.IsEnabled;
            _timer.Stop();
            return;
        }
        if (_timer.IsEnabled) { return; }
        _timer.Start();
        if (_wasWatching && _status.Current is { } now)
        {
            // Back on screen: show what is known now, not what was shown when it went. No lock-in, since that change was not seen.
            _wasWatching = false;
            _shown = null;
            ApplyView(now);
        }
        _ = AskAsync();
        _ = CheckSharingAsync();   // each time the window comes on screen: an update of Puddle Jumper brings a newer sharing program with it
    }

    /// <summary>A button's words when pressing it asks a question first: with the ellipsis the design gives such a button. Its name for a screen reader stays without.</summary>
    internal static string AsksFirst(string words) => words + ProgressLine.Ellipsis;

    private Task? _sharingCheck;
    private SharingProgramPresence _presenceAtLook = SharingProgramPresence.Unknown;

    /// <summary>Whether sharing's folder and program are on disk, without reading the program; cheap enough for every poll. A test swaps it.</summary>
    internal Func<SharingProgramPresence> ProgramPresence { get; set; } = SharingProgramReader.Presence;

    /// <summary>Whether the sharing program in use is the one that comes with this version; the real one reads the PC away from the window's thread. A test swaps it.</summary>
    internal Func<CancellationToken, Task<SharingProgramState>> ReadSharingProgram { get; set; } = SharingProgramReader.ReadAsync;

    /// <summary>Looks at the sharing program in use, which decides what Start sharing has to do first (<see cref="ProxyStatus.NoteProgram"/>). Joins a look already under way.</summary>
    internal Task CheckSharingAsync() => _sharingCheck is { IsCompleted: false } running ? running : _sharingCheck = LookAtSharingAsync();

    /// <summary>Waits for any look under way, then looks again: the earlier look may predate a change such as a finished update.</summary>
    private async Task LookAgainAtSharingAsync()
    {
        if (_sharingCheck is { IsCompleted: false } running) { await running; }
        await CheckSharingAsync();
    }

    private async Task LookAtSharingAsync()
    {
        SharingProgramState state;
        _presenceAtLook = ProgramPresence();   // taken before the look, so a change while it reads is seen the next time Windows is asked
        try { state = await ReadSharingProgram(_closed); }
        catch (Exception e) when (e is not OutOfMemoryException) { state = SharingProgramState.Unknown; }
        if (_closed.IsCancellationRequested) { return; }
        if (!_status.NoteProgram(state) || _shown is not { } shown || _asking) { return; }
        // With no numbers on show the first minutes' patience still holds: a program that is as it should be is no reason to say that sharing cannot be checked.
        ProxyView? view = shown.Reading is null ? _status.Observe(null, Clock(), forWindow: true) : _status.Show(shown.Reading, shown.Taken);
        if (view is not null) { ApplyView(view); }
    }

    /// <summary>
    /// Notes what Windows says about the service when the proxy gave no reading. Not installed: Start sharing puts it there.
    /// Stopped or paused: Start sharing is offered at once, without waiting out the grace period. Neither (starting): the grace period stays. Anything else is not told.
    /// A delayed-start service reads as stopped until its delay ends, so the window asks again at every poll meanwhile,
    /// and stopped shows "Starting soon" while Windows will start it by itself shortly.
    /// </summary>
    private async Task NoteWhatWindowsSays(ControlResult probed)
    {
        if (probed == ControlResult.NotInstalled) { _status.NoteNotInstalled(); return; }
        if (probed is not (ControlResult.NotRunning or ControlResult.Done or ControlResult.Changing or ControlResult.Paused)) { return; }
        ServiceDetails details = await Details(probed, _closed);
        _status.NoteDetails(details);
        switch (probed)
        {
            case ControlResult.NotRunning:
                bool newlyStopped = !_status.IsStopped;
                _status.NoteStopped(true, details.StartsSoon);
                // Stopped may be a program that is gone. Looked at once a stop, and again whenever the folder or the program comes or goes,
                // so a folder deleted after the stop is seen the next time Windows is asked about sharing. The program itself is read only then.
                if (newlyStopped || ProgramPresenceChanged()) { await LookAgainAtSharingAsync(); }
                break;
            case ControlResult.Done: _status.NoteStopped(false); break;
            case ControlResult.Changing: _status.NoteChanging(); break;
            default: _status.NotePaused(); break;
        }
    }

    private bool ProgramPresenceChanged()
    {
        if (_acting) { return false; }   // a button's own run looks again when it ends
        SharingProgramPresence now = ProgramPresence();
        return now != SharingProgramPresence.Unknown && now != _presenceAtLook;
    }

    /// <summary>Asks the proxy once now, as a poll does (a test calls it; the window's own timer does it every few seconds while it is on screen).</summary>
    internal Task PollAsync() => AskAsync();

    /// <summary>What a poll reads the proxy with; a test swaps it for an answer of its own.</summary>
    internal Func<CancellationToken, Task<SnowflakeReading?>> Read { get; set; } = cancel =>
    {
        if (TestRead is { } fake) { return fake(cancel); }
        RealPc.Counts.Reached(RealPcSeam.ProxyRead);
        return SnowflakeProxy.ReadAsync(cancel);
    };

    /// <summary>The time the polls count by; a test swaps it to let minutes pass.</summary>
    internal Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.Now;

    private async Task AskAsync(bool waitIfBusy = false)
    {
        for (int i = 0; waitIfBusy && _asking && i < 40; i++) { await Task.Delay(100, _closed); }   // a poll already under way is older than the change
        if (_asking) { return; }
        _asking = true;
        try
        {
            SnowflakeReading? reading = null;
            try { reading = await Read(_closed); }
            catch (OperationCanceledException) { return; }   // the window was closed while it asked
            catch (Exception) { /* a poll that fails in some unexpected way is no reading */ }
            if (reading is null && Clock() - _probedAt > (_status.WatchesForStart(Clock()) ? ProbeWhileStopped : ProbeInterval))
            {
                _probedAt = Clock();   // no answer: is it that there is no proxy here at all?
                try { await NoteWhatWindowsSays(await Probe(_closed)); }
                catch (OperationCanceledException) { return; }
                catch (Exception) { /* not told: the usual Start button stays */ }
            }
            if (reading is not null && Clock() - _countsAt > CountsEvery)
            {
                _countsAt = Clock();   // off the window's thread: it reads the settings file and the start of two lists
                try { CountsOn = await Task.Run(ReadCountsOn, _closed); }
                catch (OperationCanceledException) { return; }
                catch (Exception) { CountsOn = false; }
            }
            ProxyView? view = _status.Observe(reading, Clock(), forWindow: true);   // null: one missed poll after a good one, or still in the first minutes: keep what is shown
            if (view is not null) { ApplyView(view); }   // not inside the catch above: a bug here should show, not hide
        }
        finally
        {
            _asking = false;
        }
    }
}