// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App;

public partial class SettingsWindow
{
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
        if (_ownOff || _replaced) { ATheme.IsEnabled = AOnTop.IsEnabled = ASignIn.IsEnabled = ACheckReleases.IsEnabled = false; }
        if (_replaced)
        {
            ASave.IsEnabled = ARemoveAll.IsEnabled = false;
        }
        ASignInNote.SetResourceReference(TextBlock.ForegroundProperty, !_replaced && !_ownOff ? "Brand.TextSecondary" : "Brand.TextDisabled");
        ShowSpeed();
        ShowMetered();
        _ = ShowFieldErrors();   // a switch takes its box's problem with it, or brings one
    }

    private void GiveWordsTheirSwitches()
    {
        SwitchWords.SetOf(APeopleWords, ALimitPeople);
        SwitchWords.SetOf(AMonthWords, ALimitMonth);
        SwitchWords.SetOf(ASpreadWords, ASpread);
        SwitchWords.SetOf(ASpeedWords, ALimitSpeed);
        SwitchWords.SetOf(AMeteredWords, AMetered);
        SwitchWords.SetOf(ALogsWords, AKeepLogs);
        SwitchWords.SetOf(AReleasesWords, ACheckReleases);
    }

    /// <summary>A box's label and unit are greyed whenever the box is, also while another window holds this one.</summary>
    private void GreyWordsWithTheirBoxes()
    {
        foreach ((UIElement box, TextBlock words, string ink) in new (UIElement, TextBlock, string)[]
        {
            (APeople, APeopleUnit, "Brand.TextSecondary"), (AGB, AGBUnit, "Brand.TextSecondary"), (ADay, ADayLabel, "Brand.Text"),
            (ASpeed, ASpeedUnit, "Brand.TextSecondary"), (ATheme, AThemeLabel, "Brand.Text"),
        })
        {
            void Ink() => words.SetResourceReference(TextBlock.ForegroundProperty, box.IsEnabled ? ink : "Brand.TextDisabled");
            Ink();
            box.IsEnabledChanged += (_, _) => Ink();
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
        ASpreadNote.SetResourceReference(TextBlock.ForegroundProperty, MonthOn ? "Brand.Text" : "Brand.TextDisabled");
    }

    /// <summary>For when no amount is typed yet.</summary>
    internal const string SpreadWithoutAmount = "Each day gets 1/30, then it stops until midnight.";

    /// <summary>Behind the "i" of "Check for new versions".</summary>
    internal const string ReleasesNoteText = "Asks GitHub after each start, then about once a day. GitHub sees your internet address.";

    /// <summary>One limit for both: what is received is the same data on its other side.</summary>
    internal const string SpeedNoteText = "Limits what Puddle Jumper sends and receives.";

    /// <summary>
    /// Keep this as true as the code. With logs off, the proxy's log and crash record stop being written and the helper writes no support
    /// log for the runs that follow. The proxy's totals, which the monthly limit counts from, are kept either way: the README says so.
    /// </summary>
    internal const string LogsNoteText = "Logs show what went wrong. They stay on this PC.";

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
        : _sharing is SharingProgramState.UpdateReady or SharingProgramState.UpdateReadyKeepsStop or SharingProgramState.Different
            or SharingProgramState.NeedsRepair && !ReplacedLeads ? MeteredFirstText : MeteredUnavailableText;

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
        string note = _speedKnown ? ProgramNote : _speedComes ? string.Empty : SpeedUnknownText;
        ASpeedUnknown.Text = note;
        ASpeedUnknown.Visibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ASpeedGuide.Visibility = usable && ALimitSpeed.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ASpeedGuide.SetResourceReference(TextBlock.ForegroundProperty, SpeedOn ? "Brand.TextSecondary" : "Brand.TextDisabled");
        AutomationProperties.SetHelpText(ALimitSpeed, note.Length > 0 ? SpeedGuideText + " " + note : SpeedGuideText);
        AutomationProperties.SetHelpText(ASpeedInfo, note);   // Tab skips the greyed switch and lands on its "i"
    }

    /// <summary>
    /// An earlier sharing program refuses a settings file with this line. Once the program has been checked, a greyed-out switch says why.
    /// </summary>
    private void ShowMetered()
    {
        bool usable = ProgramKnowsThem, on = usable && !_standard && !_replaced;
        AMetered.IsEnabled = on;
        string note = ProgramNote is { Length: > 0 } why ? why : !_standard && _cost == ConnectionCost.Unknown ? MeteredUnknownText : string.Empty;
        AMeteredNote.Text = note;
        AMeteredNote.Visibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        // while the program cannot do it the note says why the switch is greyed, and stays
        AMeteredNote.SetResourceReference(TextBlock.ForegroundProperty, usable && !on ? "Brand.TextDisabled" : "Brand.TextSecondary");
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
        // it says to press Save again, which is off now
        if (_invalid && _saveNotDone.Length > 0 && AProblem.Text == _saveNotDone) { ClearStatus(); }
        ASave.IsEnabled = !_busy && !_replaced && !_invalid && !SaveWaits;
        return first;
    }

    /// <summary>What was said of the last save that did not finish.</summary>
    private string _saveNotDone = string.Empty;

    /// <summary>
    /// Says a sentence in the strip above the footer and announces it, even when repeated. A problem gets a diamond and the danger colour,
    /// a note a ring: never colour alone.
    /// </summary>
    internal void Say(string sentence, bool isProblem)
    {
        AMark.Level = isProblem ? SummaryLevel.Problem : SummaryLevel.Paused;
        AProblem.SetResourceReference(Control.ForegroundProperty, isProblem ? "Brand.DangerText" : "Brand.Text");
        AProblem.Visibility = Visibility.Visible;   // shown before it is said, as above
        AStrips.ScrollToTop();
        LiveRegion.Say(AProblem, sentence, always: true);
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
}
