// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// What Start sharing puts right in sharing that is there and whole but for its settings, or switched off. Never done by the setup program:
/// an administrator who switched sharing off keeps it off through an update, and only the person at the PC can be told that settings were
/// lost.
/// </summary>
public sealed partial class SnowflakeInstall
{
    /// <summary>The steps before the update's own, or none when there is nothing to put right.</summary>
    private IReadOnlyList<ElevatedStep> Repairs()
    {
        string? found;
        try
        {
            if (!ProvablyOurs()) { return []; }   // the update's own check says why
            found = ReadConf();
        }
        // there, and held just now: not settings that are gone
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
        bool sound = SnowflakeConf.TryParse(found, out SnowflakeSettings? settings, out _);
        SnowflakeConf.Salvaged? some = sound ? null : SnowflakeConf.Salvage(found);
        settings ??= some!.Settings;
        bool off = !settings.Enabled || StartTypeNow() == "disabled";
        if (sound && !off) { return []; }
        Repair run = new(this, found, some);
        return
        [
            new(OursStep, run.Check, Checks: true),
            .. sound ? (ElevatedStep[])[] : [new(some!.LimitKnown ? RepairStep : ResetStep, run.WriteSettings, run.UndoStop, Irreversible: true)],
            .. off ? (ElevatedStep[])[new(SwitchOnStep, run.SwitchOn, run.UndoSwitchOn)] : [],
        ];
    }

    private bool ProvablyOurs() =>
        files.Exists(root) && !files.LeftEmptyByAnother(root) && files.FolderProblem(root) is null
        && SnowflakeLayout.IsPuddleJumpers(files.ReadMarker(root), service, records)
        && RunsOurProgram(CancellationToken.None);

    private sealed class Repair(SnowflakeInstall op, string? found, SnowflakeConf.Salvaged? some)
    {
        private readonly SnowflakeService _service = op.Control();
        private readonly bool _reset = some is { LimitKnown: false };
        private byte[] _pinned = [];
        private byte[]? _confWas;
        private string? _typeWas;
        private bool _wasUp;

        /// <summary>Looked at again as the plan saw it.</summary>
        internal Task Check(CancellationToken ct)
        {
            if (!InUseIfHeld(op.ProvablyOurs)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            if (!InUseIfHeld(() => op.ReadConf() == found)) { throw new InvalidOperationException("The settings changed while they were being checked."); }
            _ = op.LookForBlock();   // or the settings would be changed for an update that then refuses
            if (_reset) { _pinned = op.Update.Pinned(); }
            return Task.CompletedTask;
        }

        /// <summary>
        /// Writes the settings again with what could be read. Where a limit was lost, the word that says so goes first, then the pinned
        /// program, which heeds it: an earlier one may not, and would share with no limit on the new file. So wherever the run is cut or
        /// fails, no settings a program can start on stand beside another program. The new file is not taken away if a later step fails: it
        /// holds all the old one did.
        /// </summary>
        internal async Task WriteSettings(CancellationToken ct)
        {
            if (await _service.StateAsync(op.Service, ct).ConfigureAwait(false) is not (null or "STOPPED"))
            {
                _wasUp = true;   // on settings it read before they were damaged
                await _service.StopAsync(op.Service, ct).ConfigureAwait(false);
            }
            if (_reset)
            {
                op.StopFile.HoldForReset(op.Root);
                op.Update.PutInPlace(_pinned);
            }
            SnowflakeSettings settings = some!.PortKnown ? some.Settings : some.Settings with { MetricsPort = op.FreePort() };
            op.Conf.Restore(op.Root, Encoding.ASCII.GetBytes(SnowflakeConf.Write(settings)));
        }

        /// <summary>
        /// A service this stopped is started again, after a reset only with the program that heeds the stop. Windows starts no service that
        /// is switched off (ERROR_SERVICE_DISABLED), though one may be switched off while it runs: such a one can be started for as long as
        /// the start takes.
        /// </summary>
        internal async Task UndoStop(CancellationToken ct)
        {
            if (!_wasUp || (_reset && !op.Update.HasPinned()) || await _service.StateAsync(op.Service, ct).ConfigureAwait(false) != "STOPPED") { return; }
            bool off = _service.Config(op.Service, ct)?.StartType == "disabled";
            if (off) { await _service.RunAsync(SnowflakeServiceCommands.StartType(op.Service, "demand"), "letting it start", ct).ConfigureAwait(false); }
            try { _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false); }
            finally
            {
                if (off) { await _service.RunAsync(SnowflakeServiceCommands.StartType(op.Service, "disabled"), "switching it off again", ct).ConfigureAwait(false); }
            }
        }

        internal async Task SwitchOn(CancellationToken ct)
        {
            byte[] now = op.Conf.Read(op.Root);
            if (!SnowflakeConf.TryParse(Encoding.ASCII.GetString(now), out SnowflakeSettings? settings, out _)) { throw new InvalidOperationException("The settings are not whole."); }
            string? type = _service.Config(op.Service, ct)?.StartType;
            if (type == "disabled")
            {
                _typeWas = type;   // before the call: a change Windows made and reported as failed is put back too
                await _service.RunAsync(SnowflakeServiceCommands.DelayedStart(op.Service), "starting it with Windows", ct).ConfigureAwait(false);
            }
            if (settings!.Enabled) { return; }
            _confWas = now;
            op.Conf.Write(op.Root, Encoding.ASCII.GetBytes(SnowflakeConf.Write(settings with { Enabled = true })));
            await ReadAgain(ct).ConfigureAwait(false);
        }

        internal async Task UndoSwitchOn(CancellationToken ct)
        {
            try
            {
                if (_confWas is { } was && !op.Conf.Read(op.Root).AsSpan().SequenceEqual(was))
                {
                    op.Conf.Write(op.Root, was);
                    await ReadAgain(ct).ConfigureAwait(false);
                }
            }
            finally   // settings that cannot be put back leave no service switched on that somebody switched off
            {
                if (_typeWas is { } type)
                {
                    await _service.RunAsync(SnowflakeServiceCommands.StartType(op.Service, type), "putting the start type back", ct).ConfigureAwait(false);
                }
            }
        }

        /// <summary>A program that is up reads its settings when told; one that is not, when it starts.</summary>
        private async Task ReadAgain(CancellationToken ct)
        {
            if (await _service.StateAsync(op.Service, ct).ConfigureAwait(false) is "RUNNING" or "PAUSED")
            {
                await _service.RunAsync(SnowflakeServiceCommands.ParamChange(op.Service), "asking it to read its settings again", ct).ConfigureAwait(false);
            }
        }
    }

    private SnowflakeUpdate Update => update;

    private SnowflakeService Control() => new(sc, delay);

    private int FreePort() => setup.FreePort();

    private string? LookForBlock() => setup.LookForBlock();

    private IServiceManager Sc => sc;

    private IProxyConf Conf => conf;

    private IProxyStop StopFile => stop;

    private string Root => root;

    private string Service => service;
}
