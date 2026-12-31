// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core.Tests;

/// <summary>A sharing program that was taken over: it need not obey a stop.</summary>
internal sealed partial class FakePc
{
    /// <summary>A stop is taken and never carried out, until the program is ended.</summary>
    public bool IgnoresStop { get; set; }

    /// <summary>The program does not even answer a stop, until it is ended: done while sc.exe waits for it.</summary>
    public Action? NoAnswer { get; set; }

    /// <summary>Windows calls the service stopped after a stop that got no answer, though its program runs on.</summary>
    public bool SaysStopped { get; set; }

    /// <summary>For how many looks the program runs on, before it ends by itself: nothing else can end it.</summary>
    public int LivesOn { get; set; }

    /// <summary>Done at each look for what is left.</summary>
    public Action? OnLook { get; set; }

    /// <summary>What is left running cannot be ended.</summary>
    public bool DoesNotClose { get; set; }

    /// <summary>Done as what is left is ended, such as a start by somebody else.</summary>
    public Action? OnEnding { get; set; }

    /// <summary>For each time what is left was to be ended, the number of the service's process that was held, or 0.</summary>
    public List<int> Ended { get; } = [];

    /// <summary>The service is set to share its process with others.</summary>
    public bool SharesProcess { get; set; }

    /// <summary>The service runs in one of Windows' own processes.</summary>
    public bool InSystemProcess { get; set; }

    /// <summary>Whether the process held last may be ended by its number.</summary>
    public bool MayEnd { get; private set; }

    private int _held;

    IServiceProcess? IServiceManager.HoldProcess(Func<int> number, bool mayEnd)
    {
        MayEnd = mayEnd;
        _held = number();
        return null;
    }

    bool IServiceManager.EndLeftOver(string name, string root, IServiceProcess? own)
    {
        Ended.Add(_held);
        OnLook?.Invoke();
        if (DoesNotClose || LivesOn-- > 0) { return false; }
        if (IgnoresStop && ServiceState?.EndsWith("_PENDING", StringComparison.Ordinal) == true) { ServiceState = "STOPPED"; }
        if (NoAnswer is not null) { (NoAnswer, ServiceState) = (null, "STOPPED"); }
        OnEnding?.Invoke();
        return true;
    }
}
