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
    private bool _speedKnown;

    /// <summary>True while a run of the helper is under way (its progress window may stay up after); for tests.</summary>
    internal bool IsBusy => _busy;

    /// <summary>The person's own choices, each saved without permission. The sign-in one is there only in a copy that offers it.</summary>
    private readonly List<OwnChoice> _own = [];

    /// <summary>The theme shown on its button, which is not in use until it is saved.</summary>
    private ThemeChoice _theme;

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
    /// <param name="speedMbit">The speed limit in force, in megabits a second (0 for none), or null when it could not be read.</param>
    /// <param name="signIn">Whether Puddle Jumper starts at sign-in; null when this copy does not offer it.</param>
    /// <param name="checkReleases">Whether the app checks for new versions.</param>
    /// <param name="theme">The theme in use; null for the one the app's windows have now.</param>
    /// <param name="onTop">Whether the windows stay in front; null for what they do now.</param>
    public SettingsWindow(SnowflakeSettings current, int? speedMbit = 0, bool? signIn = null, bool checkReleases = true, ThemeChoice? theme = null, bool? onTop = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        _settings = current;
        _form = new SnowflakeSettingsForm(current, speedMbit ?? current.RateMbit);   // the program's own limit is known whatever Windows says of the old one
        _originalDay = _form.MonthStartsOnDay;
        _speedKnown = speedMbit is not null;
        BrandWindow.Prepare(this);   // a window with no application look (a test) wears one of its own
        InitializeComponent();
        WindowBar.Give(this, PuddleJumperMark.Image);
        Confirm = copy => ConfirmWindow.Ask(MainWindow.AppName, this, copy);
        Tell = notice => ConfirmWindow.Tell(MainWindow.AppName, this, notice.Statement, notice.Text, notice.Fix);
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "Settings, scrolling");
        ScrollAccess.KeyboardReachable(AStrips, "Settings, messages, scrolling");
        SizeChanged += (_, _) => LimitStrips();
        Loaded += (_, _) => LimitStrips();
        AutomationProperties.SetHelpText(APeople, "A whole number from 1 to 200.");
        AutomationProperties.SetHelpText(AGB, "A whole number of gigabytes, from 1 to 999999.");
        AutomationProperties.SetHelpText(ADay, "A day of the month from 1 to 28.");
        // Facts needed to use a control are in its help text too, so a screen reader that tabs to it hears them.
        AutomationProperties.SetHelpText(ASpeed, "From 1 to " + SnowflakeProxy.MaxMbit.ToString(CultureInfo.CurrentCulture) + ". " + SpeedGuideText);
        foreach (TextBox box in new[] { APeople, AGB, ADay, ASpeed }) { _boxHelp[box] = AutomationProperties.GetHelpText(box); }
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
        TakeSpeed();
        APause.IsChecked = _form.PauseOnBattery;
        AMetered.IsChecked = _form.PauseOnMetered;
        ShowCost(ConnectionCost.NotReported);
        AKeepLogs.IsChecked = _form.KeepLogs;
        ASignIn.IsChecked = signIn == true;
        ASignInRow.Visibility = signIn is null ? Visibility.Collapsed : Visibility.Visible;
        ACheckReleases.IsChecked = checkReleases;
        ShowTheme(theme ?? AppLook.Theme);
        AOnTop.IsChecked = onTop ?? AppLook.OnTop;
        ATheme.Choices = () => [.. ThemeWords.Select(t => new Choice(t.Words, t.Theme == _theme, () => { ShowTheme(t.Theme); PermissionSentenceIsOld(); }))];
        if (signIn is { } opens) { _own.Add(new OwnChoice<bool>("sign-in", opens, () => ASignIn.IsChecked == true, on => WriteSignIn(on))); }
        _own.Add(new OwnChoice<bool>("new-version", checkReleases, () => ACheckReleases.IsChecked == true, on => WriteReleaseChoice(on)));
        _own.Add(new OwnChoice<ThemeChoice>("theme", _theme, () => _theme, chosen => WriteTheme(chosen)));
        _own.Add(new OwnChoice<bool>("on-top", AOnTop.IsChecked == true, () => AOnTop.IsChecked == true, on => WriteOnTop(on)));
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
        foreach (CheckBox choice in new[] { ALimitPeople, ALimitMonth, ASpread, ALimitSpeed, APause, AMetered, AKeepLogs, AOnTop, ASignIn, ACheckReleases })
        {
            choice.Checked += (_, _) => PermissionSentenceIsOld();
            choice.Unchecked += (_, _) => PermissionSentenceIsOld();
        }
        foreach (TextBox box in new[] { APeople, AGB, ADay, ASpeed })
        {
            box.TextChanged += (_, _) => PermissionSentenceIsOld();
            box.TextChanged += (_, _) => { _ = ShowFieldErrors(); };   // a number that cannot be used is said under its box as it is typed, and Save stays off until it is mended
        }
        ASpread.Checked += (_, _) => { if (ASpreadNote.Visibility == Visibility.Visible) { LiveRegion.Announce(ASpreadNote); } };   // what ticking it does is said to a screen reader, which is not looking at it
        ALimitSpeed.Checked += (_, _) => { if (!_filling && ASpeedGuide.Visibility == Visibility.Visible) { LiveRegion.Announce(ASpeedGuide); } };   // so is that the limit is a guide: said to a screen reader when it is switched on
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
        ASave.Click += async (_, _) => await SaveAsync();
        ARemoveAll.Click += async (_, _) => await RemoveAllAsync();
        UninstallPlan = AppUninstall.PlanForThisCopy();   // only the installed copy has an app to remove
        ACountryButton.Click += async (_, _) => await (_report is null ? LoadCountriesAsync() : UpdateCountriesAsync());   // after a failed look the button looks again
        // Said as the window opens, not only when something is pressed. Each look is away from the window's thread and they do not wait for one another.
        bool countriesShown = ShowCountriesCard;   // as it is when the window is made
        if (!countriesShown) { ACountriesTitle.Visibility = ACountriesCard.Visibility = Visibility.Collapsed; }   // hidden for now (#249): the card, its button and its confirm stay in the code, and nothing here looks at the lists
        Loaded += async (_, _) => await Task.WhenAll(CheckProgramAsync(), countriesShown ? LoadCountriesAsync() : Task.CompletedTask, LookAtLimitsAsync());
        Loaded += async (_, _) =>   // the keyboard starts on a switch below the note
        {
            await Task.Delay(SayResetAfter);
            if (ResetLeads && IsVisible) { LiveRegion.Announce(AResetText); }
        };
        Closed += (_, _) =>
        {
            StopPermissionTimer();
            cancel.Cancel();
            cancel.Dispose();
        };
        Sync();
        AClose.Click += (_, _) => _personCloses = true;   // Esc presses it too (it is the window's cancel button), before it closes the window
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(SeeTitleBarClose);
        RunSave = changes => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeSettingsChange.OperationName, ForThePerson(changes, UserSid()), _closed, RefusalFixes.SaveHeadlinesFor(changes));
        RunCountries = () => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeGeoIpUpdate.OperationName, ForThePerson(new Dictionary<string, JsonElement>(), UserSid()), _closed);
    }

    /// <summary>Said under the title to a standard account.</summary>
    internal const string StandardText = "Only an administrator can change how sharing works.";

    /// <summary>What each number box says of itself while its number is right.</summary>
    private readonly Dictionary<TextBox, string> _boxHelp = [];

    /// <summary>Said by a box with a wrong number before what to type: Save is greyed out then, so the keyboard never comes to it.</summary>
    internal const string CannotSaveYet = "You cannot save yet.";

    /// <summary>Save's help for a standard account, whose save never asks Windows for anything.</summary>
    internal const string StandardSaveHelp = "Saves your changes.";

    /// <summary>True once the window was made the one a standard account gets.</summary>
    private bool _standard;

    /// <summary>
    /// Sets up the window for a standard account, before it is shown: sharing choices are read-only and nothing the helper would refuse is offered.
    /// The person's own choices (theme, keep on top, sign-in, checking for new versions) can still be changed and saved.
    /// </summary>
    internal void ForStandardAccount()
    {
        _standard = true;
        AStandardNote.Text = StandardText + Environment.NewLine + SnowflakeSummary.AskAnAdministrator;
        AStandardNote.Visibility = Visibility.Visible;
        ADeleteLogsRow.Visibility = ACountryButton.Visibility = Visibility.Collapsed;
        ARemoveTitle.Visibility = ARemoveAll.Visibility = Visibility.Collapsed;
        AutomationProperties.SetHelpText(ASave, StandardSaveHelp);
        AutomationProperties.SetHelpText(ATheme, StandardText + " " + SnowflakeSummary.AskAnAdministrator);   // the keyboard starts there, below the note that says it
        Sync();
        ShowMetered();
        AReset.Visibility = Visibility.Collapsed;   // it asks for a save this account cannot make
        _form.AfterReset = false;
        FocusManager.SetFocusedElement(this, ATheme);   // the first thing that can be changed
    }

    /// <summary>Said at the top after a settings reset, until the settings are saved.</summary>
    internal const string AfterResetText = "Settings were reset. Check the data limit, then press Save.";

    /// <summary>Said there instead where the settings shown are not the saved ones (<see cref="NotTheSavedOnes"/>): that save sends every one of them.</summary>
    internal const string AfterResetUnseenText = "This account cannot see the saved settings. Check these, then press Save to replace them.";

    /// <summary>Said under it while Save waits for the looks at the limits.</summary>
    internal const string SaveWaitsText = "Save works once the limits are read.";

    /// <summary>How long after the window opens the note is said: a screen reader drops what it is saying as a window comes to the front.</summary>
    internal static readonly TimeSpan SayResetAfter = TimeSpan.FromMilliseconds(500);

    /// <summary>How long Save waits before the window says why.</summary>
    internal static readonly TimeSpan SayWaitAfter = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Sets up the window for the save that sharing waits for after a settings reset, before it is shown: the note says what to look at, the keyboard starts there, and Save counts with
    /// nothing changed, because every setting shown is sent. An account that cannot save them sees the window as it always does.
    /// </summary>
    internal void AfterReset()
    {
        if (_standard) { return; }
        _form.AfterReset = true;
        AResetText.Text = NotTheSavedOnes ? AfterResetUnseenText : AfterResetText;
        AReset.Visibility = ReplacedLeads ? Visibility.Collapsed : Visibility.Visible;
        FocusManager.SetFocusedElement(this, ALimitMonth);
    }

    /// <summary>True where this account cannot read the saved settings, and the window shows the ones a reset leaves. Set before <see cref="AfterReset"/>.</summary>
    internal bool NotTheSavedOnes { get; set; }

    /// <summary>True while the note about the reset is there.</summary>
    internal bool ResetLeads => AReset.Visibility == Visibility.Visible;

    /// <summary>The speed limit in force: the switch, and the number in its box.</summary>
    private (bool On, string Mbit) _speedWas;

    /// <summary>
    /// Reads the speed limit in force after the window has opened, or null when it could not be read. Windows can take seconds to answer, and the window does not wait: until then the limit is
    /// greyed out. Set before the window is shown; left null, the limit given to the constructor counts.
    /// </summary>
    internal Func<Task<int?>>? ReadSpeed
    {
        get => _readSpeed;
        set
        {
            _readSpeed = value;
            _speedComes = value is not null;
            _speedKnown = _speedKnown && !_speedComes;
            ShowSpeed();
        }
    }

    private Func<Task<int?>>? _readSpeed;
    private bool _speedComes, _filling;

    /// <summary>
    /// True while Save has to wait after a settings reset: that save sends every setting shown, and until the sharing program and the speed limit were looked at, the
    /// speed limit and the limited-data switch would be left out with nothing on screen saying so.
    /// </summary>
    private bool SaveWaits => _form.AfterReset && _limitsCome;

    private bool _limitsCome;

    /// <summary>Looks at what the speed limit and the limited-data switch depend on. Neither look throws.</summary>
    private async Task LookAtLimitsAsync()
    {
        _limitsCome = true;
        if (SaveWaits) { ASave.IsEnabled = ADeleteLogs.IsEnabled = false; }
        Task looks = Task.WhenAll(CheckSharingAsync(), LookAtSpeedAsync());
        if (SaveWaits && !looks.IsCompleted) { await SayWhySaveWaitsAsync(looks); }
        await looks;
        _limitsCome = false;
        AResetWait.Visibility = Visibility.Collapsed;
        if (!_closed.IsCancellationRequested && _form.AfterReset)
        {
            Sync();
            _ = ShowFieldErrors();
        }
    }

    private async Task SayWhySaveWaitsAsync(Task looks)
    {
        using CancellationTokenSource timer = new();
        if (await Task.WhenAny(looks, Task.Delay(SayWaitAfter, timer.Token)) != looks && ResetLeads)
        {
            AResetWait.Visibility = Visibility.Visible;
            LiveRegion.Say(AResetWait, SaveWaitsText, always: true);
        }
        await timer.CancelAsync();
    }

    private async Task LookAtSpeedAsync()
    {
        if (ReadSpeed is not { } read) { return; }
        int? mbit;
        try { mbit = await read(); }
        catch (Exception e) when (e is not OutOfMemoryException) { mbit = null; }
        if (_closed.IsCancellationRequested) { return; }
        (_speedComes, _speedKnown) = (false, mbit is not null);
        _form.SpeedWas(mbit ?? _settings.RateMbit);
        TakeSpeed();
        ShowSpeed();
    }

    /// <summary>Shows the speed limit the form has as the one in force, saying nothing: nobody changed it.</summary>
    private void TakeSpeed()
    {
        _filling = true;
        try
        {
            _speedWas = (_form.LimitSpeed, _form.SpeedMbit.ToString(CultureInfo.CurrentCulture));
            ALimitSpeed.IsChecked = _speedWas.On;
            ASpeed.Text = _speedWas.Mbit;
        }
        finally { _filling = false; }
    }

    /// <summary>The themes and their words, in the menu's order.</summary>
    internal static readonly (ThemeChoice Theme, string Words)[] ThemeWords = [(ThemeChoice.SameAsWindows, "Same as Windows"), (ThemeChoice.Light, "Light"), (ThemeChoice.Dark, "Dark")];

    private void ShowTheme(ThemeChoice theme)
    {
        _theme = theme;
        ATheme.Words = ThemeWords.First(t => t.Theme == theme).Words;
    }

    /// <summary>True once this copy was found replaced: nothing in the window can be saved or run, so only Close and Open the new version stay on.</summary>
    private bool _replaced;

    /// <summary>
    /// Whether sharing is helping people when a removal is asked, so the question says anyone moves only then (<see cref="ConfirmWords.RemoveApp"/>).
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
    /// Whether the person changed anything, judged by what Save would send rather than what is typed: a limit switched on and off again,
    /// or <c>010</c> for <c>10</c>, asks nothing, and neither does a reset whose settings were only looked at. An invalid number still asks. Reads the form without a message or moving focus.
    /// </summary>
    internal bool HasUnsavedChanges => (!_standard && (!ReadFormQuietly() || _form.Edits() is not null)) || _own.Any(o => o.Changed);

    /// <summary>Writes the person's Run entry for starting at sign-in; a test swaps it.</summary>
    internal Action<bool> WriteSignIn { get; init; } = SignInStart.Write;

    /// <summary>Writes the choice to check for new versions; a test swaps it.</summary>
    internal Action<bool> WriteReleaseChoice { get; init; } = ReleaseChoice.Write;

    /// <summary>Writes the theme and puts it to work; a test swaps it.</summary>
    internal Action<ThemeChoice> WriteTheme { get; init; } = WindowChoice.WriteTheme;

    /// <summary>Writes whether the windows stay in front and does it; a test swaps it.</summary>
    internal Action<bool> WriteOnTop { get; init; } = WindowChoice.WriteOnTop;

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

    /// <summary>
    /// What Remove Puddle Jumper will do, or null when this is not the installed copy.
    /// Setting it shows or hides the button and its heading; a test sets it so nothing asks Windows.
    /// </summary>
    internal AppUninstallPlan? UninstallPlan
    {
        get => _uninstallPlan;
        set
        {
            _uninstallPlan = value;
            ARemoveTitle.Visibility = ARemoveAll.Visibility = value is null || _standard ? Visibility.Collapsed : Visibility.Visible;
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

    /// <summary>Whether the sharing program in use is the one that comes with this app, read away from the window's thread (it hashes one file); a test swaps it.</summary>
    internal Func<CancellationToken, Task<SharingProgramState>> ReadSharingProgram { get; set; } = SharingProgramReader.ReadAsync;

    /// <summary>The account the app runs as, which is the one the helper is told it acts for; a test swaps it.</summary>
    internal Func<string> UserSid { get; set; } = RealPc.UserSid;

    /// <summary>
    /// <paramref name="args"/> and the account the helper acts for, which it checks is the one that set sharing up
    /// (a change of settings and the country lists each refuse sharing that is not the person's).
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

    private bool PeopleOn => !_standard && !_replaced && ALimitPeople.IsChecked == true;

    private bool MonthOn => !_standard && !_replaced && ALimitMonth.IsChecked == true;

    private bool SpeedOn => !_standard && !_replaced && SpeedUsable && ALimitSpeed.IsChecked == true;

    private void Sync()
    {
        // Never worked out from what IsEnabled says: while another window holds this one, that is false for all of it.
        APeople.IsEnabled = PeopleOn;
        AGB.IsEnabled = ADay.IsEnabled = ASpread.IsEnabled = MonthOn;
        ShowSpreadNote();
        ADeleteLogs.IsEnabled = !_busy && !_replaced && !SaveWaits && AKeepLogs.IsChecked != true;   // deleting is for logs that are off: while they are kept Puddle Jumper is writing them
        ADeleteLogsNote.Visibility = AKeepLogs.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (_standard || _replaced)
        {
            ALimitPeople.IsEnabled = ALimitMonth.IsEnabled = false;
            APause.IsEnabled = AKeepLogs.IsEnabled = false;
            ADeleteLogsNote.Visibility = Visibility.Collapsed;   // there is no button for it to explain
        }
        AutomationProperties.SetHelpText(AKeepLogs, ADeleteLogsNote.Visibility == Visibility.Visible ? DeleteLogsNoteText : string.Empty);   // Tab skips the greyed button and its note
        if (_replaced)
        {
            ATheme.IsEnabled = AOnTop.IsEnabled = ASignIn.IsEnabled = ACheckReleases.IsEnabled = AMetered.IsEnabled = false;
            ASave.IsEnabled = ARemoveAll.IsEnabled = ACountryButton.IsEnabled = false;
        }
        AThemeLabel.SetResourceReference(TextBlock.ForegroundProperty, !_replaced ? "Brand.Text" : "Brand.TextDisabled");
        ADayLabel.SetResourceReference(TextBlock.ForegroundProperty, MonthOn ? "Brand.Text" : "Brand.TextDisabled");   // the box's own words are greyed with it, as a switch's are
        APeopleUnit.SetResourceReference(TextBlock.ForegroundProperty, PeopleOn ? "Brand.TextSecondary" : "Brand.TextDisabled");   // and so is each box's unit
        AGBUnit.SetResourceReference(TextBlock.ForegroundProperty, MonthOn ? "Brand.TextSecondary" : "Brand.TextDisabled");
        ShowSpeed();
        _ = ShowFieldErrors();   // a switch turned off takes its box's problem with it; one turned on may bring one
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
        ASpreadNote.Text = !on ? string.Empty : share.Length == 0 ? SpreadWithoutAmount : $"That is {share}, then it stops until midnight.";
        ASpreadNote.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Said while spreading is ticked and no amount is typed yet: what happens at a day's share, which does not need the figure.</summary>
    internal const string SpreadWithoutAmount = "Each day gets 1/30, then it stops until midnight.";

    /// <summary>Note behind the "i" of "Check for new versions": what is asked of GitHub and how often, and what GitHub sees.</summary>
    internal const string ReleasesNoteText = "Asks GitHub after each start, then about once a day. GitHub sees your internet address.";

    /// <summary>Said under Delete logs while it is greyed out because the logs are being kept.</summary>
    internal const string DeleteLogsNoteText = "Turn Keep logs off to delete them.";

    /// <summary>Said under the speed limit while it is on: many very small messages can go past it, and the checks sharing makes for itself are not held (docs/snowflake-host-design-notes.md).</summary>
    internal const string SpeedGuideText = "This is only a guide.";

    /// <summary>What the metered switch does, for a screen reader and behind its "i": Windows' own word, with the case most people meet.</summary>
    internal const string MeteredHelp = "Pauses when Windows calls the connection metered. For a phone's hotspot, set that in Windows' Wi-Fi settings.";

    /// <summary>Said under the metered switch when Windows gave the proxy no answer, as on Windows 10 before version 2004.</summary>
    internal const string MeteredUnknownText = "Windows cannot tell if this connection has limited data, so this does nothing.";

    /// <summary>Said under the greyed-out metered and speed switches when the sharing program is not known to support it and no button here would fix that.</summary>
    internal const string MeteredUnavailableText = "Not available right now.";

    /// <summary>
    /// Said under the metered and speed switches, greyed out, while an earlier (or a different) sharing program is in place: Start sharing puts the right one there
    /// (<see cref="ProxyStatus.NoteProgram"/>), once sharing is stopped.
    /// </summary>
    internal const string MeteredFirstText = "Works after the next Start sharing.";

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
    /// Why the choices that need the sharing program of this version cannot be used now, or nothing: they can, or the program was not looked at yet, or
    /// this account changes none of them (the line about sharing says who does, and no note names a button this account does not have).
    /// </summary>
    private string ProgramNote => _standard || !_sharingLooked || ProgramKnowsThem ? string.Empty
        : _sharing is SharingProgramState.UpdateReady or SharingProgramState.Different or SharingProgramState.NeedsRepair && !ReplacedLeads ? MeteredFirstText : MeteredUnavailableText;

    /// <summary>Whether the sharing program in place is the one that comes with this version, which knows the metered choice and the speed limit.</summary>
    private bool ProgramKnowsThem => _sharing is SharingProgramState.UpToDate or SharingProgramState.OpenToOthers;

    private bool SpeedUsable => _speedKnown && ProgramKnowsThem;

    /// <summary>
    /// The speed limit is held by the sharing program, and an earlier one refuses a settings file with that line, so the switch works as the metered one does
    /// (<see cref="ShowMetered"/>); it is greyed out too when the limit in force could not be read. A greyed-out switch says why.
    /// </summary>
    private void ShowSpeed()
    {
        bool usable = SpeedUsable;
        if (!usable)
        {
            ALimitSpeed.IsChecked = _speedWas.On;   // a greyed switch shows what is in force
            ASpeed.Text = _speedWas.Mbit;
        }
        ALimitSpeed.IsEnabled = usable && !_standard && !_replaced;
        ASpeed.IsEnabled = SpeedOn;
        ASpeedUnit.SetResourceReference(TextBlock.ForegroundProperty, SpeedOn ? "Brand.TextSecondary" : "Brand.TextDisabled");
        string note = _speedKnown ? ProgramNote : _speedComes ? string.Empty : SpeedUnknownText;
        ASpeedUnknown.Text = note;
        ASpeedUnknown.Visibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ASpeedGuide.Visibility = usable && ALimitSpeed.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;   // a limit that is on is a guide: said where it is set, not only behind the "i"
        AutomationProperties.SetHelpText(ALimitSpeed, note.Length > 0 ? SpeedGuideText + " " + note : SpeedGuideText);
        AutomationProperties.SetHelpText(ASpeedInfo, note);   // Tab skips the greyed switch and lands on its "i"
    }

    /// <summary>
    /// The metered switch works only with the sharing program that comes with this version: an earlier one refuses a settings file with that line.
    /// Once the program has been checked, a greyed-out switch says why.
    /// </summary>
    private void ShowMetered()
    {
        bool usable = ProgramKnowsThem;
        AMetered.IsEnabled = usable && !_standard && !_replaced;   // one of the sharing choices only an administrator can change
        string note = ProgramNote is { Length: > 0 } why ? why : !_standard && _cost == ConnectionCost.Unknown ? MeteredUnknownText : string.Empty;
        AMeteredNote.Text = note;
        AMeteredNote.Visibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetHelpText(AMetered, note.Length > 0 ? MeteredHelp + " " + note : MeteredHelp);
        AutomationProperties.SetHelpText(AMeteredInfo, !usable ? note : string.Empty);   // Tab skips the greyed switch and lands on its "i"
    }

    /// <summary>Said under the speed limit, which is greyed out, when Windows' speed rule could not be read: why the switch cannot be used, and what to do.</summary>
    internal const string SpeedUnknownText = "Could not read the speed limit. Close and reopen Settings.";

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
        // What the greyed-out controls hold is never read: Save must not send a speed the program in place would refuse.
        _form.LimitSpeed = SpeedUsable ? ALimitSpeed.IsChecked == true : _speedWas.On;
        bool speedOk = TryNumber(SpeedUsable ? ASpeed.Text : _speedWas.Mbit, out int speed);
        _form.SpeedMbit = speedOk ? speed : 0;
        _form.SendsMetered = ProgramKnowsThem;
        _form.SendsSpeed = SpeedUsable;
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
        if (ShowFieldErrors(announce: true) is { } box)
        {
            _ = box.Focus();   // the keyboard goes to the number to fix, with what is in it selected to type over
            box.SelectAll();
        }
        else { Say(problem, isProblem: false); }   // no box is the cause: said in the strip above the footer, a hint in the note style (a ring, the text colour), not a fault with a diamond
        return false;
    }

    /// <summary>True while a number box has its problem said under it; Save is off then.</summary>
    private bool _invalid;

    /// <summary>
    /// Says what is wrong with each number directly under its box, marks the box with the error edge, and keeps Save off until all are mended.
    /// With no problem, or none in a box that can be changed (then Save still asks and says it in the strip), every box is clean. A sentence is announced when it changes; with
    /// <paramref name="announce"/> the first is announced again.
    /// </summary>
    /// <returns>The first box with a problem, or null.</returns>
    private TextBox? ShowFieldErrors(bool announce = false)
    {
        bool looks = !_standard && !_replaced && !ReadFormQuietly();
        TextBox? first = null;
        foreach ((TextBox box, bool on, FrameworkElement row, TextBlock text, string? problem) in new (TextBox, bool, FrameworkElement, TextBlock, string?)[]
        {
            (APeople, PeopleOn, APeopleError, APeopleErrorText, _form.PeopleProblem), (AGB, MonthOn, AGBError, AGBErrorText, _form.MonthProblem),
            (ADay, MonthOn, ADayError, ADayErrorText, _form.DayProblem), (ASpeed, SpeedOn, ASpeedError, ASpeedErrorText, _form.SpeedProblem),
        })
        {
            bool here = looks && problem is not null && on;
            InputError.SetHasError(box, here);
            AutomationProperties.SetHelpText(box, here ? CannotSaveYet + " " + problem : _boxHelp[box]);
            bool opening = here && row.Visibility != Visibility.Visible;
            row.Visibility = here ? Visibility.Visible : Visibility.Collapsed;   // shown before it is said: a hidden line is not in what a screen reader sees
            if (opening && box.IsKeyboardFocusWithin)
            {
                row.UpdateLayout();
                row.BringIntoView();   // a person typing at the bottom of the choices sees what is wrong with the number they are typing
            }
            if (!here) { continue; }
            LiveRegion.Say(text, problem!, always: opening || (announce && first is null));
            first ??= box;
        }
        _invalid = first is not null;
        ASave.IsEnabled = !_busy && !_replaced && !_invalid && !SaveWaits;
        return first;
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
        AReset.Visibility = Visibility.Collapsed;   // nothing can be saved from this copy: the notice says where to
        Sync();   // greyed out, as for a standard account: what is changed here cannot be saved
        if (!_busy) { ClearStatus(); }   // an earlier message is about a change that can no longer be made; one about a save still under way stays
        DressButtons();
        ShowMetered();   // nothing is changed from this copy any more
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

    /// <summary>Looks at the sharing program in use: the limited-data and speed switches work only with the one that comes with this version.</summary>
    internal async Task CheckSharingAsync()
    {
        SharingProgramState state;
        try { state = await ReadSharingProgram(_closed); }
        catch (OperationCanceledException) { return; }   // the window was closed while it looked
        catch (Exception e) when (e is not OutOfMemoryException) { state = SharingProgramState.Unknown; }
        if (_closed.IsCancellationRequested) { return; }
        _sharing = state;
        _sharingLooked = true;
        ShowMetered();
        ShowSpeed();
    }

    /// <summary>How much of the window the messages above the footer may take before they scroll, so the choices keep room: two fifths of the window's maximum height.</summary>
    internal const double StripsShare = 0.4;

    private void LimitStrips() => AStrips.MaxHeight = double.IsInfinity(MaxHeight) ? double.PositiveInfinity : Math.Max(96, MaxHeight * StripsShare);

    /// <summary>
    /// One main button in the window (<c>DESIGN_SYSTEM.md</c> section 5), as the main window keeps it: once this copy was replaced, Open the new version is the
    /// one thing to press, and Save gives way to the secondary look.
    /// </summary>
    private void DressButtons()
    {
        ActionButton.Dress(ASave, removes: false, givesWay: ReplacedLeads);
        ActionButton.Lead(AOpenNew, ReplacedLeads);
    }

    /// <summary>True while the notice that this copy was replaced is there: its Open the new version is then the window's main button.</summary>
    internal bool ReplacedLeads => AStale.Visibility == Visibility.Visible;

    /// <summary>Whether the sharing program was looked at: until then nothing is said about it.</summary>
    private bool _sharingLooked;

    private static bool TryNumber(string text, out int value) =>
        int.TryParse(text.Trim(), NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out value);   // a typed 1,000 and 1000 are the same

    /// <summary>Saves; with <paramref name="deleteKept"/> (the button that deletes the logs) the logs kept so far are deleted with it, after the person says yes.</summary>
    private async Task SaveAsync(bool deleteKept = false)
    {
        if (_busy || SaveWaits || (!_standard && !ReadForm())) { return; }   // a standard account's form is left as read: only its own choices are saved
        if ((deleteKept || _form.Changes() is not null) && await StopIfReplacedAsync()) { return; }   // nothing to change, nothing to stop for
        if (!_standard && !ReadForm()) { return; }   // the boxes could be changed during that look
        _form.DeleteKept = false;
        if (deleteKept)
        {
            // The question says this saves other changes too; turning logs off does not count, since that is why the button is there.
            bool saveOthers = _form.AfterReset || _own.Any(o => o.Changed) || (_form.Edits() is { } pending && pending.Keys.Any(k => k != "keepLogs"));
            if (!Confirm(ConfirmWords.DeleteLogs(ConfirmWords.KeepThem, savesOthers: saveOthers))) { return; }
            _form.DeleteKept = true;
        }
        else if (_form.TurnsLogsOff)
        {
            // Asked before the logs: that question says turning logs off is saved either way, so nothing after it may stop the save by a person's no.
            if (!AgreesToWarning()) { return; }
            _form.DeleteKept = Confirm(ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, turnsOff: true));   // "no" keeps them, as the person had them: the save, which turns logs off, still goes ahead
        }
        IReadOnlyDictionary<string, JsonElement>? changes = _form.Changes();
        if (changes is not null && (deleteKept || !_form.TurnsLogsOff) && !AgreesToWarning()) { return; }
        // The person's own choices need no permission, so they are saved first, and a refusal of one stops the rest and puts back those saved just now.
        List<OwnChoice> written = [];
        foreach (OwnChoice own in _own.Where(o => o.Changed).ToList())
        {
            if (own.Save()) { written.Add(own); continue; }
            Say(OwnChoice.PutBack(written) ?? OwnChoice.Refused(own.Name), isProblem: true);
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
            if (outcome.Result.Done)
            {
                AReset.Visibility = Visibility.Collapsed;   // saved: what it asked for is done
                CloseAfterProgress();
                return;
            }
            _form.SendsAlways |= !outcome.Result.Undone && !outcome.Declined;
            string? left = OwnChoice.PutBack(written);   // the window says nothing was changed: so the person's own choices are as they were too
            SayNotDone(outcome);
            if (left is not null) { Say(left, isProblem: true); }   // Windows would not even put them back: say exactly what did change
        }, failed: () =>
        {
            if (OwnChoice.PutBack(written) is { } left) { Say(left, isProblem: true); }
        }, leftIfFailedThrows: () => OwnChoice.OnlySaved([.. written.Where(o => o.StaysSaved).Select(o => o.Name)]));
    }

    /// <summary>Asks about what the save does to the people being helped now. True when it does nothing to them, or the person says to save it.</summary>
    private bool AgreesToWarning() => _form.Warning is not { } warning || Confirm(ConfirmWords.SaveDisconnects(warning, ConfirmWords.DoNotSave));

    /// <summary>
    /// Remove Puddle Jumper: its own uninstall does it all, sharing included, behind one permission prompt. The setup program is started only on the person's yes, since it asks
    /// nothing more; Windows' list of installed apps, opened where that program is not found, asks for itself. If neither can be started, the person is told how to finish.
    /// </summary>
    private async Task RemoveAllAsync()
    {
        if (_busy || UninstallPlan is not { } plan || await StopIfReplacedAsync()) { return; }
        if (plan.Kind == UninstallKind.Package && !Confirm(ConfirmWords.RemoveApp(HelpingNow()))) { return; }
        UninstallStart result;
        try { result = StartUninstall(plan); }
        catch (Exception) { result = UninstallStart.Failed; }   // never an unhandled exception from a button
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
                catch (Exception) { }   // the list did not open: the notice has said the way there
                break;
            case UninstallStart.Started: break;   // the program ends with it
        }
    }

    /// <summary>Checks the country lists and shows whether country counts are on, why not, and a button when one helps.</summary>
    internal async Task LoadCountriesAsync()
    {
        GeoIpReport? report;
        SayCountryState(CheckingCountries);
        AutomationProperties.SetHelpText(ACountryInfo, string.Empty);
        ACountryReason.Visibility = Visibility.Collapsed;
        ACountryText.Visibility = Visibility.Collapsed;
        ACountryButton.Visibility = Visibility.Collapsed;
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
            AutomationProperties.SetHelpText(ACountryButton, string.Empty);   // its label says it, and it asks for no permission
            ACountryButton.Visibility = Visibility.Visible;   // it only reads, so an account that cannot change sharing has it too
        }
        else
        {
            SayCountryState(report.Headline);
            ACountryText.Text = report.Sentence;
            ACountryButton.Content = MainWindow.AsksFirst(report.ButtonText);
            AutomationProperties.SetName(ACountryButton, report.ButtonText);
            AutomationProperties.SetHelpText(ACountryButton, ConfirmWindow.AsksForPermissionHelp);
            ACountryButton.Visibility = report.Fixable && !_standard ? Visibility.Visible : Visibility.Collapsed;
        }
        ACountryText.Visibility = Visibility.Visible;
        string reason = CountryReason(report);
        ACountryReason.Visibility = reason.Length == 0 ? Visibility.Collapsed : Visibility.Visible;   // why counts are off or may be old, while that is so: not only behind the "i"
        if (reason.Length == 0 || !_countriesShown) { ACountryReason.Text = reason; }   // the first reading is read with the window, not announced over it
        else { LiveRegion.Say(ACountryReason, reason); }   // shown before it is said, and said to a screen reader as it appears after a later look
        // the one control in the row that the keyboard reaches says why too, so tabbing to it is enough to hear it
        AutomationProperties.SetHelpText(ACountryInfo, reason);
        ACountryButton.IsEnabled = !_busy && !_replaced;
        _countriesShown = true;
    }

    /// <summary>
    /// A few words under the row on why counts are off or may be old; what the list is for, or its date, is behind the "i".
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

    /// <summary>The row when it could not look at them (the button under it looks again).</summary>
    internal const string CountriesNotChecked = "Could not check the list of countries.";

    /// <summary>The note behind the "i" when the check failed: what the list is for. The line under the row says what to do.</summary>
    internal const string CountriesNotCheckedNote = GeoIpReport.WhatItIsFor;

    private void SayCountryState(string line)
    {
        AutomationProperties.SetName(ACountryState, line);
        if (_countriesShown) { LiveRegion.Say(ACountryState, line); }
        else { ACountryState.Text = line; }
    }

    /// <summary>What the speed limit covers. What is received is the same data on its other side, so it is held too; the rest of the PC is not.</summary>
    internal const string SpeedNoteText = "Limits what Puddle Jumper sends.";

    /// <summary>
    /// What the logs are for and where they are; keep it as true as the code. With them off, the proxy's log and crash record stop
    /// being written (the proxy's settings file says so), the helper writes no support log for the runs that follow,
    /// and the proxy's totals, which the monthly limit counts from, are kept either way: the README says so.
    /// </summary>
    internal const string LogsNoteText = "Logs show what went wrong. They stay on this PC.";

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
        ASave.IsEnabled = ARemoveAll.IsEnabled = ACountryButton.IsEnabled = ADeleteLogs.IsEnabled = false;
        AClose.IsEnabled = false;   // a change that is starting is not dropped by a press meant for one that is done; the title bar still closes the window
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
                ASave.IsEnabled = ARemoveAll.IsEnabled = ACountryButton.IsEnabled = AClose.IsEnabled = true;
                Sync();   // the button that deletes logs is on only while logs are off
                // the button that was pressed, or Save when it is gone (the update was done), or the new version's button: the keyboard stays in the window
                RefusalFixes.FocusAfterProgress(this, () => had is UIElement { IsVisible: true, IsEnabled: true } element ? element : _replaced ? AOpenNew : ASave);
            }
        }
    }
}
