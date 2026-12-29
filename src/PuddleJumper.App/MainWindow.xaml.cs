// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App;

/// <summary>
/// The main window: the state in a picture and words, its one action, and today's figure. It polls the local proxy only while on screen.
/// </summary>
public partial class MainWindow : Window, IPressOwner
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan NoteDuration = TimeSpan.FromSeconds(10);
    // long enough to read once the progress window is closed
    private static readonly TimeSpan FailureNoteDuration = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ProbeInterval = TimeSpan.FromSeconds(30);
    // "Not running" must not outlast a service that has begun to start
    private static readonly TimeSpan ProbeWhileStopped = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan CountsEvery = TimeSpan.FromSeconds(60);

    private readonly DispatcherTimer _timer = new() { Interval = PollInterval };
    private readonly CancellationToken _closed;
    private readonly ProxyStatus _status;
    private readonly SharingPresses _presses;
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
        MainNotice notice = new(News, DownloadPageOpensAsync, Do);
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
        PressParts parts = new(
            () => Clock(), (action, stop) => RunAction(action, stop), LookAgainAtSharingAsync,
            () => AskAsync(waitIfBusy: true), () => Settle);
        _presses = new(status, this, parts, _closed);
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

    /// <summary>
    /// Refuses to close while a progress window is up over this window or Settings: it would take that run's result with it.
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
    /// Brings a helper run's progress window forward; true when one is up. The tray's Start sharing, Settings and About are not held off by
    /// that window, so each calls this first: a second run would ask Windows' question twice.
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
        _notice.Follow(summary, _status.RunsEarlierProgram);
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

    /// <summary>
    /// For every window a test makes, unless it sets its own. The window's other Test hooks work the same way; all are null in the app.
    /// </summary>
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
        // "Working, with a warning" is said only when the numbers show that it runs
        bool working = _shown?.Reading is { State: ProxyState.Running };
        AHero.Status = summary.IsLooking ? CheckingStatus : summary.IsOnElsewhere || (summary.Level == SummaryLevel.Warning && !working) ? summary.Headline : string.Empty;
        if (quiet) { AHero.SetLineQuietly(line); }
        else { AHero.Line = line; }
        AHero.Headline = summary.Headline;   // last: a screen reader should end on the headline
        _why = why;
        ShowMore();
    }

    private string _why = string.Empty;

    /// <summary>
    /// What Learn more opens: a note's reason, the state's own, and a new version the strip leaves out while something is wrong.
    /// </summary>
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
    /// The ring fills while sharing starts. The craft waits before the lit ring while nobody has come yet and goes through it while people
    /// are helped; otherwise it stands by the dark one.
    /// The first time people come through after sharing was off is the one signature moment (DESIGN_SYSTEM.md section 9.3); later changes
    /// only fade.
    /// </summary>
    private void ShowPicture(ProxyView? before, ProxyView now)
    {
        RingState state = PictureOf(now);
        // off, not only a server that does not answer
        if (!now.Summary.IsLooking && now.Reading is not { State: ProxyState.Running }) { APicture.Signature = true; }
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
        if (view.Summary.Headline == SnowflakeSummary.StartingUp.Headline) { return RingState.Filling; }   // from the press on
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
    /// Keeps the keyboard somewhere useful when what it was on is gone: the button, or the statement while there is none. The first button
    /// there is takes it from the statement, so Enter or Space presses it.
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

    /// <summary>
    /// The fix leads and Stop sharing stands before it. Once Windows Security was opened, Check again takes its place in the lead.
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
    /// One button leads (<c>DESIGN_SYSTEM.md</c> section 5), except Stop sharing alone, which is outlined: stopping is never the loudest
    /// thing here.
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

    internal const string OpenSettingsLabel = "Open Settings";
}
