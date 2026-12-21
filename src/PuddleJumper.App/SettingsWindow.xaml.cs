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
using Sgc.Shell.Design;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper's settings: switches and number boxes in cards, each with its explanation behind a small "i".
/// Saving and removing run the elevated helper (Windows asks for permission first) with the progress window up.
/// Anything that needs the person's attention is said in a strip above the footer, outside the scrolling part, and announced to a screen reader.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly SnowflakeSettingsForm _form;
    private readonly CancellationToken _closed;
    private bool _busy;
    private readonly bool _speedKnown;

    /// <summary>True while a run of the helper is under way (its progress window may stay up after); for tests.</summary>
    internal bool IsBusy => _busy;

    /// <summary>True on Windows Home, which never applies a speed limit.</summary>
    private readonly bool _home;

    /// <summary>Whether Puddle Jumper starts at sign-in, as read on opening or last saved; null when this copy does not offer it.</summary>
    private bool? _signIn;

    /// <summary>Whether the app checks for new versions, as read on opening or last saved.</summary>
    private bool _checkReleases;

    /// <summary>
    /// True while the person closes the window (Close, Esc, the title bar's X or Alt+F4). Only then is anything asked:
    /// closing after a save, a removal or app exit must not stop on a question.
    /// </summary>
    private bool _personCloses;
    private SnowflakeSettings _settings;
    private GeoIpReport? _report;

    /// <summary>
    /// Whether the first look at the country lists has been shown. The first result is filled in silently so a screen reader
    /// reads it with the window; later results are changes and are announced.
    /// </summary>
    private bool _countriesShown;
    private readonly int _originalDay;
    private AppUninstallPlan? _uninstallPlan;
    private SharingProgramState _sharing = SharingProgramState.Unknown;

    /// <summary>Creates the window on the settings now in use.</summary>
    /// <param name="speedMbit">The speed limit Windows holds now, in megabits a second (0 for none), or null when it could not be read.</param>
    /// <param name="homeEdition">True on Windows Home, which never applies a speed limit: the switch is off and greyed out, and says why.</param>
    /// <param name="signIn">Whether Puddle Jumper starts at sign-in; null when this copy does not offer it.</param>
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
        // Facts needed to use a control are in its help text too, so a screen reader that tabs to it hears them.
        AutomationProperties.SetHelpText(ASpeed, "A whole number of megabits a second, from 1 to " + SnowflakeProxy.MaxMbit.ToString(CultureInfo.CurrentCulture) + ". " + SpeedGuideText);
        AutomationProperties.SetHelpText(ALimitSpeed, _home ? SpeedHomeText : "When on, you can set the fastest it may send. " + SpeedGuideText + (_speedKnown ? string.Empty : " " + SpeedUnknownText));
        ASpeedUnknown.Text = _home ? SpeedHomeText : SpeedUnknownText;
        // Tab skips a greyed-out switch, so its "i" says why too.
        if (!SpeedUsable) { AutomationProperties.SetHelpText(ASpeedInfo, AutomationProperties.GetHelpText(ASpeedInfo) + " " + ASpeedUnknown.Text); }
        // The battery choice shows only on a PC with a battery; hiding it leaves the saved value alone.
        BatteryShown = BatteryPresence.Reported();
        CancellationTokenSource cancel = new();
        _closed = cancel.Token;
        ALimitPeople.IsChecked = _form.LimitPeople;
        APeople.Text = _form.People.ToString("N0", CultureInfo.CurrentCulture);   // grouped like the figures beside it: 1,000
        ALimitMonth.IsChecked = _form.LimitMonth;
        AGB.Text = _form.MonthGB.ToString("N0", CultureInfo.CurrentCulture);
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
        // Screen readers and voice control change a switch without a click, so the boxes follow Checked and Unchecked.
        foreach (CheckBox choice in new[] { ALimitPeople, ALimitMonth, ASpread, ALimitSpeed, AKeepLogs })
        {
            choice.Checked += (_, _) => Sync();
            choice.Unchecked += (_, _) => Sync();
        }
        // Any edit makes the "permission not given" sentence out of date: it was about the form as it was then.
        foreach (CheckBox choice in new[] { ALimitPeople, ALimitMonth, ASpread, ALimitSpeed, APause, AMetered, AKeepLogs, ASignIn, ACheckReleases })
        {
            choice.Checked += (_, _) => PermissionSentenceIsOld();
            choice.Unchecked += (_, _) => PermissionSentenceIsOld();
        }
        foreach (TextBox box in new[] { APeople, AGB, ADay, ASpeed })
        {
            box.TextChanged += (_, _) => PermissionSentenceIsOld();
            box.TextChanged += (_, _) => { _ = ShowFieldError(); };   // a number that cannot be used is said under its box as it is typed, and Save stays off until it is mended
        }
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
        ACountryButton.Click += async (_, _) => await (_report is null ? LoadCountriesAsync() : UpdateCountriesAsync());   // after a failed look the button looks again
        // Said as the window opens, not only when something is pressed. Each look is away from the window's thread and they do not wait for one another.
        bool countriesShown = ShowCountriesCard;   // as it is when the window is made
        if (!countriesShown) { ACountriesTitle.Visibility = ACountriesCard.Visibility = Visibility.Collapsed; }   // hidden for now (#249): the card, its button and its confirm stay in the code, and nothing here looks at the lists
        Loaded += async (_, _) => await Task.WhenAll(CheckProgramAsync(), countriesShown ? LoadCountriesAsync() : Task.CompletedTask, CheckSharingAsync());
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
        RunSave = changes => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeSettingsChange.OperationName, ForThePerson(changes, UserSid()), _closed, RefusalFixes.SaveHeadlinesFor(changes));
        RunRemove = () => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeRemove.OperationName, RemoveArguments(SnowflakeRemoveMode.PersonRemovingTheirOwn, UserSid()), _closed);
        RunCountries = () => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeGeoIpUpdate.OperationName, ForThePerson(new Dictionary<string, JsonElement>(), UserSid()), _closed);
        RunHelper = (operation, args) => RefusalFixes.RunWithProgress(this, HelperPath, operation, args, _closed, operation == SnowflakeUpdate.OperationName ? RefusalFixes.SharingHeadlinesFor(_sharing) : null);
    }

    /// <summary>Said under the title to a standard account.</summary>
    internal const string StandardText = "Only an administrator can change or remove sharing.";

    /// <summary>Save's help for a standard account, whose save never asks Windows for anything.</summary>
    internal const string StandardSaveHelp = "Saves your changes.";

    /// <summary>True once the window was made the one a standard account gets.</summary>
    private bool _standard;

    /// <summary>
    /// Sets up the window for a standard account, before it is shown: sharing choices are read-only and nothing the helper would refuse is offered.
    /// The person's own choices (sign-in, checking for new versions) can still be changed and saved.
    /// </summary>
    internal void ForStandardAccount()
    {
        _standard = true;
        ShowNote();
        ADeleteLogsRow.Visibility = ACountryButton.Visibility = ACountryHelp.Visibility = Visibility.Collapsed;
        ARemoveTitle.Visibility = ARemovals.Visibility = Visibility.Collapsed;
        AutomationProperties.SetHelpText(ASave, StandardSaveHelp);
        ALogsNote.Text = StandardLogsNoteText;
        Sync();
        ShowMetered();
        FocusManager.SetFocusedElement(this, _signIn is null ? ACheckReleases : ASignIn);   // the first thing that can be changed
    }

    /// <summary>Said under the title when part of sharing was left behind on this PC.</summary>
    internal const string LeftBehindText = "Sharing is still in Windows, but its program is gone. Remove it, then start sharing again.";

    /// <summary>True once the window was made the one shown when part of sharing was left behind.</summary>
    private bool _leftBehind;

    /// <summary>Said under the title to a standard account when part of sharing was left behind on this PC.</summary>
    internal const string LeftBehindStandardText = "Sharing is still in Windows, but its program is gone. Only an administrator can remove it.";

    /// <summary>The note under the title, for a standard account, part of sharing left behind, or both, whichever was set first.</summary>
    private void ShowNote()
    {
        AStandardNote.Text = _standard
            ? (_leftBehind ? LeftBehindStandardText : StandardText) + Environment.NewLine + SnowflakeSummary.AskAnAdministrator
            : LeftBehindText;
        AStandardNote.Visibility = Visibility.Visible;
    }

    /// <summary>Whether the choices about sharing are shown as they are and cannot be changed: for a standard account, and when part of sharing was left behind.</summary>
    private bool SharingLocked => _standard || _leftBehind;

    /// <summary>True once this copy was found replaced: nothing in the window can be saved or run, so only Close and Open the new version stay on.</summary>
    private bool _replaced;

    /// <summary>
    /// Sets the window up, before it is shown, for a service whose folder and settings are gone: the limits, logs and countries are hidden, Remove stays,
    /// and the per-user choices save as usual.
    /// </summary>
    internal void ForLeftBehind()
    {
        _leftBehind = true;
        ShowNote();
        ALimitsTitle.Visibility = ALimitsCard.Visibility = Visibility.Collapsed;
        AKeepLogsRow.Visibility = ADeleteLogsRow.Visibility = ALogsDivider.Visibility = Visibility.Collapsed;
        ACountriesTitle.Visibility = ACountriesCard.Visibility = Visibility.Collapsed;
        AutomationProperties.SetHelpText(ASave, StandardSaveHelp);
        Sync();
        ShowMetered();
        FocusManager.SetFocusedElement(this, _signIn is null ? ACheckReleases : ASignIn);   // the first thing that can be changed, not a Remove button a stray Enter would press
    }

    /// <summary>True once the proxy was removed from this PC through this window.</summary>
    public bool Removed { get; private set; }

    /// <summary>
    /// Whether sharing is helping people when a removal is asked, so the question says anyone moves only then (<see cref="ConfirmWords.RemoveSharingFor"/>).
    /// The main window answers from its latest reading; on its own the window says it.
    /// </summary>
    internal Func<bool> HelpingNow { get; set; } = () => true;

    /// <summary>
    /// Settings does not close while its own question is open: the question is owned by Settings and, left without it, would never be answered,
    /// so the main window would wait for good.
    /// </summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnClosing(e);
        bool person = _personCloses;
        _personCloses = false;   // asked once for each time they close it
        if (ModalOwner.IsHeld(this)) { e.Cancel = true; return; }
        // Closed by the person with unsaved changes: ask first. "Go back" keeps the window and its changes.
        if (person && HasUnsavedChanges && !Confirm(ConfirmWords.CloseUnsaved)) { e.Cancel = true; }
    }

    /// <summary>
    /// Whether Save would do something, judged by what Save would send rather than what is typed: a limit switched on and off again,
    /// or <c>010</c> for <c>10</c>, asks nothing. An invalid number still asks. Reads the form without a message or moving focus.
    /// </summary>
    internal bool HasUnsavedChanges => (!SharingLocked && (!ReadFormQuietly() || _form.Changes() is not null)) || SignInChanged || ReleasesChanged;

    /// <summary>Whether the sign-in switch differs from what Windows holds.</summary>
    private bool SignInChanged => _signIn is { } was && (ASignIn.IsChecked == true) != was;

    /// <summary>Whether "Check for new versions" differs from the saved choice.</summary>
    private bool ReleasesChanged => (ACheckReleases.IsChecked == true) != _checkReleases;

    /// <summary>Writes the person's Run entry for starting at sign-in; a test swaps it.</summary>
    internal Action<bool> WriteSignIn { get; init; } = SignInStart.Write;

    /// <summary>Writes the choice to check for new versions; a test swaps it.</summary>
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
    /// Whether "Pause on battery" is shown: only when Windows reports a battery or cannot say.
    /// Hiding it changes nothing saved; Save sends it only when the person changed it.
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
    /// What the button that also removes the app will do, or null when this is not the installed copy.
    /// Setting it shows or hides the button; a test sets it so nothing asks Windows.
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

    /// <summary>Default <see cref="StartUninstall"/> for every window a test builds; null in the app.</summary>
    internal static Func<AppUninstallPlan, UninstallStart>? TestStartUninstall { get; set; }

    /// <summary>
    /// Whether Settings shows its Countries card. False in the app: the card is hidden until it comes back (#249). The code and its tests stay;
    /// the tests that look at the card set it, and a test of the hidden window leaves it false.
    /// </summary>
    internal static bool ShowCountriesCard { get; set; }

    /// <summary>Default <see cref="ReadCountries"/> for every window a test builds; null in the app.</summary>
    internal static Func<SnowflakeSettings, CancellationToken, Task<GeoIpReport?>>? TestReadCountries { get; set; }

    /// <summary>Tells the person something in an app window, with Close and the notice's fix when it has one; true when the fix was pressed. A test swaps it.</summary>
    internal Func<UninstallNotice, bool> Tell { get; set; }

    /// <summary>Adds or updates the proxy's list of countries through the helper; a test swaps it for one that touches nothing.</summary>
    internal Func<Task<ElevatedOutcome>> RunCountries { get; set; }

    /// <summary>
    /// Runs one named helper operation behind the progress window. The sharing update goes through it so a test sees exactly
    /// what is asked of the helper; a test swaps it for one that touches nothing.
    /// </summary>
    internal Func<string, IReadOnlyDictionary<string, JsonElement>, Task<ElevatedOutcome>> RunHelper { get; set; }

    /// <summary>Whether the sharing program in use is the one that comes with this app, read away from the window's thread (it hashes one file); a test swaps it.</summary>
    internal Func<CancellationToken, Task<SharingProgramState>> ReadSharingProgram { get; set; } = SharingProgramReader.ReadAsync;

    /// <summary>The account the app runs as, which is the one the helper is told it acts for; a test swaps it.</summary>
    internal Func<string> UserSid { get; set; } = RealPc.UserSid;

    /// <summary>What the helper is asked to do to update the sharing program: the account it is for, and nothing else.</summary>
    /// <param name="userSid">The account the app runs as.</param>
    internal static Dictionary<string, JsonElement> SharingUpdateArguments(string userSid) => ForThePerson(new Dictionary<string, JsonElement>(), userSid);

    /// <summary>
    /// What the helper is asked to do to remove sharing: which removal, and the account that asks, and nothing else. The person's own removal takes only that
    /// account's sharing; the one for every account is the main window's Remove sharing alone. The installer's cannot be asked for here.
    /// </summary>
    /// <param name="mode">Which removal.</param>
    /// <param name="userSid">The account the app runs as.</param>
    internal static Dictionary<string, JsonElement> RemoveArguments(SnowflakeRemoveMode mode, string userSid) =>
        mode is SnowflakeRemoveMode.PersonRemovingTheirOwn or SnowflakeRemoveMode.AdministratorRemovingForEveryone
            ? ForThePerson(new Dictionary<string, JsonElement> { [SnowflakeRemove.ModeKey] = JsonSerializer.SerializeToElement(mode.ToString()) }, userSid)
            : throw new ArgumentOutOfRangeException(nameof(mode));

    /// <summary>
    /// <paramref name="args"/> and the account the helper acts for, which it checks is the one that set sharing up
    /// (a change of settings, the country lists, an update and a removal each refuse sharing that is not the person's).
    /// </summary>
    /// <param name="args">What the operation is asked to do; left as it is.</param>
    /// <param name="userSid">The account the app runs as.</param>
    internal static Dictionary<string, JsonElement> ForThePerson(IReadOnlyDictionary<string, JsonElement> args, string userSid) =>
        new(args) { ["userSid"] = JsonSerializer.SerializeToElement(userSid) };

    /// <summary>
    /// Checks the proxy's country list and whether a newer one is available, off the window's thread (it reads about 26 MB).
    /// Null when it could not check; a test swaps it.
    /// </summary>
    internal Func<SnowflakeSettings, CancellationToken, Task<GeoIpReport?>> ReadCountries { get; set; } =
        (settings, cancel) =>
        {
            if (TestReadCountries is { } fake) { return fake(settings, cancel); }
            RealPc.Counts.Reached(RealPcSeam.CountryLists);
            return Task.Run(() => GeoIpCheck.ForThisPcAsync(settings, AppContext.BaseDirectory, cancel), cancel);
        };

    /// <summary>Asks a yes-or-no question in an app window, with focus on the button that changes nothing; a test swaps it.</summary>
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
        ADeleteLogs.IsEnabled = !_busy && !_replaced && AKeepLogs.IsChecked != true;   // deleting is for logs that are off: while they are kept Puddle Jumper is writing them
        ADeleteLogsNote.Visibility = AKeepLogs.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ASpeedUnknown.Visibility = SpeedUsable ?Visibility.Collapsed : Visibility.Visible;   // a switch that is greyed out says why, on Windows Home and when the limit could not be read
        ASpeedGuide.Visibility = SpeedUsable && ALimitSpeed.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;   // a limit that is on is a guide: said where it is set, not only behind the "i"
        if (SharingLocked || _replaced)
        {
            ALimitPeople.IsEnabled = APeople.IsEnabled = ALimitMonth.IsEnabled = AGB.IsEnabled = ADay.IsEnabled = ASpread.IsEnabled = false;
            ALimitSpeed.IsEnabled = ASpeed.IsEnabled = APause.IsEnabled = AKeepLogs.IsEnabled = false;
            ADeleteLogsNote.Visibility = Visibility.Collapsed;   // there is no button for it to explain
        }
        if (_replaced)
        {
            ASignIn.IsEnabled = ACheckReleases.IsEnabled = AMetered.IsEnabled = false;
            ASave.IsEnabled = ARemove.IsEnabled = ARemoveAll.IsEnabled = ACountryButton.IsEnabled = AUpdateNow.IsEnabled = false;
        }
        ADayLabel.SetResourceReference(TextBlock.ForegroundProperty, ADay.IsEnabled ? "Brand.Text" : "Brand.TextDisabled");   // the box's own words are greyed with it, as a switch's are
        APeopleUnit.SetResourceReference(TextBlock.ForegroundProperty, APeople.IsEnabled ? "Brand.TextSecondary" : "Brand.TextDisabled");   // and so is each box's unit
        AGBUnit.SetResourceReference(TextBlock.ForegroundProperty, AGB.IsEnabled ? "Brand.TextSecondary" : "Brand.TextDisabled");
        ASpeedUnit.SetResourceReference(TextBlock.ForegroundProperty, ASpeed.IsEnabled ? "Brand.TextSecondary" : "Brand.TextDisabled");
        _ = ShowFieldError();   // a switch turned off takes its box's problem with it; one turned on may bring one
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
    /// While spreading is ticked and the monthly limit is on, says the daily share and that sharing stops at it until midnight.
    /// While the amount is not yet a valid number, the sentence leaves the figure out.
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

    /// <summary>Note behind the "i" of "Check for new versions": what is asked of GitHub and how often, what GitHub sees, and that nothing is downloaded.</summary>
    internal const string ReleasesNoteText = "A while after it starts, then about once a day while it runs, Puddle Jumper asks GitHub for its list of releases. GitHub sees your internet address, as any website does. Nothing is downloaded or installed.";

    /// <summary>Said under Delete logs while it is greyed out because the logs are being kept.</summary>
    internal const string DeleteLogsNoteText = "Turn Keep logs off to delete them.";

    /// <summary>Said under the speed limit while it is on: it was not measured whether it holds everything that is sent (the whole note is behind the "i").</summary>
    internal const string SpeedGuideText = "Treat this limit as a guide.";

    /// <summary>What an "i" button does, for a screen reader, as the XAML says it of the others.</summary>
    private const string NoteGlyphHelp = "Shows or hides a note about this setting.";

    /// <summary>What the metered switch does, for a screen reader and behind its "i": Windows' own word, with the case most people meet.</summary>
    internal const string MeteredHelp = "When on, it pauses on a connection Windows calls metered, such as a phone's hotspot.";

    /// <summary>Said under the metered switch when Windows gave the proxy no answer, as on Windows 10 before version 2004.</summary>
    internal const string MeteredUnknownText = "Windows cannot say if this connection has limited data, so this does not pause sharing.";

    /// <summary>Said under the greyed-out metered switch when the sharing program is not known to support it and no button here would fix that.</summary>
    internal const string MeteredUnavailableText = "Not available right now.";

    /// <summary>Said under the metered switch, greyed out, while the button above the footer would put the right sharing program in place: "Update Snowflake first."</summary>
    internal static string MeteredFirstText(SharingProgramState state) => MainWindow.SharingButton(state) + " first.";

    private ConnectionCost _cost = ConnectionCost.NotReported;

    /// <summary>
    /// Records what the proxy last heard from Windows about the connection. A note shows only when Windows could not tell;
    /// the proxy asks only while the saved choice is on.
    /// </summary>
    internal void ShowCost(ConnectionCost cost)
    {
        _cost = cost;
        ShowMetered();
    }

    /// <summary>
    /// The metered switch works only with the sharing program that comes with this version: an earlier one refuses a settings file with that line.
    /// Once the program has been checked, a greyed-out switch says why.
    /// </summary>
    private void ShowMetered()
    {
        bool usable = _sharing == SharingProgramState.UpToDate;
        AMetered.IsEnabled = usable && !SharingLocked && !_replaced;   // one of the sharing choices only an administrator can change
        string note = SharingLocked ? string.Empty   // the line about sharing already says who changes it, and no note names a button this account does not have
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
    /// Shown under the speed limit, which is off and greyed out, on Windows Home: Home keeps the Windows rule the limit uses but never applies it.
    /// Shown whenever the window is open, not behind the "i", and read to a screen reader with the switch.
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
        // On Windows Home the form keeps whatever limit Windows holds, so Save never sends one and the switch never counts as changed.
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
        if (ShowFieldError(announce: true) is { } box)
        {
            _ = box.Focus();   // the keyboard goes to the number to fix, with what is in it selected to type over
            box.SelectAll();
        }
        else { Say(problem, isProblem: false); }   // no box is the cause: said in the strip above the footer, a hint in the note style (a ring, the text colour), not a fault with a diamond
        return false;
    }

    /// <summary>The number box whose problem is said under it now, or null; Save is off while there is one.</summary>
    private bool _invalid;

    /// <summary>
    /// Says what is wrong with a number directly under its box, marks the box with the error edge, and keeps Save off until it is mended: the form's first problem, at the box that causes it.
    /// With no problem, or none that a box causes (then Save still asks and says it in the strip), every box is clean. Announced when the sentence changes, or at each call with <paramref name="announce"/>.
    /// </summary>
    /// <returns>The box the problem is about, or null.</returns>
    private TextBox? ShowFieldError(bool announce = false)
    {
        string? problem = null;
        TextBox? bad = null;
        if (!SharingLocked && !_replaced && !ReadFormQuietly())
        {
            problem = _form.Problem;
            bad = problem is null ? null : OffendingBox(problem);
        }
        foreach ((TextBox box, FrameworkElement row, TextBlock text) in new (TextBox, FrameworkElement, TextBlock)[]
        {
            (APeople, APeopleError, APeopleErrorText), (AGB, AGBError, AGBErrorText), (ADay, ADayError, ADayErrorText), (ASpeed, ASpeedError, ASpeedErrorText),
        })
        {
            bool here = ReferenceEquals(box, bad);
            InputError.SetHasError(box, here);
            bool opening = here && row.Visibility != Visibility.Visible;
            row.Visibility = here ? Visibility.Visible : Visibility.Collapsed;   // shown before it is said: a hidden line is not in what a screen reader sees
            if (opening && box.IsKeyboardFocusWithin)
            {
                row.UpdateLayout();
                row.BringIntoView();   // a person typing at the bottom of the choices sees what is wrong with the number they are typing
            }
            if (here) { LiveRegion.Say(text, problem!, always: announce); }
        }
        _invalid = bad is not null;
        ASave.IsEnabled = !_busy && !_replaced && !_invalid;
        return bad;
    }

    /// <summary>
    /// Says a sentence in the strip above the footer and announces it, even when repeated. The strip scrolls to its top so the
    /// sentence stays in sight at large text sizes. A problem gets a diamond and the danger colour, a note a ring: never colour alone.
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
    /// If focus is on a strip button that scrolling to the top pushed out of sight, moves focus to the message so it is never hidden.
    /// Tab then reaches the buttons, which scroll into view.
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

    /// <summary>Said when Windows' permission prompt is declined or could not be shown: nothing was changed.</summary>
    internal const string PermissionNotGiven = "Windows did not get your permission, so nothing was changed.";

    /// <summary>
    /// How long the "permission not given" sentence stays up whatever is edited, so a screen reader has time to fetch it.
    /// Edits after that clear it.
    /// </summary>
    internal static readonly TimeSpan PermissionSentenceHold = TimeSpan.FromSeconds(3);

    /// <summary>The time the sentence about a permission is held by; a test swaps it to let seconds pass.</summary>
    internal Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.Now;

    private DateTimeOffset _permissionSaid = DateTimeOffset.MinValue;

    /// <summary>
    /// On an edit, clears the "permission not given" sentence once it has been up for <see cref="PermissionSentenceHold"/>.
    /// An edit inside the hold clears it when the hold ends. Other sentences stay.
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
    /// Says in the strip why a helper run did not finish: permission was not given, or the progress window's failure line,
    /// which is gone once that window closes.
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

    /// <summary>Says whether an upgrade replaced this copy while it was open; a test swaps it.</summary>
    internal IProgramReplaced ProgramCheck { get; set; } = ThisProgram.Check;

    /// <summary>What the button for the new version does: opens the installed copy and ends this one; a test swaps it.</summary>
    internal Action OpenNewVersion { get; set; } = UpdatedWhileOpen.OpenNew;

    /// <summary>Said at the top of the window once this copy was replaced.</summary>
    internal const string UpdatedWhileOpenText = UpdatedWhileOpen.Sentence;

    /// <summary>
    /// Shows or hides the updated-while-open notice. When shown, everything that changes or runs something is turned off,
    /// an earlier message goes, and the keyboard goes to the notice's button, which sits above the scrolling part, in view.
    /// </summary>
    internal void ShowUpdatedWhileOpen(bool replaced)
    {
        AStale.Visibility = replaced ? Visibility.Visible : Visibility.Collapsed;   // shown before it is said, as the problem is
        if (!replaced) { return; }
        _replaced = true;
        Sync();   // greyed out, as for a standard account: what is changed here cannot be saved
        if (!_busy) { ClearStatus(); }   // an earlier message is about a change that can no longer be made; one about a save still under way stays
        AUpdate.Visibility = Visibility.Collapsed;   // see ShowSharingUpdate: the two buttons are never shown together
        DressButtons();
        ShowMetered();   // its note must not name the button just taken away
        LiveRegion.Say(AStaleText, UpdatedWhileOpen.Sentence, always: true);
        UpdateLayout();   // the button is laid out before it is given the keyboard
        _ = AOpenNew.Focus();   // the box a person was typing in is off now too
    }

    /// <summary>Looks, away from the window's thread, at whether this copy was replaced, and says so if it was (as the window opens).</summary>
    internal async Task CheckProgramAsync()
    {
        bool replaced = await HasBeenReplacedAsync();
        if (_closed.IsCancellationRequested) { return; }
        ShowUpdatedWhileOpen(replaced);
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
        ShowUpdatedWhileOpen(replaced);
        return replaced;
    }

    /// <summary>Offers the sharing program's update when the one in use is not the one that ships with this version.</summary>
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
    internal const string SharingUpdateText = "A newer version of Snowflake, the program that does the sharing, is ready. Anyone Puddle Jumper is helping moves to another volunteer's computer after a short pause.";

    /// <summary>How much of the window the messages above the footer may take before they scroll, so the choices keep room: two fifths of the window's maximum height.</summary>
    internal const double StripsShare = 0.4;

    private void LimitStrips() => AStrips.MaxHeight = double.IsInfinity(MaxHeight) ? double.PositiveInfinity : Math.Max(96, MaxHeight * StripsShare);

    /// <summary>Said once an update finished and a second check found the program up to date.</summary>
    internal const string SharingUpdated = "Sharing is up to date.";

    /// <summary>Said while a version of Snowflake the app does not know is in use, so it is not called older.</summary>
    internal const string SharingDifferentText = MainWindow.SharingDifferentLine + " Anyone Puddle Jumper is helping moves to another volunteer's computer after a short pause.";

    /// <summary>Said above the footer while an update of the sharing program was cut short: sharing cannot start until it is finished.</summary>
    internal const string SharingRepairText = "Sharing cannot start: Snowflake's update was cut short. Update Snowflake finishes it.";   // the main window's card says less, to fit whole at its smallest

    /// <summary>Shows the one button for an update that is ready or a repair that is needed, and nothing for any other answer (not set up, up to date, or not sure).</summary>
    private void ShowSharingUpdate(SharingProgramState state)
    {
        _sharing = state;
        // Not while this copy was replaced: "Open the new version" is the one thing to press, and the new copy offers the update itself.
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
            AUpdateNow.Content = MainWindow.AsksFirst(MainWindow.SharingButton(state));
            AutomationProperties.SetName(AUpdateNow, MainWindow.SharingButton(state));
            // The first check is read with the window, not announced over it; later changes are announced.
            if (_sharingLooked) { LiveRegion.Say(AUpdateText, text); }
            else { AUpdateText.Text = text; }
            AutomationProperties.SetHelpText(AUpdateNow, MainWindow.SharingHelp(state));   // the same words as the main window's button, so a repair is not described as an update
        }
        else { AUpdateText.Text = string.Empty; }   // gone: if it comes back, that is a change to announce, even in the very same words
        DressButtons();
        _sharingLooked = true;
        ShowMetered();
    }

    /// <summary>
    /// One main button in the window (<c>DESIGN_SYSTEM.md</c> section 5), as the main window keeps it: once this copy was replaced, Open the new version is the
    /// one thing to press; while an update or repair waits, its button is what the state asks for. Save then gives way to the secondary look, and is the
    /// main button again when neither is there.
    /// </summary>
    private void DressButtons()
    {
        bool replacedLeads = ReplacedLeads, updateLeads = UpdateLeads;
        ActionButton.Dress(ASave, removes: false, givesWay: replacedLeads || updateLeads);
        ActionButton.Lead(AOpenNew, replacedLeads);
        ActionButton.Lead(AUpdateNow, updateLeads);
    }

    /// <summary>True while the notice that this copy was replaced is there: its Open the new version is then the window's main button.</summary>
    internal bool ReplacedLeads => AStale.Visibility == Visibility.Visible;

    /// <summary>True while the update's button is offered (its notice is there and this account can approve it): it is then the window's main button.</summary>
    internal bool UpdateLeads => !ReplacedLeads && AUpdate.Visibility == Visibility.Visible && AUpdateNow.Visibility == Visibility.Visible;

    /// <summary>Whether the first sharing check has been shown; only later results are announced.</summary>
    private bool _sharingLooked;

    private async Task UpdateSharingAsync()
    {
        if (_busy || SharingLocked || !MainWindow.OffersSharingButton(_sharing) || await StopIfReplacedAsync()) { return; }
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
    /// The number box a problem is about: the one that, made valid, changes the form's problem, since the form reports only the first problem it finds.
    /// Null when no box is the cause.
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
        int.TryParse(text.Trim(), NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out value);   // a typed 1,000 and 1000 are the same

    /// <summary>Saves; with <paramref name="deleteKept"/> (the button that deletes the logs) the logs kept so far are deleted with it, after the person says yes.</summary>
    private async Task SaveAsync(bool deleteKept = false)
    {
        if (_busy || (!SharingLocked && !ReadForm())) { return; }   // a standard account's form is left as read: only its own choices are saved
        if ((deleteKept || _form.Changes() is not null) && await StopIfReplacedAsync()) { return; }   // nothing to change, nothing to stop for
        _form.DeleteKept = false;
        if (deleteKept)
        {
            // The question says this saves other changes too; turning logs off does not count, since that is why the button is there.
            bool saveOthers = _form.Changes() is { } pending && pending.Keys.Any(k => k != "keepLogs");
            if (!Confirm(ConfirmWords.DeleteLogs(ConfirmWords.KeepThem, savesOthers: saveOthers))) { return; }
            _form.DeleteKept = true;
        }
        else if (_form.TurnsLogsOff)
        {
            _form.DeleteKept = Confirm(ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, turnsOff: true));   // "no" keeps them, as the person had them: the save, which turns logs off, still goes ahead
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
            string? left = PutOwnChoicesBack(signInWas, releasesWas);   // the window says nothing was changed: so the person's own choices are as they were too
            SayNotDone(outcome);
            if (left is not null) { Say(left, isProblem: true); }   // Windows would not even put them back: say exactly what did change
        }, failed: () =>
        {
            if (PutOwnChoicesBack(signInWas, releasesWas) is { } left) { Say(left, isProblem: true); }
        }, leftIfFailedThrows: () => OnlyOwnChoicesChanged(signInWas is { } s && _signIn != s, releasesWas is { } r && _checkReleases != r));
    }

    /// <summary>Said when a save failed and Windows would not put the sign-in choice back.</summary>
    internal const string OnlySignInChanged = "Only the sign-in choice was saved.";

    /// <summary>Said when a save failed and Windows would not put "Check for new versions" back.</summary>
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
    /// Writes the sign-in entry back as it was before a save that failed; the switch keeps the unsaved choice, as other edits do.
    /// False when Windows refused, and then the entry stays as saved.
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
        if (!Confirm(ConfirmWords.RemoveSharingFor(HelpingNow()))) { return; }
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
    /// Removes the proxy as Remove does, then the app. Nothing is done without the person's yes, and the app is only touched once the proxy is gone.
    /// If the app's removal cannot be started, the person is told what is left and how to finish.
    /// </summary>
    private async Task RemoveAllAsync()
    {
        if (_busy || UninstallPlan is not { } plan || await StopIfReplacedAsync()) { return; }
        if (!Confirm(ConfirmWords.RemoveApp(plan.Kind, HelpingNow()))) { return; }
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
                    // The fix opens Windows' list of installed apps; it is not offered when that list is what failed to open.
                    UninstallNotice said = plan.Kind == UninstallKind.InstalledAppsPage ? AppUninstall.ListDidNotOpen : AppUninstall.CouldNotStart;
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

    /// <summary>Checks the country lists and shows whether country counts are on, why not, and a button when one helps.</summary>
    internal async Task LoadCountriesAsync()
    {
        if (_leftBehind) { return; }   // there are no lists to look at, and the part that shows them is hidden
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
            ACountryText.Text = CountriesNotCheckedNote;   // what the list is for: what to do is the button under the row
            ACountryButton.Content = CheckAgain;
            AutomationProperties.SetName(ACountryButton, CheckAgain);
            AutomationProperties.SetHelpText(ACountryButton, CheckAgainHelp);
            ACountryButton.Visibility = Visibility.Visible;   // it only reads, so an account that cannot change sharing has it too
        }
        else
        {
            SayCountryState(report.Headline);
            ACountryText.Text = report.Sentence;
            ACountryButton.Content = MainWindow.AsksFirst(report.ButtonText);
            AutomationProperties.SetName(ACountryButton, report.ButtonText);
            AutomationProperties.SetHelpText(ACountryButton, CountryButtonHelp);
            ACountryButton.Visibility = report.Fixable && !SharingLocked ? Visibility.Visible : Visibility.Collapsed;
        }
        ACountryHelp.Visibility = report is { Fixable: true } && !SharingLocked ? Visibility.Visible : Visibility.Collapsed;   // the note says what its button does, while there is one
        ACountryText.Visibility = Visibility.Visible;
        string reason = CountryReason(report);
        ACountryReason.Visibility = reason.Length == 0 ? Visibility.Collapsed : Visibility.Visible;   // why counts are off or may be old, while that is so: not only behind the "i"
        if (reason.Length == 0 || !_countriesShown) { ACountryReason.Text = reason; }   // the first reading is read with the window, not announced over it
        else { LiveRegion.Say(ACountryReason, reason); }   // shown before it is said, and said to a screen reader as it appears after a later look
        // the one control in the row that the keyboard reaches says why too, so tabbing to it is enough to hear it
        AutomationProperties.SetHelpText(ACountryInfo, reason.Length == 0 ? CountryInfoHelp : CountryInfoHelp + " " + reason);
        ACountryNote.Text = CountsNotShown;
        ACountryNote.Visibility = report is { CountsOn: true } ? Visibility.Visible : Visibility.Collapsed;   // nothing to say about counts that are off
        ACountryButton.IsEnabled = !_busy && !_replaced;
        _countriesShown = true;
    }

    /// <summary>
    /// A few words under the row on why counts are off or may be old; the whole sentence and the date are behind the "i".
    /// Nothing while counts are on and current, or while counts are off only because the list is missing and a button adds it (the button says so).
    /// </summary>
    internal static string CountryReason(GeoIpReport? report) => report switch
    {
        { State: GeoIpState.NotThere, Fixable: false } => "There is no list of countries on this PC.",   // the cause: the row above already says it is not counting
        { State: GeoIpState.Unreadable } => "The list of countries could not be read.",
        { State: GeoIpState.Old } => "The list of countries may be out of date.",
        _ => string.Empty,
    };

    /// <summary>
    /// The country row's line, read from its automation name. It states a fact, not a setting:
    /// nothing in Settings turns counting on or off. A screen reader gets the same words as shown.
    /// The first line is read with the window; later changes are announced.
    /// </summary>
    internal string CountryHeadline => AutomationProperties.GetName(ACountryState);

    /// <summary>The row while it looks at the lists.</summary>
    internal const string CheckingCountries = "Checking the list of countries…";

    /// <summary>The button that looks at the lists again after a look failed.</summary>
    internal const string CheckAgain = "Check again";

    /// <summary>What that button does, for a screen reader.</summary>
    internal const string CheckAgainHelp = "Checks the list of countries again.";

    /// <summary>What the button that adds or updates the list does, for a screen reader.</summary>
    internal const string CountryButtonHelp = "Adds or updates the list used to count the people helped by country. Sharing stops for a moment, and anyone being helped moves to another volunteer's computer. Asks first, and Windows asks for your permission.";

    /// <summary>The row when it could not look at them (the button under it looks again).</summary>
    internal const string CountriesNotChecked = "Could not check the list of countries.";

    /// <summary>The note behind the "i" when the check failed: what the list is for. The line under the row says what to do.</summary>
    internal const string CountriesNotCheckedNote = "With a list of countries, Puddle Jumper can tell which countries the people it helps are in. It works the same without one.";

    private void SayCountryState(string line)
    {
        AutomationProperties.SetName(ACountryState, line);
        if (_countriesShown) { LiveRegion.Say(ACountryState, line); }
        else { ACountryState.Text = line; }
    }

    /// <summary>Help text for the country counts' "i"; any reason counts are off or old is added to it. Not "this setting", since it is not one.</summary>
    internal const string CountryInfoHelp = "Shows or hides a note about country counts.";

    /// <summary>Said while counts are on: the main window shows them once there are some.</summary>
    internal const string CountsNotShown = "The main window shows which countries people connected from, once there are some.";

    /// <summary>What the speed limit covers: the policy names only the proxy's program.</summary>
    internal const string SpeedNoteText = "Only Puddle Jumper is limited, not the rest of your internet.";

    /// <summary>
    /// What the logs are and what turning them off changes; keep it as true as the code. The proxy's log and crash record stop
    /// being written (the proxy's settings file says so), the helper writes no support log for the runs that follow,
    /// and the proxy's totals, which the monthly limit counts from, are kept either way.
    /// </summary>
    internal const string LogsNoteText = StandardLogsNoteText + " Delete logs works once this is off.";

    /// <summary>The logs note for a standard account, which has no Delete logs.</summary>
    internal const string StandardLogsNoteText = "Logs help work out what went wrong. There are three: the sharing program's log, its crash log and a log of each change made with your permission. With this off, none are written: Puddle Jumper still helps people, its totals still add up and your limits still work, but the log file in About gets nothing new.";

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
    /// <param name="failed">Puts things back when <paramref name="work"/> throws.</param>
    /// <param name="leftIfFailedThrows">What to say, or null, when <paramref name="failed"/> throws too: which of the person's own choices stay as saved.</param>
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
            // A button never lets an exception go unhandled; nothing about the failure is said or kept.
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
                // the button that was pressed, or Save when it is gone (the update was done), or the new version's button: the keyboard stays in the window
                RefusalFixes.FocusAfterProgress(this, () => had is UIElement { IsVisible: true, IsEnabled: true } element ? element : _replaced ? AOpenNew : ASave);
            }
        }
    }
}
