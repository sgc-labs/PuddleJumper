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
/// The fix offered when a copy runs from a folder the person can change: the installed copy if this PC has one,
/// otherwise the installer's download page. The install path, Program Files\PuddleJumper\current\, follows <c>installer\Package.wxs</c>.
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
    /// Runs one helper operation behind the progress window, offering a fix if the helper is refused. Every button that needs the helper goes through here.
    /// The window ends by naming the job: <paramref name="headlines"/>, or the ones for the operation (<see cref="HeadlinesFor"/>).
    /// </summary>
    internal static Task<ElevatedOutcome> RunWithProgress(Window owner, string helper, string operation, IReadOnlyDictionary<string, JsonElement> args, CancellationToken cancel, ProgressHeadlines? headlines = null)
    {
        if (TestRun is { } fake) { return fake(operation, args); }
        RealPc.Counts.Reached(RealPcSeam.ElevatedHelper);   // the real one asks Windows for permission and starts the helper: a test never gets here
        return ElevatedFlow.RunAsync(owner, async (progress, c) => WithThisAppsButtons(await ElevatedLauncher.RunAsync(helper, operation, args, new RunAsHelperStarter(KeepsSupportLog(args)), progress, c, findFix: Find, installAgain: InstallAgain)), cancel, MainWindow.AppName, Apply, headlines ?? HeadlinesFor(operation));
    }

    /// <summary>What to do when sharing's saved settings cannot be read, by the buttons this app has: short enough that the progress window shows all of it.</summary>
    internal const string SettingsNotUsable = "Saved settings could not be read. Remove sharing, then start sharing again.";

    /// <summary>The library says to press Stop sharing, then Start sharing, which this app does not have until #278: this goes then.</summary>
    internal static ElevatedOutcome WithThisAppsButtons(ElevatedOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return outcome.Result.Why == ElevatedWhy.SettingsNotUsable ? outcome with { Result = outcome.Result with { Reason = SettingsNotUsable, Why = ElevatedWhy.None } } : outcome;
    }

    /// <summary>How the progress window ends after Set up.</summary>
    internal static ProgressHeadlines SetUp { get; } = new("Sharing has started", "Sharing did not start");

    /// <summary>How it ends after Start sharing.</summary>
    internal static ProgressHeadlines StartSharing { get; } = new("Sharing has started", "Sharing did not start");

    /// <summary>How it ends after Save in Settings.</summary>
    internal static ProgressHeadlines Saved { get; } = new("Settings are saved", "Settings were not saved");

    /// <summary>How it ends after Delete logs, when deleting them is all the save does.</summary>
    internal static ProgressHeadlines LogsDeleted { get; } = new("The logs are deleted", "The logs were not deleted");

    /// <summary>How it ends after Remove sharing.</summary>
    internal static ProgressHeadlines Removed { get; } = new("Sharing is removed", "Sharing was not removed");

    /// <summary>How it ends after Update Snowflake.</summary>
    internal static ProgressHeadlines Updated { get; } = new("Snowflake is updated", "Snowflake was not updated");

    /// <summary>How it ends after Replace Snowflake (a different version in use, which may be newer, so not an update).</summary>
    internal static ProgressHeadlines Replaced { get; } = new("Snowflake is replaced", "Snowflake was not replaced");

    /// <summary>How it ends after Put back Snowflake (its program was gone).</summary>
    internal static ProgressHeadlines PutBack { get; } = new("Snowflake is back", "Snowflake was not put back");

    /// <summary>The headlines for the one job the Update, Replace and Put back Snowflake buttons all run, by what the sharing program was when it was pressed.</summary>
    internal static ProgressHeadlines SharingHeadlinesFor(SharingProgramState state) => state switch
    {
        SharingProgramState.Different => Replaced,
        SharingProgramState.Missing => PutBack,
        _ => Updated,
    };

    /// <summary>How it ends after adding or updating the list of countries.</summary>
    internal static ProgressHeadlines Countries { get; } = new("The list of countries is updated", "The list of countries was not updated");

    /// <summary>Every job's headlines, for the tests that hold them to the wording rules.</summary>
    internal static IReadOnlyList<ProgressHeadlines> AllHeadlines { get; } = [SetUp, StartSharing, Saved, LogsDeleted, Removed, Updated, Replaced, PutBack, Countries];

    /// <summary>The headlines for a save in Settings: deleting the logs, when that is all it does (logs turned off with them), else a save.</summary>
    internal static ProgressHeadlines SaveHeadlinesFor(IReadOnlyDictionary<string, JsonElement> changes) =>
        changes.ContainsKey("deleteLogs") && changes.Keys.All(k => k is "deleteLogs" or "keepLogs") ? LogsDeleted : Saved;

    /// <summary>The headlines for an operation the helper runs; a settings change is a save. Start sharing and Update Snowflake pass their own (only Settings and the main window may name the update).</summary>
    internal static ProgressHeadlines HeadlinesFor(string operation) => operation switch
    {
        SnowflakeSetup.OperationName => SetUp,
        SnowflakeRemove.OperationName => Removed,
        SnowflakeGeoIpUpdate.OperationName => Countries,
        SnowflakeSettingsChange.OperationName => Saved,
        _ => ProgressHeadlines.Plain,
    };

    /// <summary>Test stand-in for running the helper; null in the app.</summary>
    internal static Func<string, IReadOnlyDictionary<string, JsonElement>, Task<ElevatedOutcome>>? TestRun { get; set; }

    /// <summary>The fix when only reinstalling helps (a shipped file is missing or changed): the download page.</summary>
    internal static ElevatedFix InstallAgain { get; } = new(ElevatedFixKind.GetInstaller, DownloadPage);

    /// <summary>
    /// Whether the helper may write its support log: not when the proxy's settings file, or this run's change to it, says to keep no logs.
    /// Passed on the helper's command line so it writes nothing from its first moment.
    /// </summary>
    internal static bool KeepsSupportLog(IReadOnlyDictionary<string, JsonElement> args) =>
        SnowflakeLogChoice.KeepsSupportLog(args, SnowflakeLogChoice.Keeping(SnowflakeProxy.ConfPath));

    /// <summary>The fix for a refused copy, looking in this PC's Program Files and checking the install as the launcher does. Runs off the window's thread.</summary>
    internal static ElevatedFix? Find(string refusedHelper) =>
        Find(refusedHelper, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AdminOnly.CheckInstall);

    /// <summary>
    /// The installed copy if it is not the refused copy and <paramref name="check"/> finds its folder admin-only (returns null);
    /// otherwise the download page.
    /// </summary>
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
    /// Starts the installed copy by its full path, in its own folder, as the person (through <c>UnelevatedShell</c>),
    /// so it never gets administrator rights, even from an elevated copy.
    /// A timed-out shell start counts as started, since the copy may still open.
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

    /// <summary>Focuses a control of <paramref name="owner"/> after a run. <paramref name="target"/> is picked at that moment, since the screen may have changed.</summary>
    internal static void FocusAfterProgress(Window owner, Func<UIElement> target) => AfterProgress(owner, () => FocusIn(owner, target));

    private static void FocusIn(Window owner, Func<UIElement> target)
    {
        if (!owner.IsVisible || ModalOwner.IsHeld(owner) || target() is not { IsVisible: true, IsEnabled: true } element) { return; }
        if (owner.IsActive) { _ = element.Focus(); }
        else if (!ReferenceEquals(element, owner)) { FocusManager.SetFocusedElement(owner, element); }   // never brings an inactive window forward: the control has the keyboard when it is next in front
    }
}
