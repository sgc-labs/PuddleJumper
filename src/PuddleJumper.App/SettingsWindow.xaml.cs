// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Midway.Core;
using Midway.Shell;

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
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "Settings, scrolling");
        AutomationProperties.SetHelpText(APeople, "A whole number from 1 to 200.");
        AutomationProperties.SetHelpText(AGB, "A whole number of gigabytes, from 1 up.");
        AutomationProperties.SetHelpText(ADay, "A day of the month from 1 to 28.");
        AutomationProperties.SetHelpText(ASpeed, "A whole number of megabits a second, from 1 to " + SnowflakeProxy.MostMbit.ToString(CultureInfo.CurrentCulture) + ".");
        CancellationTokenSource cancel = new();
        _closed = cancel.Token;
        ALimitPeople.IsChecked = _form.LimitPeople;
        APeople.Text = _form.People.ToString(CultureInfo.CurrentCulture);
        ALimitMonth.IsChecked = _form.LimitMonth;
        AGB.Text = _form.MonthGB.ToString(CultureInfo.CurrentCulture);
        ADay.Text = _form.MonthStartsOnDay.ToString(CultureInfo.CurrentCulture);
        ALimitSpeed.IsChecked = _form.LimitSpeed;
        ASpeed.Text = _form.SpeedMbit.ToString(CultureInfo.CurrentCulture);
        APause.IsChecked = _form.PauseOnBattery;
        ALimitPeople.Click += (_, _) => Sync();
        ALimitMonth.Click += (_, _) => Sync();
        ALimitSpeed.Click += (_, _) => Sync();
        ASave.Click += async (_, _) => await SaveAsync();
        ARemove.Click += async (_, _) => await RemoveAsync();
        ACountryButton.Click += async (_, _) => await UpdateCountriesAsync();
        Loaded += async (_, _) => await LoadCountriesAsync();
        Closed += (_, _) =>
        {
            cancel.Cancel();
            cancel.Dispose();
        };
        Sync();
        RunSave = changes => ElevatedFlow.RunAsync(this, (progress, c) => ElevatedLauncher.RunAsync(HelperPath, SnowflakeSettingsChange.OperationName, changes, new RunAsHelperStarter(), progress, c), _closed);
        RunRemove = () => ElevatedFlow.RunAsync(this, (progress, c) => ElevatedLauncher.RunAsync(HelperPath, SnowflakeRemove.OperationName, new Dictionary<string, JsonElement>(), new RunAsHelperStarter(), progress, c), _closed);
        RunCountries = () => ElevatedFlow.RunAsync(this, (progress, c) => ElevatedLauncher.RunAsync(HelperPath, SnowflakeGeoIpUpdate.OperationName, new Dictionary<string, JsonElement>(), new RunAsHelperStarter(), progress, c), _closed);
    }

    /// <summary>True once the proxy was removed from this PC through this window.</summary>
    public bool Removed { get; private set; }

    /// <summary>Saves these changes through the helper; a test swaps it for one that touches nothing.</summary>
    internal Func<IReadOnlyDictionary<string, JsonElement>, Task<ElevatedOutcome>> RunSave { get; set; }

    /// <summary>Removes the proxy through the helper; a test swaps it for one that touches nothing.</summary>
    internal Func<Task<ElevatedOutcome>> RunRemove { get; set; }

    /// <summary>Adds or updates the proxy's list of countries through the helper; a test swaps it for one that touches nothing.</summary>
    internal Func<Task<ElevatedOutcome>> RunCountries { get; set; }

    /// <summary>
    /// Looks at the proxy's list of countries and at whether a newer one can be had, off the window's thread (it reads about 26 MB to be sure
    /// of the app's own copy); null when it could not be looked at. A test swaps it.
    /// </summary>
    internal Func<SnowflakeSettings, CancellationToken, Task<GeoIpReport?>> ReadCountries { get; set; } =
        (settings, cancel) => Task.Run(() => GeoIpCheck.ForThisPcAsync(settings, AppContext.BaseDirectory, cancel), cancel);

    /// <summary>Asks the person a yes-or-no question (a sentence and the button that does it); a test swaps it.</summary>
    internal Func<string, string, bool> Confirm { get; set; } = (sentence, yes) =>
        MessageBox.Show(sentence, "Puddle Jumper", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel) == MessageBoxResult.OK;

    private static string HelperPath => System.IO.Path.Combine(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");

    private void Sync()
    {
        APeople.IsEnabled = ALimitPeople.IsChecked == true;
        AGB.IsEnabled = ALimitMonth.IsChecked == true;
        ADay.IsEnabled = ALimitMonth.IsChecked == true;
        ASpeed.IsEnabled = _speedKnown && ALimitSpeed.IsChecked == true;
        ALimitSpeed.IsEnabled = _speedKnown;
        if (!_speedKnown) { ASpeedNote.Text = "Its speed limit could not be read just now, so it cannot be changed. Close this window and try again."; }
    }

    /// <summary>Takes what is typed into the form; false (with the problem shown) when a number is not one.</summary>
    private bool ReadForm()
    {
        _form.LimitPeople = ALimitPeople.IsChecked == true;
        _form.LimitMonth = ALimitMonth.IsChecked == true;
        _form.PauseOnBattery = APause.IsChecked == true;
        _form.LimitSpeed = ALimitSpeed.IsChecked == true;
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

    private async Task SaveAsync()
    {
        if (_busy || !ReadForm()) { return; }
        IReadOnlyDictionary<string, JsonElement>? changes = _form.Changes();
        if (changes is null)
        {
            Close();   // nothing differs: nothing to do
            return;
        }
        if (_form.Warning is { } warning && !Confirm(warning, "Save")) { return; }
        await RunBusyAsync(async () =>
        {
            ElevatedOutcome outcome = await RunSave(changes);
            if (outcome.Result.Done) { Close(); }
        });
    }

    private async Task RemoveAsync()
    {
        if (_busy) { return; }
        if (!Confirm("Remove the proxy from this PC? It stops helping people and its files are deleted. You can set it up again later.", "Remove")) { return; }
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
        ACountryButton.IsEnabled = !_busy;
    }

    private async Task UpdateCountriesAsync()
    {
        if (_busy || _report is not { Fixable: true } report) { return; }
        string sentence = $"{report.ButtonText}? If the proxy is running, it stops for a moment and starts again to use the new list, so anyone using it at that moment is disconnected.";
        if (!Confirm(sentence, "Continue")) { return; }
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
        ASave.IsEnabled = ARemove.IsEnabled = ACountryButton.IsEnabled = false;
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
                ASave.IsEnabled = ARemove.IsEnabled = ACountryButton.IsEnabled = true;
                if (had is UIElement { IsVisible: true, IsEnabled: true } element) { _ = element.Focus(); }
            }
        }
    }
}
