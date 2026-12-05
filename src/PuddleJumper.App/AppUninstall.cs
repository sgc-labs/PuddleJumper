// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace PuddleJumper.App;

/// <summary>How Puddle Jumper will take itself off this PC once the proxy is gone.</summary>
internal enum UninstallKind
{
    /// <summary>Windows Installer is asked to remove this app's own package, by the package's code.</summary>
    Package,

    /// <summary>The package could not be found for certain: Windows' Installed apps page is opened and the person presses Uninstall.</summary>
    InstalledAppsPage,
}

/// <summary>What the button that removes the proxy and the app will do (<paramref name="ProductCode"/> is set only for <see cref="UninstallKind.Package"/>).</summary>
internal sealed record AppUninstallPlan(UninstallKind Kind, string? ProductCode);

/// <summary>What starting the removal of the app came to.</summary>
internal enum UninstallStart
{
    /// <summary>Windows Installer was started for the app's package; it carries on after this program ends.</summary>
    Started,

    /// <summary>The person said no to Windows' permission question, so nothing was started.</summary>
    Declined,

    /// <summary>Windows' Installed apps page was opened; the person presses Uninstall there.</summary>
    OpenedInstalledApps,

    /// <summary>Nothing could be started.</summary>
    Failed,
}

/// <summary>
/// Taking Puddle Jumper itself off the PC, after the proxy (issue sgc-labs/Chappaai#193). The app was put there by its MSI (<c>docs\packaging-puddle-jumper.md</c>),
/// so removing it is Windows Installer's job: <c>msiexec /x</c> with the package's product code. The code is not kept anywhere the app can read
/// by name, so it is asked of Windows Installer through the package's upgrade code (which the packing tool checks against the MSI), and only an
/// answer of exactly one well-formed code is used. Anything else, and any copy of the app that is not the installed one, never reaches
/// <c>msiexec</c>: it gets Windows' Installed apps page and the words for what to press.
/// </summary>
internal static partial class AppUninstall
{
    /// <summary>The package's upgrade code, the same in every version of the package (read from the 0.9.0 MSI; <c>PjPack</c> fails a pack whose MSI differs).</summary>
    internal const string UpgradeCode = "{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}";

    /// <summary>Windows' own page for removing apps (Installed apps on Windows 11, Apps and features on Windows 10).</summary>
    internal const string InstalledAppsAddress = "ms-settings:appsfeatures";

    /// <summary>The label of the button that goes ahead.</summary>
    internal const string YesLabel = "Remove Puddle Jumper";

    /// <summary>The label of the button that changes nothing.</summary>
    internal const string NoLabel = "Keep it";

    /// <summary>What the person is told once the proxy is gone and the list of installed apps has been opened (the app stays open so these words stay).</summary>
    internal const string PressUninstall = "Sharing is removed. Windows' list of installed apps is open: find Puddle Jumper in it and press Uninstall (on Windows 11, press the three dots beside it first), then follow what Windows asks.";

    /// <summary>What the person is told when they did not give Windows permission to remove the app.</summary>
    internal const string Declined = "Sharing is removed, but Puddle Jumper was not, because permission was not given. To remove it, open Windows' list of installed apps (Settings, then Apps), find Puddle Jumper and press Uninstall.";

    /// <summary>What the person is told when nothing could be started.</summary>
    internal const string CouldNotStart = "Sharing is removed, but Puddle Jumper could not start removing itself. To remove it, open Windows' list of installed apps (Settings, then Apps), find Puddle Jumper and press Uninstall.";

    [GeneratedRegex(@"^\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CodeShape();

    /// <summary>True for a product code as Windows writes it: braces round a 36-character GUID, nothing else.</summary>
    internal static bool IsProductCode(string? text) => text is not null && CodeShape().IsMatch(text);

    /// <summary>
    /// What the button would do for this copy of the app, or null when there is no button because this is not the installed copy (an unzipped
    /// download or a build folder has nothing to uninstall).
    /// </summary>
    internal static AppUninstallPlan? PlanForThisCopy() =>
        Plan(AppContext.BaseDirectory, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), WindowsProducts.Related);

    /// <summary>The plan for a copy running from <paramref name="appDir"/>; <paramref name="related"/> gives the codes of the installed packages with an upgrade code.</summary>
    internal static AppUninstallPlan? Plan(string appDir, string programFiles, Func<string, IReadOnlyList<string>> related)
    {
        ArgumentNullException.ThrowIfNull(related);
        if (!IsInstalledCopy(appDir, programFiles)) { return null; }
        IReadOnlyList<string> codes;
        try { codes = related(UpgradeCode); }
        catch (Exception e) when (e is Win32Exception or DllNotFoundException or EntryPointNotFoundException or ArgumentException or InvalidOperationException)
        {
            return new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);   // not "no such package": Windows could not be asked
        }
        return codes is [{ } only] && IsProductCode(only)
            ? new AppUninstallPlan(UninstallKind.Package, only)
            : new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);   // none, several or a strange answer: nothing is guessed at
    }

    /// <summary>True when <paramref name="appDir"/> is the folder the installer puts the app in (<c>Program Files\PuddleJumper\current</c>).</summary>
    internal static bool IsInstalledCopy(string appDir, string programFiles)
    {
        if (string.IsNullOrEmpty(appDir) || string.IsNullOrEmpty(programFiles) || !Path.IsPathFullyQualified(appDir) || !Path.IsPathFullyQualified(programFiles)) { return false; }
        string installed = Path.Combine(programFiles, RefusalFixes.InstallFolderName, "current");
        return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(appDir)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(installed)), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>What starts the removal of a package: Windows' installer program, by its full path, asked to remove that one package, with Windows' permission question.</summary>
    internal static ProcessStartInfo PackageRemoval(string productCode, string systemDirectory)
    {
        if (!IsProductCode(productCode)) { throw new ArgumentException("Not a product code.", nameof(productCode)); }
        // "runas" is Windows' permission question: removing a package for everyone needs it, and the app itself never runs as an administrator.
        // "/passive" is Windows Installer's progress bar with nothing to answer: the person has already said yes twice (this app's question and
        // Windows' permission), so the installer's own "Are you sure you want to uninstall this product?" is not asked a third time. It is not
        // the silent switch: the elevation is the same, and the progress bar stays so the person sees it working. With the progress-only window the "files in use"
        // question is not asked either, and Cancel is hidden (seen in a VM: #25); the app ends at once after starting this, so its own files are
        // not held. "/norestart" means Windows Installer never restarts the PC by itself: a result of 3010 (restart needed)
        // is left for Windows to say. The app does not wait for the installer, so it never sees an exit code (3010 or 1602, cancelled): the
        // installer carries on after the app has ended, and a cancelled removal leaves the app installed for the person to open again.
        return new ProcessStartInfo(Path.Combine(systemDirectory, "msiexec.exe"), "/x " + productCode + " /passive /norestart") { UseShellExecute = true, Verb = "runas" };
    }

    /// <summary>Starts what the plan says. <paramref name="start"/> is <see cref="Process.Start(ProcessStartInfo)"/> outside the tests.</summary>
    internal static UninstallStart Start(AppUninstallPlan plan, string systemDirectory, Func<ProcessStartInfo, Process?> start)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(start);
        bool package = plan.Kind == UninstallKind.Package && IsProductCode(plan.ProductCode);
        ProcessStartInfo info = package ? PackageRemoval(plan.ProductCode!, systemDirectory) : new ProcessStartInfo(InstalledAppsAddress) { UseShellExecute = true };
        try
        {
            using Process? started = start(info);
            if (started is null && package) { return UninstallStart.Failed; }   // a page opened by Windows' shell may give no process, the installer always does
            return package ? UninstallStart.Started : UninstallStart.OpenedInstalledApps;
        }
        catch (Win32Exception e) when (package && e.NativeErrorCode == 1223)
        {
            return UninstallStart.Declined;   // ERROR_CANCELLED: the permission question was answered no
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            return UninstallStart.Failed;
        }
    }

    /// <summary>The question asked before anything goes: what is removed, who it affects, and what Windows asks.</summary>
    internal static string Question(AppUninstallPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        const string what = "Puddle Jumper stops sharing, anyone it is helping is disconnected, and its files and its totals are deleted. If the Chappa'ai app set up the sharing, it is removed for Chappa'ai too.";
        return plan.Kind == UninstallKind.Package
            ? $"Remove Puddle Jumper from this PC? {what} Then Puddle Jumper closes and Windows removes it. Windows asks for your permission for each of the two steps. You can install it and set it up again later."
            : $"Remove Puddle Jumper from this PC? {what} Then Windows' list of installed apps opens, and you press Uninstall beside Puddle Jumper there. Windows asks for your permission for each step. You can install it and set it up again later.";
    }

    /// <summary>Asks Windows Installer which installed packages have this upgrade code.</summary>
    private static class WindowsProducts
    {
        private const int NoMoreItems = 259;
        private const int MostCodes = 8;   // one is expected; several means something is wrong, and that is read as "not sure"

        internal static List<string> Related(string upgradeCode)
        {
            List<string> found = [];
            for (int index = 0; index < MostCodes; index++)
            {
                char[] code = new char[39];   // "{", 36 characters, "}" and the end of the text
                int result = NativeMethods.MsiEnumRelatedProductsW(upgradeCode, 0, index, code);
                if (result == NoMoreItems) { break; }
                if (result != 0) { throw new Win32Exception(result); }
                int end = Array.IndexOf(code, '\0');
                found.Add(new string(code, 0, end >= 0 ? end : code.Length));
            }
            return found;
        }

        private static class NativeMethods
        {
            [DllImport("msi.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
            [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
            internal static extern int MsiEnumRelatedProductsW(string upgradeCode, int reserved, int index, [Out] char[] productCode);
        }
    }
}
