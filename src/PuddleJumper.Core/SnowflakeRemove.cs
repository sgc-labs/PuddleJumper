// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Takes away the Snowflake proxy Puddle Jumper set up, while Windows Installer removes the app (<see cref="SnowflakeOperations.UninstallRemoval"/>, reached only through
/// <c>--remove-for-uninstall</c>, never the pipe): its service, its event log source, its speed limit, its home network block and its folder, each only if it is this proxy's.
/// Nobody is asked and no account is named, so whose sharing it is is not asked either; only what is proved Puddle Jumper's is removed: by the folder's marker, or, for a
/// set-up cut short before its folder was made, by the record set-up writes on the service. Sharing Chappa'ai set up is left as it is. Everything is checked before
/// anything is removed; when the folder is gone already (a removal cut short) what is left is still taken away, each part by the same rule.
/// </summary>
/// <param name="sc">The service manager: sc.exe for changes, Windows' own answers for reads.</param>
/// <param name="events">The event log sources.</param>
/// <param name="files">The proxy's folder.</param>
/// <param name="root">The proxy's folder.</param>
/// <param name="service">The service's name.</param>
/// <param name="delay">Waits (replaceable in tests).</param>
/// <param name="limits">The PC's speed limits, or null to leave them.</param>
/// <param name="blocks">The PC's home network blocks, or null to leave them.</param>
/// <param name="records">
/// The record set-up writes on the service it makes (<see cref="IServiceRecords"/>), which also counts as proof; null to accept only the marker.
/// </param>
/// <param name="saved">What a set-up that failed kept beside the folder, taken away with it; null to leave it.</param>
public sealed class SnowflakeRemove(IServiceManager sc, IEventSources events, IProxyFiles files, string root, string service = SnowflakeProxy.ServiceName, Func<TimeSpan, CancellationToken, Task>? delay = null, ISpeedLimits? limits = null,
    IHomeNetworkBlocks? blocks = null, IServiceRecords? records = null, IProxyKept? saved = null) : IElevatedOperation
{
    /// <summary>The name on the allowlist.</summary>
    public const string OperationName = SupportVocabulary.RemoveOperationName;

    /// <inheritdoc />
    public string Name => OperationName;

    /// <inheritdoc />
    /// <exception cref="ArgumentException">It was given an argument: it takes none.</exception>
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
            new("Checking your computer", Check, Checks: true),
            new("Stopping sharing and removing it from Windows", RemoveService, Irreversible: true),
            new("Removing its record of what happens", RemoveSource, Irreversible: true),
            new("Removing its speed limit", RemoveLimit, Irreversible: true),
            new("Removing its files", RemoveFolder, Irreversible: true),
            .. remove.Blocks is not null ? (ElevatedStep[])[new("Removing the sharing program's home network rule", RemoveBlock, Irreversible: true)] : [],   // last: lifted only once the program is gone
        ];

        private async Task Check(CancellationToken ct)
        {
            bool provenOurs = false;
            _hasRoot = remove.Files.Exists(remove.Root);
            if (_hasRoot)
            {
                if (remove.Files.FolderProblem(remove.Root) is not null) { throw new ElevatedRefusal(ElevatedWhy.FolderNotSafe); }
                // Chappa'ai sets up a proxy with the same service, folder and kind, so only the marker's app line tells them apart.
                // A folder is removed only when its marker proves it is Puddle Jumper's, or when it holds nothing at all: a setup cut short
                // before its marker leaves it empty, and a removal takes the marker last. A marker that is there but cannot be read
                // (too big, or others can write it) is not empty, so it is left as it is.
                string? marker = remove.Files.CheckedMarker(remove.Root);
                provenOurs = SnowflakeLayout.MarkerProvesPuddleJumper(marker, remove.Service);
                if (!provenOurs && !(marker is null && remove.Files.IsEmpty(remove.Root))) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            }
            _hasService = await _service.StateAsync(remove.Service, ct).ConfigureAwait(false) is not null;
            if (_hasService)
            {
                string? image = _service.Config(remove.Service, ct)?.ImagePath;
                if (!string.Equals(image, SnowflakeLayout.ImagePath(remove.Root), StringComparison.Ordinal) || remove.Records?.NamesAnother(remove.Service) == true) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            }
            // With no folder and no service there is no proxy to protect, so leftovers (an event log source, a speed limit) are still removed.
            bool serviceProvenOurs = _hasService && remove.Records?.ProvesPuddleJumper(remove.Service) == true;
            if ((_hasRoot || _hasService) && !provenOurs && !serviceProvenOurs) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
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
        /// The speed limit for this proxy's name, or null. If Windows does not answer, it counts as none so removal is not held up.
        /// A limit left behind that way names a program that is gone, and the next set-up with a limit makes it again.
        /// </summary>
        private SpeedLimit? FindLimit()
        {
            try { return remove.Limits?.Find(SnowflakeProxy.SpeedLimitName(remove.Service)); }
            catch (Exception e) when (WindowsSpeedLimits.IsLookupFailure(e)) { return null; }
        }

        /// <summary>
        /// The program the home network block is for, or null. If Windows Firewall does not answer, it counts as no block:
        /// the rule stops nothing once the program is gone.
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
            try { remove.Saved?.Forget(remove.Root); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // in a folder others can change, or in use: it holds nothing that shares
            _ = remove.Files.RemoveEmptyParent(remove.Root);   // the folder above is taken away too when nothing else is in it (a setup that was cut short may have left it empty)
        }
    }

    private IServiceManager Sc => sc;

    private IProxyKept? Saved => saved;

    private IEventSources Events => events;

    private IProxyFiles Files => files;

    private string Root => root;

    private string Service => service;

    private Func<TimeSpan, CancellationToken, Task>? Delay => delay;

    private ISpeedLimits? Limits => limits;

    private IHomeNetworkBlocks? Blocks => blocks;

    private IServiceRecords? Records => records;
}
