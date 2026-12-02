// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;

namespace Midway.Core;

/// <summary>
/// Puts the lists that tell which country each visitor is in (geoip and geoip6) into a proxy that has none, or a newer pair into one
/// that has older ones, and makes the proxy use them. The proxy reads its lists when its service starts (its settings reload does not
/// re-read a file whose name has not changed), so a running proxy is stopped for a moment and started again: the people connected
/// at that moment are dropped. A proxy that is stopped or paused is left as it is and uses them the next time it starts. Nothing
/// is changed when the source has no lists; a pair that is not newer than the one in place changes nothing either. Any failure
/// puts back, newest first, what was changed.
/// </summary>
/// <param name="sc">sc.exe.</param>
/// <param name="files">The proxy's folder (checked, never changed here).</param>
/// <param name="conf">The settings file.</param>
/// <param name="lists">The lists in the proxy's folder.</param>
/// <param name="source">Where the new lists come from.</param>
/// <param name="runtime">Waiting for a proxy that was started.</param>
/// <param name="root">The proxy's folder.</param>
/// <param name="service">The service's name.</param>
/// <param name="delay">Waits (replaceable in tests).</param>
public sealed class SnowflakeGeoIpUpdate(IScRunner sc, IProxyFiles files, IProxyConf conf, IProxyLists lists, IGeoIpSource source, IProxyRuntime runtime, string root,
    string service = SnowflakeProxy.ServiceName, Func<TimeSpan, CancellationToken, Task>? delay = null) : IElevatedOperation
{
    /// <summary>The name on the allowlist.</summary>
    public const string OperationName = "snowflake-geoip";

    /// <inheritdoc />
    public string Name => OperationName;

    /// <inheritdoc />
    public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
    {
        ElevatedArgs.Keys(args, []);
        _ = SnowflakeServiceCommands.Create(service, "x", SnowflakeLayout.ImagePath(root));   // throws for a name that is not plain
        return new Run(this).Steps();
    }

    private sealed class Run(SnowflakeGeoIpUpdate op)
    {
        private readonly SnowflakeService _service = new(op.Sc, op.Delay);
        private SnowflakeSettings _current = SnowflakeSettings.Default(SnowflakePorts.Lowest);
        private byte[] _oldConf = [];
        private GeoIpFiles? _new;
        private byte[]? _old4, _old6;
        private bool _writeFiles, _setFlags, _wasRunning, _stopTried, _startTried, _wrote4, _wrote6, _wroteConf;

        private bool NothingToDo => !_writeFiles && !_setFlags;

        public IReadOnlyList<ElevatedStep> Steps() =>
        [
            new("Checking this is your proxy", Check, Checks: true),
            new("Looking for a newer list of countries", Find, Checks: true),
            new("Stopping the proxy for a moment, if it is running", Stop, UndoStop),
            new("Saving the list of countries", Save, UndoSave),
            new("Telling the proxy to use it", Flags, UndoFlags),
            new("Starting the proxy again, if it was running", Start, UndoStart),
        ];

        private async Task Check(CancellationToken ct)
        {
            string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            if (state is null) { throw new InvalidOperationException("No proxy of this name was found."); }
            if (state.EndsWith("_PENDING", StringComparison.Ordinal)) { throw new InvalidOperationException("The proxy's service is starting or stopping."); }
            ScResult config = await op.Sc.RunAsync(SnowflakeServiceCommands.QueryConfig(op.Service), ct).ConfigureAwait(false);
            string? image = config.Ok ? SnowflakeServiceCommands.ParseImagePath(config.Output) : null;
            if (!string.Equals(image, SnowflakeLayout.ImagePath(op.Root), StringComparison.Ordinal)) { throw new InvalidOperationException("The service does not run this proxy."); }
            if (op.Files.FolderProblem(op.Root) is { } problem) { throw new InvalidOperationException(problem); }
            if (!SnowflakeLayout.MarkerIsFor(op.Files.ReadMarker(op.Root), op.Service)) { throw new InvalidOperationException("The folder was not set up by Midway for this proxy."); }
            _oldConf = op.Conf.Read(op.Root);
            if (!SnowflakeConf.TryParse(Encoding.ASCII.GetString(_oldConf), out SnowflakeSettings? current, out string why)) { throw new InvalidOperationException($"The settings file is not one Midway wrote ({why})."); }
            _current = current!;
            _wasRunning = state == "RUNNING";
        }

        private async Task Find(CancellationToken ct)
        {
            GeoIpFiles found = await op.Source.FetchAsync(ct).ConfigureAwait(false) ?? throw new InvalidOperationException("There is no list of countries to put in.");
            if (GeoIpLists.Problem(found) is { } bad) { throw new InvalidOperationException($"The list of countries is not one the proxy can read: {bad}."); }
            _old4 = op.Lists.Read(op.Root, GeoIpLists.V4Name);
            _old6 = op.Lists.Read(op.Root, GeoIpLists.V6Name);
            bool inPlace = _old4 is not null && _old6 is not null && GeoIpLists.Problem(_old4, v6: false) is null && GeoIpLists.Problem(_old6, v6: true) is null;
            // A pair in place is replaced only by one known to be newer: never by the same, an older, or one whose age cannot be told.
            _writeFiles = !inPlace || IsNewer(found, _old4!, _old6!);
            _setFlags = !(_current.GeoIP && _current.GeoIPv6);
            _new = _writeFiles ? found : null;
        }

        private static bool IsNewer(GeoIpFiles found, byte[] old4, byte[] old6)
        {
            if (found.V4.AsSpan().SequenceEqual(old4) && found.V6.AsSpan().SequenceEqual(old6)) { return false; }
            if (found.Generated is not { } made) { return false; }
            DateTime? a = GeoIpLists.GeneratedOn(old4), b = GeoIpLists.GeneratedOn(old6);
            DateTime? had = a is { } x && b is { } y ? (x < y ? x : y) : null;
            return had is null || made > had;
        }

        private async Task Stop(CancellationToken ct)
        {
            if (NothingToDo || !_wasRunning) { return; }
            _stopTried = true;   // before the call: a stop that fails part-way is put back by starting it again
            await _service.StopAsync(op.Service, ct).ConfigureAwait(false);
        }

        private async Task UndoStop(CancellationToken ct)
        {
            if (!_stopTried) { return; }
            string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            if (state is null or "RUNNING") { return; }
            _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false);
            string why = await op.Runtime.WaitUpAsync(op.Service, _current.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false);
            if (why.Length != 0) { throw new InvalidOperationException($"The proxy did not start again: {why}."); }
        }

        private Task Save(CancellationToken ct)
        {
            if (!_writeFiles) { return Task.CompletedTask; }
            _wrote4 = true;   // before each call: a write that fails part-way is put back
            op.Lists.Write(op.Root, GeoIpLists.V4Name, _new!.V4);
            _wrote6 = true;
            op.Lists.Write(op.Root, GeoIpLists.V6Name, _new.V6);
            return Task.CompletedTask;
        }

        private Task UndoSave(CancellationToken ct)
        {
            // newest first, and each as it was: put back what was there, or taken away when there was nothing
            if (_wrote6) { PutBack(GeoIpLists.V6Name, _old6); _wrote6 = false; }
            if (_wrote4) { PutBack(GeoIpLists.V4Name, _old4); _wrote4 = false; }
            return Task.CompletedTask;
        }

        private void PutBack(string name, byte[]? was)
        {
            if (was is null) { op.Lists.Delete(op.Root, name); }
            else { op.Lists.Write(op.Root, name, was); }
        }

        private Task Flags(CancellationToken ct)
        {
            if (!_setFlags) { return Task.CompletedTask; }
            _wroteConf = true;
            op.Conf.Write(op.Root, Encoding.ASCII.GetBytes(SnowflakeConf.Write(_current with { GeoIP = true, GeoIPv6 = true })));   // ASCII, no byte-order mark: the proxy refuses one
            return Task.CompletedTask;
        }

        private Task UndoFlags(CancellationToken ct)
        {
            if (_wroteConf) { op.Conf.Write(op.Root, _oldConf); _wroteConf = false; }
            return Task.CompletedTask;
        }

        private async Task Start(CancellationToken ct)
        {
            if (!_stopTried) { return; }
            _startTried = true;
            _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false);   // a refusal shows as the proxy not answering
            string why = await op.Runtime.WaitUpAsync(op.Service, _current.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false);
            if (why.Length != 0) { throw new InvalidOperationException($"The proxy did not start: {why}."); }
        }

        private async Task UndoStart(CancellationToken ct)
        {
            if (_startTried) { await _service.StopAsync(op.Service, ct).ConfigureAwait(false); }   // so the old lists can be put back, and the first step's undo starts it again
        }
    }

    private IScRunner Sc => sc;

    private IProxyFiles Files => files;

    private IProxyConf Conf => conf;

    private IProxyLists Lists => lists;

    private IGeoIpSource Source => source;

    private IProxyRuntime Runtime => runtime;

    private string Root => root;

    private string Service => service;

    private Func<TimeSpan, CancellationToken, Task>? Delay => delay;
}
