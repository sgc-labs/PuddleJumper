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
using Sgc.Shell.Design;

namespace PuddleJumper.App;

public partial class MainWindow
{
    /// <summary>Asks Windows whether the proxy's service exists.</summary>
    internal Func<CancellationToken, Task<ControlResult>> Probe { get; set; } = cancel =>
    {
        if (TestProbe is { } fake) { return fake(cancel); }
        RealPc.Counts.Reached(RealPcSeam.ServiceProbe);
        return SnowflakeServiceControl.ProbeAsync(cancel: cancel);
    };

    /// <summary>Test start-up sets these to a PC with no sharing set up, so no test depends on the PC it runs on.</summary>
    internal static Func<CancellationToken, Task<ControlResult>>? TestProbe { get; set; }

    /// <summary>What more there is to know about the service in the state <see cref="Probe"/> found.</summary>
    internal Func<ControlResult, CancellationToken, Task<ServiceDetails>> Details { get; set; } = (probed, cancel) =>
    {
        if (TestDetails is { } fake) { return fake(probed, cancel); }
        RealPc.Counts.Reached(RealPcSeam.ServiceProbe);
        return SnowflakeServiceControl.DetailsAsync(probed, cancel);
    };

    internal static Func<ControlResult, CancellationToken, Task<ServiceDetails>>? TestDetails { get; set; }

    internal static Func<CancellationToken, Task<SnowflakeReading?>>? TestRead { get; set; }

    internal bool IsActing => _acting;

    /// <summary>Only while the window is visible and not minimised.</summary>
    internal bool IsPolling => _timer.IsEnabled;

    private void Resume()
    {
        bool watching = IsVisible && WindowState != WindowState.Minimized;
        if (!watching)
        {
            _wasWatching |= _timer.IsEnabled;
            _timer.Stop();
            return;
        }
        if (_timer.IsEnabled) { return; }
        _timer.Start();
        if (_wasWatching && _status.Current is { } now)
        {
            // Show what is known now, not what was shown when it went. No lock-in, since that change was not seen.
            _wasWatching = false;
            _shown = null;
            ApplyView(now);
        }
        _ = AskAsync();
        _ = CheckSharingAsync();   // an update brings a newer sharing program with it
    }

    /// <summary>
    /// With the ellipsis the design gives a button that asks a question first. Its name for a screen reader stays without.
    /// </summary>
    internal static string AsksFirst(string words) => words + ProgressLine.Ellipsis;

    private Task? _sharingCheck;

    private SharingProgramPresence _presenceAtLook = SharingProgramPresence.Unknown;

    /// <summary>
    /// Whether sharing's folder and program are on disk. It does not read the program, so it is cheap enough for every poll.
    /// </summary>
    internal Func<SharingProgramPresence> ProgramPresence { get; set; } = SharingProgramReader.Presence;

    /// <summary>Whether the sharing program in use is the one that comes with this version.</summary>
    internal Func<CancellationToken, Task<SharingProgramState>> ReadSharingProgram { get; set; } = SharingProgramReader.ReadAsync;

    /// <summary>
    /// Joins a look already under way. What it finds decides what Start sharing has to do first (<see cref="ProxyStatus.NoteProgram"/>).
    /// </summary>
    internal Task CheckSharingAsync() => _sharingCheck is { IsCompleted: false } running ? running : _sharingCheck = LookAtSharingAsync();

    /// <summary>Never joins a look under way: that one may predate a change such as a finished update.</summary>
    private async Task LookAgainAtSharingAsync()
    {
        if (_sharingCheck is { IsCompleted: false } running) { await running; }
        await CheckSharingAsync();
    }

    private async Task LookAtSharingAsync()
    {
        SharingProgramState state;
        _presenceAtLook = ProgramPresence();   // before the look, so a change while it reads is seen next time
        try { state = await ReadSharingProgram(_closed); }
        catch (Exception e) when (e is not OutOfMemoryException) { state = SharingProgramState.Unknown; }
        if (_closed.IsCancellationRequested) { return; }
        if (!_status.NoteProgram(state) || _shown is not { } shown || _asking) { return; }
        // With no numbers on show the first minutes' patience still holds: a program that is as it should be is no reason to say that
        // sharing cannot be checked.
        ProxyView? view = shown.Reading is null ? _status.Observe(null, Clock(), forWindow: true) : _status.Show(shown.Reading, shown.Taken);
        if (view is not null) { ApplyView(view); }
    }

    /// <summary>
    /// Notes what Windows says about the service when the proxy gave no reading. Stopped or paused offers Start sharing at once; one that
    /// is starting keeps the grace period. A delayed-start service reads as stopped until its delay ends, so the window asks again at every
    /// poll meanwhile.
    /// </summary>
    private async Task NoteWhatWindowsSays(ControlResult probed)
    {
        if (probed == ControlResult.NotInstalled) { _status.NoteNotInstalled(); return; }
        if (probed is not (ControlResult.NotRunning or ControlResult.Done or ControlResult.Changing or ControlResult.Paused)) { return; }
        ServiceDetails details = ServiceDetails.None;   // Windows' answer counts without them
        try { details = await Details(probed, _closed); }
        catch (Exception e) when (e is not OperationCanceledException) { /* nothing more is known */ }
        _status.NoteDetails(details);
        switch (probed)
        {
            case ControlResult.NotRunning:
                bool newlyStopped = !_status.IsStopped;
                _status.NoteStopped(true, details.StartsSoon);
                // Stopped may be a program that is gone. Looked at once a stop, and again when the folder or the program comes or goes.
                if (newlyStopped || ProgramPresenceChanged()) { await LookAgainAtSharingAsync(); }
                break;
            case ControlResult.Done: _status.NoteStopped(false); break;
            case ControlResult.Changing: _status.NoteChanging(); break;
            default: _status.NotePaused(); break;
        }
    }

    private bool ProgramPresenceChanged()
    {
        if (_acting) { return false; }
        SharingProgramPresence now = ProgramPresence();
        return now != SharingProgramPresence.Unknown && now != _presenceAtLook;
    }

    internal Task PollAsync() => AskAsync();

    internal Func<CancellationToken, Task<SnowflakeReading?>> Read { get; set; } = cancel =>
    {
        if (TestRead is { } fake) { return fake(cancel); }
        RealPc.Counts.Reached(RealPcSeam.ProxyRead);
        return SnowflakeProxy.ReadAsync(cancel);
    };

    internal Func<DateTimeOffset> Clock { get; set; } = () => DateTimeOffset.Now;

    private async Task AskAsync(bool waitIfBusy = false)
    {
        // a poll already under way is older than the change
        for (int i = 0; waitIfBusy && _asking && i < 40; i++) { await Task.Delay(100, _closed); }
        if (_asking) { return; }
        _asking = true;
        try
        {
            SnowflakeReading? reading = null;
            try { reading = await Read(_closed); }
            catch (OperationCanceledException) { return; }
            catch (Exception) { /* counts as no reading */ }
            if (reading is null && Clock() - _probedAt > (_status.WatchesForStart(Clock()) || ResetMayHaveEnded ? ProbeWhileStopped : ProbeInterval))
            {
                _probedAt = Clock();   // is there a proxy here at all?
                try { await NoteWhatWindowsSays(await Probe(_closed)); }
                catch (OperationCanceledException) { return; }
                catch (Exception) { /* the usual Start button stays */ }
            }
            if (reading is not null && Clock() - _countsAt > CountsEvery)
            {
                _countsAt = Clock();   // it reads the settings file and the start of two lists
                try { CountsOn = await Task.Run(ReadCountsOn, _closed); }
                catch (OperationCanceledException) { return; }
                catch (Exception) { CountsOn = false; }
            }
            // null: one missed poll after a good one, or still in the first minutes
            ProxyView? view = _status.Observe(reading, Clock(), forWindow: true);
            if (view is not null) { ApplyView(view); }
        }
        finally
        {
            _asking = false;
        }
    }
}
