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
/// Puddle Jumper's settings. Saving and removing run the elevated helper, behind Windows' permission question. What needs the person's
/// attention is said in a strip above the footer, outside the scrolling part, and announced to a screen reader.
/// </summary>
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

    /// <summary>The theme on its button, not in use until it is saved.</summary>
    private ThemeChoice _theme;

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

    private bool _standard;

    /// <summary>
    /// Before the window is shown: the sharing choices are read-only, and nothing the helper would refuse is offered. The person's own
    /// choices can still be changed and saved.
    /// </summary>
    internal void ForStandardAccount()
    {
        _standard = true;
        AStandardNote.Text = StandardText + Environment.NewLine + SnowflakeSummary.AskAnAdministrator;
        AStandardNote.Visibility = Visibility.Visible;
        ADeleteLogsRow.Visibility = ACountryButton.Visibility = Visibility.Collapsed;
        ARemoveTitle.Visibility = ARemoveAll.Visibility = Visibility.Collapsed;
        AutomationProperties.SetHelpText(ASave, StandardSaveHelp);
        SourceInitialized += (_, _) => LiveRegion.WhenOpened(AStandardNote, heard =>
        {
            if (heard) { LiveRegion.Announce(AStandardNote); }   // the keyboard starts below it
        });
        Sync();
        ShowMetered();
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
        get => APauseRow.Visibility == Visibility.Visible;
        private set
        {
            APauseRow.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            APauseDivider.Visibility = APauseRow.Visibility;
        }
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
        // while logs are kept Puddle Jumper is writing them
        ADeleteLogs.IsEnabled = !_busy && !_replaced && !SaveWaits && AKeepLogs.IsChecked != true;
        ADeleteLogsNote.Visibility = AKeepLogs.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (_standard || _replaced)
        {
            ALimitPeople.IsEnabled = ALimitMonth.IsEnabled = false;
            APause.IsEnabled = AKeepLogs.IsEnabled = false;
            ADeleteLogsNote.Visibility = Visibility.Collapsed;
        }
        // Tab skips the greyed button and its note
        AutomationProperties.SetHelpText(AKeepLogs, ADeleteLogsNote.Visibility == Visibility.Visible ? DeleteLogsNoteText : string.Empty);
        if (_replaced)
        {
            ATheme.IsEnabled = AOnTop.IsEnabled = ASignIn.IsEnabled = ACheckReleases.IsEnabled = AMetered.IsEnabled = false;
            ASave.IsEnabled = ARemoveAll.IsEnabled = ACountryButton.IsEnabled = false;
        }
        AThemeLabel.SetResourceReference(TextBlock.ForegroundProperty, !_replaced ? "Brand.Text" : "Brand.TextDisabled");
        // the box's own words are greyed with it, as a switch's are
        ADayLabel.SetResourceReference(TextBlock.ForegroundProperty, MonthOn ? "Brand.Text" : "Brand.TextDisabled");
        // and so is each box's unit
        APeopleUnit.SetResourceReference(TextBlock.ForegroundProperty, PeopleOn ? "Brand.TextSecondary" : "Brand.TextDisabled");
        AGBUnit.SetResourceReference(TextBlock.ForegroundProperty, MonthOn ? "Brand.TextSecondary" : "Brand.TextDisabled");
        ShowSpeed();
        _ = ShowFieldErrors();   // a switch takes its box's problem with it, or brings one
    }

    /// <summary>An opened note is announced: a screen reader is not looking where it appears.</summary>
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
    /// The daily share, and that sharing stops at it until midnight. The figure is left out while the amount is not a valid number.
    /// </summary>
    private void ShowSpreadNote()
    {
        bool on = ASpread.IsChecked == true && ALimitMonth.IsChecked == true;
        string share = on && TryNumber(AGB.Text, out int gb) && gb is >= 1 and <= 999999 ? SnowflakeSettingsForm.DailyShareText(gb) : string.Empty;
        ASpreadNote.Text = !on ? string.Empty : share.Length == 0 ? SpreadWithoutAmount : $"That is {share}, then it stops until midnight.";
        ASpreadNote.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>For when no amount is typed yet.</summary>
    internal const string SpreadWithoutAmount = "Each day gets 1/30, then it stops until midnight.";

    /// <summary>Behind the "i" of "Check for new versions".</summary>
    internal const string ReleasesNoteText = "Asks GitHub after each start, then about once a day. GitHub sees your internet address.";

    /// <summary>Said while the logs are being kept.</summary>
    internal const string DeleteLogsNoteText = "Turn Keep logs off to delete them.";

    /// <summary>
    /// Many very small messages can go past the limit, and the checks sharing makes for itself are not held
    /// (docs/snowflake-host-design-notes.md).
    /// </summary>
    internal const string SpeedGuideText = "This is only a guide.";

    /// <summary>Windows' own word, with the case most people meet.</summary>
    internal const string MeteredHelp = "Pauses when Windows calls the connection metered. For a phone's hotspot, set that in Windows' Wi-Fi settings.";

    /// <summary>For when Windows gave the proxy no answer, as on Windows 10 before version 2004.</summary>
    internal const string MeteredUnknownText = "Windows cannot tell if this connection has limited data, so this does nothing.";

    /// <summary>For when the sharing program is not known to support the switch and no button here would fix that.</summary>
    internal const string MeteredUnavailableText = "Not available right now.";

    /// <summary>
    /// For when another sharing program is in place: the next Start sharing puts the right one there
    /// (<see cref="ProxyStatus.NoteProgram"/>).
    /// </summary>
    internal const string MeteredFirstText = "Works after the next Start sharing.";

    private ConnectionCost _cost = ConnectionCost.NotReported;

    /// <summary>A note shows only when Windows could not tell. The proxy asks it only while the saved choice is on.</summary>
    internal void ShowCost(ConnectionCost cost)
    {
        _cost = cost;
        ShowMetered();
    }

    /// <summary>
    /// Why the choices that need this version's sharing program cannot be used now. Empty when they can, when the program was not looked at
    /// yet, or for an account that changes none of them: no note names a button this account does not have.
    /// </summary>
    private string ProgramNote => _standard || !_sharingLooked || ProgramKnowsThem ? string.Empty
        : _sharing is SharingProgramState.UpdateReady or SharingProgramState.Different or SharingProgramState.NeedsRepair && !ReplacedLeads ? MeteredFirstText : MeteredUnavailableText;

    /// <summary>Only the program that comes with this version knows the metered choice and the speed limit.</summary>
    private bool ProgramKnowsThem => _sharing is SharingProgramState.UpToDate;

    private bool SpeedUsable => _speedKnown && ProgramKnowsThem;

    /// <summary>
    /// An earlier sharing program refuses a settings file with this line, as with the metered one (<see cref="ShowMetered"/>). Also greyed
    /// out when the limit in force could not be read.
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
        ASpeedGuide.Visibility = usable && ALimitSpeed.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetHelpText(ALimitSpeed, note.Length > 0 ? SpeedGuideText + " " + note : SpeedGuideText);
        AutomationProperties.SetHelpText(ASpeedInfo, note);   // Tab skips the greyed switch and lands on its "i"
    }

    /// <summary>
    /// An earlier sharing program refuses a settings file with this line. Once the program has been checked, a greyed-out switch says why.
    /// </summary>
    private void ShowMetered()
    {
        bool usable = ProgramKnowsThem;
        AMetered.IsEnabled = usable && !_standard && !_replaced;
        string note = ProgramNote is { Length: > 0 } why ? why : !_standard && _cost == ConnectionCost.Unknown ? MeteredUnknownText : string.Empty;
        AMeteredNote.Text = note;
        AMeteredNote.Visibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetHelpText(AMetered, note.Length > 0 ? MeteredHelp + " " + note : MeteredHelp);
        AutomationProperties.SetHelpText(AMeteredInfo, !usable ? note : string.Empty);   // as for the speed limit
    }

    /// <summary>For when Windows' speed rule could not be read.</summary>
    internal const string SpeedUnknownText = "Could not read the speed limit. Close and reopen Settings.";

    /// <summary>Reads the form without a message or moving the keyboard; false when a number is not one.</summary>
    private bool ReadFormQuietly()
    {
        _form.LimitPeople = ALimitPeople.IsChecked == true;
        _form.LimitMonth = ALimitMonth.IsChecked == true;
        _form.SpreadMonth = ASpread.IsChecked == true;
        _form.PauseOnBattery = APause.IsChecked == true;
        _form.PauseOnMetered = AMetered.IsChecked == true;
        _form.KeepLogs = AKeepLogs.IsChecked == true;
        _form.DeleteKept = false;   // a yes to deleting the logs is for one save only
        // Save must not send a speed the program in place would refuse.
        _form.LimitSpeed = SpeedUsable ? ALimitSpeed.IsChecked == true : _speedWas.On;
        bool speedOk = TryNumber(SpeedUsable ? ASpeed.Text : _speedWas.Mbit, out int speed);
        _form.SpeedMbit = speedOk ? speed : 0;
        _form.SendsMetered = ProgramKnowsThem;
        _form.SendsSpeed = SpeedUsable;
        // A number that is not one is a problem only where it matters.
        bool peopleOk = TryNumber(APeople.Text, out int people);
        bool gbOk = TryNumber(AGB.Text, out int gb);
        bool dayOk = TryNumber(ADay.Text, out int day);
        _form.People = peopleOk ? people : 0;
        _form.MonthGB = gbOk ? gb : 0;
        _form.MonthStartsOnDay = !_form.LimitMonth ? _originalDay : dayOk ? day : 0;
        return _form.Problem is null;
    }

    /// <summary>Reads the form; false, with the problem shown, when a number is not one.</summary>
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
            _ = box.Focus();
            box.SelectAll();
        }
        else { Say(problem, isProblem: false); }   // no box is the cause: a hint, not a fault
        return false;
    }

    /// <summary>True while a number box has its problem said under it. Save is off then.</summary>
    private bool _invalid;

    /// <summary>
    /// Says what is wrong with each number under its box and keeps Save off until all are mended. A problem in no box that can be changed
    /// leaves them clean: Save says that one in the strip. A sentence is announced when it changes; with <paramref name="announce"/> the
    /// first is announced again.
    /// </summary>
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
            // shown before it is said: a screen reader does not see a hidden line
            row.Visibility = here ? Visibility.Visible : Visibility.Collapsed;
            if (opening && box.IsKeyboardFocusWithin)
            {
                row.UpdateLayout();
                row.BringIntoView();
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
    /// Says a sentence in the strip above the footer and announces it, even when repeated. A problem gets a diamond and the danger colour,
    /// a note a ring: never colour alone.
    /// </summary>
    internal void Say(string sentence, bool isProblem)
    {
        AMark.Level = isProblem ? SummaryLevel.Problem : SummaryLevel.Paused;
        AProblem.SetResourceReference(Control.ForegroundProperty, isProblem ? "Brand.DangerText" : "Brand.Text");
        AProblem.Visibility = Visibility.Visible;   // shown before it is said, as above
        AStrips.ScrollToTop();   // the newest message is first in the strip
        LiveRegion.Say(AProblem, sentence, always: true);
        KeepTheKeyboardInView();
    }

    /// <summary>Moves the keyboard to the message when scrolling to the top pushed the strip button it was on out of sight.</summary>
    private void KeepTheKeyboardInView()
    {
        if (Keyboard.FocusedElement is not FrameworkElement focused || !focused.IsDescendantOf(AStrips) || ReferenceEquals(focused, AProblem)) { return; }
        UpdateLayout();
        Rect viewport = new(0, 0, AStrips.ViewportWidth, AStrips.ViewportHeight);
        Rect box = focused.TransformToAncestor(AStrips).TransformBounds(new Rect(focused.RenderSize));
        // measured inside the strip's scrolled content: the strip's own coordinates are the viewport's
        if (box.Top < viewport.Top - 0.5 || box.Bottom > viewport.Bottom + 0.5) { _ = AProblem.Focus(); }
    }

    private void ClearStatus()
    {
        StopPermissionTimer();
        AProblem.Visibility = Visibility.Collapsed;
        AProblem.Text = string.Empty;
    }

    /// <summary>Said when Windows' permission prompt is declined or could not be shown.</summary>
    internal const string PermissionNotGiven = "Windows did not get your permission, so nothing was changed.";

    /// <summary>The sentence stays this long whatever is edited, so a screen reader has time to fetch it.</summary>
    internal static readonly TimeSpan PermissionSentenceHold = TimeSpan.FromSeconds(3);

    internal Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.Now;

    private DateTimeOffset _permissionSaid = DateTimeOffset.MinValue;

    /// <summary>
    /// An edit clears the "permission not given" sentence, or, inside <see cref="PermissionSentenceHold"/>, clears it when that ends. Other
    /// sentences stay.
    /// </summary>
    private void PermissionSentenceIsOld()
    {
        if (_permissionSaid == DateTimeOffset.MinValue) { return; }
        // something else is being said now
        if (!string.Equals(AProblem.Text, PermissionNotGiven, StringComparison.Ordinal)) { _permissionSaid = DateTimeOffset.MinValue; StopPermissionTimer(); return; }
        TimeSpan left = PermissionSentenceHold - (Clock() - _permissionSaid);
        if (left > TimeSpan.Zero) { ClearPermissionSentenceIn(left); return; }
        _permissionSaid = DateTimeOffset.MinValue;
        ClearStatus();
    }

    private System.Windows.Threading.DispatcherTimer? _permissionTimer;

    /// <summary>Only if nothing has replaced or cleared the sentence by then.</summary>
    private void ClearPermissionSentenceIn(TimeSpan left)
    {
        if (_permissionTimer is not null) { return; }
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

    /// <summary>Why a helper run did not finish. The progress window says it too, but is gone once closed.</summary>
    private void SayNotDone(ElevatedOutcome outcome)
    {
        if (outcome.Declined)
        {
            StopPermissionTimer();   // it was for the sentence said before
            Say(PermissionNotGiven, isProblem: false);
            _permissionSaid = Clock();
        }
        else { Say(ElevatedProgressModel.FailureLine(outcome.Result), isProblem: true); }
    }

    /// <summary>Tells whether an upgrade replaced this copy while it was open.</summary>
    internal IProgramReplaced ProgramCheck { get; set; } = ThisProgram.Check;

    /// <summary>Opens the installed copy and ends this one.</summary>
    internal Action OpenNewVersion { get; set; } = UpdatedWhileOpen.OpenNew;

    internal const string UpdatedWhileOpenText = UpdatedWhileOpen.Sentence;

    /// <summary>
    /// When this copy was replaced, everything that changes or runs something is turned off and the keyboard goes to the notice's button.
    /// </summary>
    internal void ShowUpdatedWhileOpen(bool replaced)
    {
        AStale.Visibility = replaced ? Visibility.Visible : Visibility.Collapsed;   // shown before it is said, as the problem is
        if (!replaced) { return; }
        _replaced = true;
        AReset.Visibility = Visibility.Collapsed;
        Sync();   // greyed out: what is changed here cannot be saved
        // an earlier message is about a change that can no longer be made; one about a save still under way stays
        if (!_busy) { ClearStatus(); }
        DressButtons();
        ShowMetered();
        LiveRegion.Say(AStaleText, UpdatedWhileOpen.Sentence, always: true);
        UpdateLayout();   // a button is laid out before it can take the keyboard
        _ = AOpenNew.Focus();   // the box a person was typing in is off now too
    }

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

    /// <summary>True when this copy was replaced: nothing is started, because the change would fail and say the wrong thing.</summary>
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

    /// <summary>The limited-data and speed switches work only with the sharing program that comes with this version.</summary>
    internal async Task CheckSharingAsync()
    {
        SharingProgramState state;
        try { state = await ReadSharingProgram(_closed); }
        catch (OperationCanceledException) { return; }
        catch (Exception e) when (e is not OutOfMemoryException) { state = SharingProgramState.Unknown; }
        if (_closed.IsCancellationRequested) { return; }
        _sharing = state;
        _sharingLooked = true;
        ShowMetered();
        ShowSpeed();
    }

    /// <summary>
    /// The most of the window's maximum height the messages above the footer take before they scroll, so the choices keep room.
    /// </summary>
    internal const double StripsShare = 0.4;

    private void LimitStrips() => AStrips.MaxHeight = double.IsInfinity(MaxHeight) ? double.PositiveInfinity : Math.Max(96, MaxHeight * StripsShare);

    /// <summary>
    /// One main button in the window (<c>DESIGN_SYSTEM.md</c> section 5): Open the new version once this copy was replaced, else Save.
    /// </summary>
    private void DressButtons()
    {
        ActionButton.Dress(ASave, removes: false, givesWay: ReplacedLeads);
        ActionButton.Lead(AOpenNew, ReplacedLeads);
    }

    internal bool ReplacedLeads => AStale.Visibility == Visibility.Visible;

    /// <summary>Until the sharing program was looked at, nothing is said about it.</summary>
    private bool _sharingLooked;

    private static bool TryNumber(string text, out int value) =>
        int.TryParse(text.Trim(), NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out value);

    /// <param name="deleteKept">The logs kept so far are deleted too, once the person says yes.</param>
    private async Task SaveAsync(bool deleteKept = false)
    {
        if (_busy || SaveWaits || (!_standard && !ReadForm())) { return; }   // a standard account saves only its own choices
        // nothing to change, nothing to stop for
        if ((deleteKept || _form.Changes() is not null) && await StopIfReplacedAsync()) { return; }
        if (!_standard && !ReadForm()) { return; }   // the boxes could be changed during that look
        _form.DeleteKept = false;
        if (deleteKept)
        {
            // The question says that other changes are saved too. Turning logs off does not count: that is why the button is there.
            bool saveOthers = _form.AfterReset || _own.Any(o => o.Changed) || (_form.Edits() is { } pending && pending.Keys.Any(k => k != "keepLogs"));
            if (!Confirm(ConfirmWords.DeleteLogs(ConfirmWords.KeepThem, savesOthers: saveOthers))) { return; }
            _form.DeleteKept = true;
        }
        else if (_form.TurnsLogsOff)
        {
            // Asked before the logs: that question says turning logs off is saved either way, so no later "no" may stop the save.
            if (!AgreesToWarning()) { return; }
            // "no" keeps them, and the save still turns logs off
            _form.DeleteKept = Confirm(ConfirmWords.DeleteLogs(ConfirmWords.KeepWhatIsThere, turnsOff: true));
        }
        IReadOnlyDictionary<string, JsonElement>? changes = _form.Changes();
        if (changes is not null && (deleteKept || !_form.TurnsLogsOff) && !AgreesToWarning()) { return; }
        // The person's own choices need no permission, so they go first. If one is refused, the rest stop and those just saved are put
        // back.
        List<OwnChoice> written = [];
        foreach (OwnChoice own in _own.Where(o => o.Changed).ToList())
        {
            if (own.Save()) { written.Add(own); continue; }
            Say(OwnChoice.PutBack(written) ?? OwnChoice.Refused(own.Name), isProblem: true);
            return;
        }
        if (changes is null)
        {
            Close();
            return;
        }
        await RunBusyAsync(async () =>
        {
            ElevatedOutcome outcome = await AskHelper(() => RunSave(changes));
            if (outcome.Result.Done)
            {
                AReset.Visibility = Visibility.Collapsed;   // it asked for this save
                CloseAfterProgress();
                return;
            }
            _form.SendsAlways |= !outcome.Result.Undone && !outcome.Declined;
            string? left = OwnChoice.PutBack(written);   // the window says nothing was changed, so this must be true of them too
            SayNotDone(outcome);
            if (left is not null) { Say(left, isProblem: true); }   // Windows would not even put them back
        }, failed: () =>
        {
            if (OwnChoice.PutBack(written) is { } left) { Say(left, isProblem: true); }
        }, leftIfFailedThrows: () => OwnChoice.OnlySaved([.. written.Where(o => o.StaysSaved).Select(o => o.Name)]));
    }

    /// <summary>True when the save does nothing to the people being helped now, or the person says to save it.</summary>
    private bool AgreesToWarning() => _form.Warning is not { } warning || Confirm(ConfirmWords.SaveDisconnects(warning, ConfirmWords.DoNotSave));

    /// <summary>
    /// The app's own uninstall removes everything, sharing included, behind one permission prompt. It asks nothing more, so it starts only
    /// on the person's yes; Windows' list of installed apps, opened where that program is not found, asks for itself. If neither can be
    /// started, the person is told how to finish.
    /// </summary>
    private async Task RemoveAllAsync()
    {
        if (_busy || UninstallPlan is not { } plan || await StopIfReplacedAsync()) { return; }
        if (plan.Kind == UninstallKind.Package && !Confirm(ConfirmWords.RemoveApp(HelpingNow()))) { return; }
        UninstallStart result;
        try { result = StartUninstall(plan); }
        catch (Exception) { result = UninstallStart.Failed; }
        switch (result)
        {
            case UninstallStart.OpenedInstalledApps: _ = Tell(AppUninstall.PressUninstall); break;
            case UninstallStart.Failed:
                // The fix opens Windows' list of installed apps, so it is not offered when that is what failed.
                UninstallNotice said = plan.Kind == UninstallKind.InstalledAppsPage ? AppUninstall.ListDidNotOpen : AppUninstall.CouldNotStart;
                try
                {
                    if (Tell(said)) { _ = StartUninstall(new AppUninstallPlan(UninstallKind.InstalledAppsPage, null)); }
                }
                catch (Exception) { }   // the notice has said the way there
                break;
            case UninstallStart.Started: break;
        }
    }

    /// <summary>Shows whether country counts are on, why not, and a button when one helps.</summary>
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
            return;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            report = null;   // the window then says it could not look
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
            ACountryText.Text = CountriesNotCheckedNote;
            ACountryButton.Content = CheckAgain;
            AutomationProperties.SetName(ACountryButton, CheckAgain);
            AutomationProperties.SetHelpText(ACountryButton, string.Empty);   // this button asks for no permission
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
        ACountryReason.Visibility = reason.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (reason.Length == 0 || !_countriesShown) { ACountryReason.Text = reason; }   // the first reading is read with the window
        else { LiveRegion.Say(ACountryReason, reason); }   // shown before it is said
        // the one control in the row that the keyboard reaches says why too
        AutomationProperties.SetHelpText(ACountryInfo, reason);
        ACountryButton.IsEnabled = !_busy && !_replaced;
        _countriesShown = true;
    }

    /// <summary>
    /// Why counts are off or may be old. Empty while they are on and current, or off only because the list is missing and a button adds it.
    /// </summary>
    internal static string CountryReason(GeoIpReport? report) => report switch
    {
        // the row above already says it is not counting
        { State: GeoIpState.NotThere, Fixable: false } => "There is no list of countries on this PC.",
        { State: GeoIpState.Unreadable } => "The list of countries could not be read.",
        { State: GeoIpState.Old } => "The list of countries may be out of date.",
        _ => string.Empty,
    };

    /// <summary>The country row's line. It states a fact: nothing in Settings turns counting on or off.</summary>
    internal string CountryHeadline => AutomationProperties.GetName(ACountryState);

    internal const string CheckingCountries = "Checking the list of countries…";

    internal const string CheckAgain = "Check again";

    internal const string CountriesNotChecked = "Could not check the list of countries.";

    /// <summary>For after a failed check. The line under the row says what to do.</summary>
    internal const string CountriesNotCheckedNote = GeoIpReport.WhatItIsFor;

    private void SayCountryState(string line)
    {
        AutomationProperties.SetName(ACountryState, line);
        if (_countriesShown) { LiveRegion.Say(ACountryState, line); }
        else { ACountryState.Text = line; }
    }

    /// <summary>What is received is the same data on its other side, so it is held too.</summary>
    internal const string SpeedNoteText = "Limits what Puddle Jumper sends.";

    /// <summary>
    /// Keep this as true as the code. With logs off, the proxy's log and crash record stop being written and the helper writes no support
    /// log for the runs that follow. The proxy's totals, which the monthly limit counts from, are kept either way: the README says so.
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
            // the helper writes both lists into the settings file when they were not named
            _settings = _settings with { GeoIP = true, GeoIPv6 = true };
            await LoadCountriesAsync();
        });
    }

    /// <summary>Told how each run of the helper ended: the main window's Start sharing puts right what Save cannot.</summary>
    internal Action<ElevatedResult> HelperEnded { get; set; } = _ => { };

    /// <summary>What can truthfully be said if something throws now; null once the helper has answered.</summary>
    private ElevatedResult? _ifThrown;

    private async Task<ElevatedOutcome> AskHelper(Func<Task<ElevatedOutcome>> ask)
    {
        _ifThrown = new ElevatedResult(false, ElevatedFlow.DidNotFinish, Undone: false);
        ElevatedOutcome outcome = await ask();
        _ifThrown = null;
        HelperEnded(outcome.Result);
        return outcome;
    }

    /// <summary>The progress window says how the run ended, so Settings stays until that one is closed.</summary>
    private void CloseAfterProgress() => RefusalFixes.AfterProgress(this, () => { if (!_closed.IsCancellationRequested) { Close(); } });

    /// <param name="failed">Puts things back when <paramref name="work"/> throws.</param>
    /// <param name="leftIfFailedThrows">When <paramref name="failed"/> throws too: which of the person's own choices stay as saved, or
    /// null.</param>
    private async Task RunBusyAsync(Func<Task> work, Action? failed = null, Func<string?>? leftIfFailedThrows = null)
    {
        _busy = true;
        _ifThrown = new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true);
        IInputElement? had = FocusManager.GetFocusedElement(this);   // a disabled button loses the keyboard
        ASave.IsEnabled = ARemoveAll.IsEnabled = ACountryButton.IsEnabled = ADeleteLogs.IsEnabled = false;
        // a change that is starting is not dropped by a press meant for one that is done; the title bar still closes the window
        AClose.IsEnabled = false;
        ClearStatus();
        try { await work(); }
        catch (OperationCanceledException)
        {
            // the window was closed while it worked
        }
        catch (Exception)
        {
            // Nothing about the failure is said or kept.
            if (!_closed.IsCancellationRequested && _ifThrown is { } result)
            {
                SayNotDone(new ElevatedOutcome(result, Declined: false));
                try { failed?.Invoke(); }
                catch (Exception)
                {
                    // say only those still as saved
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
                Sync();
                // The button that was pressed, Save when that one is gone, or the new version's button.
                RefusalFixes.FocusAfterProgress(this, () => had is UIElement { IsVisible: true, IsEnabled: true } element ? element : _replaced ? AOpenNew : ASave);
            }
        }
    }
}
