// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper's settings, as plain choices (issues #34 and #24): switches and number boxes in cards, no sentence on show (each is behind the small "i" of
/// its setting), and removing sharing, or removing Puddle Jumper, in a section of their own. Saving and removing go through the elevated helper (Windows asks
/// for permission first), with the progress window up. What needs the person's eye (a number that is wrong, a refusal, an update while it was open, sharing that
/// can be updated) is said in a strip above the footer, outside the scrolling part, and announced to a screen reader (issue sgc-labs/Chappaai#224).
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly SnowflakeSettingsForm _form;
    private readonly CancellationToken _closed;
    private bool _busy;
    private readonly bool _speedKnown;

    /// <summary>True while a run of the helper is under way (its progress window may stay up after); for tests.</summary>
    internal bool IsBusy => _busy;

    /// <summary>True on Windows Home, which never applies a speed limit (issue #93).</summary>
    private readonly bool _home;

    /// <summary>Whether Puddle Jumper started at sign-in as the window opened, or since the last save; null when this copy does not offer it (#95).</summary>
    private bool? _signIn;

    /// <summary>Whether the app checks for new versions, as the window opened or since the last save (#111).</summary>
    private bool _checkReleases;

    /// <summary>
    /// True while the person is closing the window themself: with Close, Esc, the title bar's X or Alt+F4. Only then is anything asked (issue #46): the window closes
    /// itself after a save or a removal, and with the app when it ends, and none of those may stop on a question.
    /// </summary>
    private bool _personCloses;
    private SnowflakeSettings _settings;
    private GeoIpReport? _report;

    /// <summary>
    /// Whether the first look at the country lists has been shown (issue sgc-labs/Chappaai#245). Until then the row is filled in silently: what a screen reader finds as the window opens is
    /// not a change, so it is read with the window rather than announced over it. Every later look (after the list is added or updated) is a change and is announced.
    /// </summary>
    private bool _countriesShown;
    private readonly int _originalDay;
    private AppUninstallPlan? _uninstallPlan;
    private SharingProgramState _sharing = SharingProgramState.Unknown;

    /// <summary>Creates the window on the settings now in use.</summary>
    /// <param name="current">The settings the proxy uses now.</param>
    /// <param name="speedMbit">The speed limit Windows holds now, in megabits a second (0 for none), or null when it could not be read.</param>
    /// <param name="homeEdition">True on Windows Home, which never applies a speed limit (issue #93): the switch is off, cannot be used, and says why.</param>
    /// <param name="signIn">Whether Puddle Jumper starts when the person signs in; null when this copy does not offer it (#95).</param>
    /// <param name="checkReleases">Whether the app checks for new versions (#111).</param>
    public SettingsWindow(SnowflakeSettings current, int? speedMbit = 0, bool homeEdition = false, bool? signIn = null, bool checkReleases = true)
    {
        ArgumentNullException.ThrowIfNull(current);
        _settings = current;
        _form = new SnowflakeSettingsForm(current, speedMbit ?? 0);
        _originalDay = _form.MonthStartsOnDay;
        _speedKnown = speedMbit is not null;
        _home = homeEdition;
        _signIn = signIn;
        _checkReleases = checkReleases;
        BrandWindow.Prepare(this);   // a window with no application look (a test) wears one of its own
        InitializeComponent();
        BrandWindow.ColourTitleBar(this, hideTitle: false);   // no band, so the title bar shows the title: only its colours are the brand's
        Confirm = copy => ConfirmWindow.Ask(MainWindow.AppName, this, copy);
        Tell = notice => ConfirmWindow.Tell(MainWindow.AppName, this, notice.Statement, notice.Text, notice.Fix);
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "Settings, scrolling");
        ScrollAccess.KeyboardReachable(AStrips, "Settings, messages, scrolling");
        SizeChanged += (_, _) => LimitStrips();
        Loaded += (_, _) => LimitStrips();
        AutomationProperties.SetHelpText(APeople, "A whole number from 1 to 200.");
        AutomationProperties.SetHelpText(AGB, "A whole number of gigabytes, from 1 up.");
        AutomationProperties.SetHelpText(ADay, "A day of the month from 1 to 28.");
        // a fact a person needs to use a switch or a box well is in its help text too, not only in the line that is shown while it applies (design rule 8): a screen reader that tabs to it hears it
        AutomationProperties.SetHelpText(ASpeed, "A whole number of megabits a second, from 1 to " + SnowflakeProxy.MostMbit.ToString(CultureInfo.CurrentCulture) + ". " + SpeedGuideText);
        AutomationProperties.SetHelpText(ALimitSpeed, _home ? SpeedHomeText : "When on, you can set the fastest it may send. " + SpeedGuideText + (_speedKnown ? string.Empty : " " + SpeedUnknownText));
        ASpeedUnknown.Text = _home ? SpeedHomeText : SpeedUnknownText;
        // Tab skips a greyed-out switch, so its "i" says it too (heard on Narrator, #28)
        if (!SpeedUsable) { AutomationProperties.SetHelpText(ASpeedInfo, AutomationProperties.GetHelpText(ASpeedInfo) + " " + ASpeedUnknown.Text); }
        // the choice is there only on a PC that has a battery, read as the window opens; what is saved is not touched either way (issue sgc-labs/Chappaai#253)
        BatteryShown = BatteryPresence.Reported();
        CancellationTokenSource cancel = new();
        _closed = cancel.Token;
        ALimitPeople.IsChecked = _form.LimitPeople;
        APeople.Text = _form.People.ToString(CultureInfo.CurrentCulture);
        ALimitMonth.IsChecked = _form.LimitMonth;
        AGB.Text = _form.MonthGB.ToString(CultureInfo.CurrentCulture);
        ADay.Text = _form.MonthStartsOnDay.ToString(CultureInfo.CurrentCulture);
        ASpread.IsChecked = _form.SpreadMonth;
        ALimitSpeed.IsChecked = !_home && _form.LimitSpeed;   // a limit Windows Home keeps does nothing there, so it is not shown as on
        ASpeed.Text = _form.SpeedMbit.ToString(CultureInfo.CurrentCulture);
        APause.IsChecked = _form.PauseOnBattery;
        AMetered.IsChecked = _form.PauseOnMetered;
        ShowCost(ConnectionCost.NotReported);
        AKeepLogs.IsChecked = _form.KeepLogs;
        ASignIn.IsChecked = _signIn == true;
        ASignInTitle.Visibility = ASignInCard.Visibility = _signIn is null ? Visibility.Collapsed : Visibility.Visible;
        ACheckReleases.IsChecked = _checkReleases;
        ALogsNote.Text = LogsNoteText;
        AReleasesNote.Text = ReleasesNoteText;
        ADeleteLogsNote.Text = DeleteLogsNoteText;
        ASpeedNote.Text = SpeedNoteText;
        AMeteredAbout.Text = MeteredHelp;
        ASpeedGuide.Text = SpeedGuideText;
        // A switch is changed by a screen reader or by voice control without a click: the boxes follow Checked and Unchecked, whoever changes it (issue sgc-labs/Chappaai#224).
        foreach (CheckBox choice in new[] { ALimitPeople, ALimitMonth, ASpread, ALimitSpeed, AKeepLogs })
        {
            choice.Checked += (_, _) => Sync();
            choice.Unchecked += (_, _) => Sync();
        }
        // Whatever the person edits, the sentence about a permission that was not given is about a form that is no longer the one it was said for (sgc-labs/Chappaai#260).
        foreach (CheckBox choice in new[] { ALimitPeople, ALimitMonth, ASpread, ALimitSpeed, APause, AMetered, AKeepLogs, ASignIn, ACheckReleases })
        {
            choice.Checked += (_, _) => PermissionSentenceIsOld();
            choice.Unchecked += (_, _) => PermissionSentenceIsOld();
        }
        foreach (TextBox box in new[] { APeople, AGB, ADay, ASpeed }) { box.TextChanged += (_, _) => PermissionSentenceIsOld(); }
        ASpread.Checked += (_, _) => { if (ASpreadNote.Visibility == Visibility.Visible) { LiveRegion.Announce(ASpreadNote); } };   // what ticking it does is said to a screen reader, which is not looking at it
        ALimitSpeed.Checked += (_, _) => { if (ASpeedGuide.Visibility == Visibility.Visible) { LiveRegion.Announce(ASpeedGuide); } };   // so is that the limit is a guide: said to a screen reader when it is switched on
        foreach ((ToggleButton glyph, UIElement note) in new (ToggleButton, UIElement)[]
        {
            (APeopleInfo, APeopleNote), (AMonthInfo, AMonthNote), (ASpreadInfo, ASpreadInfoNote), (ASpeedInfo, ASpeedNote), (AMeteredInfo, AMeteredAbout), (ALogsInfo, ALogsNote), (AReleasesInfo, AReleasesNote), (ACountryInfo, ACountryNotes),
        })
        {
            glyph.Checked += (_, _) => ShowNote(note, open: true);
            glyph.Unchecked += (_, _) => ShowNote(note, open: false);
        }
        ADeleteLogs.Click += async (_, _) => await SaveAsync(deleteKept: true);
        AGB.TextChanged += (_, _) => ShowSpreadNote();
        AOpenNew.Click += (_, _) => OpenNewVersion();
        AUpdateNow.Click += async (_, _) => await UpdateSharingAsync();
        ASave.Click += async (_, _) => await SaveAsync();
        ARemove.Click += async (_, _) => await RemoveAsync();
        ARemoveAll.Click += async (_, _) => await RemoveAllAsync();
        UninstallPlan = AppUninstall.PlanForThisCopy();   // only the installed copy has an app to remove
        ACountryButton.Click += async (_, _) => await UpdateCountriesAsync();
        // Said as the window opens, not only when something is pressed. Each look is away from the window's thread and they do not wait for one another.
        Loaded += async (_, _) => await Task.WhenAll(CheckProgramAsync(), LoadCountriesAsync(), CheckSharingAsync());
        System.ComponentModel.PropertyChangedEventHandler look = (_, e) => { if (Contrast.IsHighContrastSetting(e)) { _ = Dispatcher.InvokeAsync(() => BrandWindow.ColourTitleBar(this, hideTitle: false)); } };
        SystemParameters.StaticPropertyChanged += look;   // high contrast switched on or off while it is open: the title bar follows at once
        Closed += (_, _) =>
        {
            SystemParameters.StaticPropertyChanged -= look;
            StopPermissionTimer();
            cancel.Cancel();
            cancel.Dispose();
        };
        Sync();
        AClose.Click += (_, _) => _personCloses = true;   // Esc presses it too (it is the window's cancel button), before it closes the window
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(SeeTitleBarClose);
        RunSave = changes => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeSettingsChange.OperationName, changes, _closed);
        RunRemove = () => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeRemove.OperationName, new Dictionary<string, JsonElement>(), _closed);
        RunCountries = () => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeGeoIpUpdate.OperationName, new Dictionary<string, JsonElement>(), _closed);
        RunHelper = (operation, args) => RefusalFixes.RunWithProgress(this, HelperPath, operation, args, _closed);
    }

    /// <summary>Said under the title to a standard account (#206).</summary>
    internal const string StandardText = "Only an administrator can change or remove sharing.";

    /// <summary>Save's help for a standard account, whose save never asks Windows for anything.</summary>
    internal const string StandardSaveHelp = "Saves your changes.";

    /// <summary>True once the window was made the one a standard account gets.</summary>
    private bool _standard;

    /// <summary>
    /// Makes this the window a standard account gets (#206), before it is shown: the choices about sharing show what is set and cannot be changed, and nothing the
    /// helper would refuse is offered. The person's own choices (opening at sign-in, checking for new versions) are changed and saved as anyone's are.
    /// </summary>
    internal void ForStandardAccount()
    {
        _standard = true;
        AStandardNote.Text = StandardText + Environment.NewLine + SnowflakeSummary.AskAnAdministrator;
        AStandardNote.Visibility = Visibility.Visible;
        ADeleteLogsRow.Visibility = ACountryButton.Visibility = ACountryHelp.Visibility = Visibility.Collapsed;
        ARemoveTitle.Visibility = ARemovals.Visibility = Visibility.Collapsed;
        AutomationProperties.SetHelpText(ASave, StandardSaveHelp);
        ALogsNote.Text = StandardLogsNoteText;
        Sync();
        ShowMetered();
        FocusManager.SetFocusedElement(this, _signIn is null ? ACheckReleases : ASignIn);   // the first thing that can be changed
    }

    /// <summary>True once the proxy was removed from this PC through this window.</summary>
    public bool Removed { get; private set; }

    /// <summary>
    /// Settings does not close under its own question (issue sgc-labs/Chappaai#311): the question is a window that belongs to it, and a question left without the window it was asked in
    /// is never answered, so the main window would wait for Settings for good. The question is answered first, and Settings can be closed after that.
    /// </summary>
    /// <param name="e">What the closing may be stopped with.</param>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnClosing(e);
        bool person = _personCloses;
        _personCloses = false;   // asked once for each time they close it
        if (ModalOwner.IsHeld(this)) { e.Cancel = true; return; }
        // Closed by the person with something changed and not saved: they are asked first, and "Go back" leaves the window as it was, changes and all (issue #46).
        if (person && HasUnsavedChanges && !Confirm(ConfirmWords.CloseUnsaved)) { e.Cancel = true; }
    }

    /// <summary>
    /// Whether Save would do something (issue #69): the question follows what Save does, not what is typed. A limit switched on, edited and switched off again, or a number written
    /// another way (<c>010</c> for <c>10</c>), saves nothing, so it asks nothing. A number that is not one still asks: Save would refuse it, and the person is leaving it unsaid.
    /// The form is read without a message and without moving the keyboard: closing is not saving.
    /// </summary>
    internal bool HasUnsavedChanges => (!_standard && (!ReadFormQuietly() || _form.Changes() is not null)) || SignInChanged || ReleasesChanged;

    /// <summary>Whether the sign-in switch differs from what Windows holds.</summary>
    private bool SignInChanged => _signIn is { } was && (ASignIn.IsChecked == true) != was;

    /// <summary>Whether "Check for new versions" differs from the person's saved choice (#111).</summary>
    private bool ReleasesChanged => (ACheckReleases.IsChecked == true) != _checkReleases;

    /// <summary>Writes the person's Run entry (#95); a test swaps it.</summary>
    internal Action<bool> WriteSignIn { get; init; } = SignInStart.Write;

    /// <summary>Writes the person's choice to check for new versions (#111); a test swaps it.</summary>
    internal Action<bool> WriteReleaseChoice { get; init; } = ReleaseChoice.Write;

    /// <summary>Said when Windows refuses to change the sign-in entry or the choice to check for new versions.</summary>
    internal const string SignInRefused = "Windows would not let Puddle Jumper change that.";

    /// <summary>Saves the sign-in switch, which needs no permission; false (with the reason said) when Windows refused.</summary>
    private bool SaveSignIn()
    {
        bool on = ASignIn.IsChecked == true;
        if (!TryWrite(WriteSignIn, on)) { Say(SignInRefused, isProblem: true); return false; }
        _signIn = on;
        return true;
    }

    /// <summary>Saves "Check for new versions", which needs no permission; false (with the reason said) when Windows refused.</summary>
    private bool SaveReleases()
    {
        bool on = ACheckReleases.IsChecked == true;
        if (!TryWrite(WriteReleaseChoice, on)) { Say(SignInRefused, isProblem: true); return false; }
        _checkReleases = on;
        return true;
    }

    /// <summary>Writes one of the person's own choices; false when Windows refused.</summary>
    private static bool TryWrite(Action<bool> write, bool on)
    {
        try { write(on); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException or ArgumentException or InvalidOperationException) { return false; }
        return true;
    }

    /// <summary>The title bar's X, Alt+F4 and the window menu's Close all come as the window's "close" command: the person is closing it themself.</summary>
    private IntPtr SeeTitleBarClose(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WmSysCommand = 0x0112;
        const int ScClose = 0xF060;
        if (msg == WmSysCommand && ((int)wParam.ToInt64() & 0xFFF0) == ScClose) { _personCloses = true; }
        return IntPtr.Zero;
    }

    /// <summary>
    /// Whether "Pause on battery" is shown: only when Windows reports a battery (or cannot say). Hiding it changes nothing that is saved: the switch keeps what it was set to, and a save that
    /// changes other settings sends nothing about it unless the person changed it (they cannot while it is hidden).
    /// </summary>
    internal bool BatteryShown
    {
        get => APauseRow.Visibility == Visibility.Visible;
        private set
        {
            APauseRow.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            APauseDivider.Visibility = APauseRow.Visibility;
        }
    }

    /// <summary>Saves these changes through the helper; a test swaps it for one that touches nothing.</summary>
    internal Func<IReadOnlyDictionary<string, JsonElement>, Task<ElevatedOutcome>> RunSave { get; set; }

    /// <summary>Removes the proxy through the helper; a test swaps it for one that touches nothing.</summary>
    internal Func<Task<ElevatedOutcome>> RunRemove { get; set; }

    /// <summary>
    /// What the button that removes the app as well will do, or null when there is no such button (this is not the installed copy). Setting it
    /// shows or hides the button; a test sets it so nothing asks Windows.
    /// </summary>
    internal AppUninstallPlan? UninstallPlan
    {
        get => _uninstallPlan;
        set
        {
            _uninstallPlan = value;
            ARemoveAll.Visibility = value is null ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>Starts the app's removal as the plan says and, when that is the installer, ends this program; a test swaps it for one that starts nothing.</summary>
    internal Func<AppUninstallPlan, UninstallStart> StartUninstall { get; set; } = plan =>
    {
        if (TestStartUninstall is { } fake) { return fake(plan); }
        RealPc.Counts.Reached(RealPcSeam.Uninstall);
        UninstallStart result = UninstallStart.Failed;
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        // the program ends only when the setup is really going; the person's words for the other results are said by the window. Windows' list of installed
        // apps opens as the person signed in, even from a copy that kept administrator rights (AsThePerson); the setup is started as before, because its start
        // is told by the process it gives, which a start through the desktop's shell does not
        _ = App.EndWith(() => (result = AppUninstall.Start(plan, programData,
            info => info.FileName == AppUninstall.InstalledAppsAddress ? AsThePerson.Start(info) : Process.Start(info))) == UninstallStart.Started);
        return result;
    };

    /// <summary>What every Settings window a test builds does for <see cref="StartUninstall"/> unless the test sets its own; null in the app (issue #1).</summary>
    internal static Func<AppUninstallPlan, UninstallStart>? TestStartUninstall { get; set; }

    /// <summary>What every Settings window a test builds answers for <see cref="ReadCountries"/> unless the test sets its own; null in the app (issue #1).</summary>
    internal static Func<SnowflakeSettings, CancellationToken, Task<GeoIpReport?>>? TestReadCountries { get; set; }

    /// <summary>Tells the person something in an app window, with Close and the notice's fix when it has one; true when the fix was pressed. A test swaps it.</summary>
    internal Func<UninstallNotice, bool> Tell { get; set; }

    /// <summary>Adds or updates the proxy's list of countries through the helper; a test swaps it for one that touches nothing.</summary>
    internal Func<Task<ElevatedOutcome>> RunCountries { get; set; }

    /// <summary>
    /// Runs one named operation in the helper behind the progress window (the update of the sharing program goes through this, with its name and its arguments, so a
    /// test sees exactly what is asked of the helper); a test swaps it for one that touches nothing.
    /// </summary>
    internal Func<string, IReadOnlyDictionary<string, JsonElement>, Task<ElevatedOutcome>> RunHelper { get; set; }

    /// <summary>Whether the sharing program in use is the one that comes with this app, read away from the window's thread (it hashes one file); a test swaps it.</summary>
    internal Func<CancellationToken, Task<SharingProgramState>> ReadSharingProgram { get; set; } = SharingProgramReader.ReadAsync;

    /// <summary>The account the app runs as, which is the one the helper is told it acts for; a test swaps it.</summary>
    internal Func<string> UserSid { get; set; } = RealPc.UserSid;

    /// <summary>What the helper is asked to do to update the sharing program: the account it is for, and nothing else.</summary>
    /// <param name="userSid">The account the app runs as.</param>
    internal static Dictionary<string, JsonElement> SharingUpdateArguments(string userSid) => new() { ["userSid"] = JsonSerializer.SerializeToElement(userSid) };

    /// <summary>
    /// Looks at the proxy's list of countries and at whether a newer one can be had, off the window's thread (it reads about 26 MB to be sure
    /// of the app's own copy); null when it could not be looked at. A test swaps it.
    /// </summary>
    internal Func<SnowflakeSettings, CancellationToken, Task<GeoIpReport?>> ReadCountries { get; set; } =
        (settings, cancel) =>
        {
            if (TestReadCountries is { } fake) { return fake(settings, cancel); }
            RealPc.Counts.Reached(RealPcSeam.CountryLists);
            return Task.Run(() => GeoIpCheck.ForThisPcAsync(settings, AppContext.BaseDirectory, cancel), cancel);
        };

    /// <summary>Asks the person a yes-or-no question in an app window (its words, <see cref="ConfirmCopy"/>, buttons included; the keyboard is on the one that changes nothing); a test swaps it.</summary>
    internal Func<ConfirmCopy, bool> Confirm { get; set; }

    private static string HelperPath => System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");

    private void Sync()
    {
        APeople.IsEnabled = ALimitPeople.IsChecked == true;
        AGB.IsEnabled = ALimitMonth.IsChecked == true;
        ADay.IsEnabled = ALimitMonth.IsChecked == true;
        ASpread.IsEnabled = ALimitMonth.IsChecked == true;
        ShowSpreadNote();
        ASpeed.IsEnabled = SpeedUsable && ALimitSpeed.IsChecked == true;
        ALimitSpeed.IsEnabled = SpeedUsable;
        ADeleteLogs.IsEnabled = !_busy && AKeepLogs.IsChecked != true;   // deleting is for logs that are off: while they are kept Puddle Jumper is writing them
        ADeleteLogsNote.Visibility = AKeepLogs.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ASpeedUnknown.Visibility = SpeedUsable ?Visibility.Collapsed : Visibility.Visible;   // a switch that is greyed out says why, on Windows Home and when the limit could not be read
        ASpeedGuide.Visibility = SpeedUsable && ALimitSpeed.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;   // a limit that is on is a guide: said where it is set, not only behind the "i"
        if (_standard)
        {
            ALimitPeople.IsEnabled = APeople.IsEnabled = ALimitMonth.IsEnabled = AGB.IsEnabled = ADay.IsEnabled = ASpread.IsEnabled = false;
            ALimitSpeed.IsEnabled = ASpeed.IsEnabled = APause.IsEnabled = AKeepLogs.IsEnabled = false;
            ADeleteLogsNote.Visibility = Visibility.Collapsed;   // there is no button for it to explain
        }
        ADayLabel.SetResourceReference(TextBlock.ForegroundProperty, ADay.IsEnabled ? "Brand.Text" : "Brand.TextDisabled");   // the box's own words are greyed with it, as a switch's are
    }

    /// <summary>Opens or closes the note behind an "i"; an opened note is announced to a screen reader, which is not looking where it appears.</summary>
    private static void ShowNote(UIElement note, bool open)
    {
        note.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (!open) { return; }
        foreach (TextBlock sentence in note is TextBlock own ? [own] : note is Panel panel ? panel.Children.OfType<TextBlock>().Where(t => t.Visibility == Visibility.Visible) : [])
        {
            LiveRegion.Announce(sentence);
        }
    }

    /// <summary>
    /// Says what spreading the month does, while "Spread it across the month" is ticked and the monthly limit is on: what a day's share is (it follows the typing) and
    /// that sharing stops for the rest of the day at it, until midnight. The amount in the box may be anything the person is half-way through typing, so while it is
    /// not a number the sentence says what happens without the figure. Nothing is said while the box is not ticked, or the monthly limit is off.
    /// </summary>
    private void ShowSpreadNote()
    {
        bool on = ASpread.IsChecked == true && ALimitMonth.IsChecked == true;
        string share = on && TryNumber(AGB.Text, out int gb) && gb is >= 1 and <= 999999 ? SnowflakeSettingsForm.DailyShareText(gb) : string.Empty;
        ASpreadNote.Text = !on ? string.Empty : share.Length == 0 ? SpreadWithoutAmount : $"That is {share}. When that much is used, it stops until midnight.";
        ASpreadNote.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Said while spreading is ticked and no amount is typed yet: what happens at a day's share, which does not need the figure.</summary>
    internal const string SpreadWithoutAmount = "After 1/30 of the monthly amount is used, it stops until midnight.";

    /// <summary>Behind the "i" of "Check for new versions" (#111): what is asked, of whom, how often, what they see, and that nothing is fetched.</summary>
    internal const string ReleasesNoteText = "A while after it starts, then about once a day while it runs, Puddle Jumper asks GitHub for its list of releases. GitHub sees your internet address, as any website does. Nothing is downloaded or installed.";

    /// <summary>Said under Delete logs while it is greyed out because the logs are being kept.</summary>
    internal const string DeleteLogsNoteText = "Turn Keep logs off to delete them.";

    /// <summary>Said under the speed limit while it is on: it was not measured whether it holds everything that is sent (the whole note is behind the "i").</summary>
    internal const string SpeedGuideText = "Treat this limit as a guide.";

    /// <summary>What an "i" button does, for a screen reader, as the XAML says it of the others.</summary>
    private const string NoteGlyphHelp = "Shows or hides a note about this setting.";

    /// <summary>What the metered switch does, for a screen reader and behind its "i": Windows' own word, with the case most people meet.</summary>
    internal const string MeteredHelp = "When on, it pauses on a connection Windows calls metered, such as a phone's hotspot.";

    /// <summary>Said under the metered switch when the proxy asked Windows and got no answer (issue #23), as on Windows 10 before version 2004: the connection does not pause sharing.</summary>
    internal const string MeteredUnknownText = "Windows cannot say if this connection is metered, so this does not pause sharing.";

    /// <summary>Said under the metered switch, greyed out, when it cannot be told that the sharing program in use is one that knows the setting, and no button here would change that.</summary>
    internal const string MeteredUnavailableText = "Not available right now.";

    /// <summary>Said under the metered switch, greyed out, while the button above the footer would put the right sharing program in place: "Update Snowflake first."</summary>
    internal static string MeteredFirstText(SharingProgramState state) => MainWindow.SharingButton(state) + " first.";

    private ConnectionCost _cost = ConnectionCost.NotReported;

    /// <summary>
    /// Says what the proxy last heard from Windows about the connection, when that is that it cannot tell. The proxy asks only while the saved choice is on, so anything
    /// else says nothing here.
    /// </summary>
    internal void ShowCost(ConnectionCost cost)
    {
        _cost = cost;
        ShowMetered();
    }

    /// <summary>
    /// The metered switch can be changed only while the sharing program in use is the one that comes with this version: an earlier one refuses a settings file with that
    /// line, so the helper writes it for no other. A switch that is greyed out says why once the program has been looked at.
    /// </summary>
    private void ShowMetered()
    {
        bool usable = _sharing == SharingProgramState.UpToDate;
        AMetered.IsEnabled = usable && !_standard;   // one of the sharing choices only an administrator can change (#206)
        string note = _standard ? string.Empty   // the line about sharing already says who changes it, and no note names a button this account does not have
            : _sharingLooked && !usable ? (MainWindow.OffersSharingButton(_sharing) && AStale.Visibility != Visibility.Visible ? MeteredFirstText(_sharing) : MeteredUnavailableText)
            : _cost == ConnectionCost.Unknown ? MeteredUnknownText : string.Empty;
        AMeteredNote.Text = note;
        AMeteredNote.Visibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetHelpText(AMetered, note.Length > 0 ? MeteredHelp + " " + note : MeteredHelp);
        AutomationProperties.SetHelpText(AMeteredInfo, !usable && note.Length > 0 ? NoteGlyphHelp + " " + note : NoteGlyphHelp);   // Tab skips the greyed switch and lands on its "i"
    }

    /// <summary>Said under the speed limit, which is greyed out, when Windows' speed rule could not be read: why the switch cannot be used, and what to do.</summary>
    internal const string SpeedUnknownText = "Could not read the speed limit. Close and reopen Settings.";

    /// <summary>
    /// Said under the speed limit, which is off and greyed out, on Windows Home (issue #93): Home keeps the Windows rule the limit is made of but never applies it, so the
    /// switch cannot be used there. Shown whenever the window is open, not behind the "i", and read to a screen reader with the switch.
    /// </summary>
    internal const string SpeedHomeText = "Not available on Windows Home.";

    /// <summary>Whether the speed limit can be changed here: Windows can hold it on this PC (not Home) and it was read as the window opened.</summary>
    private bool SpeedUsable => _speedKnown && !_home;

    /// <summary>Takes what is typed into the form, saying nothing and moving nothing; false when a number is not one (the form then has a problem).</summary>
    private bool ReadFormQuietly()
    {
        _form.LimitPeople = ALimitPeople.IsChecked == true;
        _form.LimitMonth = ALimitMonth.IsChecked == true;
        _form.SpreadMonth = ASpread.IsChecked == true;
        _form.PauseOnBattery = APause.IsChecked == true;
        _form.PauseOnMetered = AMetered.IsChecked == true;
        _form.KeepLogs = AKeepLogs.IsChecked == true;
        _form.DeleteKept = false;   // not on the form: a yes to deleting the logs is asked at each Save and is for that save only, so one that did not finish leaves nothing changed behind
        // On Windows Home the limit is not the person's to change: the form keeps what Windows holds, so Save never asks for a limit there and the window
        // never thinks the switch was changed (issue #93). A limit Home already keeps is left as it is: it does nothing there.
        if (!_home)
        {
            _form.LimitSpeed = ALimitSpeed.IsChecked == true;
            bool speedOk = TryNumber(ASpeed.Text, out int speed);
            _form.SpeedMbit = speedOk ? speed : 0;
        }
        // A box that is switched off keeps its number; a number that is not a number is a problem only where it matters.
        bool peopleOk = TryNumber(APeople.Text, out int people);
        bool gbOk = TryNumber(AGB.Text, out int gb);
        bool dayOk = TryNumber(ADay.Text, out int day);
        _form.People = peopleOk ? people : 0;
        _form.MonthGB = gbOk ? gb : 0;
        // The day only matters while the monthly limit is on; with it off the box is greyed out, so what is in it cannot be a problem.
        _form.MonthStartsOnDay = !_form.LimitMonth ? _originalDay : dayOk ? day : 0;
        return _form.Problem is null;
    }

    /// <summary>Takes what is typed into the form; false (with the problem shown) when a number is not one.</summary>
    private bool ReadForm()
    {
        if (ReadFormQuietly())
        {
            ClearStatus();
            return true;
        }
        string problem = _form.Problem!;
        Say(problem, isProblem: false);   // a hint in the note style (a ring, the text colour), not a fault with a diamond: Save is still refused and the keyboard still goes to the box (#12)
        if (OffendingBox(problem) is { } box)
        {
            _ = box.Focus();   // the keyboard goes to the number to fix, with what is in it selected to type over
            box.SelectAll();
        }
        return false;
    }

    /// <summary>
    /// Says a sentence in the strip above the footer (never inside the scrolling choices) and tells a screen reader, again if it is the same sentence again. It is the first thing in
    /// the strip and the strip is scrolled back to its top, so a sighted person sees it even when the strip scrolls at the biggest text (measured before: it sat about 64 pixels below the visible part at 150% text and 154 to 167 at 225%). A problem has a diamond and the danger colour; a note, such as "nothing was changed", a ring and the text colour: never a colour alone.
    /// </summary>
    internal void Say(string sentence, bool isProblem)
    {
        AMark.Level = isProblem ? SummaryLevel.Problem : SummaryLevel.Paused;   // the family's diamond for a problem, its ring for a note
        AProblem.SetResourceReference(Control.ForegroundProperty, isProblem ? "Brand.DangerText" : "Brand.Text");
        AProblem.Visibility = Visibility.Visible;   // shown before it is said: a hidden line is not in what a screen reader sees
        AStrips.ScrollToTop();   // the newest message is first in the strip: a person who had scrolled it down sees it
        LiveRegion.Say(AProblem, sentence, always: true);
        KeepTheKeyboardInView();
    }

    /// <summary>
    /// The strip is scrolled to its top for a new message. When the keyboard is on a button lower in the strip (Update Snowflake, Open the new version) and that button is now scrolled out of sight,
    /// the keyboard goes to the message instead (it is a box a person can reach, and it is in sight), so it is never somewhere that cannot be seen; Tab then goes on to the buttons, which
    /// scroll into view as they get it. When both fit, nothing moves.
    /// </summary>
    private void KeepTheKeyboardInView()
    {
        if (Keyboard.FocusedElement is not FrameworkElement focused || !focused.IsDescendantOf(AStrips) || ReferenceEquals(focused, AProblem)) { return; }
        UpdateLayout();
        Rect viewport = new(0, 0, AStrips.ViewportWidth, AStrips.ViewportHeight);
        Rect box = focused.TransformToAncestor(AStrips).TransformBounds(new Rect(focused.RenderSize));
        // measured inside the strip's content, which is scrolled: the strip's own coordinates are the viewport's
        if (box.Top < viewport.Top - 0.5 || box.Bottom > viewport.Bottom + 0.5) { _ = AProblem.Focus(); }
    }

    private void ClearStatus()
    {
        StopPermissionTimer();
        AProblem.Visibility = Visibility.Collapsed;
        AProblem.Text = string.Empty;
    }

    /// <summary>Said when Windows' permission prompt is declined, or could not be shown: nothing was done (issue sgc-labs/Chappaai#224; before, the window said nothing at all).</summary>
    internal const string PermissionNotGiven = "Windows did not get your permission, so nothing was changed.";

    /// <summary>
    /// How long the sentence above stays up, whatever is edited, so a screen reader has been told it (it is announced when it is said, and a line that is gone before the reader fetches it
    /// is heard as nothing). Edits made after that clear it: what it says is about the form as it was when Windows was asked (sgc-labs/Chappaai#260).
    /// </summary>
    internal static readonly TimeSpan PermissionSentenceHold = TimeSpan.FromSeconds(3);

    /// <summary>The time the sentence about a permission is held by; a test swaps it to let seconds pass.</summary>
    internal Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.Now;

    private DateTimeOffset _permissionSaid = DateTimeOffset.MinValue;

    /// <summary>
    /// A box or a switch was edited: the sentence that Windows did not get permission goes, once it has been up for <see cref="PermissionSentenceHold"/>. An edit made inside the hold
    /// does not leave it up for good: it goes when the hold is over (the person who ticks one switch and stops would otherwise see it for ever, sgc-labs/Chappaai#260). Any other line stays.
    /// </summary>
    private void PermissionSentenceIsOld()
    {
        if (_permissionSaid == DateTimeOffset.MinValue) { return; }
        if (!string.Equals(AProblem.Text, PermissionNotGiven, StringComparison.Ordinal)) { _permissionSaid = DateTimeOffset.MinValue; StopPermissionTimer(); return; }   // something else is being said now: that is not ours to clear
        TimeSpan left = PermissionSentenceHold - (Clock() - _permissionSaid);
        if (left > TimeSpan.Zero) { ClearPermissionSentenceIn(left); return; }
        _permissionSaid = DateTimeOffset.MinValue;
        ClearStatus();
    }

    private System.Windows.Threading.DispatcherTimer? _permissionTimer;

    /// <summary>Takes the sentence away when its hold is over, if nothing has replaced or cleared it by then.</summary>
    private void ClearPermissionSentenceIn(TimeSpan left)
    {
        if (_permissionTimer is not null) { return; }   // already on its way
        System.Windows.Threading.DispatcherTimer timer = new() { Interval = left };
        _permissionTimer = timer;
        timer.Tick += (_, _) =>
        {
            StopPermissionTimer();
            if (_permissionSaid != DateTimeOffset.MinValue && string.Equals(AProblem.Text, PermissionNotGiven, StringComparison.Ordinal))
            {
                _permissionSaid = DateTimeOffset.MinValue;
                ClearStatus();
            }
        };
        timer.Start();
    }

    private void StopPermissionTimer()
    {
        _permissionTimer?.Stop();
        _permissionTimer = null;
    }

    /// <summary>
    /// Says what a run of the helper that did not finish came to, in the strip above the footer: that permission was not given (the progress window just
    /// closes then), or the short line the progress window shows for how the run ended (<see cref="ElevatedProgressModel.FailureLine"/>), which is gone from the screen once that
    /// window is closed.
    /// </summary>
    private void SayNotDone(ElevatedOutcome outcome)
    {
        if (outcome.Declined)
        {
            StopPermissionTimer();   // one that was waiting was for the sentence said before
            Say(PermissionNotGiven, isProblem: false);
            _permissionSaid = Clock();
        }
        else { Say(ElevatedProgressModel.FailureLine(outcome.Result), isProblem: true); }
    }

    /// <summary>What says whether this copy was replaced by an upgrade while it was open (issue sgc-labs/Chappaai#225); a test swaps it for a fake.</summary>
    internal IProgramReplaced ProgramCheck { get; set; } = ThisProgram.Check;

    /// <summary>What the button for the new version does: opens the installed copy and ends this one; a test swaps it.</summary>
    internal Action OpenNewVersion { get; set; } = UpdatedWhileOpen.OpenNew;

    /// <summary>Said above the footer once this copy was replaced.</summary>
    internal const string UpdatedWhileOpenText = UpdatedWhileOpen.Sentence;

    /// <summary>Shows the notice and its one button, and puts the keyboard on the button (it is the one thing to do, and it is below the scrolling part: Tab would take a while), unless the look finished by itself while the person was typing in a box; or hides them.</summary>
    private void ShowUpdatedWhileOpen(bool replaced, bool pressed)
    {
        AStale.Visibility = replaced ? Visibility.Visible : Visibility.Collapsed;   // shown before it is said, as the problem is
        if (!replaced) { return; }
        AUpdate.Visibility = Visibility.Collapsed;   // see ShowSharingUpdate: the two buttons are never shown together
        ShowMetered();   // its note must not name the button just taken away
        LiveRegion.Say(AStaleText, UpdatedWhileOpen.Sentence, always: true);
        // The notice sits below a message that is showing (a message is first in the strip, so it is never left below the fold), so it is scrolled into view: a person who is told only by a screen
        // reader, and sees a message and nothing of the update, is not told the same as one who looks.
        UpdateLayout();
        AStale.BringIntoView();
        // a person typing in a box is not pulled out of it (the look can be slow): the notice is announced, and Tab reaches the button; anywhere else, the one thing to do gets the keyboard
        if (pressed || Keyboard.FocusedElement is not TextBox) { _ = AOpenNew.Focus(); }
    }

    /// <summary>Looks, away from the window's thread, at whether this copy was replaced, and says so if it was (as the window opens).</summary>
    internal async Task CheckProgramAsync()
    {
        bool replaced = await HasBeenReplacedAsync();
        if (_closed.IsCancellationRequested) { return; }
        ShowUpdatedWhileOpen(replaced, pressed: false);
    }

    private async Task<bool> HasBeenReplacedAsync()
    {
        try { return await ProgramCheck.HasBeenReplacedAsync(); }
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }   // not sure is not "replaced"
    }

    /// <summary>
    /// True (with the notice and its button shown, and the keyboard on the button) when this copy was replaced: nothing is started, because the change would fail and say the
    /// wrong thing. The look is away from the window's thread, so a second press while it looks does nothing.
    /// </summary>
    private async Task<bool> StopIfReplacedAsync()
    {
        _busy = true;
        bool replaced;
        try { replaced = await HasBeenReplacedAsync(); }
        finally { _busy = false; }
        if (_closed.IsCancellationRequested) { return true; }
        ShowUpdatedWhileOpen(replaced, pressed: true);
        return replaced;
    }

    /// <summary>Looks at the sharing program in use and offers its update when it is not the one that comes with this version (issue sgc-labs/Chappaai#233).</summary>
    internal async Task CheckSharingAsync()
    {
        SharingProgramState state;
        try { state = await ReadSharingProgram(_closed); }
        catch (OperationCanceledException) { return; }   // the window was closed while it looked
        catch (Exception e) when (e is not OutOfMemoryException) { state = SharingProgramState.Unknown; }
        if (_closed.IsCancellationRequested) { return; }
        ShowSharingUpdate(state);
    }

    /// <summary>Said above the footer while the sharing program in use can be replaced by the one that comes with this version.</summary>
    internal const string SharingUpdateText = "A newer version of Snowflake is ready. Anyone Puddle Jumper is helping moves to another volunteer after a short pause.";

    /// <summary>How much of the window the messages above the footer may take before they scroll inside it, so the choices always have room: two fifths of the tallest the window may be.</summary>
    internal const double StripsShare = 0.4;

    private void LimitStrips() => AStrips.MaxHeight = double.IsInfinity(MaxHeight) ? double.PositiveInfinity : Math.Max(96, MaxHeight * StripsShare);

    /// <summary>Said above the footer once an update finished and a second look found the program in use is the one that comes with this version (issue sgc-labs/Chappaai#252 review: it finished silently).</summary>
    internal const string SharingUpdated = "Sharing is up to date.";

    /// <summary>Said above the footer while a different version of Snowflake is in use (#97): one the app does not know, so not called older.</summary>
    internal const string SharingDifferentText = MainWindow.SharingDifferentLine + " Anyone Puddle Jumper is helping moves to another volunteer after a short pause.";

    /// <summary>Said above the footer while an update of the sharing program was cut short: sharing cannot start until it is finished.</summary>
    internal const string SharingRepairText = "Sharing cannot start: Snowflake's update was cut short. Update Snowflake finishes it.";   // the main window's card says less, to fit whole at its smallest (#97)

    /// <summary>Shows the one button for an update that is ready or a repair that is needed, and nothing for any other answer (not set up, up to date, or not sure).</summary>
    private void ShowSharingUpdate(SharingProgramState state)
    {
        _sharing = state;
        // not while this copy was replaced by an upgrade: "Open the new version" is the one thing to press then, and the new copy offers the update itself (a press here would only stop at that notice)
        bool offer = MainWindow.OffersSharingButton(state) && AStale.Visibility != Visibility.Visible;
        AUpdate.Visibility = offer ? Visibility.Visible : Visibility.Collapsed;   // shown before it is said, as the problem is
        if (offer)
        {
            string text = state switch
            {
                SharingProgramState.NeedsRepair => SharingRepairText,
                SharingProgramState.Different => SharingDifferentText,
                _ => SharingUpdateText,
            };
            if (_standard) { text = MainWindow.SharingStandardLine(state); }
            AUpdateNow.Visibility = _standard ? Visibility.Collapsed : Visibility.Visible;
            AUpdateNow.Content = MainWindow.SharingButton(state);
            // what the window opens with is read with it, not announced over it (as the country lists are, issue sgc-labs/Chappaai#245); a change after that is a change and is announced
            if (_sharingLooked) { LiveRegion.Say(AUpdateText, text); }
            else { AUpdateText.Text = text; }
            AutomationProperties.SetHelpText(AUpdateNow, MainWindow.SharingHelp(state));   // the same words as the main window's button, so a repair is not described as an update
        }
        else { AUpdateText.Text = string.Empty; }   // gone: if it comes back, that is a change to announce, even in the very same words
        _sharingLooked = true;
        ShowMetered();
    }

    /// <summary>Whether the first look at the sharing program has been shown (as <see cref="_countriesShown"/> is for the country lists): what it found as the window opened is not announced, what it finds later is.</summary>
    private bool _sharingLooked;

    private async Task UpdateSharingAsync()
    {
        if (_busy || _standard || !MainWindow.OffersSharingButton(_sharing) || await StopIfReplacedAsync()) { return; }
        SharingProgramState was = _sharing;
        if (!Confirm(ConfirmWords.ForSharing(was))) { return; }
        await RunBusyAsync(async () =>
        {
            var arguments = SharingUpdateArguments(UserSid());   // before the ask, so a throw here says nothing was changed
            ElevatedOutcome outcome = await AskHelper(() => RunHelper(SnowflakeUpdate.OperationName, arguments));
            if (!outcome.Result.Done)
            {
                SayNotDone(outcome);
                return;
            }
            await CheckSharingAsync();   // looked at again, not assumed: the button goes when the program in use is the one that comes with this version
            if (_sharing == SharingProgramState.UpToDate && !_closed.IsCancellationRequested) { Say(was == SharingProgramState.Different ? MainWindow.SharingPutBack : SharingUpdated, isProblem: false); }   // the strip would go quietly, and the progress window that said it is gone
        });
    }

    /// <summary>
    /// The number box a problem is about: the one that, made valid, changes what is wrong with the form (the form says the first
    /// problem it finds, so mending that one changes the sentence). Null when no box is the cause.
    /// </summary>
    private TextBox? OffendingBox(string problem)
    {
        (TextBox Box, Func<int> Get, Action<int> Set)[] boxes =
        [
            (APeople, () => _form.People, v => _form.People = v),
            (AGB, () => _form.MonthGB, v => _form.MonthGB = v),
            (ADay, () => _form.MonthStartsOnDay, v => _form.MonthStartsOnDay = v),
            (ASpeed, () => _form.SpeedMbit, v => _form.SpeedMbit = v),
        ];
        foreach ((TextBox box, Func<int> get, Action<int> set) in boxes)
        {
            int was = get();
            set(1);   // a valid value in every box
            bool mended = !string.Equals(_form.Problem, problem, StringComparison.Ordinal);
            set(was);
            if (mended && box.IsEnabled) { return box; }
        }
        return null;
    }

    private static bool TryNumber(string text, out int value) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out value);

    /// <summary>Saves; with <paramref name="deleteKept"/> (the button that deletes the logs) the logs kept so far are deleted with it, after the person says yes.</summary>
    private async Task SaveAsync(bool deleteKept = false)
    {
        if (_busy || (!_standard && !ReadForm())) { return; }   // a standard account's form is left as read: only its own choices are saved
        if ((deleteKept || _form.Changes() is not null) && await StopIfReplacedAsync()) { return; }   // nothing to change, nothing to stop for
        _form.DeleteKept = false;
        if (deleteKept)
        {
            // the button that deletes the logs saves every other change in the window too, and that is said in the question; turning the logs off is not an "other" one: it is why the button is there
            bool saveOthers = _form.Changes() is { } pending && pending.Keys.Any(k => k != "keepLogs");
            if (!Confirm(ConfirmWords.DeleteLogs(ConfirmWords.KeepThem, savesOthers: saveOthers))) { return; }
            _form.DeleteKept = true;
        }
        else if (_form.TurnsLogsOff)
        {
            _form.DeleteKept = Confirm(ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, turnsOff: true));   // "no" keeps them, as the person had them: the save, which turns logs off, still goes ahead (sgc-labs/Chappaai#286)
        }
        IReadOnlyDictionary<string, JsonElement>? changes = _form.Changes();
        if (changes is not null && _form.Warning is { } warning && !Confirm(ConfirmWords.SaveDisconnects(warning, ConfirmWords.DoNotSave))) { return; }
        bool? signInWas = SignInChanged ? _signIn : null;
        bool? releasesWas = ReleasesChanged ? _checkReleases : null;
        if (signInWas is not null && !SaveSignIn()) { return; }   // the person's own entry: no permission needed, so it is saved first, and a refusal of it stops the rest
        if (releasesWas is not null && !SaveReleases())
        {
            // as a refusal of the sign-in entry does, a refusal of this one stops the rest, and what was saved just now is put back
            if (signInWas is { } back && !PutSignInBack(back)) { Say(OnlySignInChanged, isProblem: true); }
            return;
        }
        if (changes is null)
        {
            Close();   // nothing else differs: nothing more to do
            return;
        }
        await RunBusyAsync(async () =>
        {
            ElevatedOutcome outcome = await AskHelper(() => RunSave(changes));
            if (outcome.Result.Done) { CloseAfterProgress(); return; }
            string? left = PutOwnChoicesBack(signInWas, releasesWas);   // the window says nothing was changed: so the person's own choices are as they were too (#118)
            SayNotDone(outcome);
            if (left is not null) { Say(left, isProblem: true); }   // Windows would not even put them back: say exactly what did change
        }, failed: () =>
        {
            if (PutOwnChoicesBack(signInWas, releasesWas) is { } left) { Say(left, isProblem: true); }
        }, leftIfFailedThrows: () => OnlyOwnChoicesChanged(signInWas is { } s && _signIn != s, releasesWas is { } r && _checkReleases != r));
    }

    /// <summary>Said in the rare case that a save did not go through and Windows would not put the sign-in choice back either (#118).</summary>
    internal const string OnlySignInChanged = "Only the sign-in choice was saved.";

    /// <summary>Said in the rare case that a save did not go through and Windows would not put the choice to check for new versions back either (#111).</summary>
    internal const string OnlyReleasesChanged = "Only Check for new versions was saved.";

    /// <summary>Said in the rare case that a save did not go through and Windows would put neither of the person's own choices back.</summary>
    internal const string OnlyBothChanged = "Only the sign-in and new-version choices were saved.";

    /// <summary>What to say when the person's own choices named stayed as saved, or null for neither.</summary>
    internal static string? OnlyOwnChoicesChanged(bool signIn, bool releases) => (signIn, releases) switch
    {
        (true, true) => OnlyBothChanged,
        (true, false) => OnlySignInChanged,
        (false, true) => OnlyReleasesChanged,
        _ => null,
    };

    /// <summary>Puts each of the person's own choices that this save wrote back as it was; what to say about any that Windows would not put back, or null.</summary>
    private string? PutOwnChoicesBack(bool? signInWas, bool? releasesWas)
    {
        bool signInLeft = signInWas is { } s && !PutSignInBack(s);
        bool releasesLeft = releasesWas is { } r && !PutReleasesBack(r);
        return OnlyOwnChoicesChanged(signInLeft, releasesLeft);
    }

    /// <summary>
    /// Writes the sign-in entry back as it was before a save that did not go through; the switch keeps the person's choice, unsaved, as every other edit
    /// does. False when Windows refused, and then the entry stays as saved.
    /// </summary>
    private bool PutSignInBack(bool was)
    {
        if (!TryWrite(WriteSignIn, was)) { return false; }
        _signIn = was;
        return true;
    }

    /// <summary>Writes the choice to check for new versions back as it was before a save that did not go through, as <see cref="PutSignInBack"/> does.</summary>
    private bool PutReleasesBack(bool was)
    {
        if (!TryWrite(WriteReleaseChoice, was)) { return false; }
        _checkReleases = was;
        return true;
    }

    private async Task RemoveAsync()
    {
        if (_busy || await StopIfReplacedAsync()) { return; }
        if (!Confirm(ConfirmWords.RemoveSharing)) { return; }
        await RunBusyAsync(async () =>
        {
            ElevatedOutcome outcome = await AskHelper(RunRemove);
            if (outcome.Result.Done)
            {
                Removed = true;
                CloseAfterProgress();
            }
            else { SayNotDone(outcome); }
        });
    }

    /// <summary>
    /// Removes the proxy as Remove does and then the app: nothing is done without the person's yes, the app is only touched once the proxy is gone,
    /// and when the removal of the app cannot be started they are told what is left and how to finish it.
    /// </summary>
    private async Task RemoveAllAsync()
    {
        if (_busy || UninstallPlan is not { } plan || await StopIfReplacedAsync()) { return; }
        if (!Confirm(ConfirmWords.RemoveApp(plan.Kind))) { return; }
        await RunBusyAsync(async () =>
        {
            ElevatedOutcome outcome = await AskHelper(RunRemove);
            if (!outcome.Result.Done)
            {
                SayNotDone(outcome);   // the progress window has said why, and is gone once it is closed; the app stays
                return;
            }
            Removed = true;
            UninstallStart result;
            try { result = StartUninstall(plan); }
            catch (Exception) { result = UninstallStart.Failed; }   // sharing is gone by now: the person is still told what is left
            switch (result)
            {
                case UninstallStart.OpenedInstalledApps: _ = Tell(AppUninstall.PressUninstall); break;
                case UninstallStart.Failed:
                    // the fix opens Windows' list of installed apps, through the same start as a plan that has no setup program to run
                    // the list that could not be opened is not offered again
                    UninstallNotice said = plan.Kind == UninstallKind.InstalledAppsPage ? AppUninstall.CouldNotStart with { Fix = null } : AppUninstall.CouldNotStart;
                    try
                    {
                        if (Tell(said)) { _ = StartUninstall(new AppUninstallPlan(UninstallKind.InstalledAppsPage, null)); }
                    }
                    catch (Exception) { }   // the list did not open: the window still closes, as sharing is gone
                    break;
                case UninstallStart.Started: break;   // the program ends with it
            }
            CloseAfterProgress();
        });
    }

    /// <summary>Looks at the country lists and shows what it found: whether Puddle Jumper counts which countries people connect from, why not, and a button when one helps.</summary>
    internal async Task LoadCountriesAsync()
    {
        GeoIpReport? report;
        SayCountryState(CheckingCountries);
        AutomationProperties.SetHelpText(ACountryInfo, CountryInfoHelp);
        ACountryReason.Visibility = Visibility.Collapsed;
        ACountryText.Visibility = Visibility.Collapsed;
        ACountryButton.Visibility = Visibility.Collapsed;
        ACountryHelp.Visibility = Visibility.Collapsed;
        try
        {
            report = await ReadCountries(_settings, _closed);
        }
        catch (OperationCanceledException)
        {
            return;   // the window was closed while it looked
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            report = null;   // never an unhandled exception from a window opening: it says it could not look
        }
        if (_closed.IsCancellationRequested) { return; }
        ShowCountries(report);
    }

    private void ShowCountries(GeoIpReport? report)
    {
        _report = report;
        if (report is null)
        {
            SayCountryState(CountriesNotChecked);
            ACountryText.Text = CountriesNotCheckedNote;   // what the list is for: what to do is on show already, under the row (CountryReason)
            ACountryButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            SayCountryState(report.Headline);
            ACountryText.Text = report.Sentence;
            ACountryButton.Content = report.ButtonText;
            ACountryButton.Visibility = report.Fixable && !_standard ? Visibility.Visible : Visibility.Collapsed;
        }
        ACountryHelp.Visibility = report is { Fixable: true } && !_standard ? Visibility.Visible : Visibility.Collapsed;   // the note says what its button does, while there is one
        ACountryText.Visibility = Visibility.Visible;
        string reason = CountryReason(report);
        ACountryReason.Visibility = reason.Length == 0 ? Visibility.Collapsed : Visibility.Visible;   // why counts are off or may be old, while that is so: not only behind the "i"
        if (reason.Length == 0 || !_countriesShown) { ACountryReason.Text = reason; }   // the first reading is read with the window, not announced over it
        else { LiveRegion.Say(ACountryReason, reason); }   // shown before it is said, and said to a screen reader as it appears after a later look
        // the one control in the row that the keyboard reaches says why too, so tabbing to it is enough to hear it
        AutomationProperties.SetHelpText(ACountryInfo, reason.Length == 0 ? CountryInfoHelp : CountryInfoHelp + " " + reason);
        ACountryNote.Text = CountsNotShown;
        ACountryNote.Visibility = report is { CountsOn: true } ? Visibility.Visible : Visibility.Collapsed;   // nothing to say about counts that are off
        ACountryButton.IsEnabled = !_busy;
        _countriesShown = true;
    }

    /// <summary>
    /// A few words on show, under the row, for why counts are off or may be old (the whole sentence, and the date, are behind the "i"); nothing while counts are on and
    /// current, and nothing while counts are off only because the list is not there and a button adds it (the button says so).
    /// </summary>
    internal static string CountryReason(GeoIpReport? report) => report switch
    {
        null => "Close and reopen Settings to try again.",
        { State: GeoIpState.NotThere, Fixable: false } => "There is no list of countries on this PC.",   // the cause: the row above already says it is not counting
        { State: GeoIpState.Unreadable } => "The list of countries could not be read.",
        { State: GeoIpState.Old } => "The list of countries may be out of date.",
        _ => string.Empty,
    };

    /// <summary>
    /// What the row of country counts says: one plain line, a fact and not a setting, since nothing in Settings switches counting on or off (issue #50). The same words
    /// are shown and told to a screen reader, and told again whenever they change after the window has opened (the first look is read with the window, not announced:
    /// issue sgc-labs/Chappaai#245).
    /// </summary>
    internal string CountryHeadline => AutomationProperties.GetName(ACountryState);

    /// <summary>The row while it looks at the lists.</summary>
    internal const string CheckingCountries = "Checking the list of countries…";

    /// <summary>The row when it could not look at them (the reason under it says what to do).</summary>
    internal const string CountriesNotChecked = "Could not check the list of countries.";

    /// <summary>The note behind the "i" when it could not look: what the list is for, not what to do (the line under the row says that, so the note does not repeat it).</summary>
    internal const string CountriesNotCheckedNote = "With a list of countries, Puddle Jumper can tell which countries the people it helps are in. It works the same without one.";

    private void SayCountryState(string line)
    {
        AutomationProperties.SetName(ACountryState, line);
        if (_countriesShown) { LiveRegion.Say(ACountryState, line); }
        else { ACountryState.Text = line; }
    }

    /// <summary>What the "i" of the country counts does, before anything is said about why counts are off or old (the reason is added to it while there is one). Not "this setting": it is not one (issue #50).</summary>
    internal const string CountryInfoHelp = "Shows or hides a note about country counts.";

    /// <summary>Said while counts are on: where they are shown. The main window says which countries people connected from, once there is someone to say it of (and says nothing before).</summary>
    internal const string CountsNotShown = "The main window shows which countries people connected from, once there are some.";

    /// <summary>What the speed limit holds back: the policy names the proxy's own program. That it was not measured is said on show while the limit is on (issue #38).</summary>
    internal const string SpeedNoteText = "Only Puddle Jumper is limited, not the rest of your internet.";

    /// <summary>
    /// What the logs are, what is lost with them off and what is not (issue sgc-labs/Chappaai#202). Said only as true as the code: the proxy's log and its record of crashes
    /// stop being written (the proxy's settings file says so), the helper writes no support log for the runs that follow, and the proxy's totals, which the
    /// monthly limit counts from, are kept either way.
    /// </summary>
    internal const string LogsNoteText = StandardLogsNoteText + " Delete logs works once this is off.";

    /// <summary>The same note for a standard account, which has no Delete logs (#206).</summary>
    internal const string StandardLogsNoteText = "Logs are short notes for working out what went wrong: Puddle Jumper's log, its record of crashes and a note of each change made with your permission. With this off, none are written: Puddle Jumper still helps people, its totals still add up and your limits still work, but the record for troubleshooting in About gets nothing new.";

    private async Task UpdateCountriesAsync()
    {
        if (_busy || _report is not { Fixable: true } report || await StopIfReplacedAsync()) { return; }
        if (!Confirm(ConfirmWords.UpdateCountries(report.ButtonText))) { return; }
        await RunBusyAsync(async () =>
        {
            ElevatedOutcome outcome = await AskHelper(RunCountries);
            if (!outcome.Result.Done)
            {
                SayNotDone(outcome);
                return;
            }
            // a finished run leaves the settings file naming both lists (the helper writes them when they were not named)
            _settings = _settings with { GeoIP = true, GeoIPv6 = true };
            await LoadCountriesAsync();
        });
    }

    /// <summary>What can truthfully be said if something throws now; null once the helper has answered, as what it did has its own words then.</summary>
    private ElevatedResult? _ifThrown;

    private async Task<ElevatedOutcome> AskHelper(Func<Task<ElevatedOutcome>> ask)
    {
        _ifThrown = new ElevatedResult(false, ElevatedFlow.DidNotFinish, Undone: false);
        ElevatedOutcome outcome = await ask();
        _ifThrown = null;
        return outcome;
    }

    /// <summary>Closes Settings once the progress window that says how the run ended is closed (Settings is held until then), or at once when there is none.</summary>
    private void CloseAfterProgress() => RefusalFixes.AfterProgress(this, () => { if (!_closed.IsCancellationRequested) { Close(); } });

    /// <param name="work">What the button does.</param>
    /// <param name="failed">What puts things back when <paramref name="work"/> throws.</param>
    /// <param name="leftIfFailedThrows">What to say, or null, when <paramref name="failed"/> throws too: which of the person's own choices are still as saved.</param>
    private async Task RunBusyAsync(Func<Task> work, Action? failed = null, Func<string?>? leftIfFailedThrows = null)
    {
        _busy = true;
        _ifThrown = new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true);
        IInputElement? had = FocusManager.GetFocusedElement(this);   // a disabled button loses the keyboard; it is given back after
        ASave.IsEnabled = ARemove.IsEnabled = ARemoveAll.IsEnabled = ACountryButton.IsEnabled = ADeleteLogs.IsEnabled = AUpdateNow.IsEnabled = false;
        ClearStatus();   // what was said about the last try is not about this one
        try { await work(); }
        catch (OperationCanceledException)
        {
            // the window was closed while it worked
        }
        catch (Exception)
        {
            // never an unhandled exception from a button (sgc-labs/Chappaai#259); nothing about the failure itself is said or kept
            if (!_closed.IsCancellationRequested && _ifThrown is { } result)
            {
                SayNotDone(new ElevatedOutcome(result, Declined: false));
                try { failed?.Invoke(); }
                catch (Exception)
                {
                    // what there is to put back is the person's own choices: say only those still as saved (the window keeps what was saved last)
                    if (leftIfFailedThrows?.Invoke() is { } left) { Say(left, isProblem: true); }
                }
            }
        }
        finally
        {
            _busy = false;
            if (!_closed.IsCancellationRequested)
            {
                ASave.IsEnabled = ARemove.IsEnabled = ARemoveAll.IsEnabled = ACountryButton.IsEnabled = AUpdateNow.IsEnabled = true;
                Sync();   // the button that deletes logs is on only while logs are off
                // the button that was pressed, or Save when it is gone (the update was done): the keyboard stays in the window
                RefusalFixes.FocusAfterProgress(this, () => had is UIElement { IsVisible: true, IsEnabled: true } element ? element : ASave);
            }
        }
    }
}
