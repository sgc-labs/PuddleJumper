// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Sets up a Snowflake proxy as a low-privilege Windows service (a port of tools\Snowflake-Setup.ps1).
/// If a step fails, the earlier steps are undone, newest first. Nothing existing is reused or replaced.
/// Country lists come from <paramref name="geoIp"/> when it has a usable pair; otherwise the proxy runs and counts every country as unknown.
/// </summary>
public sealed class SnowflakeSetup(IServiceManager sc, IEventSources events, IProxyFiles files, IProxyRuntime runtime, ISnowflakeExeSource exe, string pinnedSha256, string root,
    string service = SnowflakeProxy.ServiceName, Func<DateTime>? now = null, Func<TimeSpan, CancellationToken, Task>? delay = null, Func<int, int>? random = null, IPcInventory? inventory = null, ISpeedLimits? limits = null, IGeoIpSource? geoIp = null,
    IHomeNetworkBlocks? blocks = null, IServiceRecords? records = null, Func<bool>? home = null, ISharedNumbersKey? numbers = null) : IElevatedOperation
{
    /// <summary>The speed limit an earlier version left in Windows.</summary>
    private readonly OldSpeedLimit _oldLimit = new(limits, service, root, home);

    /// <summary>The name on the allowlist.</summary>
    public const string OperationName = SupportVocabulary.SetupOperationName;

    /// <summary>
    /// Whether a new proxy pauses on a metered connection when the request does not say. It does, so an app that does not ask
    /// does not use up a phone's data. A proxy set up before this setting keeps sharing on metered connections.
    /// </summary>
    public const bool PauseOnMeteredUnlessSaid = true;

    /// <summary>How long the proxy has to answer before the setup counts as failed.</summary>
    public static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(30);

    private const string DisplayName = "SGC Labs Snowflake proxy";

    /// <summary>The step that makes the home network block. The update reuses this text for proxies set up before the block existed.</summary>
    internal const string BlockStep = "Keeping it off your home network";

    /// <summary>The step that takes away a folder of ours left by a set-up or removal cut short. On most set-ups there is none, and it does nothing.</summary>
    internal const string ClearStep = "Clearing what was left from before, if needed";

    /// <summary>The step that names who may start and stop sharing, in a set-up the setup program runs.</summary>
    internal const string WhoStep = "Setting who may start and stop it";

    /// <summary>The step that puts the stop in place, so that nothing is shared until Start sharing is pressed.</summary>
    internal const string StoppedStep = "Leaving it stopped until you start it";

    /// <summary>The last step of a set-up the setup program runs.</summary>
    internal const string ReadyStep = "Getting it ready to start";

    /// <summary>
    /// The settings a set-up by the setup program starts with: 10 people, no monthly limit, a month that starts on the 1st, paused on battery
    /// and on a limited-data connection. The port is chosen when it runs.
    /// </summary>
    public static SnowflakeSettings StartingSettings { get; } = new(10, SnowflakePorts.Lowest, 0, 1, PauseOnBattery: true, Enabled: true, PauseOnMetered: PauseOnMeteredUnlessSaid);

    /// <inheritdoc />
    public string Name => OperationName;

    /// <summary>
    /// The steps of a set-up that asks nothing: the one the setup program runs, and the app's Start sharing when sharing is missing. The same steps
    /// in the same order as <see cref="Plan"/>, with <see cref="StartingSettings"/> and no speed limit, and with these differences:
    /// <list type="bullet">
    /// <item>The person's stop is put in the data folder (<paramref name="stop"/>) before the service is told to start with Windows and before it is first
    /// started, so the program comes up stopped, then and after every restart, until Start sharing is pressed.</item>
    /// <item><paramref name="readerSid"/> is the one account that may read the folders, or null for none. Nothing but that account, the service,
    /// administrators and the system is ever named there.</item>
    /// <item>With <paramref name="everyone"/>, everyone signed in at the PC may start, pause and continue the service (<see cref="ServiceSddl.EveryoneRule"/>).</item>
    /// <item>Tor on the PC does not refuse it: nothing is shared yet, and the question about a bridge is the app's, when Start sharing is pressed.
    /// Another Snowflake proxy, or services that cannot be read, still do.</item>
    /// <item>With <paramref name="startNow"/> false the service is left not running; Windows starts it, stopped, when the PC next starts.</item>
    /// <item><paramref name="keep"/> and <paramref name="keepRateMbit"/> are the settings and the speed limit of a folder of ours whose service is gone:
    /// they are used in place of the starting ones (the port is chosen again). The speed limit is an earlier version's in Windows, 0 for none; the lower of it and
    /// the settings' own is used. Null is one Windows did not tell: it is left as it is.</item>
    /// <item><paramref name="stopContent"/> is what the stop says (<see cref="ProxyStop.NoTime"/> when null).</item>
    /// <item><paramref name="putTotals"/> puts what was shared before in the new data folder, before the program first runs.</item>
    /// <item><paramref name="again"/> saves what was kept before anything is cleared, and takes that away once the new sharing holds it.</item>
    /// <item><paramref name="clearService"/> takes away a service of ours that is made again, once every check that can refuse has passed.</item>
    /// </list>
    /// </summary>
    internal IReadOnlyList<ElevatedStep> PlanForInstall(string? readerSid, IProxyStop stop, bool everyone, bool startNow = true, SnowflakeSettings? keep = null, int? keepRateMbit = 0,
        byte[]? stopContent = null, Action? putTotals = null, WhileMadeAgain? again = null, ElevatedStep? clearService = null)
    {
        ArgumentNullException.ThrowIfNull(stop);
        if (readerSid is not null) { _ = ServiceSddl.Trustee(readerSid); }   // throws for anything but a local or domain account
        SnowflakeSettings settings = keep ?? StartingSettings;
        settings = settings with { RateMbit = OldSpeedLimit.Lower(settings.RateMbit, Math.Clamp(keepRateMbit ?? 0, 0, SnowflakeProxy.MaxMbit)) };
        _ = SnowflakeConf.Write(settings);
        _ = SnowflakeServiceCommands.Create(service, DisplayName, SnowflakeLayout.ImagePath(root));
        return new Run(this, readerSid, settings, bridgeAccepted: false, notCheckedAccepted: false, new ForInstall(stop, everyone, startNow, stopContent ?? ProxyStop.NoTime, putTotals, again, LeavesLimit: keepRateMbit is null, clearService)).Steps();
    }

    /// <summary>What a set-up by the setup program does differently (<see cref="PlanForInstall"/>).</summary>
    private sealed record ForInstall(IProxyStop Stop, bool Everyone, bool StartNow, byte[] StopContent, Action? PutTotals, WhileMadeAgain? Again, bool LeavesLimit, ElevatedStep? ClearService);

    /// <summary>What was kept of sharing that is made again, outside its folder while that is cleared.</summary>
    /// <param name="Save">Writes it; done again it writes the same.</param>
    /// <param name="Forget">Takes it away.</param>
    internal sealed record WhileMadeAgain(Action Save, Action Forget);

    /// <inheritdoc />
    public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
    {
        ElevatedArgs.Keys(args, ["userSid", "capacity", "capGB", "capDay", "pauseOnBattery"], "rateMbit", "torWarningAccepted", "torNotCheckedAccepted", "pauseOnMetered");
        string userSid = ElevatedArgs.Text(args, "userSid");
        _ = ServiceSddl.Trustee(userSid);   // throws for anything but a local or domain account
        SnowflakeSettings settings = new(ElevatedArgs.Number(args, "capacity"), SnowflakePorts.Lowest, ElevatedArgs.Number(args, "capGB"), ElevatedArgs.Number(args, "capDay"), ElevatedArgs.Bool(args, "pauseOnBattery"), Enabled: true,
            PauseOnMetered: args.ContainsKey("pauseOnMetered") ? ElevatedArgs.Bool(args, "pauseOnMetered") : PauseOnMeteredUnlessSaid);
        int rate = args.ContainsKey("rateMbit") ? ElevatedArgs.Number(args, "rateMbit") : 0;
        if (rate is < 0 or > SnowflakeProxy.MaxMbit) { throw new ArgumentException("The speed limit is out of range."); }
        settings = settings with { RateMbit = rate };
        _ = SnowflakeConf.Write(settings);   // throws for a value out of range
        _ = SnowflakeServiceCommands.Create(service, DisplayName, SnowflakeLayout.ImagePath(root));   // and for a name that is not plain
        bool bridgeAccepted = args.ContainsKey("torWarningAccepted") && ElevatedArgs.Bool(args, "torWarningAccepted");
        bool notCheckedAccepted = args.ContainsKey("torNotCheckedAccepted") && ElevatedArgs.Bool(args, "torNotCheckedAccepted");
        return new Run(this, userSid, settings, bridgeAccepted, bridgeAccepted || notCheckedAccepted).Steps();
    }

    private sealed class Run(SnowflakeSetup setup, string? userSid, SnowflakeSettings settings, bool bridgeAccepted, bool notCheckedAccepted, ForInstall? install = null)
    {
        private readonly SnowflakeService _service = new(setup.Sc, setup.Delay);
        private byte[] _exe = [];
        private GeoIpFiles? _lists;
        private int _port;
        private string _serviceSid = string.Empty;
        private string? _rulesBefore;
        private SpeedLimit? _oldTaken;
        private bool _serviceMade, _sourceMade, _folderMade, _blockMade, _parentExisted = true, _clearLeft, _clearSource, _forgotten, _notSaved;
        private bool _emptyFolderLeft, _blockLeft, _takenAway;

        public IReadOnlyList<ElevatedStep> Steps() =>
        [
            new("Checking your computer", Check, Checks: true),
            .. setup.GeoIp is not null ? (ElevatedStep[])[new("Looking for the list of countries", FindLists, Checks: true)] : [],
            .. install?.ClearService is { } service ? (ElevatedStep[])[service] : [],
            new(ClearStep, ClearLeft, Kept: HasTakenAway),   // without a service of ours to clear, the first change
            new("Adding sharing to Windows", MakeService, UndoService),
            new("Adding its record of what happens", MakeSource, UndoSource),
            new("Putting its files in their own folder", MakeFolder, UndoFolder),
            // Before anyone but an administrator may start the service: a start from here on comes up stopped. The folder's undo takes the file with it.
            .. install is not null ? (ElevatedStep[])[new(StoppedStep, LeaveStopped)] : [],
            .. setup.Blocks is not null ? (ElevatedStep[])[new(BlockStep, MakeBlock, UndoBlock)] : [],
            // A person's set-up gives them their rule and then starts. The setup program's starts first, as the system, and writes the rules last:
            // until the program is up and seen stopped nobody but an administrator can start, pause or continue it, so no other account can get
            // in the way of that first start. The service's undo takes the rules with it.
            .. install is null
                ? (ElevatedStep[])[new("Letting you start and pause it", GrantUser), new("Starting sharing", Start, UndoStart)]
                : [new(ReadyStep, StartAndForget, SaveAndUndoStart), new(WhoStep, GrantUser, UndoGrant)],
        ];

        // The folder above is named as the one to delete only when it is there and is the one other accounts can change.
        private ElevatedWhy Unsafe() => setup.Files.ParentAloneIsUnsafe(setup.Root) ? ElevatedWhy.SharedFolderBlocks : ElevatedWhy.FolderNotSafe;

        private async Task Check(CancellationToken ct)
        {
            if (install?.ClearService is null && await _service.StateAsync(setup.Service, ct).ConfigureAwait(false) is not null) { throw new ElevatedRefusal(ElevatedWhy.ProxyExists); }
            if (setup.Files.Exists(setup.Root) && !setup.Files.LeftEmptyByAnother(setup.Root))
            {
                // One that other accounts can change is never cleared: the person is told which folder to fix.
                if (setup.Files.FolderProblem(setup.Root) is not null) { throw new ElevatedRefusal(Unsafe()); }
                // Ours, left by a set-up or removal cut short, is cleared by the first change below; anything else is not ours to delete.
                if (!LeftByUs()) { throw new ElevatedRefusal(ElevatedWhy.FolderInTheWay); }
                _clearLeft = true;
            }
            // A record of ours left with no service (deleted by hand, or a removal cut short) is cleared with the folder by a set-up that asks nothing:
            // there is no button left to clear it with. Anyone else's of that name still refuses.
            EventSourceKind source = setup.Events.KindOf(setup.Service);
            _clearSource = install is not null && source == EventSourceKind.Own;
            if (source != EventSourceKind.None && !_clearSource) { throw new ElevatedRefusal(ElevatedWhy.NameInUse); }
            if (setup.Files.ParentProblem(setup.Root) is not null) { throw new ElevatedRefusal(Unsafe()); }
            _parentExisted = setup.Files.ParentExists(setup.Root);   // a folder above the proxy's that this setup makes is taken away again if the setup fails
            // A home network block for this program may be left over from an interrupted removal; it is made again.
            // A block with that name for another program is not ours to replace.
            string? blocked = setup.LookForBlock();
            if (blocked is not null && !setup.IsOurExe(blocked)) { throw new ElevatedRefusal(ElevatedWhy.NameInUse); }
            _blockLeft = blocked is not null;
            _emptyFolderLeft = HasEmptyFolderLeft();
            try { _exe = setup.Exe.Read(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw new ElevatedRefusal(ElevatedWhy.ProgramNotAsBuilt); }   // missing, unreadable, or in a place others can change (UnsafePathException is an IOException)
            if (!SnowflakeLayout.IsPinned(_exe, setup.PinnedSha256)) { throw new ElevatedRefusal(ElevatedWhy.ProgramNotAsBuilt); }
            CheckBesideThisPc(out List<int> taken);
            _port = SnowflakePorts.Pick([.. setup.Runtime.ListeningPorts(), .. taken], setup.Runtime.ReservedPorts(), setup.Random);
        }

        /// <summary>
        /// Looks for the country lists. Missing or invalid lists are not a failure: the proxy works the same without them,
        /// counting every country as unknown, and the app can offer to add them later.
        /// </summary>
        private async Task FindLists(CancellationToken ct)
        {
            try
            {
                GeoIpFiles? found = await setup.GeoIp!.FetchAsync(ct).ConfigureAwait(false);
                _lists = found is not null && GeoIpLists.Problem(found) is null ? found : null;
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
                _lists = null;
            }
        }

        /// <summary>
        /// Refuses beside a Tor bridge or another Snowflake proxy, and collects the ports they use.
        /// If the services cannot all be read, setup fails before changing anything, with its own reason
        /// (<see cref="ElevatedWhy.CouldNotCheckPc"/>): an unread service could be either one,
        /// and the person's yes to the Tor question does not cover another proxy.
        /// </summary>
        private void CheckBesideThisPc(out List<int> taken)
        {
            taken = [];
            if (setup.Inventory is not { } pc) { return; }
            IReadOnlyList<TorService> tors;
            IReadOnlyList<string> proxies;
            IReadOnlyList<int> proxyPorts;
            try { (tors, proxies, proxyPorts) = (pc.TorServices(), pc.SnowflakeServices(), pc.SnowflakePorts()); }
            catch (UnauthorizedAccessException) { throw new ElevatedRefusal(ElevatedWhy.CouldNotCheckPc); }   // WindowsPcInventory's one failure for a services key, list or value it could not read
            // The app asks first. torWarningAccepted covers the bridge warning (any Tor); torNotCheckedAccepted covers Tor whose settings could not be checked,
            // and never covers a bridge we can see. Without the matching yes, the refusal says what was found so the app can ask again.
            // The need is decided from the torrc facts (TorOnPc.YesNeeded), not from the warning's text.
            // A set-up by the setup program shares nothing until Start sharing is pressed, and the app asks then: Tor does not refuse it.
            TorYes needed = install is null ? TorOnPc.YesNeeded(tors) : TorYes.None;
            if (needed == TorYes.Bridge && !bridgeAccepted) { throw new ElevatedRefusal(ElevatedWhy.TorBridgeFound); }
            if (needed == TorYes.NotChecked && !notCheckedAccepted) { throw new ElevatedRefusal(ElevatedWhy.TorFoundNotChecked); }
            if (proxies.Any(s => !string.Equals(s, setup.Service, StringComparison.OrdinalIgnoreCase))) { throw new ElevatedRefusal(ElevatedWhy.OtherProxy); }
            foreach (TorService tor in tors) { taken.AddRange(TorOnPc.Ports(tor.Text)); }
            taken.AddRange(proxyPorts);
        }

        /// <summary>
        /// True when the admin-only folder already there is this program's: its marker proves it (<see cref="SnowflakeLayout.MarkerProvesPuddleJumper"/>),
        /// or it has no marker and is empty (a removal takes the marker last, so one cut short leaves the marker or an empty folder).
        /// The same rule decides what a removal the person asked for deletes. A marker that is not ours to trust counts as none, so a folder holding it is not empty; one that another program holds, or that Windows refuses to open, stops the run to be tried again.
        /// </summary>
        private bool LeftByUs()
        {
            string? marker = setup.Files.CheckedMarker(setup.Root);
            return SnowflakeLayout.MarkerProvesPuddleJumper(marker, setup.Service) || (marker is null && setup.Files.IsEmpty(setup.Root));
        }

        /// <summary>
        /// Takes away the folder of ours that Check found, so the new one is made clean. It is looked at again first, as Check saw it:
        /// anything that changed since is not deleted. There is no undo: what it held was left behind, and a set-up that fails after
        /// this leaves no folder, so the next try goes ahead.
        /// </summary>
        private async Task ClearLeft(CancellationToken ct)
        {
            if (_clearSource && setup.Events.KindOf(setup.Service) == EventSourceKind.Own)
            {
                _takenAway |= setup.Events.RemoveOwn(setup.Service);
            }
            if (!_clearLeft || !setup.Files.Exists(setup.Root)) { return; }
            if (setup.Files.LeftEmptyByAnother(setup.Root) || setup.Files.FolderProblem(setup.Root) is not null || !LeftByUs())
            {
                throw new InvalidOperationException("The folder changed after it was checked.");
            }
            install?.Again?.Save();   // a failure here leaves the folder as it was
            _takenAway = true;   // before the call: it may fail half-way
            await setup.Files.RemoveAsync(setup.Root, ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Whether something left from before is gone, in this step or a later one: a folder, a record, a speed limit or a firewall rule of
        /// ours, or an empty folder that another account had made. None of it comes back when the set-up is undone.
        /// </summary>
        private bool HasTakenAway() => _takenAway || (_emptyFolderLeft && !HasEmptyFolderLeft());

        private bool HasEmptyFolderLeft() => setup.Files.LeftEmptyByAnother(setup.Root) || setup.Files.ParentAloneIsUnsafe(setup.Root);

        private async Task MakeService(CancellationToken ct)
        {
            await _service.RunAsync(SnowflakeServiceCommands.Create(setup.Service, DisplayName, SnowflakeLayout.ImagePath(setup.Root)), "creating the service", ct).ConfigureAwait(false);
            _serviceMade = true;
            setup.Records?.Write(setup.Service);   // next, so a set-up cut short from here on leaves a service the removal from Windows' list knows as ours
            await _service.MakeOursAsync(setup.Service, ct).ConfigureAwait(false);
            _serviceSid = ServiceIdentity.Sid(setup.Service);   // worked out as Windows does, not read from sc showsid, whose label Windows translates
            _ = setup.Numbers?.Make(setup.Service);   // without it only the numbers for the other accounts are missing, so the set-up goes on; it goes with the service
        }

        private Task UndoService(CancellationToken ct) => _serviceMade ? _service.DeleteAsync(setup.Service, ct) : Task.CompletedTask;

        private Task MakeSource(CancellationToken ct)
        {
            _sourceMade = true;   // before the call: a source left half-made by a failure is this tool's (it carries the mark first) and the undo must remove it
            setup.Events.Create(setup.Service);
            return Task.CompletedTask;
        }

        private Task UndoSource(CancellationToken ct)
        {
            if (_sourceMade) { _ = setup.Events.RemoveOwn(setup.Service); }
            return Task.CompletedTask;
        }

        private Task MakeFolder(CancellationToken ct)
        {
            string conf = SnowflakeConf.Write(settings with { MetricsPort = _port, GeoIP = _lists is not null, GeoIPv6 = _lists is not null });
            Dictionary<string, byte[]> contents = new(StringComparer.Ordinal)
            {
                [SnowflakeLayout.ExeName] = _exe,
                [SnowflakeLayout.ConfName] = Encoding.ASCII.GetBytes(conf),   // ASCII, no byte-order mark: the proxy refuses one
                [SnowflakeLayout.MarkerName] = Encoding.ASCII.GetBytes(SnowflakeLayout.Marker(setup.Service, (setup.Now ?? (() => DateTime.UtcNow))(), setup.PinnedSha256)),
            };
            if (_lists is not null)
            {
                contents[GeoIpLists.V4Name] = _lists.V4;
                contents[GeoIpLists.V6Name] = _lists.V6;
            }
            setup.Files.Create(setup.Root, _serviceSid, userSid, contents);
            _folderMade = true;
            if (settings.RateMbit == 0 && install?.LeavesLimit != true) { ClearLeftLimit(); }
            return Task.CompletedTask;
        }

        private async Task UndoFolder(CancellationToken ct)
        {
            // The folder is then all that has the settings and the stop. With no service nothing can start it, and the next run keeps what is in it.
            if (_notSaved) { throw new IOException("What was kept could not be written again."); }
            if (_folderMade) { await setup.Files.RemoveAsync(setup.Root, ct).ConfigureAwait(false); }
            if (!_parentExisted) { _ = setup.Files.RemoveEmptyParent(setup.Root); }   // the folder above, if this setup made it and nothing else is in it
        }

        /// <summary>
        /// The program is up: it must report the speed limit it was given, and then an earlier version's in Windows goes. When it does not report it,
        /// the one in Windows stays and still holds sharing back. The set-up fails where that one is not known to be there, or is higher than what was asked for.
        /// </summary>
        private async Task HandOverLimit(CancellationToken ct)
        {
            if (settings.RateMbit == 0) { return; }
            bool holds = await setup.Runtime.ReportsRateAsync(setup.Service, _port, settings.RateMbit, OldSpeedLimit.ReportLimit, ct).ConfigureAwait(false);
            bool told = setup._oldLimit.TryFind(out SpeedLimit? old);
            if (!holds)
            {
                if (!told || setup._oldLimit.Counts(old) is not (> 0 and var held) || held > settings.RateMbit) { throw new InvalidOperationException("Sharing did not take the speed limit."); }
                return;
            }
            if (old is null || install?.LeavesLimit == true) { return; }
            _oldTaken = old;   // before the call: the undo makes it again even if this half fails
            try { setup._oldLimit.Remove(); }
            catch (Exception e) when (WindowsSpeedLimits.IsLookupFailure(e)) { /* it stays, at the same number or a higher one, until the next run */ }
        }

        /// <summary>
        /// No limit was asked for, so remove one left by an interrupted removal, or the new proxy would keep the old rate.
        /// If Windows cannot answer about limits, setup goes on. A limit that is found but cannot be removed stops it,
        /// or sharing would be slowed with no word of it.
        /// </summary>
        private void ClearLeftLimit()
        {
            if (!setup._oldLimit.TryFind(out SpeedLimit? left) || left is null) { return; }
            setup._oldLimit.Remove();
            _takenAway = true;
        }

        private Task MakeBlock(CancellationToken ct)
        {
            string name = SnowflakeProxy.HomeNetworkBlockName(setup.Service);
            _blockMade = true;   // before the calls: a rule half-made by a failure is still taken away
            setup.Blocks!.Remove(name);   // only one left by a removal cut short, for this program (Check refuses any other)
            _takenAway |= _blockLeft;
            setup.Blocks.Create(name, Path.Combine(setup.Root, SnowflakeLayout.ExeName));
            return Task.CompletedTask;
        }

        private Task UndoBlock(CancellationToken ct)
        {
            if (_blockMade) { setup.Blocks!.Remove(SnowflakeProxy.HomeNetworkBlockName(setup.Service)); }
            return Task.CompletedTask;
        }

        private async Task GrantUser(CancellationToken ct)
        {
            ScResult shown = await setup.Sc.RunAsync(SnowflakeServiceCommands.SdShow(setup.Service), ct).ConfigureAwait(false);
            if (!shown.Ok) { throw new InvalidOperationException("The service's permissions could not be read."); }
            string before = shown.Output.Trim(), updated = before;
            List<string> added = [];
            if (userSid is not null)
            {
                updated = ServiceSddl.WithUser(updated, userSid, grant: true, ServiceSddl.StartStopPauseRights);
                added.Add($"(A;;{ServiceSddl.StartStopPauseRights};;;{ServiceSddl.Trustee(userSid)})");
            }
            if (install is { Everyone: true })
            {
                updated = ServiceSddl.WithEveryone(updated, grant: true);
                added.Add(ServiceSddl.EveryoneRule);
            }
            if (added.Count == 0) { return; }   // nobody to name: the service keeps the rules Windows gave it
            _rulesBefore = before;
            await _service.RunAsync(SnowflakeServiceCommands.SdSet(setup.Service, updated), "setting the service's permissions", ct).ConfigureAwait(false);
            ScResult after = await setup.Sc.RunAsync(SnowflakeServiceCommands.SdShow(setup.Service), ct).ConfigureAwait(false);
            if (!after.Ok || added.Exists(rule => !after.Output.Contains(rule, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException("The permission to pause sharing was not recorded.");
            }
        }

        /// <summary>The rules Windows gave the service, so nobody but an administrator can start it while the rest is undone.</summary>
        private async Task UndoGrant(CancellationToken ct)
        {
            if (_rulesBefore is not { } before) { return; }
            await _service.RunAsync(SnowflakeServiceCommands.SdSet(setup.Service, before), "putting the service's permissions back", ct).ConfigureAwait(false);
        }

        /// <summary>
        /// Puts the person's stop in the new data folder, and the totals that were kept. The stop has no time: nobody has stopped sharing, it has not been started. It is there before
        /// <see cref="Start"/> tells Windows to start the service by itself, so no start, by Windows or by anyone, shares before Start sharing is pressed.
        /// </summary>
        private Task LeaveStopped(CancellationToken ct)
        {
            install!.Stop.Make(setup.Root, install.StopContent);
            install.PutTotals?.Invoke();
            return Task.CompletedTask;
        }

        private async Task Start(CancellationToken ct)
        {
            // Set to start with Windows only now that the folder is there with its program, and before the proxy is started: until here the service is started by hand
            // only, so a set-up cut short (power, a restart) never leaves Windows to start, on its own, a program that is not there yet (any account could make the folders
            // above it and put one there), and one cut short from here on leaves sharing starting with Windows.
            if (install is not null && install.Stop.Read(setup.Root) is null) { throw new InvalidOperationException("The stop is not in place."); }   // never set to start by itself without it
            await _service.RunAsync(SnowflakeServiceCommands.DelayedStart(setup.Service), "starting it with Windows", ct).ConfigureAwait(false);
            if (install is { StartNow: false }) { return; }
            _ = await setup.Sc.RunAsync(SnowflakeServiceCommands.Start(setup.Service), ct).ConfigureAwait(false);   // a refusal shows as the proxy not answering
            string why = await setup.Runtime.WaitUpAsync(setup.Service, _port, StartLimit, ct).ConfigureAwait(false);
            if (why.Length != 0) { throw new InvalidOperationException($"Sharing did not start: {why}."); }
            // The program is up and its page answers. It must also show as stopped: one that shares here would share with nobody having pressed Start.
            if (install is not null && !await _service.ShowsPausedAsync(setup.Service, ct).ConfigureAwait(false)) { throw new InvalidOperationException("Sharing did not stay stopped."); }
            await HandOverLimit(ct).ConfigureAwait(false);
        }

        /// <summary>
        /// What was kept is taken away while only an administrator can start sharing: left there after someone had started it, the next run would put
        /// old settings and totals over newer ones.
        /// </summary>
        private async Task StartAndForget(CancellationToken ct)
        {
            await Start(ct).ConfigureAwait(false);
            if (install?.Again is not { } again) { return; }
            _forgotten = true;   // before the call: the undo then writes it again even if this half fails
            again.Forget();
        }

        private async Task SaveAndUndoStart(CancellationToken ct)
        {
            if (_forgotten)
            {
                _notSaved = true;
                try { install!.Again!.Save(); _notSaved = false; }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // the rest is still undone, but the folder stays
            }
            await UndoStart(ct).ConfigureAwait(false);
        }

        private async Task UndoStart(CancellationToken ct)
        {
            // Back to started by hand before the folder is taken away, so an undo cut short leaves no service that Windows starts with no folder.
            try
            {
                // Windows is asked how it is set now, not what was tried: a change it made and then reported as failed is undone too, and one it refused is left alone.
                if (_service.Config(setup.Service, ct)?.StartType is not "demand") { await _service.RunAsync(SnowflakeServiceCommands.StartType(setup.Service, "demand"), "setting it back to start by hand", ct).ConfigureAwait(false); }
            }
            finally
            {
                try { await _service.StopAsync(setup.Service, ct).ConfigureAwait(false); }
                finally { if (_oldTaken is { } old) { setup._oldLimit.PutBack(old); } }
            }
        }
    }

    /// <summary>A free port for the status page, for settings whose own was lost.</summary>
    internal int FreePort() => SnowflakePorts.Pick(runtime.ListeningPorts(), runtime.ReservedPorts(), random);

    private IServiceManager Sc => sc;

    private IEventSources Events => events;

    private IProxyFiles Files => files;

    private IProxyRuntime Runtime => runtime;

    private IPcInventory? Inventory => inventory;

    private IGeoIpSource? GeoIp => geoIp;

    private IHomeNetworkBlocks? Blocks => blocks;

    /// <summary>
    /// The program the home network block is for, or null for none. Windows Firewall has to answer before anything is changed, so <see cref="SnowflakeInstall"/>
    /// asks too, in the first check of each run that changes something before the set-up's or the update's own checks.
    /// </summary>
    internal string? LookForBlock() => blocks is null ? null : FirewallService.FindBlock(blocks, service, sc);

    private IServiceRecords? Records => records;

    private ISharedNumbersKey? Numbers => numbers;

    private ISnowflakeExeSource Exe => exe;

    private string PinnedSha256 => pinnedSha256;

    private string Root => root;

    private bool IsOurExe(string path) => string.Equals(path, Path.Combine(root, SnowflakeLayout.ExeName), StringComparison.OrdinalIgnoreCase);

    private string Service => service;

    private Func<DateTime>? Now => now;

    private Func<TimeSpan, CancellationToken, Task>? Delay => delay;

    private Func<int, int>? Random => random;
}
