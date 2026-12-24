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

/// <summary>The main window: the state in a picture and words, its one action, and today's figure. It polls the local proxy only while on screen.</summary>
public partial class MainWindow : Window
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan NoteDuration = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan FailureNoteDuration = TimeSpan.FromMinutes(1);   // long enough to read once the progress window is closed
    private static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ProbeWhileStopped = TimeSpan.FromSeconds(4);   // "Not running" must not outlast a service that has begun to start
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

    public MainWindow()
        : this(new ProxyStatus())
    {
    }

    /// <summary>Creates the window on a status the tray shares, so the two never disagree.</summary>
    public MainWindow(ProxyStatus status)
        : this(status, new ReleaseNews())
    {
    }

    internal MainWindow(ProxyStatus status, ReleaseNews news)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(news);
        _status = status;
        News = news;
        BrandWindow.Prepare(this);   // a test has no application look
        MainNotice notice = new(News, () => OpenDownloadPage(), Do);
        _notice = notice;   // Learn more asks it what waits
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
        ShowSummary(SnowflakeSummary.Looking, SnowflakeSummary.Looking.Line);   // not "not running" before the first answer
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
    private bool _wasWatching;

    /// <summary>Refuses to close while a progress window is up over this window or Settings: it would take that run's result with it.</summary>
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
    /// Brings a helper run's progress window forward; true when one is up. The tray's Start sharing, Settings and About are not held off by that window, so each calls this
    /// first: a second run would ask Windows' question twice.
    /// </summary>
    internal bool BringProgressForward()
    {
        if (ProgressIn(this) is not { } progress) { return false; }
        if (progress.WindowState == WindowState.Minimized) { progress.WindowState = WindowState.Normal; }
        _ = progress.Activate();
        return true;
    }

    /// <summary>There once the bar is drawn.</summary>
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

    /// <summary>Shows a reading taken at <paramref name="taken"/>, or when null, that the proxy did not answer.</summary>
    internal void Apply(SnowflakeReading? reading, DateTimeOffset taken) => ApplyView(_status.Show(reading, taken));

    internal void ApplyView(ProxyView view)
    {
        ProxyView? before = _shown;
        _shown = view;
        SnowflakeReading? reading = view.Reading;
        SnowflakeSummary summary = view.Summary;
        DateTimeOffset taken = view.Taken;
        _action = view.Action;
        // A note on a press stays a few seconds, but goes at once when the level or the button changes: it is no longer true then.
        bool noted = _note.Length > 0 && taken < _noteUntil && summary.Level == _noteLevel && view.Action == _noteAction;
        bool noteEnded = _note.Length > 0 && !noted;
        if (noteEnded) { _note = string.Empty; _noteMore = string.Empty; _noteUntil = DateTimeOffset.MinValue; }
        // Going back to the state's own line is not news to a screen reader.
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
        ABar.HasSettings = summary.OffersSettings;   // nothing to change before it is set up, and the tray offers no Settings then either
        ABar.SettingsAsks = summary.SettingsAskFirst;
        AutomationProperties.SetHelpText(ASettings, summary.SettingsAskFirst ? SwitchNotes.PutRightHelp : string.Empty);
        KeepFocus(actionHadFocus, settingsHadFocus);   // last: only now is it known which buttons there are
    }

    /// <summary>True while the proxy counts connections by country. Read again about once a minute and after Settings closes.</summary>
    internal bool CountsOn { get; set; }

    /// <summary>Reads the proxy's settings file and the start of its two lists (a few KB).</summary>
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
            return false;   // no guess
        }
    };

    /// <summary>For every window a test makes, unless it sets its own. The other Test hooks here work the same way; all are null in the app.</summary>
    internal static Func<bool>? TestReadCountsOn { get; set; }

    private DateTimeOffset _countsAt = DateTimeOffset.MinValue;

    /// <param name="line">The summary's own line, or a note on a button press.</param>
    /// <param name="quiet">The line only returns to the state's own: a screen reader is not told again.</param>
    /// <param name="why">A note's longer reason, shown first behind Learn more.</param>
    private void ShowSummary(SnowflakeSummary summary, string line, bool quiet = false, string why = "")
    {
        AHero.Level = summary.Level;
        // A screen reader hears "Checking" and not the ring's "Not helping right now", which would be a claim.
        AHero.Checking = summary.IsLooking;
        bool working = _shown?.Reading is { State: ProxyState.Running };   // "Working, with a warning" is said only when the numbers show that it runs
        AHero.Status = summary.IsLooking ? CheckingStatus : summary.IsOnElsewhere || (summary.Level == SummaryLevel.Warning && !working) ? summary.Headline : string.Empty;
        if (quiet) { AHero.SetLineQuietly(line); }
        else { AHero.Line = line; }
        AHero.Headline = summary.Headline;   // last: a screen reader should end on the headline
        _why = why;
        ShowMore();
    }

    private string _why = string.Empty;

    /// <summary>What Learn more opens: a note's reason, the state's own, and a new version the strip leaves out while something is wrong.</summary>
    private void ShowMore()
    {
        SnowflakeSummary summary = _shown?.Summary ?? SnowflakeSummary.Looking;
        string waiting = _notice.Waiting.Length == 0 || summary.IsLooking ? string.Empty : _notice.Waiting + " " + FromAbout;
        string more = string.Join(Environment.NewLine + Environment.NewLine, new[] { _why, summary.More, waiting }.Where(part => part.Length > 0));
        AHero.About = more.Length == 0 ? string.Empty : summary.About;
        AHero.Details = more;
    }

    internal const string FromAbout = "Get it from About.";

    /// <summary>
    /// The craft comes through while people are helped, stands by the lit ring while nobody has come yet, and by the dark ring otherwise. The first time people come
    /// through after sharing was off is the one signature moment (DESIGN_SYSTEM.md section 9.3); later changes only fade.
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

    internal static RingState PictureOf(ProxyView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view.Reading is not { State: ProxyState.Running } reading || view.Summary.Fix is not null) { return RingState.Off; }
        return reading.ClientsNow > 0 ? RingState.On : view.Summary.Level == SummaryLevel.Good ? RingState.Lit : RingState.Off;
    }

    /// <summary>Shows today's figure, or none: the numbers of a proxy that did not answer would be a guess.</summary>
    private void ShowToday(ConnectionNumbers numbers)
    {
        string number = numbers.Figures?[0].Number ?? string.Empty;
        ABar.FigureWords = number == "1" ? "connection today" : "connections today";
        ABar.Figure = number;
    }

    internal static void Fill(StatTile tile, SnowflakeSummary.Figure figure)
    {
        tile.Header = figure.Label;
        tile.Content = figure.Number;
        tile.Detail = figure.Detail;
        AutomationProperties.SetName(tile, figure.Spoken);   // number and unit as one phrase
    }

    /// <summary>
    /// Keeps the keyboard somewhere useful when what it was on is gone: the button, or the statement while there is none. The first button there is takes it from the
    /// statement, so Enter or Space presses it.
    /// </summary>
    private void KeepFocus(bool actionHadFocus, bool settingsHadFocus)
    {
        bool onStatement = AHero.Statement is { IsKeyboardFocused: true }, ready = _main is not null && AAction.IsEnabled;
        AHero.Alone = _main is null || (onStatement && !ready);   // a window coming back on screen is asked before its parts are visible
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
        if (AHero.Alone && FocusManager.GetFocusedElement(this) is null) { _ = AHero.Statement?.Focus(); }
        if (_focused || !ready || !AAction.IsVisible) { return; }
        _focused = true;   // once: the person may have moved it since
        if (Keyboard.FocusedElement is null || Keyboard.FocusedElement == this) { _ = AAction.Focus(); }
    }

    /// <param name="Label">The words, which are its name too.</param>
    /// <param name="Help">What a screen reader adds where the words do not say what the press does.</param>
    /// <param name="Does"><see cref="ControlAction.None"/> where the press opens <paramref name="Page"/>.</param>
    /// <param name="Page">A page of Windows'.</param>
    private sealed record Offer(string Label, string Help, ControlAction Does, NoticeAction Page = NoticeAction.None);

    private Offer? _main, _second;

    /// <summary>The fix leads and Stop sharing stands before it. Once Windows Security was opened, Check again takes its place in the lead.</summary>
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

    /// <summary>One button leads (<c>DESIGN_SYSTEM.md</c> section 5), except Stop sharing alone, which is outlined: stopping is never the loudest thing here.</summary>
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
            if (await StopIfFolderIsOpenAsync()) { return; }
            if (!await TorAgreedAsync(asksForPermission: false)) { Note(NothingChanged); return; }
            press.Starting();
        }
        ControlResult result = await RunAction(action, _closed);
        await TakeAsync(result, action, press);
        Note(HeroSays(result) ? string.Empty : SnowflakeServiceControl.Sentence(result, action));
        await Task.Delay(Settle, _closed);   // the service takes a moment to change its page
        await AskAsync(waitIfBusy: true);
        if (result == ControlResult.DidNotStart && _note.Length == 0 && !HeroSays(result)) { Note(SnowflakeServiceControl.Sentence(result, action)); }   // the look may have given the reason as a new state and dropped the note with the old one
    }, _ => Note(SnowflakeServiceControl.Sentence(ControlResult.Failed)));

    /// <summary>
    /// Start sharing where something has to be put right first: the helper does that behind Windows' permission question, then sharing is started as usual. A no, or a run
    /// that fails, starts nothing.
    /// </summary>
    private async Task PutRightAsync()
    {
        Helper helper = Helper.NotAsked;
        await PressAsync(async press =>
        {
            if (await StopIfReplacedAsync()) { return; }   // this copy's helper could not finish
            if (await StopIfFolderIsOpenAsync()) { return; }
            if (!await TorAgreedAsync(asksForPermission: true)) { Note(NothingChanged); return; }
            helper = Helper.Asked;
            ControlResult? started = null;
            ElevatedOutcome outcome = await RunPutRight(async cancel =>
            {
                _ = _status.NoteProgram(SharingProgramState.UpToDate);   // its folder may now be closed to this account, and then no later look would say so
                _status.NoteSettings(new ElevatedResult(true, null, Undone: false));
                press.Starting();
                ControlResult result = await RunAction(ControlAction.Start, cancel);
                started = result;
                return result;
            }, _closed);
            helper = Helper.Answered;
            if (started is { } answer) { await TakeAsync(answer, ControlAction.Start, press); }
            else { await LookAgainAtSharingAsync(); }   // a run cut short may have changed what is there
            _status.NoteSettings(outcome.Result);
            NoteHowItEnded(outcome);
            _probedAt = DateTimeOffset.MinValue;
            await Task.Delay(Settle, _closed);
            await AskAsync(waitIfBusy: true);
        }, _ => NoteFailedBefore(helper));
    }

    /// <summary>
    /// Where others can change sharing's folder the helper refuses every run, so it is said without asking Windows. Looked at on each
    /// press, so a mended folder is seen. Only for an account that can approve the helper: the others' Start never went through it.
    /// </summary>
    private async Task<bool> StopIfFolderIsOpenAsync()
    {
        if (!_status.AccountCanApprove || !await IsFolderOpen()) { return false; }
        Note(FolderNeedsChecking, FailureNoteDuration, ElevatedReasons.Say(ElevatedWhy.FolderNotSafe));
        return true;
    }

    internal const string FolderNeedsChecking = "The SGC Labs folder needs checking.";

    internal Func<Task<bool>> IsFolderOpen { get; set; } = SharingProgramReader.IsFolderOpenAsync;

    /// <summary>"Starting up" from the moment of the press, taken back unless Windows accepts it.</summary>
    private sealed class Press(MainWindow window)
    {
        private readonly ProxyView? _before = window._shown;
        private bool _starting;

        /// <summary>Said at once: Windows' answer and the wait after it take a few seconds.</summary>
        internal void Starting()
        {
            _starting = true;
            window.ApplyView(window._status.NoteStartPressed(window.Clock()));
        }

        internal void Accepted()
        {
            _starting = false;
            window.StartAccepted(window.Clock());   // the clock the press was noted by
        }

        /// <summary>Drops "Starting up" if it is still said. When the window was closed meanwhile, only the tray is told.</summary>
        internal void End(bool closed = false)
        {
            if (!_starting) { return; }
            _starting = false;
            if (closed) { window._status.NoteStartNotAccepted(); }
            else { window.NotStarted(_before); }
        }
    }

    /// <summary>One press at a time. Nothing <paramref name="work"/> throws goes unhandled, and the keyboard stays on the window's button.</summary>
    private async Task PressAsync(Func<Press, Task> work, Action<Exception> failed)
    {
        _acting = true;
        bool hadFocus = AAction.IsKeyboardFocused || ASecond.IsKeyboardFocused;
        AAction.IsEnabled = ASecond.IsEnabled = false;
        Press press = new(this);
        try { await work(press); }
        catch (OperationCanceledException) when (_closed.IsCancellationRequested)
        {
            // the window was closed while it worked
        }
        catch (Exception e)
        {
            press.End();
            failed(e);
        }
        finally
        {
            press.End(closed: true);   // or the tray would go on saying "Starting up"
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                AAction.IsEnabled = ASecond.IsEnabled = true;
                hadFocus |= AHero.Statement is { IsKeyboardFocused: true };
                AHero.Alone = _main is null;
                if (hadFocus) { RefusalFixes.FocusAfterProgress(this, () => _main is null ? AHero.Statement! : AAction); }   // a disabled button loses the keyboard
            }
        }
    }

    private async Task TakeAsync(ControlResult result, ControlAction action, Press press)
    {
        bool first = !_status.HasStarted();
        if (action == ControlAction.Start && result is ControlResult.Done or ControlResult.Changing)   // Changing: taken, and slow
        {
            press.Accepted();
            if (first) { _ = SignInStart.TurnOnAfterFirstStart(); }   // so the app is in the tray after a restart too
            return;
        }
        press.End();
        switch (result)
        {
            case ControlResult.Done: _status.NoteStopDone(Clock()); break;   // a service that does not answer then says "Stopped"
            case ControlResult.NotInstalled: _status.NoteNotInstalled(); break;
            case ControlResult.SwitchedOff: _status.NoteSwitchedOff(); break;
            case ControlResult.ProgramMissing: await LookAgainAtSharingAsync(); break;
            case ControlResult.ProgramBlocked: ShowProgramBlocked(); break;
            case ControlResult.DidNotStart when _status.NoteDidNotStart(Clock()) is { } view: ApplyView(view); break;   // said until the next press
            default: break;
        }
    }

    /// <summary>Whether the hero itself says what a press came to, so that no note is needed.</summary>
    private bool HeroSays(ControlResult result) => result is ControlResult.NotInstalled or ControlResult.SwitchedOff
        || (result == ControlResult.DidNotStart && _shown?.Summary.Headline == SnowflakeSummary.DidNotStart.Headline)
        || (result == ControlResult.ProgramMissing && _status.IsProgramMissing)
        || (result == ControlResult.ProgramBlocked && _shown?.Action == ControlAction.OpenSecurity);

    /// <summary>Asks about Tor the first time this account starts sharing; true when there is no Tor here, or the person says yes.</summary>
    private async Task<bool> TorAgreedAsync(bool asksForPermission)
    {
        if (_status.HasStarted()) { return true; }
        string? warning = await Task.Run(CheckTor, _closed);   // reads the registry and Tor's settings
        return warning is null || AskYesNo(ConfirmWords.TorOnThisPc(warning, asksForPermission));
    }

    /// <summary>Tells whether an upgrade replaced this copy while it was open.</summary>
    internal IProgramReplaced ProgramCheck { get; set; } = ThisProgram.Check;

    /// <summary>Asks whether to open the new version; true for yes.</summary>
    internal Func<bool> OfferNewVersion { get; set; } = null!;

    /// <summary>Opens the installed copy and ends this one.</summary>
    internal Action OpenNewVersion { get; set; } = UpdatedWhileOpen.OpenNew;

    /// <summary>
    /// True when an upgrade replaced this copy while it was open: it cannot start the helper, so nothing is started and Windows' question is not shown for nothing. A check that
    /// fails counts as not replaced.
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

    /// <summary>The helper puts sharing right, then what it is given starts it.</summary>
    internal Func<Func<CancellationToken, Task<ControlResult>>, CancellationToken, Task<ElevatedOutcome>> RunPutRight { get; set; } = null!;

    private Task<ElevatedOutcome> PutRightWithHelper(Func<CancellationToken, Task<ControlResult>> start, CancellationToken cancel)
    {
        string helper = System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeInstall.OperationName, PutRightArguments(RealPc.UserSid()), cancel, RefusalFixes.StartSharing, start, _status.WaitsForSettings);
    }

    /// <summary>The account the app runs as, which sees the numbers if no account does yet.</summary>
    internal static Dictionary<string, JsonElement> PutRightArguments(string userSid) => new() { ["userSid"] = JsonSerializer.SerializeToElement(userSid) };

    internal const string AppName = "Puddle Jumper";

    /// <summary>The warning to show before sharing beside Tor, or null.</summary>
    internal Func<string?> CheckTor { get; set; } = () =>
    {
        if (TestCheckTor is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.TorServices);
        return CheckTorOn(() => new WindowsPcInventory().TorServices());
    };

    internal static Func<string?>? TestCheckTor { get; set; }

    /// <summary>The warning for the Tor services found, or null. Services that cannot be read give <see cref="TorOnPc.CouldNotCheckWarning"/>, not null.</summary>
    internal static string? CheckTorOn(Func<IReadOnlyList<TorService>> services)
    {
        ArgumentNullException.ThrowIfNull(services);
        try { return TorOnPc.Warning(services()); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return TorOnPc.CouldNotCheckWarning;
        }
    }

    /// <summary>The keyboard starts on the no button.</summary>
    internal Func<ConfirmCopy, bool> AskYesNo { get; set; } = null!;

    private bool AskInWindow(ConfirmCopy copy) => ConfirmWindow.Ask(AppName, this, copy);

    /// <summary>Asks Windows whether the proxy's service exists.</summary>
    internal Func<CancellationToken, Task<ControlResult>> Probe { get; set; } = cancel =>
    {
        if (TestProbe is { } fake) { return fake(cancel); }
        RealPc.Counts.Reached(RealPcSeam.ServiceProbe);
        return SnowflakeServiceControl.ProbeAsync(cancel: cancel);
    };

    /// <summary>Test start-up sets these to a PC with no sharing set up, so no test depends on the PC it runs on.</summary>
    internal static Func<CancellationToken, Task<ControlResult>>? TestProbe { get; set; }

    /// <summary>What more there is to know about the service in the state <see cref="Probe"/> found.</summary>
    internal Func<ControlResult, CancellationToken, Task<ServiceDetails>> Details { get; set; } = (probed, cancel) =>
    {
        if (TestDetails is { } fake) { return fake(probed, cancel); }
        RealPc.Counts.Reached(RealPcSeam.ServiceProbe);
        return SnowflakeServiceControl.DetailsAsync(probed, cancel);
    };

    internal static Func<ControlResult, CancellationToken, Task<ServiceDetails>>? TestDetails { get; set; }

    internal static Func<CancellationToken, Task<SnowflakeReading?>>? TestRead { get; set; }

    private async void OnSettings(object? sender, EventArgs e) => await OpenSettingsAsync();

    // another press or the tray may have got in while Settings waited for an answer
    private bool TakenWhileAsking() => _acting || _settingsOpen || _closed.IsCancellationRequested || BringProgressForward();

    /// <summary>
    /// Opens Settings from the window or the tray menu. When nothing is known yet (the tray just showed the window at sign-in) it asks once and waits. Where this account
    /// has no settings to see (<see cref="SettingsOffered"/>), the window says how sharing is.
    /// </summary>
    internal async Task OpenSettingsAsync()
    {
        if (BringProgressForward() || _settingsOpen) { return; }
        if (_acting) { Note(StillWorking); return; }   // it can change what Settings shows
        bool onScreen = IsVisible;
        if (!SettingsOffered(out bool unknown))
        {
            if (!unknown) { return; }
            try { await AskAsync(waitIfBusy: true); }
            catch (OperationCanceledException) { return; }
            if (_acting || _settingsOpen || _closed.IsCancellationRequested || BringProgressForward()) { return; }
            if (!SettingsOffered(out unknown))
            {
                if (unknown) { Note(StillWorking); }
                return;
            }
        }
        if (NewestView()?.Summary.SettingsAskFirst == true && !await OpenToThisAccountAsync()) { return; }
        if (_settingsOpen || _about is not null || (onScreen && !IsVisible)) { return; }   // gone on to About or to the tray while it waited: nothing opens by itself
        try
        {
            if (SettingsToShow() is not { } current)
            {
                Note(SettingsUnreadable, why: SettingsUnreadableWhy);
                return;
            }
            _settingsOpen = true;
            try { ShowSettings(current, () => SpeedInForceAsync(current)); }
            finally { _settingsOpen = false; }
            _probedAt = DateTimeOffset.MinValue;   // a save may have ended the wait after a reset
            _resetEndsBy = Clock() + TimeSpan.FromMinutes(1);
            _countsAt = DateTimeOffset.MinValue;   // the lists may have changed
            _ = AskAsync();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Note(SettingsNotOpened);
        }
    }

    /// <summary>Until when Windows is asked at every poll whether the wait after a reset is over: sharing ends it some seconds after the save.</summary>
    private DateTimeOffset _resetEndsBy;

    private bool ResetMayHaveEnded => Clock() < _resetEndsBy && NewestView()?.Action == ControlAction.OpenSettings;

    /// <summary>Windows can take seconds to answer. Longer than <see cref="SpeedWait"/> counts as not readable, as Save waits for it after a reset.</summary>
    private async Task<int?> SpeedInForceAsync(SnowflakeSettings current)
    {
        try { return await Task.Run(ReadSpeedMbit).WaitAsync(SpeedWait) is { } old ? SnowflakeProxy.SpeedInForce(current.RateMbit, old) : null; }   // while both apply the lower holds
        catch (TimeoutException) { return null; }
    }

    internal TimeSpan SpeedWait { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>After a reset, an administrator who may not read the settings gets the ones a reset leaves, to check and save.</summary>
    private SnowflakeSettings? SettingsToShow() => ReadSettings() ?? (NewestView()?.Action == ControlAction.OpenSettings ? SnowflakeSetup.StartingSettings : null);

    /// <summary>Whether Settings is offered, by the tray's rule (<see cref="TrayModel.Of"/>), from the newer of this window's view and the shared one: a window the tray just showed has not looked yet.</summary>
    /// <param name="unknown">True until the first look, which may change the answer.</param>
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

    /// <summary>Where no account sees the numbers and settings, the helper opens them to the one that approves Windows' question. It never takes another account's place.</summary>
    /// <returns>True when Settings can be opened now. If not, the window says why.</returns>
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
            if (opened) { CloseEndedProgress(); }   // Settings itself shows that it worked
            else if (outcome.Result.Why == ElevatedWhy.AnotherAccountHasSettings) { _status.NoteSettingsRefused(); }   // for good
            else { _status.NoteSettings(outcome.Result); }
            NoteHowItEnded(outcome);
            _probedAt = DateTimeOffset.MinValue;
            await AskAsync(waitIfBusy: true);
        }, _ => NoteFailedBefore(helper));
        return opened && !_closed.IsCancellationRequested;
    }

    internal Func<CancellationToken, Task<ElevatedOutcome>> RunOpenSettings { get; set; } = null!;

    private Task<ElevatedOutcome> OpenSettingsWithHelper(CancellationToken cancel)
    {
        string helper = System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeInstall.OperationName, OpenSettingsArguments(RealPc.UserSid()), cancel, RefusalFixes.OpenSettings);
    }

    /// <summary>This account, and that nothing else is asked for.</summary>
    internal static Dictionary<string, JsonElement> OpenSettingsArguments(string userSid) =>
        new() { ["userSid"] = JsonSerializer.SerializeToElement(userSid), [SnowflakeInstall.OpenSettingsArgument] = JsonSerializer.SerializeToElement(true) };

    private void CloseEndedProgress()
    {
        foreach (ProgressWindow done in OwnedWindows.OfType<ProgressWindow>().Where(p => p.IsVisible).ToList()) { done.Close(); }
    }

    private bool _settingsOpen;

    internal bool SettingsIsOpen => _settingsOpen;

    private AboutWindow? _about;

    /// <summary>The settings in the proxy's file, or null.</summary>
    internal Func<SnowflakeSettings?> ReadSettings { get; set; } = () =>
    {
        if (TestReadSettings is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.SettingsFile);
        return ReadSettingsFile();
    };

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

    /// <summary>What an earlier version's Windows speed limit still holds sharing to (<see cref="SnowflakeProxy.OldSpeedMbit"/>), or null when it cannot be read.</summary>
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
            return null;   // the window then says the limit cannot be read
        }
    };

    internal static Func<int?>? TestReadSpeedMbit { get; set; }

    internal Action<SnowflakeSettings, Func<Task<int?>>> ShowSettings { get; set; } = null!;

    internal Action ShowAbout { get; set; } = null!;

    private void OnAbout(object? sender, EventArgs e) => ShowAbout();

    private ConnectionsWindow? _connections;

    internal Action ShowConnections { get; set; } = null!;

    private void OnConnections(object? sender, EventArgs e) => ShowConnections();

    private void OpenConnections()
    {
        if (_connections is { } open)
        {
            if (open.WindowState == WindowState.Minimized) { open.WindowState = WindowState.Normal; }
            _ = open.Activate();
            return;
        }
        _connections = new ConnectionsWindow { Owner = this };
        if (NewestView() is { } view) { _connections.Apply(ConnectionNumbers.Of(view, CountsOn)); }   // from the tray this window may never have looked
        try { _ = ShowModal(_connections); }
        finally { _connections = null; }
    }

    /// <summary>The button of a state this version does not know: only a newer version can read it.</summary>
    internal Action OpenDownloadPage { get; set; } = OpenTheDownloadPage;

    internal static void OpenTheDownloadPage()
    {
        if (TestOpenDownloadPage is { } fake) { fake(); return; }
        RealPc.Counts.Reached(RealPcSeam.DownloadPage);
        RefusalFixes.Apply(RefusalFixes.InstallAgain);
    }

    internal const string DownloadPageHelp = "Opens in your browser.";

    internal static Action? TestOpenDownloadPage { get; set; }

    /// <summary>Shared with the timed check, the tray and About.</summary>
    internal ReleaseNews News { get; }

    /// <summary>To the button, or to the statement while there is none. A key still held down does not press it (<see cref="BrandWindow.Prepare"/>).</summary>
    private void FocusAfterItsButton()
    {
        AHero.Alone = _main is null || !AAction.IsEnabled;   // a button that is working takes no keyboard
        _ = AAction is { IsVisible: true, IsEnabled: true } ? AAction.Focus() : AHero.Statement?.Focus();
    }

    /// <summary>Remembers the version once the note has been on screen, so the next start does not show it again.</summary>
    private void NoteSeen()
    {
        if (IsVisible && _notice.IsUpdatedNote) { _ = News.UpdatedNoteSeen(); }
    }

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
                _status.Pc?.Soon(Clock());   // what is said goes soon after the setting is changed
                OpenPcSettings(action);
                break;
            default: break;
        }
    }

    private void PutAwayUpdatedNote()
    {
        _ = News.UpdatedNoteSeen();
        News.PutAwayUpdatedNote();
        _notice.Look();
    }

    /// <summary>The network page of Windows' Settings (Microsoft Learn, "Launch Windows Settings").</summary>
    internal const string NetworkSettingsAddress = "ms-settings:network-status";

    /// <summary>Opens Windows' own page for a notice. When nothing opens nothing more is said: the words on show say what to change.</summary>
    internal Action<NoticeAction> OpenPcSettings { get; set; } = action =>
    {
        if (TestOpenPcSettings is { } fake) { fake(action); return; }
        RealPc.Counts.Reached(RealPcSeam.PcSettings);
        if (action != NoticeAction.NetworkSettings) { _ = Task.Run(ElevatedFix.FirewallSettings.OpenAsThePerson); return; }   // off the window's thread, as it asks
        try { _ = AsThePerson.Start(new ProcessStartInfo(NetworkSettingsAddress) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
    };

    internal static Action<NoticeAction>? TestOpenPcSettings { get; set; }

    /// <summary>
    /// Windows Security, where a file an antivirus stopped can be allowed (Microsoft Learn, "Launch the Windows Settings app"). It names the antivirus in use. No documented
    /// address opens its list of stopped files, so the words say where that is.
    /// </summary>
    internal const string WindowsSecurityAddress = "ms-settings:windowsdefender";

    internal const string OpenSecurityLabel = NoticeRules.OpenSecurityLabel;

    internal const string CheckAgainLabel = "Check again";

    /// <summary>False when it did not open.</summary>
    internal Func<bool> OpenWindowsSecurity { get; set; } = () =>
    {
        if (TestOpenWindowsSecurity is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.WindowsSecurity);
        try
        {
            _ = AsThePerson.Start(new ProcessStartInfo(WindowsSecurityAddress) { UseShellExecute = true });   // never with administrator rights a copy may carry on with
            return true;
        }
        catch (InvalidOperationException) { return false; }   // nothing on this PC handles the address
    };

    internal static Func<bool>? TestOpenWindowsSecurity { get; set; }

    /// <summary>Said at once: the proxy will never answer a start that did not happen.</summary>
    private void ShowProgramBlocked()
    {
        if (_status.NoteProgramBlocked(true) && _shown is { Reading: null } && !_asking) { ApplyView(_status.Show(null, Clock())); }
    }

    /// <summary>Check again leads after this, and the line says where to allow the program.</summary>
    private void OpenSecurityPressed()
    {
        if (!OpenWindowsSecurity()) { Note(SecurityNotOpened); return; }
        _securityOpened = Clock();
        if (_status.NoteSecurityOpened() && _shown is { Reading: null } && !_asking) { ApplyView(_status.Show(null, Clock())); }
    }

    private DateTimeOffset _securityOpened = DateTimeOffset.MinValue;

    /// <summary>How long after a button took another's place a press is still the one before's (<c>DESIGN_SYSTEM.md</c> section 6).</summary>
    internal static readonly TimeSpan SecondPress = TimeSpan.FromMilliseconds(500);

    internal const string SecurityNotOpened = "Windows Security did not open. Try again.";

    /// <summary>Forgets the block and looks again. A program the antivirus took away is then said to be missing; otherwise Start sharing is offered.</summary>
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
            // the next look shows what is true
        }
        finally
        {
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                if (_shown is { } view) { ApplyView(view); }
                bool moved = FocusManager.GetFocusedElement(this) is UIElement { IsEnabled: true, IsVisible: true } now && now != this && now != AScroll && now != AAction && now != ASecond;   // by the person, while it looked
                if (!moved) { FocusAfterItsButton(); }   // Windows took the keyboard off it while it was disabled
            }
        }
    }

    private void ShowAboutWindow() => OpenAbout();

    private void OpenAbout(bool showNews = false)
    {
        if (_about is { } open)
        {
            if (open.WindowState == WindowState.Minimized) { open.WindowState = WindowState.Normal; }
            _ = open.Activate();
            return;
        }
        _about = new AboutWindow(News) { Owner = this, OpensWhatsNew = showNews };
        if (!_status.AccountCanApprove) { _about.ForStandardAccount(); }   // no answer may name a button this account does not have
        try { _ = ShowModal(_about); }
        finally { _about = null; }
    }

    internal Func<Window, bool?> ShowModal { get; set; } = window =>
    {
        using (ModalOwner.Hold(window.Owner)) { return window.ShowDialog(); }
    };

    internal Func<SnowflakeSettings, SettingsWindow> NewSettingsWindow { get; set; } = current => new SettingsWindow(current, null, SignInStart.Read(), ReleaseChoice.Read());

    private void ShowSettingsWindow(SnowflakeSettings current, Func<Task<int?>> speed)
    {
        SettingsWindow window = MakeSettingsWindow(current, speed);
        window.Owner = this;
        window.Closed += (_, _) => _settingsOpen = false;
        using (ModalOwner.Hold(this)) { _ = window.ShowDialog(); }
    }

    internal SettingsWindow MakeSettingsWindow(SnowflakeSettings current, Func<Task<int?>> speed)
    {
        SettingsWindow window = NewSettingsWindow(current);
        window.ReadSpeed = speed;
        window.NotTheSavedOnes = ReferenceEquals(current, SnowflakeSetup.StartingSettings);
        if (!_status.AccountCanApprove) { window.ForStandardAccount(); }   // Remove included
        if (NewestView()?.Action == ControlAction.OpenSettings) { window.AfterReset(); }   // sharing waits for this save, also with nothing changed
        window.ShowCost(_shown?.Reading?.ConnectionCost ?? ConnectionCost.NotReported);
        window.HelpingNow = HelpingNow;   // sharing can pause or continue while it is open
        window.HelperEnded = _status.NoteSettings;
        return window;
    }

    /// <summary>
    /// Whether removing sharing now would move anyone to another volunteer's computer. Sharing that has not answered yet, or is starting while Windows says its service is up,
    /// may be helping someone, so the question still says so.
    /// </summary>
    internal bool HelpingNow() => _shown switch
    {
        { Reading: { } reading } => reading.State == ProxyState.Running,
        { Summary.IsOnElsewhere: true } => true,   // whether or not its servers answered an hour ago
        { Summary: { } known } when known.Headline == SnowflakeSummary.NotAnsweringYet.Headline => true,
        { Summary.Level: SummaryLevel.Problem } or { Action: ControlAction.Start or ControlAction.PutRight or ControlAction.OpenSettings } => false,   // Windows says it is stopped, missing or blocked
        { Summary: { Level: SummaryLevel.Paused, IsLooking: false } known } => known.Headline == SnowflakeSummary.StartingUp.Headline && _status.IsServiceUp,   // stopped with no button for this account, or starting
        _ => true,
    };

    internal const string NothingChanged = "Nothing was changed.";

    internal const string SettingsUnreadable = "Settings could not be read. Try again.";

    internal const string SettingsUnreadableWhy = "If it happens again, save a log file from About.";

    internal const string SettingsNotOpened = "Settings did not open. Try again.";

    /// <summary>
    /// Every note a press can leave in the hero's line. Each is held to the line's eight words, except the refused start, which says in full what to do; a test counts them.
    /// </summary>
    internal static IEnumerable<string> AllNotes =>
        Enum.GetValues<ControlResult>().SelectMany(r => Enum.GetValues<ControlAction>().Select(a => SnowflakeServiceControl.Sentence(r, a))).Where(s => s.Length > 0).Distinct().Concat([NothingChanged, SettingsUnreadable, SettingsNotOpened, StillWorking, SecurityNotOpened, ElevatedProgressModel.NothingChangedLine, ElevatedProgressModel.PartDoneLine]);

    internal void NoteStartAccepted(DateTimeOffset at) => StartAccepted(at);

    /// <summary>Drops "Starting up" and shows the view from before the press. If the tray's own press still waits for Windows it stays.</summary>
    private void NotStarted(ProxyView? before)
    {
        _status.NoteStartNotAccepted();
        if (_status.IsStartWaiting && _status.Current is { } waiting) { ApplyView(waiting); }
        else if (before is not null) { ApplyView(before); }
    }

    /// <summary>"Starting up" until the proxy answers. Windows is asked at the next poll, so a slow start is not taken for a failed one.</summary>
    private void StartAccepted(DateTimeOffset at)
    {
        _status.NoteStartAccepted(at);
        _probedAt = DateTimeOffset.MinValue;
    }

    internal const string StillWorking = "Still working. Try again in a moment.";

    /// <summary>The tray's Start sharing where something has to be put right first.</summary>
    internal async Task PutRightFromTrayAsync()
    {
        if (BringProgressForward()) { return; }
        if (_acting) { Note(StillWorking); return; }
        await PutRightAsync();
    }

    /// <summary>A progress window comes forward instead: About over it would switch it off.</summary>
    internal void ShowAboutFromTray()
    {
        if (BringProgressForward()) { return; }
        ShowAbout();
    }

    /// <summary>A progress window comes forward instead, as for About.</summary>
    internal void ShowConnectionsFromTray()
    {
        if (BringProgressForward()) { return; }
        ShowConnections();
    }

    internal void NoteNotInstalled() => _status.NoteNotInstalled();

    /// <summary>
    /// Leaves how a helper run ended in the hero's line, so it is still there after the progress window closes: nothing when it worked, else a short true sentence
    /// (<see cref="FailureLine"/>). The whole reason is on the progress window.
    /// </summary>
    private void NoteHowItEnded(ElevatedOutcome outcome)
    {
        if (outcome.Result.Done || outcome.Result.Reason == SnowflakeSummary.SettingsWereResetSentence) { Note(string.Empty); }
        else if (outcome.Declined) { Note(NothingChanged); }
        else
        {
            string line = FailureLine(outcome.Result);
            string reason = outcome.Result.Reason?.Trim() ?? string.Empty;
            // The full reason is longer than the line, so it goes behind Learn more. The note's minute starts when the progress window closes, not when the run ended.
            Note(line, Timeout.InfiniteTimeSpan, reason == line ? string.Empty : reason);
            int kept = _noteNumber;
            Task closed;
            try { closed = ProgressClosed(); }
            catch (InvalidOperationException) { closed = Task.CompletedTask; }
            if (closed.IsCompleted) { KeepFailureFor(kept); }
            else { _ = closed.ContinueWith(_ => Dispatcher.InvokeAsync(() => KeepFailureFor(kept)), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default); }
        }
    }

    /// <summary><see cref="DateTimeOffset.MaxValue"/> while the note waits for the progress window to close.</summary>
    internal DateTimeOffset NoteUntil => _noteUntil;

    /// <summary>Note number <paramref name="kept"/> stays for <see cref="FailureNoteDuration"/> from now, unless another has taken its place.</summary>
    private void KeepFailureFor(int kept)
    {
        if (kept == _noteNumber && _note.Length > 0) { _noteUntil = Clock() + FailureNoteDuration; }
    }

    /// <summary>Completes when the progress window a run left on screen is closed, or at once if there is none.</summary>
    internal Func<Task> ProgressClosed { get; set; } = null!;

    private Task WhenProgressClosed()
    {
        ProgressWindow? open = OwnedWindows.OfType<ProgressWindow>().LastOrDefault(p => p.IsVisible);
        if (open is null) { return Task.CompletedTask; }
        TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        open.Closed += (_, _) => closed.TrySetResult();
        return closed.Task;
    }

    /// <summary>The progress window's line if it fits (<see cref="HeroLineWords"/>), else "Nothing was changed." or "It may be only part done."</summary>
    internal static string FailureLine(ElevatedResult result) => ElevatedProgressModel.FailureLine(result, HeroLineWords);

    /// <summary>The design's rule, counted by <c>WordBudgetTests</c>.</summary>
    internal const int HeroLineWords = 8;

    /// <summary>How far a press got with the helper: it decides what can truthfully be said when something throws.</summary>
    private enum Helper
    {
        /// <summary>Nothing can have been changed.</summary>
        NotAsked,

        /// <summary>What it did is not known.</summary>
        Asked,

        /// <summary>Only the look at the result failed, and the next reading shows that.</summary>
        Answered,
    }

    /// <summary>"Nothing was changed" only if the helper was never asked; after that it may be only part done. The exception's own text is never shown or kept.</summary>
    private void NoteFailedBefore(Helper helper)
    {
        if (helper == Helper.Answered) { return; }
        ElevatedResult result = helper == Helper.NotAsked
            ? new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true)
            : new ElevatedResult(false, ElevatedFlow.DidNotFinish, Undone: false);
        NoteHowItEnded(new ElevatedOutcome(result, Declined: false));
    }

    internal const string CheckingStatus = "Checking";

    /// <summary>
    /// Shows <paramref name="text"/> in place of the state's line (empty clears it) and <paramref name="why"/> behind Learn more. It stays ten seconds;
    /// <see cref="Timeout.InfiniteTimeSpan"/> keeps it until it is given a time.
    /// </summary>
    internal void Note(string text, TimeSpan? keep = null, string why = "")
    {
        _noteNumber++;
        _note = text;
        _noteMore = text.Length == 0 ? string.Empty : why;
        _noteUntil = text.Length == 0 ? DateTimeOffset.MinValue : keep == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : Clock() + (keep ?? NoteDuration);
        _noteLevel = AHero.Level;   // the note goes when this changes
        _noteAction = _action;
        _why = _noteMore;
        ShowMore();
        if (text.Length == 0) { return; }
        AHero.Line = text;   // now, not at the next reading
        AHero.AnnounceAgain();   // a second try that fails for the same reason is still news
    }

    private SummaryLevel _noteLevel;
    private ControlAction _noteAction;
    private string _noteMore = string.Empty;
    private int _noteNumber;

    /// <summary>What a press does to the service.</summary>
    internal Func<ControlAction, CancellationToken, Task<ControlResult>> RunAction { get; set; } = (action, cancel) =>
    {
        if (TestRunAction is { } fake) { return fake(action, cancel); }
        RealPc.Counts.Reached(RealPcSeam.ServiceAction);
        return SnowflakeServiceControl.SwitchAsync(action, cancel);
    };

    internal static Func<ControlAction, CancellationToken, Task<ControlResult>>? TestRunAction { get; set; }

    /// <summary>The service takes a moment to change its page after a press.</summary>
    internal TimeSpan Settle { get; set; } = TimeSpan.FromMilliseconds(1500);

    internal bool IsActing => _acting;

    /// <summary>Only while the window is visible and not minimised.</summary>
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
            // Show what is known now, not what was shown when it went. No lock-in, since that change was not seen.
            _wasWatching = false;
            _shown = null;
            ApplyView(now);
        }
        _ = AskAsync();
        _ = CheckSharingAsync();   // an update brings a newer sharing program with it
    }

    /// <summary>With the ellipsis the design gives a button that asks a question first. Its name for a screen reader stays without.</summary>
    internal static string AsksFirst(string words) => words + ProgressLine.Ellipsis;

    private Task? _sharingCheck;
    private SharingProgramPresence _presenceAtLook = SharingProgramPresence.Unknown;

    /// <summary>Whether sharing's folder and program are on disk. It does not read the program, so it is cheap enough for every poll.</summary>
    internal Func<SharingProgramPresence> ProgramPresence { get; set; } = SharingProgramReader.Presence;

    /// <summary>Whether the sharing program in use is the one that comes with this version.</summary>
    internal Func<CancellationToken, Task<SharingProgramState>> ReadSharingProgram { get; set; } = SharingProgramReader.ReadAsync;

    /// <summary>Joins a look already under way. What it finds decides what Start sharing has to do first (<see cref="ProxyStatus.NoteProgram"/>).</summary>
    internal Task CheckSharingAsync() => _sharingCheck is { IsCompleted: false } running ? running : _sharingCheck = LookAtSharingAsync();

    /// <summary>Never joins a look under way: that one may predate a change such as a finished update.</summary>
    private async Task LookAgainAtSharingAsync()
    {
        if (_sharingCheck is { IsCompleted: false } running) { await running; }
        await CheckSharingAsync();
    }

    private async Task LookAtSharingAsync()
    {
        SharingProgramState state;
        _presenceAtLook = ProgramPresence();   // before the look, so a change while it reads is seen next time
        try { state = await ReadSharingProgram(_closed); }
        catch (Exception e) when (e is not OutOfMemoryException) { state = SharingProgramState.Unknown; }
        if (_closed.IsCancellationRequested) { return; }
        if (!_status.NoteProgram(state) || _shown is not { } shown || _asking) { return; }
        // With no numbers on show the first minutes' patience still holds: a program that is as it should be is no reason to say that sharing cannot be checked.
        ProxyView? view = shown.Reading is null ? _status.Observe(null, Clock(), forWindow: true) : _status.Show(shown.Reading, shown.Taken);
        if (view is not null) { ApplyView(view); }
    }

    /// <summary>
    /// Notes what Windows says about the service when the proxy gave no reading. Stopped or paused offers Start sharing at once; one that is starting keeps the grace period.
    /// A delayed-start service reads as stopped until its delay ends, so the window asks again at every poll meanwhile.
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
                // Stopped may be a program that is gone. Looked at once a stop, and again when the folder or the program comes or goes.
                if (newlyStopped || ProgramPresenceChanged()) { await LookAgainAtSharingAsync(); }
                break;
            case ControlResult.Done: _status.NoteStopped(false); break;
            case ControlResult.Changing: _status.NoteChanging(); break;
            default: _status.NotePaused(); break;
        }
    }

    private bool ProgramPresenceChanged()
    {
        if (_acting) { return false; }
        SharingProgramPresence now = ProgramPresence();
        return now != SharingProgramPresence.Unknown && now != _presenceAtLook;
    }

    internal Task PollAsync() => AskAsync();

    internal Func<CancellationToken, Task<SnowflakeReading?>> Read { get; set; } = cancel =>
    {
        if (TestRead is { } fake) { return fake(cancel); }
        RealPc.Counts.Reached(RealPcSeam.ProxyRead);
        return SnowflakeProxy.ReadAsync(cancel);
    };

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
            catch (OperationCanceledException) { return; }
            catch (Exception) { /* counts as no reading */ }
            if (reading is null && Clock() - _probedAt > (_status.WatchesForStart(Clock()) || ResetMayHaveEnded ? ProbeWhileStopped : ProbeInterval))
            {
                _probedAt = Clock();   // is there a proxy here at all?
                try { await NoteWhatWindowsSays(await Probe(_closed)); }
                catch (OperationCanceledException) { return; }
                catch (Exception) { /* the usual Start button stays */ }
            }
            if (reading is not null && Clock() - _countsAt > CountsEvery)
            {
                _countsAt = Clock();   // it reads the settings file and the start of two lists
                try { CountsOn = await Task.Run(ReadCountsOn, _closed); }
                catch (OperationCanceledException) { return; }
                catch (Exception) { CountsOn = false; }
            }
            ProxyView? view = _status.Observe(reading, Clock(), forWindow: true);   // null: one missed poll after a good one, or still in the first minutes
            if (view is not null) { ApplyView(view); }
        }
        finally
        {
            _asking = false;
        }
    }
}