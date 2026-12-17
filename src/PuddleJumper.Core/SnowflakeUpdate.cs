// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Replaces the sharing program of a proxy that is already set up with the one that comes with this app (issue sgc-labs/Chappaai#233): an upgrade of the app
/// brings a new program, and without this the old one runs until sharing is removed and set up again. It goes ahead only when the service and
/// the folder are the ones a set-up made (the same checks as every other operation), the person is the one who set it up (the service lets
/// them start, stop and pause it), the program in the app's own folder is the one this version was built with, and the program in use is
/// not that one (when it is, nothing is changed). The service is stopped for a moment (the people connected at that moment are dropped),
/// the new program is put in place beside the old one and swapped in with two renames in the proxy's folder, the service is started and must
/// answer, and only then is the old program taken away. The settings, the totals, the permissions, the speed limit and whether it
/// starts with Windows are not touched (a proxy set up before there was a home network block, issue #107, is given one, which stays when the rest is put back); a proxy that was paused is paused again; a proxy that was stopped stays stopped (the new program
/// is first run the next time it is started). The country lists that come with the app are put in at the same stop when
/// <see cref="SnowflakeGeoIpUpdate"/> would. Any failure puts back, newest first, what was changed, and starts the old program again.
/// A run cut short (power, a kill) is finished by the next one: a folder with the program missing and the old one beside it has it put
/// back first (and, as that run had stopped a running service, the service is started again when sharing was on). A folder with the program gone and nothing
/// beside it (#81: an antivirus removed it, say) has the pinned program put back in its place, and the service is started when sharing was on; a run that does not
/// finish takes the program it put back away again, so the folder is as it was found. The old program is never taken
/// away before the new one has answered, so a service that is stopped keeps it, and a file that cannot be deleted at that moment is kept too. Such a
/// leftover beside a program that is the right one (up to <see cref="SharingProgramUpdate.MostBytes"/>) stays until the next change of the program (a
/// later update deletes it first) or the removal of sharing (which knows both names): the app reads that state as up to date and offers no button
/// for it (issue sgc-labs/Chappaai#303), so the <see cref="Work.Tidy"/> run below is reached only when the app's look and the helper's run disagree (the program was
/// put right in between). The button of the app is what starts a repair: nothing else runs this.
/// A paused proxy is running, unpaused, from its start until its page answers (a few seconds, at most the 30 s start limit), because the host
/// keeps a pause only in memory and the service manager has no way to start a service paused; writing Enabled=0 into the settings for that time
/// was weighed and left out, as a crash would leave sharing switched off in a file the person reads as their own choice.
/// </summary>
/// <param name="sc">The service manager: sc.exe for changes, Windows' own answers for reads.</param>
/// <param name="files">The proxy's folder (checked, never changed here).</param>
/// <param name="conf">The settings file.</param>
/// <param name="program">The sharing program in the proxy's folder.</param>
/// <param name="installed">The program that comes with the app, read from a place only administrators can change.</param>
/// <param name="pinnedSha256">The only program that may be put in place, as its SHA-256.</param>
/// <param name="lists">The lists in the proxy's folder.</param>
/// <param name="geoIp">Where the country lists come from, or null to bring none.</param>
/// <param name="runtime">Waiting for a proxy that was started.</param>
/// <param name="root">The proxy's folder.</param>
/// <param name="service">The service's name.</param>
/// <param name="delay">Waits (replaceable in tests).</param>
/// <param name="blocks">The PC's home network blocks, or null to leave them (issue #107).</param>
public sealed class SnowflakeUpdate(IServiceManager sc, IProxyFiles files, IProxyConf conf, IProxyProgram program, ISnowflakeExeSource installed, string pinnedSha256,
    IProxyLists lists, IGeoIpSource? geoIp, IProxyRuntime runtime, string root, string service = SnowflakeProxy.ServiceName, Func<TimeSpan, CancellationToken, Task>? delay = null, IHomeNetworkBlocks? blocks = null) : IElevatedOperation
{
    /// <summary>The name on the allowlist.</summary>
    public const string OperationName = SupportVocabulary.UpdateOperationName;

    /// <inheritdoc />
    public string Name => OperationName;

    /// <inheritdoc />
    public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
    {
        ElevatedArgs.Keys(args, ["userSid"]);
        string userSid = ElevatedArgs.Text(args, "userSid");
        _ = ServiceSddl.Trustee(userSid);   // throws for anything but a local or domain account
        _ = SnowflakeServiceCommands.Create(service, "x", SnowflakeLayout.ImagePath(root));   // and for a name that is not plain
        _ = SnowflakeLayout.IsPinned([], pinnedSha256);   // and for a pin that is not a hash
        return new Run(this, userSid).Steps();
    }

    private enum Work
    {
        /// <summary>The program in use is the right one and nothing is beside it: nothing to do.</summary>
        Nothing,

        /// <summary>The program in use is the right one and an earlier run left a file beside it: take it away (the app offers no run for this alone; see the class).</summary>
        Tidy,

        /// <summary>Replace the program.</summary>
        Swap,
    }

    private sealed class Run(SnowflakeUpdate op, string userSid)
    {
        private readonly SnowflakeService _service = new(op.Sc, op.Delay);
        private readonly GeoIpRefresh? _refresh = op.GeoIp is null ? null : new GeoIpRefresh(op.Conf, op.Lists, op.GeoIp, op.Root);
        private SnowflakeSettings _current = SnowflakeSettings.Default(SnowflakePorts.Lowest);
        private byte[] _oldConf = [], _pinned = [];
        private Work _work = Work.Nothing;
        private bool _lists, _exeMissing, _wasPaused, _stopTried, _startTried, _newWritten, _movedOld, _renaming, _movedNew, _confBad, _recoverStart, _answered, _restore;
        private string _startType = "demand";

        private bool Stopping => _work == Work.Swap && _stopTried;

        public IReadOnlyList<ElevatedStep> Steps() =>
        [
            new("Checking this is your Puddle Jumper", Check, Checks: true),
            new("Looking at the sharing program", Look, Checks: true),
            new("Looking for a newer list of countries", Find, Checks: true),
            new("Stopping sharing for a moment, if needed", Stop, UndoStop),
            new("Replacing the sharing program", Swap, UndoSwap),
            .. op.Blocks is not null ? (ElevatedStep[])[new(SnowflakeSetup.BlockStep, Block)] : [],   // once the program is in its place (a run cut short has it missing until the swap) and before it starts
            new("Saving the list of countries", Save, UndoSave),
            new("Telling Puddle Jumper to use it", Flags, UndoFlags),
            new("Starting sharing again, if it was running", Start, UndoStart),
            new("Removing the old sharing program", Remove, Irreversible: true),
        ];

        private async Task Check(CancellationToken ct)
        {
            string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            if (state is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
            if (state.EndsWith("_PENDING", StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.ProxyBusy); }
            ServiceConfig? config = _service.Config(op.Service, ct);
            string? image = config?.ImagePath;
            if (!string.Equals(image, SnowflakeLayout.ImagePath(op.Root), StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            if (op.Files.FolderProblem(op.Root) is not null) { throw new ElevatedRefusal(ElevatedWhy.FolderNotSafe); }
            if (!SnowflakeLayout.MarkerIsFor(op.Files.ReadMarker(op.Root), op.Service)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            // The person is the one who set it up: the service lets them start, stop and pause it (the helper itself already refused any account but the app's).
            ScResult shown = await op.Sc.RunAsync(SnowflakeServiceCommands.SdShow(op.Service), ct).ConfigureAwait(false);
            if (!shown.Ok || !shown.Output.Contains($"(A;;{ServiceSddl.StartStopPauseRights};;;{ServiceSddl.Trustee(userSid)})", StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            _startType = config?.StartType ?? "demand";
            // The settings are kept as they are, so for a swap they must be ones the new program reads (a program of this version reads what this version writes):
            // that is refused in Look, once it is known there is a swap. With nothing to swap, settings an older program accepted are not this run's concern.
            try
            {
                _oldConf = op.Conf.Read(op.Root);
                _confBad = !SnowflakeConf.TryParse(Encoding.ASCII.GetString(_oldConf), out SnowflakeSettings? current, out _);
                if (!_confBad) { _current = current!; }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { _confBad = true; }
            _wasPaused = state == "PAUSED";
        }

        private Task Look(CancellationToken ct)
        {
            try { _pinned = op.Installed.Read(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new ElevatedRefusal(ElevatedWhy.ProgramNotAsBuilt); }   // missing, unreadable, or in a place others can change
            if (!SnowflakeLayout.IsPinned(_pinned, op.PinnedSha256)) { throw new ElevatedRefusal(ElevatedWhy.ProgramNotAsBuilt); }
            byte[]? inUse = op.Program.Read(op.Root, SnowflakeLayout.ExeName);
            bool leftovers = op.Program.Exists(op.Root, SnowflakeLayout.NewExeName) || op.Program.Exists(op.Root, SnowflakeLayout.OldExeName);
            _exeMissing = inUse is null;
            if (inUse is null)
            {
                // A run cut short between its two renames: the old program is beside, and goes back first. With nothing beside it the program is gone (#81), for example taken by an
                // antivirus, and the pinned one is put in its place: the service, the folder, the marker and the person were checked as for any update, so it is this app's proxy.
                _restore = !op.Program.Exists(op.Root, SnowflakeLayout.OldExeName);
                _work = Work.Swap;
            }
            else if (SnowflakeLayout.IsPinned(inUse, op.PinnedSha256)) { _work = leftovers ? Work.Tidy : Work.Nothing; }
            else { _work = Work.Swap; }
            if (_work == Work.Swap && _confBad) { throw new ElevatedRefusal(ElevatedWhy.SettingsNotUsable); }
            return Task.CompletedTask;
        }

        /// <summary>Looks for country lists to bring at the same stop. A source with none, or with lists that are not right, is not a failure: the program is replaced all the same.</summary>
        private async Task Find(CancellationToken ct)
        {
            if (_work != Work.Swap || _refresh is null) { return; }
            try
            {
                await _refresh.FindAsync(_current, _oldConf, ct).ConfigureAwait(false);
                _lists = !_refresh.NothingToDo;
            }
            catch (Exception e) when (e is ElevatedRefusal or IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
                _lists = false;
            }
        }

        /// <summary>
        /// Gives a proxy set up before there was a home network block its block (issue #107). One that is there is left as it is, and so is a rule of the name
        /// for another program (the update is not held up by it, and the removal leaves it too). No undo: the proxy is the same one when a later step fails.
        /// </summary>
        private Task Block(CancellationToken ct)
        {
            string name = SnowflakeProxy.HomeNetworkBlockName(op.Service);
            if (op.Blocks!.Find(name) is null) { op.Blocks.Create(name, Path.Combine(op.Root, SnowflakeLayout.ExeName)); }
            return Task.CompletedTask;
        }

        private async Task Stop(CancellationToken ct)
        {
            // A proxy set up by an earlier version let every account read its folder and its data folder (see SnowflakeLayoutRights.RootSddl and DataSddl): closed here, in the
            // first step that changes anything, whether or not there is a program to replace. The checks before it change nothing, so a refusal from them changes nothing.
            // There is nothing to undo: a later failure is no reason to open them again.
            op.Files.ProtectFolders(op.Root, ServiceIdentity.Sid(op.Service), userSid);
            if (_work != Work.Swap) { return; }
            string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            if (state is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
            if (state.EndsWith("_PENDING", StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.ProxyBusy); }
            if (state == "STOPPED")
            {
                // Stays stopped, except after a run cut short between its renames: that run stopped a running service and never started it again, so sharing is
                // silently off. It is started when the person had sharing on (the settings say so and the service is not disabled). With the program in
                // its place nothing shows a run was cut short, so a service a person stopped by hand is never started here. A program that was gone (#81) could not
                // run at all, so once it is put back the service is started on the same terms.
                _recoverStart = _exeMissing && _current.Enabled && _startType != "disabled";
                return;
            }
            _wasPaused = state == "PAUSED";
            _stopTried = true;   // before the call: a stop that fails part-way is put back by starting it again
            await _service.StopAsync(op.Service, ct).ConfigureAwait(false);
        }

        private async Task UndoStop(CancellationToken ct)
        {
            if (!_stopTried) { return; }
            await BringBackAsync("Sharing did not start again", ct).ConfigureAwait(false);
        }

        /// <summary>Starts it if it is stopped, waits for it to answer, and pauses it again if it was paused.</summary>
        private async Task BringBackAsync(string failure, CancellationToken ct)
        {
            string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            if (state is null) { return; }
            if (state == "STOPPED")
            {
                _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false);   // a refusal shows as the proxy not answering
                string why = await op.Runtime.WaitUpAsync(op.Service, _current.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false);
                if (why.Length != 0) { throw new InvalidOperationException($"{failure}: {why}.{await HeldAsync(ct).ConfigureAwait(false)}"); }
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
            try { return await _service.HoldPausedAsync(op.Service, ct).ConfigureAwait(false) ? " It was left paused." : " It was not left paused."; }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException) { return " It could not be left paused."; }   // the reason before it stays first
        }

        private Task PauseAsync(CancellationToken ct) => _service.PauseAgainAsync(op.Service, ct);

        private Task Swap(CancellationToken ct)
        {
            if (_work != Work.Swap) { return Task.CompletedTask; }
            if (_restore)
            {
                // Nothing to keep: the pinned program is written beside and renamed into the empty name, and checked there. The rename never replaces:
                // a file that reached the name since it was looked at (an antivirus putting the program back, say) stays, and the run fails having changed nothing.
                _newWritten = true;
                op.Program.Write(op.Root, SnowflakeLayout.NewExeName, _pinned);
                _renaming = true;
                op.Program.Rename(op.Root, SnowflakeLayout.NewExeName, SnowflakeLayout.ExeName, replace: false);
                _movedNew = true;   // after the rename, which is one step: only a program this run put there is taken away again
                byte[]? back = op.Program.Read(op.Root, SnowflakeLayout.ExeName);
                if (back is null || !SnowflakeLayout.IsPinned(back, op.PinnedSha256)) { throw new IOException("The program was not put back."); }
                return Task.CompletedTask;
            }
            if (_exeMissing) { op.Program.Rename(op.Root, SnowflakeLayout.OldExeName, SnowflakeLayout.ExeName); }   // a run that was cut short: the old program goes back first
            else if (op.Program.Exists(op.Root, SnowflakeLayout.OldExeName)) { op.Program.Delete(op.Root, SnowflakeLayout.OldExeName); }   // a leftover of a run that was cut short is not the program that is in use
            _newWritten = true;   // before each call: a step that fails part-way is put back
            op.Program.Write(op.Root, SnowflakeLayout.NewExeName, _pinned);
            _movedOld = true;
            op.Program.Rename(op.Root, SnowflakeLayout.ExeName, SnowflakeLayout.OldExeName);
            _movedNew = true;
            op.Program.Rename(op.Root, SnowflakeLayout.NewExeName, SnowflakeLayout.ExeName);
            byte[]? now = op.Program.Read(op.Root, SnowflakeLayout.ExeName);
            if (now is null || !SnowflakeLayout.IsPinned(now, op.PinnedSha256)) { throw new IOException("The new program is not in place."); }
            return Task.CompletedTask;
        }

        private Task UndoSwap(CancellationToken ct)
        {
            // The old program goes back over whatever is at the program's name (the new one, which is not running: the step after this puts the service back
            // only once this has been done). A rename that never happened leaves no old file to put back.
            if (_movedOld && op.Program.Exists(op.Root, SnowflakeLayout.OldExeName))
            {
                op.Program.Rename(op.Root, SnowflakeLayout.OldExeName, SnowflakeLayout.ExeName);
            }
            // A program put back where there was none (#81) goes again, so a run that did not finish leaves the folder as it found it: the steps after this one were undone first,
            // so the service is stopped. A rename that reported an error may still have been made: then the file this run wrote is no longer at the name it was written to,
            // and what is at the program's name is that file. Any other program there came from elsewhere (an antivirus putting it back, say) and stays.
            if (_restore && (_movedNew || (_renaming && !op.Program.Exists(op.Root, SnowflakeLayout.NewExeName) && InUseIsPinned()))) { op.Program.Delete(op.Root, SnowflakeLayout.ExeName); }
            if (_newWritten) { op.Program.Delete(op.Root, SnowflakeLayout.NewExeName); }
            _movedOld = _movedNew = _newWritten = _renaming = false;
            return Task.CompletedTask;
        }

        private bool InUseIsPinned() => op.Program.Read(op.Root, SnowflakeLayout.ExeName) is { } now && SnowflakeLayout.IsPinned(now, op.PinnedSha256);

        private Task Save(CancellationToken ct)
        {
            if (_work == Work.Swap && _lists) { _refresh!.Save(); }
            return Task.CompletedTask;
        }

        private Task UndoSave(CancellationToken ct)
        {
            _refresh?.UndoSave();
            return Task.CompletedTask;
        }

        private Task Flags(CancellationToken ct)
        {
            if (_work == Work.Swap && _lists) { _refresh!.Flags(); }
            return Task.CompletedTask;
        }

        private Task UndoFlags(CancellationToken ct)
        {
            _refresh?.UndoFlags();
            return Task.CompletedTask;
        }

        private async Task Start(CancellationToken ct)
        {
            if (!Stopping && !_recoverStart) { return; }
            _startTried = true;
            _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false);   // a refusal shows as the proxy not answering
            string why = await op.Runtime.WaitUpAsync(op.Service, _current.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false);
            if (why.Length != 0)
            {
                // A program that was put back where there was none (#81) is what was asked for, and it has been checked against the pin: it stays, and the window says whether sharing is on.
                if (_restore) { return; }
                throw new InvalidOperationException($"Sharing did not start: {why}.");
            }
            string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            _answered = state is "RUNNING" or "PAUSED";   // seen running with its page answering: only now is the old program not needed
            if (_wasPaused) { await PauseAsync(ct).ConfigureAwait(false); }
        }

        private async Task UndoStart(CancellationToken ct)
        {
            if (_startTried) { await _service.StopAsync(op.Service, ct).ConfigureAwait(false); }   // so the old program can be put back, and the stop's undo starts it again
        }

        /// <summary>
        /// The old program is taken away only once the new one has been seen answering: the service running (or paused, after it answered) with its status
        /// page up. A service that is stopped, or a run that did not start it, leaves the old one, and a file that cannot be removed (held by an antivirus
        /// scan or the indexer) is left too. The app does not offer a run for a leftover alone, so it stays until the next change of the program or the removal
        /// of sharing, which take it away (issue sgc-labs/Chappaai#303).
        /// </summary>
        private async Task Remove(CancellationToken ct)
        {
            if (_work == Work.Nothing) { return; }
            bool answered = _work == Work.Swap ? _answered : await AnsweringAsync(ct).ConfigureAwait(false);
            if (answered) { TryDelete(SnowflakeLayout.OldExeName); }
            TryDelete(SnowflakeLayout.NewExeName);   // never run, so never needed
        }

        /// <summary>With the right program in place and a file beside it: true only when the service is running or paused and its page answers.</summary>
        private async Task<bool> AnsweringAsync(CancellationToken ct)
        {
            try
            {
                string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
                if (state is not ("RUNNING" or "PAUSED")) { return false; }
                return (await op.Runtime.WaitUpAsync(op.Service, _current.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false)).Length == 0;
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        private void TryDelete(string name)
        {
            try { op.Program.Delete(op.Root, name); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* left until the next change of the program or the removal of sharing */ }
        }
    }

    private IServiceManager Sc => sc;

    private IProxyFiles Files => files;

    private IProxyConf Conf => conf;

    private IProxyProgram Program => program;

    private ISnowflakeExeSource Installed => installed;

    private string PinnedSha256 => pinnedSha256;

    private IProxyLists Lists => lists;

    private IGeoIpSource? GeoIp => geoIp;

    private IHomeNetworkBlocks? Blocks => blocks;

    private IProxyRuntime Runtime => runtime;

    private string Root => root;

    private string Service => service;

    private Func<TimeSpan, CancellationToken, Task>? Delay => delay;
}
