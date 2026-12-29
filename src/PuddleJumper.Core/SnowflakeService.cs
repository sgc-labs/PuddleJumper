// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Changes and reads a Snowflake proxy's Windows service. Changes go through sc.exe and are judged by its exit code. Reads use Windows'
/// service functions, whose numbers do not depend on the PC's language.
/// </summary>
/// <param name="sc">Runs sc.exe and reads the service from Windows.</param>
/// <param name="delay">Waits between checks; tests pass one that does not wait.</param>
/// <param name="readLimit">Time limit for one read. Defaults to 15 seconds, the same limit as one sc.exe run.</param>
public sealed class SnowflakeService(IServiceManager sc, Func<TimeSpan, CancellationToken, Task>? delay = null, TimeSpan? readLimit = null)
{
    /// <summary>How long one read of the service may take, the same as one sc.exe run (<c>ScExe</c>).</summary>
    public static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(15);

    /// <summary>sc.exe's exit code for a service that does not exist.</summary>
    public const int NotFound = 1060;

    /// <summary>sc.exe's exit code for a service that is already marked for deletion.</summary>
    public const int MarkedForDeletion = 1072;

    /// <summary>How long a paused proxy has to show it is paused again.</summary>
    public const int PauseSeconds = 15;

    /// <summary>How long sharing has to stop by itself before what is left of it is ended.</summary>
    internal const int StopSeconds = 40;

    /// <summary>The same at a removal, which Windows Installer waits for.</summary>
    internal const int RemovalStopSeconds = 20;

    private const int StopRounds = 3, StopAgainEvery = 10;

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private readonly TimeSpan _readLimit = readLimit ?? ReadLimit;

    /// <summary>
    /// Runs one read with a time limit. Windows' service functions cannot be cancelled, so a hung service manager would otherwise block the
    /// helper and its run lock for good. On timeout this throws, so the operation fails and undoes what it did. The abandoned read is
    /// watched so its late error is not unobserved.
    /// </summary>
    private T Limited<T>(Func<T> read, string name, CancellationToken cancel) =>
        TimeLimit.TryRun(read, _readLimit, cancel, out T result) ? result
            : throw new TimeoutException($"Windows did not answer about {name} within {_readLimit.TotalSeconds:0} seconds.");

    /// <summary>The service's state (RUNNING, STOPPED...) or null when there is no such service.</summary>
    /// <exception cref="InvalidOperationException">Windows would not say (for example access denied), or gave an undocumented
    /// state.</exception>
    /// <exception cref="TimeoutException">Windows did not answer in time.</exception>
    public Task<string?> StateAsync(string name, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        ServiceStatus? status;
        string checkedName = SnowflakeServiceCommands.CheckedName(name);
        try { status = Limited(() => sc.Status(checkedName), name, cancel); }
        catch (Win32Exception e) { throw new InvalidOperationException($"The state of {name} could not be read (Windows said {e.NativeErrorCode}).", e); }
        if (status is null) { return Task.FromResult<string?>(null); }
        return Task.FromResult<string?>(status.StateName ?? throw new InvalidOperationException($"The state of {name} could not be read (Windows gave state {status.State})."));
    }

    /// <summary>The process id of the running service, or 0 when it is not running, not there, or Windows would not say.</summary>
    public Task<int> ProcessIdAsync(string name, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        string checkedName = SnowflakeServiceCommands.CheckedName(name);
        try { return Task.FromResult(Limited(() => sc.Status(checkedName), name, cancel)?.ProcessId ?? 0); }
        catch (Win32Exception) { return Task.FromResult(0); }
        // Windows did not say
        catch (Exception e) when (e is InvalidOperationException or TimeoutException) { return Task.FromResult(0); }
    }

    /// <summary>
    /// The service's command line and start type. Null when there is no such service or Windows would not say: either way it cannot be
    /// proven to be this proxy's.
    /// </summary>
    /// <exception cref="TimeoutException">Windows did not answer in time.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled while Windows was answering.</exception>
    public ServiceConfig? Config(string name, CancellationToken cancel = default)
    {
        string checkedName = SnowflakeServiceCommands.CheckedName(name);
        try { return Limited(() => sc.Config(checkedName), name, cancel); }
        catch (Win32Exception) { return null; }
    }

    /// <summary>
    /// Goes on only when the service is this person's: its access list gives <paramref name="userSid"/> the rights setup gives the person
    /// who set it up (<see cref="ServiceSddl.StartStopPauseRights"/>). Only making sharing grants them, and to one account: the one that
    /// installed the app or, where none was named, the one that pressed Start sharing. The rule that lets everyone signed in start, pause
    /// and continue it (<see cref="ServiceSddl"/>) names nobody, so it is not this one.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="userSid"/> is not a user account.</exception>
    /// <exception cref="ElevatedRefusal">It is not: it names one other account Windows knows, or it does not say whose it is (sc.exe could
    /// not show the list, or it names nobody, several, or an account that is gone).</exception>
    public async Task RequireThePersonsAsync(string name, string userSid, CancellationToken cancel)
    {
        string rule = $"(A;;{ServiceSddl.StartStopPauseRights};;;{ServiceSddl.Trustee(userSid)})";
        ScResult shown = await sc.RunAsync(SnowflakeServiceCommands.SdShow(name), cancel).ConfigureAwait(false);
        if (shown.Ok && shown.Output.Contains(rule, StringComparison.Ordinal)) { return; }
        IReadOnlyList<string> people = [];
        try { if (shown.Ok) { people = ServiceSddl.PeopleNamed(shown.Output.Trim()); } }
        catch (ArgumentException) { }   // not a service's rules: they name nobody
        throw new ElevatedRefusal(IsAnotherPersons(people, userSid) ? ElevatedWhy.AnotherAccountHasSettings : ElevatedWhy.NotThisProxy);
    }

    /// <summary>
    /// True when exactly one account is named, it is not <paramref name="userSid"/>, and Windows still knows it: only then is there one to
    /// sign in to.
    /// </summary>
    public bool IsAnotherPersons(IReadOnlyList<string> people, string userSid) =>
        people is [string one] && !string.Equals(one, userSid, StringComparison.OrdinalIgnoreCase) && sc.KnowsAccount(one);

    /// <summary>Runs one sc.exe command and throws when it fails; <paramref name="what"/> is for the log only.</summary>
    public async Task RunAsync(IReadOnlyList<string> args, string what, CancellationToken cancel)
    {
        ScResult r = await sc.RunAsync(args, cancel).ConfigureAwait(false);
        if (!r.Ok) { throw new InvalidOperationException($"{what} failed (sc.exe said {r.ExitCode})."); }
    }

    /// <summary>
    /// Gives the service all that belongs to it beside its program, its start and its rules: the description, its own identity, the one
    /// privilege it needs and the restarts. For one just made, and for one Windows put back without them
    /// (<see cref="ServiceConfig.HasIdentity"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">Windows refused one of them.</exception>
    internal async Task MakeOursAsync(string name, CancellationToken cancel)
    {
        await RunAsync(SnowflakeServiceCommands.Describe(name), "describing the service", cancel).ConfigureAwait(false);
        await RunAsync(SnowflakeServiceCommands.Privs(name), "limiting the service's privileges", cancel).ConfigureAwait(false);
        await RunAsync(SnowflakeServiceCommands.FailureActions(name), "setting a restart for when sharing stops", cancel).ConfigureAwait(false);
        await RunAsync(SnowflakeServiceCommands.FailureFlag(name), "restarting it after sharing ends by itself", cancel).ConfigureAwait(false);
        // last: a run cut short here is seen by the next one
        await RunAsync(SnowflakeServiceCommands.SidType(name), "giving the service its own identity", cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// Stops the service and waits until it has stopped. Windows may refuse a stop while the service is starting, so this asks up to three
    /// times. The proxy waits up to 10 s for its connections to close. A missing service counts as stopped.
    /// </summary>
    /// <exception cref="TimeoutException">It would not stop.</exception>
    public async Task StopAsync(string name, CancellationToken cancel)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            string? state = await StateAsync(name, cancel).ConfigureAwait(false);
            if (state is null or "STOPPED") { return; }
            if (state != "STOP_PENDING") { _ = await sc.RunAsync(SnowflakeServiceCommands.Stop(name), cancel).ConfigureAwait(false); }
            for (int wait = 0; wait < 40; wait++)
            {
                await _delay(TimeSpan.FromSeconds(1), cancel).ConfigureAwait(false);
                state = await StateAsync(name, cancel).ConfigureAwait(false);
                if (state is null or "STOPPED") { return; }
            }
        }
        throw new TimeoutException($"Puddle Jumper ({name}) would not stop.");
    }

    /// <summary>
    /// Stops the service and ends what its program left running, however Windows shows the service: one that was taken over may not obey,
    /// or say it has stopped and run on. What was started again meanwhile is stopped the same way. A missing service counts as stopped.
    /// </summary>
    /// <param name="name">The service.</param>
    /// <param name="root">The sharing folder.</param>
    /// <param name="ours">Asked just before anything is ended: whether the service is Puddle Jumper's.</param>
    /// <param name="seconds">How long it has to stop by itself.</param>
    /// <param name="cancel">Ends the waits.</param>
    /// <exception cref="ElevatedNotClosedException">Something is still running.</exception>
    /// <exception cref="ElevatedRefusal">The service is not provably Puddle Jumper's.</exception>
    /// <exception cref="TimeoutException">Nothing is left, and Windows does not say the service has stopped.</exception>
    internal async Task StopAndEndAsync(string name, string root, Func<bool> ours, int seconds, CancellationToken cancel)
    {
        for (int round = 0; round < StopRounds; round++)
        {
            using IServiceProcess? own = sc.HoldProcess(() => RunningProcessId(name, cancel), RunsOurProgramAlone(name, root, cancel));
            await AskToStopAsync(name, seconds, cancel).ConfigureAwait(false);
            if (await StateAsync(name, cancel).ConfigureAwait(false) is null) { return; }
            if (!RunsOurProgram(Config(name, cancel), root) || !ours())
            {
                throw new ElevatedRefusal(ElevatedWhy.NotThisProxy);
            }
            if (!sc.EndLeftOver(name, root, own)) { throw new ElevatedNotClosedException(); }
            if (await StateAsync(name, cancel).ConfigureAwait(false) is null or "STOPPED") { return; }
        }
        throw new TimeoutException($"Puddle Jumper ({name}) would not stop.");
    }

    private async Task AskToStopAsync(string name, int seconds, CancellationToken cancel)
    {
        bool asked = false;
        for (int waited = 0; waited < seconds; waited++)
        {
            string? state = await StateAsync(name, cancel).ConfigureAwait(false);
            if (state is null or "STOPPED") { return; }
            // one that was still starting took no stop: it is asked as soon as it runs
            bool firstChance = !asked && state is "RUNNING" or "PAUSED";
            if (firstChance || (waited % StopAgainEvery == 0 && state != "STOP_PENDING"))
            {
                asked |= firstChance;
                _ = await sc.RunAsync(SnowflakeServiceCommands.Stop(name), cancel).ConfigureAwait(false);
            }
            await _delay(TimeSpan.FromSeconds(1), cancel).ConfigureAwait(false);
        }
    }

    private static bool RunsOurProgram(ServiceConfig? config, string root) =>
        string.Equals(config?.ImagePath, SnowflakeLayout.ImagePath(root), StringComparison.Ordinal);

    /// <summary>Whether its process may be ended by its number: it is set to run our program, in a process of its own.</summary>
    private bool RunsOurProgramAlone(string name, string root, CancellationToken cancel) =>
        Config(name, cancel) is { OwnProcess: true } config && RunsOurProgram(config, root);

    /// <summary>
    /// The number of the service's process, or 0 in any state in which Windows does not vouch for it (SERVICE_STATUS_PROCESS).
    /// </summary>
    private int RunningProcessId(string name, CancellationToken cancel)
    {
        string checkedName = SnowflakeServiceCommands.CheckedName(name);
        try
        {
            ServiceStatus? now = Limited(() => sc.Status(checkedName), name, cancel);
            return now is { InSystemProcess: false, StateName: "RUNNING" or "PAUSED" or "PAUSE_PENDING" or "CONTINUE_PENDING" }
                ? now.ProcessId
                : 0;
        }
        catch (Exception e) when (e is Win32Exception or TimeoutException) { return 0; }
    }

    /// <summary>
    /// Pauses the service again after a change that stopped and started it, then waits until Windows shows it paused. A service cannot be
    /// started paused, and a program from before the stop file kept a pause only in memory. A program that keeps the person's stop pauses
    /// by itself a moment after its start: one that already shows as paused is sent nothing, and a pause Windows refuses meanwhile is no
    /// failure once it shows as paused.
    /// </summary>
    /// <exception cref="TimeoutException">The service was not paused within <see cref="PauseSeconds"/> seconds.</exception>
    /// <exception cref="InvalidOperationException">Nor did sc.exe send the pause.</exception>
    public async Task PauseAgainAsync(string name, CancellationToken cancel)
    {
        if (await StateAsync(name, cancel).ConfigureAwait(false) == "PAUSED") { return; }
        ScResult sent = await sc.RunAsync(SnowflakeServiceCommands.Pause(name), cancel).ConfigureAwait(false);
        for (int i = 0; i < PauseSeconds; i++)
        {
            if (await StateAsync(name, cancel).ConfigureAwait(false) == "PAUSED") { return; }
            await _delay(TimeSpan.FromSeconds(1), cancel).ConfigureAwait(false);
        }
        throw sent.Ok ? new TimeoutException("Sharing could not be paused again.") : new InvalidOperationException($"pausing sharing again failed (sc.exe said {sent.ExitCode}).");
    }

    /// <summary>
    /// Waits up to <see cref="PauseSeconds"/> seconds for a service that pauses by itself to show as paused: a program started with the
    /// person's stop kept in its data folder tells Windows it is running and then that it is paused. False when it does not in that time.
    /// </summary>
    public async Task<bool> ShowsPausedAsync(string name, CancellationToken cancel)
    {
        for (int i = 0; i < PauseSeconds; i++)
        {
            if (await StateAsync(name, cancel).ConfigureAwait(false) == "PAUSED") { return true; }
            await _delay(TimeSpan.FromSeconds(1), cancel).ConfigureAwait(false);
        }
        return false;
    }

    /// <summary>
    /// For a proxy that was paused before a change and could not be confirmed after it. Pauses it again if running, otherwise stops it, so
    /// it is never left sharing. True if left paused, false if stopped or gone.
    /// </summary>
    /// <exception cref="TimeoutException">It would not stop.</exception>
    public async Task<bool> HoldPausedAsync(string name, CancellationToken cancel)
    {
        string? state;
        try { state = await StateAsync(name, cancel).ConfigureAwait(false); }
        // Windows would not say: it is told to stop
        catch (Exception e) when (e is InvalidOperationException or TimeoutException) { state = "UNKNOWN"; }
        if (state is null or "STOPPED") { return false; }
        if (state == "PAUSED") { return true; }
        if (state == "RUNNING")
        {
            try { await PauseAgainAsync(name, cancel).ConfigureAwait(false); return true; }
            catch (Exception e) when (e is InvalidOperationException or TimeoutException) { }   // it would not pause: it is stopped
        }
        if (state == "UNKNOWN") { _ = await sc.RunAsync(SnowflakeServiceCommands.Stop(name), cancel).ConfigureAwait(false); }
        await StopAsync(name, cancel).ConfigureAwait(false);
        return false;
    }

    /// <summary>Stops it, then deletes it. A service that is not there is already deleted.</summary>
    public async Task DeleteAsync(string name, CancellationToken cancel)
    {
        await StopAsync(name, cancel).ConfigureAwait(false);
        ScResult r = await sc.RunAsync(SnowflakeServiceCommands.Delete(name), cancel).ConfigureAwait(false);
        // 1072 is a service marked for deletion (something like Services or Event Viewer has it open): it goes when that lets go. Each code
        // counts only when sc.exe printed it.
        if (!r.Ok && !r.Said(NotFound) && !r.Said(MarkedForDeletion)) { throw new InvalidOperationException($"Removing the service {name} failed (sc.exe said {r.ExitCode})."); }
    }

    /// <summary>
    /// <see cref="DeleteAsync"/> for a removal: it ends with the service gone or never to run again. Everyone signed in may start it, so it
    /// is switched off before it is stopped, and stopped again once it is marked for deletion.
    /// </summary>
    /// <param name="name">The service.</param>
    /// <param name="root">The sharing folder.</param>
    /// <param name="ours">Whether the service is Puddle Jumper's (<see cref="StopAndEndAsync"/>).</param>
    /// <param name="backIfItStays">True to have it start as it did before when it stays: where the app may stay too. Otherwise, and where
    /// its program did not close, it stays switched off: a restart of Windows then ends it, and setup tells it by that.</param>
    /// <param name="cancel">Ends the waits.</param>
    /// <exception cref="InvalidOperationException">It would not stop, could not be deleted, or Windows would not say.</exception>
    internal async Task DeleteForGoodAsync(string name, string root, Func<bool> ours, bool backIfItStays, CancellationToken cancel)
    {
        string? was = Config(name, cancel)?.StartType;
        bool switchOff = was is not (null or "disabled");
        try
        {
            if (switchOff) { _ = await sc.RunAsync(SnowflakeServiceCommands.StartType(name, "disabled"), cancel).ConfigureAwait(false); }
            await StopAndEndAsync(name, root, ours, RemovalStopSeconds, cancel).ConfigureAwait(false);
            await DeleteAsync(name, cancel).ConfigureAwait(false);
            await StopAsync(name, cancel).ConfigureAwait(false);   // returns at once when it is gone or stopped
        }
        // also when Windows called the switch-off failed: it may have made it
        catch (Exception e) when (switchOff && backIfItStays && e is not ElevatedNotClosedException)
        {
            try { _ = await sc.RunAsync(SnowflakeServiceCommands.StartType(name, was!), CancellationToken.None).ConfigureAwait(false); }
            catch (Exception) { }   // the failure to tell of is the one above
            throw;
        }
    }
}
