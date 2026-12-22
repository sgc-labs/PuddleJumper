// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Puts the lists that tell which country each visitor is in (geoip and geoip6) into a proxy that has none, or a newer pair into one
/// that has older ones, and makes the proxy use them. The proxy reads its lists when its service starts (its settings reload does not
/// re-read a file whose name has not changed), so a running proxy is stopped for a moment and started again: the people connected
/// at that moment are dropped. A paused proxy's program keeps running with the lists it has, and Continue does not read them again,
/// so it is stopped and started the same way: the program keeps the person's stop in a file and comes up paused. An earlier program keeps
/// no stop: it shares until its page answers (a few seconds, at most the start limit), is then paused again, and anyone who connected in
/// that time is dropped. A proxy that is stopped is left stopped and uses them the next time it starts. Nothing is changed when the
/// source has no lists; a pair that is not newer than the one in place changes nothing either. Any failure puts back, newest first,
/// what was changed, and a proxy that was paused is paused again.
/// </summary>
/// <param name="sc">The service manager: sc.exe for changes, Windows' own answers for reads.</param>
/// <param name="files">The proxy's folder (checked, never changed here).</param>
/// <param name="conf">The settings file.</param>
/// <param name="lists">The lists in the proxy's folder.</param>
/// <param name="source">Where the new lists come from.</param>
/// <param name="runtime">Waiting for a proxy that was started.</param>
/// <param name="root">The proxy's folder.</param>
/// <param name="records">The record on the service that says whose it is; read, never written here.</param>
/// <param name="service">The service's name.</param>
/// <param name="delay">Waits (replaceable in tests).</param>
public sealed class SnowflakeGeoIpUpdate(IServiceManager sc, IProxyFiles files, IProxyConf conf, IProxyLists lists, IGeoIpSource source, IProxyRuntime runtime, string root, IServiceRecords records,
    string service = SnowflakeProxy.ServiceName, Func<TimeSpan, CancellationToken, Task>? delay = null) : IElevatedOperation
{
    /// <summary>The name on the allowlist.</summary>
    public const string OperationName = SupportVocabulary.GeoIpOperationName;

    /// <inheritdoc />
    public string Name => OperationName;

    /// <inheritdoc />
    public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
    {
        ElevatedArgs.Keys(args, ["userSid"]);
        string userSid = ElevatedArgs.Text(args, "userSid");
        _ = ServiceSddl.Trustee(userSid);   // throws for anything but a local or domain account
        _ = SnowflakeServiceCommands.Create(service, "x", SnowflakeLayout.ImagePath(root));   // throws for a name that is not plain
        return new Run(this, userSid).Steps();
    }

    private sealed class Run(SnowflakeGeoIpUpdate op, string userSid)
    {
        private readonly SnowflakeService _service = new(op.Sc, op.Delay);
        private readonly GeoIpRefresh _refresh = new(op.Conf, op.Lists, op.Source, op.Root);
        private SnowflakeSettings _current = SnowflakeSettings.Default(SnowflakePorts.Lowest);
        private byte[] _oldConf = [];
        private bool _wasPaused, _stopTried, _startTried;

        public IReadOnlyList<ElevatedStep> Steps() =>
        [
            new("Checking that this sharing is yours", Check, Checks: true),
            new("Looking for a newer list of countries", Find, Checks: true),
            new("Stopping sharing for a moment, if needed", Stop, UndoStop),
            new("Saving the list of countries", Save, UndoSave),
            new("Telling Puddle Jumper to use it", Flags, UndoFlags),
            new("Starting sharing again, if it was running", Start, UndoStart),
        ];

        private async Task Check(CancellationToken ct)
        {
            string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            if (state is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
            if (state.EndsWith("_PENDING", StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.ProxyBusy); }
            string? image = _service.Config(op.Service, ct)?.ImagePath;
            if (!string.Equals(image, SnowflakeLayout.ImagePath(op.Root), StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            if (op.Files.FolderProblem(op.Root) is not null) { throw new ElevatedRefusal(ElevatedWhy.FolderNotSafe); }
            if (!SnowflakeLayout.IsPuddleJumpers(op.Files.CheckedMarker(op.Root), op.Service, op.Records)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            // The person is the one who set it up: the service lets them start, stop and pause it (the helper itself already refused any account but the app's).
            if (!await _service.IsThePersonsAsync(op.Service, userSid, ct).ConfigureAwait(false)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            _oldConf = op.Conf.Read(op.Root);
            if (!SnowflakeConf.TryParse(Encoding.ASCII.GetString(_oldConf), out SnowflakeSettings? current, out _)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            _current = current!;
        }

        private Task Find(CancellationToken ct) => _refresh.FindAsync(_current, _oldConf, ct);

        private async Task Stop(CancellationToken ct)
        {
            if (_refresh.NothingToDo) { return; }
            // Read now, not in the check: the person may have paused, continued, started or stopped it while the lists were found.
            // One that is still starting, stopping, pausing or continuing is waited for, as the settings change waits for it.
            string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            for (TimeSpan waited = TimeSpan.Zero; state is not null && state.EndsWith("_PENDING", StringComparison.Ordinal) && waited <= SnowflakeSettingsChange.SettleLimit; waited += TimeSpan.FromSeconds(1))
            {
                await (op.Delay ?? Task.Delay)(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            }
            if (state is null) { throw new InvalidOperationException("Puddle Jumper is no longer there."); }
            if (state.EndsWith("_PENDING", StringComparison.Ordinal)) { throw new InvalidOperationException("Puddle Jumper is starting or stopping."); }
            if (state is not ("RUNNING" or "PAUSED")) { return; }   // stopped: the lists are put in for its next start
            _wasPaused = state == "PAUSED";   // a paused proxy's program is still running, with the old lists
            _stopTried = true;   // before the call: a stop that fails part-way is put back by starting it again
            await _service.StopAsync(op.Service, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Waits for a stop that is still going on to finish, then starts it again unless it is still running or paused (a stop that never took),
        /// and pauses it again if it was paused.
        /// </summary>
        private async Task UndoStop(CancellationToken ct)
        {
            if (!_stopTried) { return; }
            string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            // Windows refuses a start until the stop has finished, so a start sent now would be lost and the proxy left stopped.
            for (TimeSpan waited = TimeSpan.Zero; state is not null && state.EndsWith("_PENDING", StringComparison.Ordinal) && waited <= SnowflakeSettingsChange.SettleLimit; waited += TimeSpan.FromSeconds(1))
            {
                await (op.Delay ?? Task.Delay)(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            }
            if (state is null) { return; }
            if (state.EndsWith("_PENDING", StringComparison.Ordinal)) { throw new InvalidOperationException("Sharing did not finish stopping, so it could not be started again."); }
            if (state is not ("RUNNING" or "PAUSED"))
            {
                _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false);
                string why = await op.Runtime.WaitUpAsync(op.Service, _current.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false);
                if (why.Length != 0)
                {
                    // a proxy that was paused is never left sharing: it is paused again, or else stopped, and the failure says which
                    throw new InvalidOperationException($"Sharing did not start again: {why}.{await HeldAsync(ct).ConfigureAwait(false)}");
                }
                state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            }
            if (_wasPaused && state != "PAUSED" && !await _service.HoldPausedAsync(op.Service, ct).ConfigureAwait(false))
            {
                throw new InvalidOperationException("Sharing could not be paused again; it was left stopped.");
            }
        }

        /// <summary>After a start that could not be confirmed: a proxy that was paused is left paused, or else stopped, and the failure says which.</summary>
        private async Task<string> HeldAsync(CancellationToken ct)
        {
            if (!_wasPaused) { return string.Empty; }
            try { return await _service.HoldPausedAsync(op.Service, ct).ConfigureAwait(false) ? " It was left paused." : " It was left stopped."; }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException) { return " It could not be left paused."; }   // the reason before it stays first
        }

        private Task Save(CancellationToken ct)
        {
            _refresh.Save();
            return Task.CompletedTask;
        }

        private Task UndoSave(CancellationToken ct)
        {
            _refresh.UndoSave();
            return Task.CompletedTask;
        }

        private Task Flags(CancellationToken ct)
        {
            _refresh.Flags();
            return Task.CompletedTask;
        }

        private Task UndoFlags(CancellationToken ct)
        {
            _refresh.UndoFlags();
            return Task.CompletedTask;
        }

        private async Task Start(CancellationToken ct)
        {
            if (!_stopTried) { return; }
            _startTried = true;
            _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false);   // a refusal shows as the proxy not answering
            string why = await op.Runtime.WaitUpAsync(op.Service, _current.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false);
            if (why.Length != 0) { throw new InvalidOperationException($"Sharing did not start: {why}."); }
            if (_wasPaused) { await _service.PauseAgainAsync(op.Service, ct).ConfigureAwait(false); }
        }

        private async Task UndoStart(CancellationToken ct)
        {
            // Running or paused, it is stopped so the old lists can be put back; the stop's undo starts it again and pauses it again if it was paused.
            if (_startTried) { await _service.StopAsync(op.Service, ct).ConfigureAwait(false); }
        }
    }

    private IServiceManager Sc => sc;

    private IProxyFiles Files => files;

    private IProxyConf Conf => conf;

    private IProxyLists Lists => lists;

    private IGeoIpSource Source => source;

    private IProxyRuntime Runtime => runtime;

    private string Root => root;

    private IServiceRecords Records => records;

    private string Service => service;

    private Func<TimeSpan, CancellationToken, Task>? Delay => delay;
}
