// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Puts sharing right: looks at what is on the PC and does the one thing that fits. The setup program runs it when Puddle Jumper is installed or
/// updated, and the app's Start sharing runs it, after Windows' prompt, when sharing is missing or damaged. It asks nothing and never starts
/// sharing that was stopped.
/// <list type="table">
/// <item><term>No service</term><description>Sharing is set up (<see cref="SnowflakeSetup.PlanForInstall"/>) and left stopped. A folder of ours left
/// from before is cleared first; its settings and speed limit, when they can be read, are kept. A folder that is not ours refuses it there.</description></item>
/// <item><term>A service of ours, its folder gone</term><description>The service is taken away, then sharing is set up.</description></item>
/// <item><term>A service and folder of ours</term><description>The update's steps (<see cref="SnowflakeUpdate.PlanForInstall"/>): the pinned program put in
/// place when another is there, sharing left on or stopped as it was found, the rules set as this version sets them, a missing home-network block added.</description></item>
/// <item><term>A service that is not provably Puddle Jumper's</term><description>Refused; nothing is changed.</description></item>
/// </list>
/// The look is made when the plan is: it only reads, and the steps of the plan it chooses check again before they change anything.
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
/// <param name="byTheInstaller">
/// True for the run the setup program starts, with nobody there to approve it. Sharing that is already there then keeps the reader it has, or none:
/// the account the setup program ran as becomes the reader only of sharing this run sets up. Any run of Windows Installer that reached the helper
/// could name an account, so it is never let change who reads what is there. The app's Start sharing, behind Windows' prompt, names its own account.
/// </param>
public sealed class SnowflakeInstall(
    SnowflakeSetup setup, SnowflakeUpdate update, IServiceManager sc, IEventSources events, IProxyFiles files, IProxyConf conf, IProxyStop stop, IServiceRecords records,
    string root, string service = SnowflakeProxy.ServiceName, ISpeedLimits? limits = null, Func<TimeSpan, CancellationToken, Task>? delay = null,
    Func<bool>? administratorProtectionOn = null, bool byTheInstaller = false) : IElevatedOperation
{
    /// <summary>The name on the allowlist.</summary>
    public const string OperationName = "snowflake-install";

    /// <summary>
    /// Whether everyone signed in at the PC may start and stop sharing (<see cref="ServiceSddl.EveryoneRule"/> on the service). No account but
    /// the one reader ever gets a rule on the folders, whichever this is.
    /// </summary>
    public const bool EveryoneMayStartAndStop = true;

    /// <summary>
    /// Whether a new set-up is started, stopped, when it is made (so the program is seen to run and to stay stopped), or left for Windows to start,
    /// stopped, when the PC next starts.
    /// </summary>
    public const bool StartedWhenMade = true;

    /// <summary>The step that takes away a service of ours whose folder is gone.</summary>
    internal const string LeftoverStep = "Clearing the sharing left in Windows";

    /// <inheritdoc />
    public string Name => OperationName;

    /// <summary>True for the run the setup program starts.</summary>
    internal bool ByTheInstaller => byTheInstaller;

    /// <inheritdoc />
    public IReadOnlyList<ElevatedStep> Plan(IReadOnlyDictionary<string, JsonElement> args)
    {
        ElevatedArgs.Keys(args, [], "userSid");
        string? account = args.ContainsKey("userSid") ? ElevatedArgs.Text(args, "userSid") : null;
        if (account is not null) { _ = ServiceSddl.Trustee(account); }   // throws for anything but a local or domain account
        // Under administrator protection the account that approved is a separate one Windows keeps, not the person's: it is never made the reader.
        if ((administratorProtectionOn ?? WindowsElevation.AdministratorProtectionOn)()) { account = null; }
        _ = SnowflakeServiceCommands.Create(service, "x", SnowflakeLayout.ImagePath(root));   // throws for a name that is not plain

        if (sc.Status(service) is null)
        {
            (SnowflakeSettings? keep, int rate) = Kept();
            return setup.PlanForInstall(account, stop, EveryoneMayStartAndStop, StartedWhenMade, keep, rate);
        }
        bool folder = files.Exists(root) && !files.LeftEmptyByAnother(root);
        // Its own checks refuse a folder or service that is not provably ours. From the setup program no account is offered as the reader.
        if (folder && MustBeMadeAgain())
        {
            (SnowflakeSettings? keep, int rate) = Kept();
            return
            [
                new("Checking that this sharing is yours", RemakeCheck, Checks: true),
                new(LeftoverStep, ClearForRemake),   // the set-up clears the folder; a run cut short between the two leaves a folder of ours with no service, which the next run sets up again
                .. setup.PlanForInstall(account, stop, EveryoneMayStartAndStop, StartedWhenMade, keep, rate),
            ];
        }
        if (folder) { return update.PlanForInstall(byTheInstaller ? null : account, EveryoneMayStartAndStop, records); }
        if (!records.ProvesPuddleJumper(service)) { return [new("Checking that this sharing is yours", NotOurs, Checks: true)]; }
        return
        [
            new("Checking that this sharing is yours", LeftoverCheck, Checks: true),
            new(LeftoverStep, ClearLeftover),   // no undo: a service with no folder could not run, and the set-up after it makes a whole one
            .. setup.PlanForInstall(account, stop, EveryoneMayStartAndStop, StartedWhenMade),
        ];
    }

    /// <summary>
    /// Whether sharing of ours is there but cannot be used as it is, so it is cleared and set up again: its making was cut short
    /// (<see cref="IProxyFiles.IsUnfinished"/>), or its settings are gone or are no settings. The second only behind Start sharing's prompt: clearing it
    /// takes the totals with it, and the setup program changes nothing it was not asked to. Only a safe folder whose own marker proves it is Puddle
    /// Jumper's; a file that is there and cannot be read just now is not one that is gone.
    /// </summary>
    private bool MustBeMadeAgain()
    {
        try
        {
            if (files.FolderProblem(root) is not null || !SnowflakeLayout.MarkerProvesPuddleJumper(files.ReadMarker(root), service)) { return false; }
            if (files.IsUnfinished(root)) { return true; }
            return !byTheInstaller && !SnowflakeConf.TryParse(Encoding.ASCII.GetString(conf.Read(root)), out _, out _);
        }
        catch (Exception e) when (e is FileNotFoundException) { return !byTheInstaller; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    private Task RemakeCheck(CancellationToken ct)
    {
        if (sc.Status(service) is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
        string? image = new SnowflakeService(sc, delay).Config(service, ct)?.ImagePath;
        if (!string.Equals(image, SnowflakeLayout.ImagePath(root), StringComparison.Ordinal)) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }   // a service of this name that runs another program is not cleared
        if (!files.Exists(root) || !MustBeMadeAgain()) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
        return Task.CompletedTask;
    }

    private async Task ClearForRemake(CancellationToken ct)
    {
        await RemakeCheck(ct).ConfigureAwait(false);
        await ClearService(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// The settings and the speed limit of a folder of ours whose service is gone, for the set-up that replaces it. Only a folder that is safe and whose
    /// marker proves it is Puddle Jumper's is read; anything that cannot be read gives the starting settings.
    /// </summary>
    private (SnowflakeSettings? Settings, int RateMbit) Kept()
    {
        try
        {
            if (!files.Exists(root) || files.LeftEmptyByAnother(root) || files.FolderProblem(root) is not null) { return (null, 0); }
            if (!SnowflakeLayout.MarkerProvesPuddleJumper(files.ReadMarker(root), service)) { return (null, 0); }
            if (!SnowflakeConf.TryParse(Encoding.ASCII.GetString(conf.Read(root)), out SnowflakeSettings? settings, out _)) { return (null, 0); }
            int rate = 0;
            try
            {
                if (limits?.Find(SnowflakeProxy.SpeedLimitName(service)) is { } limit
                    && string.Equals(limit.ExePath, Path.Combine(root, SnowflakeLayout.ExeName), StringComparison.OrdinalIgnoreCase))
                {
                    rate = (int)Math.Clamp(limit.BitsPerSecond / 1_000_000L, 0, SnowflakeProxy.MaxMbit);
                }
            }
            catch (Exception e) when (WindowsSpeedLimits.IsLookupFailure(e)) { rate = 0; }
            return (settings! with { GeoIP = false, GeoIPv6 = false }, rate);   // the lists are found again by the set-up
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return (null, 0);
        }
    }

    private static Task NotOurs(CancellationToken ct) => throw new ElevatedRefusal(ElevatedWhy.NotThisProxy);

    /// <summary>Looked at again as the plan saw it: a service that carries the record, with no folder.</summary>
    private Task LeftoverCheck(CancellationToken ct)
    {
        if (sc.Status(service) is null) { throw new ElevatedRefusal(ElevatedWhy.NoProxy); }
        if (!records.ProvesPuddleJumper(service) || (files.Exists(root) && !files.LeftEmptyByAnother(root))) { throw new ElevatedRefusal(ElevatedWhy.NotThisProxy); }
        return Task.CompletedTask;
    }

    private async Task ClearLeftover(CancellationToken ct)
    {
        await LeftoverCheck(ct).ConfigureAwait(false);
        await ClearService(ct).ConfigureAwait(false);
    }

    private async Task ClearService(CancellationToken ct)
    {
        SnowflakeService control = new(sc, delay);
        if (await control.StateAsync(service, ct).ConfigureAwait(false) is not "STOPPED") { await control.StopAsync(service, ct).ConfigureAwait(false); }
        await control.DeleteAsync(service, ct).ConfigureAwait(false);
        _ = events.RemoveOwn(service);
    }
}
