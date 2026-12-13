// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// The button that goes with a refusal for a folder the person can change (an unzipped download, a per-user folder, a build folder): the
/// installed copy of Puddle Jumper when there is one on this PC, otherwise the page the installer is downloaded from (issue sgc-labs/Chappaai#186). The layout is the
/// installer's (<c>installer\Package.wxs</c>, <c>docs\packaging-puddle-jumper.md</c>): the app sits in <c>Program Files\PuddleJumper\current\</c>, and the
/// Start menu entry runs it there.
/// </summary>
internal static class RefusalFixes
{
    /// <summary>The folder the installer makes in Program Files.</summary>
    internal const string InstallFolderName = "PuddleJumper";

    /// <summary>The app, inside that folder, as the installer lays it out (the Start menu entry runs it).</summary>
    internal const string InstalledApp = @"current\PuddleJumper.App.exe";

    /// <summary>Where the installer is downloaded from: the releases of the project's own page (the same place the About window's source link goes).</summary>
    internal const string DownloadPage = AboutWindow.SourceOnline + "/releases";

    /// <summary>What the person is told when the installed copy could not be started.</summary>
    internal const string CouldNotOpen = "Puddle Jumper could not open the installed copy. Open it from the Start menu instead.";

    /// <summary>
    /// Runs one operation in the helper behind the progress window, with the button for a refusal's fix (the one way every button in the app that
    /// needs the helper goes about it).
    /// </summary>
    internal static Task<ElevatedOutcome> RunWithProgress(Window owner, string helper, string operation, IReadOnlyDictionary<string, JsonElement> args, CancellationToken cancel)
    {
        if (TestRun is { } fake) { return fake(operation, args); }
        RealPc.Counts.Reached(RealPcSeam.ElevatedHelper);   // the real one asks Windows for permission and starts the helper: a test never gets here (issue #1)
        return ElevatedFlow.RunAsync(owner, (progress, c) => ElevatedLauncher.RunAsync(helper, operation, args, new RunAsHelperStarter(KeepsSupportLog(args)), progress, c, findFix: Find, installAgain: InstallAgain), cancel, MainWindow.AppName, Apply);
    }

    /// <summary>What every run of the helper a test starts does instead of starting it, unless the window's own button is swapped; null in the app (issue #1).</summary>
    internal static Func<string, IReadOnlyDictionary<string, JsonElement>, Task<ElevatedOutcome>>? TestRun { get; set; }

    /// <summary>The button that goes with a refusal only installing Puddle Jumper again fixes (a file that comes with it is missing or changed): the page the installer is downloaded from (sgc-labs/Chappaai#250).</summary>
    internal static ElevatedFix InstallAgain { get; } = new(ElevatedFixKind.GetInstaller, DownloadPage);

    /// <summary>
    /// Whether the helper may write its support log for a run (issue sgc-labs/Chappaai#202): not when the person keeps no logs, which is what the proxy's settings
    /// file says now, or what the run itself changes it to. Said to the helper on its command line, so it writes nothing from its first moment.
    /// </summary>
    internal static bool KeepsSupportLog(IReadOnlyDictionary<string, JsonElement> args) =>
        SnowflakeLogChoice.KeepsSupportLog(args, SnowflakeLogChoice.Keeping(SnowflakeProxy.ConfPath));

    /// <summary>The fix for a refused copy, looking in this PC's Program Files and checking the install as the launcher does. Runs off the window's thread.</summary>
    internal static ElevatedFix? Find(string refusedHelper) =>
        Find(refusedHelper, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AdminOnly.CheckInstall);

    /// <summary>
    /// The installed copy when there is one that is not the copy that was refused and whose whole folder is one only administrators can change
    /// (<paramref name="check"/>, which gives a reason or null), otherwise the download page.
    /// </summary>
    /// <param name="refusedHelper">The program the launcher refused to start.</param>
    /// <param name="programFiles">The folder the installer puts the app's folder in.</param>
    /// <param name="check">The folder check (<see cref="AdminOnly.CheckInstall"/> outside the tests), given the installed app.</param>
    internal static ElevatedFix? Find(string refusedHelper, string programFiles, Func<string, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);
        ElevatedFix download = new(ElevatedFixKind.GetInstaller, DownloadPage);
        if (string.IsNullOrEmpty(programFiles) || !Path.IsPathFullyQualified(programFiles) || !Path.IsPathFullyQualified(refusedHelper)) { return download; }
        try
        {
            string root = Path.Combine(programFiles, InstallFolderName);
            string app = Path.Combine(root, InstalledApp);
            string helper = Path.Combine(root, "current", Path.GetFileName(refusedHelper));   // the same program, as the installer lays it out
            bool isThisCopy = string.Equals(Path.GetFullPath(helper), Path.GetFullPath(refusedHelper), StringComparison.OrdinalIgnoreCase);   // an installed copy that was itself refused is no help
            bool usable = !isThisCopy && File.Exists(app) && File.Exists(helper) && check(app) is null;
            return usable ? new ElevatedFix(ElevatedFixKind.OpenInstalledCopy, app) : download;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return download;   // a folder that cannot be looked at is not an installed copy
        }
    }

    /// <summary>What the fix's button does, in the real app (the installed copy replaces this one; the download page opens in the browser).</summary>
    internal static void Apply(ElevatedFix fix) => Apply(fix, App.HandOver, AsThePerson.Start);

    /// <summary>What the fix's button does; <paramref name="handOver"/> starts the installed copy and ends this one, <paramref name="start"/> opens an address.</summary>
    internal static void Apply(ElevatedFix fix, Func<string, bool> handOver, Func<ProcessStartInfo, Process?> start)
    {
        ArgumentNullException.ThrowIfNull(fix);
        ArgumentNullException.ThrowIfNull(handOver);
        ArgumentNullException.ThrowIfNull(start);
        if (fix.Kind == ElevatedFixKind.OpenInstalledCopy)
        {
            _ = handOver(fix.Target);
            return;
        }
        try { using Process? _ = start(new ProcessStartInfo(fix.Target) { UseShellExecute = true }); }   // the handle is let go at once: the browser carries on without it
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { /* no browser to open it in: the page's address is on the About window */ }
    }

    /// <summary>
    /// Starts the installed copy as the person (never with administrator rights, even from a copy that kept them: sgc-shared's <c>UnelevatedShell</c>), by its
    /// full path, in its own folder. A start handed to the desktop's shell with no answer yet counts as started, as the restart at start counts it
    /// (<see cref="DesktopShellStarter"/>): the installed copy may still open.
    /// </summary>
    internal static bool StartInstalledCopy(string app) =>
        Sgc.Core.UnelevatedShell.Open(app).Outcome is Sgc.Core.ShellStartOutcome.Started or Sgc.Core.ShellStartOutcome.TimedOut;

    /// <summary>
    /// Does <paramref name="then"/> once the progress window a run left on screen (saying how it ended) is closed, or at once when there is none. The window it belongs
    /// to is held until then: it does not close, and a control's Focus() would bring it over the progress window, where Enter would start the run again.
    /// </summary>
    /// <param name="owner">The window the run was started from.</param>
    /// <param name="then">What to do.</param>
    internal static void AfterProgress(Window owner, Action then)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(then);
        ProgressWindow? open = owner.OwnedWindows.OfType<ProgressWindow>().LastOrDefault(p => p.IsVisible);
        if (open is null) { then(); return; }
        open.Closed += (_, _) => owner.Dispatcher.BeginInvoke(DispatcherPriority.Input, then);   // after the window's own Closed handler has let the owner go
    }

    /// <summary>Gives the keyboard to a control of <paramref name="owner"/> after a run (<see cref="AfterProgress"/>).</summary>
    /// <param name="owner">The window the run was started from.</param>
    /// <param name="target">The control to give it to, chosen when it is given (what is on screen may have changed by then).</param>
    internal static void FocusAfterProgress(Window owner, Func<UIElement> target) => AfterProgress(owner, () => FocusIn(owner, target));

    private static void FocusIn(Window owner, Func<UIElement> target)
    {
        if (!owner.IsVisible || ModalOwner.IsHeld(owner) || target() is not { IsVisible: true, IsEnabled: true } element) { return; }
        if (owner.IsActive) { _ = element.Focus(); }
        else if (!ReferenceEquals(element, owner)) { FocusManager.SetFocusedElement(owner, element); }   // never brings an inactive window forward: the control has the keyboard when it is next in front
    }
}
