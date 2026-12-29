// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Takes away the proxy Puddle Jumper set up, while Windows Installer removes the app (<see cref="SnowflakeOperations.UninstallRemoval"/>,
/// reached only through <c>--remove-for-uninstall</c>, never the pipe). Nobody is asked and no account is named, so only what is proved
/// Puddle Jumper's is removed: by the folder's marker, or, for a set-up cut short before its folder was made, by the record on the service.
/// Sharing Chappa'ai set up is left as it is. When the folder is gone already (a removal cut short) what is left is still taken away. When
/// the service cannot go, nothing else is touched: with its folder gone, any account could give it another program. After it, one thing
/// that stays keeps nothing else.
/// </summary>
/// <param name="delay">Waits between tries.</param>
/// <param name="limits">Null to leave them.</param>
/// <param name="blocks">Null to leave them.</param>
/// <param name="records">The record set-up writes on the service it makes, which also counts as proof; null to accept only the
/// marker.</param>
/// <param name="saved">What a set-up that failed kept beside the folder; null to leave it.</param>
public sealed class SnowflakeRemove(IServiceManager sc, IEventSources events, IProxyFiles files, string root, string service = SnowflakeProxy.ServiceName, Func<TimeSpan, CancellationToken, Task>? delay = null, ISpeedLimits? limits = null,
    IHomeNetworkBlocks? blocks = null, IServiceRecords? records = null, IProxyKept? saved = null) : IRemovalOperation
{
    private volatile bool _appCanGo;

    public const string OperationName = SupportVocabulary.RemoveOperationName;

    public string Name => OperationName;

    public bool AppCanGo => _appCanGo;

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
        private const int MarkerTries = 5;
        private bool _hasRoot, _hasService;

        public IReadOnlyList<ElevatedStep> Steps() =>
        [
            new("Checking your computer", Check, Checks: true),
            // the one step that ends the run when it fails
            new("Stopping sharing and removing it from Windows", RemoveService, Irreversible: true),
            new("Removing its files", RemoveFolder, Irreversible: true, GoesOn: true),
            .. remove.Blocks is not null ? (ElevatedStep[])[new("Removing the sharing program's home network rule", RemoveBlock, Irreversible: true, GoesOn: true)] : [],
            new("Removing its record of what happens", RemoveSource, Irreversible: true, GoesOn: true),
            new("Removing its speed limit", RemoveLimit, Irreversible: true, GoesOn: true),   // last: Windows may never answer about it
        ];

        private async Task Check(CancellationToken ct)
        {
            try { await LookAsync(ct).ConfigureAwait(false); }
            catch (ElevatedRefusal)
            {
                remove._appCanGo = !RecordSaysOurs;
                throw;
            }
            remove._appCanGo = !_hasService || !RecordSaysOurs;
        }

        // Windows Installer goes by this record too (installer\Package.wxs, StopServices).
        private bool RecordSaysOurs => remove.Records?.ProvesPuddleJumper(remove.Service) == true;

        /// <summary>Asked for again while another program, such as an antivirus, holds it.</summary>
        private async Task<string?> MarkerAsync(CancellationToken ct)
        {
            for (int attempt = 1; ; attempt++)
            {
                try { return remove.Files.CheckedMarker(remove.Root); }
                catch (ElevatedRefusal e) when (e.Why == ElevatedWhy.FileInUse && attempt < MarkerTries) { await (remove.Delay ?? Task.Delay)(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false); }
            }
        }

        private async Task LookAsync(CancellationToken ct)
        {
            bool provenOurs = false;
            _hasRoot = remove.Files.Exists(remove.Root) && !remove.Files.LeftEmptyByAnother(remove.Root);
            if (_hasRoot)
            {
                if (remove.Files.FolderProblem(remove.Root) is not null) { throw new ElevatedRefusal(ElevatedWhy.FolderNotSafe); }
                // Chappa'ai sets up a proxy with the same service, folder and kind: only the marker's app line tells them apart. An empty
                // folder goes
                // too: a setup cut short before its marker leaves one, and a removal takes the marker last. A marker that cannot be read
                // (too big, or
                // others can write it) is not an empty folder, so it is left as it is.
                string? marker = await MarkerAsync(ct).ConfigureAwait(false);
                provenOurs = SnowflakeLayout.MarkerProvesPuddleJumper(marker, remove.Service);
                if (!provenOurs && !(marker is null && remove.Files.IsEmpty(remove.Root))) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            }
            _hasService = await _service.StateAsync(remove.Service, ct).ConfigureAwait(false) is not null;
            if (_hasService)
            {
                string? image = _service.Config(remove.Service, ct)?.ImagePath;
                if (!string.Equals(image, SnowflakeLayout.ImagePath(remove.Root), StringComparison.Ordinal) || remove.Records?.NamesAnother(remove.Service) == true) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            }
            // With no folder and no service there is no proxy to protect, so what is left beside them is still removed.
            bool serviceProvenOurs = _hasService && RecordSaysOurs;
            if ((_hasRoot || _hasService) && !provenOurs && !serviceProvenOurs) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
        }

        private async Task RemoveService(CancellationToken ct)
        {
            if (_hasService)
            {
                await _service.DeleteForGoodAsync(remove.Service, remove.Root, StillOurs, backIfItStays: !remove._appCanGo, ct)
                    .ConfigureAwait(false);
            }
            remove._appCanGo = true;
        }

        private bool StillOurs() =>
            remove.Records?.NamesAnother(remove.Service) != true
            && (RecordSaysOurs
                || (_hasRoot && SnowflakeLayout.MarkerProvesPuddleJumper(remove.Files.CheckedMarker(remove.Root), remove.Service)));

        private Task RemoveSource(CancellationToken ct)
        {
            if (remove.Events.KindOf(remove.Service) == EventSourceKind.Own) { _ = remove.Events.RemoveOwn(remove.Service); }
            return Task.CompletedTask;
        }

        /// <summary>One for another program is left as it is.</summary>
        private Task RemoveLimit(CancellationToken ct)
        {
            string name = SnowflakeProxy.SpeedLimitName(remove.Service);
            if (IsOurs(remove.Limits?.Find(name)?.ExePath)) { remove.Limits!.Remove(name); }
            return Task.CompletedTask;
        }

        /// <summary>One rule for IPv4 and IPv6; one for another program is left as it is.</summary>
        private Task RemoveBlock(CancellationToken ct)
        {
            string name = SnowflakeProxy.HomeNetworkBlockName(remove.Service);
            if (IsOurs(remove.Blocks!.Find(name))) { remove.Blocks.Remove(name); }
            return Task.CompletedTask;
        }

        private bool IsOurs(string? program) => string.Equals(program, Path.Join(remove.Root, SnowflakeLayout.ExeName), StringComparison.OrdinalIgnoreCase);

        private async Task RemoveFolder(CancellationToken ct)
        {
            Exception? left = null;
            try { if (_hasRoot) { await remove.Files.RemoveAsync(remove.Root, ct).ConfigureAwait(false); } }
            catch (Exception e) { left = e; }
            try { remove.Saved?.Forget(remove.Root); }
            catch (UnsafePathException) { }   // the folder it would be in is another account's
            catch (Exception e) { left ??= e; }
            // also when a setup that was cut short left it empty
            _ = remove.Files.RemoveEmptyParent(remove.Root);
            if (left is not null) { ExceptionDispatchInfo.Throw(left); }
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
