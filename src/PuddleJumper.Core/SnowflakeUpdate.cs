// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Replaces the sharing program of an existing proxy with the one shipped with this app. Runs only when the service and folder pass the
/// usual checks, the app's copy matches the pinned hash, and the program in use differs from it. A part of <see cref="SnowflakeInstall"/>:
/// the installer and Start sharing run it.
/// <para>Settings, totals, permissions and start-up are left alone, except that a proxy without a home network block gets one, and an
/// earlier version's speed limit in Windows moves into the settings (<see cref="OldSpeedLimit"/>). A paused proxy is paused again; a
/// stopped one stays stopped. The shipped country lists go in at the same stop when there is no usable pair, or
/// an older one (<see cref="GeoIpRefresh"/>). Any failure undoes the changes newest first and restarts the old program.</para>
/// <para>A run that was cut short is finished by the next one: a missing program with the old one beside it is restored first; a missing
/// program with nothing beside it (removed by antivirus, say) is replaced by the pinned one. The service is restarted if sharing was on.
/// The old program is never deleted before the new one answers. If it cannot be deleted it stays (up to
/// <see cref="SharingProgramUpdate.MaxBytes"/>) until the next update or removal; the app then shows no button, so <see cref="Work.Tidy"/>
/// runs only when the app and helper disagree.</para>
/// <para>The new program keeps the person's stop in a file in its data folder (<see cref="IProxyStop"/>). For a paused proxy it is made,
/// while the service is stopped, before that program is started, so it comes up paused and shares nothing in between. A file that is there
/// is never taken away: only the person's start, or after a settings reset only a save of the settings, ends a stop. An earlier program
/// kept a pause only in memory; the one that goes back after a failure is started and then paused again.</para>
/// </summary>
/// <param name="sc">The service manager: sc.exe for changes, Windows' own answers for reads.</param>
/// <param name="files">The proxy's folder (checked, never changed here).</param>
/// <param name="conf">The settings file.</param>
/// <param name="program">The sharing program in the proxy's folder.</param>
/// <param name="installed">The program that comes with the app, read from a place only administrators can change.</param>
/// <param name="pinnedSha256">The only program that may be put in place.</param>
/// <param name="lists">The lists in the proxy's folder.</param>
/// <param name="geoIp">Where the country lists come from, or null to bring none.</param>
/// <param name="runtime">Waiting for a proxy that was started.</param>
/// <param name="root">The proxy's folder.</param>
/// <param name="service">The service's name.</param>
/// <param name="delay">Waits (replaceable in tests).</param>
/// <param name="blocks">The PC's home network blocks, or null to leave them.</param>
/// <param name="stop">The file that keeps the person's stop, or null to leave it (a paused proxy is then started and paused again).</param>
/// <param name="limits">The PC's speed limits, where an earlier version's is looked for, or null to leave them.</param>
/// <param name="home">Whether this is Windows Home, where such a limit never did anything; by default Windows is asked.</param>
public sealed class SnowflakeUpdate(IServiceManager sc, IProxyFiles files, IProxyConf conf, IProxyProgram program, ISnowflakeExeSource installed, string pinnedSha256,
    IProxyLists lists, IGeoIpSource? geoIp, IProxyRuntime runtime, string root, string service = SnowflakeProxy.ServiceName, Func<TimeSpan, CancellationToken, Task>? delay = null, IHomeNetworkBlocks? blocks = null,
    IProxyStop? stop = null, ISpeedLimits? limits = null, Func<bool>? home = null, ISharedNumbersKey? numbers = null) : IElevatedOperation
{
    private readonly OldSpeedLimit _oldLimit = new(limits, service, root, home);

    public const string OperationName = SupportVocabulary.UpdateOperationName;

    /// <summary>The step that makes the stop file match how sharing was left.</summary>
    public const string KeepStep = "Keeping sharing as you left it";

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

    /// <summary>
    /// The steps for the setup program, and for the app's Start sharing when sharing needs putting right: the same steps as
    /// <see cref="Plan"/>, with these differences:
    /// <list type="bullet">
    /// <item>No account has to be the one that set sharing up; the sharing must be provably Puddle Jumper's
    /// (<see cref="SnowflakeLayout.IsPuddleJumpers"/>), for which the service's record (<paramref name="records"/>) counts too.</item>
    /// <item>The one person in the service's rules stays the one account that may read the folders. With none there, or more than one,
    /// <paramref name="candidateSid"/> becomes that person (null: nobody), and is then the only person in the rules. With
    /// <paramref name="onlyIfNobodyElse"/>, any other person there, or no <paramref name="candidateSid"/>, ends the run before anything is
    /// changed.</item>
    /// <item>Everyone signed in at the PC may start, pause and continue the service (<see cref="ServiceSddl.EveryoneRule"/>).</item>
    /// <item>A service from before the record existed gets its record, and one Windows put back without its identity gets that and all that
    /// goes with it.</item>
    /// <item>A service that is not running is never started, even one a cut-short run left with its program missing: the program is put
    /// back and Start sharing starts it.</item>
    /// </list>
    /// </summary>
    internal IReadOnlyList<ElevatedStep> PlanForInstall(string? candidateSid, IServiceRecords? records, bool onlyIfNobodyElse = false)
    {
        if (candidateSid is not null) { _ = ServiceSddl.Trustee(candidateSid); }   // throws for anything but a local or domain account
        _ = SnowflakeServiceCommands.Create(service, "x", SnowflakeLayout.ImagePath(root));
        _ = SnowflakeLayout.IsPinned([], pinnedSha256);
        return new Run(this, candidateSid, new ForInstall(records, onlyIfNobodyElse)).Steps();
    }

    private sealed record ForInstall(IServiceRecords? Records, bool OnlyIfNobodyElse);

    private enum Work
    {
        /// <summary>The program in use is the right one and nothing is beside it.</summary>
        Nothing,

        /// <summary>The program in use is the right one and an earlier run left a file beside it.</summary>
        Tidy,

        Swap,
    }

    /// <summary>The program that comes with the app, once it is seen to be the pinned one.</summary>
    internal byte[] Pinned()
    {
        byte[] bytes;
        try { bytes = installed.Read(); }
        // missing, unreadable, or in a place others can change
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new ElevatedRefusal(ElevatedWhy.ProgramNotAsBuilt); }
        return SnowflakeLayout.IsPinned(bytes, pinnedSha256) ? bytes : throw new ElevatedRefusal(ElevatedWhy.ProgramNotAsBuilt);
    }

    internal bool HasPinned() => program.Read(root, SnowflakeLayout.ExeName) is { } now && SnowflakeLayout.IsPinned(now, pinnedSha256);

    /// <summary>
    /// Puts the pinned program in place at once, for a stopped service whose settings no program can start on
    /// (<see cref="SnowflakeInstall"/>'s reset). What was there is not kept: with those settings it could not run either. A file left
    /// beside it is this update's to take away.
    /// </summary>
    internal void PutInPlace(byte[] pinned)
    {
        if (HasPinned()) { return; }
        program.Write(root, SnowflakeLayout.NewExeName, pinned);
        program.Rename(root, SnowflakeLayout.NewExeName, SnowflakeLayout.ExeName);
        if (!HasPinned()) { throw new IOException("The new program is not in place."); }
    }

    private sealed class Run(SnowflakeUpdate op, string? userSid, ForInstall? install = null)
    {
        private string? _reader = install is null ? userSid : null;
        private string? _rulesBefore;
        private bool _nobodyBefore, _openedToSomeone, _staysOpenToEveryone;

        private readonly SnowflakeService _service = new(op.Sc, op.Delay);
        private readonly GeoIpRefresh? _refresh = op.GeoIp is null ? null : new GeoIpRefresh(op.Conf, op.Lists, op.GeoIp, op.Root);
        private SnowflakeSettings _current = SnowflakeSettings.Default(SnowflakePorts.Lowest);
        private byte[] _oldConf = [], _pinned = [];
        private Work _work = Work.Nothing;
        private bool _lists, _exeMissing, _wasPaused, _stopTried, _startTried, _newWritten, _movedOld, _renaming, _movedNew;
        private bool _recoverStart, _answered, _restore, _blockMade;
        private bool _stopMade, _stopKept, _up, _pending, _notClosed;
        private byte[]? _stopFound, _confBeforeLimit;
        private SpeedLimit? _limitTaken;
        private string _startType = "demand";
        private ElevatedWhy _confProblem;

        /// <summary>Something was put right that a failed run leaves as it is.</summary>
        private bool _kept;
        private bool _bare;

        private bool Stopping => _work != Work.Nothing && _stopTried;

        /// <summary>
        /// How long a start that does not show yet is waited for. A virus scan can hold the file as well, and is no reason to wait longer.
        /// </summary>
        private static readonly TimeSpan UnseenLimit = TimeSpan.FromSeconds(10);

        public IReadOnlyList<ElevatedStep> Steps() =>
        [
            new("Checking that this sharing is yours", Check, Checks: true),
            new("Looking at the sharing program", Look, Checks: true),
            new("Looking for a newer list of countries", Find, Checks: true),
            new("Stopping sharing for a moment, if needed", Stop, UndoStop, Kept: () => _kept),
            new("Replacing the sharing program", Swap, UndoSwap),
            // once the program is in its place (a run cut short has it missing until the swap) and before it starts
            .. op.Blocks is not null ? (ElevatedStep[])[new(SnowflakeSetup.BlockStep, Block, UndoBlock)] : [],
            new("Saving the list of countries", Save, UndoSave),
            new("Telling Puddle Jumper to use it", Flags, UndoFlags),
            // while the service is stopped, and before the new program starts
            .. op.StopFile is not null ? (ElevatedStep[])[new(KeepStep, Keep, UndoKeep)] : [],
            new("Starting sharing again, if it was running", Start, UndoStart),
            // once the new program is in use: the old one refuses settings with the line
            .. op._oldLimit.TryFind(out SpeedLimit? limit) && limit is not null ? (ElevatedStep[])[new("Setting how fast it can send", Limit, UndoLimit)] : [],
            // once the new program is in use: nobody new can start the old one
            .. install is not null ? (ElevatedStep[])[new(SnowflakeSetup.WhoStep, Who, UndoWho, Kept: () => _kept)] : [],
            new("Removing the old sharing program", Remove, Irreversible: true),
        ];

        private async Task Check(CancellationToken ct)
        {
            string? state = await SettledAsync(ct).ConfigureAwait(false);
            if (state is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
            _pending = state.EndsWith("_PENDING", StringComparison.Ordinal);
            ServiceConfig? config = _service.Config(op.Service, ct);
            string? image = config?.ImagePath;
            if (!string.Equals(image, SnowflakeLayout.ImagePath(op.Root), StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            if (op.Files.FolderProblem(op.Root) is not null) { throw new ElevatedRefusal(ElevatedWhy.FolderNotSafe); }
            if (!SnowflakeLayout.IsPuddleJumpers(op.Files.CheckedMarker(op.Root), op.Service, install?.Records)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            if (install is null)
            {
                // The person is the one who set it up: the service lets them start, stop and pause it (the helper itself already refused
                // any account but the app's).
                await _service.RequireThePersonsAsync(op.Service, userSid!, ct).ConfigureAwait(false);
            }
            else
            {
                await FindReaderAsync(ct).ConfigureAwait(false);
            }
            _startType = config?.StartType ?? "demand";
            _bare = config is { HasIdentity: false };
            // The settings are kept as they are, so a swap needs settings the new program reads.
            // Look refuses otherwise. With nothing to swap, the settings are not this run's concern.
            try
            {
                _oldConf = op.Conf.Read(op.Root);
                string text = Encoding.ASCII.GetString(_oldConf);
                if (SnowflakeConf.TryParse(text, out SnowflakeSettings? current, out _)) { _current = current!; }
                else { _confProblem = ElevatedWhy.SettingsNotUsable; }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _confProblem = KeptSharing.IsHeld(e) ? ElevatedWhy.FileInUse : ElevatedWhy.SettingsNotUsable;
            }
            _wasPaused = state is "PAUSED" or "PAUSE_PENDING";
            _up = state != "STOPPED";
            _stopFound = op.StopFile?.Read(op.Root);
            // Windows Firewall must answer before anything is changed, as in set-up: a stopped firewall then fails the run here, with
            // nothing changed, instead of after sharing was stopped and its program swapped.
            if (op.Blocks is { } blocks) { _ = FirewallService.FindBlock(blocks, op.Service, op.Sc); }
        }

        /// <summary>
        /// Who may read the folders after this run: the one person in the service's rules, as an earlier set-up left it, or, when they name
        /// nobody (Windows put the service back bare, or a set-up was cut short before it wrote them), in the folder's. With none, or more
        /// than one, the account this run was given (null: nobody).
        /// </summary>
        private async Task FindReaderAsync(CancellationToken ct)
        {
            ScResult shown = await op.Sc.RunAsync(SnowflakeServiceCommands.SdShow(op.Service), ct).ConfigureAwait(false);
            if (!shown.Ok) { throw new InvalidOperationException("The service's permissions could not be read."); }
            _rulesBefore = shown.Output.Trim();
            // throws for rules that are not a service's: nothing has been changed
            IReadOnlyList<string> people = ServiceSddl.PeopleNamed(_rulesBefore);
            if (people.Count == 0 && op.Files.ReaderOf(op.Root) is { } inFolder) { people = [inFolder]; }
            if (install!.OnlyIfNobodyElse && (userSid is null || people.Any(p => !string.Equals(p, userSid, StringComparison.OrdinalIgnoreCase))))
            {
                if (userSid is not null && _service.IsAnotherPersons(people, userSid)) { throw new ElevatedRefusal(ElevatedWhy.AnotherAccountHasSettings); }
                // several, one Windows no longer knows, or nobody to open them to
                throw new InvalidOperationException("Another account already sees the numbers and settings.");
            }
            _nobodyBefore = people.Count == 0;
            _reader = people is [string one] ? one : userSid;
        }

        /// <summary>
        /// Writes the service's rules as this version sets them: the reader's rule and no other person's, and the rule for everyone signed
        /// in. Also gives a service from before the record existed its record. Rules that are already so are not
        /// written again.
        /// </summary>
        private async Task Who(CancellationToken ct)
        {
            // Looked at again: the look for newer lists came between, and rules changed since are not written over or put back from an old
            // copy.
            ScResult now = await op.Sc.RunAsync(SnowflakeServiceCommands.SdShow(op.Service), ct).ConfigureAwait(false);
            if (!now.Ok || !string.Equals(now.Output.Trim(), _rulesBefore, StringComparison.Ordinal))
            {
                _rulesBefore = null;   // nothing of this step's to put back
                throw new InvalidOperationException("The service's permissions changed while this was being checked.");
            }
            if (install!.Records?.NamesAnother(op.Service) == true)
            {
                _rulesBefore = null;
                throw new InvalidOperationException("The service was taken over while this was being checked.");
            }
            // Not undone either, and before the rules: an account that may start it finds a service that can share.
            if (_bare)
            {
                _kept = true;   // before the calls: one may fail half-way
                // its delay was lost too
                if (_service.Config(op.Service, ct)?.StartType == "auto") { await _service.RunAsync(SnowflakeServiceCommands.DelayedStart(op.Service), "starting it with Windows", ct).ConfigureAwait(false); }
                await _service.MakeOursAsync(op.Service, ct).ConfigureAwait(false);
            }
            if (install.Records is { } records && !records.ProvesPuddleJumper(op.Service))
            {
                _kept = true;
                records.Write(op.Service);   // not undone: it says only what the checks already showed
            }
            string updated = _rulesBefore!;
            foreach (string person in ServiceSddl.PeopleGranted(updated))
            {
                string sid;
                try { sid = ServiceSddl.SidOf(person); }
                catch (ArgumentException) { continue; }   // Windows' own or another program's rule, left as it is
                if (!string.Equals(sid, _reader, StringComparison.OrdinalIgnoreCase)) { updated = ServiceSddl.WithUser(updated, sid, grant: false); }
            }
            string? readerRule = _reader is null ? null : $"(A;;{ServiceSddl.StartStopPauseRights};;;{ServiceSddl.Trustee(_reader)})";
            if (readerRule is not null && !updated.Contains(readerRule, StringComparison.Ordinal)) { updated = ServiceSddl.WithUser(updated, _reader!, grant: true, ServiceSddl.StartStopPauseRights); }
            updated = ServiceSddl.WithEveryone(updated, grant: true);
            // nothing to write, nothing to put back
            if (string.Equals(updated, _rulesBefore, StringComparison.Ordinal)) { _rulesBefore = null; return; }
            await _service.RunAsync(SnowflakeServiceCommands.SdSet(op.Service, updated), "setting the service's permissions", ct).ConfigureAwait(false);
            ScResult after = await op.Sc.RunAsync(SnowflakeServiceCommands.SdShow(op.Service), ct).ConfigureAwait(false);
            bool everyoneThere = after.Ok && after.Output.Contains(ServiceSddl.EveryoneRule, StringComparison.Ordinal);
            if (!after.Ok || !everyoneThere || (readerRule is not null && !after.Output.Contains(readerRule, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException("The service's permissions were not recorded.");
            }
        }

        private async Task UndoWho(CancellationToken ct)
        {
            if (_rulesBefore is null) { return; }
            _staysOpenToEveryone = !_rulesBefore.Contains(ServiceSddl.EveryoneRule, StringComparison.Ordinal);
            try
            {
                await _service.RunAsync(SnowflakeServiceCommands.SdSet(op.Service, _rulesBefore), "putting the service's permissions back", ct).ConfigureAwait(false);
                _staysOpenToEveryone = false;
            }
            finally { if (_staysOpenToEveryone) { _staysOpenToEveryone = await MayBeOpenToEveryoneAsync(ct).ConfigureAwait(false); } }
        }

        /// <summary>False only when Windows shows rules without everyone's.</summary>
        private async Task<bool> MayBeOpenToEveryoneAsync(CancellationToken ct)
        {
            ScResult now = await op.Sc.RunAsync(SnowflakeServiceCommands.SdShow(op.Service), ct).ConfigureAwait(false);
            return !now.Ok || now.Output.Contains(ServiceSddl.EveryoneRule, StringComparison.Ordinal);
        }

        private Task Look(CancellationToken ct)
        {
            _pinned = op.Pinned();
            byte[]? inUse = op.Program.Read(op.Root, SnowflakeLayout.ExeName);
            bool leftovers = op.Program.Exists(op.Root, SnowflakeLayout.NewExeName) || op.Program.Exists(op.Root, SnowflakeLayout.OldExeName);
            _exeMissing = inUse is null;
            if (inUse is null)
            {
                // A run cut short between its two renames: the old program is beside, and goes back first.
                // With nothing beside it, the program is gone (an antivirus may have removed it) and the pinned one is put in its place.
                // The usual checks already showed this is this app's proxy.
                _restore = !op.Program.Exists(op.Root, SnowflakeLayout.OldExeName);
                _work = Work.Swap;
            }
            else if (SnowflakeLayout.IsPinned(inUse, op.PinnedSha256)) { _work = leftovers ? Work.Tidy : Work.Nothing; }
            else { _work = Work.Swap; }
            // One that stays between two states may never come out of it: the swap ends it. Nothing else here would.
            if (_pending && _work != Work.Swap) { throw new ElevatedRefusal(ElevatedWhy.ProxyBusy); }
            // The earlier program still runs, moved aside by a run that was cut short: it is stopped and the new one started, which needs
            // what a swap needs.
            if (_work == Work.Swap || (_work == Work.Tidy && _up && op.Program.IsInUse(op.Root, SnowflakeLayout.OldExeName))) { RequireStartable(_up); }
            return Task.CompletedTask;
        }

        private void RequireStartable(bool up)
        {
            if (_confProblem != ElevatedWhy.None) { throw new ElevatedRefusal(_confProblem); }
            // Switched off in Windows while it was up: once stopped it could be started neither with the new program nor by the undo.
            if (up && _startType == "disabled") { throw new InvalidOperationException("Sharing is switched off in Windows."); }
        }

        /// <summary>Missing or invalid lists do not fail the update.</summary>
        private async Task Find(CancellationToken ct)
        {
            if (_work != Work.Swap || _refresh is null) { return; }
            try
            {
                await _refresh.FindAsync(_current, _oldConf, ct).ConfigureAwait(false);
                _lists = !_refresh.NothingToDo;
            }
            catch (Exception e) when (e is ElevatedRefusal or IOException or InvalidOperationException or TimeoutException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
                _lists = false;
            }
        }

        /// <summary>
        /// For a proxy set up before the home network block existed. An existing block, or a rule of that name for another program, is left
        /// alone.
        /// </summary>
        private Task Block(CancellationToken ct)
        {
            string name = SnowflakeProxy.HomeNetworkBlockName(op.Service);
            if (op.Blocks!.Find(name) is not null) { return Task.CompletedTask; }
            _blockMade = true;   // before the call, as set-up does: a rule half-made by a failure is still taken away
            op.Blocks.Create(name, ProgramPath);
            return Task.CompletedTask;
        }

        /// <summary>A rule of that name for another program, made since, is not this run's and stays.</summary>
        private Task UndoBlock(CancellationToken ct)
        {
            if (!_blockMade) { return Task.CompletedTask; }
            string name = SnowflakeProxy.HomeNetworkBlockName(op.Service);
            if (op.Blocks!.Find(name) is { } app && string.Equals(app, ProgramPath, StringComparison.OrdinalIgnoreCase)) { op.Blocks.Remove(name); }
            _blockMade = false;
            return Task.CompletedTask;
        }

        private string ProgramPath => Path.Join(op.Root, SnowflakeLayout.ExeName);

        private async Task Stop(CancellationToken ct)
        {
            // Asked again before the first change: the look for newer lists came between.
            if (install?.Records?.NamesAnother(op.Service) == true) { throw new InvalidOperationException("The service was taken over while this was being checked."); }
            // A proxy set up by an earlier version let every account read its two folders: closed here whether or not there is a program to
            // replace, and never opened again by a later failure. Where nobody was named, a failed run leaves them closed to everybody: an
            // account that could read the settings and not change them would not be asked for permission again. Where several were named
            // they stay open to this one.
            CloseFolders();
            bool hadNumbers = op.Numbers?.IsThere(op.Service) == true;
            if (op.Numbers?.Make(op.Service) == true && !hadNumbers) { _kept = true; }   // a failure stops nothing
            if (_work != Work.Swap) { return; }
            // a start, a stop or a pause still going on is waited for, as the settings change waits for it
            string? state = await SettledAsync(ct).ConfigureAwait(false);
            if (state is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
            if (state == "STOPPED")
            {
                await StopAndEndAsync(ct).ConfigureAwait(false);   // one that was taken over may say so and run on
                // Stays stopped, except after a run cut short between its renames, which stopped the service and never restarted it: it is
                // started if the settings say sharing was on and the service is not disabled. With the program in place nothing shows a
                // cut-short run, so a service stopped by hand stays stopped. A program that was missing is treated the same way once it is
                // put back. A run for the setup program or for Start sharing never starts sharing that is not running.
                _recoverStart = install is null && _exeMissing && _current.Enabled && _startType != "disabled";
                return;
            }
            _wasPaused = state is "PAUSED" or "PAUSE_PENDING";
            _stopTried = true;   // before the call: a stop that fails part-way is put back by starting it again
            await StopAndEndAsync(ct).ConfigureAwait(false);
        }

        private async Task StopAndEndAsync(CancellationToken ct)
        {
            try { await _service.StopAndEndAsync(op.Service, op.Root, IsOurs, SnowflakeService.StopSeconds, ct).ConfigureAwait(false); }
            catch (ElevatedNotClosedException)
            {
                _notClosed = true;
                throw;
            }
        }

        // the record first: the program can hold the marker
        private bool IsOurs() => (install?.Records?.ProvesPuddleJumper(op.Service) == true && !install.Records.NamesAnother(op.Service))
            || SnowflakeLayout.IsPuddleJumpers(op.Files.CheckedMarker(op.Root), op.Service, install?.Records);

        /// <summary>
        /// Folders that named nobody are closed to everybody first, which is how a failed run leaves them, and only then opened to this
        /// account: what the first of the two changed is what stays.
        /// </summary>
        private void CloseFolders()
        {
            string sid = ServiceIdentity.Sid(op.Service);
            if (!_nobodyBefore || _reader is null)
            {
                op.Files.ProtectFolders(op.Root, sid, _reader, () => _kept = true);
                return;
            }
            op.Files.ProtectFolders(op.Root, sid, null, () => _kept = true);
            _openedToSomeone = true;   // before the call: it may fail half-way
            op.Files.ProtectFolders(op.Root, sid, _reader);
        }

        private async Task UndoStop(CancellationToken ct)
        {
            try { if (_openedToSomeone) { op.Files.ProtectFolders(op.Root, ServiceIdentity.Sid(op.Service), null); } }
            finally { await StartAgainAsync(ct).ConfigureAwait(false); }   // a file that cannot be closed does not leave sharing off
        }

        private async Task StartAgainAsync(CancellationToken ct)
        {
            if (!_stopTried) { return; }
            // For the setup program and for Start sharing: sharing the person had stopped is left not running, not started and then paused.
            // The program going back may be one that shares as soon as it starts. Start sharing starts it.
            if (install is not null && _wasPaused && await SettledAsync(ct).ConfigureAwait(false) is null or "STOPPED") { return; }
            await BringBackAsync("Sharing did not start again", ct).ConfigureAwait(false);
        }

        /// <summary>
        /// The service's state once it is no longer between two, or the one it is still in after
        /// <see cref="SnowflakeSettingsChange.SettleLimit"/>: a stop that was given up on may still end.
        /// </summary>
        private async Task<string?> SettledAsync(CancellationToken ct)
        {
            string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            for (TimeSpan waited = TimeSpan.Zero; state is not null && state.EndsWith("_PENDING", StringComparison.Ordinal) && waited < SnowflakeSettingsChange.SettleLimit; waited += TimeSpan.FromSeconds(1))
            {
                await (op.Delay ?? Task.Delay)(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            }
            return state;
        }

        /// <summary>Starts it if it is stopped, waits for it to answer, and pauses it again if it was paused.</summary>
        private async Task BringBackAsync(string failure, CancellationToken ct)
        {
            string? state = await SettledAsync(ct).ConfigureAwait(false);
            if (state is null) { return; }
            // it never stopped, so there is nothing to put back
            if (_notClosed && state == "STOP_PENDING") { return; }
            if (state.EndsWith("_PENDING", StringComparison.Ordinal)) { throw new InvalidOperationException($"{failure}: Windows did not finish stopping it."); }
            if (state == "STOPPED")
            {
                // a refusal shows as the proxy not answering
                _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false);
                string why = await op.Runtime.WaitUpAsync(op.Service, _current.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false);
                if (why.Length != 0) { throw new InvalidOperationException($"{failure}: {why}.{await HeldAsync(ct).ConfigureAwait(false)}"); }
                state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            }
            if (_wasPaused && state != "PAUSED" && !await _service.HoldPausedAsync(op.Service, ct).ConfigureAwait(false))
            {
                throw new InvalidOperationException("Sharing could not be paused again; it was left stopped.");
            }
        }

        /// <summary>
        /// After a start that could not be confirmed: a proxy that was paused is left paused, or else stopped, and the failure says which.
        /// </summary>
        private async Task<string> HeldAsync(CancellationToken ct)
        {
            if (!_wasPaused) { return string.Empty; }
            try { return await _service.HoldPausedAsync(op.Service, ct).ConfigureAwait(false) ? " It was left paused." : " It was left stopped."; }
            // the reason before it stays first
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException) { return " It could not be left paused."; }
        }

        private Task PauseAsync(CancellationToken ct) => _service.PauseAgainAsync(op.Service, ct);

        private Task Swap(CancellationToken ct)
        {
            if (_work != Work.Swap) { return Task.CompletedTask; }
            if (_restore)
            {
                // Nothing to keep: write the pinned program beside, rename it into the empty name and check it there.
                // The rename never replaces, so a file that appeared meanwhile stays and the run fails with nothing changed.
                _newWritten = true;
                op.Program.Write(op.Root, SnowflakeLayout.NewExeName, _pinned);
                _renaming = true;
                op.Program.Rename(op.Root, SnowflakeLayout.NewExeName, SnowflakeLayout.ExeName, replace: false);
                _movedNew = true;   // after the rename, which is one step: only a program this run put there is taken away again
                byte[]? back = op.Program.Read(op.Root, SnowflakeLayout.ExeName);
                if (back is null || !SnowflakeLayout.IsPinned(back, op.PinnedSha256)) { throw new IOException("The program was not put back."); }
                return Task.CompletedTask;
            }
            // a run that was cut short: the old program goes back first
            if (_exeMissing) { op.Program.Rename(op.Root, SnowflakeLayout.OldExeName, SnowflakeLayout.ExeName); }
            // a leftover of a run that was cut short is not the program that is in use
            else if (op.Program.Exists(op.Root, SnowflakeLayout.OldExeName)) { op.Program.Delete(op.Root, SnowflakeLayout.OldExeName); }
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

        private async Task UndoSwap(CancellationToken ct)
        {
            // Everyone's rule is for a program that keeps a stop, and other accounts tell it by that rule: the earlier one stays beside.
            if (_staysOpenToEveryone && _movedNew) { return; }
            // Windows does not replace a program that runs, and anybody signed in may have started the new one since the undo of the start.
            if ((_movedNew || _renaming) && await SeenAsync(SnowflakeLayout.ExeName, ct).ConfigureAwait(false) is { } state && state != "STOPPED")
            {
                _wasPaused |= state == "PAUSED";
                _stopTried |= !_restore;   // it was on, and is left on, where there is a program to go back to
                await _service.StopAsync(op.Service, ct).ConfigureAwait(false);
            }
            // The old program goes back over whatever is at the program's name. If the rename never happened there is no old file to put
            // back.
            if (_movedOld && op.Program.Exists(op.Root, SnowflakeLayout.OldExeName))
            {
                op.Program.Rename(op.Root, SnowflakeLayout.OldExeName, SnowflakeLayout.ExeName);
            }
            // A program put back where there was none is removed again, so a failed run leaves the folder as found.
            // If a rename reported an error but happened, the file at the program's name is the one this run wrote.
            // Any other program there came from elsewhere and stays.
            if (_restore && (_movedNew || (_renaming && !op.Program.Exists(op.Root, SnowflakeLayout.NewExeName) && InUseIsPinned()))) { op.Program.Delete(op.Root, SnowflakeLayout.ExeName); }
            if (_newWritten) { op.Program.Delete(op.Root, SnowflakeLayout.NewExeName); }
            _movedOld = _movedNew = _newWritten = _renaming = false;
        }

        /// <summary>
        /// The service's state, once it is not between two. A program that was just started can run before Windows shows its service as
        /// started; its file is in use from the first, so a stopped service with that file in use is asked about again for a while.
        /// </summary>
        private async Task<string?> SeenAsync(string name, CancellationToken ct)
        {
            string? state = await SettledAsync(ct).ConfigureAwait(false);
            for (TimeSpan waited = TimeSpan.Zero; state == "STOPPED" && waited < UnseenLimit && op.Program.IsInUse(op.Root, name); waited += TimeSpan.FromSeconds(1))
            {
                await (op.Delay ?? Task.Delay)(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
                state = await SettledAsync(ct).ConfigureAwait(false);
            }
            return state;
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

        /// <summary>
        /// Makes the stop file match how sharing was found, for a service this run stopped: paused, the file is there before the new
        /// program starts (it says no time: an earlier program kept none). A file that is there is kept, whatever it says and however
        /// sharing was found, and the new program comes up stopped: one that was not there at the check, or says something else, is a Stop
        /// pressed since, so that a failure leaves it stopped too. A service found stopped is left with what it has.
        /// </summary>
        private Task Keep(CancellationToken ct)
        {
            if (!Stopping) { return Task.CompletedTask; }
            byte[]? there = op.StopFile!.Read(op.Root);
            if (_wasPaused)
            {
                _stopKept = true;
                if (there is not null) { return Task.CompletedTask; }   // the program that was paused made it, with its own time
                _stopMade = true;   // before the call: a file half-made by a failure is still taken away
                op.StopFile.Make(op.Root, ProxyStop.TimeNotKnown);
                return Task.CompletedTask;
            }
            if (there is null) { return Task.CompletedTask; }
            if (_stopFound is null || !there.AsSpan().SequenceEqual(_stopFound))
            {
                _wasPaused = true;
            }
            _stopKept = true;
            return Task.CompletedTask;
        }

        /// <summary>A file with anything but what this run wrote is somebody's stop, and stays.</summary>
        private Task UndoKeep(CancellationToken ct)
        {
            // the new program stays, and so does the stop it reads
            if (_staysOpenToEveryone) { return Task.CompletedTask; }
            // its start only: a write cut short
            if (_stopMade && op.StopFile!.Read(op.Root) is { } made && ProxyStop.TimeNotKnown.AsSpan().StartsWith(made)) { op.StopFile.Delete(op.Root); }
            _stopMade = _stopKept = false;
            return Task.CompletedTask;
        }

        /// <summary>
        /// Looked at after the swap and not before it: from the swap on, a start is one of the new program, so nothing is missed in
        /// between. With nothing swapped, only the earlier program is of concern: a run that was cut short left it running.
        /// </summary>
        private async Task TakeStartedAsync(string? state, CancellationToken ct)
        {
            // stopped by this run, or no earlier program that could have been started
            if (_stopTried || _restore || state is null or "STOPPED") { return; }
            if (_work == Work.Tidy)
            {
                if (!op.Program.IsInUse(op.Root, SnowflakeLayout.OldExeName)) { return; }
                RequireStartable(up: true);
            }
            _wasPaused = state == "PAUSED";
            _stopTried = true;   // it was on: a failure from here on leaves it on
            if (op.StopFile is not null) { await Keep(ct).ConfigureAwait(false); }
        }

        private async Task Start(CancellationToken ct)
        {
            if (_work == Work.Nothing) { return; }
            await TakeStartedAsync(await SeenAsync(SnowflakeLayout.OldExeName, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
            if (!Stopping && !_recoverStart) { return; }
            _startTried = true;
            // An account that may start the service can have started the earlier program between the stop and the swap: it is stopped
            // again, so what runs is the new one.
            if (await _service.StateAsync(op.Service, ct).ConfigureAwait(false) is { } up && up != "STOPPED")
            {
                if (up == "PAUSED" && !_wasPaused)
                {
                    _wasPaused = true;   // somebody pressed Stop meanwhile, and that stays
                    if (op.StopFile is not null) { await Keep(ct).ConfigureAwait(false); }
                }
                await _service.StopAsync(op.Service, ct).ConfigureAwait(false);
            }
            // a refusal shows as the proxy not answering
            _ = await op.Sc.RunAsync(SnowflakeServiceCommands.Start(op.Service), ct).ConfigureAwait(false);
            string why = await op.Runtime.WaitUpAsync(op.Service, _current.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false);
            if (why.Length != 0)
            {
                // A program put back where there was none was asked for and passed the pin check, so it stays.
                // The window shows whether sharing is on.
                if (_restore) { return; }
                throw new InvalidOperationException($"Sharing did not start: {why}.");
            }
            string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
            _answered = state is "RUNNING" or "PAUSED";   // seen running with its page answering: only now is the old program not needed
            if (!_wasPaused && !_stopKept) { return; }
            // With the stop file there, the program pauses by itself a moment after it starts, and a pause sent meanwhile would be refused:
            // wait for it. Without the file, or if it does not show as paused in time, it is paused as before.
            if (_stopKept && await _service.ShowsPausedAsync(op.Service, ct).ConfigureAwait(false)) { return; }
            await PauseAsync(ct).ConfigureAwait(false);
        }

        private async Task UndoStart(CancellationToken ct)
        {
            if (!_startTried) { return; }
            // Paused with no stop of this run's: somebody pressed Stop meanwhile, which the earlier program may not know of when it is
            // back.
            if (!_stopKept && await _service.StateAsync(op.Service, ct).ConfigureAwait(false) == "PAUSED") { _wasPaused = true; }
            // so the old program can be put back, and the stop's undo starts it again
            await _service.StopAsync(op.Service, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Moves an earlier version's speed limit from Windows into the settings: the lower of the two numbers is written, the running
        /// program must report it, and then the one in Windows goes. Not reported, or not running, both stay and the lower holds; the next
        /// run tries again. That is no reason to fail.
        /// </summary>
        private async Task Limit(CancellationToken ct)
        {
            if (_confProblem != ElevatedWhy.None || !op._oldLimit.TryFind(out SpeedLimit? old) || old is null) { return; }
            if (!InUseIsPinned()) { return; }
            byte[] before = op.Conf.Read(op.Root);
            if (!SnowflakeConf.TryParse(Encoding.ASCII.GetString(before), out SnowflakeSettings? now, out _)) { return; }
            int counts = op._oldLimit.Counts(old), mbit = OldSpeedLimit.Lower(now!.RateMbit, counts);
            bool up = await _service.StateAsync(op.Service, ct).ConfigureAwait(false) is "RUNNING" or "PAUSED";
            if (mbit != now.RateMbit)
            {
                _confBeforeLimit = before;   // before the call: a write that fails at its last look may have put the new file in place
                op.Conf.Write(op.Root, Encoding.ASCII.GetBytes(SnowflakeConf.Write(now with { RateMbit = mbit })));
                if (up) { await _service.RunAsync(SnowflakeServiceCommands.ParamChange(op.Service), "asking Puddle Jumper to read its settings again", ct).ConfigureAwait(false); }
            }
            if (counts > 0 && (!up || !await op.Runtime.ReportsRateAsync(op.Service, now.MetricsPort, mbit, OldSpeedLimit.ReportLimit, ct).ConfigureAwait(false))) { return; }
            _limitTaken = old;   // before the call: the undo makes it again even if this half fails
            try { op._oldLimit.Remove(); }
            catch (Exception e) when (WindowsSpeedLimits.IsLookupFailure(e)) { /* it stays until the next run */ }
        }

        /// <summary>
        /// The limit in Windows and the settings as they were, before the undo of the start and the swap: the old program never meets the
        /// new line.
        /// </summary>
        private async Task UndoLimit(CancellationToken ct)
        {
            try
            {
                if (_confBeforeLimit is { } before)
                {
                    op.Conf.Write(op.Root, before);
                    _confBeforeLimit = null;
                    if (await _service.StateAsync(op.Service, ct).ConfigureAwait(false) is "RUNNING" or "PAUSED")
                    {
                        await _service.RunAsync(SnowflakeServiceCommands.ParamChange(op.Service), "asking Puddle Jumper to read its old settings again", ct).ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                if (_limitTaken is { } old) { op._oldLimit.PutBack(old); }
                _limitTaken = null;
            }
        }

        /// <summary>
        /// Only after the new program has been seen answering: the service running (or paused) with its status page up. A file that cannot
        /// be removed, for example while an antivirus scan holds it, is left until the next program change or removal of sharing.
        /// </summary>
        private async Task Remove(CancellationToken ct)
        {
            if (_work == Work.Nothing) { return; }
            bool answered = _work == Work.Swap ? _answered : await AnsweringAsync(ct).ConfigureAwait(false);
            if (answered) { TryDelete(SnowflakeLayout.OldExeName); }
            TryDelete(SnowflakeLayout.NewExeName);   // never run, so never needed
        }

        /// <summary>
        /// With the right program in place and a file beside it: true only when the service is running or paused and its page answers.
        /// </summary>
        private async Task<bool> AnsweringAsync(CancellationToken ct)
        {
            try
            {
                string? state = await _service.StateAsync(op.Service, ct).ConfigureAwait(false);
                if (state is not ("RUNNING" or "PAUSED")) { return false; }
                return (await op.Runtime.WaitUpAsync(op.Service, _current.MetricsPort, SnowflakeSetup.StartLimit, ct).ConfigureAwait(false)).Length == 0;
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or TimeoutException or UnauthorizedAccessException)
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

    /// <summary>Under its own name or one it has beside itself during an update.</summary>
    internal bool HasProgram() =>
        program.Exists(root, SnowflakeLayout.ExeName) || program.Exists(root, SnowflakeLayout.OldExeName) || program.Exists(root, SnowflakeLayout.NewExeName);

    private string PinnedSha256 => pinnedSha256;

    private IProxyLists Lists => lists;

    private IProxyStop? StopFile => stop;

    private ISharedNumbersKey? Numbers => numbers;

    private IGeoIpSource? GeoIp => geoIp;

    private IHomeNetworkBlocks? Blocks => blocks;

    private IProxyRuntime Runtime => runtime;

    private string Root => root;

    private string Service => service;

    private Func<TimeSpan, CancellationToken, Task>? Delay => delay;
}
