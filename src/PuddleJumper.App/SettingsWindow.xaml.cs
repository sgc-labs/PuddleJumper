// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper's settings. Saving and removing run the elevated helper, behind Windows' permission question. What needs the person's
/// attention is said in a strip above the footer, outside the scrolling part, and announced to a screen reader.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "A window is not disposed: the theme on trial ends as it closes.")]
public partial class SettingsWindow : Window
{
    private readonly SnowflakeSettingsForm _form;
    private readonly CancellationToken _closed;
    private bool _busy;
    private bool _speedKnown;

    /// <summary>True while a run of the helper is under way. Its progress window may stay up after.</summary>
    internal bool IsBusy => _busy;

    /// <summary>The person's own choices, saved without permission. The sign-in one is there only in a copy that offers it.</summary>
    private readonly List<OwnChoice> _own = [];

    /// <summary>The theme on its button, on show at once and kept by Save.</summary>
    private ThemeChoice _theme;
    private readonly ThemeTrial _trial = new();

    /// <summary>
    /// True while the person closes the window. Only then is anything asked: closing after a save, a removal or app exit must not stop on a
    /// question.
    /// </summary>
    private bool _personCloses;
    private SnowflakeSettings _settings;
    private GeoIpReport? _report;

    /// <summary>The first look at the country lists is read with the window; later ones are changes, and are announced.</summary>
    private bool _countriesShown;
    private readonly int _originalDay;
    private AppUninstallPlan? _uninstallPlan;
    private SharingProgramState _sharing = SharingProgramState.Unknown;

    /// <param name="speedMbit">The speed limit in force, in megabits a second (0 for none), or null when it could not be read.</param>
    /// <param name="signIn">Null when this copy does not offer to start at sign-in.</param>
    /// <param name="theme">Null for the one the app's windows have now.</param>
    /// <param name="onTop">Null for what the windows do now.</param>
    public SettingsWindow(SnowflakeSettings current, int? speedMbit = 0, bool? signIn = null, bool checkReleases = true, ThemeChoice? theme = null, bool? onTop = null)
    {
        ArgumentNullException.ThrowIfNull(current);
        _settings = current;
        // the program's own limit is known whatever Windows says of the old one
        _form = new SnowflakeSettingsForm(current, speedMbit ?? current.RateMbit);
        _originalDay = _form.MonthStartsOnDay;
        _speedKnown = speedMbit is not null;
        BrandWindow.Prepare(this);   // a test has no application look
        InitializeComponent();
        WindowBar.Give(this, PuddleJumperMark.Image);
        GiveWordsTheirSwitches();
        GreyWordsWithTheirBoxes();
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
        // In the help text too, so a screen reader that tabs to the box hears it.
        AutomationProperties.SetHelpText(ASpeed, "From 1 to " + SnowflakeProxy.MaxMbit.ToString(CultureInfo.CurrentCulture) + ". " + SpeedGuideText);
        foreach (TextBox box in new[] { APeople, AGB, ADay, ASpeed }) { _boxHelp[box] = AutomationProperties.GetHelpText(box); }
        // Hiding the battery choice leaves the saved value alone.
        BatteryShown = BatteryPresence.Reported();
        CancellationTokenSource cancel = new();
        _closed = cancel.Token;
        ALimitPeople.IsChecked = _form.LimitPeople;
        APeople.Text = _form.People.ToString("N0", CultureInfo.CurrentCulture);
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
        ASignIn.Visibility = signIn is null ? Visibility.Collapsed : Visibility.Visible;
        ACheckReleases.IsChecked = checkReleases;
        ShowTheme(theme ?? AppLook.Theme);
        AOnTop.IsChecked = onTop ?? AppLook.OnTop;
        ATheme.Choices = () => [.. ThemeWords.Select(t => new Choice(t.Words, t.Theme == _theme, () => TryTheme(t.Theme)))];
        if (signIn is { } opens) { _own.Add(new OwnChoice<bool>("sign-in", opens, () => ASignIn.IsChecked == true, on => WriteSignIn(on))); }
        _own.Add(new OwnChoice<bool>("new-version", checkReleases, () => ACheckReleases.IsChecked == true, on => WriteReleaseChoice(on)));
        _own.Add(new OwnChoice<ThemeChoice>("theme", _theme, () => _theme, KeepTheme));
        _own.Add(new OwnChoice<bool>("on-top", AOnTop.IsChecked == true, () => AOnTop.IsChecked == true, on => WriteOnTop(on)));
        ALogsNote.Text = LogsNoteText;
        AReleasesNote.Text = ReleasesNoteText;
        ADeleteLogsNote.Text = DeleteLogsNoteText;
        ASpeedNote.Text = SpeedNoteText;
        AMeteredAbout.Text = MeteredHelp;
        ASpeedGuide.Text = SpeedGuideText;
        // Screen readers and voice control change a switch without a click.
        foreach (CheckBox choice in new[] { ALimitPeople, ALimitMonth, ASpread, ALimitSpeed, AKeepLogs })
        {
            choice.Checked += (_, _) => Sync();
            choice.Unchecked += (_, _) => Sync();
        }
        // The "permission not given" sentence was about the form as it was then.
        foreach (CheckBox choice in new[] { ALimitPeople, ALimitMonth, ASpread, ALimitSpeed, APause, AMetered, AKeepLogs, AOnTop, ASignIn, ACheckReleases })
        {
            choice.Checked += (_, _) => PermissionSentenceIsOld();
            choice.Unchecked += (_, _) => PermissionSentenceIsOld();
        }
        foreach (TextBox box in new[] { APeople, AGB, ADay, ASpeed })
        {
            box.TextChanged += (_, _) => PermissionSentenceIsOld();
            box.TextChanged += (_, _) => { _ = ShowFieldErrors(); };
        }
        // a screen reader is not looking at the note that appears
        ASpread.Checked += (_, _) => { if (ASpreadNote.Visibility == Visibility.Visible) { LiveRegion.Announce(ASpreadNote); } };
        // here too
        ALimitSpeed.Checked += (_, _) => { if (!_filling && ASpeedGuide.Visibility == Visibility.Visible) { LiveRegion.Announce(ASpeedGuide); } };
        foreach ((InfoGlyphButton glyph, FrameworkElement note) in new (InfoGlyphButton, FrameworkElement)[]
        {
            (APeopleInfo, APeopleNote), (AMonthInfo, AMonthNote), (ASpreadInfo, ASpreadInfoNote), (ASpeedInfo, ASpeedNote),
            (AMeteredInfo, AMeteredAbout), (ALogsInfo, ALogsNote), (AReleasesInfo, AReleasesNote), (ACountryInfo, ACountryNotes),
        })
        {
            glyph.Note = note;
        }
        // what opens there is a panel, which a screen reader does not read
        ACountryInfo.Checked += (_, _) => { if (ACountryText.Visibility == Visibility.Visible) { LiveRegion.Announce(ACountryText); } };
        ADeleteLogs.Click += async (_, _) => await SaveAsync(deleteKept: true);
        AGB.TextChanged += (_, _) => ShowSpreadNote();
        AOpenNew.Click += (_, _) => OpenNewVersion();
        ASave.Click += async (_, _) => await SaveAsync();
        ARemoveAll.Click += async (_, _) => await RemoveAllAsync();
        UninstallPlan = AppUninstall.PlanForThisCopy();
        // after a failed look the button looks again
        ACountryButton.Click += async (_, _) => await (_report is null ? LoadCountriesAsync() : UpdateCountriesAsync());
        bool countriesShown = ShowCountriesCard;   // as it is when the window is made
        // hidden for now (#249): nothing here looks at the lists
        if (!countriesShown) { ACountriesTitle.Visibility = ACountriesCard.Visibility = Visibility.Collapsed; }
        Loaded += async (_, _) => await Task.WhenAll(CheckProgramAsync(), countriesShown ? LoadCountriesAsync() : Task.CompletedTask, LookAtLimitsAsync());
        Loaded += async (_, _) =>   // the keyboard starts on a switch below the note
        {
            await Task.Delay(SayResetAfter);
            if (ResetLeads && IsVisible) { LiveRegion.Announce(AResetText); }
        };
        Closed += (_, _) =>
        {
            StopPermissionTimer();
            _trial.Dispose();   // a theme that was not saved goes
            cancel.Cancel();
            cancel.Dispose();
        };
        Sync();
        AClose.Click += (_, _) => _personCloses = true;   // Esc presses it too
        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(SeeTitleBarClose);
        RunSave = changes => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeSettingsChange.OperationName, ForThePerson(changes, UserSid()), _closed, RefusalFixes.SaveHeadlinesFor(changes));
        RunCountries = () => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeGeoIpUpdate.OperationName, ForThePerson(new Dictionary<string, JsonElement>(), UserSid()), _closed);
    }

    internal const string StandardText = "Only an administrator can change how sharing works.";

    /// <summary>What each number box says of itself while its number is right.</summary>
    private readonly Dictionary<TextBox, string> _boxHelp = [];

    /// <summary>
    /// Said by a box with a wrong number before what to type: Save is greyed out then, so the keyboard never comes to it.
    /// </summary>
    internal const string CannotSaveYet = "You cannot save yet.";

    /// <summary>A standard account's save never asks Windows for anything.</summary>
    internal const string StandardSaveHelp = "Saves your changes.";

    private bool _standard, _ownOff;

    /// <summary>
    /// Before the window is shown, for a copy that may not write the person's own choices: they are greyed, and why is said.
    /// </summary>
    internal void WithoutOwnChoices(string why)
    {
        _ownOff = true;
        SayAtTheTop(why);
        Sync();
    }

    private void SayAtTheTop(string why)
    {
        bool alone = AStandardNote.Visibility != Visibility.Visible;
        AStandardNote.Text = alone ? why : AStandardNote.Text + Environment.NewLine + why;
        AStandardNote.Visibility = Visibility.Visible;
        if (!alone) { return; }
        SourceInitialized += (_, _) => LiveRegion.WhenOpened(AStandardNote, heard =>
        {
            if (heard) { LiveRegion.Announce(AStandardNote); }   // the keyboard starts below it
        });
    }

    /// <summary>
    /// Before the window is shown: the sharing choices are read-only, and nothing the helper would refuse is offered. The person's own
    /// choices can still be changed and saved.
    /// </summary>
    internal void ForStandardAccount()
    {
        _standard = true;
        SayAtTheTop(StandardText + Environment.NewLine + SnowflakeSummary.AskAnAdministrator);
        ADeleteLogsRow.Visibility = ACountryButton.Visibility = Visibility.Collapsed;
        ARemoveTitle.Visibility = ARemoveAll.Visibility = Visibility.Collapsed;
        AutomationProperties.SetHelpText(ASave, StandardSaveHelp);
        Sync();
        AReset.Visibility = Visibility.Collapsed;   // it asks for a save this account cannot make
        _form.AfterReset = false;
        FocusManager.SetFocusedElement(this, ATheme);
    }

    internal const string AfterResetText = "Settings were reset. Check the data limit, then press Save.";

    /// <summary>
    /// Said there instead where the settings shown are not the saved ones (<see cref="NotTheSavedOnes"/>): that save sends every one of
    /// them.
    /// </summary>
    internal const string AfterResetUnseenText = "This account cannot see the saved settings. Check these, then press Save to replace them.";

    /// <summary>Said under it while Save waits for the looks at the limits.</summary>
    internal const string SaveWaitsText = "Save works once the limits are read.";

    /// <summary>
    /// How long after the window opens the note is said: a screen reader drops what it is saying as a window comes to the front.
    /// </summary>
    internal static readonly TimeSpan SayResetAfter = TimeSpan.FromMilliseconds(500);

    /// <summary>How long Save waits before the window says why.</summary>
    internal static readonly TimeSpan SayWaitAfter = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Before the window is shown, for the save that sharing waits for after a settings reset: Save counts with nothing changed, because
    /// every setting shown is sent. An account that cannot save them sees the window as it always does.
    /// </summary>
    internal void AfterReset()
    {
        if (_standard) { return; }
        _form.AfterReset = true;
        AResetText.Text = NotTheSavedOnes ? AfterResetUnseenText : AfterResetText;
        AReset.Visibility = ReplacedLeads ? Visibility.Collapsed : Visibility.Visible;
        FocusManager.SetFocusedElement(this, ALimitMonth);
    }

    /// <summary>
    /// True where this account cannot read the saved settings, and the window shows the ones a reset leaves. Set before
    /// <see cref="AfterReset"/>.
    /// </summary>
    internal bool NotTheSavedOnes { get; set; }

    internal bool ResetLeads => AReset.Visibility == Visibility.Visible;

    private (bool On, string Mbit) _speedWas;

    /// <summary>
    /// Reads the speed limit in force once the window is open, or null when it could not be read: Windows can take seconds to answer, and
    /// until then the limit is greyed out. Set before the window is shown; left null, the limit given to the constructor counts.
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
    /// The save after a settings reset sends every setting shown, so it waits until the sharing program and the speed limit were looked at:
    /// else those two switches would be left out with nothing on screen saying so.
    /// </summary>
    private bool SaveWaits => _form.AfterReset && _limitsCome;

    private bool _limitsCome;

    /// <summary>Neither look throws.</summary>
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

    /// <summary>Says nothing: nobody changed the limit.</summary>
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

    /// <summary>In the menu's order.</summary>
    internal static readonly (ThemeChoice Theme, string Words)[] ThemeWords = [(ThemeChoice.SameAsWindows, "Same as Windows"), (ThemeChoice.Light, "Light"), (ThemeChoice.Dark, "Dark")];

    private void ShowTheme(ThemeChoice theme)
    {
        _theme = theme;
        ATheme.Words = ThemeWords.First(t => t.Theme == theme).Words;
    }

    private void TryTheme(ThemeChoice theme)
    {
        ShowTheme(theme);
        _trial.Show(theme);
        PermissionSentenceIsOld();
    }

    /// <summary>A theme put back after a save that failed is the saved one again, and the one on the button stays on show.</summary>
    private void KeepTheme(ThemeChoice theme)
    {
        WriteTheme(theme);
        _trial.Keep(theme);
        _trial.Show(_theme);
    }

    /// <summary>True once this copy was found replaced: nothing in the window can be saved or run then.</summary>
    private bool _replaced;

    /// <summary>
    /// Whether sharing is helping people now, so the question about a removal says anyone moves only then
    /// (<see cref="ConfirmWords.RemoveApp"/>).
    /// </summary>
    internal Func<bool> HelpingNow { get; set; } = () => true;

    /// <summary>
    /// Settings stays open while its own question is: a question left without its owner would never be answered, and the main window would
    /// wait for good.
    /// </summary>
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);
        base.OnClosing(e);
        bool person = _personCloses;
        _personCloses = false;   // asked once for each time they close it
        if (ModalOwner.IsHeld(this)) { e.Cancel = true; return; }
        if (person && HasUnsavedChanges && !Confirm(ConfirmWords.CloseUnsaved)) { e.Cancel = true; }
    }

    /// <summary>
    /// Judged by what Save would send, not by what is typed: a limit switched on and off again, or <c>010</c> for <c>10</c>, asks nothing,
    /// and neither does a reset whose settings were only looked at. An invalid number still asks.
    /// </summary>
    internal bool HasUnsavedChanges => (!_standard && (!ReadFormQuietly() || _form.Edits() is not null)) || _own.Any(o => o.Changed);

    /// <summary>Writes the person's Run entry.</summary>
    internal Action<bool> WriteSignIn { get; init; } = SignInStart.Write;

    internal Action<bool> WriteReleaseChoice { get; init; } = ReleaseChoice.Write;

    /// <summary>Writes the theme and puts it to work.</summary>
    internal Action<ThemeChoice> WriteTheme { get; init; } = WindowChoice.WriteTheme;

    /// <summary>Writes the choice and puts it to work.</summary>
    internal Action<bool> WriteOnTop { get; init; } = WindowChoice.WriteOnTop;

    /// <summary>The title bar's X, Alt+F4 and the window menu's Close all come as the window's "close" command.</summary>
    private IntPtr SeeTitleBarClose(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WmSysCommand = 0x0112;
        const int ScClose = 0xF060;
        if (msg == WmSysCommand && ((int)wParam.ToInt64() & 0xFFF0) == ScClose) { _personCloses = true; }
        return IntPtr.Zero;
    }

    /// <summary>
    /// "Pause on battery" is shown when Windows reports a battery or cannot say. Hiding it changes nothing saved: Save sends it only when
    /// the person changed it.
    /// </summary>
    internal bool BatteryShown
    {
        get => APause.Visibility == Visibility.Visible;
        private set => APause.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Saves these changes through the helper.</summary>
    internal Func<IReadOnlyDictionary<string, JsonElement>, Task<ElevatedOutcome>> RunSave { get; set; }

    /// <summary>What Remove Puddle Jumper will do, or null when this is not the installed copy and there is no button.</summary>
    internal AppUninstallPlan? UninstallPlan
    {
        get => _uninstallPlan;
        set
        {
            _uninstallPlan = value;
            ARemoveTitle.Visibility = ARemoveAll.Visibility = value is null || _standard ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>Starts the app's removal as the plan says and, when that is the installer, ends this program.</summary>
    internal Func<AppUninstallPlan, UninstallStart> StartUninstall { get; set; } = plan =>
    {
        if (TestStartUninstall is { } fake) { return fake(plan); }
        RealPc.Counts.Reached(RealPcSeam.Uninstall);
        UninstallStart result = UninstallStart.Failed;
        string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        // The program ends only when the setup is really going. Windows' list of installed apps opens as the person signed in, even from a
        // copy that kept administrator rights (AsThePerson). The setup does not: its start is told by the process it gives, and a start
        // through the desktop's shell gives none.
        _ = App.EndWith(() => (result = AppUninstall.Start(plan, programData,
            info => info.FileName == AppUninstall.InstalledAppsAddress ? AsThePerson.Start(info) : Process.Start(info))) == UninstallStart.Started);
        return result;
    };

    /// <summary>For every window a test makes; null in the app. The other Test hooks here work the same way.</summary>
    internal static Func<AppUninstallPlan, UninstallStart>? TestStartUninstall { get; set; }

    /// <summary>
    /// False in the app: the Countries card is hidden until it comes back (#249). Its code and tests stay, and those tests set this.
    /// </summary>
    internal static bool ShowCountriesCard { get; set; }

    internal static Func<SnowflakeSettings, CancellationToken, Task<GeoIpReport?>>? TestReadCountries { get; set; }

    /// <summary>Tells the person something in an app window; true when the notice's fix was pressed.</summary>
    internal Func<UninstallNotice, bool> Tell { get; set; }

    /// <summary>Adds or updates the proxy's list of countries through the helper.</summary>
    internal Func<Task<ElevatedOutcome>> RunCountries { get; set; }

    /// <summary>
    /// Whether the sharing program in use is the one that comes with this app. It hashes one file, so never on the window's thread.
    /// </summary>
    internal Func<CancellationToken, Task<SharingProgramState>> ReadSharingProgram { get; set; } = SharingProgramReader.ReadAsync;

    /// <summary>The account the helper is told it acts for.</summary>
    internal Func<string> UserSid { get; set; } = RealPc.UserSid;

    /// <summary>
    /// <paramref name="args"/> and the account the helper acts for: it refuses a change to sharing that this account did not set up.
    /// </summary>
    internal static Dictionary<string, JsonElement> ForThePerson(IReadOnlyDictionary<string, JsonElement> args, string userSid) =>
        new(args) { ["userSid"] = JsonSerializer.SerializeToElement(userSid) };

    /// <summary>
    /// Checks the proxy's country list and whether a newer one is available; null when it could not. It reads about 26 MB, so never on the
    /// window's thread.
    /// </summary>
    internal Func<SnowflakeSettings, CancellationToken, Task<GeoIpReport?>> ReadCountries { get; set; } =
        (settings, cancel) =>
        {
            if (TestReadCountries is { } fake) { return fake(settings, cancel); }
            RealPc.Counts.Reached(RealPcSeam.CountryLists);
            return Task.Run(() => GeoIpCheck.ForThisPcAsync(settings, AppContext.BaseDirectory, cancel), cancel);
        };

    /// <summary>The keyboard starts on the button that changes nothing.</summary>
    internal Func<ConfirmCopy, bool> Confirm { get; set; }

    private static string HelperPath => System.IO.Path.Join(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
}
