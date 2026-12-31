// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// A file of sharing that is held as the run is planned. A sharing program that was taken over can hold one for good, so sharing is stopped
/// for a moment, what is left of it is ended, and the next run finds the file free. This run changes nothing: its plan was made without
/// the file.
/// </summary>
public sealed partial class SnowflakeInstall
{
    /// <summary>The step's own words, as the update says them.</summary>
    private const string HeldStopStep = "Stopping sharing for a moment, if needed";

    private IReadOnlyList<ElevatedStep> HeldSteps(string? account)
    {
        if (sc.Status(service) is null || !OursThoughHeld())
        {
            return [new(OursStep, _ => throw new ElevatedRefusal(ElevatedWhy.FileInUse), Checks: true)];
        }
        Held run = new(this, account);
        return [new(OursStep, run.Check, Checks: true), new(HeldStopStep, run.StopHolder, run.StartAgain)];
    }

    /// <summary>The marker may be the file that is held: the service's record then says whose it is.</summary>
    private bool OursThoughHeld()
    {
        try
        {
            return files.Exists(root) && !files.LeftEmptyByAnother(root) && files.FolderProblem(root) is null
                && RunsOurProgram(CancellationToken.None) && StillOurs();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ElevatedRefusal) { return false; }
    }

    private sealed class Held(SnowflakeInstall op, string? account)
    {
        private const int Looks = 5;
        private const int StartSeconds = 30;
        private readonly SnowflakeService _service = op.Control();
        private bool _on, _notClosed;

        /// <summary>An antivirus lets go in a moment: then nothing is stopped, and the next press goes through.</summary>
        internal async Task Check(CancellationToken ct)
        {
            for (int look = 1; look <= Looks; look++)
            {
                if (!IsStillHeld()) { throw new ElevatedRefusal(ElevatedWhy.FileInUse); }
                if (look < Looks) { await (op.Delay ?? Task.Delay)(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false); }
            }
            if (!op.OursThoughHeld()) { throw new ElevatedRefusal(ElevatedWhy.FileInUse); }
            _on = await _service.StateAsync(op.Service, ct).ConfigureAwait(false) is not (null or "STOPPED" or "PAUSED" or "PAUSE_PENDING");
            // once stopped it could not be started again
            if (_on && op.StartTypeNow() == "disabled") { throw new ElevatedRefusal(ElevatedWhy.FileInUse); }
        }

        private bool IsStillHeld()
        {
            try
            {
                _ = op.PlanFor(account);
                return false;
            }
            catch (IOException e) when (KeptSharing.IsHeld(e)) { return true; }
        }

        internal async Task StopHolder(CancellationToken ct)
        {
            try { await op.StopService(ct).ConfigureAwait(false); }
            catch (ElevatedNotClosedException)
            {
                _notClosed = true;
                throw;
            }
            throw new IOException("A file was held as this run was planned.");
        }

        /// <summary>Sharing that was on is started again. Sharing the person had stopped is left not running, as by the update.</summary>
        internal async Task StartAgain(CancellationToken ct)
        {
            if (!_on) { return; }
            for (int waited = 0; waited < StartSeconds; waited++)
            {
                string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
                if (state is "RUNNING" or "PAUSED") { return; }
                if (state == "STOPPED")
                {
                    if (_notClosed) { return; }   // its program still runs: another copy would run beside it
                    await _service.RunAsync(SnowflakeServiceCommands.Start(op.Service), "starting sharing again", ct).ConfigureAwait(false);
                }
                await (op.Delay ?? Task.Delay)(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
            }
            // it never stopped, so there is nothing to put back
            if (_notClosed && await _service.StateAsync(op.Service, ct).ConfigureAwait(false) == "STOP_PENDING") { return; }
            throw new TimeoutException("Sharing did not start again.");
        }
    }

    private Func<TimeSpan, CancellationToken, Task>? Delay => delay;
}
