// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>What others do to sharing while an operation runs.</summary>
internal sealed partial class FakePc
{
    /// <summary>The accounts Windows knows by name on this PC.</summary>
    public HashSet<string> Accounts { get; } = [];

    /// <inheritdoc />
    public bool KnowsAccount(string sid) => Accounts.Contains(sid);

    /// <summary>Run as the settings file is about to be written.</summary>
    public Action? ConfWriting { get; set; }

    /// <summary>Asked once to read its settings again, the program reads them and starts again: it is up after this many questions.</summary>
    public int? StartsAgainOnReload { get; set; }

    /// <summary>Run as the program is about to be asked to read its settings again.</summary>
    public Action? Asking { get; set; }

    /// <summary>Run once, as the program in use is about to be moved aside for the new one.</summary>
    public Action? ProgramMoving { get; set; }

    private int _unseen;

    private string _becomes = "RUNNING";

    /// <summary>Somebody starts sharing: its program runs, and Windows still says that the service is stopped for <paramref name="queries"/> questions.</summary>
    public void StartedUnseen(int queries, string becomes = "RUNNING", string runsFrom = SnowflakeLayout.ExeName) => (_unseen, _becomes, _runsFrom) = (queries, becomes, runsFrom);

    /// <summary>Run once, as the service has been told to stop.</summary>
    public Action? Stopped { get; set; }

    /// <summary>Run once, as a program that was started is waited for.</summary>
    public Action? WaitedFor { get; set; }

    /// <summary>Somebody starts sharing, and presses Stop after one look at the service.</summary>
    public void StartedThenPaused() => (ServiceState, _pauseQueriesLeft) = ("RUNNING", 2);

    /// <summary>Another program has the port of the sharing program's status page, so nothing answers there.</summary>
    public bool NoPage { get; set; }

    /// <summary>Somebody starts sharing: the program has read the settings that are there, and is up, or paused, after <paramref name="queries"/> questions (never, with 0).</summary>
    public void StartedElsewhere(int queries, string end = "RUNNING")
    {
        TakeConf();
        Settling("START_PENDING", queries, end);
    }
}
