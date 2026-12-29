// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

public partial class MainWindow
{
    private async void OnAction(object sender, RoutedEventArgs e) => await PressedAsync(_main);

    private async void OnSecond(object sender, RoutedEventArgs e) => await PressedAsync(_second);

    private async Task PressedAsync(Offer? offer)
    {
        if (_acting || offer is null) { return; }
        if (offer.Page != NoticeAction.None) { Do(offer.Page); return; }
        switch (offer.Does)
        {
            case ControlAction.GetUpdate: await DownloadPagePressedAsync(); return;
            case ControlAction.OpenSecurity: await OpenSecurityPressedAsync(); return;
            case ControlAction.CheckAgain:
                TimeSpan since = Clock() - _securityOpened;
                // the second half of a double click on Open Windows Security
                if (since >= TimeSpan.Zero && since < SecondPress) { return; }
                await CheckAgainAsync();
                return;
            case ControlAction.OpenSettings: await OpenSettingsAsync(); return;
            case ControlAction.PutRight: await PutRightAsync(); return;
            default: await SwitchAsync(offer.Does); return;
        }
    }

    /// <summary>Start sharing or Stop sharing, where Windows asks nothing.</summary>
    private Task SwitchAsync(ControlAction action) => PressAsync(async () =>
    {
        if (action == ControlAction.Start)
        {
            if (await StopIfFolderIsOpenAsync()) { return; }
            if (!await TorAgreedAsync(asksForPermission: false)) { Note(NothingChanged); return; }
        }
        _didNotStart = false;
        await _presses.PressAsync(action);
        // the look may have given the reason as a new state and dropped the note with the old one
        if (_didNotStart && _note.Length == 0 && !HeroSays(ControlResult.DidNotStart)) { SayResult(ControlResult.DidNotStart, action); }
    }, _ => Note(SnowflakeServiceControl.Sentence(ControlResult.Failed)));

    /// <summary>
    /// Start sharing where something has to be put right first: the helper does that behind Windows' permission question, then sharing is
    /// started as usual. A no, or a run that fails, starts nothing.
    /// </summary>
    private async Task PutRightAsync()
    {
        Helper helper = Helper.NotAsked;
        _notice.WhileUpdatingSharing(true);
        await PressAsync(async () =>
        {
            if (await StopIfReplacedAsync()) { return; }   // this copy's helper could not finish
            if (await StopIfFolderIsOpenAsync()) { return; }
            if (!await TorAgreedAsync(asksForPermission: true)) { Note(NothingChanged); return; }
            helper = Helper.Asked;
            ControlResult? started = null;
            ElevatedOutcome outcome = await RunPutRight(async cancel =>
            {
                // its folder may now be closed to this account, and then no later look would say so
                _ = _status.NoteProgram(SharingProgramState.UpToDate);
                _status.NoteSettings(new ElevatedResult(true, null, Undone: false));
                _presses.Starting();
                ControlResult result = await RunAction(ControlAction.Start, cancel);
                started = result;
                return result;
            }, _closed);
            helper = Helper.Answered;
            if (started is { } answer) { await _presses.TakeAsync(answer, ControlAction.Start); }
            else
            {
                _presses.End();   // before the looks, or it would take back what they show
                await LookAgainAtSharingAsync();   // a run cut short may have changed what is there
            }
            _status.NoteSettings(outcome.Result);
            NoteHowItEnded(outcome);
            _probedAt = DateTimeOffset.MinValue;
            await Task.Delay(Settle, _closed);
            await AskAsync(waitIfBusy: true);
        }, _ => NoteFailedBefore(helper));
        if (!_closed.IsCancellationRequested) { _notice.WhileUpdatingSharing(false); }
    }

    /// <summary>
    /// Where others can change sharing's folder the helper refuses every run, so it is said without asking Windows. Looked at on each
    /// press, so a mended folder is seen. Only for an account that can approve the helper: the others' Start never went through it.
    /// </summary>
    private async Task<bool> StopIfFolderIsOpenAsync()
    {
        if (!_status.AccountCanApprove || !await IsFolderOpen()) { return false; }
        Note(FolderNeedsChecking, FailureNoteDuration, ElevatedReasons.Say(ElevatedWhy.FolderNotSafe));
        return true;
    }

    internal const string FolderNeedsChecking = "The SGC Labs folder needs checking.";

    internal Func<Task<bool>> IsFolderOpen { get; set; } = SharingProgramReader.IsFolderOpenAsync;

    private ProxyView? _beforePress;

    private bool _didNotStart;

    void IPressOwner.Show(ProxyView view) => ApplyView(view);

    /// <summary>If the tray's own press still waits for Windows, "Starting up" stays.</summary>
    void IPressOwner.ShowBefore()
    {
        if (_closed.IsCancellationRequested) { return; }
        if (_status.IsStartWaiting && _status.Current is { } waiting) { ApplyView(waiting); }
        else if (_beforePress is { } before) { ApplyView(before); }
    }

    void IPressOwner.Say(ControlResult result, ControlAction action)
    {
        _didNotStart = result == ControlResult.DidNotStart;
        if (HeroSays(result)) { Note(string.Empty); }
        else { SayResult(result, action); }
    }

    private void SayResult(ControlResult result, ControlAction action) => Note(SnowflakeServiceControl.Sentence(result, action));

    void IPressOwner.Started(bool first)
    {
        _probedAt = DateTimeOffset.MinValue;   // Windows is asked at the next poll, so a slow start is not taken for a failed one
        if (first) { _ = SignInStart.TurnOnAfterFirstStart(); }   // so the app is in the tray after a restart too
    }

    /// <summary>
    /// One press at a time. Nothing <paramref name="work"/> throws goes unhandled, and the keyboard stays on the window's button.
    /// </summary>
    private async Task PressAsync(Func<Task> work, Action<Exception> failed)
    {
        _acting = true;
        _beforePress = _shown;
        bool hadFocus = AAction.IsKeyboardFocused || ASecond.IsKeyboardFocused;
        AAction.IsEnabled = ASecond.IsEnabled = false;
        try { await work(); }
        catch (OperationCanceledException) when (_closed.IsCancellationRequested)
        {
            // the window was closed while it worked
        }
        catch (Exception e)
        {
            _presses.End();
            failed(e);
        }
        finally
        {
            _presses.End();
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                AAction.IsEnabled = ASecond.IsEnabled = true;
                hadFocus |= AHero.Statement is { IsKeyboardFocused: true };
                AHero.Alone = _main is null;
                // a disabled button loses the keyboard
                if (hadFocus) { RefusalFixes.FocusAfterProgress(this, () => _main is null ? AHero.Statement! : AAction); }
            }
        }
    }

    /// <summary>Whether the hero itself says what a press came to, so that no note is needed.</summary>
    private bool HeroSays(ControlResult result) => result is ControlResult.NotInstalled or ControlResult.SwitchedOff
        || (result == ControlResult.DidNotStart && _shown?.Summary.Headline == SnowflakeSummary.DidNotStart.Headline)
        || (result == ControlResult.ProgramMissing && _status.IsProgramMissing)
        || (result == ControlResult.ProgramBlocked && _shown?.Action == ControlAction.OpenSecurity);

    /// <summary>
    /// Asks about Tor the first time this account starts sharing; true when there is no Tor here, or the person says yes.
    /// </summary>
    private async Task<bool> TorAgreedAsync(bool asksForPermission)
    {
        if (_status.HasStarted()) { return true; }
        string? warning = await Task.Run(CheckTor, _closed);   // reads the registry and Tor's settings
        return warning is null || AskYesNo(ConfirmWords.TorOnThisPc(warning, asksForPermission));
    }

    /// <summary>Tells whether an upgrade replaced this copy while it was open.</summary>
    internal IProgramReplaced ProgramCheck { get; set; } = ThisProgram.Check;

    /// <summary>Asks whether to open the new version; true for yes.</summary>
    internal Func<bool> OfferNewVersion { get; set; } = null!;

    /// <summary>Opens the installed copy and ends this one.</summary>
    internal Action OpenNewVersion { get; set; } = UpdatedWhileOpen.OpenNew;

    /// <summary>
    /// True when an upgrade replaced this copy while it was open: it cannot start the helper, so nothing is started and Windows' question
    /// is not shown for nothing. A check that fails counts as not replaced.
    /// </summary>
    private async Task<bool> StopIfReplacedAsync()
    {
        bool replaced;
        try { replaced = await ProgramCheck.HasBeenReplacedAsync(); }
        catch (Exception e) when (e is not OutOfMemoryException) { replaced = false; }
        if (!replaced) { return false; }
        Note("Nothing was changed.");
        if (OfferNewVersion()) { OpenNewVersion(); }
        return true;
    }

    /// <summary>The helper puts sharing right, then what it is given starts it.</summary>
    internal Func<Func<CancellationToken, Task<ControlResult>>, CancellationToken, Task<ElevatedOutcome>> RunPutRight { get; set; } = null!;

    private Task<ElevatedOutcome> PutRightWithHelper(Func<CancellationToken, Task<ControlResult>> start, CancellationToken cancel)
    {
        string helper = System.IO.Path.Join(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeInstall.OperationName, PutRightArguments(RealPc.UserSid()), cancel, RefusalFixes.StartSharing, start, _status.WaitsForSettings);
    }

    /// <summary>The account the app runs as, which sees the numbers if no account does yet.</summary>
    internal static Dictionary<string, JsonElement> PutRightArguments(string userSid) => new() { ["userSid"] = JsonSerializer.SerializeToElement(userSid) };

    internal const string AppName = "Puddle Jumper";

    /// <summary>The warning to show before sharing beside Tor, or null.</summary>
    internal Func<string?> CheckTor { get; set; } = () =>
    {
        if (TestCheckTor is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.TorServices);
        return CheckTorOn(() => new WindowsPcInventory().TorServices());
    };

    internal static Func<string?>? TestCheckTor { get; set; }

    /// <summary>
    /// The warning for the Tor services found, or null. Services that cannot be read give <see cref="TorOnPc.CouldNotCheckWarning"/>, not
    /// null.
    /// </summary>
    internal static string? CheckTorOn(Func<IReadOnlyList<TorService>> services)
    {
        ArgumentNullException.ThrowIfNull(services);
        try { return TorOnPc.Warning(services()); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return TorOnPc.CouldNotCheckWarning;
        }
    }

    /// <summary>The keyboard starts on the no button.</summary>
    internal Func<ConfirmCopy, bool> AskYesNo { get; set; } = null!;

    private bool AskInWindow(ConfirmCopy copy) => ConfirmWindow.Ask(AppName, this, copy);

    /// <summary>What a press does to the service.</summary>
    internal Func<ControlAction, CancellationToken, Task<ControlResult>> RunAction { get; set; } = (action, cancel) =>
    {
        if (TestRunAction is { } fake) { return fake(action, cancel); }
        RealPc.Counts.Reached(RealPcSeam.ServiceAction);
        return SnowflakeServiceControl.SwitchAsync(action, cancel);
    };

    internal static Func<ControlAction, CancellationToken, Task<ControlResult>>? TestRunAction { get; set; }

    /// <summary>The service takes a moment to change its page after a press.</summary>
    internal TimeSpan Settle { get; set; } = TimeSpan.FromMilliseconds(1500);
}
