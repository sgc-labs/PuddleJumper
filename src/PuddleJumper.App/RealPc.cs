// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>
/// Each place where a window asks the PC a question or changes it. Every real reach is counted: tests must never make one, because the PC's
/// answers change what a window shows.
/// </summary>
internal enum RealPcSeam
{
    /// <summary>Whether the proxy's service exists (<see cref="MainWindow.Probe"/>).</summary>
    ServiceProbe,

    /// <summary>The proxy's own page (<see cref="MainWindow.Read"/>).</summary>
    ProxyRead,

    /// <summary><see cref="MainWindow.RunAction"/>.</summary>
    ServiceAction,

    /// <summary>Whether an upgrade replaced this copy (<see cref="ThisProgram.Check"/>).</summary>
    ProgramCheck,

    /// <summary>The main window's look at the country lists (<see cref="MainWindow.ReadCountsOn"/>).</summary>
    CountsOn,

    /// <summary>
    /// Settings' look at the country lists, the shipped ones and the proxy's (<see cref="SettingsWindow.ReadCountries"/>).
    /// </summary>
    CountryLists,

    /// <summary><see cref="SettingsWindow.StartUninstall"/>.</summary>
    Uninstall,

    /// <summary><see cref="SharingProgramReader"/>.</summary>
    SharingProgram,

    /// <summary>The elevated helper, started through Windows' permission prompt (<see cref="RefusalFixes.RunWithProgress"/>).</summary>
    ElevatedHelper,

    /// <summary>Who is signed in (<see cref="RealPc.UserSid"/>).</summary>
    UserAccount,

    /// <summary><see cref="UpdatedWhileOpen.OpenNew"/>.</summary>
    OpenInstalledCopy,

    /// <summary>The proxy's settings file (<see cref="MainWindow.ReadSettings"/>).</summary>
    SettingsFile,

    /// <summary>The limit Windows holds for the proxy (<see cref="MainWindow.ReadSpeedMbit"/>).</summary>
    SpeedLimit,

    /// <summary>Asked before the first Start (<see cref="MainWindow.CheckTor"/>).</summary>
    TorServices,

    /// <summary><see cref="RealPc.HomeEdition"/>.</summary>
    WindowsEdition,

    /// <summary>The Run entry that Settings reads and writes (<see cref="SignInStart"/>).</summary>
    SignInStart,

    /// <summary>Opened in the browser from "Cannot check sharing" (<see cref="MainWindow.OpenDownloadPage"/>).</summary>
    DownloadPage,

    /// <summary>Opened from "Blocked by your antivirus" (<see cref="MainWindow.OpenWindowsSecurity"/>).</summary>
    WindowsSecurity,

    /// <summary>Windows' own page for a notice about this PC (<see cref="MainWindow.OpenPcSettings"/>).</summary>
    PcSettings,

    /// <summary>GitHub, the only place the app itself asks on the internet (<see cref="ReleaseCheck.NewUpdate"/>).</summary>
    ReleaseFeed,

    /// <summary>Whether to check for new versions (<see cref="ReleaseChoice"/>).</summary>
    ReleaseChoice,

    /// <summary>The theme, and whether the windows stay in front (<see cref="WindowChoice"/>).</summary>
    WindowChoice,

    /// <summary>The last version seen started, and whether the file of the windows' places is kept (<see cref="VersionSeen"/>).</summary>
    VersionSeen,

    /// <summary>Written by "Copy" under Past months (<see cref="ConnectionsWindow.CopyToClipboard"/>).</summary>
    Clipboard,
}

/// <summary>How many times each <see cref="RealPcSeam"/> was reached.</summary>
internal sealed class RealPcCounts
{
    private readonly int[] _counts = new int[Enum.GetValues<RealPcSeam>().Length];

    internal void Reached(RealPcSeam seam) => Interlocked.Increment(ref _counts[(int)seam]);

    internal int Of(RealPcSeam seam) => Volatile.Read(ref _counts[(int)seam]);

    /// <summary>The seams reached at least once.</summary>
    internal IReadOnlyList<(RealPcSeam Seam, int Count)> Reaches() =>
        [.. Enum.GetValues<RealPcSeam>().Select(s => (Seam: s, Count: Of(s))).Where(r => r.Count > 0)];
}

internal static class RealPc
{
    internal static RealPcCounts Counts { get; } = new();

    /// <summary>Null in the app.</summary>
    internal static Func<string>? TestUserSid { get; set; }

    /// <summary>The account the helper is told it acts for, and the only one it accepts; empty when Windows does not say.</summary>
    internal static string UserSid()
    {
        if (TestUserSid is { } fake) { return fake(); }
        Counts.Reached(RealPcSeam.UserAccount);
        using System.Security.Principal.WindowsIdentity me = System.Security.Principal.WindowsIdentity.GetCurrent();
        return me.User?.Value ?? string.Empty;
    }

    /// <summary>Null in the app.</summary>
    internal static Func<bool>? TestHomeEdition { get; set; }

    /// <summary>Windows Home never applies a speed limit that an earlier version made. False when Windows does not say.</summary>
    internal static bool HomeEdition()
    {
        if (TestHomeEdition is { } fake) { return fake(); }
        Counts.Reached(RealPcSeam.WindowsEdition);
        return Core.WindowsEdition.ThisPcIsHome();
    }
}
