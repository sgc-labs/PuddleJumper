// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;

namespace PuddleJumper.Core.Tests;

/// <summary>Windows Firewall's home network blocks, in memory: the program each rule is for, by name, and what was asked.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "It throws what Windows Firewall's COM interface throws, so the code under test meets the real failure.")]
internal sealed class FakeHomeNetworkBlocks : IHomeNetworkBlocks
{
    public Dictionary<string, string> Rules { get; } = [];

    public List<string> Log { get; } = [];

    /// <summary>Making a rule fails, after it is half-made (the rule is there).</summary>
    public bool FailCreate { get; set; }

    /// <summary>Windows Firewall's service does not answer: every call throws as the real one does.</summary>
    public bool NotAnswering { get; set; }

    public string? Find(string name)
    {
        Log.Add("block find");
        Answer();
        return Rules.GetValueOrDefault(name);
    }

    public void Create(string name, string exePath)
    {
        Log.Add("block create");
        Answer();
        if (!Rules.TryAdd(name, exePath)) { throw new InvalidOperationException("exists"); }
        if (FailCreate) { throw new COMException("half made", unchecked((int)0x80004005)); }
    }

    /// <summary>Removing a rule is refused (as late-bound COM gives E_ACCESSDENIED), while looking still works.</summary>
    public bool RemoveRefused { get; set; }

    public void Remove(string name)
    {
        Log.Add("block remove");
        Answer();
        if (RemoveRefused) { throw new UnauthorizedAccessException("Access is denied."); }
        _ = Rules.Remove(name);
    }

    private void Answer()
    {
        if (NotAnswering) { throw new COMException("There are no more endpoints available from the endpoint mapper.", unchecked((int)0x800706D9)); }
    }
}
