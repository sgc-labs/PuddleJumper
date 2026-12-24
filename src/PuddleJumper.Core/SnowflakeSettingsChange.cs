// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>The proxy's settings file, read and replaced through one handle, never by a path the service account could swap.</summary>
public interface IProxyConf
{
    /// <summary>The file's bytes (at most 8 KB).</summary>
    byte[] Read(string root);

    /// <summary>The same for a step's check, which asks for another try while another program holds the file.</summary>
    /// <exception cref="ElevatedRefusal">Another program holds it just now.</exception>
    sealed byte[] CheckedRead(string root)
    {
        try { return Read(root); }
        catch (IOException e) when (KeptSharing.IsHeld(e)) { throw new ElevatedRefusal(ElevatedWhy.FileInUse); }
    }

    /// <summary>Replaces the file's whole content: a cut at any moment leaves the old content or the new, never part of each.</summary>
    void Write(string root, byte[] bytes);

    /// <summary>As <see cref="Write"/>, and makes the file where there is none: only for settings that were lost.</summary>
    void Restore(string root, byte[] bytes);
}

/// <summary>The proxy's own status page.</summary>
public interface IProxyStatus
{
    /// <summary>The page as a reading, or null when the proxy does not answer, or when anything but the process <paramref name="processId"/> (the proxy's own) listens on the port.</summary>
    Task<SnowflakeReading?> ReadAsync(int port, int processId, CancellationToken cancel);
}

/// <summary>
/// Changes a Snowflake proxy's settings without restarting its service (a port of tools\Snowflake-Settings.ps1). It rewrites the settings file and asks the running proxy to reread it.
/// The change counts as done only when the status page shows the new file's SHA-256; a file the proxy refuses leaves the old hash there.
/// If any step fails, the earlier steps are undone, newest first.
/// <para>After a settings reset sharing waits for a save (<see cref="ProxyStop.SettingsReset"/>), and only a request that says <see cref="AfterResetArgument"/> ends that
/// wait: its window has shown the settings as they are now. Any administrator of the PC may make it while the stop says so, since the one account may be a standard
/// one or somebody's who never signs in, and one that changes nothing counts. The wait ends last, once the settings are saved and a program that is up has taken
/// them, so a run that fails leaves it. It never starts sharing.</para>
/// </summary>
/// <param name="files">The proxy's folder; checked, never changed here.</param>
/// <param name="records">The record on the service that says whose it is; read, never written here.</param>
/// <param name="stop">The file that keeps the person's stop: read, and made an ordinary one after a settings reset.</param>
/// <param name="program">Read only to learn which program is installed. Older programs refuse a settings file with an unknown line, so <c>PauseOnMetered</c> and <c>RateMbit</c> are added only for a program known to read them, and never without both this and <paramref name="pinnedSha256"/>. A line already there is kept unless the request turns it off.</param>
/// <param name="pinnedSha256">The SHA-256 of the program this app was built with.</param>
public sealed class SnowflakeSettingsChange(IServiceManager sc, IProxyFiles files, IProxyConf conf, IProxyStatus status, IProxyRuntime runtime, string root, IServiceRecords records, IProxyStop stop,
    string service = SnowflakeProxy.ServiceName, Func<TimeSpan, CancellationToken, Task>? delay = null, ISpeedLimits? limits = null, IKeptLogs? logs = null,
    IProxyProgram? program = null, string? pinnedSha256 = null, IReadOnlyCollection<string>? earlierMeteredSha256 = null, Func<bool>? home = null) : IElevatedOperation
{
    private readonly OldSpeedLimit _oldLimit = new(limits, service, root, home);

    /// <summary>The name on the allowlist.</summary>
    public const string OperationName = SupportVocabulary.SettingsOperationName;

    /// <summary>The sentence of the last step of a run that deletes the logs kept so far (the progress window shows it; the support log names it).</summary>
    public const string DeleteLogsStep = SupportVocabulary.DeleteLogsStepSentence;

    /// <summary>
    /// The argument, always true, of a save made in a window that showed the settings as a reset left them. It goes with the data limit the window showed, changed or not:
    /// that number is what is saved, so no window ends a wait on a limit nobody saw.
    /// </summary>
    public const string AfterResetArgument = "afterReset";

    /// <summary>How long a service that is starting, stopping, pausing or continuing has to settle before nothing is changed.</summary>
    public static readonly TimeSpan SettleLimit = TimeSpan.FromSeconds(30);

    /// <summary>How long the proxy has to show that it took the new file.</summary>
    public static readonly TimeSpan TakeLimit = TimeSpan.FromSeconds(15);

    private static readonly string[] Optional = ["capacity", "capGB", "capDay", "capSpread", "pauseOnBattery", "enabled", "rateMbit", "keepLogs", "deleteLogs", "pauseOnMetered", AfterResetArgument];

    /// <inheritdoc />
    public string Name => OperationName;

    /// <inheritdoc />
    public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
    {
        ElevatedArgs.Keys(args, ["userSid"], Optional);
        string userSid = ElevatedArgs.Text(args, "userSid");
        _ = ServiceSddl.Trustee(userSid);   // throws for anything but a local or domain account
        if (args.Count == 1) { throw new ArgumentException("Nothing to set."); }
        bool afterReset = args.ContainsKey(AfterResetArgument);
        if (afterReset && !ElevatedArgs.Bool(args, AfterResetArgument)) { throw new ArgumentException("Not a save after a reset."); }
        if (afterReset && !args.ContainsKey("capGB")) { throw new ArgumentException("A save after a reset says the data limit."); }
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
        if (changes.RateMbit is < 0 or > SnowflakeProxy.MaxMbit) { throw new ArgumentException("The speed limit is out of range."); }
        // Logs are deleted only for a proxy that keeps none, so a request to delete logs must also say keepLogs is false.
        if (changes.DeleteLogs && changes.KeepLogs is not false) { throw new ArgumentException("Logs are deleted only together with keepLogs false."); }
        if (changes.DeleteLogs && logs is null) { throw new InvalidOperationException("Deleting logs is not available here."); }
        _ = SnowflakeConf.Write(changes.ApplyTo(SnowflakeSettings.Default(SnowflakePorts.Lowest)));   // throws for a value out of range
        _ = SnowflakeServiceCommands.Create(service, "x", SnowflakeLayout.ImagePath(root));         // and for a name that is not plain
        return new Run(this, changes, userSid, afterReset).Steps();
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
            RateMbit = RateMbit ?? s.RateMbit,
        };
    }

    private sealed class Run(SnowflakeSettingsChange op, Changes changes, string userSid, bool afterReset)
    {
        private readonly SnowflakeService _service = new(op.Sc, op.Delay);
        private SnowflakeSettings _current = SnowflakeSettings.Default(SnowflakePorts.Lowest);
        private SnowflakeSettings _new = SnowflakeSettings.Default(SnowflakePorts.Lowest);
        private byte[] _oldBytes = [], _newBytes = [];
        private bool _endsWait, _changed, _running, _wroteConf, _startedByUs, _stopTried;
        private string _stateBefore = string.Empty;
        private SpeedLimit? _limitNow;
        private bool _limitTouched, _limitTaken;
        private int _pid;
        private string _typeWas = string.Empty;

        public List<ElevatedStep> Steps()
        {
            List<ElevatedStep> steps =
            [
                new("Checking that this sharing is yours", Check, Checks: true),
                new("Waiting for Puddle Jumper to be ready", Settle, Checks: true),
                new("Saving your settings", Save, Restore),
            ];
            // Only the changes in this save appear in the progress window. The two steps below do nothing when the save leaves them alone.
            if (changes.RateMbit is not null) { steps.Add(new("Setting how fast it can send", Limit, UndoLimit)); }
            if (changes.Enabled is not null) { steps.Add(new("Setting whether it starts with Windows", StartType, UndoStartType)); }
            steps.Add(new("Making Puddle Jumper use them", Apply, UndoApply));
            // Last, so nothing is deleted if an earlier step failed: the proxy lets go of its logs only after it has taken the new file.
            // Not undone, since there is nothing to restore. A run cut short says it could not be finished, and the same button finishes it.
            if (changes.DeleteLogs) { steps.Add(new ElevatedStep(DeleteLogsStep, DeleteKept, Irreversible: true)); }
            return steps;
        }

        private async Task DeleteKept(CancellationToken ct)
        {
            await op.Logs!.DeleteProxyLogsAsync(op.Root, ct).ConfigureAwait(false);
            op.Logs.DeleteSupportLog();
            EndWait();
        }

        /// <summary>
        /// The very last thing a run does, so nothing after it can fail and put the old settings back with the wait over. The settings are looked at once more: if they
        /// are no longer the ones this run saved, they may have been reset again.
        /// </summary>
        private void EndWait()
        {
            if (!_endsWait) { return; }
            if (!op.Conf.Read(op.Root).AsSpan().SequenceEqual(Saved)) { throw new InvalidOperationException("The settings changed while they were being saved."); }
            op.Stop.EndReset(op.Root);
        }

        /// <summary>What the settings file holds once this run has saved: the file as it was found when nothing in it changes.</summary>
        private byte[] Saved => _changed ? _newBytes : _oldBytes;

        private async Task Check(CancellationToken ct)
        {
            if (await _service.StateAsync(op.Service, ct).ConfigureAwait(false) is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
            string? image = _service.Config(op.Service, ct)?.ImagePath;
            if (!string.Equals(image, SnowflakeLayout.ImagePath(op.Root), StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            if (op.Files.FolderProblem(op.Root) is not null) { throw new ElevatedRefusal(ElevatedWhy.FolderNotSafe); }
            if (!SnowflakeLayout.IsPuddleJumpers(op.Files.CheckedMarker(op.Root), op.Service, op.Records)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            _endsWait = afterReset && WaitsForASave();
            // The person is the one who set it up: the service lets them start, stop and pause it (the helper itself already refused any account but the app's).
            // While sharing waits for a save it may be any account that can approve the helper as itself, which is an administrator's.
            if (!_endsWait) { await _service.RequireThePersonsAsync(op.Service, userSid, ct).ConfigureAwait(false); }
            // An earlier version's speed limit in Windows. When a new one is being set, Windows must say whether there is one: it could be the lower.
            if (changes.RateMbit is not null) { _limitNow = op._oldLimit.Find(); }
            else { _ = op._oldLimit.TryFind(out _limitNow); }
            _oldBytes = op.Conf.CheckedRead(op.Root);
            if (!SnowflakeConf.TryParse(Encoding.ASCII.GetString(_oldBytes), out SnowflakeSettings? current, out _)) { throw new ElevatedRefusal(ElevatedWhy.SettingsNotUsable); }
            _current = current!;
            _new = changes.ApplyTo(_current);
            // The program installed by an earlier version refuses a settings file with a line it does not know, and would not start again after a restart.
            // So the line is added only for a program known to read it. A line already in the file stays as it is: the program there reads the file it always read.
            if (_new.PauseOnMetered && !_current.PauseOnMetered && !op.ProgramReadsMetered()) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            // The speed limit's line is newer still: only the program this app was built with is known to read it.
            if (_new.RateMbit > 0 && _current.RateMbit == 0 && !op.ProgramIsPinned()) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            if (changes.RateMbit is null && _limitNow is not null)
            {
                // Nothing was asked of the speed limit, so what holds now goes on: the program takes the Windows one over where it can, or that one is left alone.
                if (op.ProgramIsPinned()) { _new = _new with { RateMbit = OldSpeedLimit.Lower(_current.RateMbit, op._oldLimit.Counts(_limitNow)) }; }
                else { _limitNow = null; }
            }
            _newBytes = Encoding.ASCII.GetBytes(SnowflakeConf.Write(_new));   // ASCII, no byte-order mark: the proxy refuses one
            _changed = _new != _current;
        }

        /// <summary>
        /// Read by the helper itself, never taken from the request. A stop that cannot be read is not known to say so: nobody is let in on it, and the save fails, since
        /// one that is told as done while sharing goes on waiting would be believed.
        /// </summary>
        private bool WaitsForASave()
        {
            try { return ProxyStop.IsSettingsReset(op.Stop.Read(op.Root)); }
            catch (IOException e) when (KeptSharing.IsHeld(e)) { throw new ElevatedRefusal(ElevatedWhy.FileInUse); }
            catch (UnsafePathException) { throw new ElevatedRefusal(ElevatedWhy.FolderNotSafe); }
        }

        private async Task Settle(CancellationToken ct)
        {
            // A service that is starting, stopping, pausing or continuing may read the file at any moment,
            // so we cannot tell which file it gets. Wait until it settles, or change nothing.
            string? state = await SettledAsync(ct).ConfigureAwait(false);
            if (state is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
            if (state.EndsWith("_PENDING", StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.ProxyBusy); }
            _running = state is "RUNNING" or "PAUSED";
            _stateBefore = state;
            _pid = await _service.ProcessIdAsync(op.Service, ct).ConfigureAwait(false);
        }

        /// <summary>The service's state once it is not on its way to another; the state it was still in when the time was up; or null when there is no service.</summary>
        private async Task<string?> SettledAsync(CancellationToken ct)
        {
            string? state = null;
            for (TimeSpan waited = TimeSpan.Zero; waited <= SettleLimit; waited += TimeSpan.FromSeconds(1))
            {
                state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
                if (state is null || !state.EndsWith("_PENDING", StringComparison.Ordinal)) { break; }
                await op.WaitAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
            }
            return state;
        }

        /// <summary>
        /// Anybody signed in may start sharing at any moment, and a start between the look at the service and the write may have read the old settings. So the service is looked at once more
        /// now that the new ones are in place: one that is up is asked, and one started from now on reads them.
        /// </summary>
        private async Task LookAgainAsync(CancellationToken ct)
        {
            string state = await SettledAsync(ct).ConfigureAwait(false) ?? throw new InvalidOperationException("Puddle Jumper's sharing is gone.");
            if (state.EndsWith("_PENDING", StringComparison.Ordinal)) { throw new TimeoutException("Puddle Jumper was still starting or stopping."); }
            if (state is not ("RUNNING" or "PAUSED")) { return; }
            _running = true;
            _pid = await _service.ProcessIdAsync(op.Service, ct).ConfigureAwait(false);
        }

        private Task Save(CancellationToken ct)
        {
            if (!_changed) { return Task.CompletedTask; }
            _wroteConf = true;   // before the call: a write that fails at its last look may have put the new file in place
            op.Conf.Write(op.Root, _newBytes);
            return Task.CompletedTask;
        }

        private async Task Restore(CancellationToken ct)
        {
            if (!_wroteConf) { return; }
            if (op.Conf.Read(op.Root).AsSpan().SequenceEqual(_oldBytes)) { _wroteConf = false; return; }
            op.Conf.Write(op.Root, _oldBytes);
            _wroteConf = false;
            // a program that is starting may have read the settings that were taken back, and is asked too, once it can be
            string? state = await SettledAsync(ct).ConfigureAwait(false);
            if (state is null or "STOPPED") { return; }
            if (state is not ("RUNNING" or "PAUSED")) { throw new InvalidOperationException("Puddle Jumper could not be asked to read its old settings again."); }
            ScResult asked = await op.Sc.RunAsync(SnowflakeServiceCommands.ParamChange(op.Service), ct).ConfigureAwait(false);
            if (!asked.Ok)
            {
                if (await SettledAsync(ct).ConfigureAwait(false) is null or "STOPPED") { return; }   // it ended meanwhile: the next start reads the old ones
                throw new InvalidOperationException($"asking Puddle Jumper to read its old settings again failed (sc.exe said {asked.ExitCode}).");
            }
            int pid = await _service.ProcessIdAsync(op.Service, ct).ConfigureAwait(false);
            // With no page to read, it was asked and nothing speaks against it. A page that shows other settings does.
            if (await TookAsync(_oldBytes, _current, pid, ct).ConfigureAwait(false) == false) { throw new TimeoutException("Puddle Jumper did not show that it took its old settings again."); }
        }

        /// <summary>
        /// An earlier version's speed limit in Windows takes the new number at once, or goes when there is to be none: the lower of the two holds,
        /// so the old number would win until the program has taken over. None is ever made.
        /// </summary>
        private Task Limit(CancellationToken ct)
        {
            if (changes.RateMbit is not { } mbit || _limitNow is null) { return Task.CompletedTask; }
            _limitTouched = true;
            if (mbit == 0) { op._oldLimit.Remove(); }
            else { op._oldLimit.Set(mbit); }
            return Task.CompletedTask;
        }

        private Task UndoLimit(CancellationToken ct)
        {
            if (_limitTouched) { op._oldLimit.PutBack(_limitNow!); }
            _limitTouched = false;
            return Task.CompletedTask;
        }

        /// <summary>
        /// The program is up with the new file: once it reports the speed limit in it, an earlier version's in Windows goes. When it does not, that one stays and
        /// still holds sharing to the number; with none there, a new number that was not taken fails the change.
        /// </summary>
        private async Task HandOverLimitAsync(CancellationToken ct)
        {
            bool old = _limitNow is not null && changes.RateMbit != 0;
            bool counts = old && op._oldLimit.Counts(_limitNow) > 0;
            if (!old && _new.RateMbit == _current.RateMbit) { return; }
            if (_new.RateMbit > 0 || _current.RateMbit > 0)
            {
                bool holds = await op.Runtime.ReportsRateAsync(op.Service, _new.MetricsPort, _new.RateMbit, OldSpeedLimit.ReportLimit, ct).ConfigureAwait(false);
                if (!holds && counts) { return; }
                if (!holds) { throw new InvalidOperationException("Puddle Jumper did not show that it took the new speed limit."); }
            }
            if (!old) { return; }
            _limitTaken = true;   // before the call: the undo makes it again even if this half fails
            try { op._oldLimit.Remove(); }
            catch (Exception e) when (WindowsSpeedLimits.IsLookupFailure(e)) { /* it stays, at the same number, until the next change */ }
        }

        private async Task StartType(CancellationToken ct)
        {
            if (changes.Enabled is not { } enabled) { return; }
            string wanted = enabled ? "delayed-auto" : "demand";
            string was = _service.Config(op.Service, ct)?.StartType ?? throw new InvalidOperationException("Puddle Jumper's start type could not be read.");
            if (was == wanted) { return; }
            _typeWas = was;   // before the call: a change Windows made and reported as failed is put back too
            await _service.RunAsync(SnowflakeServiceCommands.StartType(op.Service, wanted), "setting whether it starts with Windows", ct).ConfigureAwait(false);
        }

        private async Task UndoStartType(CancellationToken ct)
        {
            if (_typeWas.Length == 0) { return; }
            await _service.RunAsync(SnowflakeServiceCommands.StartType(op.Service, _typeWas), "putting the start type back", ct).ConfigureAwait(false);
            _typeWas = string.Empty;
        }

        private async Task Apply(CancellationToken ct)
        {
            await Use(ct).ConfigureAwait(false);
            if (!changes.DeleteLogs) { EndWait(); }   // else the step after this one is the last
        }

        private async Task Use(CancellationToken ct)
        {
            // Anybody signed in may have started it since it was seen stopped, and it may have read the settings from before the save. One started from now on reads the saved ones.
            // After a reset such a start is refused at once: the wait may end only on settings that are known to be in use. Any other save waits for the program and asks it.
            if (_endsWait && !_running && changes.Enabled != false && await _service.StateAsync(op.Service, ct).ConfigureAwait(false) != "STOPPED") { throw new ElevatedRefusal(ElevatedWhy.ProxyBusy); }
            if (!_running && _changed && changes.Enabled != false) { await LookAgainAsync(ct).ConfigureAwait(false); }
            if (changes.Enabled == false)
            {
                _stopTried = true;   // before the call: a stop that fails part-way is put back by starting the proxy again
                await _service.StopAsync(op.Service, ct).ConfigureAwait(false);   // off: stopped, and it no longer starts with Windows
                return;
            }
            if (_running && (_changed || _endsWait || await HasOthersAsync(ct).ConfigureAwait(false)))   // a wait ends only on settings the program is seen to have
            {
                // settled, as a program that starts held by a stop is up for a moment before it is paused
                if (await SettledAsync(ct).ConfigureAwait(false) is not ("RUNNING" or "PAUSED")) { throw new InvalidOperationException("Puddle Jumper is no longer running."); }
                await _service.RunAsync(SnowflakeServiceCommands.ParamChange(op.Service), "asking Puddle Jumper to read its settings again", ct).ConfigureAwait(false);
                if (await TookAsync(Saved, _new, _pid, ct).ConfigureAwait(false) != true) { throw new TimeoutException("Puddle Jumper did not show that it took the new settings."); }
                if (await _service.ProcessIdAsync(op.Service, ct).ConfigureAwait(false) != _pid) { throw new InvalidOperationException("Puddle Jumper restarted, which it should not have."); }
                await HandOverLimitAsync(ct).ConfigureAwait(false);
            }
            else if (_running) { await HandOverLimitAsync(ct).ConfigureAwait(false); }
            else if (!_running && changes.Enabled == true && (!_endsWait || op.ProgramIsPinned()))   // another program may not heed the stop, and would share
            {
                _startedByUs = true;   // before the call: a start that fails after Windows started the service is stopped again, as it was
                _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false);
                string why = await op.Runtime.WaitUpAsync(op.Service, _new.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false);
                if (why.Length != 0) { throw new InvalidOperationException($"Sharing did not start: {why}."); }
                await HandOverLimitAsync(ct).ConfigureAwait(false);
            }
        }

        /// <summary>Whether the program's page shows other settings than the file: the undo of an earlier save did not reach it. A page that names none says nothing.</summary>
        private async Task<bool> HasOthersAsync(CancellationToken ct) =>
            await op.Status.ReadAsync(_current.MetricsPort, _pid, ct).ConfigureAwait(false) is { SettingsSha256.Length: > 0 } page
            && !string.Equals(page.SettingsSha256, SnowflakeLayout.Sha256(Saved), StringComparison.Ordinal);

        private async Task UndoApply(CancellationToken ct)
        {
            try
            {
                if (_limitTaken) { op._oldLimit.PutBack(_limitNow!); }
                _limitTaken = false;
            }
            finally   // a limit that could not be made again does not leave on what was off
            {
                if (_startedByUs) { await _service.StopAsync(op.Service, ct).ConfigureAwait(false); }
            }
            if (!_stopTried) { return; }
            // The stop was sent and did not finish in time (or the step failed some other way after it): a proxy that was running is running again,
            // and one that was paused is started and paused again, as it was.
            string? now = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            for (TimeSpan waited = TimeSpan.Zero; now is not null && now.EndsWith("_PENDING", StringComparison.Ordinal) && waited <= SettleLimit; waited += TimeSpan.FromSeconds(1))
            {
                await op.WaitAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                now = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            }
            if (now is null || now.EndsWith("_PENDING", StringComparison.Ordinal)) { throw new InvalidOperationException("Puddle Jumper's state could not be put back."); }
            bool wasPaused = _stateBefore == "PAUSED";
            if (_stateBefore is "RUNNING" or "PAUSED" && now == "STOPPED")
            {
                // A service cannot be started paused: a proxy that was paused is started, waited for, then paused again. It shares from its start
                // until its page answers and it is paused, and is never left sharing.
                _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false);
                string why = await op.Runtime.WaitUpAsync(op.Service, _new.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false);
                if (why.Length != 0) { throw new InvalidOperationException($"Sharing did not start again: {why}.{await HeldAsync(wasPaused, ct).ConfigureAwait(false)}"); }
                now = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            }
            if (wasPaused && now != "PAUSED" && !await _service.HoldPausedAsync(op.Service, ct).ConfigureAwait(false))
            {
                throw new InvalidOperationException("Sharing could not be paused again; it was left stopped.");
            }
        }

        /// <summary>After a start that could not be confirmed: a proxy that was paused is left paused, or else stopped, and the failure says which.</summary>
        private async Task<string> HeldAsync(bool wasPaused, CancellationToken ct)
        {
            if (!wasPaused) { return string.Empty; }
            try { return await _service.HoldPausedAsync(op.Service, ct).ConfigureAwait(false) ? " It was left paused." : " It was left stopped."; }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException) { return " It could not be left paused."; }   // the reason before it stays first
        }

        /// <summary>
        /// Whether the program's status page shows that it has these settings, within <see cref="TakeLimit"/>, or twice that when the page is slow to answer; null when no page answered at all.
        /// </summary>
        private async Task<bool?> TookAsync(byte[] bytes, SnowflakeSettings settings, int pid, CancellationToken ct)
        {
            string wantSha = SnowflakeLayout.Sha256(bytes);
            bool answered = false;
            long began = Stopwatch.GetTimestamp();
            for (TimeSpan waited = TimeSpan.Zero; waited < TakeLimit && Stopwatch.GetElapsedTime(began) < 2 * TakeLimit; waited += TimeSpan.FromSeconds(1))
            {
                await op.WaitAsync(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                SnowflakeReading? reading = await op.Status.ReadAsync(settings.MetricsPort, pid, ct).ConfigureAwait(false);
                answered |= reading is not null;
                if (reading is null || !string.Equals(reading.SettingsSha256, wantSha, StringComparison.Ordinal)) { continue; }
                if (_new.CapGB != _current.CapGB && reading.CapKB != (long)settings.CapGB * 1_000_000) { continue; }   // KB means 1000 bytes (docs/proxy-host-facts.md)
                return true;
            }
            return answered ? false : null;
        }
    }

    private IServiceManager Sc => sc;

    private IProxyFiles Files => files;

    private IProxyConf Conf => conf;

    private IKeptLogs? Logs => logs;

    private IProxyStatus Status => status;

    private IProxyRuntime Runtime => runtime;

    private string Root => root;

    private IServiceRecords Records => records;

    private IProxyStop Stop => stop;

    private string Service => service;

    private bool ProgramReadsMetered() => ProgramIsOneOf(earlierMeteredSha256 ?? SnowflakeOperations.EarlierMeteredExeSha256);

    private bool ProgramIsPinned() => ProgramIsOneOf([]);

    /// <summary>True for the program this app was built with or one of the earlier ones given.</summary>
    private bool ProgramIsOneOf(IReadOnlyCollection<string> earlier)
    {
        if (program is null || pinnedSha256 is null) { return false; }
        try { return program.Read(root, SnowflakeLayout.ExeName) is { } installed
            && (SnowflakeLayout.IsPinned(installed, pinnedSha256) || earlier.Any(sha => SnowflakeLayout.IsPinned(installed, sha))); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }   // a program that cannot be read is not known to be it
    }

    private Task WaitAsync(TimeSpan time, CancellationToken cancel) => (delay ?? Task.Delay)(time, cancel);

    private Func<TimeSpan, CancellationToken, Task>? Delay => delay;
}

/// <summary>
/// The settings file on disk, opened relative to the proxy's folder so a link cannot redirect it. A write goes to a new file and replaces the old one in one step (<see cref="WriteThenRename"/>), so a cut leaves a whole file.
/// </summary>
public sealed class ProxyConfFile : IProxyConf
{
    private const int MaxBytes = 8192;

    // Only the owner is set (to administrators, not whoever runs this): the permissions are inherited from the folder, as setup's own files are.
    private const string FileSddl = "O:BAG:SY";

    /// <inheritdoc />
    public byte[] Read(string root)
    {
        using SafeNode folder = AdminOnly.OpenChecked(root, directory: true);   // only administrators can change it, all the way up
        using SafeNode file = SafeFs.OpenChild(folder, SnowflakeLayout.ConfName, directory: false, SafeAccess.Read);
        return SafeFs.ReadAll(file, MaxBytes);
    }

    /// <inheritdoc />
    public void Write(string root, byte[] bytes) => Replace(root, bytes, mustBeThere: true);

    /// <inheritdoc />
    public void Restore(string root, byte[] bytes) => Replace(root, bytes, mustBeThere: false);

    private static void Replace(string root, byte[] bytes, bool mustBeThere)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length > MaxBytes) { throw new ArgumentException("Not a settings file.", nameof(bytes)); }
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        try
        {
            using (SafeFs.OpenChild(folder, SnowflakeLayout.ConfName, directory: false)) { }   // no link
        }
        catch (Exception e) when (!mustBeThere && SafeFs.IsNotThere(e)) { }
        SafeFs.EnablePrivileges();   // setting the owner of the new file needs them
        WriteThenRename.Replace(folder, SnowflakeLayout.ConfName, bytes, SafeFs.FromSddl(FileSddl));
    }
}

/// <summary>The proxy's status page on 127.0.0.1.</summary>
/// <param name="statusKeyPath">The status page's key of the proxy being read: by default the installed proxy's (<see cref="SnowflakeProxy.StatusKeyPath"/>).</param>
public sealed class ProxyStatusReader(string? statusKeyPath = null) : IProxyStatus
{
    private readonly string _statusKeyPath = statusKeyPath ?? SnowflakeProxy.StatusKeyPath;

    /// <inheritdoc />
    public Task<SnowflakeReading?> ReadAsync(int port, int processId, CancellationToken cancel)
    {
        string? problem;
        try { problem = ProxyListeners.Problem(ProxyListeners.Read(), port, processId); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidDataException) { problem = "Windows would not say what listens on its port"; }
        return problem is null ? SnowflakeProxy.FetchAsync(port, processId, _statusKeyPath, SnowflakeProxy.FetchLimit, cancel) : Task.FromResult<SnowflakeReading?>(null);   // not the proxy's own page: not believed
    }
}
