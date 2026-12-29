// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text;

namespace PuddleJumper.Core.Tests;

/// <summary>The PC's power went.</summary>
internal sealed class PowerCut : Exception;

/// <summary>What was done on the fake PC, in order. The power can go before any one of these: nothing after it is done, an undo's doings included.</summary>
internal sealed class ActionLog : List<string>
{
    /// <summary>How many more things are done before the power goes, or null for never.</summary>
    public int? PowerGoesAfter { get; set; }

    /// <summary>Whether it went.</summary>
    public bool PowerWent { get; set; }

    /// <summary>Notes what is about to be done.</summary>
    public new void Add(string what)
    {
        if (PowerWent || PowerGoesAfter == 0)
        {
            PowerWent = true;
            throw new PowerCut();
        }
        if (PowerGoesAfter is { } left) { PowerGoesAfter = left - 1; }
        base.Add(what);
    }
}

/// <summary>The PC started again after its power went.</summary>
internal sealed partial class FakePc
{
    /// <summary>Windows starts the service when it is one that starts by itself, and the program shares, waits or gives up by what it finds, as the real one does.</summary>
    public void PowerBack()
    {
        (Log.PowerGoesAfter, Log.PowerWent, IgnoresStop, DoesNotClose) = (null, false, false, false);   // what ran is gone
        if (ServiceState is null) { return; }
        ServiceState = "STOPPED";
        (_stopQueriesLeft, _pauseQueriesLeft, _unseen, _runsFrom) = (0, 0, 0, SnowflakeLayout.ExeName);
        if (StartType != "delayed-auto" || ProgramInUse is null || RefusesItsSettings()) { return; }
        if (Folder?.GetValueOrDefault(SnowflakeLayout.ConfName) is not { } conf || !SnowflakeConf.TryParse(Encoding.ASCII.GetString(conf), out SnowflakeSettings? settings, out _) || !settings!.Enabled) { return; }
        ServiceState = StateOnStart();
        TakeConf();
    }
}
