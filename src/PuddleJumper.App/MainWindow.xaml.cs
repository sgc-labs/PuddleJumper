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
/// The main window: what Puddle Jumper is doing, the people helped and the data sent and received for them,
/// with the details behind Learn more and the state's one action in the footer. It polls the local proxy every few seconds while on screen, and not while minimised or hidden.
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
        InitializeComponent();
        BrandWindow.ColourTitleBar(this, hideTitle: true);   // the band says the name, so the title bar's text is drawn in the bar's own colour (the window keeps its Title)
        AHeader.Mark = NewMark();
        AskYesNo = AskInWindow;
        RunPutRight = PutRightWithHelper;
        RunOpenSettings = OpenSettingsWithHelper;
        OfferNewVersion = () => ConfirmWindow.Ask(AppName, this, ConfirmWords.OpenNewVersion);
        ShowSettings = ShowSettingsWindow;
        ShowAbout = ShowAboutWindow;
        ProgressClosed = WhenProgressClosed;
        CancellationTokenSource cancel = new();
        _closed = cancel.Token;
        ScrollAccess.KeyboardReachable(AScroll, "What Puddle Jumper is doing, scrolling text");
        ShowSummary(SnowflakeSummary.Looking, SnowflakeSummary.Looking.Line);   // until the first answer it is looking, not "not running"
        _timer.Tick += async (_, _) => await AskAsync();
        IsVisibleChanged += (_, _) => { Resume(); ChangedSeen(); SayPc(); };
        StateChanged += (_, _) => Resume();
        _look = (_, e) => { if (Contrast.IsHighContrastSetting(e)) { _ = Dispatcher.InvokeAsync(RefreshLook); } };
        EventHandler found = (_, _) => ShowRelease();
        News.Found += found;
        ShowRelease();   // one found before the window was made is on show from the start
        Closed += (_, _) =>
        {
            News.Found -= found;
            _timer.Stop();
            SystemParameters.StaticPropertyChanged -= _look;
            cancel.Cancel();
            cancel.Dispose();
        };
    }

    private readonly System.ComponentModel.PropertyChangedEventHandler _look;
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

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        SystemParameters.StaticPropertyChanged += _look;   // high contrast switched on or off while it is open: the title bar and the mark follow at once
    }

    /// <summary>Draws what Windows' high contrast changes again (it was switched on or off): the title bar, and the mark.</summary>
    internal void RefreshLook()
    {
        BrandWindow.ColourTitleBar(this, hideTitle: true);   // high contrast gets Windows' own title bar, and the brand's title bar comes back with it
        AHeader.Mark = NewMark();
    }

    /// <summary>The app's own mark for the band: the picture of the logo, still (the one in About is the one that moves), named for a screen reader.</summary>
    internal static MarkView NewMark()
    {
        MarkView mark = new()
        {
            Width = 36,
            Height = 36,
            Child = PuddleJumperMark.Create(still: true).Root,
            Stretch = Stretch.Uniform,
        };
        AutomationProperties.SetName(mark, "Puddle Jumper's logo");
        return mark;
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
        // The lock-in (DESIGN_SYSTEM.md section 9.3): plays when sharing connects after this window showed it paused or not working,
        // never for the state the window opened on or was still checking. The hero plays it only when visible and Windows allows motion.
        if (summary.Level == SummaryLevel.Good && before is { Summary: { IsLooking: false, Level: SummaryLevel.Paused or SummaryLevel.Problem } }) { _ = AHero.LockIn(); }
        ShowFigures(summary.StartsInWindow ? null : reading);   // before the first Start there is nothing to count, and two zeros beside what to read first would only be in the way
        ShowPast(reading?.PastMonths ?? []);
        string countries = reading is null || !CountsOn ? string.Empty : CountryNames.Sentence(reading.Countries);   // nothing at all while the proxy does not count by country
        ACountries.Text = countries;
        ACountries.Visibility = countries.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        // nothing to say it of where there are no numbers, and the time is when it was looked at, not when anything last changed
        AUpdated.Text = summary.HasNoSharingHere ? string.Empty : "Checked " + taken.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
        bool actionHadFocus = AAction.IsKeyboardFocused;
        AAction.Visibility = _action == ControlAction.None ? Visibility.Hidden : Visibility.Visible;   // hidden, not collapsed: the footer keeps its height in every state, so nothing in it moves
        ACheckAgain.Visibility = _action == ControlAction.OpenSecurity ? Visibility.Visible : Visibility.Collapsed;
        // a notice with nothing to press waits for the note after an update, which is put away for good; one with a button comes first
        bool changedFirst = summary.Notice is { Action: PcNoticeAction.None } && summary.Level != SummaryLevel.Problem && News.UpdatedNoteWanted && News.Updated is not null;
        ShowPc(changedFirst ? null : summary.Notice);
        ShowChanged(room: (summary.Notice is null || changedFirst) && !summary.IsLooking && summary.Level != SummaryLevel.Problem);   // a problem keeps the footer to itself: its buttons need the row; before the first answer it is not known
        // ... but a footer with nothing in it (no button, no time, no note: there is nothing here for this account) is not drawn at all, rather than as an empty bar
        AFooter.Visibility = _action == ControlAction.None && AUpdated.Text.Length == 0 && AChanged.Visibility != Visibility.Visible && summary.Notice is null ? Visibility.Collapsed : Visibility.Visible;
        ACheckAgain.IsEnabled = !_acting;
        string start = summary.Headline == SnowflakeSummary.StartingSoon.Headline ? StartNowLabel : TrayModel.StartSharing;   // Windows starts it shortly anyway: the button says it does not wait
        string label = _action switch
        {
            ControlAction.Stop => TrayModel.StopSharing,
            ControlAction.GetUpdate => RefusalFixes.InstallAgain.ButtonText,
            ControlAction.OpenSecurity => OpenSecurityLabel,
            _ => start,
        };
        AAction.Content = label;
        AutomationProperties.SetName(AAction, label);
        AutomationProperties.SetHelpText(AAction, _action switch
        {
            ControlAction.Stop => SwitchNotes.StopHelp,
            ControlAction.PutRight => SwitchNotes.PutRightHelp,
            ControlAction.GetUpdate => DownloadPageHelp,
            ControlAction.OpenSecurity => string.Empty,   // its label says it
            _ => SwitchNotes.StartHelp,
        });
        DressButtons();
        AAction.IsEnabled = !_acting;
        bool settingsHadFocus = ASettings.IsKeyboardFocused;
        ASettings.Visibility = summary.OffersSettings ? Visibility.Visible : Visibility.Collapsed;   // nothing to change before it is set up, nor while it is still checking whether it is (the tray's menu has no Settings then either)
        if (_settingsAsk != summary.SettingsAskFirst)
        {
            _settingsAsk = summary.SettingsAskFirst;
            ActionButton.Shield(ASettings, _settingsAsk);
            AutomationProperties.SetHelpText(ASettings, _settingsAsk ? SwitchNotes.PutRightHelp : string.Empty);
        }
        KeepFocus(actionHadFocus, settingsHadFocus);   // last: only once every button is there or gone is it known where the keyboard can go
    }

    private bool _settingsAsk;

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
        AHero.Status = summary.IsLooking ? CheckingStatus : string.Empty;
        if (quiet) { AHero.SetLineQuietly(line); }
        else { AHero.Line = line; }
        AHero.Headline = summary.Headline;   // last: the hero tells a screen reader about each change, and the headline is what it should end on
        ShowMore(summary, why);
    }

    /// <summary>What is behind Learn more: the state's reason and what to do about it, after what a note adds (<paramref name="why"/>), closed until the person opens it.</summary>
    private void ShowMore(SnowflakeSummary summary, string why)
    {
        string more = why.Length == 0 ? summary.More : summary.More.Length == 0 ? why : why + Environment.NewLine + Environment.NewLine + summary.More;
        ADetails.Text = more;
        ALearn.Visibility = more.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (more.Length == 0) { ALearn.IsExpanded = false; }
    }

    /// <summary>Shows the two figures, or nothing while there is no reading (the numbers of a proxy that did not answer would be a guess).</summary>
    private void ShowFigures(SnowflakeReading? reading)
    {
        AFigures.Visibility = reading is null ? Visibility.Collapsed : Visibility.Visible;
        if (reading is null) { return; }
        IReadOnlyList<SnowflakeSummary.Figure> figures = SnowflakeSummary.Figures(reading);
        Fill(AToday, figures[0]);
        Fill(ASince, figures[1]);
    }

    /// <summary>The months on show, so the rows are made again only when they are different ones: a person reading them is not disturbed by each look at the proxy.</summary>
    private IReadOnlyList<PastMonth> _past = [];

    /// <summary>Shows the finished months, newest first, or nothing when there are none.</summary>
    private void ShowPast(IReadOnlyList<PastMonth> months)
    {
        APast.Visibility = months.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (months.Count == 0) { APast.IsExpanded = false; }
        if (months.SequenceEqual(_past)) { return; }
        _past = months;
        APastRows.Children.Clear();
        foreach (PastMonth month in months) { _ = APastRows.Children.Add(PastRow(month)); }
        APastState.Text = string.Empty;   // what was copied is no longer what is on show
        APastState.Visibility = Visibility.Collapsed;
    }

    private static EdgeRow PastRow(PastMonth month)
    {
        TextBlock title = new() { Text = month.Title };
        title.SetResourceReference(StyleProperty, "Brand.Style.Text.Body");
        TextBlock detail = new() { Text = month.Detail };
        detail.SetResourceReference(StyleProperty, "Brand.Style.Text.Secondary");
        return new EdgeRow { Gap = 12, Margin = new Thickness(0, 4, 0, 4), Children = { title, detail } };
    }

    /// <summary>Said when the past months are on the clipboard.</summary>
    internal const string PastCopied = "Copied.";

    /// <summary>Said when they are not: another program was using the clipboard.</summary>
    internal const string PastNotCopied = "Could not copy. Try again.";

    private void OnCopyPast(object sender, RoutedEventArgs e)
    {
        APastState.Visibility = Visibility.Visible;
        LiveRegion.Say(APastState, CopyToClipboard(PastMonths.CopyText(_past)) ? PastCopied : PastNotCopied, always: true);   // again, if it is pressed again
        APastState.UpdateLayout();   // it was not there a moment ago, and it is under the button, which may be at the foot of what is seen
        APastState.BringIntoView();
    }

    /// <summary>Puts text on the clipboard; false when Windows would not (another program has it open). A test sets its own.</summary>
    internal Func<string, bool> CopyToClipboard { get; set; } = text =>
    {
        if (TestCopyToClipboard is { } fake) { return fake(text); }
        RealPc.Counts.Reached(RealPcSeam.Clipboard);
        try { Clipboard.SetText(text); return true; }
        catch (System.Runtime.InteropServices.ExternalException) { return false; }
    };

    /// <summary>Test override for <see cref="CopyToClipboard"/> in every window unless a test sets its own; null in the app.</summary>
    internal static Func<string, bool>? TestCopyToClipboard { get; set; }

    private static void Fill(StatTile tile, SnowflakeSummary.Figure figure)
    {
        tile.Header = figure.Label;
        tile.Content = figure.Number;
        tile.Detail = figure.Detail;
        AutomationProperties.SetName(tile, figure.Spoken);   // "5 connections today, 350 KB data used": the number and its unit are one phrase
    }

    /// <summary>
    /// Moves keyboard focus to the next button when the focused action button or Settings is hidden.
    /// The first time an action is offered and nothing has focus, focuses it so Enter or Space does it.
    /// </summary>
    private void KeepFocus(bool actionHadFocus, bool settingsHadFocus)
    {
        if ((actionHadFocus && !AAction.IsVisible) || (settingsHadFocus && !ASettings.IsVisible))
        {
            _ = (ASettings.IsVisible ? ASettings : AAbout).Focus();
            return;
        }
        if (_focused || !AAction.IsVisible || !AAction.IsEnabled) { return; }
        _focused = true;   // once: never take the focus from where the person has since put it
        if (Keyboard.FocusedElement is null || Keyboard.FocusedElement == this) { _ = AAction.Focus(); }
    }

    private async void OnAction(object sender, RoutedEventArgs e)
    {
        ControlAction action = _action;
        if (_acting || action == ControlAction.None) { return; }
        switch (action)
        {
            case ControlAction.GetUpdate: OpenDownloadPage(); return;
            case ControlAction.OpenSecurity: OpenSecurityPressed(); return;
            case ControlAction.PutRight: await PutRightAsync(); return;
            default: await SwitchAsync(action); return;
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
        bool hadFocus = AAction.IsKeyboardFocused;
        AAction.IsEnabled = false;
        Press press = new(this);
        try { await work(press); }
        catch (OperationCanceledException)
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
                AAction.IsEnabled = true;
                if (hadFocus) { RefusalFixes.FocusAfterProgress(this, () => AAction.IsVisible ? AAction : this); }   // a disabled button loses the keyboard focus; keep it somewhere, once a progress window is closed
            }
        }
    }

    /// <summary>Tells the status what Windows answered to a Start or a Stop.</summary>
    private async Task TakeAsync(ControlResult result, ControlAction action, Press press)
    {
        bool first = !_status.HasStarted();
        if (action == ControlAction.Start && result == ControlResult.Done)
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
            default: break;
        }
    }

    /// <summary>Whether the hero itself says what a press came to, so that no note is needed: sharing missing, switched off, its program gone, or blocked.</summary>
    private bool HeroSays(ControlResult result) => result is ControlResult.NotInstalled or ControlResult.SwitchedOff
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
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeInstall.OperationName, PutRightArguments(RealPc.UserSid()), cancel, RefusalFixes.StartSharing, start);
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

    private async void OnSettings(object sender, RoutedEventArgs e) => await OpenSettingsAsync();

    // another press or the tray may have got in while Settings waited for an answer
    private bool TakenWhileAsking() => _acting || _settingsOpen || _closed.IsCancellationRequested || BringProgressForward();

    /// <summary>
    /// Opens Settings from the window or the tray menu, never twice and not while a button press is working; brings a run's progress window forward instead when one is up.
    /// Settings is offered only where there are settings this account may see, by the tray menu's rule (<see cref="SettingsOffered"/>).
    /// When nothing is known yet (the tray just showed the window at sign-in), it asks once and waits, and says "Still working" if it is still checking.
    /// Where there are none, the window says how sharing is and offers its own button.
    /// </summary>
    internal async Task OpenSettingsAsync()
    {
        if (BringProgressForward() || _acting || _settingsOpen) { return; }
        if (!SettingsOffered(out bool unknown))
        {
            if (!unknown) { return; }
            try { await AskAsync(waitIfBusy: true); }
            catch (OperationCanceledException) { return; }   // the window was closed while it waited
            if (TakenWhileAsking()) { return; }
            if (!SettingsOffered(out unknown))
            {
                if (unknown) { Note(StillWorking); }
                return;
            }
        }
        if (NewestView()?.Summary.SettingsAskFirst == true && !await OpenToThisAccountAsync()) { return; }
        try
        {
            SnowflakeSettings? current = ReadSettings();
            if (current is null)
            {
                Note(SettingsUnreadable, why: SettingsUnreadableWhy);
                return;
            }
            _acting = true;
            int? speed;
            try { speed = await Task.Run(ReadSpeedMbit); }   // Windows' management interface can take seconds: never on the window's thread
            finally { _acting = false; }
            _settingsOpen = true;
            try
            {
                ShowSettings(current, speed is { } old ? SnowflakeProxy.SpeedInForce(current.RateMbit, old) : null);   // while both apply the lower holds, so that is the one shown
            }
            finally { _settingsOpen = false; }
            _countsAt = DateTimeOffset.MinValue;   // the lists may have been added or changed: look again at the next answer
            _ = AskAsync();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Note(SettingsNotOpened);   // never an unhandled exception from a button
        }
    }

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
            else if (!outcome.Declined && outcome.Result.Why == ElevatedWhy.None) { _status.NoteSettingsRefused(); }   // one with a reason (busy) is worth another try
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

    private void OnAbout(object sender, RoutedEventArgs e) => ShowAbout();

    /// <summary>
    /// Opens the download page in the browser: the "Needs an update" button, since only a newer version can read a state this one does not know.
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

    /// <summary>The newer version found while the app runs, shared with the timed check, the tray and About.</summary>
    internal ReleaseNews News { get; }

    /// <summary>The card's line saying a newer version is out.</summary>
    internal static string ReleaseLine(ReleaseVersion newer)
    {
        ArgumentNullException.ThrowIfNull(newer);
        return "Puddle Jumper " + newer.Text + " is out.";
    }

    /// <summary>Shows the card for a newer version once one is found and its note was not put away; said to a screen reader as it appears or changes, without moving the keyboard.</summary>
    private void ShowRelease()
    {
        if (!News.NoteWanted || News.Newer is not { } newer) { return; }
        ARelease.Visibility = Visibility.Visible;   // shown before it is said, so a screen reader can find what it was told about
        DressButtons();   // its button is the main one, unless a problem with a button of its own is on show
        LiveRegion.Say(AReleaseText, ReleaseLine(newer));
    }

    /// <summary>The card's button: the fixed download page, in the browser.</summary>
    private void OnGetRelease(object sender, RoutedEventArgs e) => OpenDownloadPage();

    /// <summary>Later: the card goes away while the app runs, in this window and any opened after it, until a newer version is found. The keyboard moves to the footer's button.</summary>
    private void OnReleaseLater(object sender, RoutedEventArgs e)
    {
        News.PutAwayNote();
        ARelease.Visibility = Visibility.Collapsed;
        DressButtons();   // the footer action is the main button again
        _ = AAction.IsVisible ? AAction.Focus() : Focus();   // the button went with the keyboard on it: keep it somewhere
    }

    /// <summary>The note's line after an update: "Updated to 0.9.2."</summary>
    internal static string ChangedLine(ReleaseVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return "Updated to " + version.Text + ".";
    }

    /// <summary>Shows the note that Puddle Jumper was updated in the footer, in the time's place, from the first start after an update until it is put away.</summary>
    /// <param name="room">False while the state needs the whole footer, or is not known yet: the note waits.</param>
    private void ShowChanged(bool room)
    {
        bool show = room && News.UpdatedNoteWanted && News.Updated is not null;
        bool hadFocus = AChanged.IsKeyboardFocusWithin;
        AUpdated.Visibility = show || APc.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        AChanged.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show)
        {
            AChangedText.Text = ChangedLine(News.Updated!.Version);
            ChangedSeen();
        }
        else if (hadFocus) { _ = AAction is { IsVisible: true, IsEnabled: true } ? AAction.Focus() : AAbout.Focus(); }   // the link went with the keyboard on it: keep it somewhere
    }

    /// <summary>
    /// Once the note has been in a window on screen, the version is remembered, so the next start does not show it again. The first time, the note's line is said
    /// to a screen reader, once the window is drawn: a window made before it is shown, as at a start at sign-in, has nothing on screen to say it from.
    /// </summary>
    private void ChangedSeen()
    {
        if (!IsVisible || AChanged.Visibility != Visibility.Visible) { return; }
        if (!News.UpdatedNoteSeen()) { return; }   // seen, and said, before
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => { if (IsVisible && AChanged.Visibility == Visibility.Visible) { LiveRegion.Announce(AChangedText); } });
    }

    /// <summary>Hide: the note goes away for good. The keyboard moves to the footer's button.</summary>
    private void OnChangedHide(object sender, RoutedEventArgs e) => PutAwayChanged();

    /// <summary>What's new: the note goes away for good, and About opens with what this version added open and in view.</summary>
    private void OnChangedOpen(object sender, RoutedEventArgs e)
    {
        PutAwayChanged();
        OpenAbout(showNews: true);
    }

    private void PutAwayChanged()
    {
        _ = News.UpdatedNoteSeen();
        News.PutAwayUpdatedNote();
        ShowPc(_shown?.Summary.Notice);   // one that waited for the note
        ShowChanged(room: false);
        AFooter.Visibility = _pcNotice is null && _action == ControlAction.None && AUpdated.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    private PcNotice? _pcNotice;

    /// <summary>Shows a notice about this PC in the footer, in the time's place, or takes it away.</summary>
    private void ShowPc(PcNotice? notice)
    {
        if (Equals(notice, _pcNotice)) { return; }
        bool hadFocus = APcOpen.IsKeyboardFocused;
        _pcNotice = notice;
        APc.Visibility = notice is null ? Visibility.Collapsed : Visibility.Visible;
        APcText.Text = notice?.Text ?? string.Empty;
        APcText.Visibility = APcText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (notice is { Action: not PcNoticeAction.None }) { APcOpen.Content = PcButton(notice.Action); }
        APcOpen.Visibility = notice is null or { Action: PcNoticeAction.None } ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetHelpText(APcOpen, notice?.Action switch
        {
            PcNoticeAction.FirewallSettings => ElevatedFix.FirewallSettings.HelpText,
            PcNoticeAction.FirewallRules => RulesHelp,
            _ => string.Empty,
        });
        if (hadFocus && !APcOpen.IsVisible) { _ = AAction is { IsVisible: true, IsEnabled: true } ? AAction.Focus() : AAbout.Focus(); }   // the link went with the keyboard on it: keep it somewhere
        if (APcText.Text.Length == 0) { _pcSaid = string.Empty; }
        SayPc();
    }

    private string _pcSaid = string.Empty;

    /// <summary>Says the notice's words to a screen reader, once, as soon as they are on screen: a window in the tray has nothing on screen to say them from.</summary>
    private void SayPc() => _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        if (!IsVisible || !APcText.IsVisible || APcText.Text == _pcSaid) { return; }
        _pcSaid = APcText.Text;
        LiveRegion.Announce(APcText);
    });

    /// <summary>The words on the notice's one button.</summary>
    internal static string PcButton(PcNoticeAction action) => action switch
    {
        PcNoticeAction.FirewallSettings or PcNoticeAction.FirewallRules => ElevatedFix.FirewallSettings.ButtonText,
        PcNoticeAction.NetworkSettings => OpenNetworkLabel,
        _ => string.Empty,
    };

    /// <summary>What a screen reader says after the button while a rule blocks sharing.</summary>
    internal const string RulesHelp = "Opens Windows Security. The rule is in Advanced settings.";

    /// <summary>The button while this PC is offline.</summary>
    internal const string OpenNetworkLabel = "Open network settings";

    /// <summary>The network page of Windows' Settings (Microsoft Learn, "Launch Windows Settings").</summary>
    internal const string NetworkSettingsAddress = "ms-settings:network-status";

    /// <summary>Opens the page, and looks at the PC more often for a while, so the notice goes soon after the setting is changed.</summary>
    private void OnPcOpen(object sender, RoutedEventArgs e)
    {
        if (_pcNotice is not { Action: not PcNoticeAction.None } notice) { return; }
        _status.Pc?.Soon(Clock());
        OpenPcSettings(notice.Action);
    }

    /// <summary>Opens Windows' own page for a notice; a test sets its own. When nothing opens, nothing more is said: the words on show say what to change.</summary>
    internal Action<PcNoticeAction> OpenPcSettings { get; set; } = action =>
    {
        if (TestOpenPcSettings is { } fake) { fake(action); return; }
        RealPc.Counts.Reached(RealPcSeam.PcSettings);
        if (action != PcNoticeAction.NetworkSettings) { _ = Task.Run(ElevatedFix.FirewallSettings.OpenAsThePerson); return; }   // off the window's thread, as it asks
        try { _ = AsThePerson.Start(new ProcessStartInfo(NetworkSettingsAddress) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
    };

    /// <summary>Test override for <see cref="OpenPcSettings"/> in every window unless a test sets its own; null in the app.</summary>
    internal static Action<PcNoticeAction>? TestOpenPcSettings { get; set; }

    /// <summary>
    /// Windows Security's address, where a file an antivirus stopped can be allowed (Microsoft Learn, "Launch the Windows Settings app").
    /// No documented address opens Protection history itself, so the words say where it is.
    /// </summary>
    internal const string WindowsSecurityAddress = "ms-settings:windowsdefender";

    /// <summary>The button offered when an antivirus blocked Snowflake.</summary>
    internal const string OpenSecurityLabel = "Open Windows Security";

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

    /// <summary>Opens Windows Security and offers Start again for once Snowflake is allowed. If it does not open, the advice stays on show.</summary>
    private void OpenSecurityPressed()
    {
        if (!OpenWindowsSecurity()) { return; }
        if (_status.NoteProgramBlocked(false) && _shown is { Reading: null } && !_asking) { ApplyView(_status.Show(null, Clock())); }
    }

    /// <summary>
    /// Check again, after an antivirus blocked Snowflake: forgets the block and looks at sharing as it is now. A program the antivirus took away is then
    /// said to be missing; otherwise Start sharing is offered, and a start that is blocked again says so again.
    /// </summary>
    private async void OnCheckAgain(object sender, RoutedEventArgs e)
    {
        if (_acting) { return; }
        _acting = true;
        ACheckAgain.IsEnabled = AAction.IsEnabled = false;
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
                if (!ACheckAgain.IsVisible || !ACheckAgain.IsEnabled) { _ = AAction.IsVisible ? AAction.Focus() : Focus(); }   // the button went with the keyboard on it: keep it somewhere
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
        _about = new AboutWindow { Owner = this, OpensWhatsNew = showNews, News = News, OpenDownloadPage = () => OpenDownloadPage() };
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
        { Summary: { } known } when known.Headline == SnowflakeSummary.NotAnsweringYet.Headline => true,   // it has not answered, and nothing says it is off
        { Summary.Level: SummaryLevel.Problem } or { Action: ControlAction.Start or ControlAction.PutRight } => false,   // no status page, and Windows says it is stopped, missing or blocked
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
        Enum.GetValues<ControlResult>().SelectMany(r => Enum.GetValues<ControlAction>().Select(a => SnowflakeServiceControl.Sentence(r, a))).Where(s => s.Length > 0).Distinct().Concat([NothingChanged, SettingsUnreadable, SettingsNotOpened, StillWorking, ElevatedProgressModel.NothingChangedLine, ElevatedProgressModel.PartDoneLine]);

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
        ShowMore(_shown?.Summary ?? SnowflakeSummary.Looking, _noteMore);   // the reason behind Learn more at once too (or gone with the note), with the state that is on show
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

    /// <summary>Start's label while Windows is about to start sharing by itself (<see cref="SnowflakeSummary.StartingSoon"/>).</summary>
    internal const string StartNowLabel = "Start sharing now";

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
        catch (OperationCanceledException) { return; }   // the window was closed while it looked
        catch (Exception e) when (e is not OutOfMemoryException) { state = SharingProgramState.Unknown; }
        if (_closed.IsCancellationRequested) { return; }
        if (!_status.NoteProgram(state) || _shown is not { } shown || _asking) { return; }
        // With no numbers on show the first minutes' patience still holds: a program that is as it should be is no reason to say that sharing cannot be checked.
        ProxyView? view = shown.Reading is null ? _status.Observe(null, Clock(), forWindow: true) : _status.Show(shown.Reading, shown.Taken);
        if (view is not null) { ApplyView(view); }
    }

    /// <summary>
    /// One main button in the window (<c>DESIGN_SYSTEM.md</c> section 5): while the card for a newer Puddle Jumper leads (<see cref="ReleaseLeads"/>), its Open the download page is the
    /// filled one and the footer action gives way to the secondary look; otherwise the footer action is. Later on the card stays quiet. Where the footer action is itself Open the
    /// download page, the card has no button of its own for it.
    /// </summary>
    private void DressButtons()
    {
        bool hadFocus = AReleaseGet.IsFocused;
        AReleaseGet.Visibility = _action == ControlAction.GetUpdate ? Visibility.Collapsed : Visibility.Visible;
        if (hadFocus && _action == ControlAction.GetUpdate) { FocusManager.SetFocusedElement(this, AAction is { IsVisible: true, IsEnabled: true } ? AAction : AReleaseLater); }   // the same button, in the footer; Later while that one cannot be pressed
        ActionButton.Dress(AAction, removes: false, givesWay: ReleaseLeads, asksForPermission: _action == ControlAction.PutRight);
        ActionButton.Lead(AReleaseGet, ReleaseLeads);
    }

    /// <summary>
    /// True while the card for a newer Puddle Jumper has the window's main button. With a problem on show a button in the footer stays the main one.
    /// </summary>
    internal bool ReleaseLeads => ARelease.Visibility == Visibility.Visible && AReleaseGet.Visibility == Visibility.Visible
        && !(_shown?.Summary.Level == SummaryLevel.Problem && AAction.Visibility == Visibility.Visible);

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