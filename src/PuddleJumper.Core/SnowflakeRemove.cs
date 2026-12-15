// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Takes away a Snowflake proxy Chappa'ai set up (the -Remove of tools\Snowflake-Setup.ps1): its service, its event log source and its
/// folder, each only if it is this proxy's. Everything is checked before anything is removed; when the folder is gone already (a
/// removal cut short) what is left is still taken away, each part by the same rule.
/// </summary>
/// <param name="sc">The service manager: sc.exe for changes, Windows' own answers for reads.</param>
/// <param name="events">The event log sources.</param>
/// <param name="files">The proxy's folder.</param>
/// <param name="root">The proxy's folder.</param>
/// <param name="service">The service's name.</param>
/// <param name="delay">Waits (replaceable in tests).</param>
/// <param name="limits">The PC's speed limits, or null to leave them.</param>
/// <param name="onlyPuddleJumpers">
/// True for a removal nobody was asked about (the installer's, issue sgc-labs/Chappaai#229): a proxy is removed only when its marker proves Puddle Jumper set it up
/// (<see cref="SnowflakeLayout.MarkerProvesPuddleJumper"/>), and otherwise all of it is left as it is. This is one check more, never one fewer.
/// </param>
/// <param name="blocks">The PC's home network blocks, or null to leave them (issue #107).</param>
public sealed class SnowflakeRemove(IServiceManager sc, IEventSources events, IProxyFiles files, string root, string service = SnowflakeProxy.ServiceName, Func<TimeSpan, CancellationToken, Task>? delay = null, ISpeedLimits? limits = null, bool onlyPuddleJumpers = false,
    IHomeNetworkBlocks? blocks = null) : IElevatedOperation
{
    /// <summary>The name on the allowlist.</summary>
    public const string OperationName = SupportVocabulary.RemoveOperationName;

    /// <inheritdoc />
    public string Name => OperationName;

    /// <inheritdoc />
    public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
    {
        ElevatedArgs.Keys(args, []);
        _ = SnowflakeServiceCommands.Create(service, "x", SnowflakeLayout.ImagePath(root));   // throws for a name that is not plain
        return new Run(this).Steps();
    }

    private sealed class Run(SnowflakeRemove remove)
    {
        private readonly SnowflakeService _service = new(remove.Sc, remove.Delay);
        private bool _hasRoot, _hasService, _hasSource, _hasLimit, _hasBlock;

        public IReadOnlyList<ElevatedStep> Steps() =>
        [
            new("Checking that this is yours to remove", Check, Checks: true),
            new("Stopping sharing and removing it from Windows", RemoveService, Irreversible: true),
            new("Removing its record of what happens", RemoveSource, Irreversible: true),
            new("Removing its speed limit", RemoveLimit, Irreversible: true),
            new("Removing its files", RemoveFolder, Irreversible: true),
            .. remove.Blocks is not null ? (ElevatedStep[])[new("Removing your home network protection", RemoveBlock, Irreversible: true)] : [],   // last: lifted only once the program is gone
        ];

        private async Task Check(CancellationToken ct)
        {
            bool provenOurs = false;
            _hasRoot = remove.Files.Exists(remove.Root);
            if (_hasRoot)
            {
                if (remove.Files.FolderProblem(remove.Root) is not null) { throw new ElevatedRefusal(ElevatedWhy.FolderNotSafe); }
                // A setup or a removal cut short (power, a kill) can leave the folder with no marker. It is still this proxy's when it is where the proxy's goes,
                // nobody else can change it (checked above), it has no marker at all (a marker for another proxy is refused, and so is one that is there but cannot be read:
                // HoldsOnlyOurFiles counts the marker file as not ours), and nothing but what a setup puts in it is there.
                string? marker = remove.Files.ReadMarker(remove.Root);
                if (!SnowflakeLayout.MarkerIsFor(marker, remove.Service) && !(marker is null && remove.Files.HoldsOnlyOurFiles(remove.Root))) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
                provenOurs = SnowflakeLayout.MarkerProvesPuddleJumper(marker, remove.Service);
            }
            _hasService = await _service.StateAsync(remove.Service, ct).ConfigureAwait(false) is not null;
            if (_hasService)
            {
                string? image = _service.Config(remove.Service, ct)?.ImagePath;
                if (!string.Equals(image, SnowflakeLayout.ImagePath(remove.Root), StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            }
            // Chappa'ai sets up a proxy with the same service, folder and kind, so nothing but the marker tells the two apart. With neither a folder nor a service there is no
            // proxy of anyone's, and what is left of one (a record, a speed limit) is taken away as before.
            if (remove.OnlyPuddleJumpers && (_hasRoot || _hasService) && !provenOurs) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            if (FindLimit() is { } limit)
            {
                if (!string.Equals(limit.ExePath, Path.Combine(remove.Root, SnowflakeLayout.ExeName), StringComparison.OrdinalIgnoreCase)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
                _hasLimit = true;
            }
            _hasBlock = string.Equals(FindBlock(), Path.Combine(remove.Root, SnowflakeLayout.ExeName), StringComparison.OrdinalIgnoreCase);   // a rule of the name for another program is left as it is
            _hasSource = remove.Events.KindOf(remove.Service) == EventSourceKind.Own;   // another program's source of this name is never counted or removed
        }

        private Task RemoveService(CancellationToken ct) => _hasService ? _service.DeleteAsync(remove.Service, ct) : Task.CompletedTask;

        private Task RemoveSource(CancellationToken ct)
        {
            if (_hasSource) { _ = remove.Events.RemoveOwn(remove.Service); }
            return Task.CompletedTask;
        }

        private Task RemoveLimit(CancellationToken ct)
        {
            try
            {
                if (_hasLimit) { remove.Limits!.Remove(SnowflakeProxy.SpeedLimitName(remove.Service)); }
            }
            catch (Exception e) when (WindowsSpeedLimits.IsLookupFailure(e))
            {
                // left in Windows: it names a program that is gone once the next step is done, and a set-up takes it away or makes it again
            }
            return Task.CompletedTask;
        }

        /// <summary>
        /// The speed limit of this proxy's name, or null. Windows not answering about speed limits is read as none, so a removal is never held up by it.
        /// A limit left that way names a program that is gone; the next set-up with a limit makes it again.
        /// </summary>
        private SpeedLimit? FindLimit()
        {
            try { return remove.Limits?.Find(SnowflakeProxy.SpeedLimitName(remove.Service)); }
            catch (Exception e) when (WindowsSpeedLimits.IsLookupFailure(e)) { return null; }
        }

        /// <summary>
        /// The program the home network block is for, or null. Windows Firewall's own service not answering is read as no block: the rule stops nothing
        /// once the program is gone, and a removal is never held up by it.
        /// </summary>
        private string? FindBlock()
        {
            try { return remove.Blocks?.Find(SnowflakeProxy.HomeNetworkBlockName(remove.Service)); }
            catch (Exception e) when (WindowsHomeNetworkBlocks.IsFirewallFailure(e)) { return null; }
        }

        /// <summary>Takes the block away; Windows Firewall failing here is let go for the same reason as in <see cref="FindBlock"/>, so the files are still removed.</summary>
        private Task RemoveBlock(CancellationToken ct)
        {
            try
            {
                if (_hasBlock) { remove.Blocks!.Remove(SnowflakeProxy.HomeNetworkBlockName(remove.Service)); }
            }
            catch (Exception e) when (WindowsHomeNetworkBlocks.IsFirewallFailure(e))
            {
                // left in Windows Firewall: it names a program that is gone
            }
            return Task.CompletedTask;
        }

        private async Task RemoveFolder(CancellationToken ct)
        {
            if (_hasRoot) { await remove.Files.RemoveAsync(remove.Root, ct).ConfigureAwait(false); }
            _ = remove.Files.RemoveEmptyParent(remove.Root);   // the folder above is taken away too when nothing else is in it (a setup that was cut short may have left it empty)
        }
    }

    private IServiceManager Sc => sc;

    private IEventSources Events => events;

    private IProxyFiles Files => files;

    private string Root => root;

    private string Service => service;

    private Func<TimeSpan, CancellationToken, Task>? Delay => delay;

    private ISpeedLimits? Limits => limits;

    private bool OnlyPuddleJumpers => onlyPuddleJumpers;

    private IHomeNetworkBlocks? Blocks => blocks;
}
