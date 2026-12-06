// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>
/// The places where a window asks the PC it runs on a question (or changes it) when nothing else has been set to answer: every one counts here when it
/// is reached for real. The app reaches each as often as it needs; a test never should, because what the PC answers changes what a window says (issue #1).
/// The tests' start-up gives each place a stand-in (TestInit), and the end of the test run fails if any count is above zero.
/// </summary>
internal enum RealPcSeam
{
    /// <summary>Whether the proxy's Windows service exists (<see cref="MainWindow.Probe"/>).</summary>
    ServiceProbe,

    /// <summary>The proxy's own page (<see cref="MainWindow.Read"/>).</summary>
    ProxyRead,

    /// <summary>Starting, pausing or continuing the proxy's service (<see cref="MainWindow.RunAction"/>).</summary>
    ServiceAction,

    /// <summary>Whether this copy of the program was replaced by an upgrade (<see cref="ThisProgram.Check"/>).</summary>
    ProgramCheck,

    /// <summary>The main window's look at the proxy's lists of countries (<see cref="MainWindow.ReadCountsOn"/>).</summary>
    CountsOn,

    /// <summary>Settings' look at the lists of countries, the shipped ones and the proxy's (<see cref="SettingsWindow.ReadCountries"/>).</summary>
    CountryLists,

    /// <summary>Settings starting the removal of Puddle Jumper (<see cref="SettingsWindow.StartUninstall"/>).</summary>
    Uninstall,

    /// <summary>The sharing program installed here (<see cref="SharingProgramReader"/>).</summary>
    SharingProgram,
}

/// <summary>How many times each <see cref="RealPcSeam"/> was reached; one instance counts for the whole program (<see cref="RealPc"/>).</summary>
internal sealed class RealPcCounts
{
    private readonly int[] _counts = new int[Enum.GetValues<RealPcSeam>().Length];

    /// <summary>Counts one reach of <paramref name="seam"/>.</summary>
    internal void Reached(RealPcSeam seam) => Interlocked.Increment(ref _counts[(int)seam]);

    /// <summary>How many times <paramref name="seam"/> was reached.</summary>
    internal int Of(RealPcSeam seam) => Volatile.Read(ref _counts[(int)seam]);

    /// <summary>The seams reached at least once, each with its count; empty when none was.</summary>
    internal IReadOnlyList<(RealPcSeam Seam, int Count)> Reaches() =>
        [.. Enum.GetValues<RealPcSeam>().Select(s => (Seam: s, Count: Of(s))).Where(r => r.Count > 0)];
}

/// <summary>The program's one set of counts.</summary>
internal static class RealPc
{
    internal static RealPcCounts Counts { get; } = new();
}
