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
        AutomationProperties.SetHelpText(AUpdateNow, SharingUpdateHelp);   // until a look says which of the two it is
        AskYesNo = AskInWindow;
        RunSetUp = SetUpWithHelper;
        RunSwitchOn = SwitchOnWithHelper;
        ConfirmSetUp = ShowSetupNotice;
        OfferNewVersion = () => ConfirmWindow.Ask(AppName, this, ConfirmWords.OpenNewVersion);
        ShowSettings = ShowSettingsWindow;
        ShowAbout = ShowAboutWindow;
        SaveRecord = () => OpenAbout(saveReport: true);
        ProgressClosed = WhenProgressClosed;
        ConfirmUpdate = () => ConfirmWindow.Ask(AppName, this, ConfirmWords.ForSharing(_sharing));
        RunUpdate = UpdateWithHelper;
        ConfirmRemoval = copy => ConfirmWindow.Ask(AppName, this, copy);
        RunRemoval = RemoveWithHelper;
        CancellationTokenSource cancel = new();
        _closed = cancel.Token;
        ScrollAccess.KeyboardReachable(AScroll, "What Puddle Jumper is doing, scrolling text");
        ShowSummary(SnowflakeSummary.Looking, SnowflakeSummary.Looking.Line);   // until the first answer it is looking, not "not running"
        _timer.Tick += async (_, _) => await AskAsync();
        IsVisibleChanged += (_, _) => { Resume(); ChangedSeen(); };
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
    /// The tray's Start sharing (when sharing is switched off), Settings and About reach this window without its buttons, which the progress window holds off,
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
        AutomationProperties.SetName(mark, "Puddle Jumper's logo: a ring seen at an angle, with a small spaceship that has just come out of it");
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
        ShowFigures(reading);
        ShowPast(reading?.PastMonths ?? []);
        string countries = reading is null || !CountsOn ? string.Empty : CountryNames.Sentence(reading.Countries);   // nothing at all while the proxy does not count by country
        ACountries.Text = countries;
        ACountries.Visibility = countries.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        // nothing to update before it is set up, and the time is when it was looked at, not when anything last changed
        AUpdated.Text = summary.HasNoSharingHere ? string.Empty : "Checked " + taken.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
        bool actionHadFocus = AAction.IsKeyboardFocused;
        AAction.Visibility = _action == ControlAction.None ? Visibility.Hidden : Visibility.Visible;   // hidden, not collapsed: the footer keeps its height in every state, so nothing in it moves
        ACheckAgain.Visibility = _action == ControlAction.OpenSecurity ? Visibility.Visible : Visibility.Collapsed;
        ShowChanged(room: !summary.IsLooking && summary.Level != SummaryLevel.Problem);   // a problem keeps the footer to itself: its buttons need the row; before the first answer it is not known
        // ... but a footer with nothing in it (no button, no time, no note: nothing is set up here, or another account set it up) is not drawn at all, rather than as an empty bar
        AFooter.Visibility = _action == ControlAction.None && AUpdated.Text.Length == 0 && AChanged.Visibility != Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetHelpText(ACheckAgain, CheckAgainHelp);
        ACheckAgain.IsEnabled = !_acting;
        string start = summary.Headline == SnowflakeSummary.StartingSoon.Headline ? StartNowLabel : "Start sharing";   // Windows starts it shortly anyway: the button says it does not wait
        AAction.Content = _action switch
        {
            ControlAction.Start => start,
            ControlAction.Continue => "Start sharing",
            ControlAction.SetUp => "Start sharing",
            ControlAction.SwitchOn => "Start sharing",
            ControlAction.SaveRecord => SupportReportFile.ButtonLabel,
            ControlAction.GetUpdate => RefusalFixes.InstallAgain.ButtonText,
            ControlAction.PutBack => AsksFirst("Put back Snowflake"),
            ControlAction.OpenSecurity => OpenSecurityLabel,
            ControlAction.RemoveLeftover => AsksFirst(RemoveLeftoverLabel),
            ControlAction.RemoveSharing => AsksFirst(RemoveSharingLabel),
            _ => "Pause sharing",
        };
        AutomationProperties.SetName(AAction, _action switch
        {
            ControlAction.Start => start,
            ControlAction.Continue => "Start sharing",
            ControlAction.SetUp => "Start sharing",
            ControlAction.SwitchOn => "Start sharing",
            ControlAction.SaveRecord => SupportReportFile.ButtonLabel,
            ControlAction.GetUpdate => RefusalFixes.InstallAgain.ButtonText,
            ControlAction.PutBack => "Put back Snowflake",
            ControlAction.OpenSecurity => OpenSecurityLabel,
            ControlAction.RemoveLeftover => RemoveLeftoverLabel,
            ControlAction.RemoveSharing => RemoveSharingLabel,
            _ => "Pause sharing",
        });
        AutomationProperties.SetHelpText(AAction, _action switch
        {
            ControlAction.Start => "Turns sharing on.",
            ControlAction.Continue => PauseNotes.ContinueHelp,
            ControlAction.SetUp => "Shows what Puddle Jumper shares and with whom, then starts sharing. Windows asks for your permission first.",
            ControlAction.SwitchOn => "Starts sharing again. Windows asks for your permission first.",
            ControlAction.SaveRecord => SupportReportFile.WhatItIs,
            ControlAction.GetUpdate => DownloadPageHelp,
            ControlAction.PutBack => PutBackHelp,
            ControlAction.OpenSecurity => OpenSecurityHelp,
            ControlAction.RemoveLeftover => RemoveLeftoverHelp,
            ControlAction.RemoveSharing => RemoveSharingHelp,
            _ => PauseNotes.PauseHelp,
        });
        DressButtons();
        AAction.IsEnabled = !_acting;
        AUpdateNow.IsEnabled = !_acting;
        KeepFocus(actionHadFocus);
        ASettings.Visibility = summary.HasNoSharingHere || summary.IsLooking ? Visibility.Collapsed : Visibility.Visible;   // nothing to change before it is set up, nor while it is still checking whether it is (the tray's menu has no Settings then either)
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
    /// Moves keyboard focus to the next button when the focused action button is hidden.
    /// The first time an action is offered and nothing has focus, focuses it so Enter or Space does it.
    /// </summary>
    private void KeepFocus(bool hadFocus)
    {
        if (hadFocus && !AAction.IsVisible)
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
        if (action == ControlAction.SetUp) { await SetUpAsync(); return; }
        if (action == ControlAction.SwitchOn) { await SwitchOnAsync(); return; }
        if (action == ControlAction.SaveRecord) { SaveRecord(); return; }
        if (action == ControlAction.GetUpdate) { OpenDownloadPage(); return; }
        if (action == ControlAction.PutBack) { await UpdateSharingAsync(); return; }
        if (action == ControlAction.OpenSecurity) { OpenSecurityPressed(); return; }
        if (action == ControlAction.RemoveLeftover) { await RemoveAsync(ConfirmWords.RemoveLeftover, SnowflakeRemoveMode.PersonRemovingTheirOwn); return; }
        if (action == ControlAction.RemoveSharing) { await RemoveAsync(ConfirmWords.RemoveOthersSharingFor(HelpingNow()), SnowflakeRemoveMode.AdministratorRemovingForEveryone); return; }   // the only place the removal for every account is asked for
        _acting = true;
        bool hadFocus = AAction.IsKeyboardFocused;
        AAction.IsEnabled = AUpdateNow.IsEnabled = false;
        ProxyView? before = _shown;
        bool pressing = action == ControlAction.Start;
        // Show "Starting up" from the press itself: Windows' answer and the wait after it take a few seconds, while the service is already starting.
        if (pressing) { ApplyView(_status.NoteStartPressed(Clock())); }
        try
        {
            ControlResult result = await RunAction(action, _closed);
            if (pressing && result == ControlResult.Done) { StartAccepted(Clock()); }   // the clock the press was noted by
            else if (pressing) { NotStarted(before); }
            pressing = false;
            if (action == ControlAction.Continue && result == ControlResult.Done) { _status.NoteContinueAccepted(); }
            if (action == ControlAction.Pause && result == ControlResult.Done) { _status.NotePaused(); }   // a silent service then says "Paused" with Continue, until Windows says otherwise
            if (action == ControlAction.Start && result == ControlResult.NotInstalled) { _status.NoteNotInstalled(); }
            if (result == ControlResult.ProgramMissing) { await LookAgainAtSharingAsync(); }   // whether the one that comes with the app can be put back, which the window then offers
            if (result == ControlResult.ProgramBlocked) { ShowProgramBlocked(); }   // an antivirus would not let it run, and the window offers Windows Security
            // No note where the hero already says it: nothing set up, the program missing with Put back offered, or blocked with Windows Security offered.
            bool heroSaysIt = result == ControlResult.NotInstalled || (result == ControlResult.ProgramMissing && _status.IsProgramMissing)
                || (result == ControlResult.ProgramBlocked && _shown?.Action == ControlAction.OpenSecurity);
            Note(heroSaysIt ? string.Empty : SnowflakeServiceControl.Sentence(result, action));
            await Task.Delay(Settle, _closed);   // the service takes a moment to change what its page says
            await AskAsync(waitIfBusy: true);
        }
        catch (OperationCanceledException)
        {
            // the window was closed while it worked
        }
        catch (Exception)
        {
            if (pressing) { NotStarted(before); pressing = false; }
            Note(SnowflakeServiceControl.Sentence(ControlResult.Failed));   // never an unhandled exception from a button
        }
        finally
        {
            if (pressing) { _status.NoteStartNotAccepted(); }   // closed while it worked: the tray is not left saying "Starting up" for a press nobody saw end
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                AAction.IsEnabled = AUpdateNow.IsEnabled = true;
                if (hadFocus) { RefusalFixes.FocusAfterProgress(this, () => AAction.IsVisible ? AAction : this); }   // a disabled button loses the keyboard focus; keep it somewhere
            }
        }
    }

    /// <summary>Sets up the proxy through the elevated helper, with the progress window up. A declined or failed run leaves everything as it was.</summary>
    private async Task SetUpAsync()
    {
        _acting = true;
        bool hadFocus = AAction.IsKeyboardFocused;
        AAction.IsEnabled = AUpdateNow.IsEnabled = false;
        Helper helper = Helper.NotAsked;
        try
        {
            if (await StopIfReplacedAsync()) { return; }   // nothing is started that the helper of this copy could not finish
            string? warning = await Task.Run(CheckTor, _closed);   // reads the registry and tor's settings: never on the window's thread
            _torYes = TorYes.None;
            if (warning is not null)
            {
                if (!AskYesNo(ConfirmWords.TorOnThisPc(warning))) { Note(NothingChanged); return; }
                _torYes = TorOnPc.YesTo(warning);   // a yes to "cannot tell whether Tor is here" is never a yes to Tor being here, and a yes to settings that could not be read is never a yes to a bridge
            }
            if (!ConfirmSetUp()) { Note(NothingChanged); return; }   // what it shares, with whom and how it starts, said before anything is asked of Windows
            helper = Helper.Asked;
            ElevatedOutcome outcome = await RunSetUp(_closed);
            helper = Helper.Answered;
            if (FoundTorAfterAll(outcome))
            {
                // The helper found Tor with administrator rights and stopped before changing anything. Ask again with what is now known.
                try { await ProgressClosed(); }
                catch (InvalidOperationException) { /* no progress window to wait for */ }
                string found = await WarningForTorFound(outcome.Result.Why);
                if (!AskYesNo(ConfirmWords.TorOnThisPc(found, asksForPermission: true))) { Note(NothingChanged); return; }   // the setup notice was agreed to: this yes goes straight to Windows' prompt
                _torYes = TorOnPc.YesTo(found);
                helper = Helper.Asked;
                outcome = await RunSetUp(_closed);
                helper = Helper.Answered;
            }
            if (outcome.Result.Done)
            {
                StartAccepted(Clock());   // set up and started: "starting up" until it answers
                _ = SignInStart.TurnOnAfterSetUp();   // and the app is in the tray after a restart; Settings turns it off
            }
            NoteHowItEnded(outcome);
            await Task.Delay(Settle, _closed);
            await AskAsync(waitIfBusy: true);
        }
        catch (OperationCanceledException)
        {
            // the window was closed while it worked
        }
        catch (Exception)
        {
            NoteFailedBefore(helper);   // never an unhandled exception from a button
        }
        finally
        {
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                AAction.IsEnabled = AUpdateNow.IsEnabled = true;
                if (hadFocus) { RefusalFixes.FocusAfterProgress(this, () => AAction.IsVisible ? AAction : this); }   // as after Start, once the progress window is closed
            }
        }
    }

    /// <summary>Switches the proxy back on through the elevated helper, with the progress window up. A declined or failed run leaves everything as it was.</summary>
    private async Task SwitchOnAsync()
    {
        _acting = true;
        bool hadFocus = AAction.IsKeyboardFocused;
        AAction.IsEnabled = AUpdateNow.IsEnabled = false;
        Helper helper = Helper.NotAsked;
        try
        {
            if (await StopIfReplacedAsync()) { return; }
            helper = Helper.Asked;
            ElevatedOutcome outcome = await RunSwitchOn(_closed);
            helper = Helper.Answered;
            if (outcome.Result.Done) { StartAccepted(Clock()); }   // on again and started: "starting up" until it answers
            NoteHowItEnded(outcome);
            await Task.Delay(Settle, _closed);
            await AskAsync(waitIfBusy: true);
        }
        catch (OperationCanceledException)
        {
            // the window was closed while it worked
        }
        catch (Exception)
        {
            NoteFailedBefore(helper);
        }
        finally
        {
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                AAction.IsEnabled = AUpdateNow.IsEnabled = true;
                if (hadFocus) { RefusalFixes.FocusAfterProgress(this, () => AAction.IsVisible ? AAction : this); }   // as after Start sharing
            }
        }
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

    /// <summary>What the helper is asked to do to switch the proxy on: its one setting, <c>enabled</c>, for the account the app runs as, and nothing else.</summary>
    /// <param name="userSid">The account the app runs as; the helper checks it is the one that set sharing up.</param>
    internal static Dictionary<string, JsonElement> SwitchOnArguments(string userSid) =>
        SettingsWindow.ForThePerson(new Dictionary<string, JsonElement> { ["enabled"] = JsonSerializer.SerializeToElement(true) }, userSid);

    /// <summary>What the Switch on button does; a test swaps it for one that touches nothing.</summary>
    internal Func<CancellationToken, Task<ElevatedOutcome>> RunSwitchOn { get; set; } = null!;

    private Task<ElevatedOutcome> SwitchOnWithHelper(CancellationToken cancel)
    {
        string helper = System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeSettingsChange.OperationName, SwitchOnArguments(RealPc.UserSid()), cancel, RefusalFixes.StartSharing);
    }

    /// <summary>The name on the progress window and the questions the app asks.</summary>
    internal const string AppName = "Puddle Jumper";

    /// <summary>The numbers a new proxy starts with: ten people at once, no monthly limit, and paused on battery and on a metered connection (the same ones <see cref="SetupNotice"/> tells the person).</summary>
    /// <remarks>The person's yes to a warning about Tor is passed on as what it covers (<see cref="TorYes"/>): <c>torWarningAccepted</c> for the bridge warning, <c>torNotCheckedAccepted</c> for Tor whose settings could not be checked, and nothing otherwise.</remarks>
    internal static Dictionary<string, JsonElement> SetupArguments(string userSid, TorYes tor = TorYes.None)
    {
        Dictionary<string, JsonElement> args = new()
        {
        ["userSid"] = JsonSerializer.SerializeToElement(userSid),
        ["capacity"] = JsonSerializer.SerializeToElement(SetupNotice.People),
        ["capGB"] = JsonSerializer.SerializeToElement(SetupNotice.MonthlyGB),
        ["capDay"] = JsonSerializer.SerializeToElement(SetupNotice.MonthStartsOnDay),
        ["pauseOnBattery"] = JsonSerializer.SerializeToElement(SetupNotice.PauseOnBattery),
        ["pauseOnMetered"] = JsonSerializer.SerializeToElement(SetupNotice.PauseOnMetered),
        };
        if (tor == TorYes.Bridge) { args["torWarningAccepted"] = JsonSerializer.SerializeToElement(true); }
        else if (tor == TorYes.NotChecked) { args["torNotCheckedAccepted"] = JsonSerializer.SerializeToElement(true); }
        return args;
    }

    private Task<ElevatedOutcome> SetUpWithHelper(CancellationToken cancel)
    {
        string helper = System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeSetup.OperationName, SetupArguments(RealPc.UserSid(), _torYes), cancel);
    }

    private TorYes _torYes;

    /// <summary>What the run now going out tells the helper the person said yes to about Tor being here; a test reads it.</summary>
    internal TorYes TorYesPassedOn => _torYes;

    /// <summary>
    /// True when the helper stopped for Tor the person's yes did not cover: there was none, or it was to Tor with unchecked settings and the helper found a bridge.
    /// The person is then asked again. A yes to the bridge warning covers any Tor.
    /// </summary>
    private bool FoundTorAfterAll(ElevatedOutcome outcome) =>
        !outcome.Declined && !outcome.Result.Done && ElevatedReasons.FoundTor(outcome.Result.Why)
        && (_torYes == TorYes.None || (_torYes == TorYes.NotChecked && outcome.Result.Why == ElevatedWhy.TorBridgeFound));

    /// <summary>
    /// Picks the warning for the Tor the helper found, by the kind of its refusal.
    /// An older helper refuses with <see cref="ElevatedWhy.TorBridgeNotConfirmed"/>, which does not say what it found, so the app looks again itself
    /// and names a bridge if it sees one, else uses <see cref="TorOnPc.FoundAfterAllWarning"/>.
    /// </summary>
    private async Task<string> WarningForTorFound(ElevatedWhy why)
    {
        if (why == ElevatedWhy.TorBridgeFound) { return TorOnPc.BridgeWarning; }
        if (why == ElevatedWhy.TorFoundNotChecked) { return TorOnPc.FoundAfterAllWarning; }
        string? again = await Task.Run(CheckTor, _closed);
        return again is not null && again != TorOnPc.CouldNotCheckWarning ? again : TorOnPc.FoundAfterAllWarning;
    }

    /// <summary>The warning to show before setting up beside Tor, or null; the real one reads this PC. A test swaps it.</summary>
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
    /// the helper checks again as administrator and refuses until the person has seen a warning, so null would send them round again and again.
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

    /// <summary>Shows what the proxy shares, with whom and how it starts, and says whether the person chose to set it up; a test swaps it.</summary>
    internal Func<bool> ConfirmSetUp { get; set; } = null!;

    private bool ShowSetupNotice()
    {
        SetupNoticeWindow notice = new() { Owner = IsVisible ? this : null };
        return ShowModal(notice) == true;
    }

    /// <summary>Asks a yes-or-no question in an app window (the keyboard is on the no button); a test swaps it.</summary>
    internal Func<ConfirmCopy, bool> AskYesNo { get; set; } = null!;

    private bool AskInWindow(ConfirmCopy copy) => ConfirmWindow.Ask(AppName, this, copy);

    /// <summary>What the Set up button does; a test swaps it for one that touches nothing.</summary>
    internal Func<CancellationToken, Task<ElevatedOutcome>> RunSetUp { get; set; } = null!;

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

    /// <summary>Whether Windows will soon start a stopped service by itself, asked after <see cref="Probe"/> finds it stopped; a test swaps it.</summary>
    internal Func<CancellationToken, Task<bool>> StartsSoon { get; set; } = cancel =>
    {
        if (TestStartsSoon is { } fake) { return fake(cancel); }
        RealPc.Counts.Reached(RealPcSeam.ServiceProbe);
        return SnowflakeServiceControl.StartsByItselfSoonAsync(cancel: cancel);
    };

    /// <summary>See <see cref="TestProbe"/>.</summary>
    internal static Func<CancellationToken, Task<bool>>? TestStartsSoon { get; set; }

    /// <summary>See <see cref="TestProbe"/>.</summary>
    internal static Func<CancellationToken, Task<SnowflakeReading?>>? TestRead { get; set; }

    private async void OnSettings(object sender, RoutedEventArgs e) => await OpenSettingsAsync();

    /// <summary>
    /// Opens Settings from the window or the tray menu, never twice and not while a button press is working; brings a run's progress window forward instead when one is up.
    /// Settings is offered only once sharing is known to be set up, by the tray menu's rule (<see cref="SettingsOffered"/>).
    /// When nothing is known yet (the tray just showed the window at sign-in), it asks once and waits, and says "Still working" if it is still checking.
    /// When nothing is set up, the window says so and offers its own Set up button, where the account can give the approval.
    /// </summary>
    internal async Task OpenSettingsAsync()
    {
        if (BringProgressForward() || _acting || _settingsOpen) { return; }
        if (!SettingsOffered(out bool unknown))
        {
            if (!unknown) { return; }
            try { await AskAsync(waitIfBusy: true); }
            catch (OperationCanceledException) { return; }   // the window was closed while it waited
            if (_acting || _settingsOpen || _closed.IsCancellationRequested || BringProgressForward()) { return; }
            if (!SettingsOffered(out unknown))
            {
                if (unknown) { Note(StillWorking); }
                return;
            }
        }
        try
        {
            // when part of sharing was left behind, its settings went with its folder: Settings opens for its Remove button, with nothing to read
            SnowflakeSettings? current = ReadSettings() ?? (_status.IsLeftBehind ? SnowflakeSettings.Default(SnowflakePorts.Lowest) : null);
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
                if (ShowSettings(current, speed)) { _status.NoteNotInstalled(); }   // removed through the window: nothing is set up now
            }
            finally { _settingsOpen = false; }
            _countsAt = DateTimeOffset.MinValue;   // the lists may have been added or changed: look again at the next answer
            _ = AskAsync();
            _ = CheckSharingAsync();   // Settings may have updated sharing, or removed it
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
        ProxyView? shared = _status.Current;
        ProxyView? view = _shown is { } mine && (shared is null || mine.Taken >= shared.Taken) ? mine : shared;
        unknown = view is null || view.Summary.IsLooking;
        return !unknown && !view!.Summary.HasNoSharingHere;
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

    /// <summary>The speed limit now in force, in whole megabits a second (0 for none), or null when it cannot be read; a test swaps it.</summary>
    internal Func<int?> ReadSpeedMbit { get; set; } = () =>
    {
        if (TestReadSpeedMbit is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.SpeedLimit);
        try
        {
            SpeedLimit? limit = new WindowsSpeedLimits().Find(SnowflakeProxy.SpeedLimitName(SnowflakeProxy.ServiceName));
            return limit is null ? 0 : (int)Math.Min(SnowflakeProxy.MaxMbit, (limit.BitsPerSecond + 999_999) / 1_000_000);
        }
        catch (Exception e) when (WindowsSpeedLimits.IsLookupFailure(e) || e is InvalidOperationException)
        {
            return null;   // not "no limit": the window then says the limit cannot be read
        }
    };

    /// <summary>Test override for <see cref="ReadSpeedMbit"/> in every window unless a test sets its own; null in the app.</summary>
    internal static Func<int?>? TestReadSpeedMbit { get; set; }

    /// <summary>Shows the settings window and says whether the proxy was removed through it; a test swaps it.</summary>
    internal Func<SnowflakeSettings, int?, bool> ShowSettings { get; set; } = null!;

    /// <summary>Shows the About window; a test swaps it.</summary>
    internal Action ShowAbout { get; set; } = null!;

    private void OnAbout(object sender, RoutedEventArgs e) => ShowAbout();

    /// <summary>Opens About and saves the troubleshooting record there (the button a problem offers); a test swaps it.</summary>
    internal Action SaveRecord { get; set; }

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
    internal const string DownloadPageHelp = "Opens the page Puddle Jumper is downloaded from, in your browser.";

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
        DressButtons();   // its button is the main one unless a Snowflake update's is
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
        AUpdated.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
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
        OpenAbout(saveReport: false, showNews: true);
    }

    private void PutAwayChanged()
    {
        _ = News.UpdatedNoteSeen();
        News.PutAwayUpdatedNote();
        ShowChanged(room: false);
        AFooter.Visibility = _action == ControlAction.None && AUpdated.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Windows Security's address, where a file an antivirus stopped can be allowed (Microsoft Learn, "Launch the Windows Settings app").
    /// No documented address opens Protection history itself, so the words say where it is.
    /// </summary>
    internal const string WindowsSecurityAddress = "ms-settings:windowsdefender";

    /// <summary>The button offered when an antivirus blocked Snowflake.</summary>
    internal const string OpenSecurityLabel = "Open Windows Security";

    /// <summary>The second button while an antivirus blocked Snowflake.</summary>
    internal const string CheckAgainLabel = "Check again";

    /// <summary>What a screen reader says that button does.</summary>
    internal const string CheckAgainHelp = "Looks at sharing again. Then press Start sharing to try once more.";

    /// <summary>What a screen reader says that button does.</summary>
    internal const string OpenSecurityHelp = "Opens Windows Security. Once Snowflake is allowed, start sharing again.";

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

    private void ShowAboutWindow() => OpenAbout(saveReport: false);

    private void OpenAbout(bool saveReport, bool showNews = false)
    {
        if (_about is { } open)
        {
            if (open.WindowState == WindowState.Minimized) { open.WindowState = WindowState.Normal; }
            _ = open.Activate();   // already open (the tray's About, pressed again): bring it forward, never a second
            if (saveReport) { _ = open.SaveReportSafelyAsync(); }
            return;
        }
        _about = new AboutWindow { Owner = this, SavesReportWhenShown = saveReport, OpensWhatsNew = showNews, News = News, OpenDownloadPage = () => OpenDownloadPage() };
        if (!_status.AccountCanApprove) { _about.ForStandardAccount(_status.MayControl()); }   // no answer names a button this account does not have
        try { _ = ShowModal(_about); }
        finally { _about = null; }
    }

    /// <summary>Shows a window and waits until it is closed; a test swaps it for one that does not block.</summary>
    internal Func<Window, bool?> ShowModal { get; set; } = window =>
    {
        using (ModalOwner.Hold(window.Owner)) { return window.ShowDialog(); }   // the window under it is off while it is up
    };

    /// <summary>Makes the settings window the Settings button shows; a test swaps it for one that touches nothing on this PC.</summary>
    internal Func<SnowflakeSettings, int?, SettingsWindow> NewSettingsWindow { get; set; } = (current, speed) => new SettingsWindow(current, speed, RealPc.HomeEdition(), SignInStart.Read(), ReleaseChoice.Read());

    private bool ShowSettingsWindow(SnowflakeSettings current, int? speed)
    {
        SettingsWindow window = MakeSettingsWindow(current, speed);
        window.Owner = this;
        window.Closed += (_, _) => _settingsOpen = false;   // however it closes, Settings can be opened again
        using (ModalOwner.Hold(this)) { _ = window.ShowDialog(); }   // the main window is off under it
        return window.Removed;
    }

    /// <summary>The settings window for what is on this PC now, not yet shown.</summary>
    internal SettingsWindow MakeSettingsWindow(SnowflakeSettings current, int? speed)
    {
        SettingsWindow window = NewSettingsWindow(current, speed);
        if (_status.IsLeftBehind) { window.ForLeftBehind(); }   // its settings went with its folder: no limits, logs or countries to show
        if (!_status.AccountCanApprove) { window.ForStandardAccount(); }   // nothing in it that only an administrator can do, Remove included
        window.ShowCost(_shown?.Reading?.ConnectionCost ?? ConnectionCost.NotReported);
        window.HelpingNow = HelpingNow;   // read when a removal is asked, not when the window opens: sharing can pause or continue while it is open
        return window;
    }

    /// <summary>
    /// Whether removing sharing now would move anyone to another volunteer's computer: it is running, or nothing has said it is not (then the question still says so).
    /// A pause, a switched-off or left-behind service, one starting or gone wrong, and a service Windows says is stopped (no status page, a problem shown) help nobody.
    /// </summary>
    internal bool HelpingNow() => !_status.IsLeftBehind && _shown switch
    {
        { Reading: { } reading } => reading.State == ProxyState.Running,
        { Summary.Level: SummaryLevel.Problem } => false,   // no status page, and Windows says it is stopped, missing or blocked
        _ => true,
    };

    /// <summary>What a button press came to when nothing was done (the person said no, or Windows' question was declined).</summary>
    internal const string NothingChanged = "Nothing was changed.";

    /// <summary>What Settings says when its file could not be read (missing, too large, not readable as settings, or Windows would not let it be read).</summary>
    internal const string SettingsUnreadable = "Settings could not be read. Try again.";

    /// <summary>What Learn more says behind <see cref="SettingsUnreadable"/>.</summary>
    internal const string SettingsUnreadableWhy = "Puddle Jumper could not read the file that holds the sharing settings, so Settings did not open. Press Settings again; " + ElevatedRunner.TroubleshootingAdvice;

    /// <summary>What Settings says when something went wrong opening it.</summary>
    internal const string SettingsNotOpened = "Settings did not open. Try again.";

    /// <summary>
    /// Every note a button press can leave in the hero's line: the service's answers (<see cref="SnowflakeServiceControl.Sentence"/>) and the window's own.
    /// A note takes the line's place for a few seconds, so each is held to the line's eight words (all but the refused start, which says in full what to do); a test counts them in every state.
    /// </summary>
    internal static IEnumerable<string> AllNotes =>
        Enum.GetValues<ControlResult>().SelectMany(r => Enum.GetValues<ControlAction>().Select(a => SnowflakeServiceControl.Sentence(r, a))).Where(s => s.Length > 0).Distinct().Concat([NothingChanged, SettingsUnreadable, SettingsNotOpened, StillWorking, ElevatedProgressModel.NothingChangedLine, ElevatedProgressModel.PartDoneLine, SharingUpToDate, SharingPutBack, SharingBack]);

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
    /// The tray's Start sharing when sharing is switched off. Brings an open progress window forward instead (<see cref="BringProgressForward"/>),
    /// and says "Still working" while another press is busy.
    /// </summary>
    internal async Task SwitchOnFromTrayAsync()
    {
        if (BringProgressForward()) { return; }
        if (_acting) { Note(StillWorking); return; }
        await SwitchOnAsync();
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
        if (outcome.Result.Done) { Note(string.Empty); }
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
    /// That window shows how the run ended until the person closes it. It belongs to this window when this window is on screen, as it is for Set up and Start sharing when sharing is switched off.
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
        return action switch
        {
            ControlAction.Start => SnowflakeServiceControl.StartAsync(cancel: cancel),
            ControlAction.Pause => SnowflakeServiceControl.PauseAsync(cancel: cancel),
            _ => SnowflakeServiceControl.ContinueAsync(cancel: cancel),
        };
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

    // ---- A newer sharing program is ready: shown on the main window with its button, not only in Settings ----

    /// <summary>The line while the sharing program can be replaced by this version's own; the question says what it costs.</summary>
    internal const string SharingUpdateLine = "A newer Snowflake, the sharing program, is ready.";

    /// <summary>What it says while an update of the sharing program was cut short: what that means for the person first, then why (a line of eight words).</summary>
    internal const string SharingRepairLine = "Sharing cannot start.";   // short enough for the card to fit whole at the window's smallest with the biggest text; Settings says the whole sentence

    /// <summary>What the Update Snowflake button does while a newer sharing program is ready (a screen reader's help text).</summary>
    internal const string SharingUpdateHelp = "Replaces Snowflake with the newer version. Anyone being helped moves to another volunteer's computer after a short pause. Asks first, and Windows asks for your permission.";

    /// <summary>What it does while an update was cut short: it finishes that update, and sharing cannot start until it is finished.</summary>
    internal const string SharingRepairHelp = "Finishes the cut-short update of Snowflake. Asks first, and Windows asks for your permission.";

    /// <summary>What the hero's line says once an update finished and a second look found the program in use is the new one.</summary>
    internal const string SharingUpToDate = "Sharing is up to date.";

    /// <summary>Said after a different Snowflake was replaced by the app's own version, which may not be the newest.</summary>
    internal const string SharingPutBack = "Snowflake is the version Puddle Jumper came with.";

    /// <summary>Said once a missing Snowflake was put back and a second look found it.</summary>
    internal const string SharingBack = "Snowflake is back.";

    /// <summary>The main window's button when part of sharing was left behind.</summary>
    internal const string RemoveLeftoverLabel = "Remove what is left";

    /// <summary>That button's help text for a screen reader.</summary>
    internal const string RemoveLeftoverHelp = "Removes what is left of sharing, so you can start sharing again. Asks first, and Windows asks for your permission.";

    /// <summary>The main window's button when another Windows account set up sharing.</summary>
    internal const string RemoveSharingLabel = "Remove sharing";

    /// <summary>That button's help text for a screen reader.</summary>
    internal const string RemoveSharingHelp = "Removes sharing from this PC, for every account, so you can start sharing here. Asks first, and Windows asks for your permission.";

    /// <summary>Asks the given question before a removal, true for yes; a test swaps it.</summary>
    internal Func<ConfirmCopy, bool> ConfirmRemoval { get; set; } = null!;

    /// <summary>What Remove what is left and Remove sharing do after a yes, given which removal each asks for; a test swaps it for one that touches nothing.</summary>
    internal Func<SnowflakeRemoveMode, CancellationToken, Task<ElevatedOutcome>> RunRemoval { get; set; } = null!;

    /// <summary>
    /// The helper's removal. Remove what is left asks for this account's own (it removes the service whether or not sharing's folder is there, when this account
    /// or no account may start it); Remove sharing, offered when another account set sharing up, asks for the removal for every account.
    /// </summary>
    private Task<ElevatedOutcome> RemoveWithHelper(SnowflakeRemoveMode mode, CancellationToken cancel)
    {
        string helper = System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeRemove.OperationName, SettingsWindow.RemoveArguments(mode, RealPc.UserSid()), cancel);
    }

    /// <summary>Asks <paramref name="question"/>, then runs the helper's removal; once it is done the window offers Set up. A no, a declined prompt or a failed removal leaves the state as it was.</summary>
    private async Task RemoveAsync(ConfirmCopy question, SnowflakeRemoveMode mode)
    {
        if (!_status.AccountCanApprove) { return; }   // the helper would refuse it
        _acting = true;
        bool hadFocus = AAction.IsKeyboardFocused;
        AAction.IsEnabled = AUpdateNow.IsEnabled = false;
        Helper helper = Helper.NotAsked;
        try
        {
            if (await StopIfReplacedAsync()) { return; }
            if (!ConfirmRemoval(question)) { Note(NothingChanged); return; }
            helper = Helper.Asked;
            ElevatedOutcome outcome = await RunRemoval(mode, _closed);
            helper = Helper.Answered;
            NoteHowItEnded(outcome);
            if (outcome.Result.Done) { _status.NoteNotInstalled(); }   // removed: nothing is set up now
            _probedAt = DateTimeOffset.MinValue;   // a removal cut short may have changed what is there: ask Windows at once
            await AskAsync(waitIfBusy: true);
        }
        catch (OperationCanceledException)
        {
            // the window was closed while it worked
        }
        catch (Exception)
        {
            NoteFailedBefore(helper);   // a button press does not throw
        }
        finally
        {
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                AAction.IsEnabled = AUpdateNow.IsEnabled = true;
                if (hadFocus) { RefusalFixes.FocusAfterProgress(this, () => AAction.IsVisible ? AAction : this); }   // as after Start sharing
            }
        }
    }

    /// <summary>Start's label while Windows is about to start sharing by itself (<see cref="SnowflakeSummary.StartingSoon"/>).</summary>
    internal const string StartNowLabel = "Start sharing now";

    /// <summary>Screen reader help for the main window's button shown while Snowflake is missing; the button puts it back.</summary>
    internal const string PutBackHelp ="Copies Snowflake again from Puddle Jumper's folder. Asks first, and Windows asks for your permission.";

    /// <summary>The line when Snowflake is a version no release of the app came with (a newer one, or a changed file). It is not called older.</summary>
    internal const string SharingDifferentLine = "Snowflake is a different version.";

    /// <summary>The button's help then: it puts back the one that comes with this app.</summary>
    internal const string SharingDifferentHelp = "Puts back the version of Snowflake that comes with Puddle Jumper. Anyone being helped moves to another volunteer's computer after a short pause. Asks first, and Windows asks for your permission.";

    /// <summary>A button's words when pressing it asks a question first: with the ellipsis the design gives such a button. Its name for a screen reader stays without.</summary>
    internal static string AsksFirst(string words) => words + ProgressLine.Ellipsis;

    /// <summary>The button's words: "Replace Snowflake" for a different version (it may be newer, so it is not an update), "Update Snowflake" otherwise.</summary>
    internal static string SharingButton(SharingProgramState state) => state == SharingProgramState.Different ? "Replace Snowflake" : "Update Snowflake";

    /// <summary>The line for each state that offers the button.</summary>
    internal static string SharingLine(SharingProgramState state) => state switch
    {
        SharingProgramState.NeedsRepair => SharingRepairLine,
        SharingProgramState.Different => SharingDifferentLine,
        _ => SharingUpdateLine,
    };

    /// <summary>The button's help for each state that offers it.</summary>
    internal static string SharingHelp(SharingProgramState state) => state switch
    {
        SharingProgramState.NeedsRepair => SharingRepairHelp,
        SharingProgramState.Different => SharingDifferentHelp,
        _ => SharingUpdateHelp,
    };

    /// <summary>The line for a standard account, which gets no button: it says an administrator has to do it.</summary>
    internal static string SharingStandardLine(SharingProgramState state) => state switch
    {
        SharingProgramState.NeedsRepair => "An administrator has to repair Snowflake (the program that does the sharing).",
        SharingProgramState.Different => "An administrator has to replace Snowflake (the program that does the sharing).",
        _ => "An administrator has to update Snowflake (the program that does the sharing).",
    };

    /// <summary>Whether a state offers the button: an update, a repair, or putting back the app's own version.</summary>
    internal static bool OffersSharingButton(SharingProgramState state) => state is SharingProgramState.UpdateReady or SharingProgramState.NeedsRepair or SharingProgramState.Different;

    private SharingProgramState _sharing = SharingProgramState.Unknown;
    private Task? _sharingCheck;
    private SharingProgramPresence _presenceAtLook = SharingProgramPresence.Unknown;

    /// <summary>Whether sharing's folder and program are on disk, without reading the program; cheap enough for every poll. A test swaps it.</summary>
    internal Func<SharingProgramPresence> ProgramPresence { get; set; } = SharingProgramReader.Presence;

    /// <summary>Whether the sharing program in use is the one that comes with this version; the real one reads the PC away from the window's thread. A test swaps it.</summary>
    internal Func<CancellationToken, Task<SharingProgramState>> ReadSharingProgram { get; set; } = SharingProgramReader.ReadAsync;

    /// <summary>Asks the person whether to update sharing (the question Settings asks), true for yes; a test swaps it.</summary>
    internal Func<bool> ConfirmUpdate { get; set; } = null!;

    /// <summary>What the Update Snowflake button does once the person said yes; a test swaps it for one that touches nothing.</summary>
    internal Func<CancellationToken, Task<ElevatedOutcome>> RunUpdate { get; set; } = null!;

    private Task<ElevatedOutcome> UpdateWithHelper(CancellationToken cancel)
    {
        string helper = System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeUpdate.OperationName, SettingsWindow.SharingUpdateArguments(RealPc.UserSid()), cancel, RefusalFixes.SharingHeadlinesFor(_sharing));
    }

    /// <summary>Looks at the sharing program in use and shows the line and button only while an update is ready or one was cut short. Joins a look already under way.</summary>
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
        ShowSharingUpdate(state);
    }

    private void ShowSharingUpdate(SharingProgramState state)
    {
        bool appears = AUpdate.Visibility != Visibility.Visible;
        _sharing = state;
        // A missing program is the state itself: the hero says so and its button puts it back.
        // Shown at once while the proxy gives no reading; the tray hears of it too. A look that could not tell changes nothing.
        if (state != SharingProgramState.Unknown && _status.NoteProgramMissing(state is SharingProgramState.Missing or SharingProgramState.NoCopy, state == SharingProgramState.NoCopy)
            && _shown is { Reading: null } && !_asking) { ApplyView(_status.Show(null, Clock())); }
        // No folder while Windows has the service stopped: part of sharing was left behind, and its button removes it. A look that could not tell changes nothing.
        if (state != SharingProgramState.Unknown && _status.NoteLeftBehind(state == SharingProgramState.NotSetUp && _status.IsStopped)
            && _shown is { Reading: null } && !_asking) { ApplyView(_status.Show(null, Clock())); }
        bool offer = OffersSharingButton(state) && !(News.SharingUpdatePutAway && state == SharingProgramState.UpdateReady);
        bool focused = AUpdateNow.IsKeyboardFocused || AUpdateLater.IsKeyboardFocused;
        AUpdate.Visibility = offer ? Visibility.Visible : Visibility.Collapsed;   // shown before it is said, so a screen reader can find what it was told about
        if (offer)
        {
            AUpdateLater.Visibility = state == SharingProgramState.UpdateReady ? Visibility.Visible : Visibility.Collapsed;
            AUpdateNow.Visibility = _status.AccountCanApprove ? Visibility.Visible : Visibility.Collapsed;   // a standard account is told, and given no button
            AUpdateNow.Content = AsksFirst(SharingButton(state));
            AutomationProperties.SetName(AUpdateNow, SharingButton(state));
            AutomationProperties.SetHelpText(AUpdateNow, SharingHelp(state));
            // Said when it appears or its words change; a look that finds what is already on show (each time the window comes back on screen) says nothing again.
            LiveRegion.Say(AUpdateText, _status.AccountCanApprove ? SharingLine(state) : SharingStandardLine(state), always: appears);
        }
        else if (focused) { _ = AAction.IsVisible ? AAction.Focus() : Focus(); }   // the button went with the keyboard on it: keep it somewhere
        DressButtons();
    }

    /// <summary>
    /// One main button in the window (<c>DESIGN_SYSTEM.md</c> section 5): while the update's button is there, it is what the state asks for, so it is the filled one;
    /// otherwise, while the card for a newer Puddle Jumper is there, its Open the download page is. The footer action then gives way to the secondary look, and is
    /// the filled one when neither card asks for anything. Later on either card stays quiet. An action that removes is never the filled one.
    /// </summary>
    private void DressButtons()
    {
        bool updateLeads = UpdateLeads, releaseLeads = ReleaseLeads;
        ActionButton.Dress(AAction, removes: _action is ControlAction.RemoveLeftover or ControlAction.RemoveSharing, givesWay: updateLeads || releaseLeads, asksForPermission: _action == ControlAction.SwitchOn);
        ActionButton.Lead(AUpdateNow, updateLeads);
        ActionButton.Lead(AReleaseGet, releaseLeads);
    }

    /// <summary>True while the update's button is offered (its card is there and this account can approve it): it is then the window's main button.</summary>
    internal bool UpdateLeads => AUpdate.Visibility == Visibility.Visible && AUpdateNow.Visibility == Visibility.Visible;

    /// <summary>
    /// True while the card for a newer Puddle Jumper is there and no Snowflake update's button is: its Open the download page is then the window's main button.
    /// A waiting update leads instead, since it changes sharing on this PC and is done first.
    /// </summary>
    internal bool ReleaseLeads => !UpdateLeads && ARelease.Visibility == Visibility.Visible;

    /// <summary>Later on the update card: the note goes away while the app runs. The keyboard moves to the footer's button.</summary>
    private void OnUpdateLater(object sender, RoutedEventArgs e)
    {
        News.SharingUpdatePutAway = true;
        AUpdate.Visibility = Visibility.Collapsed;
        DressButtons();   // the footer action is the main button again
        _ = AAction.IsVisible ? AAction.Focus() : Focus();   // the button went with the keyboard on it: keep it somewhere
    }

    private async void OnUpdateSharing(object sender, RoutedEventArgs e) => await UpdateSharingAsync();

    /// <summary>
    /// The Update Snowflake button: asks, runs the helper's update with the progress window, then looks again, so the line and
    /// button go only once the new program is in use. One thing at a time: nothing else can be pressed meanwhile, and it does
    /// nothing while another press is working or for an account that cannot approve, as the helper would refuse it.
    /// </summary>
    internal async Task UpdateSharingAsync()
    {
        if (!_status.AccountCanApprove) { return; }   // the helper would only refuse it
        // Put back Snowflake: look again first, since the tray may have seen it go before this window did, or it may be back.
        if (!_acting && (_status.IsProgramMissing || _sharing == SharingProgramState.Missing)) { await LookAgainAtSharingAsync(); }
        if (_acting || !(OffersSharingButton(_sharing) || _sharing == SharingProgramState.Missing)) { return; }   // Missing: the hero's button
        _acting = true;
        SharingProgramState was = _sharing;
        bool hadFocus = AUpdateNow.IsKeyboardFocused || AAction.IsKeyboardFocused;
        AUpdateNow.IsEnabled = AAction.IsEnabled = false;
        Helper helper = Helper.NotAsked;
        try
        {
            if (await StopIfReplacedAsync()) { return; }
            if (!ConfirmUpdate()) { Note(NothingChanged); return; }
            helper = Helper.Asked;
            ElevatedOutcome outcome = await RunUpdate(_closed);
            helper = Helper.Answered;
            NoteHowItEnded(outcome);
            await LookAgainAtSharingAsync();   // looked at again, not assumed: a look begun before the update finished is not the answer
            if (outcome.Result.Done && _sharing == SharingProgramState.UpToDate) { Note(was switch { SharingProgramState.Different => SharingPutBack, SharingProgramState.Missing => SharingBack, _ => SharingUpToDate }); }   // the line and the button go quietly, and the progress window that said it is gone once closed
            await AskAsync(waitIfBusy: true);
        }
        catch (OperationCanceledException)
        {
            // the window was closed while it worked
        }
        catch (Exception)
        {
            NoteFailedBefore(helper);   // never an unhandled exception from a button
        }
        finally
        {
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                AUpdateNow.IsEnabled = AAction.IsEnabled = true;
                if (hadFocus) { RefusalFixes.FocusAfterProgress(this, () => AUpdateNow.IsVisible ? AUpdateNow : AAction.IsVisible ? AAction : this); }   // as after Start sharing
            }
        }
    }

    /// <summary>
    /// Notes what Windows says about the service when the proxy gave no reading. Not installed: nothing to start.
    /// Stopped or paused: Start sharing is offered at once, without waiting out the grace period.
    /// Under another Windows account: said at once, with nothing offered. Neither (starting): the grace period stays. Anything else is not told.
    /// A delayed-start service reads as stopped until its delay ends, so the window asks again at every poll meanwhile,
    /// and stopped shows "Starting soon" while Windows will start it by itself shortly.
    /// </summary>
    private async Task NoteWhatWindowsSays(ControlResult probed)
    {
        switch (probed)
        {
            case ControlResult.NotInstalled: _status.NoteNotInstalled(); break;
            case ControlResult.NotRunning:
                bool newlyStopped = !_status.IsStopped;
                _status.NoteStopped(true, await StartsSoon(_closed));
                // Stopped may be a program that is gone. Looked at once a stop, and again whenever the folder or the program comes or goes,
                // so a folder deleted after the stop is seen the next time Windows is asked about sharing. The program itself is read only then.
                if (newlyStopped || ProgramPresenceChanged()) { await LookAgainAtSharingAsync(); }
                break;
            case ControlResult.Done: _status.NoteStopped(false); break;
            case ControlResult.Changing: _status.NoteChanging(); break;
            case ControlResult.Paused: _status.NotePaused(); break;
            case ControlResult.SetUpByAnother: _status.NoteSetUpByAnother(); break;
            default: break;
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