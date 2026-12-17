// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The few things done to a Snowflake proxy's service, each with the waiting and the exit codes sorted out: changes through sc.exe, judged by its
/// exit code, and reads from Windows' own service functions, whose answers are numbers and do not change with the PC's language (issue #58).
/// </summary>
/// <param name="sc">Runs sc.exe and reads the service from Windows.</param>
/// <param name="delay">Waits between looks (the tests pass one that does not wait).</param>
/// <param name="readLimit">How long one read may take; 15 s when not given, as long as sc.exe was given.</param>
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

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private readonly TimeSpan _readLimit = readLimit ?? ReadLimit;

    /// <summary>
    /// Runs one read with a time limit. Windows' service functions block and cannot be cancelled, so a service manager that hangs would otherwise
    /// hold the helper, and its run lock, for good; sc.exe had a 15 s limit and this keeps it (review of issue #58). A read that runs out of time
    /// throws, so the operation fails and undoes what it did; the read left running is watched, so its late error is never an unobserved one.
    /// </summary>
    private T Limited<T>(Func<T> read, string name, CancellationToken cancel) =>
        TimeLimit.TryRun(read, _readLimit, cancel, out T result) ? result
            : throw new InvalidOperationException($"Windows did not answer about {name} within {_readLimit.TotalSeconds:0} seconds.");

    /// <summary>The service's state (RUNNING, STOPPED...) or null when there is no such service.</summary>
    /// <exception cref="InvalidOperationException">Windows would not say (for example access denied), or gave a state it does not document.</exception>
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
        catch (InvalidOperationException) { return Task.FromResult(0); }   // no answer in time: Windows did not say
    }

    /// <summary>
    /// The service's command line and start type, or null when there is no such service or Windows would not say: each caller treats both as a
    /// service it cannot prove is this proxy's, as it did when sc.exe failed.
    /// </summary>
    /// <exception cref="InvalidOperationException">Windows did not answer in time.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled while Windows was answering.</exception>
    public ServiceConfig? Config(string name, CancellationToken cancel = default)
    {
        string checkedName = SnowflakeServiceCommands.CheckedName(name);
        try { return Limited(() => sc.Config(checkedName), name, cancel); }
        catch (Win32Exception) { return null; }
    }

    /// <summary>Runs one sc.exe command and throws when it fails; <paramref name="what"/> is for the log only.</summary>
    public async Task RunAsync(IReadOnlyList<string> args, string what, CancellationToken cancel)
    {
        ScResult r = await sc.RunAsync(args, cancel).ConfigureAwait(false);
        if (!r.Ok) { throw new InvalidOperationException($"{what} failed (sc.exe said {r.ExitCode})."); }
    }

    /// <summary>Stops the service and waits until it has stopped. Windows may refuse a stop while it starts, so it asks up to three times; the proxy waits up to 10 s for its connections to close. A service that is not there counts as stopped.</summary>
    /// <exception cref="InvalidOperationException">It would not stop.</exception>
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
        throw new InvalidOperationException($"Puddle Jumper ({name}) would not stop.");
    }

    /// <summary>
    /// Pauses a running service again after a change that had to stop and start it, and waits until Windows shows it paused. The host keeps a
    /// pause only in memory and the service manager cannot start a service paused, so a paused proxy is started, waited for and then paused.
    /// </summary>
    /// <exception cref="InvalidOperationException">sc.exe refused, or it was not shown paused within <see cref="PauseSeconds"/> seconds.</exception>
    public async Task PauseAgainAsync(string name, CancellationToken cancel)
    {
        await RunAsync(SnowflakeServiceCommands.Pause(name), "pausing sharing again", cancel).ConfigureAwait(false);
        for (int i = 0; i < PauseSeconds; i++)
        {
            if (await StateAsync(name, cancel).ConfigureAwait(false) == "PAUSED") { return; }
            await _delay(TimeSpan.FromSeconds(1), cancel).ConfigureAwait(false);
        }
        throw new InvalidOperationException("Sharing could not be paused again.");
    }

    /// <summary>
    /// For a proxy that was paused when a change began and whose start again could not be confirmed: it is paused again if it is running, and
    /// stopped if it cannot be paused or is in any other state, so it is never left sharing. True when it was left paused, false when stopped
    /// (or gone).
    /// </summary>
    /// <exception cref="InvalidOperationException">It would not stop.</exception>
    public async Task<bool> HoldPausedAsync(string name, CancellationToken cancel)
    {
        string? state;
        try { state = await StateAsync(name, cancel).ConfigureAwait(false); }
        catch (InvalidOperationException) { state = "UNKNOWN"; }   // Windows would not say: it is told to stop
        if (state is null or "STOPPED") { return false; }
        if (state == "PAUSED") { return true; }
        if (state == "RUNNING")
        {
            try { await PauseAgainAsync(name, cancel).ConfigureAwait(false); return true; }
            catch (InvalidOperationException) { }   // it would not pause: it is stopped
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
        // 1072: the service is already marked for deletion (a program such as Services or Event Viewer has it open): it goes when that lets go, and
        // the rest of a removal need not wait for that. Each counts only when sc.exe printed it (sgc-labs/Chappaai#291).
        if (!r.Ok && !r.Said(NotFound) && !r.Said(MarkedForDeletion)) { throw new InvalidOperationException($"Removing the service {name} failed (sc.exe said {r.ExitCode})."); }
    }
}
