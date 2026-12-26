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
    private async void OnSettings(object? sender, EventArgs e) => await OpenSettingsAsync();

    // another press or the tray may have got in while Settings waited for an answer
    private bool TakenWhileAsking() => _acting || _settingsOpen || _closed.IsCancellationRequested || BringProgressForward();

    /// <summary>
    /// Opens Settings from the window or the tray menu. When nothing is known yet (the tray just showed the window at sign-in) it asks once
    /// and waits. Where this account has no settings to see (<see cref="SettingsOffered"/>), the window says how sharing is.
    /// </summary>
    internal async Task OpenSettingsAsync()
    {
        if (BringProgressForward() || _settingsOpen) { return; }
        if (_acting) { Note(StillWorking); return; }   // it can change what Settings shows
        bool onScreen = IsVisible;
        if (!SettingsOffered(out bool unknown))
        {
            if (!unknown) { return; }
            try { await AskAsync(waitIfBusy: true); }
            catch (OperationCanceledException) { return; }
            if (TakenWhileAsking()) { return; }
            if (!SettingsOffered(out unknown))
            {
                if (unknown) { Note(StillWorking); }
                return;
            }
        }
        if (NewestView()?.Summary.SettingsAskFirst == true && !await OpenToThisAccountAsync()) { return; }
        // gone on to About or to the tray while it waited: nothing opens by itself
        if (_settingsOpen || _about is not null || (onScreen && !IsVisible)) { return; }
        try
        {
            if (SettingsToShow() is not { } current)
            {
                Note(SettingsUnreadable, why: SettingsUnreadableWhy);
                return;
            }
            _settingsOpen = true;
            try { ShowSettings(current, () => SpeedInForceAsync(current)); }
            finally { _settingsOpen = false; }
            _probedAt = DateTimeOffset.MinValue;   // a save may have ended the wait after a reset
            _resetEndsBy = Clock() + TimeSpan.FromMinutes(1);
            _countsAt = DateTimeOffset.MinValue;   // the lists may have changed
            _ = AskAsync();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Note(SettingsNotOpened);
        }
    }

    /// <summary>
    /// Until when Windows is asked at every poll whether the wait after a reset is over: sharing ends it some seconds after the save.
    /// </summary>
    private DateTimeOffset _resetEndsBy;

    private bool ResetMayHaveEnded => Clock() < _resetEndsBy && NewestView()?.Action == ControlAction.OpenSettings;

    /// <summary>
    /// Windows can take seconds to answer. Longer than <see cref="SpeedWait"/> counts as not readable, as Save waits for it after a reset.
    /// </summary>
    private async Task<int?> SpeedInForceAsync(SnowflakeSettings current)
    {
        // while both apply the lower holds
        try { return await Task.Run(ReadSpeedMbit).WaitAsync(SpeedWait) is { } old ? SnowflakeProxy.SpeedInForce(current.RateMbit, old) : null; }
        catch (TimeoutException) { return null; }
    }

    internal TimeSpan SpeedWait { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>After a reset, an administrator who may not read the settings gets the ones a reset leaves, to check and save.</summary>
    private SnowflakeSettings? SettingsToShow() => ReadSettings() ?? (NewestView()?.Action == ControlAction.OpenSettings ? SnowflakeSetup.StartingSettings : null);

    /// <summary>
    /// Whether Settings is offered, by the tray's rule (<see cref="TrayModel.Of"/>), from the newer of this window's view and the shared
    /// one: a window the tray just showed has not looked yet.
    /// </summary>
    /// <param name="unknown">True until the first look, which may change the answer.</param>
    private bool SettingsOffered(out bool unknown)
    {
        ProxyView? view = NewestView();
        unknown = view is null || view.Summary.IsLooking;
        return !unknown && view!.Summary.OffersSettings;
    }

    private ProxyView? NewestView()
    {
        ProxyView? shared = _status.Current;
        return _shown is { } mine && (shared is null || mine.Taken >= shared.Taken) ? mine : shared;
    }

    /// <summary>
    /// Where no account sees the numbers and settings, the helper opens them to the one that approves Windows' question. It never takes
    /// another account's place.
    /// </summary>
    /// <returns>True when Settings can be opened now. If not, the window says why.</returns>
    private async Task<bool> OpenToThisAccountAsync()
    {
        Helper helper = Helper.NotAsked;
        bool opened = false;
        await PressAsync(async () =>
        {
            if (await StopIfReplacedAsync()) { return; }
            helper = Helper.Asked;
            ElevatedOutcome outcome = await RunOpenSettings(_closed);
            helper = Helper.Answered;
            opened = outcome.Result.Done;
            if (opened) { CloseEndedProgress(); }   // Settings itself shows that it worked
            else if (outcome.Result.Why == ElevatedWhy.AnotherAccountHasSettings) { _status.NoteSettingsRefused(); }   // for good
            else { _status.NoteSettings(outcome.Result); }
            NoteHowItEnded(outcome);
            _probedAt = DateTimeOffset.MinValue;
            await AskAsync(waitIfBusy: true);
        }, _ => NoteFailedBefore(helper));
        return opened && !_closed.IsCancellationRequested;
    }

    internal Func<CancellationToken, Task<ElevatedOutcome>> RunOpenSettings { get; set; } = null!;

    private Task<ElevatedOutcome> OpenSettingsWithHelper(CancellationToken cancel)
    {
        string helper = System.IO.Path.Join(AppContext.BaseDirectory, "PuddleJumper.Elevated.exe");
        return RefusalFixes.RunWithProgress(this, helper, SnowflakeInstall.OperationName, OpenSettingsArguments(RealPc.UserSid()), cancel, RefusalFixes.OpenSettings);
    }

    /// <summary>This account, and that nothing else is asked for.</summary>
    internal static Dictionary<string, JsonElement> OpenSettingsArguments(string userSid) =>
        new() { ["userSid"] = JsonSerializer.SerializeToElement(userSid), [SnowflakeInstall.OpenSettingsArgument] = JsonSerializer.SerializeToElement(true) };

    private void CloseEndedProgress()
    {
        foreach (ProgressWindow done in OwnedWindows.OfType<ProgressWindow>().Where(p => p.IsVisible).ToList()) { done.Close(); }
    }

    private bool _settingsOpen;

    internal bool SettingsIsOpen => _settingsOpen;

    private AboutWindow? _about;

    /// <summary>The settings in the proxy's file, or null.</summary>
    internal Func<SnowflakeSettings?> ReadSettings { get; set; } = () =>
    {
        if (TestReadSettings is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.SettingsFile);
        return ReadSettingsFile();
    };

    internal static Func<SnowflakeSettings?>? TestReadSettings { get; set; }

    private static SnowflakeSettings? ReadSettingsFile()
    {
        try
        {
            System.IO.FileInfo file = new(SnowflakeProxy.ConfPath);
            if (!file.Exists || file.Length > SnowflakeConf.MaxBytes) { return null; }
            return SnowflakeConf.TryParse(System.IO.File.ReadAllText(file.FullName), out SnowflakeSettings? s, out _) ? s : null;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// What an earlier version's Windows speed limit still holds sharing to (<see cref="SnowflakeProxy.OldSpeedMbit"/>), or null when it
    /// cannot be read.
    /// </summary>
    internal Func<int?> ReadSpeedMbit { get; set; } = () =>
    {
        if (TestReadSpeedMbit is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.SpeedLimit);
        try
        {
            return SnowflakeProxy.OldSpeedMbit(new WindowsSpeedLimits(), RealPc.HomeEdition());
        }
        catch (Exception e) when (WindowsSpeedLimits.IsLookupFailure(e) || e is InvalidOperationException)
        {
            return null;   // the window then says the limit cannot be read
        }
    };

    internal static Func<int?>? TestReadSpeedMbit { get; set; }

    internal Action<SnowflakeSettings, Func<Task<int?>>> ShowSettings { get; set; } = null!;

    internal Func<Window, bool?> ShowModal { get; set; } = window =>
    {
        using (ModalOwner.Hold(window.Owner)) { return window.ShowDialog(); }
    };

    internal Func<SnowflakeSettings, SettingsWindow> NewSettingsWindow { get; set; } = current => new SettingsWindow(current, null, SignInStart.Read(), ReleaseChoice.Read());

    private void ShowSettingsWindow(SnowflakeSettings current, Func<Task<int?>> speed)
    {
        SettingsWindow window = MakeSettingsWindow(current, speed);
        window.Owner = this;
        window.Closed += (_, _) => _settingsOpen = false;
        using (ModalOwner.Hold(this)) { _ = window.ShowDialog(); }
    }

    internal SettingsWindow MakeSettingsWindow(SnowflakeSettings current, Func<Task<int?>> speed)
    {
        SettingsWindow window = NewSettingsWindow(current);
        window.ReadSpeed = speed;
        window.NotTheSavedOnes = ReferenceEquals(current, SnowflakeSetup.StartingSettings);
        if (!_status.AccountCanApprove) { window.ForStandardAccount(); }   // Remove included
        if (PersonalWrites.WhyNot is { } why) { window.WithoutOwnChoices(why); }
        // sharing waits for this save, also with nothing changed
        if (NewestView()?.Action == ControlAction.OpenSettings) { window.AfterReset(); }
        window.ShowCost(_shown?.Reading?.ConnectionCost ?? ConnectionCost.NotReported);
        window.HelpingNow = HelpingNow;   // sharing can pause or continue while it is open
        window.HelperEnded = _status.NoteSettings;
        return window;
    }

    /// <summary>
    /// Whether removing sharing now would move anyone to another volunteer's computer. Sharing that has not answered yet, or is starting
    /// while Windows says its service is up, may be helping someone, so the question still says so.
    /// </summary>
    internal bool HelpingNow() => _shown switch
    {
        { Reading: { } reading } => reading.State == ProxyState.Running,
        { Summary.IsOnElsewhere: true } => true,   // whether or not its servers answered an hour ago
        { Summary: { } known } when known.Headline == SnowflakeSummary.NotAnsweringYet.Headline => true,
        // Windows says it is stopped, missing or blocked
        { Summary.Level: SummaryLevel.Problem } or { Action: ControlAction.Start or ControlAction.PutRight or ControlAction.OpenSettings } => false,
        // stopped with no button for this account, or starting
        { Summary: { Level: SummaryLevel.Paused, IsLooking: false } known } => known.Headline == SnowflakeSummary.StartingUp.Headline && _status.IsServiceUp,
        _ => true,
    };
}
