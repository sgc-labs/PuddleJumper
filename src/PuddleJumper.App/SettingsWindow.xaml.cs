// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// The proxy's settings, as plain choices (issue #171): how many people at once, a monthly limit, battery; and removing the proxy.
/// Saving and removing go through the elevated helper (Windows asks for permission first), with the progress window up.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly SnowflakeSettingsForm _form;
    private readonly CancellationToken _closed;
    private bool _busy;
    private readonly bool _speedKnown;
    private SnowflakeSettings _settings;
    private GeoIpReport? _report;
    private readonly int _originalDay;
    private AppUninstallPlan? _uninstallPlan;

    /// <summary>Creates the window on the settings now in use.</summary>
    /// <param name="current">The settings the proxy uses now.</param>
    public SettingsWindow(SnowflakeSettings current, int? speedMbit = 0)
    {
        ArgumentNullException.ThrowIfNull(current);
        _settings = current;
        _form = new SnowflakeSettingsForm(current, speedMbit ?? 0);
        _originalDay = _form.MonthStartsOnDay;
        _speedKnown = speedMbit is not null;
        InitializeComponent();
        Confirm = (sentence, yes, no) => ConfirmWindow.Ask(this, sentence, yes, no);
        Tell = sentence => ConfirmWindow.Tell(this, sentence);
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "Settings, scrolling");
        AutomationProperties.SetHelpText(APeople, "A whole number from 1 to 200.");
        AutomationProperties.SetHelpText(AGB, "A whole number of gigabytes, from 1 up. 1 GB is 1,000,000,000 bytes, and what is sent and what is received count together.");
        AutomationProperties.SetHelpText(ADay, "A day of the month from 1 to 28.");
        AutomationProperties.SetHelpText(ASpeed, "A whole number of megabits a second, from 1 to " + SnowflakeProxy.MostMbit.ToString(CultureInfo.CurrentCulture) + ".");
        CancellationTokenSource cancel = new();
        _closed = cancel.Token;
        ALimitPeople.IsChecked = _form.LimitPeople;
        APeople.Text = _form.People.ToString(CultureInfo.CurrentCulture);
        ALimitMonth.IsChecked = _form.LimitMonth;
        AGB.Text = _form.MonthGB.ToString(CultureInfo.CurrentCulture);
        ADay.Text = _form.MonthStartsOnDay.ToString(CultureInfo.CurrentCulture);
        ASpread.IsChecked = _form.SpreadMonth;
        ALimitSpeed.IsChecked = _form.LimitSpeed;
        ASpeed.Text = _form.SpeedMbit.ToString(CultureInfo.CurrentCulture);
        APause.IsChecked = _form.PauseOnBattery;
        AKeepLogs.IsChecked = _form.KeepLogs;
        ALogsNote.Text = LogsNoteText;
        ALimitPeople.Click += (_, _) => Sync();
        AKeepLogs.Click += (_, _) => Sync();
        ADeleteLogs.Click += async (_, _) => await SaveAsync(deleteKept: true);
        ALimitMonth.Click += (_, _) => Sync();
        ASpread.Click += (_, _) => Sync();
        AGB.TextChanged += (_, _) => ShowSpreadNote();
        ALimitSpeed.Click += (_, _) => Sync();
        ASave.Click += async (_, _) => await SaveAsync();
        ARemove.Click += async (_, _) => await RemoveAsync();
        ARemoveAll.Click += async (_, _) => await RemoveAllAsync();
        UninstallPlan = AppUninstall.PlanForThisCopy();   // only the installed copy has an app to remove
        ACountryButton.Click += async (_, _) => await UpdateCountriesAsync();
        Loaded += async (_, _) => await LoadCountriesAsync();
        Closed += (_, _) =>
        {
            cancel.Cancel();
            cancel.Dispose();
        };
        Sync();
        RunSave = changes => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeSettingsChange.OperationName, changes, _closed);
        RunRemove = () => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeRemove.OperationName, new Dictionary<string, JsonElement>(), _closed);
        RunCountries = () => RefusalFixes.RunWithProgress(this, HelperPath, SnowflakeGeoIpUpdate.OperationName, new Dictionary<string, JsonElement>(), _closed);
    }

    /// <summary>True once the proxy was removed from this PC through this window.</summary>
    public bool Removed { get; private set; }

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
        UninstallStart result = UninstallStart.Failed;
        string system = Environment.SystemDirectory;
        // the program ends only when the installer is really going; the person's words for the other results are said by the window
        _ = App.EndWith(() => (result = AppUninstall.Start(plan, system, Process.Start)) == UninstallStart.Started);
        return result;
    };

    /// <summary>Tells the person something in an app window with one button; a test swaps it.</summary>
    internal Action<string> Tell { get; set; }

    /// <summary>Adds or updates the proxy's list of countries through the helper; a test swaps it for one that touches nothing.</summary>
    internal Func<Task<ElevatedOutcome>> RunCountries { get; set; }

    /// <summary>
    /// Looks at the proxy's list of countries and at whether a newer one can be had, off the window's thread (it reads about 26 MB to be sure
    /// of the app's own copy); null when it could not be looked at. A test swaps it.
    /// </summary>
    internal Func<SnowflakeSettings, CancellationToken, Task<GeoIpReport?>> ReadCountries { get; set; } =
        (settings, cancel) => Task.Run(() => GeoIpCheck.ForThisPcAsync(settings, AppContext.BaseDirectory, cancel), cancel);

    /// <summary>Asks the person a yes-or-no question in an app window (a sentence, what the button that goes ahead says, what the other says; the keyboard is on the other); a test swaps it.</summary>
    internal Func<string, string, string, bool> Confirm { get; set; }

    private static string HelperPath => System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");

    private void Sync()
    {
        APeople.IsEnabled = ALimitPeople.IsChecked == true;
        AGB.IsEnabled = ALimitMonth.IsChecked == true;
        ADay.IsEnabled = ALimitMonth.IsChecked == true;
        ASpread.IsEnabled = ALimitMonth.IsChecked == true;
        ShowSpreadNote();
        ASpeed.IsEnabled = _speedKnown && ALimitSpeed.IsChecked == true;
        ALimitSpeed.IsEnabled = _speedKnown;
        ADeleteLogs.IsEnabled = !_busy && AKeepLogs.IsChecked != true;   // deleting is for logs that are off: while they are kept the proxy is writing them
        ASpeedNote.Text = _speedKnown ? SpeedNoteText : "Its speed limit could not be read just now, so it cannot be changed. Close this window and try again.";
    }

    /// <summary>
    /// Says what a day's share is while "Spread it across the month" is ticked and a monthly amount is typed (it follows the typing); nothing
    /// otherwise. The amount in the box may be anything the person is half-way through typing, so a number that is not one says nothing.
    /// </summary>
    private void ShowSpreadNote()
    {
        string share = ASpread.IsChecked == true && ALimitMonth.IsChecked == true && TryNumber(AGB.Text, out int gb) && gb is >= 1 and <= 999999
            ? SnowflakeSettingsForm.DailyShareText(gb) : string.Empty;
        ASpreadNote.Text = share.Length == 0 ? string.Empty : $"That is {share}. Once it has used that, it stops until midnight.";
        ASpreadNote.Visibility = share.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>Takes what is typed into the form; false (with the problem shown) when a number is not one.</summary>
    private bool ReadForm()
    {
        _form.LimitPeople = ALimitPeople.IsChecked == true;
        _form.LimitMonth = ALimitMonth.IsChecked == true;
        _form.SpreadMonth = ASpread.IsChecked == true;
        _form.PauseOnBattery = APause.IsChecked == true;
        _form.LimitSpeed = ALimitSpeed.IsChecked == true;
        _form.KeepLogs = AKeepLogs.IsChecked == true;
        bool speedOk = TryNumber(ASpeed.Text, out int speed);
        _form.SpeedMbit = speedOk ? speed : 0;
        // A box that is switched off keeps its number; a number that is not a number is a problem only where it matters.
        bool peopleOk = TryNumber(APeople.Text, out int people);
        bool gbOk = TryNumber(AGB.Text, out int gb);
        bool dayOk = TryNumber(ADay.Text, out int day);
        _form.People = peopleOk ? people : 0;
        _form.MonthGB = gbOk ? gb : 0;
        // The day only matters while the monthly limit is on; with it off the box is greyed out, so what is in it cannot be a problem.
        _form.MonthStartsOnDay = !_form.LimitMonth ? _originalDay : dayOk ? day : 0;
        string? problem = _form.Problem;
        if (problem is null)
        {
            AProblem.Visibility = Visibility.Collapsed;
            AProblem.Text = string.Empty;
            return true;
        }
        AProblem.Visibility = Visibility.Visible;   // shown before it is said: a hidden line is not in what a screen reader sees
        LiveRegion.Say(AProblem, problem, always: true);   // again, if the same thing is wrong again
        if (OffendingBox(problem) is { } box)
        {
            _ = box.Focus();   // the keyboard goes to the number to fix, with what is in it selected to type over
            box.SelectAll();
        }
        return false;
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
        if (_busy || !ReadForm()) { return; }
        _form.DeleteKept = false;
        if (deleteKept)
        {
            if (!Confirm(DeleteLogsQuestion, "Delete them", "Keep them")) { return; }
            _form.DeleteKept = true;
        }
        else if (_form.TurnsLogsOff)
        {
            _form.DeleteKept = Confirm(DeleteLogsQuestion, "Delete them", "Keep what is there");   // "no" keeps them, as the person had them: the save still goes ahead
        }
        IReadOnlyDictionary<string, JsonElement>? changes = _form.Changes();
        if (changes is null)
        {
            Close();   // nothing differs: nothing to do
            return;
        }
        if (_form.Warning is { } warning && !Confirm(warning, "Save the change", "Do not save")) { return; }
        await RunBusyAsync(async () =>
        {
            ElevatedOutcome outcome = await RunSave(changes);
            if (outcome.Result.Done) { Close(); }
        });
    }

    private async Task RemoveAsync()
    {
        if (_busy) { return; }
        if (!Confirm(RemoveQuestion, "Remove sharing", "Keep it")) { return; }
        await RunBusyAsync(async () =>
        {
            ElevatedOutcome outcome = await RunRemove();
            if (outcome.Result.Done)
            {
                Removed = true;
                Close();
            }
        });
    }

    /// <summary>
    /// Removes the proxy as Remove does and then the app: nothing is done without the person's yes, the app is only touched once the proxy is gone,
    /// and when the removal of the app cannot be started they are told what is left and how to finish it.
    /// </summary>
    private async Task RemoveAllAsync()
    {
        if (_busy || UninstallPlan is not { } plan) { return; }
        if (!Confirm(AppUninstall.Question(plan), AppUninstall.YesLabel, AppUninstall.NoLabel)) { return; }
        await RunBusyAsync(async () =>
        {
            ElevatedOutcome outcome = await RunRemove();
            if (!outcome.Result.Done) { return; }   // the progress window has said why; the app stays
            Removed = true;
            UninstallStart result = StartUninstall(plan);
            switch (result)
            {
                case UninstallStart.OpenedInstalledApps: Tell(AppUninstall.PressUninstall); break;
                case UninstallStart.Declined: Tell(AppUninstall.Declined); break;
                case UninstallStart.Failed: Tell(AppUninstall.CouldNotStart); break;
                case UninstallStart.Started: break;   // the program ends with it
            }
            Close();
        });
    }

    /// <summary>Looks at the country lists and shows what it found: whether country counts are on, why, and a button when one helps.</summary>
    internal async Task LoadCountriesAsync()
    {
        GeoIpReport? report;
        ACountryHeadline.Text = "Checking country counts…";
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
            ACountryHeadline.Text = "Country counts could not be checked just now";
            ACountryText.Text = "Close this window and open it again to try once more.";
            ACountryButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            ACountryHeadline.Text = report.Headline;
            ACountryText.Text = report.Sentence;
            ACountryButton.Content = report.ButtonText;
            ACountryButton.Visibility = report.Fixable ? Visibility.Visible : Visibility.Collapsed;
        }
        ACountryText.Visibility = Visibility.Visible;
        ACountryNote.Text = CountsNotShown;
        ACountryNote.Visibility = report is { CountsOn: true } ? Visibility.Visible : Visibility.Collapsed;   // nothing to say about counts that are off
        ACountryButton.IsEnabled = !_busy;
    }

    /// <summary>Said while counts are on: the proxy keeps them, and Puddle Jumper has no place to show them yet (they are on the proxy's own status page on this PC).</summary>
    internal const string CountsNotShown = "Puddle Jumper does not show these counts yet.";

    /// <summary>
    /// What the speed limit is, in plain words: what a megabit is, that it is a Windows rule for the proxy's own program (so the rest of the
    /// internet is not slowed), and that whether it holds everything the proxy sends was not measured (issue #125).
    /// </summary>
    internal const string SpeedNoteText = "A megabit a second is a million bits a second: 8 of them is about 1 megabyte a second. The limit is a Windows rule for Puddle Jumper's own program, so the rest of your internet is not slowed. We have not yet measured whether it holds everything Puddle Jumper sends, so treat it as a guide.";

    /// <summary>
    /// What the logs are, what is lost with them off and what is not (issue #202). Said only as true as the code: the proxy's log and its record of crashes
    /// stop being written (the proxy's settings file says so), the helper writes no support log for the runs that follow, and the proxy's totals, which the
    /// monthly limit counts from, are kept either way.
    /// </summary>
    internal const string LogsNoteText = "Logs are short notes for working out why something went wrong: Puddle Jumper's own log and its record of crashes, and a note of what it did each time Windows asked for your permission. With this off, none are written. Puddle Jumper still helps people, its totals still add up and your limits still work. What you lose is a record to look at if something goes wrong, so the support report in About will have nothing new in it.";

    /// <summary>What is asked before the logs kept so far are deleted: what goes, what stays, that it cannot be undone and that Windows asks next.</summary>
    internal const string DeleteLogsQuestion = "Delete the logs kept so far? Puddle Jumper's log and its record of crashes, and its note of what it did, are deleted for good. The totals are not. Windows asks for your permission with the save.";

    /// <summary>What Remove asks before it goes ahead: what is deleted, who else it affects and that Windows asks next.</summary>
    internal const string RemoveQuestion = "Remove sharing from this PC, but keep Puddle Jumper? It stops helping people, anyone it is helping is disconnected, and its files and its totals are deleted. If the Midway app set up the sharing, it is removed for Midway too. You can set it up again later. Windows asks for your permission next.";

    private async Task UpdateCountriesAsync()
    {
        if (_busy || _report is not { Fixable: true } report) { return; }
        string sentence = $"{report.ButtonText}? If Puddle Jumper is sharing, it stops for a moment and starts again to use the new list, so anyone it is helping at that moment is disconnected.";
        if (!Confirm(sentence, "Continue", "Not now")) { return; }
        await RunBusyAsync(async () =>
        {
            ElevatedOutcome outcome = await RunCountries();
            if (!outcome.Result.Done) { return; }
            // a finished run leaves the settings file naming both lists (the helper writes them when they were not named)
            _settings = _settings with { GeoIP = true, GeoIPv6 = true };
            await LoadCountriesAsync();
        });
    }

    private async Task RunBusyAsync(Func<Task> work)
    {
        _busy = true;
        IInputElement? had = FocusManager.GetFocusedElement(this);   // a disabled button loses the keyboard; it is given back after
        ASave.IsEnabled = ARemove.IsEnabled = ARemoveAll.IsEnabled = ACountryButton.IsEnabled = ADeleteLogs.IsEnabled = false;
        try { await work(); }
        catch (OperationCanceledException)
        {
            // the window was closed while it worked
        }
        finally
        {
            _busy = false;
            if (!_closed.IsCancellationRequested)
            {
                ASave.IsEnabled = ARemove.IsEnabled = ARemoveAll.IsEnabled = ACountryButton.IsEnabled = true;
                Sync();   // the button that deletes logs is on only while logs are off
                if (had is UIElement { IsVisible: true, IsEnabled: true } element) { _ = element.Focus(); }
            }
        }
    }
}
