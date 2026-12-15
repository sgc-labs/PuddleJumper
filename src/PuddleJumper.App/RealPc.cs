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

    /// <summary>The elevated helper, started with Windows' permission question, by Set up, Switch sharing on, Update Snowflake, Save, Remove or the lists of countries (<see cref="RefusalFixes.RunWithProgress"/>).</summary>
    ElevatedHelper,

    /// <summary>Who is signed in to Windows (<see cref="RealPc.UserSid"/>), which the helper is told it acts for.</summary>
    UserAccount,

    /// <summary>Starting the installed copy of the program, the "Open the new version" button (<see cref="UpdatedWhileOpen.OpenNew"/>).</summary>
    OpenInstalledCopy,

    /// <summary>The proxy's settings file in the program data folder (<see cref="MainWindow.ReadSettings"/>).</summary>
    SettingsFile,

    /// <summary>The speed limit Windows holds for the proxy (<see cref="MainWindow.ReadSpeedMbit"/>, Windows' management interface).</summary>
    SpeedLimit,

    /// <summary>The Tor services on this PC, read from the registry and Tor's settings before Set up (<see cref="MainWindow.CheckTor"/>).</summary>
    TorServices,

    /// <summary>Which edition of Windows this is, read from the registry as Settings opens (<see cref="RealPc.HomeEdition"/>): Windows Home cannot hold a speed limit (issue #93).</summary>
    WindowsEdition,

    /// <summary>The person's Run entry that starts Puddle Jumper at sign-in, read and written by Settings (<see cref="SignInStart"/>, #95).</summary>
    SignInStart,

    /// <summary>The page Puddle Jumper is downloaded from, opened in the browser by the button "Needs an update" offers (<see cref="MainWindow.OpenDownloadPage"/>).</summary>
    DownloadPage,

    /// <summary>Windows Security, opened by the button "Blocked by your antivirus" offers (<see cref="MainWindow.OpenWindowsSecurity"/>, #82).</summary>
    WindowsSecurity,

    /// <summary>The list of releases on GitHub, the app's one request to the internet, asked a while after each start, about once a day while the app runs, and by About's button (<see cref="ReleaseCheck.NewestAsync"/>, #111).</summary>
    ReleaseFeed,

    /// <summary>The person's choice to check for new versions, read and written by Settings and read before each timed check (<see cref="ReleaseChoice"/>, #111).</summary>
    ReleaseChoice,

    /// <summary>The clipboard, which "Copy" under Past months writes to (<see cref="MainWindow.CopyToClipboard"/>, #22).</summary>
    Clipboard,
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

    /// <summary>What every window a test builds answers for <see cref="UserSid"/>; null in the app (issue #1).</summary>
    internal static Func<string>? TestUserSid { get; set; }

    /// <summary>The account that is signed in to Windows, the one the helper is told it acts for (and the only account it accepts); empty when Windows does not say.</summary>
    internal static string UserSid()
    {
        if (TestUserSid is { } fake) { return fake(); }
        Counts.Reached(RealPcSeam.UserAccount);
        using System.Security.Principal.WindowsIdentity me = System.Security.Principal.WindowsIdentity.GetCurrent();
        return me.User?.Value ?? string.Empty;
    }

    /// <summary>What every window a test builds answers for <see cref="HomeEdition"/>; null in the app (issue #1).</summary>
    internal static Func<bool>? TestHomeEdition { get; set; }

    /// <summary>True on Windows Home, which keeps a speed limit but never applies it (issue #93); false on any other edition and when Windows does not say.</summary>
    internal static bool HomeEdition()
    {
        if (TestHomeEdition is { } fake) { return fake(); }
        Counts.Reached(RealPcSeam.WindowsEdition);
        try
        {
            using Microsoft.Win32.RegistryKey? key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            return Core.WindowsEdition.IsHome(key?.GetValue("EditionID") as string);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException)
        {
            return false;   // not known: the switch stays as it is everywhere else
        }
    }
}
