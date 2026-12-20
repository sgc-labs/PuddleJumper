// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace PuddleJumper.App;

/// <summary>How Puddle Jumper will take itself off this PC once the proxy is gone.</summary>
internal enum UninstallKind
{
    /// <summary>Windows Installer is asked to remove this app's own package, by the package's code.</summary>
    Package,

    /// <summary>The package could not be found for certain: Windows' Installed apps page is opened and the person presses Uninstall.</summary>
    InstalledAppsPage,
}

/// <summary>What the button that removes the proxy and the app will do (<paramref name="SetupPath"/>, the app's own setup program as Windows keeps it, is set only for <see cref="UninstallKind.Package"/>).</summary>
internal sealed record AppUninstallPlan(UninstallKind Kind, string? SetupPath);

/// <summary>What starting the removal of the app came to.</summary>
internal enum UninstallStart
{
    /// <summary>Windows Installer was started for the app's package; it carries on after this program ends.</summary>
    Started,

    /// <summary>Windows' Installed apps page was opened; the person presses Uninstall there.</summary>
    OpenedInstalledApps,

    /// <summary>Nothing could be started.</summary>
    Failed,
}

/// <summary>Shown when sharing is removed but the app could not remove itself. Fix is the label of the button that fixes it, or null.</summary>
internal sealed record UninstallNotice(string Statement, string Text, string? Fix);

/// <summary>
/// Removes Puddle Jumper itself after the proxy by asking the setup program's cached copy to uninstall it.
/// Only a single match in the admin-only Package Cache is started. Anything else opens Windows' Installed apps page.
/// More: docs/csharp-design-notes.md, "Uninstalling through the setup".
/// </summary>
internal static partial class AppUninstall
{
    /// <summary>The setup program's upgrade code, the same in every version (<c>installer\Bundle.wxs</c>; PjSetupWordingTests holds the two together).</summary>
    internal const string BundleUpgradeCode = "{52886EC8-B836-4757-A111-2FD85949E850}";

    /// <summary>Windows' own page for removing apps (Installed apps on Windows 11, Apps and features on Windows 10).</summary>
    internal const string InstalledAppsAddress = "ms-settings:appsfeatures";

    /// <summary>The label of the button that goes ahead.</summary>
    internal const string YesLabel = "Remove Puddle Jumper";

    /// <summary>The label of the button that changes nothing.</summary>
    internal const string NoLabel = "Keep it";

    /// <summary>The button that opens Windows' list of installed apps (<see cref="InstalledAppsAddress"/>).</summary>
    internal const string OpenInstalledAppsLabel = "Open installed apps";

    /// <summary>Shown after the Installed apps page opens. The person presses Uninstall in Windows' own window, so the app stays open to show these words.</summary>
    internal static readonly UninstallNotice PressUninstall = new("Sharing is removed",
        "Windows' list of installed apps is open: find Puddle Jumper in it and press Uninstall (on Windows 11, press the three dots beside it first).", null);

    /// <summary>What the person is told when the setup program's removal could not be started, with the button that opens Windows' list of installed apps.</summary>
    internal static readonly UninstallNotice CouldNotStart = new("Puddle Jumper was not removed",
        "Sharing is removed, but removing the app did not start. Press Open installed apps, then Uninstall beside Puddle Jumper (on Windows 11, under its three dots).", OpenInstalledAppsLabel);

    /// <summary>What the person is told when Windows' list of installed apps itself did not open: no button, since that list is what failed, so the line names the way there by Start's search.</summary>
    internal static readonly UninstallNotice ListDidNotOpen = new("Puddle Jumper was not removed",
        "Sharing is removed, but Windows' list of installed apps did not open. Open Start, type Add or remove programs, then find Puddle Jumper and press Uninstall (on Windows 11, under its three dots).", null);

    /// <summary>Every notice shown after the removal, for the tests that hold them to the wording rules.</summary>
    internal static IReadOnlyList<UninstallNotice> AllNotices { get; } = [PressUninstall, CouldNotStart, ListDidNotOpen];

    /// <summary>What the button does for this copy, or null when this is not the installed copy (an unzipped download or a build folder has nothing to uninstall).</summary>
    internal static AppUninstallPlan? PlanForThisCopy() =>
        Plan(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), SetupRegistrations.CachedSetups,
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), File.Exists);

    /// <summary>
    /// The plan for a copy running from <paramref name="appDir"/>. <paramref name="cachedSetups"/> gives the setup programs
    /// Windows keeps for the entries with an upgrade code, <paramref name="programData"/> is the ProgramData folder,
    /// and <paramref name="exists"/> says whether a file is there.
    /// </summary>
    internal static AppUninstallPlan? Plan(string appDir, string programFiles, Func<string, IReadOnlyList<string>> cachedSetups, string programData, Func<string, bool> exists)
    {
        ArgumentNullException.ThrowIfNull(cachedSetups);
        ArgumentNullException.ThrowIfNull(exists);
        if (!IsInstalledCopy(appDir, programFiles)) { return null; }
        IReadOnlyList<string> setups;
        try { setups = cachedSetups(BundleUpgradeCode); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException or InvalidOperationException)
        {
            return new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);   // not "no such program": Windows could not be asked
        }
        return setups is [{ } only] && IsCachedSetup(only, programData) && exists(only)
            ? new AppUninstallPlan(UninstallKind.Package, only)
            : new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);   // none, several or a strange answer: nothing is guessed at
    }

    /// <summary>
    /// True for an .exe directly inside one entry folder of ProgramData\Package Cache. Only administrators can change that folder,
    /// and it is the only place we start a setup from, because the setup's elevated part runs as an administrator.
    /// </summary>
    internal static bool IsCachedSetup(string? path, string programData)
    {
        if (string.IsNullOrEmpty(path) || string.IsNullOrEmpty(programData) || !Path.IsPathFullyQualified(path) || !Path.IsPathFullyQualified(programData)) { return false; }
        if (path.IndexOfAny(['"', '\0']) >= 0 || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { return false; }
        string full = Path.GetFullPath(path);
        if (!string.Equals(full, path, StringComparison.OrdinalIgnoreCase)) { return false; }   // no ".." and no short names: the path is what it says
        string cache = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(programData, "Package Cache"))) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(cache, StringComparison.OrdinalIgnoreCase)) { return false; }
        return full[cache.Length..].Split(Path.DirectorySeparatorChar) is [{ Length: > 0 }, { Length: > 4 }];   // one entry folder, then the program
    }

    /// <summary>True when <paramref name="appDir"/> is the folder the installer puts the app in (<c>Program Files\PuddleJumper\current</c>).</summary>
    internal static bool IsInstalledCopy(string appDir, string programFiles)
    {
        if (string.IsNullOrEmpty(appDir) || string.IsNullOrEmpty(programFiles) || !Path.IsPathFullyQualified(appDir) || !Path.IsPathFullyQualified(programFiles)) { return false; }
        string installed = Path.Combine(programFiles, RefusalFixes.InstallFolderName, "current");
        return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(installed)), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Starts the cached setup with /uninstall, with the person's own rights. The setup's engine asks for elevation itself.</summary>
    internal static ProcessStartInfo SetupRemoval(string setupPath, string programData)
    {
        if (!IsCachedSetup(setupPath, programData)) { throw new ArgumentException("Not the setup program Windows keeps.", nameof(setupPath)); }
        // Starts with this copy's rights (the person's own, unless it said it cannot start again without administrator rights), never "runas":
        // WiX's engine asks Windows for elevation itself, only for its elevated part. So the setup's .NET window runs as the person, and
        // settings from their account (HKCU\Environment variables, such as a profiler) never reach a .NET program running as an administrator.
        // A "no" to Windows' question shows on the setup's own page, which a passive run keeps open; a start Windows refuses is Failed.
        // "/passive": the person already said yes here, so the setup does not ask again. "/norestart": the setup never restarts the PC.
        // The app exits right after starting this so its own files are not held, and the setup carries on.
        // A cancelled removal leaves the app installed.
        return new ProcessStartInfo(setupPath, "/uninstall /passive /norestart") { UseShellExecute = true };
    }

    /// <summary>Starts what the plan says. <paramref name="start"/> is <see cref="Process.Start(ProcessStartInfo)"/> outside the tests.</summary>
    internal static UninstallStart Start(AppUninstallPlan plan, string programData, Func<ProcessStartInfo, Process?> start)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(start);
        bool setup = plan.Kind == UninstallKind.Package && IsCachedSetup(plan.SetupPath, programData);
        ProcessStartInfo info = setup ? SetupRemoval(plan.SetupPath!, programData) : new ProcessStartInfo(InstalledAppsAddress) { UseShellExecute = true };
        try
        {
            using Process? started = start(info);
            if (started is null && setup) { return UninstallStart.Failed; }   // a page opened by Windows' shell may give no process, a program always does
            return setup ? UninstallStart.Started : UninstallStart.OpenedInstalledApps;
        }
        // No ERROR_CANCELLED (1223) here: the setup starts without "runas", and its own page reports a refused elevation.
        // Any start Windows refuses is Failed, which offers the Installed apps button.
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return UninstallStart.Failed;
        }
    }

    /// <summary>Reads Windows' list of installed apps for the setup's own entries.</summary>
    private static class SetupRegistrations
    {
        private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        private const int MaxEntries = 8;   // one is expected; more means something is wrong, and that is read as "not sure"

        /// <summary>
        /// The <c>BundleCachePath</c> of every entry whose <c>BundleUpgradeCode</c> holds <paramref name="upgradeCode"/>.
        /// Burn writes a per-machine setup's entry in HKLM, so this covers everyone on the PC.
        /// Reads both registry views, because 64-bit and 32-bit setups write to different ones.
        /// </summary>
        internal static List<string> CachedSetups(string upgradeCode)
        {
            List<string> found = [];
            foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using RegistryKey root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using RegistryKey? list = root.OpenSubKey(Uninstall);
                if (list is null) { continue; }
                foreach (string name in list.GetSubKeyNames())
                {
                    using RegistryKey? entry = list.OpenSubKey(name);
                    object? codes = entry?.GetValue("BundleUpgradeCode");
                    bool ours = codes switch
                    {
                        string[] many => many.Contains(upgradeCode, StringComparer.OrdinalIgnoreCase),
                        string one => string.Equals(one, upgradeCode, StringComparison.OrdinalIgnoreCase),
                        _ => false,
                    };
                    if (ours && entry!.GetValue("BundleCachePath") is string path && !found.Contains(path, StringComparer.OrdinalIgnoreCase)) { found.Add(path); }
                    if (found.Count > MaxEntries) { return found; }
                }
            }
            return found;
        }
    }
}
