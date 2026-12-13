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

/// <summary>What the person is told after sharing is removed and the app could not be removed for them: a statement, the words, and the label of the button that does the fix, if any.</summary>
internal sealed record UninstallNotice(string Statement, string Text, string? Fix);

/// <summary>
/// Taking Puddle Jumper itself off the PC, after the proxy (issue sgc-labs/Chappaai#193). Since 0.9.0 the app is put there by its setup program (<c>installer\Bundle.wxs</c>,
/// #109), whose entry is the one in Windows' list of installed apps, so removing it is that program's job: the copy of it Windows keeps (WiX's Burn caches it under
/// ProgramData's Package Cache and names it in the entry's <c>BundleCachePath</c>), asked to remove the app. Running Windows Installer on the MSI inside would leave the
/// setup's entry behind. The entry is found by the setup's upgrade code (<c>BundleUpgradeCode</c>, the same in every version), and only an answer of exactly one
/// program, in the Package Cache folder only administrators can change, is used. Anything else, and any copy of the app that is not the installed one, never
/// starts a program: it gets Windows' Installed apps page and the words for what to press.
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

    /// <summary>
    /// What the person is told once the proxy is gone and the list of installed apps has been opened (the app stays open so these words stay). The press itself is
    /// Windows' own, in its own window, so it is said; the list is already open.
    /// </summary>
    internal static readonly UninstallNotice PressUninstall = new("Sharing is removed",
        "Windows' list of installed apps is open: find Puddle Jumper in it and press Uninstall (on Windows 11, press the three dots beside it first).", null);

    /// <summary>What the person is told when the removal could not be started, with the button that opens Windows' list of installed apps.</summary>
    internal static readonly UninstallNotice CouldNotStart = new("Puddle Jumper was not removed",
        "Sharing is removed. Puddle Jumper can be removed from Windows' list of installed apps.", OpenInstalledAppsLabel);

    /// <summary>
    /// What the button would do for this copy of the app, or null when there is no button because this is not the installed copy (an unzipped
    /// download or a build folder has nothing to uninstall).
    /// </summary>
    internal static AppUninstallPlan? PlanForThisCopy() =>
        Plan(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), SetupRegistrations.CachedSetups,
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), File.Exists);

    /// <summary>
    /// The plan for a copy running from <paramref name="appDir"/>; <paramref name="cachedSetups"/> gives the setup programs Windows keeps for the entries with an upgrade code,
    /// <paramref name="programData"/> is the ProgramData folder and <paramref name="exists"/> says whether a file is there.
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
    /// True for a program in Burn's Package Cache (<c>ProgramData\Package Cache\&lt;entry&gt;\&lt;name&gt;.exe</c>), a folder only administrators can change: the one
    /// place a setup program the app starts to remove it may be (that program's elevated part runs as an administrator).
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

    /// <summary>What starts the removal: the setup program Windows keeps, asked to remove the app, with the person's own rights (its engine asks Windows' permission).</summary>
    internal static ProcessStartInfo SetupRemoval(string setupPath, string programData)
    {
        if (!IsCachedSetup(setupPath, programData)) { throw new ArgumentException("Not the setup program Windows keeps.", nameof(setupPath)); }
        // Started with this copy's rights (the person's own, unless it could not start again without administrator rights and said so), never "runas":
        // WiX's engine asks Windows' permission itself, for its own elevated part only, when the removal is applied, so in the normal case the setup's
        // window (a .NET Framework program) runs as the person and nothing the person's account sets (the variables in HKCU\Environment, a profiler
        // among them) reaches a .NET program running as an administrator. A "no" to that question is told by the setup's own page, which a passive run
        // keeps open (sgc-shared's SetupApplication); a start Windows itself refuses is Failed. "/passive" is the setup window's progress with nothing to
        // answer: the person has said yes to this app's question, so the setup's own "Remove Puddle Jumper?" is not asked again (the family's setup window goes
        // straight to its work). "/norestart": the setup never restarts the PC by itself. The app ends at once after starting this, so its own files are not held,
        // and the setup carries on after it; a cancelled removal leaves the app installed for the person to open again.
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
        // ERROR_CANCELLED (1223) does not come from here: the setup is started without "runas", and a no to the permission question its engine asks later is said
        // by the setup's own page. Should Windows refuse the start anyway, it is a failure like any other, with the button to Windows' list of installed apps.
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return UninstallStart.Failed;
        }
    }

    /// <summary>Reads Windows' list of installed apps for the setup's own entries.</summary>
    private static class SetupRegistrations
    {
        private const string Uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        private const int MostEntries = 8;   // one is expected; more means something is wrong, and that is read as "not sure"

        /// <summary>
        /// The <c>BundleCachePath</c> of every entry, for everyone on the PC (Burn writes a per-machine setup's entry in HKLM), whose <c>BundleUpgradeCode</c> holds
        /// <paramref name="upgradeCode"/>; both registry views are read, as a 64-bit and a 32-bit setup write to different ones.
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
                    if (found.Count > MostEntries) { return found; }
                }
            }
            return found;
        }
    }
}
