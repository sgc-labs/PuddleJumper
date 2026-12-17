// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>The proxy's settings file, read and replaced through one handle, never by a path the service account could swap.</summary>
public interface IProxyConf
{
    /// <summary>The file's bytes (at most 8 KB).</summary>
    byte[] Read(string root);

    /// <summary>Replaces the file's whole content: a cut at any moment leaves the old content or the new, never part of each.</summary>
    void Write(string root, byte[] bytes);
}

/// <summary>The proxy's own status page.</summary>
public interface IProxyStatus
{
    /// <summary>The page as a reading, or null when the proxy does not answer, or when anything but the process <paramref name="processId"/> (the proxy's own) listens on the port.</summary>
    Task<SnowflakeReading?> ReadAsync(int port, int processId, CancellationToken cancel);
}

/// <summary>
/// Changes a Snowflake proxy's settings without restarting its service (a port of tools\Snowflake-Settings.ps1). The file is rewritten, the running proxy is asked to read it again, and the change counts as done only when the proxy's
/// own status page shows the new file's SHA-256 (it shows it once it has taken the file; a file it refuses leaves the old one's).
/// Any failure puts back, newest first, what was changed.
/// </summary>
/// <param name="sc">The service manager: sc.exe for changes, Windows' own answers for reads.</param>
/// <param name="files">The proxy's folder (checked, never changed here).</param>
/// <param name="conf">The settings file.</param>
/// <param name="status">The proxy's status page.</param>
/// <param name="runtime">Waiting for a proxy that was started.</param>
/// <param name="root">The proxy's folder.</param>
/// <param name="service">The service's name.</param>
/// <param name="delay">Waits (replaceable in tests).</param>
/// <param name="limits">The proxy's speed limit, when this run may change it.</param>
/// <param name="logs">What is deleted when a run asks for the logs kept so far to go (<c>deleteLogs</c>); none when this PC has no way to.</param>
/// <param name="program">The proxy's program, read only to learn which one is installed. An older one refuses a settings file with a line it does not know, so
/// <c>PauseOnMetered</c> is written only for a program known to read it; without this and <paramref name="pinnedSha256"/> it is never written.</param>
/// <param name="pinnedSha256">The SHA-256 of the program this app was built with.</param>
public sealed class SnowflakeSettingsChange(IServiceManager sc, IProxyFiles files, IProxyConf conf, IProxyStatus status, IProxyRuntime runtime, string root,
    string service = SnowflakeProxy.ServiceName, Func<TimeSpan, CancellationToken, Task>? delay = null, ISpeedLimits? limits = null, IKeptLogs? logs = null,
    IProxyProgram? program = null, string? pinnedSha256 = null, IReadOnlyCollection<string>? earlierMeteredSha256 = null) : IElevatedOperation
{
    /// <summary>The name on the allowlist.</summary>
    public const string OperationName = SupportVocabulary.SettingsOperationName;

    /// <summary>The sentence of the last step of a run that deletes the logs kept so far (the progress window shows it; the support log names it).</summary>
    public const string DeleteLogsStep = SupportVocabulary.DeleteLogsStepSentence;

    /// <summary>How long a service that is starting, stopping, pausing or continuing has to settle before nothing is changed.</summary>
    public static readonly TimeSpan SettleLimit = TimeSpan.FromSeconds(30);

    /// <summary>How long the proxy has to show that it took the new file.</summary>
    public static readonly TimeSpan TakeLimit = TimeSpan.FromSeconds(15);

    private static readonly string[] Optional = ["capacity", "capGB", "capDay", "capSpread", "pauseOnBattery", "enabled", "rateMbit", "keepLogs", "deleteLogs", "pauseOnMetered"];

    /// <inheritdoc />
    public string Name => OperationName;

    /// <inheritdoc />
    public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
    {
        ElevatedArgs.Keys(args, [], Optional);
        if (args.Count == 0) { throw new ArgumentException("Nothing to set."); }
        Changes changes = new(
            args.ContainsKey("capacity") ? ElevatedArgs.Number(args, "capacity") : null,
            args.ContainsKey("capGB") ? ElevatedArgs.Number(args, "capGB") : null,
            args.ContainsKey("capDay") ? ElevatedArgs.Number(args, "capDay") : null,
            args.ContainsKey("capSpread") ? ElevatedArgs.Bool(args, "capSpread") : null,
            args.ContainsKey("pauseOnBattery") ? ElevatedArgs.Bool(args, "pauseOnBattery") : null,
            args.ContainsKey("enabled") ? ElevatedArgs.Bool(args, "enabled") : null,
            args.ContainsKey("rateMbit") ? ElevatedArgs.Number(args, "rateMbit") : null,
            args.ContainsKey("keepLogs") ? ElevatedArgs.Bool(args, "keepLogs") : null,
            args.ContainsKey("deleteLogs") && ElevatedArgs.Bool(args, "deleteLogs"),
            args.ContainsKey("pauseOnMetered") ? ElevatedArgs.Bool(args, "pauseOnMetered") : null);
        if (changes.RateMbit is < 0 or > SnowflakeProxy.MostMbit) { throw new ArgumentException("The speed limit is out of range."); }
        if (changes.RateMbit is not null && limits is null) { throw new InvalidOperationException("Speed limits are not available here."); }
        // Logs are only ever deleted for a proxy that keeps none: the request says so itself, so a request that would delete the log of a proxy that goes on writing one is not understood.
        if (changes.DeleteLogs && changes.KeepLogs is not false) { throw new ArgumentException("Logs are deleted only together with keepLogs false."); }
        if (changes.DeleteLogs && logs is null) { throw new InvalidOperationException("Deleting logs is not available here."); }
        _ = SnowflakeConf.Write(changes.ApplyTo(SnowflakeSettings.Default(SnowflakePorts.Lowest)));   // throws for a value out of range
        _ = SnowflakeServiceCommands.Create(service, "x", SnowflakeLayout.ImagePath(root));         // and for a name that is not plain
        return new Run(this, changes).Steps();
    }

    private sealed record Changes(int? Capacity, int? CapGB, int? CapDay, bool? CapSpread, bool? PauseOnBattery, bool? Enabled, int? RateMbit = null, bool? KeepLogs = null, bool DeleteLogs = false, bool? PauseOnMetered = null)
    {
        public SnowflakeSettings ApplyTo(SnowflakeSettings s) => s with
        {
            Capacity = Capacity ?? s.Capacity,
            CapGB = CapGB ?? s.CapGB,
            CapDay = CapDay ?? s.CapDay,
            CapSpread = CapSpread ?? s.CapSpread,
            PauseOnBattery = PauseOnBattery ?? s.PauseOnBattery,
            Enabled = Enabled ?? s.Enabled,
            KeepLogs = KeepLogs ?? s.KeepLogs,
            PauseOnMetered = PauseOnMetered ?? s.PauseOnMetered,
        };
    }

    private sealed class Run(SnowflakeSettingsChange op, Changes changes)
    {
        private readonly SnowflakeService _service = new(op.Sc, op.Delay);
        private SnowflakeSettings _current = SnowflakeSettings.Default(SnowflakePorts.Lowest);
        private SnowflakeSettings _new = SnowflakeSettings.Default(SnowflakePorts.Lowest);
        private byte[] _oldBytes = [], _newBytes = [];
        private bool _changed, _running, _wroteConf, _startedByUs, _stopTried;
        private string _stateBefore = string.Empty;
        private SpeedLimit? _limitNow;
        private string _limitDone = string.Empty;
        private int _pid;
        private string _typeWas = string.Empty;

        public List<ElevatedStep> Steps()
        {
            List<ElevatedStep> steps =
            [
                new("Checking this is your Puddle Jumper", Check, Checks: true),
                new("Waiting for Puddle Jumper to be ready", Settle, Checks: true),
                new("Saving your settings", Save, Restore),
            ];
            // only what this save changes is said in the progress window: the two steps below do nothing at all for a save that leaves them as they are (#32)
            if (changes.RateMbit is not null) { steps.Add(new("Setting how fast it can send", Limit, UndoLimit)); }
            if (changes.Enabled is not null) { steps.Add(new("Setting whether it starts with Windows", StartType, UndoStartType)); }
            steps.Add(new("Making Puddle Jumper use them", Apply, UndoApply));
            // Last: only once the proxy has taken the new file does it let go of its logs, and nothing is deleted from a run that failed before then.
            // Not put back (there is nothing to put back): a run cut short after it began says it could not be finished, and the same button finishes it.
            if (changes.DeleteLogs) { steps.Add(new ElevatedStep(DeleteLogsStep, DeleteKept, Irreversible: true)); }
            return steps;
        }

        private async Task DeleteKept(CancellationToken ct)
        {
            await op.Logs!.DeleteProxyLogsAsync(op.Root, ct).ConfigureAwait(false);
            op.Logs.DeleteSupportLog();
        }

        private async Task Check(CancellationToken ct)
        {
            if (await _service.StateAsync(op.Service, ct).ConfigureAwait(false) is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
            string? image = _service.Config(op.Service, ct)?.ImagePath;
            if (!string.Equals(image, SnowflakeLayout.ImagePath(op.Root), StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            if (op.Files.FolderProblem(op.Root) is not null) { throw new ElevatedRefusal(ElevatedWhy.FolderNotSafe); }
            if (!SnowflakeLayout.MarkerIsFor(op.Files.ReadMarker(op.Root), op.Service)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            if (changes.RateMbit is not null && op.Limits!.Find(SnowflakeProxy.SpeedLimitName(op.Service)) is { } limit)
            {
                if (!string.Equals(limit.ExePath, Path.Combine(op.Root, SnowflakeLayout.ExeName), StringComparison.OrdinalIgnoreCase)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
                _limitNow = limit;
            }
            _oldBytes = op.Conf.Read(op.Root);
            if (!SnowflakeConf.TryParse(Encoding.ASCII.GetString(_oldBytes), out SnowflakeSettings? current, out _)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            _current = current!;
            _new = changes.ApplyTo(_current);
            // The program installed by an earlier version refuses a settings file with a line it does not know, and would not start again after a restart.
            if (_new.PauseOnMetered && !op.ProgramReadsMetered())
            {
                if (changes.PauseOnMetered == true) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
                _new = _new with { PauseOnMetered = false };   // already in the file: it is taken out, never written again
            }
            _newBytes = Encoding.ASCII.GetBytes(SnowflakeConf.Write(_new));   // ASCII, no byte-order mark: the proxy refuses one
            _changed = _new != _current;
        }

        private async Task Settle(CancellationToken ct)
        {
            // A service that is starting, stopping, pausing or continuing may read the file at any moment, so whether it takes the
            // old or the new one cannot be told: wait until it settles, or change nothing.
            string? state = null;
            for (TimeSpan waited = TimeSpan.Zero; waited <= SettleLimit; waited += TimeSpan.FromSeconds(1))
            {
                state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
                if (state is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
                if (!state.EndsWith("_PENDING", StringComparison.Ordinal)) { break; }
                await op.WaitAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
            }
            if (state is null || state.EndsWith("_PENDING", StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.ProxyBusy); }
            _running = state is "RUNNING" or "PAUSED";
            _stateBefore = state;
            _pid = await _service.ProcessIdAsync(op.Service, ct).ConfigureAwait(false);
        }

        private Task Save(CancellationToken ct)
        {
            if (!_changed) { return Task.CompletedTask; }
            op.Conf.Write(op.Root, _newBytes);
            _wroteConf = true;
            return Task.CompletedTask;
        }

        private async Task Restore(CancellationToken ct)
        {
            if (!_wroteConf) { return; }
            op.Conf.Write(op.Root, _oldBytes);
            _wroteConf = false;
            if (await IsRunningOrPausedAsync(ct).ConfigureAwait(false)) { await _service.RunAsync(SnowflakeServiceCommands.ParamChange(op.Service), "asking Puddle Jumper to read its old settings again", ct).ConfigureAwait(false); }
        }

        private Task Limit(CancellationToken ct)
        {
            if (changes.RateMbit is not { } mbit) { return Task.CompletedTask; }
            string name = SnowflakeProxy.SpeedLimitName(op.Service);
            long want = mbit * 1_000_000L;
            if (_limitNow is null)
            {
                if (want == 0) { return Task.CompletedTask; }
                _limitDone = "made";
                op.Limits!.Create(name, Path.Combine(op.Root, SnowflakeLayout.ExeName), want);
            }
            else if (want == 0)
            {
                _limitDone = "removed";
                op.Limits!.Remove(name);
            }
            else if (_limitNow.BitsPerSecond != want)
            {
                _limitDone = "changed";
                op.Limits!.SetRate(name, want);
            }
            return Task.CompletedTask;
        }

        private Task UndoLimit(CancellationToken ct)
        {
            string name = SnowflakeProxy.SpeedLimitName(op.Service);
            switch (_limitDone)
            {
                case "made": op.Limits!.Remove(name); break;
                case "removed" when op.Limits!.Find(name) is null: op.Limits.Create(name, _limitNow!.ExePath, _limitNow.BitsPerSecond); break;   // not when the removal itself failed and the limit is still there
                case "changed": op.Limits!.SetRate(name, _limitNow!.BitsPerSecond); break;
            }
            _limitDone = string.Empty;
            return Task.CompletedTask;
        }

        private async Task StartType(CancellationToken ct)
        {
            if (changes.Enabled is not { } enabled) { return; }
            string wanted = enabled ? "delayed-auto" : "demand";
            string was = _service.Config(op.Service, ct)?.StartType ?? throw new InvalidOperationException("Puddle Jumper's start type could not be read.");
            if (was == wanted) { return; }
            await _service.RunAsync(SnowflakeServiceCommands.StartType(op.Service, wanted), "setting whether it starts with Windows", ct).ConfigureAwait(false);
            _typeWas = was;
        }

        private async Task UndoStartType(CancellationToken ct)
        {
            if (_typeWas.Length == 0) { return; }
            await _service.RunAsync(SnowflakeServiceCommands.StartType(op.Service, _typeWas), "putting the start type back", ct).ConfigureAwait(false);
            _typeWas = string.Empty;
        }

        private async Task Apply(CancellationToken ct)
        {
            if (changes.Enabled == false)
            {
                _stopTried = true;   // before the call: a stop that fails part-way is put back by starting the proxy again
                await _service.StopAsync(op.Service, ct).ConfigureAwait(false);   // off: stopped, and it no longer starts with Windows
                return;
            }
            if (_running && _changed)
            {
                if (!await IsRunningOrPausedAsync(ct).ConfigureAwait(false)) { throw new InvalidOperationException("Puddle Jumper is no longer running."); }
                await _service.RunAsync(SnowflakeServiceCommands.ParamChange(op.Service), "asking Puddle Jumper to read its settings again", ct).ConfigureAwait(false);
                if (!await TookAsync(ct).ConfigureAwait(false)) { throw new InvalidOperationException("Puddle Jumper did not show that it took the new settings."); }
                if (await _service.ProcessIdAsync(op.Service, ct).ConfigureAwait(false) != _pid) { throw new InvalidOperationException("Puddle Jumper restarted, which it should not have."); }
            }
            else if (!_running && changes.Enabled == true)
            {
                _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false);
                _startedByUs = true;   // a failure from here on stops it again, as it was
                string why = await op.Runtime.WaitUpAsync(op.Service, _new.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false);
                if (why.Length != 0) { throw new InvalidOperationException($"Sharing did not start: {why}."); }
            }
        }

        private async Task UndoApply(CancellationToken ct)
        {
            if (_startedByUs) { await _service.StopAsync(op.Service, ct).ConfigureAwait(false); }
            if (!_stopTried) { return; }
            // The stop was sent and did not finish in time (or the step failed some other way after it): a proxy that was running is running again, as it was.
            string? now = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            for (TimeSpan waited = TimeSpan.Zero; now is not null && now.EndsWith("_PENDING", StringComparison.Ordinal) && waited <= SettleLimit; waited += TimeSpan.FromSeconds(1))
            {
                await op.WaitAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                now = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            }
            if (_stateBefore == "RUNNING" && now == "STOPPED")
            {
                _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false);
                string why = await op.Runtime.WaitUpAsync(op.Service, _new.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false);
                if (why.Length != 0) { throw new InvalidOperationException($"Sharing did not start again: {why}."); }
            }
            else if (_stateBefore == "PAUSED" && now != "PAUSED") { throw new InvalidOperationException("Puddle Jumper cannot be put back paused."); }
            else if (now is null || now.EndsWith("_PENDING", StringComparison.Ordinal)) { throw new InvalidOperationException("Puddle Jumper's state could not be put back."); }
        }

        private async Task<bool> TookAsync(CancellationToken ct)
        {
            string wantSha = SnowflakeLayout.Sha256(_newBytes);
            for (TimeSpan waited = TimeSpan.Zero; waited < TakeLimit; waited += TimeSpan.FromSeconds(1))
            {
                await op.WaitAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                SnowflakeReading? reading = await op.Status.ReadAsync(_new.MetricsPort, _pid, ct).ConfigureAwait(false);
                if (reading is null || !string.Equals(reading.SettingsSha256, wantSha, StringComparison.Ordinal)) { continue; }
                if (_new.CapGB != _current.CapGB && reading.CapKB != (long)_new.CapGB * 1_000_000) { continue; }   // KB means 1000 bytes (docs/proxy-host-facts.md)
                return true;
            }
            return false;
        }

        private async Task<bool> IsRunningOrPausedAsync(CancellationToken ct) =>
            await _service.StateAsync(op.Service, ct).ConfigureAwait(false) is "RUNNING" or "PAUSED";
    }

    private IServiceManager Sc => sc;

    private IProxyFiles Files => files;

    private IProxyConf Conf => conf;

    private ISpeedLimits? Limits => limits;

    private IKeptLogs? Logs => logs;

    private IProxyStatus Status => status;

    private IProxyRuntime Runtime => runtime;

    private string Root => root;

    private string Service => service;

    private bool ProgramReadsMetered()
    {
        if (program is null || pinnedSha256 is null) { return false; }
        try { return program.Read(root, SnowflakeLayout.ExeName) is { } installed
            && (SnowflakeLayout.IsPinned(installed, pinnedSha256) || (earlierMeteredSha256 ?? SnowflakeOperations.EarlierMeteredExeSha256).Any(sha => SnowflakeLayout.IsPinned(installed, sha))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }   // a program that cannot be read is not known to be it
    }

    private Task WaitAsync(TimeSpan time, CancellationToken cancel) => (delay ?? Task.Delay)(time, cancel);

    private Func<TimeSpan, CancellationToken, Task>? Delay => delay;
}

/// <summary>
/// The settings file on the real disk, opened once relative to the proxy's folder (never by a path a link could redirect). A write goes to a new
/// file beside it and takes the old one's place in one step (<see cref="WriteThenRename"/>), so a cut leaves the old file or the new one, whole.
/// </summary>
public sealed class ProxyConfFile : IProxyConf
{
    private const int MostBytes = 8192;

    // Only the owner is set (to administrators, not whoever runs this): the permissions are inherited from the folder, as setup's own files are.
    private const string FileSddl = "O:BAG:SY";

    /// <inheritdoc />
    public byte[] Read(string root)
    {
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        using SafeNode file = SafeFs.OpenChild(folder, SnowflakeLayout.ConfName, directory: false, SafeAccess.Read);
        return SafeFs.ReadAll(file, MostBytes);
    }

    /// <inheritdoc />
    public void Write(string root, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length > MostBytes) { throw new ArgumentException("Not a settings file.", nameof(bytes)); }
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        using (SafeFs.OpenChild(folder, SnowflakeLayout.ConfName, directory: false)) { }   // there, and no link: a file that is missing is not made here
        SafeFs.EnablePrivileges();   // setting the owner of the new file needs them
        WriteThenRename.Replace(folder, SnowflakeLayout.ConfName, bytes, SafeFs.FromSddl(FileSddl));
    }
}

/// <summary>The proxy's status page on 127.0.0.1.</summary>
public sealed class ProxyStatusReader : IProxyStatus
{
    /// <inheritdoc />
    public Task<SnowflakeReading?> ReadAsync(int port, int processId, CancellationToken cancel)
    {
        string? problem;
        try { problem = ProxyListeners.Problem(ProxyListeners.Read(), port, processId); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidDataException) { problem = "Windows would not say what listens on its port"; }
        return problem is null ? SnowflakeProxy.FetchAsync(port, processId, cancel) : Task.FromResult<SnowflakeReading?>(null);   // not the proxy's own page: not believed
    }
}
