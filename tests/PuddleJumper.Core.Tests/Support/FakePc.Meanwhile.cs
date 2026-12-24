// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>What others do to sharing while an operation runs.</summary>
internal sealed partial class FakePc
{
    /// <summary>Run as the settings file is about to be written.</summary>
    public Action? ConfWriting { get; set; }

    /// <summary>Asked once to read its settings again, the program reads them and starts again: it is up after this many questions.</summary>
    public int? StartsAgainOnReload { get; set; }

    /// <summary>Run as the program is about to be asked to read its settings again.</summary>
    public Action? Asking { get; set; }

    /// <summary>Another program has the port of the sharing program's status page, so nothing answers there.</summary>
    public bool NoPage { get; set; }

    /// <summary>Somebody starts sharing: the program has read the settings that are there, and is up, or paused, after <paramref name="queries"/> questions (never, with 0).</summary>
    public void StartedElsewhere(int queries, string end = "RUNNING")
    {
        TakeConf();
        Settling("START_PENDING", queries, end);
    }
}
