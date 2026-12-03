// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// The main window (issue #169): one sentence on what the proxy is doing, the next step when it is not working,
/// and the people helped and traffic. It asks the local proxy every few seconds while it is on screen, and not at
/// all while it is minimised or hidden.
/// </summary>
public partial class MainWindow : Window
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan NoteFor = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ProbeEvery = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan CountsEvery = TimeSpan.FromSeconds(60);

    private readonly DispatcherTimer _timer = new() { Interval = Every };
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
    {
        ArgumentNullException.ThrowIfNull(status);
        _status = status;
        BrandWindow.Prepare(this);   // a window with no application look (a test) wears one of its own
        InitializeComponent();
        BrandWindow.ColourTitleBar(this, hideTitle: false);
        AskYesNo = AskInWindow;
        RunSetUp = SetUpWithHelper;
        RunSwitchOn = SwitchOnWithHelper;
        ConfirmSetUp = ShowSetupNotice;
        ShowSettings = ShowSettingsWindow;
        ShowAbout = ShowAboutWindow;
        CancellationTokenSource cancel = new();
        _closed = cancel.Token;
        ScrollAccess.KeyboardReachable(AScroll, "What Puddle Jumper is doing, scrolling text");
        ShowDot(SummaryLevel.Paused);   // grey until the first answer
        _timer.Tick += async (_, _) => await AskAsync();
        IsVisibleChanged += (_, _) => Resume();
        StateChanged += (_, _) => Resume();
        _look = (_, e) => { if (Contrast.IsHighContrastSetting(e)) { _ = Dispatcher.InvokeAsync(RefreshLook); } };
        Closed += (_, _) =>
        {
            _timer.Stop();
            SystemParameters.StaticPropertyChanged -= _look;
            cancel.Cancel();
            cancel.Dispose();
        };
    }

    private readonly System.ComponentModel.PropertyChangedEventHandler _look;
    private SummaryLevel _level = SummaryLevel.Paused;
    private bool _focused;

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        SystemParameters.StaticPropertyChanged += _look;   // high contrast switched on or off while it is open: the dot follows at once
    }

    /// <summary>Draws the state dot again (high contrast was switched on or off).</summary>
    internal void RefreshLook()
    {
        ShowDot(_level);
        BrandWindow.ColourTitleBar(this, hideTitle: false);   // high contrast gets Windows' own title bar, and the brand's title bar comes back with it
    }

    /// <summary>Shows a reading (or, when null, that the proxy did not answer). The time is when it was taken.</summary>
    internal void Apply(SnowflakeReading? reading, DateTimeOffset taken) => ApplyView(_status.Show(reading, taken));

    private void ApplyView(ProxyView view)
    {
        SnowflakeReading? reading = view.Reading;
        SnowflakeSummary summary = view.Summary;
        DateTimeOffset taken = view.Taken;
        // WPF does not raise a live region's change by itself when its text changes: a screen reader hears it only if told.
        LiveRegion.Say(AHeadline, summary.Headline);
        // What a button press came to stays for a few seconds, so it can be read, before the next reading replaces it.
        bool noted = _note.Length > 0 && taken < _noteUntil;
        ShowNextStep(noted ? _note : summary.NextStep);
        ATotals.Text = reading is null ? string.Empty : SnowflakeSummary.Totals(reading);
        string countries = reading is null || !CountsOn ? string.Empty : CountryNames.Sentence(reading.Countries);   // nothing at all while the proxy does not count by country
        ACountries.Text = countries;
        ACountries.Visibility = countries.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ADetails.Text = reading is null ? string.Empty : Details(reading);
        AUpdated.Text = "Updated " + taken.ToLocalTime().ToString("T", CultureInfo.CurrentCulture);
        ShowDot(summary.Level);
        _action = view.Action;
        bool actionHadFocus = AAction.IsKeyboardFocused;
        AAction.Visibility = _action == ControlAction.None ? Visibility.Collapsed : Visibility.Visible;
        AAction.Content = _action switch
        {
            ControlAction.Start => "Start sharing",
            ControlAction.Continue => "Continue sharing",
            ControlAction.SetUp => "Set up",
            ControlAction.SwitchOn => "Switch sharing on",
            _ => "Pause sharing",
        };
        AutomationProperties.SetName(AAction, _action switch
        {
            ControlAction.Start => "Start sharing",
            ControlAction.Continue => "Continue sharing",
            ControlAction.SetUp => "Set up Puddle Jumper on this PC",
            ControlAction.SwitchOn => "Switch sharing on",
            _ => "Pause sharing",
        });
        AutomationProperties.SetHelpText(AAction, _action switch
        {
            ControlAction.Start => "Turns sharing on.",
            ControlAction.Continue => PauseNotes.ContinueHelp,
            ControlAction.SetUp => "Shows what Puddle Jumper shares and with whom, then puts it on this PC. Windows asks your permission first.",
            ControlAction.SwitchOn => "Switches sharing on again. Windows asks your permission first.",
            _ => PauseNotes.PauseHelp,
        });
        AAction.IsEnabled = !_acting;
        KeepFocus(actionHadFocus);
        ASettings.Visibility = _action == ControlAction.SetUp ? Visibility.Collapsed : Visibility.Visible;   // nothing to change before it is set up
        // The colour is never the only signal: the sentence says it, and a screen reader is told the level too
        // (a shape is often left out of what a screen reader reads, so it is also on the sentence).
        string level = summary.Level switch
        {
            SummaryLevel.Good => "Working",
            SummaryLevel.Paused => "Not helping right now",
            SummaryLevel.Warning => "Working, with a warning",
            _ => "Not working",
        };
        AutomationProperties.SetName(ADot, level);
        AutomationProperties.SetItemStatus(AHeadline, level);
    }

    /// <summary>
    /// True while the proxy counts connections by country (it has a list of countries it can read: the same answer as Settings' "Country counts are on");
    /// the countries are shown only then. Looked at again about once a minute and after Settings closes.
    /// </summary>
    internal bool CountsOn { get; set; }

    /// <summary>Whether the proxy counts by country, read from its settings file and the start of its two lists (a few KB); a test swaps it.</summary>
    internal Func<bool> ReadCountsOn { get; set; } = () =>
    {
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

    private DateTimeOffset _countsAt = DateTimeOffset.MinValue;

    private static string Details(SnowflakeReading r)
    {
        string nat = r.Reach switch
        {
            NetworkReach.EveryKind => "Your network suits every kind of visitor",
            NetworkReach.FewerKinds => "Your network suits fewer kinds of visitor",
            _ => "Which visitors your network suits is not known yet",
        };
        return string.IsNullOrEmpty(r.Version) ? nat : nat + Environment.NewLine + "Sharing program version " + r.Version;
    }

    /// <summary>The colours of the state dot outside high contrast. Each is 3 to 1 or better against both the light and the dark window (checked by a test).</summary>
    internal static readonly Color GoodColour = Color.FromRgb(0x2E, 0x9E, 0x5B);
    internal static readonly Color WarningColour = Color.FromRgb(0xB3, 0x6B, 0x00);
    internal static readonly Color ProblemColour = Color.FromRgb(0xD0, 0x3B, 0x3B);

    private static readonly SolidColorBrush GoodBrush = Frozen(GoodColour);
    private static readonly SolidColorBrush WarningBrush = Frozen(WarningColour);
    private static readonly SolidColorBrush ProblemBrush = Frozen(ProblemColour);

    private static SolidColorBrush Frozen(Color colour)
    {
        SolidColorBrush brush = new(colour);
        brush.Freeze();
        return brush;
    }

    /// <summary>The shape of the state dot (the tray icon's four): circle working, ring not helping right now, triangle warning, diamond not working.</summary>
    internal static Geometry DotShape(SummaryLevel level)
    {
        Geometry shape = level switch
        {
            SummaryLevel.Good => new EllipseGeometry(new Point(7, 7), 7, 7),
            SummaryLevel.Paused => new EllipseGeometry(new Point(7, 7), 6, 6),
            SummaryLevel.Warning => Geometry.Parse("M7,0.5 L13.5,13 L0.5,13 Z"),
            _ => Geometry.Parse("M7,0 L14,7 L7,14 L0,7 Z"),
        };
        shape.Freeze();
        return shape;
    }

    /// <summary>
    /// Draws the state dot. Outside high contrast its colour says the level; in high contrast it is Windows' own text colour, taken
    /// from the window's resources so it follows the theme (the shape and the sentence then say the level, as they always do).
    /// </summary>
    private void ShowDot(SummaryLevel level)
    {
        _level = level;
        ADot.Data = DotShape(level);
        bool ring = level == SummaryLevel.Paused;
        ADot.StrokeThickness = ring ? 2 : 0;
        DependencyProperty paint = ring ? Shape.StrokeProperty : Shape.FillProperty;
        DependencyProperty other = ring ? Shape.FillProperty : Shape.StrokeProperty;
        ADot.ClearValue(other);
        if (Contrast.IsHigh)
        {
            ADot.SetResourceReference(paint, SystemColors.WindowTextBrushKey);
            return;
        }
        switch (level)
        {
            case SummaryLevel.Good: ADot.SetValue(paint, GoodBrush); break;
            case SummaryLevel.Warning: ADot.SetValue(paint, WarningBrush); break;
            case SummaryLevel.Problem: ADot.SetValue(paint, ProblemBrush); break;
            default: ADot.SetResourceReference(paint, SystemColors.GrayTextBrushKey); break;
        }
    }

    /// <summary>Shows the next step, or hides the line when there is none; a screen reader is told when it says something new.</summary>
    private void ShowNextStep(string text)
    {
        ANextStep.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;   // shown first: a hidden line is not in what a screen reader sees
        if (text.Length == 0) { ANextStep.Text = string.Empty; return; }
        LiveRegion.Say(ANextStep, text);
    }

    /// <summary>
    /// Keeps the keyboard where the person had it. A button that is hidden or disabled takes the focus with it; it then goes to the
    /// next button that works. The first time something is offered and nothing has the focus, the focus goes to it, so Enter or
    /// Space does what the window is asking for.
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
        _acting = true;
        bool hadFocus = AAction.IsKeyboardFocused;
        AAction.IsEnabled = false;
        try
        {
            ControlResult result = await RunAction(action, _closed);
            if (action == ControlAction.Start && result == ControlResult.Done) { _status.NoteStartAccepted(DateTimeOffset.Now); }
            if (action == ControlAction.Start && result == ControlResult.NotInstalled) { _status.NoteNotInstalled(); }
            Note(result == ControlResult.NotInstalled ? string.Empty : SnowflakeServiceControl.Sentence(result));   // the window itself says nothing is set up
            await Task.Delay(Settle, _closed);   // the service takes a moment to change what its page says
            await AskAsync(waitIfBusy: true);
        }
        catch (OperationCanceledException)
        {
            // the window was closed while it worked
        }
        catch (Exception)
        {
            Note(SnowflakeServiceControl.Sentence(ControlResult.Failed));   // never an unhandled exception from a button
        }
        finally
        {
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                AAction.IsEnabled = true;
                if (hadFocus) { _ = AAction.IsVisible ? AAction.Focus() : Focus(); }   // a disabled button loses the keyboard focus; keep it somewhere
            }
        }
    }

    /// <summary>
    /// Sets the proxy up through the elevated helper (Windows asks for permission first), with the progress window up. A run the person
    /// declined, or that failed, leaves everything as it was; the progress window says which.
    /// </summary>
    private async Task SetUpAsync()
    {
        _acting = true;
        bool hadFocus = AAction.IsKeyboardFocused;
        AAction.IsEnabled = false;
        try
        {
            string? warning = await Task.Run(CheckTor, _closed);   // reads the registry and tor's settings: never on the window's thread
            _torAccepted = false;
            if (warning is not null)
            {
                if (!AskYesNo(warning + Environment.NewLine + Environment.NewLine + "Do you want to set it up anyway?")) { Note("Nothing was changed."); return; }
                _torAccepted = true;
            }
            if (!ConfirmSetUp()) { Note("Nothing was changed."); return; }   // what it shares, with whom and how it starts, said before anything is asked of Windows
            ElevatedOutcome outcome = await RunSetUp(_closed);
            if (outcome.Result.Done) { _status.NoteStartAccepted(DateTimeOffset.Now); }   // set up and started: "starting up" until it answers
            Note(outcome.Declined ? "Nothing was changed." : string.Empty);
            await Task.Delay(Settle, _closed);
            await AskAsync(waitIfBusy: true);
        }
        catch (OperationCanceledException)
        {
            // the window was closed while it worked
        }
        finally
        {
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                AAction.IsEnabled = true;
                if (hadFocus) { _ = AAction.IsVisible ? AAction.Focus() : Focus(); }   // as after Start: a disabled button loses the keyboard focus; keep it somewhere
            }
        }
    }

    /// <summary>
    /// Switches the proxy on again through the elevated helper (its settings say it is off; Windows asks for permission first), with the
    /// progress window up. Like Set up, a run the person declined or that failed leaves everything as it was.
    /// </summary>
    private async Task SwitchOnAsync()
    {
        _acting = true;
        bool hadFocus = AAction.IsKeyboardFocused;
        AAction.IsEnabled = false;
        try
        {
            ElevatedOutcome outcome = await RunSwitchOn(_closed);
            if (outcome.Result.Done) { _status.NoteStartAccepted(DateTimeOffset.Now); }   // on again and started: "starting up" until it answers
            Note(outcome.Declined ? "Nothing was changed." : string.Empty);
            await Task.Delay(Settle, _closed);
            await AskAsync(waitIfBusy: true);
        }
        catch (OperationCanceledException)
        {
            // the window was closed while it worked
        }
        finally
        {
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                AAction.IsEnabled = true;
                if (hadFocus) { _ = AAction.IsVisible ? AAction.Focus() : Focus(); }
            }
        }
    }

    /// <summary>What the helper is asked to do to switch the proxy on: its one setting, <c>enabled</c>, and nothing else.</summary>
    internal static Dictionary<string, JsonElement> SwitchOnArguments() => new() { ["enabled"] = JsonSerializer.SerializeToElement(true) };

    /// <summary>What the Switch on button does; a test swaps it for one that touches nothing.</summary>
    internal Func<CancellationToken, Task<ElevatedOutcome>> RunSwitchOn { get; set; } = null!;

    private Task<ElevatedOutcome> SwitchOnWithHelper(CancellationToken cancel)
    {
        string helper = System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeSettingsChange.OperationName, SwitchOnArguments(), cancel);
    }

    /// <summary>The name on the progress window and the questions the app asks.</summary>
    internal const string AppName = "Puddle Jumper";

    /// <summary>The numbers a new proxy starts with: ten people at once, no monthly limit, and paused on battery so a laptop is not drained (the same ones <see cref="SetupNotice"/> tells the person).</summary>
    internal static Dictionary<string, JsonElement> SetupArguments(string userSid, bool torWarningAccepted = false)
    {
        Dictionary<string, JsonElement> args = new()
        {
        ["userSid"] = JsonSerializer.SerializeToElement(userSid),
        ["capacity"] = JsonSerializer.SerializeToElement(SetupNotice.People),
        ["capGB"] = JsonSerializer.SerializeToElement(SetupNotice.MonthlyGB),
        ["capDay"] = JsonSerializer.SerializeToElement(SetupNotice.MonthStartsOnDay),
        ["pauseOnBattery"] = JsonSerializer.SerializeToElement(SetupNotice.PauseOnBattery),
        };
        if (torWarningAccepted) { args["torWarningAccepted"] = JsonSerializer.SerializeToElement(true); }
        return args;
    }

    private Task<ElevatedOutcome> SetUpWithHelper(CancellationToken cancel)
    {
        string? sid = WindowsIdentity.GetCurrent().User?.Value;
        string helper = System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeSetup.OperationName, SetupArguments(sid ?? string.Empty, _torAccepted), cancel);
    }

    private bool _torAccepted;

    /// <summary>The warning to show before setting up beside Tor, or null; the real one reads this PC. A test swaps it.</summary>
    internal Func<string?> CheckTor { get; set; } = () =>
    {
        try { return TorOnPc.Warning(new WindowsPcInventory().TorServices()); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return null;   // the helper checks again, with administrator rights
        }
    };

    /// <summary>Shows what the proxy shares, with whom and how it starts, and says whether the person chose to set it up; a test swaps it.</summary>
    internal Func<bool> ConfirmSetUp { get; set; } = null!;

    private bool ShowSetupNotice()
    {
        SetupNoticeWindow notice = new() { Owner = IsVisible ? this : null };
        return ShowModal(notice) == true;
    }

    /// <summary>Asks a yes-or-no question in an app window (the keyboard is on the no button); a test swaps it.</summary>
    internal Func<string, bool> AskYesNo { get; set; } = null!;

    private bool AskInWindow(string text) => ConfirmWindow.Ask(this, text, "Set it up anyway", "Do not set it up");

    /// <summary>What the Set up button does; a test swaps it for one that touches nothing.</summary>
    internal Func<CancellationToken, Task<ElevatedOutcome>> RunSetUp { get; set; } = null!;

    /// <summary>Whether the proxy's service exists; the real one asks Windows. A test swaps it.</summary>
    internal Func<CancellationToken, Task<ControlResult>> Probe { get; set; } = cancel => SnowflakeServiceControl.ProbeAsync(cancel: cancel);

    private async void OnSettings(object sender, RoutedEventArgs e) => await OpenSettingsAsync();

    /// <summary>
    /// Reads the settings and shows them (the Settings button, and Settings in the tray menu). Does nothing while a button press
    /// is still working or the settings are already open: the person never gets two.
    /// </summary>
    internal async Task OpenSettingsAsync()
    {
        if (_acting || _settingsOpen) { return; }
        try
        {
            SnowflakeSettings? current = ReadSettings();
            if (current is null)
            {
                Note("Puddle Jumper's settings could not be read.");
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
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Note("The settings could not be opened. Try again in a moment.");   // never an unhandled exception from a button
        }
    }

    private bool _settingsOpen;
    private AboutWindow? _about;

    /// <summary>The settings the proxy uses, from its settings file (a few hundred bytes; the person may read it), or null.</summary>
    internal Func<SnowflakeSettings?> ReadSettings { get; set; } = ReadSettingsFile;

    private static SnowflakeSettings? ReadSettingsFile()
    {
        try
        {
            System.IO.FileInfo file = new(SnowflakeProxy.ConfPath);
            if (!file.Exists || file.Length > SnowflakeConf.MostBytes) { return null; }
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
        try
        {
            SpeedLimit? limit = new WindowsSpeedLimits().Find(SnowflakeProxy.SpeedLimitName(SnowflakeProxy.ServiceName));
            return limit is null ? 0 : (int)Math.Min(SnowflakeProxy.MostMbit, (limit.BitsPerSecond + 999_999) / 1_000_000);
        }
        catch (Exception e) when (e is System.Management.ManagementException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            return null;   // not "no limit": the window then says the limit cannot be read
        }
    };

    /// <summary>Shows the settings window and says whether the proxy was removed through it; a test swaps it.</summary>
    internal Func<SnowflakeSettings, int?, bool> ShowSettings { get; set; } = null!;

    /// <summary>Shows the About window; a test swaps it.</summary>
    internal Action ShowAbout { get; set; } = null!;

    private void OnAbout(object sender, RoutedEventArgs e) => ShowAbout();

    private void ShowAboutWindow()
    {
        if (_about is { } open)
        {
            if (open.WindowState == WindowState.Minimized) { open.WindowState = WindowState.Normal; }
            _ = open.Activate();   // already open (the tray's About, pressed again): bring it forward, never a second
            return;
        }
        _about = new AboutWindow { Owner = this };
        try { _ = ShowModal(_about); }
        finally { _about = null; }
    }

    /// <summary>Shows a window and waits until it is closed; a test swaps it for one that does not block.</summary>
    internal Func<Window, bool?> ShowModal { get; set; } = window => window.ShowDialog();

    private bool ShowSettingsWindow(SnowflakeSettings current, int? speed)
    {
        SettingsWindow window = new(current, speed) { Owner = this };
        _ = window.ShowDialog();
        return window.Removed;
    }

        internal void NoteStartPressed(DateTimeOffset at) => _status.NoteStartAccepted(at);

    internal void NoteNotInstalled() => _status.NoteNotInstalled();

    private void Note(string text)
    {
        _note = text;
        _noteUntil = text.Length == 0 ? DateTimeOffset.MinValue : DateTimeOffset.Now + NoteFor;
        if (text.Length > 0) { ShowNextStep(text); }   // shown at once, not at the next reading, and said to a screen reader
    }

    /// <summary>What a button press does to the service; the real one asks Windows. A test swaps it for one that touches nothing.</summary>
    internal Func<ControlAction, CancellationToken, Task<ControlResult>> RunAction { get; set; } = (action, cancel) => action switch
    {
        ControlAction.Start => SnowflakeServiceControl.StartAsync(cancel: cancel),
        ControlAction.Pause => SnowflakeServiceControl.PauseAsync(cancel: cancel),
        _ => SnowflakeServiceControl.ContinueAsync(cancel: cancel),
    };

    /// <summary>How long to wait after a press before asking the proxy what it did (the service takes a moment to change its page).</summary>
    internal TimeSpan Settle { get; set; } = TimeSpan.FromMilliseconds(1500);

    /// <summary>True from a button press until what it did has been shown.</summary>
    internal bool IsActing => _acting;

    /// <summary>Whether the window is asking the proxy every few seconds (only while it is visible and not minimised).</summary>
    internal bool IsPolling => _timer.IsEnabled;

    private void Resume()
    {
        bool watching = IsVisible && WindowState != WindowState.Minimized;
        if (!watching) { _timer.Stop(); return; }
        if (_timer.IsEnabled) { return; }
        _timer.Start();
        _ = AskAsync();
    }

    private async Task AskAsync(bool waitIfBusy = false)
    {
        for (int i = 0; waitIfBusy && _asking && i < 40; i++) { await Task.Delay(100, _closed); }   // a poll already under way is older than the change
        if (_asking) { return; }
        _asking = true;
        try
        {
            SnowflakeReading? reading = null;
            try { reading = await SnowflakeProxy.ReadAsync(_closed); }
            catch (OperationCanceledException) { return; }   // the window was closed while it asked
            catch (Exception) { /* a poll that fails in some unexpected way is no reading */ }
            if (reading is null && DateTimeOffset.Now - _probedAt > ProbeEvery)
            {
                _probedAt = DateTimeOffset.Now;   // no answer: is it that there is no proxy here at all?
                try { if (await Probe(_closed) == ControlResult.NotInstalled) { _status.NoteNotInstalled(); } }
                catch (OperationCanceledException) { return; }
                catch (Exception) { /* not told: the usual Start button stays */ }
            }
            if (reading is not null && DateTimeOffset.Now - _countsAt > CountsEvery)
            {
                _countsAt = DateTimeOffset.Now;   // off the window's thread: it reads the settings file and the start of two lists
                try { CountsOn = await Task.Run(ReadCountsOn, _closed); }
                catch (OperationCanceledException) { return; }
                catch (Exception) { CountsOn = false; }
            }
            ProxyView? view = _status.Observe(reading, DateTimeOffset.Now);   // null: one missed poll after a good one, keep what is shown
            if (view is not null) { ApplyView(view); }   // not inside the catch above: a bug here should show, not hide
        }
        finally
        {
            _asking = false;
        }
    }
}