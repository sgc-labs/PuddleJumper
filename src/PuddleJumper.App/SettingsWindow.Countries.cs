// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

public partial class SettingsWindow
{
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

    /// <summary>One limit for both: what is received is the same data on its other side.</summary>
    internal const string SpeedNoteText = "Limits what Puddle Jumper sends and receives.";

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
}
