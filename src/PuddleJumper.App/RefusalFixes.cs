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
/// The fix offered when a copy runs from a folder the person can change: the installed copy if this PC has one, otherwise the installer's
/// download page. The install path, Program Files\PuddleJumper\current\, follows <c>installer\Package.wxs</c>.
/// </summary>
internal static class RefusalFixes
{
    /// <summary>The folder the installer makes in Program Files.</summary>
    internal const string InstallFolderName = "PuddleJumper";

    /// <summary>The app, inside that folder, as the installer lays it out (the Start menu entry runs it).</summary>
    internal const string InstalledApp = @"current\PuddleJumper.App.exe";

    /// <summary>
    /// Where the installer is downloaded from: the releases of the project's own page (the same place the About window's source link goes).
    /// </summary>
    internal const string DownloadPage = AboutWindow.SourceOnline + "/releases";

    /// <summary>
    /// What the person is told when the installed copy could not be started. The copy that says it stays open, and the Start menu would
    /// only bring that one forward, so it is closed first; closing its window alone leaves it in the tray.
    /// </summary>
    internal const string CouldNotOpen = "Puddle Jumper could not open the installed copy. Close Puddle Jumper in the tray menu, then open it from the Start menu.";

    /// <summary>
    /// Runs one helper operation behind the progress window, offering a fix if the helper is refused. Every button that needs the helper
    /// goes through here. The window ends by naming the job: <paramref name="headlines"/>, or the ones for the operation
    /// (<see cref="HeadlinesFor"/>).
    /// </summary>
    /// <param name="start">Starts sharing once the helper is done, behind the same progress window, which then ends by what the start came
    /// to; or null.</param>
    /// <param name="settingsWereReset">Whether the settings were reset before this run and nobody has saved them since: then nothing is
    /// started, whatever the run does.</param>
    internal static async Task<ElevatedOutcome> RunWithProgress(Window owner, string helper, string operation, IReadOnlyDictionary<string, JsonElement> args, CancellationToken cancel, ProgressHeadlines? headlines = null, Func<CancellationToken, Task<ControlResult>>? start = null, bool settingsWereReset = false)
    {
        if (TestRun is { } fake) { return await ThenStart(await fake(operation, args), start, cancel, () => settingsWereReset); }
        // the real one asks Windows for permission and starts the helper: a test never gets here
        RealPc.Counts.Reached(RealPcSeam.ElevatedHelper);
        return await ElevatedFlow.RunAsync(owner, async (progress, c) =>
        {
            SettingsResetWatch watch = new(progress);
            return await ThenStart(await ElevatedLauncher.RunAsync(helper, operation, args, new RunAsHelperStarter(KeepsSupportLog(args)), watch.Report, c, findFix: Find, installAgain: InstallAgain), start, c, () => settingsWereReset || watch.Seen);
        },
            cancel, MainWindow.AppName, fix => _ = ApplyAsync(fix, App.HandOver, AsThePerson.Start, TellOver(owner)),
            headlines ?? HeadlinesFor(operation));
    }

    /// <summary>
    /// Tells what a fix came to, over the window its run was started from, once <see cref="AfterProgress"/> has given that window its
    /// keyboard back: a window that is held does not take it. Nothing is told once that window is closed, since the answer can be late.
    /// </summary>
    internal static Action<FixNotOpened> TellOver(Window owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        bool closed = false;
        owner.Closed += (_, _) => closed = true;
        return said => owner.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (!closed) { ConfirmWindow.Tell(MainWindow.AppName, owner, said.Statement, said.Line, null, said.Address); }
        });
    }

    /// <summary>
    /// Passes the helper's progress on, and remembers whether it had to reset the settings (<see cref="SnowflakeInstall.ResetStep"/>).
    /// Heard from the helper, so it is known on an account that cannot read sharing's folder.
    /// </summary>
    internal sealed class SettingsResetWatch(Action<ElevatedProgress> next)
    {
        /// <summary>True once the step was announced.</summary>
        internal bool Seen { get; private set; }

        internal void Report(ElevatedProgress progress)
        {
            Seen |= progress.Say == SnowflakeInstall.ResetStep;
            next(progress);
        }
    }

    /// <summary>
    /// The outcome of a helper run that is followed by a start of sharing: what the start came to, when the helper is done and Windows did
    /// not take the start. Settings that had to be reset may have held a data limit, so nothing is started then: the person is told
    /// instead.
    /// </summary>
    internal static async Task<ElevatedOutcome> ThenStart(ElevatedOutcome outcome, Func<CancellationToken, Task<ControlResult>>? start, CancellationToken cancel, Func<bool>? settingsWereReset = null)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        if (start is null || !outcome.Result.Done) { return outcome; }
        if (settingsWereReset?.Invoke() == true) { return outcome with { Result = new ElevatedResult(false, SnowflakeSummary.SettingsWereResetSentence, Undone: false) }; }
        ControlResult result = await start(cancel);
        return result switch
        {
            ControlResult.Done => outcome,
            // the headline says that sharing did not start; the work before it is done, and trying again would not help
            ControlResult.DidNotStart => outcome with { Result = new ElevatedResult(false, WorkDone, Undone: false) },
            // neither started nor failed: the main window says "Starting up"
            ControlResult.Changing => outcome with { Note = StillOnItsWay, Headline = NotStartedYet },
            _ => outcome with { Result = new ElevatedResult(false, SnowflakeServiceControl.Sentence(result, ControlAction.Start), Undone: false) },
        };
    }

    /// <summary>Under "Sharing did not start", when all that the helper was asked to do is done.</summary>
    internal const string WorkDone = "Everything else is done.";

    /// <summary>The same, when Windows has taken the start and the service is still on its way after half a minute.</summary>
    internal const string StillOnItsWay = "Everything else is done. It may still start.";

    /// <summary>The headline over <see cref="StillOnItsWay"/>.</summary>
    internal const string NotStartedYet = "Sharing has not started yet";

    /// <summary>How it ends after Start sharing.</summary>
    internal static ProgressHeadlines StartSharing { get; } = new("Sharing has started", "Sharing did not start");

    /// <summary>How it ends after Settings, where no account saw them yet.</summary>
    internal static ProgressHeadlines OpenSettings { get; } = new("Settings are open to you", "Settings did not open");

    /// <summary>How it ends after Save in Settings.</summary>
    internal static ProgressHeadlines Saved { get; } = new("Settings are saved", "Settings were not saved");

    /// <summary>
    /// How it ends after Delete logs, when deleting them is all the save does. They go one at a time and are not put back, so a run that
    /// fails may have deleted some.
    /// </summary>
    internal static ProgressHeadlines LogsDeleted { get; } = new("The logs are deleted", "Not all logs were deleted");

    /// <summary>How it ends after adding or updating the list of countries.</summary>
    internal static ProgressHeadlines Countries { get; } = new("The list of countries is updated", "The list of countries was not updated");

    /// <summary>Every job's headlines, for the tests that hold them to the wording rules.</summary>
    internal static IReadOnlyList<ProgressHeadlines> AllHeadlines { get; } = [StartSharing, OpenSettings, Saved, LogsDeleted, Countries];

    /// <summary>
    /// The headlines for a save in Settings: deleting the logs, when that is all it does (logs turned off with them), else a save.
    /// </summary>
    internal static ProgressHeadlines SaveHeadlinesFor(IReadOnlyDictionary<string, JsonElement> changes) =>
        changes.ContainsKey("deleteLogs") && changes.Keys.All(k => k is "deleteLogs" or "keepLogs") ? LogsDeleted : Saved;

    /// <summary>The headlines for an operation the helper runs; a settings change is a save.</summary>
    internal static ProgressHeadlines HeadlinesFor(string operation) => operation switch
    {
        SnowflakeInstall.OperationName => StartSharing,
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

    /// <summary>
    /// The fix for a refused copy, looking in this PC's Program Files and checking the install as the launcher does. Runs off the window's
    /// thread.
    /// </summary>
    internal static ElevatedFix? Find(string refusedHelper) =>
        Find(refusedHelper, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AdminOnly.CheckInstall);

    /// <summary>
    /// The installed copy if it is not the refused copy and <paramref name="check"/> finds its folder admin-only (returns null); otherwise
    /// the download page.
    /// </summary>
    internal static ElevatedFix? Find(string refusedHelper, string programFiles, Func<string, string?> check)
    {
        ArgumentNullException.ThrowIfNull(check);
        ElevatedFix download = new(ElevatedFixKind.GetInstaller, DownloadPage);
        if (string.IsNullOrEmpty(programFiles) || !Path.IsPathFullyQualified(programFiles) || !Path.IsPathFullyQualified(refusedHelper)) { return download; }
        try
        {
            string root = Path.Join(programFiles, InstallFolderName);
            string app = Path.Join(root, InstalledApp);
            // the same program, as the installer lays it out
            string helper = Path.Join(root, "current", Path.GetFileName(refusedHelper));
            // an installed copy that was itself refused is no help
            bool isThisCopy = string.Equals(Path.GetFullPath(helper), Path.GetFullPath(refusedHelper), StringComparison.OrdinalIgnoreCase);
            bool usable = !isThisCopy && File.Exists(app) && File.Exists(helper) && check(app) is null;
            return usable ? new ElevatedFix(ElevatedFixKind.OpenInstalledCopy, app) : download;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return download;   // a folder that cannot be looked at is not an installed copy
        }
    }

    /// <summary>
    /// What is said when the fix's page did not open; the address, where there is one, can be copied. The progress window is closed by then.
    /// </summary>
    internal readonly record struct FixNotOpened(string Statement, string Line, string Address = "");

    /// <summary>For the download page.</summary>
    internal static FixNotOpened PageNotOpened { get; } =
        new("The download page did not open", "In your browser, go to",
            new Uri(DownloadPage).GetComponents(UriComponents.Host | UriComponents.Path, UriFormat.Unescaped));

    /// <summary>The same for Windows Security, whose firewall page turns the firewall on.</summary>
    internal static FixNotOpened SecurityNotOpened { get; } =
        new("Windows Security did not open", "Search Start for Windows Security.");

    /// <summary>
    /// What the fix's button does; <paramref name="handOver"/> starts the installed copy and ends this one, or says that it could not.
    /// <paramref name="start"/> opens an address, off the window's thread (<see cref="PageOpener"/>), and <paramref name="tell"/> says that
    /// none opened.
    /// </summary>
    internal static async Task ApplyAsync(ElevatedFix fix, Func<string, bool> handOver, Func<ProcessStartInfo, Process?> start,
        Action<FixNotOpened> tell, PageOpener? pages = null)
    {
        ArgumentNullException.ThrowIfNull(tell);
        ArgumentNullException.ThrowIfNull(fix);
        ArgumentNullException.ThrowIfNull(handOver);
        ArgumentNullException.ThrowIfNull(start);
        if (fix.Kind == ElevatedFixKind.OpenInstalledCopy)
        {
            _ = handOver(fix.Target);
            return;
        }
        if (await (pages ?? new PageOpener()).OpenAsync(fix.Target, Opens) != false) { return; }
        tell(fix.Kind == ElevatedFixKind.OpenFirewallSettings ? SecurityNotOpened : PageNotOpened);

        bool Opens()
        {
            // the handle is let go at once: the browser carries on without it
            try { using Process? _ = start(new ProcessStartInfo(fix.Target) { UseShellExecute = true }); }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return false; }
            return true;
        }
    }

    /// <summary>
    /// Starts the installed copy by its full path, in its own folder, as the person (through <c>UnelevatedShell</c>), so it never gets
    /// administrator rights, even from an elevated copy. A timed-out shell start counts as started, since the copy may still open.
    /// </summary>
    internal static bool StartInstalledCopy(string app) =>
        Sgc.Core.UnelevatedShell.Open(app).Outcome is Sgc.Core.ShellStartOutcome.Started or Sgc.Core.ShellStartOutcome.TimedOut;

    /// <summary>
    /// Does <paramref name="then"/> once the progress window a run left on screen is closed, or at once when there is none. The window it
    /// belongs to is held until then: a control's Focus() would bring it over the progress window, where Enter would start the run again.
    /// </summary>
    /// <param name="owner">The window the run was started from.</param>
    /// <param name="then">What to do.</param>
    internal static void AfterProgress(Window owner, Action then)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(then);
        ProgressWindow? open = owner.OwnedWindows.OfType<ProgressWindow>().LastOrDefault(p => p.IsVisible);
        if (open is null) { then(); return; }
        // after the window's own Closed handler has let the owner go
        open.Closed += (_, _) => owner.Dispatcher.BeginInvoke(DispatcherPriority.Input, then);
    }

    /// <summary>
    /// Focuses a control of <paramref name="owner"/> after a run. <paramref name="target"/> is picked at that moment, since the screen may
    /// have changed.
    /// </summary>
    internal static void FocusAfterProgress(Window owner, Func<UIElement> target) => AfterProgress(owner, () => FocusIn(owner, target));

    private static void FocusIn(Window owner, Func<UIElement> target)
    {
        if (!owner.IsVisible || ModalOwner.IsHeld(owner) || target() is not { IsVisible: true, IsEnabled: true } element) { return; }
        if (owner.IsActive) { _ = element.Focus(); }
        // never brings an inactive window forward: the control has the keyboard when it is next in front
        else if (!ReferenceEquals(element, owner)) { FocusManager.SetFocusedElement(owner, element); }
    }
}
