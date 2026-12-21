// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Takes away the Snowflake proxy Puddle Jumper set up: its service, its event log source, its speed limit, its home network block and its
/// folder, each only if it is this proxy's. A folder is this proxy's only when its marker proves Puddle Jumper set it up, so sharing
/// Chappa'ai set up is left as it is. Everything is checked before anything is removed; when the folder is gone already (a
/// removal cut short) what is left is still taken away, each part by the same rule.
/// </summary>
/// <param name="sc">The service manager: sc.exe for changes, Windows' own answers for reads.</param>
/// <param name="events">The event log sources.</param>
/// <param name="files">The proxy's folder.</param>
/// <param name="root">The proxy's folder.</param>
/// <param name="service">The service's name.</param>
/// <param name="delay">Waits (replaceable in tests).</param>
/// <param name="limits">The PC's speed limits, or null to leave them.</param>
/// <param name="byTheInstaller">
/// True only for the installer's removal (<see cref="SnowflakeRemoveMode.InstallerRemovingTheApp"/>), made in one place and never on the pipe's allowlist: it takes
/// no arguments. False for the app's removals, whose every request names its mode (<see cref="ModeKey"/>), one of the two the pipe may ask for, and the account.
/// </param>
/// <param name="blocks">The PC's home network blocks, or null to leave them.</param>
/// <param name="records">
/// The record set-up writes on the service it makes (<see cref="IServiceRecords"/>), which a removal nobody was asked about also accepts as proof; null to accept only the marker.
/// </param>
public sealed class SnowflakeRemove(IServiceManager sc, IEventSources events, IProxyFiles files, string root, string service = SnowflakeProxy.ServiceName, Func<TimeSpan, CancellationToken, Task>? delay = null, ISpeedLimits? limits = null, bool byTheInstaller = false,
    IHomeNetworkBlocks? blocks = null, IServiceRecords? records = null) : IElevatedOperation
{
    /// <summary>The name on the allowlist.</summary>
    public const string OperationName = SupportVocabulary.RemoveOperationName;

    /// <inheritdoc />
    public string Name => OperationName;

    /// <summary>The request's key that names the mode; its value is a <see cref="SnowflakeRemoveMode"/> name the pipe may ask for.</summary>
    public const string ModeKey = "mode";

    /// <summary>
    /// Each removal's first step, which checks before anything is changed. Only the person's own says the sharing is theirs; the other two check the PC,
    /// in the words the support log already knows (<c>SupportVocabulary</c>).
    /// </summary>
    public static string CheckSays(SnowflakeRemoveMode mode) => mode switch
    {
        SnowflakeRemoveMode.PersonRemovingTheirOwn => "Checking that this is yours to remove",
        SnowflakeRemoveMode.AdministratorRemovingForEveryone or SnowflakeRemoveMode.InstallerRemovingTheApp => "Checking your computer",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    /// <summary>Whether this is the installer's removal, which takes no arguments; the app's name their mode in each request.</summary>
    public bool ByTheInstaller => byTheInstaller;

    /// <inheritdoc />
    /// <exception cref="ArgumentException">
    /// The installer's removal was given any argument; or an app's request named no mode, a mode the pipe may not ask for (the installer's, or one this helper does not know), or no account.
    /// </exception>
    public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
    {
        SnowflakeRemoveMode mode;
        string? userSid = null;
        if (byTheInstaller)
        {
            ElevatedArgs.Keys(args, []);
            mode = SnowflakeRemoveMode.InstallerRemovingTheApp;
        }
        else
        {
            ElevatedArgs.Keys(args, [ModeKey, "userSid"]);
            // Named exactly: there is no default, so a request that leaves the mode out, or names one this helper does not know, is refused before anything is changed.
            mode = ElevatedArgs.Text(args, ModeKey) switch
            {
                nameof(SnowflakeRemoveMode.PersonRemovingTheirOwn) => SnowflakeRemoveMode.PersonRemovingTheirOwn,
                nameof(SnowflakeRemoveMode.AdministratorRemovingForEveryone) => SnowflakeRemoveMode.AdministratorRemovingForEveryone,
                _ => throw new ArgumentException("Not a removal the app may ask for.", nameof(args)),
            };
            userSid = ElevatedArgs.Text(args, "userSid");
            _ = ServiceSddl.Trustee(userSid);   // throws for anything but a local or domain account
        }
        _ = SnowflakeServiceCommands.Create(service, "x", SnowflakeLayout.ImagePath(root));   // throws for a name that is not plain
        return new Run(this, mode, userSid).Steps();
    }

    /// <param name="remove">The removal.</param>
    /// <param name="mode">Whose removal this is.</param>
    /// <param name="userSid">The account that asked, or null for the installer's removal, which names nobody.</param>
    private sealed class Run(SnowflakeRemove remove, SnowflakeRemoveMode mode, string? userSid)
    {
        private readonly SnowflakeService _service = new(remove.Sc, remove.Delay);
        private bool _hasRoot, _hasService, _hasSource, _hasLimit, _hasBlock;

        public IReadOnlyList<ElevatedStep> Steps() =>
        [
            new(CheckSays(mode), Check, Checks: true),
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
                string? marker = remove.Files.ReadMarker(remove.Root);
                provenOurs = SnowflakeLayout.MarkerProvesPuddleJumper(marker, remove.Service);
                if (!provenOurs && !(marker is null && remove.Files.IsEmpty(remove.Root))) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            }
            _hasService = await _service.StateAsync(remove.Service, ct).ConfigureAwait(false) is not null;
            if (_hasService)
            {
                string? image = _service.Config(remove.Service, ct)?.ImagePath;
                if (!string.Equals(image, SnowflakeLayout.ImagePath(remove.Root), StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            }
            // A service with no folder, or only an empty one, cannot share, so asking to remove it takes it away whoever set it up.
            // The installer asks nobody, so it leaves anything that is not proved Puddle Jumper's: by the folder's marker, or, for a
            // set-up cut short before its folder was made, by the record set-up writes on the service (the folder, if any, is empty here).
            // With no folder and no service there is no proxy to protect, so leftovers (a record, a speed limit) are still removed.
            bool serviceProvenOurs = _hasService && remove.Records?.ProvesPuddleJumper(remove.Service) == true;
            if (mode == SnowflakeRemoveMode.InstallerRemovingTheApp && (_hasRoot || _hasService) && !provenOurs && !serviceProvenOurs) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            // Removal for every account does not ask whose sharing it is, on purpose: an administrator approved it after a question that says so, and it only
            // takes away what is there, never changes it. Every check above and below, which keeps it to Puddle Jumper's own proxy, still holds.
            if (mode == SnowflakeRemoveMode.PersonRemovingTheirOwn && _hasService)
            {
                // The person's removal takes away only sharing that is theirs: the service lets their account start and stop it, as setup does.
                // A service that lets no account do so (a setup cut short before that step) is no one's sharing, so it is theirs to clear away.
                // Rules that cannot be read are refused, so nothing is taken on a guess.
                IReadOnlyList<string>? people = await _service.PeopleGrantedAsync(remove.Service, ct).ConfigureAwait(false);
                if (people is null) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
                if (people.Count > 0 && !await _service.IsThePersonsAsync(remove.Service, userSid!, ct).ConfigureAwait(false)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
            }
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


    private IHomeNetworkBlocks? Blocks => blocks;

    private IServiceRecords? Records => records;
}

/// <summary>
/// Whose removal a <see cref="SnowflakeRemove"/> is. The app names one of the first two in each request, and the helper refuses a request that names none
/// or another; the third is made only by the uninstall route and the pipe cannot ask for it.
/// </summary>
public enum SnowflakeRemoveMode
{
    /// <summary>
    /// The person's own, from Settings' Remove buttons and the main window's Remove what is left. It takes their account (<c>userSid</c>), which the
    /// helper has already checked is its own, and removes a service only when that account is the one setup let start and stop it, or when no account is.
    /// </summary>
    PersonRemovingTheirOwn,

    /// <summary>
    /// An administrator's, for every account, from the main window's Remove sharing, which is offered only when another account set sharing up and asks first
    /// with a question that says it goes for every account. It does not ask whose sharing it is: an administrator approved it, and it only takes away what is
    /// there. Every other check holds (Puddle Jumper's own service, folder and program, the folders admin-only, the speed limit and the rule for this program).
    /// </summary>
    AdministratorRemovingForEveryone,

    /// <summary>
    /// The installer's, while Puddle Jumper itself is removed from the PC (<see cref="SnowflakeOperations.UninstallRemoval"/>, reached only through
    /// <c>--remove-for-uninstall</c>, never the pipe). It names no account and does not ask whose sharing it is: removing the app takes away the sharing it set up,
    /// whoever set it up. It is one check stricter in another way: only a proxy proved Puddle Jumper's is removed, never one that merely cannot share.
    /// </summary>
    InstallerRemovingTheApp,
}
