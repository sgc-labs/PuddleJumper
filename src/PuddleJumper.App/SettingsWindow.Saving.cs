// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

public partial class SettingsWindow
{
    /// <summary>Tells whether an upgrade replaced this copy while it was open.</summary>
    internal IProgramReplaced ProgramCheck { get; set; } = ThisProgram.Check;

    /// <summary>Opens the installed copy and ends this one.</summary>
    internal Action OpenNewVersion { get; set; } = UpdatedWhileOpen.OpenNew;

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
            _saveNotDone = outcome.Declined ? string.Empty : AProblem.Text;
            if (left is not null) { Say(left, isProblem: true); }   // Windows would not even put them back
        }, failed: () =>
        {
            _saveNotDone = AProblem.Text;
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
                if (Tell(said) && !OpensInstalledApps()) { _ = Tell(AppUninstall.ListDidNotOpen); }
                break;
            case UninstallStart.Started: break;
        }
    }

    private bool OpensInstalledApps()
    {
        try { return StartUninstall(new AppUninstallPlan(UninstallKind.InstalledAppsPage, null)) == UninstallStart.OpenedInstalledApps; }
        catch (Exception) { return false; }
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
