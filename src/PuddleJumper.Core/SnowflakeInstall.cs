// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Puts sharing right: looks at what is on the PC and does the one thing that fits. The setup program runs it when Puddle Jumper is
/// installed or updated, and the app's Start sharing runs it, after Windows' prompt, when sharing is missing or damaged. It asks nothing
/// and never starts sharing that was stopped.
/// <list type="table">
/// <item><term>No service</term><description>Sharing is set up (<see cref="SnowflakeSetup.PlanForInstall"/>) and left stopped. A folder of
/// ours left from before is cleared first; its settings, when they can be read, its speed limit, its totals and the one person who sees
/// them are kept. A folder that is not ours refuses it there.</description></item>
/// <item><term>A service of ours, its folder gone</term><description>The service is taken away, then sharing is set up, for the person its
/// rules named.</description></item>
/// <item><term>A service and folder of ours</term><description>The update's steps (<see cref="SnowflakeUpdate.PlanForInstall"/>): the
/// pinned program put in place when another is there, sharing left on or stopped as it was found, the rules set as this version sets them,
/// a missing home-network block added.</description></item>
/// <item><term>The same, with settings that are gone or damaged, or switched off (Start sharing only)</term><description>What can still be
/// read of the settings is kept and the file written again (<see cref="SnowflakeConf.Salvage"/>), or sharing is switched on; then the
/// update's steps. The totals are not touched.</description></item>
/// <item><term>A data limit that may have been lost, in any of these</term><description>The stop says so
/// (<see cref="ProxyStop.SettingsReset"/>) and the step is <see cref="ResetStep"/>: nothing starts sharing until the settings are saved. No
/// run of this ends that wait (<see cref="SnowflakeSettingsChange"/> does). What was kept and cannot be read back counts as a lost limit
/// too.</description></item>
/// <item><term>Opening Settings where no account sees them (<see cref="OpenSettingsArgument"/>)</term><description>The update's steps and
/// nothing else: the account is named if no other is. Another account's place is never taken: the run then fails with nothing
/// changed.</description></item>
/// <item><term>A service that is not provably Puddle Jumper's</term><description>Refused; nothing is changed.</description></item>
/// </list> The look is made when the plan is: it only reads, and the steps of the plan it chooses check again before they change anything.
/// </summary>
/// <param name="setup">The set-up, for a PC with no sharing.</param>
/// <param name="update">The update, for sharing that is there.</param>
/// <param name="sc">The service manager.</param>
/// <param name="events">The event log sources: a leftover service's is taken away with it.</param>
/// <param name="files">The proxy's folder.</param>
/// <param name="conf">The settings file, read to keep the settings of a folder whose service is gone.</param>
/// <param name="stop">The file that keeps the person's stop.</param>
/// <param name="records">The record on the service that says it is Puddle Jumper's.</param>
/// <param name="root">The proxy's folder.</param>
/// <param name="service">The service's name.</param>
/// <param name="limits">The PC's speed limits, or null where there are none to keep.</param>
/// <param name="delay">Waits between looks at the service; the tests pass one that does not wait.</param>
/// <param name="administratorProtectionOn">Whether Windows' administrator protection is on; by default Windows is asked.</param>
/// <param name="byTheInstaller"> True for the run the setup program starts, with nobody there to approve it. The account the setup program
/// ran as becomes the reader only of sharing this run sets up: any run of Windows Installer that reached the helper could name an account,
/// so it is never let change who reads what is there. The app's Start sharing, behind Windows' prompt, names its own account. </param>
/// <param name="totals">What was shared before, carried over when a folder is made again; null where there is none to keep.</param>
/// <param name="saved">Where what is kept waits while sharing is made again; null to keep it in memory only.</param>
/// <param name="home">Whether this is Windows Home, where an earlier version's speed limit never did anything; by default Windows is
/// asked.</param>
public sealed partial class SnowflakeInstall(
    SnowflakeSetup setup, SnowflakeUpdate update, IServiceManager sc, IEventSources events, IProxyFiles files, IProxyConf conf, IProxyStop stop, IServiceRecords records,
    string root, string service = SnowflakeProxy.ServiceName, ISpeedLimits? limits = null, Func<TimeSpan, CancellationToken, Task>? delay = null,
    Func<bool>? administratorProtectionOn = null, bool byTheInstaller = false, IProxyTotals? totals = null, IProxyKept? saved = null, Func<bool>? home = null) : IElevatedOperation
{
    /// <summary>The name on the allowlist.</summary>
    public const string OperationName = "snowflake-install";

    /// <summary>The step that takes away a service of ours whose folder is gone.</summary>
    internal const string LeftoverStep = "Clearing the sharing left in Windows";

    /// <summary>The step that writes damaged settings again with everything that could be read, the data limit among it.</summary>
    public const string RepairStep = "Repairing the settings";

    /// <summary>
    /// The step of a run that could not read the data limit back. The app looks for it: sharing is then not started by the same press.
    /// </summary>
    public const string ResetStep = "Resetting the settings";

    /// <summary>The step that switches on sharing that was switched off in Windows or in its settings.</summary>
    public const string SwitchOnStep = "Switching sharing on";

    /// <summary>The argument, always true, of a run that only opens the numbers and settings to the account that approved it.</summary>
    public const string OpenSettingsArgument = "openSettings";

    private const string OursStep = "Checking that this sharing is yours";

    /// <inheritdoc />
    public string Name => OperationName;

    /// <summary>True for the run the setup program starts.</summary>
    internal bool ByTheInstaller => byTheInstaller;

    /// <inheritdoc />
    public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
    {
        ElevatedArgs.Keys(args, [], "userSid", OpenSettingsArgument);
        bool openSettings = args.ContainsKey(OpenSettingsArgument);
        if (openSettings && (byTheInstaller || !ElevatedArgs.Bool(args, OpenSettingsArgument) || !args.ContainsKey("userSid"))) { throw new ArgumentException("Not a request to open the settings.", nameof(args)); }
        string? account = args.ContainsKey("userSid") ? ElevatedArgs.Text(args, "userSid") : null;
        if (account is not null) { _ = ServiceSddl.Trustee(account); }   // throws for anything but a local or domain account
        // Under administrator protection the account that approved is a separate one Windows keeps, not the person's: it is never made the
        // reader.
        if ((administratorProtectionOn ?? WindowsElevation.AdministratorProtectionOn)()) { account = null; }
        _ = SnowflakeServiceCommands.Create(service, "x", SnowflakeLayout.ImagePath(root));   // throws for a name that is not plain

        // its checks refuse sharing that is not there or not ours
        if (openSettings) { return update.PlanForInstall(account, records, onlyIfNobodyElse: true); }
        try { return PlanFor(account); }
        // Nothing is cleared while a file that would be kept is held: read as gone, it would be lost.
        catch (IOException e) when (KeptSharing.IsHeld(e)) { return HeldSteps(account); }
        // Nor while it is not known who sees the numbers and settings: another account would take their place.
        catch (RulesNotReadException e) { return [new(OursStep, _ => throw new InvalidOperationException(e.Message), Checks: true)]; }
    }

    private IReadOnlyList<ElevatedStep> PlanFor(string? account)
    {
        if (sc.Status(service) is null) { return [.. MadeAgain(account, ToKeep(serviceThere: false))]; }
        bool folder = files.Exists(root) && !files.LeftEmptyByAnother(root);
        // Its own checks refuse a folder or service that is not provably ours. From the setup program no account is offered as the reader.
        if (folder && MustBeMadeAgain())
        {
            KeptSharing kept = ToKeep(serviceThere: true);
            // sharing that was whole is not left broken because another app shares too
            bool whole = !files.IsUnfinished(root) && SavedBefore() is null;
            return
            [
                new(OursStep, RemakeCheck, Checks: true),
                // The set-up clears the folder; a run cut short between the two leaves a folder of ours with no service, which the next run
                // sets up again.
                .. MadeAgain(account, kept, new(LeftoverStep, ct => ClearForRemake(kept, ct), Irreversible: true), besideAnother: whole),
            ];
        }
        if (folder) { LookForHeldFiles(); }
        if (folder) { return [.. byTheInstaller ? [] : Repairs(), .. update.PlanForInstall(byTheInstaller ? null : account, records)]; }
        if (!records.ProvesPuddleJumper(service)) { return [new(OursStep, NotOurs, Checks: true)]; }
        KeptSharing left = ToKeep(serviceThere: true);
        return
        [
            new(OursStep, LeftoverCheck, Checks: true),
            // a service with no folder could not run, and the set-up after it makes a whole one
            .. MadeAgain(account, left, new(LeftoverStep, ct => ClearLeftover(left, ct), Irreversible: true)),
        ];
    }

    /// <summary>The files a run reads later and cannot do without, tried while it can still be planned without them.</summary>
    /// <exception cref="IOException">Another program holds one just now (<see cref="KeptSharing.IsHeld"/>).</exception>
    private void LookForHeldFiles()
    {
        foreach (Action read in (Action[])[() => stop.Read(root), () => conf.Read(root)])
        {
            try { read(); }
            // the steps say what is wrong with it
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException && !KeptSharing.IsHeld(e)) { }
        }
    }

    /// <summary>
    /// The set-up, with what was kept of sharing that was there before. The person who saw its numbers and settings stays the one who does;
    /// <paramref name="account"/> is named only when there was none. The set-up runs <paramref name="clear"/> once nothing it looks at can
    /// refuse any more.
    /// </summary>
    private IEnumerable<ElevatedStep> MadeAgain(string? account, KeptSharing kept, ElevatedStep? clear = null, bool besideAnother = false)
    {
        IReadOnlyList<ElevatedStep> steps = setup.PlanForInstall(kept.Reader ?? account, stop, kept.Settings, kept.RateMbit,
            kept.LimitLost ? ProxyStop.SettingsReset : null, totals is null ? null : () => PutTotals(Latest(kept).Totals),
            saved is null ? null : new SnowflakeSetup.WhileMadeAgain(() => Save(Latest(kept)), () => saved.Forget(root)),
            clear, besideAnother);
        // A folder of ours that is cleared does not come back either: what is kept of it waits for the next run.
        bool folder = files.Exists(root) && !files.LeftEmptyByAnother(root);
        // The step that leaves it stopped is the one that writes the word, so it is the one that says it.
        return steps.Select(s => folder && s.Say == SnowflakeSetup.ClearStep ? s with { Irreversible = true }
            : kept.LimitLost && s.Say == SnowflakeSetup.StoppedStep ? s with { Say = ResetStep } : s);
    }

    /// <summary>
    /// Whether sharing of ours is there but its making was cut short (<see cref="IProxyFiles.IsUnfinished"/>, or what it was to be given
    /// still waits), or its data folder holds what a start could fail on (<see cref="IProxyFiles.BlocksAStart"/>), so it is cleared
    /// and set up again. Only a safe folder whose own marker proves it is Puddle Jumper's.
    /// </summary>
    private bool MustBeMadeAgain()
    {
        try
        {
            if (!FolderIsOurs()) { return false; }
            // Seen once, it counts for the whole run: the running program may put it right before the steps look again.
            _blocked = _blocked || files.BlocksAStart(root);
            return _blocked || files.IsUnfinished(root) || SavedBefore() is not null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException && !KeptSharing.IsHeld(e)) { return false; }
    }

    private bool _blocked;

    private bool FolderIsOurs() =>
        files.Exists(root) && !files.LeftEmptyByAnother(root) && files.FolderProblem(root) is null && SnowflakeLayout.MarkerProvesPuddleJumper(files.ReadMarker(root), service);

    /// <summary>
    /// Whether the service's command line is exactly the sharing program's and no other app's record is on it. Any other of this name is
    /// never changed or cleared.
    /// </summary>
    private bool RunsOurProgram(CancellationToken ct) =>
        !records.NamesAnother(service) && string.Equals(new SnowflakeService(sc, delay).Config(service, ct)?.ImagePath, SnowflakeLayout.ImagePath(root), StringComparison.Ordinal);

    private Task RemakeCheck(CancellationToken ct)
    {
        if (sc.Status(service) is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
        if (!RunsOurProgram(ct)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
        if (!files.Exists(root) || !InUseIfHeld(MustBeMadeAgain)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
        _ = setup.LookForBlock();   // or the service would be cleared for a set-up that then refuses
        return Task.CompletedTask;
    }

    /// <summary>
    /// A look at sharing in a step's own check: a file another program holds just then is worth another try, as it is for the plan.
    /// </summary>
    private static bool InUseIfHeld(Func<bool> look)
    {
        try { return look(); }
        catch (IOException e) when (KeptSharing.IsHeld(e)) { throw new ElevatedRefusal(ElevatedWhy.FileInUse); }
    }

    private async Task ClearForRemake(KeptSharing kept, CancellationToken ct)
    {
        await RemakeCheck(ct).ConfigureAwait(false);
        bool fromEarlierRun = SavedBefore() is not null;
        Save(kept);
        try
        {
            await StopService(ct).ConfigureAwait(false);
            if (!fromEarlierRun) { ReadTotalsAgain(kept); }   // an earlier run's may be all there is of them
            await ClearService(ct).ConfigureAwait(false);
        }
        catch (Exception)
        {
            if (!fromEarlierRun) { ForgetIfSharingStays(); }
            throw;
        }
    }

    /// <summary>
    /// Sharing that is still whole goes on being used: what was kept of it would later take the place of newer totals and settings.
    /// </summary>
    private void ForgetIfSharingStays()
    {
        try
        {
            if (sc.Status(service) is not null) { saved?.Forget(root); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }   // the first error is told
    }

    private void PutTotals(IReadOnlyDictionary<string, byte[]> kept)
    {
        if (kept.Count != 0) { totals!.Put(root, kept); }
    }

    /// <summary>
    /// Takes the totals the program wrote as it stopped in place of the ones the plan read. The plan's stay when a file is held, gone or
    /// damaged now.
    /// </summary>
    private void ReadTotalsAgain(KeptSharing kept)
    {
        try
        {
            IReadOnlyDictionary<string, byte[]> now = KeptTotals();
            if (!kept.Totals.Keys.All(name => now.TryGetValue(name, out byte[]? content) && content.Length != 0)) { return; }
            _totalsAtTheStop = now;
            Save(Latest(kept));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // the first ones are saved
    }

    private IReadOnlyDictionary<string, byte[]>? _totalsAtTheStop;

    private KeptSharing Latest(KeptSharing kept) => _totalsAtTheStop is { } totalsNow ? kept with { Totals = totalsNow } : kept;

    /// <summary>
    /// What an earlier run kept and did not finish with, or null. One that cannot be read is <see cref="KeptSharing.Damaged"/>, never null.
    /// </summary>
    private KeptSharing? SavedBefore() => KeptSharing.From(saved?.Read(root));

    private KeptSharing ToKeep(bool serviceThere)
    {
        KeptSharing? before = SavedBefore();
        KeptSharing kept = before is null or { Damaged: true } ? Kept(serviceThere) : before;
        if (before is { Damaged: true } || SaysReset()) { kept = kept with { LimitLost = true }; }
        if (kept.Removed && !kept.LimitLost) { return kept; }   // nobody is there any more: the account that sets it up now is the reader
        return kept.Reader is null ? kept with { Reader = ReaderNow(serviceThere) } : kept;
    }

    /// <summary>
    /// Whether a folder of ours holds a stop that waits for the settings to be saved, or may hold one. That wait goes on when sharing is
    /// made again. One that cannot be read because it is no plain file counts as an
    /// ordinary stop, also one with a second name.
    /// </summary>
    private bool SaysReset()
    {
        try { return FolderIsOurs() && ProxyStop.IsSettingsReset(stop.Read(root)); }
        catch (Exception e) when (SafeFs.IsNotThere(e)) { return false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException && !KeptSharing.IsHeld(e))
        {
            return !files.BlocksAStart(root);
        }
    }

    /// <summary>
    /// The one person named as the reader: in the service's rules, or, when they name nobody (a set-up cut short writes them last) or there
    /// is no service, in the rules of a folder of ours. Null when nobody is named, or several are.
    /// </summary>
    /// <exception cref="RulesNotReadException">Windows did not give the service's rules, or the folder's.</exception>
    private string? ReaderNow(bool serviceThere)
    {
        if (serviceThere)
        {
            ScResult shown = sc.RunAsync(SnowflakeServiceCommands.SdShow(service), CancellationToken.None).GetAwaiter().GetResult();
            if (!shown.Ok) { throw new RulesNotReadException(); }
            try
            {
                IReadOnlyList<string> people = ServiceSddl.PeopleNamed(shown.Output);
                if (people.Count != 0) { return people is [string one] ? one : null; }
            }
            catch (ArgumentException) { }   // not a service's rules: they name nobody
        }
        try { return FolderIsOurs() ? files.ReaderOf(root) : null; }
        catch (ArgumentException) { return null; }   // the same, of a folder
        catch (Exception e) when (e is IOException or UnauthorizedAccessException && !KeptSharing.IsHeld(e)) { throw new RulesNotReadException(); }
    }

    private sealed class RulesNotReadException() : Exception("The permissions of what is there could not be read.");

    private void Save(KeptSharing kept)
    {
        if (kept.IsWorthSaving) { saved?.Save(root, kept.ToBytes()); }
    }

    /// <summary>
    /// What can be kept of sharing that is made again. Only a safe folder whose marker proves it is Puddle Jumper's is read. With no
    /// folder, or an empty one another account put there, a service that starts by itself or whose rules name somebody had settings, and
    /// they are lost; one whose making was cut short had none yet. A folder with no service, no settings and no sharing program is what a
    /// removal could not delete, because a file in it was held: sharing is then set up as for the first time.
    /// </summary>
    /// <exception cref="IOException">Another program holds one of the files just now (<see cref="KeptSharing.IsHeld"/>).</exception>
    private KeptSharing Kept(bool serviceThere)
    {
        try
        {
            if (!FolderIsOurs()) { return KeptSharing.Nothing(limitLost: serviceThere && (!files.Exists(root) || files.LeftEmptyByAnother(root)) && (StartTypeNow() is not "demand" || ReaderNow(serviceThere) is not null)); }
            bool unfinished = files.IsUnfinished(root);
            if (ReadConf() is not { } text)
            {
                return unfinished ? KeptSharing.Nothing(limitLost: false)
                    : !serviceThere && !update.HasProgram() ? KeptSharing.NothingAfterARemoval
                    : new KeptSharing(null, KeptRate(), LimitLost: true, KeptTotals());
            }
            if (SnowflakeConf.TryParse(text, out SnowflakeSettings? sound, out _)) { return new KeptSharing(Listless(sound!), KeptRate(), LimitLost: false, KeptTotals()); }
            SnowflakeConf.Salvaged some = SnowflakeConf.Salvage(text);
            return new KeptSharing(Listless(some.Settings), KeptRate(), !some.LimitKnown, KeptTotals());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException && !KeptSharing.IsHeld(e))
        {
            return KeptSharing.Nothing(limitLost: true);   // there, and it could not be read
        }

        // the lists are found again by the set-up
        static SnowflakeSettings Listless(SnowflakeSettings s) => s with { GeoIP = false, GeoIPv6 = false };
    }

    private IReadOnlyDictionary<string, byte[]> KeptTotals() => totals?.Read(root) ?? new Dictionary<string, byte[]>();

    /// <summary>The settings file's text, or null when there is none.</summary>
    private string? ReadConf()
    {
        try { return Encoding.ASCII.GetString(conf.Read(root)); }
        catch (Exception e) when (SafeFs.IsNotThere(e)) { return null; }
    }

    /// <summary>An earlier version's speed limit in Windows, 0 for none that counts, or null when Windows does not say.</summary>
    private int? KeptRate()
    {
        OldSpeedLimit old = new(limits, service, root, home);
        return old.TryFind(out SpeedLimit? ours) ? old.Counts(ours) : null;
    }

    private string? StartTypeNow() => new SnowflakeService(sc, delay).Config(service)?.StartType;

    private static Task NotOurs(CancellationToken ct) => throw new ElevatedRefusal(ElevatedWhy.NotThisProxy);

    /// <summary>
    /// Looked at again as the plan saw it: a service that carries the record and runs the sharing program, with no folder.
    /// </summary>
    private Task LeftoverCheck(CancellationToken ct)
    {
        if (sc.Status(service) is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
        if (!records.ProvesPuddleJumper(service) || !RunsOurProgram(ct) || (files.Exists(root) && !files.LeftEmptyByAnother(root))) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
        _ = setup.LookForBlock();   // as RemakeCheck
        return Task.CompletedTask;
    }

    private async Task ClearLeftover(KeptSharing kept, CancellationToken ct)
    {
        await LeftoverCheck(ct).ConfigureAwait(false);
        Save(kept);   // or the service stays: with no record, it is all that says a data limit was lost
        await ClearService(ct).ConfigureAwait(false);
    }

    private Task StopService(CancellationToken ct) =>
        Control().StopAndEndAsync(service, root, StillOurs, SnowflakeService.StopSeconds, ct);

    private bool StillOurs() =>
        !records.NamesAnother(service)
        && (records.ProvesPuddleJumper(service) || SnowflakeLayout.MarkerProvesPuddleJumper(files.CheckedMarker(root), service));

    private async Task ClearService(CancellationToken ct)
    {
        await StopService(ct).ConfigureAwait(false);
        SnowflakeService control = new(sc, delay);
        await control.DeleteAsync(service, ct).ConfigureAwait(false);
        _ = events.RemoveOwn(service);
    }
}
