// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;

namespace Sgc.Core;

/// <summary>
/// The few things done to a Snowflake proxy's service, each with the waiting and the exit codes sorted out: changes through sc.exe, judged by its
/// exit code, and reads from Windows' own service functions, whose answers are numbers and do not change with the PC's language (issue #58).
/// </summary>
public sealed class SnowflakeService(IServiceManager sc, Func<TimeSpan, CancellationToken, Task>? delay = null)
{
    /// <summary>sc.exe's exit code for a service that does not exist.</summary>
    public const int NotFound = 1060;

    /// <summary>sc.exe's exit code for a service that is already marked for deletion.</summary>
    public const int MarkedForDeletion = 1072;

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    /// <summary>The service's state (RUNNING, STOPPED...) or null when there is no such service.</summary>
    /// <exception cref="InvalidOperationException">Windows would not say (for example access denied), or gave a state it does not document.</exception>
    public Task<string?> StateAsync(string name, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        ServiceStatus? status;
        try { status = sc.Status(SnowflakeServiceCommands.CheckedName(name)); }
        catch (Win32Exception e) { throw new InvalidOperationException($"The state of {name} could not be read (Windows said {e.NativeErrorCode}).", e); }
        if (status is null) { return Task.FromResult<string?>(null); }
        return Task.FromResult<string?>(status.StateName ?? throw new InvalidOperationException($"The state of {name} could not be read (Windows gave state {status.State})."));
    }

    /// <summary>The process id of the running service, or 0 when it is not running, not there, or Windows would not say.</summary>
    public Task<int> ProcessIdAsync(string name, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        try { return Task.FromResult(sc.Status(SnowflakeServiceCommands.CheckedName(name))?.ProcessId ?? 0); }
        catch (Win32Exception) { return Task.FromResult(0); }
    }

    /// <summary>
    /// The service's command line and start type, or null when there is no such service or Windows would not say: each caller treats both as a
    /// service it cannot prove is this proxy's, as it did when sc.exe failed.
    /// </summary>
    public ServiceConfig? Config(string name)
    {
        try { return sc.Config(SnowflakeServiceCommands.CheckedName(name)); }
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
