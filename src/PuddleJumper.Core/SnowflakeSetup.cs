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
    IHomeNetworkBlocks? blocks = null, IServiceRecords? records = null) : IElevatedOperation
{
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

    /// <inheritdoc />
    public string Name => OperationName;

    /// <inheritdoc />
    public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
    {
        ElevatedArgs.Keys(args, ["userSid", "capacity", "capGB", "capDay", "pauseOnBattery"], "rateMbit", "torWarningAccepted", "torNotCheckedAccepted", "pauseOnMetered");
        string userSid = ElevatedArgs.Text(args, "userSid");
        _ = ServiceSddl.Trustee(userSid);   // throws for anything but a local or domain account
        SnowflakeSettings settings = new(ElevatedArgs.Number(args, "capacity"), SnowflakePorts.Lowest, ElevatedArgs.Number(args, "capGB"), ElevatedArgs.Number(args, "capDay"), ElevatedArgs.Bool(args, "pauseOnBattery"), Enabled: true,
            PauseOnMetered: args.ContainsKey("pauseOnMetered") ? ElevatedArgs.Bool(args, "pauseOnMetered") : PauseOnMeteredUnlessSaid);
        _ = SnowflakeConf.Write(settings);   // throws for a value out of range
        _ = SnowflakeServiceCommands.Create(service, DisplayName, SnowflakeLayout.ImagePath(root));   // and for a name that is not plain
        int rate = args.ContainsKey("rateMbit") ? ElevatedArgs.Number(args, "rateMbit") : 0;
        if (rate is < 0 or > SnowflakeProxy.MaxMbit) { throw new ArgumentException("The speed limit is out of range."); }
        if (rate > 0 && limits is null) { throw new InvalidOperationException("Speed limits are not available here."); }
        bool bridgeAccepted = args.ContainsKey("torWarningAccepted") && ElevatedArgs.Bool(args, "torWarningAccepted");
        bool notCheckedAccepted = args.ContainsKey("torNotCheckedAccepted") && ElevatedArgs.Bool(args, "torNotCheckedAccepted");
        return new Run(this, userSid, settings, rate, bridgeAccepted, bridgeAccepted || notCheckedAccepted).Steps();
    }

    private sealed class Run(SnowflakeSetup setup, string userSid, SnowflakeSettings settings, int rateMbit, bool bridgeAccepted, bool notCheckedAccepted)
    {
        private readonly SnowflakeService _service = new(setup.Sc, setup.Delay);
        private byte[] _exe = [];
        private GeoIpFiles? _lists;
        private int _port;
        private string _serviceSid = string.Empty;
        private bool _serviceMade, _sourceMade, _folderMade, _limitMade, _blockMade, _parentExisted = true, _clearLeft;

        public IReadOnlyList<ElevatedStep> Steps() =>
        [
            new("Checking your computer", Check, Checks: true),
            .. setup.GeoIp is not null ? (ElevatedStep[])[new("Looking for the list of countries", FindLists, Checks: true)] : [],
            new(ClearStep, ClearLeft),   // first change: a failure here has nothing before it to undo
            new("Adding sharing to Windows", MakeService, UndoService),
            new("Adding its record of what happens", MakeSource, UndoSource),
            new("Putting its files in their own folder", MakeFolder, UndoFolder),
            .. rateMbit > 0 ? (ElevatedStep[])[new("Limiting how fast it can send", MakeLimit, UndoLimit)] : [],
            .. setup.Blocks is not null ? (ElevatedStep[])[new(BlockStep, MakeBlock, UndoBlock)] : [],
            new("Letting you start and pause it", GrantUser),
            new("Starting sharing", Start, UndoStart),
        ];

        // The folder above is named as the one to delete only when it is there and is the one other accounts can change.
        private ElevatedWhy Unsafe() => setup.Files.ParentAloneIsUnsafe(setup.Root) ? ElevatedWhy.SharedFolderBlocks : ElevatedWhy.FolderNotSafe;

        private async Task Check(CancellationToken ct)
        {
            if (await _service.StateAsync(setup.Service, ct).ConfigureAwait(false) is not null) { throw new ElevatedRefusal(ElevatedWhy.ProxyExists); }
            if (setup.Files.Exists(setup.Root) && !setup.Files.LeftEmptyByAnother(setup.Root))
            {
                // One that other accounts can change is never cleared: the person is told which folder to fix.
                if (setup.Files.FolderProblem(setup.Root) is not null) { throw new ElevatedRefusal(Unsafe()); }
                // Ours, left by a set-up or removal cut short, is cleared by the first change below; anything else is not ours to delete.
                if (!LeftByUs()) { throw new ElevatedRefusal(ElevatedWhy.FolderInTheWay); }
                _clearLeft = true;
            }
            if (setup.Events.KindOf(setup.Service) != EventSourceKind.None) { throw new ElevatedRefusal(ElevatedWhy.NameInUse); }
            if (setup.Files.ParentProblem(setup.Root) is not null) { throw new ElevatedRefusal(Unsafe()); }
            _parentExisted = setup.Files.ParentExists(setup.Root);   // a folder above the proxy's that this setup makes is taken away again if the setup fails
            // A speed limit left for this program by an interrupted removal is made again, like the home network block below.
            // A limit of that name for another program is not ours to replace, so setup refuses (SpeedLimitInTheWay).
            // The block works the same way: ours is made again, another program's is refused.
            if (rateMbit > 0 && setup.Limits!.Find(SnowflakeProxy.SpeedLimitName(setup.Service)) is { } limit && !setup.IsOurExe(limit.ExePath)) { throw new ElevatedRefusal(ElevatedWhy.SpeedLimitInTheWay); }
            // A home network block for this program may be left over from an interrupted removal; it is made again.
            // A block with that name for another program is not ours to replace.
            if (setup.Blocks?.Find(SnowflakeProxy.HomeNetworkBlockName(setup.Service)) is { } blocked && !setup.IsOurExe(blocked)) { throw new ElevatedRefusal(ElevatedWhy.NameInUse); }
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
            TorYes needed = TorOnPc.YesNeeded(tors);
            if (needed == TorYes.Bridge && !bridgeAccepted) { throw new ElevatedRefusal(ElevatedWhy.TorBridgeFound); }
            if (needed == TorYes.NotChecked && !notCheckedAccepted) { throw new ElevatedRefusal(ElevatedWhy.TorFoundNotChecked); }
            if (proxies.Any(s => !string.Equals(s, setup.Service, StringComparison.OrdinalIgnoreCase))) { throw new ElevatedRefusal(ElevatedWhy.OtherProxy); }
            foreach (TorService tor in tors) { taken.AddRange(TorOnPc.Ports(tor.Text)); }
            taken.AddRange(proxyPorts);
        }

        /// <summary>
        /// True when the admin-only folder already there is this program's: its marker proves it (<see cref="SnowflakeLayout.MarkerProvesPuddleJumper"/>),
        /// or it has no marker and is empty (a removal takes the marker last, so one cut short leaves the marker or an empty folder).
        /// The same rule decides what a removal the person asked for deletes. A marker that cannot be read counts as none, so a folder holding it is not empty.
        /// </summary>
        private bool LeftByUs()
        {
            string? marker = setup.Files.ReadMarker(setup.Root);
            return SnowflakeLayout.MarkerProvesPuddleJumper(marker, setup.Service) || (marker is null && setup.Files.IsEmpty(setup.Root));
        }

        /// <summary>
        /// Takes away the folder of ours that Check found, so the new one is made clean. It is looked at again first, as Check saw it:
        /// anything that changed since is not deleted. There is no undo: what it held was left behind, and a set-up that fails after
        /// this leaves no folder, so the next try goes ahead.
        /// </summary>
        private async Task ClearLeft(CancellationToken ct)
        {
            if (!_clearLeft || !setup.Files.Exists(setup.Root)) { return; }
            if (setup.Files.LeftEmptyByAnother(setup.Root) || setup.Files.FolderProblem(setup.Root) is not null || !LeftByUs())
            {
                throw new InvalidOperationException("The folder changed after it was checked.");
            }
            await setup.Files.RemoveAsync(setup.Root, ct).ConfigureAwait(false);
        }

        private async Task MakeService(CancellationToken ct)
        {
            await _service.RunAsync(SnowflakeServiceCommands.Create(setup.Service, DisplayName, SnowflakeLayout.ImagePath(setup.Root)), "creating the service", ct).ConfigureAwait(false);
            _serviceMade = true;
            setup.Records?.Write(setup.Service);   // next, so a set-up cut short from here on leaves a service the removal from Windows' list knows as ours
            await _service.RunAsync(SnowflakeServiceCommands.Describe(setup.Service), "describing the service", ct).ConfigureAwait(false);
            await _service.RunAsync(SnowflakeServiceCommands.SidType(setup.Service), "giving the service its own identity", ct).ConfigureAwait(false);
            await _service.RunAsync(SnowflakeServiceCommands.Privs(setup.Service), "limiting the service's privileges", ct).ConfigureAwait(false);
            await _service.RunAsync(SnowflakeServiceCommands.FailureActions(setup.Service), "setting a restart for when sharing stops", ct).ConfigureAwait(false);
            await _service.RunAsync(SnowflakeServiceCommands.FailureFlag(setup.Service), "restarting it after sharing ends by itself", ct).ConfigureAwait(false);
            _serviceSid = ServiceIdentity.Sid(setup.Service);   // worked out as Windows does, not read from sc showsid, whose label Windows translates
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
            if (rateMbit == 0) { ClearLeftLimit(); }
            return Task.CompletedTask;
        }

        private async Task UndoFolder(CancellationToken ct)
        {
            if (_folderMade) { await setup.Files.RemoveAsync(setup.Root, ct).ConfigureAwait(false); }
            if (!_parentExisted) { _ = setup.Files.RemoveEmptyParent(setup.Root); }   // the folder above, if this setup made it and nothing else is in it
        }

        private Task MakeLimit(CancellationToken ct)
        {
            string name = SnowflakeProxy.SpeedLimitName(setup.Service);
            if (setup.Limits!.Find(name) is { } left)
            {
                if (!setup.IsOurExe(left.ExePath)) { throw new InvalidOperationException("Another program's speed limit has the name."); }   // made since Check looked: the undo must not take it
                setup.Limits.Remove(name);
            }
            _limitMade = true;   // before the call, so a limit half-made by a failure is still taken away
            setup.Limits.Create(name, Path.Combine(setup.Root, SnowflakeLayout.ExeName), rateMbit * 1_000_000L);
            return Task.CompletedTask;
        }

        /// <summary>
        /// No limit was asked for, so remove one left by an interrupted removal, or the new proxy would keep the old rate.
        /// If Windows cannot answer about limits, setup goes on. A limit that is found but cannot be removed stops it,
        /// or sharing would be slowed with no word of it.
        /// </summary>
        private void ClearLeftLimit()
        {
            string name = SnowflakeProxy.SpeedLimitName(setup.Service);
            SpeedLimit? left;
            try { left = setup.Limits?.Find(name); }
            catch (Exception e) when (WindowsSpeedLimits.IsLookupFailure(e)) { return; }
            if (left is not null && setup.IsOurExe(left.ExePath)) { setup.Limits!.Remove(name); }
        }

        private Task UndoLimit(CancellationToken ct)
        {
            if (_limitMade) { setup.Limits!.Remove(SnowflakeProxy.SpeedLimitName(setup.Service)); }
            return Task.CompletedTask;
        }

        private Task MakeBlock(CancellationToken ct)
        {
            string name = SnowflakeProxy.HomeNetworkBlockName(setup.Service);
            _blockMade = true;   // before the calls: a rule half-made by a failure is still taken away
            setup.Blocks!.Remove(name);   // only one left by a removal cut short, for this program (Check refuses any other)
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
            string updated = ServiceSddl.WithUser(shown.Output.Trim(), userSid, grant: true, ServiceSddl.StartStopPauseRights);
            await _service.RunAsync(SnowflakeServiceCommands.SdSet(setup.Service, updated), "setting the service's permissions", ct).ConfigureAwait(false);
            ScResult after = await setup.Sc.RunAsync(SnowflakeServiceCommands.SdShow(setup.Service), ct).ConfigureAwait(false);
            if (!after.Ok || !after.Output.Contains($"(A;;{ServiceSddl.StartStopPauseRights};;;{ServiceSddl.Trustee(userSid)})", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("The permission to pause sharing was not recorded.");
            }
        }

        private async Task Start(CancellationToken ct)
        {
            // Set to start with Windows only now that the folder is there with its program, and before the proxy is started: until here the service is started by hand
            // only, so a set-up cut short (power, a restart) never leaves Windows to start, on its own, a program that is not there yet (any account could make the folders
            // above it and put one there), and one cut short from here on leaves sharing starting with Windows.
            await _service.RunAsync(SnowflakeServiceCommands.DelayedStart(setup.Service), "starting it with Windows", ct).ConfigureAwait(false);
            _ = await setup.Sc.RunAsync(SnowflakeServiceCommands.Start(setup.Service), ct).ConfigureAwait(false);   // a refusal shows as the proxy not answering
            string why = await setup.Runtime.WaitUpAsync(setup.Service, _port, StartLimit, ct).ConfigureAwait(false);
            if (why.Length != 0) { throw new InvalidOperationException($"Sharing did not start: {why}."); }
        }

        private async Task UndoStart(CancellationToken ct)
        {
            // Back to started by hand before the folder is taken away, so an undo cut short leaves no service that Windows starts with no folder.
            try
            {
                // Windows is asked how it is set now, not what was tried: a change it made and then reported as failed is undone too, and one it refused is left alone.
                if (_service.Config(setup.Service, ct)?.StartType is not "demand") { await _service.RunAsync(SnowflakeServiceCommands.StartType(setup.Service, "demand"), "setting it back to start by hand", ct).ConfigureAwait(false); }
            }
            finally { await _service.StopAsync(setup.Service, ct).ConfigureAwait(false); }
        }
    }

    private IServiceManager Sc => sc;

    private IEventSources Events => events;

    private IProxyFiles Files => files;

    private IProxyRuntime Runtime => runtime;

    private IPcInventory? Inventory => inventory;

    private ISpeedLimits? Limits => limits;

    private IGeoIpSource? GeoIp => geoIp;

    private IHomeNetworkBlocks? Blocks => blocks;

    private IServiceRecords? Records => records;

    private ISnowflakeExeSource Exe => exe;

    private string PinnedSha256 => pinnedSha256;

    private string Root => root;

    private bool IsOurExe(string path) => string.Equals(path, Path.Combine(root, SnowflakeLayout.ExeName), StringComparison.OrdinalIgnoreCase);

    private string Service => service;

    private Func<DateTime>? Now => now;

    private Func<TimeSpan, CancellationToken, Task>? Delay => delay;

    private Func<int, int>? Random => random;
}
