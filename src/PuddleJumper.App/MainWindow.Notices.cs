// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

public partial class MainWindow
{
    internal Action ShowAbout { get; set; } = null!;

    private void OnAbout(object? sender, EventArgs e) => ShowAbout();

    private ConnectionsWindow? _connections;

    internal Action ShowConnections { get; set; } = null!;

    private void OnConnections(object? sender, EventArgs e) => ShowConnections();

    private void OpenConnections()
    {
        if (_connections is { } open)
        {
            if (open.WindowState == WindowState.Minimized) { open.WindowState = WindowState.Normal; }
            _ = open.Activate();
            return;
        }
        _connections = new ConnectionsWindow { Owner = this };
        // from the tray this window may never have looked
        if (NewestView() is { } view) { _connections.Apply(ConnectionNumbers.Of(view, CountsOn)); }
        try { _ = ShowModal(_connections); }
        finally { _connections = null; }
    }

    /// <summary>
    /// For the strip, and for the button of a state this version does not know, which only a newer version can read. Throws
    /// <see cref="InvalidOperationException"/> when the page did not open.
    /// </summary>
    internal Action OpenDownloadPage { get; set; } = OpenTheDownloadPage;

    internal static void OpenTheDownloadPage()
    {
        if (TestOpenDownloadPage is { } fake) { fake(); return; }
        RealPc.Counts.Reached(RealPcSeam.DownloadPage);
        if (!Opens(RefusalFixes.DownloadPage)) { throw new InvalidOperationException(DownloadPageNotOpened); }
    }

    internal PageOpener Pages { get; } = new();

    private async Task DownloadPagePressedAsync() =>
        _ = await OpenedAsync(
            RefusalFixes.DownloadPage, DownloadPageOpens, DownloadPageNotOpened, () => IsOffered(ControlAction.GetUpdate));

    /// <summary>For the strip, which says itself that it did not open.</summary>
    private async Task<bool> DownloadPageOpensAsync() => await Pages.OpenAsync(RefusalFixes.DownloadPage, DownloadPageOpens) ?? true;

    private bool DownloadPageOpens()
    {
        try { OpenDownloadPage(); }
        catch (InvalidOperationException) { return false; }
        return true;
    }

    private bool IsOffered(ControlAction does) => _main?.Does == does || _second?.Does == does;

    /// <summary>
    /// Opens a page for a button. That it did not open is said only while <paramref name="stillOffered"/> holds and nothing newer was said,
    /// since the answer can be late.
    /// </summary>
    /// <returns>True when it opened and this window is still there.</returns>
    private async Task<bool> OpenedAsync(string page, Func<bool> opens, string notOpened, Func<bool> stillOffered)
    {
        int said = _noteNumber;
        bool? opened = await Pages.OpenAsync(page, opens);
        if (_closed.IsCancellationRequested) { return false; }
        if (opened == false && said == _noteNumber && !_acting && stillOffered()) { Note(notOpened); }
        return opened == true;
    }

    internal const string DownloadPageHelp = "Opens in your browser.";

    internal static Action? TestOpenDownloadPage { get; set; }

    /// <summary>Shared with the timed check, the tray and About.</summary>
    internal ReleaseNews News { get; }

    /// <summary>
    /// To the button, or to the statement while there is none. A key still held down does not press it (<see cref="BrandWindow.Prepare"/>).
    /// </summary>
    private void FocusAfterItsButton()
    {
        AHero.Alone = _main is null || !AAction.IsEnabled;   // a button that is working takes no keyboard
        _ = AAction is { IsVisible: true, IsEnabled: true } ? AAction.Focus() : AHero.Statement?.Focus();
    }

    /// <summary>Remembers the version once the note has been on screen, so the next start does not show it again.</summary>
    private void NoteSeen()
    {
        if (IsVisible && _notice.IsUpdatedNote) { _ = News.UpdatedNoteSeen(); }
    }

    private void Do(NoticeAction action)
    {
        switch (action)
        {
            case NoticeAction.Hide: PutAwayUpdatedNote(); break;
            case NoticeAction.WhatsNew:
                if (AStrip.IsKeyboardFocusWithin) { _ = AAbout.Focus(); }   // or it would land on Stop sharing when About closes
                PutAwayUpdatedNote();
                OpenAbout(showNews: true);
                break;
            case NoticeAction.WindowsSecurity: _ = OpenSecurityPressedAsync(); break;
            case NoticeAction.UpdateSharing: _ = PutRightFromTrayAsync(); break;
            case NoticeAction.FirewallSettings or NoticeAction.FirewallRules or NoticeAction.NetworkSettings:
                _ = PcSettingsPressedAsync(action);
                break;
            default: break;
        }
    }

    private async Task PcSettingsPressedAsync(NoticeAction page)
    {
        _status.Pc?.Soon(Clock());   // what is said goes soon after the setting is changed
        bool network = page == NoticeAction.NetworkSettings;
        _ = await OpenedAsync(network ? NetworkSettingsAddress : ElevatedFix.FirewallSettings.Target, () => OpenPcSettings(page),
            network ? WindowsSettingsNotOpened : SecurityNotOpened,
            () => _main?.Page == page || _second?.Page == page || _notice.Offers(page));
    }

    private void PutAwayUpdatedNote()
    {
        _ = News.UpdatedNoteSeen();
        News.PutAwayUpdatedNote();
        _notice.Look();
    }

    /// <summary>The network page of Windows' Settings (Microsoft Learn, "Launch Windows Settings").</summary>
    internal const string NetworkSettingsAddress = "ms-settings:network-status";

    /// <summary>Opens Windows' own page for a notice. False when it did not open.</summary>
    internal Func<NoticeAction, bool> OpenPcSettings { get; set; } = action =>
    {
        if (TestOpenPcSettings is { } fake) { return fake(action); }
        RealPc.Counts.Reached(RealPcSeam.PcSettings);
        return Opens(action == NoticeAction.NetworkSettings ? NetworkSettingsAddress : ElevatedFix.FirewallSettings.Target);
    };

    internal static Func<NoticeAction, bool>? TestOpenPcSettings { get; set; }

    /// <summary>
    /// Opens an address, never with administrator rights a copy may carry on with. False when nothing on this PC handles it.
    /// </summary>
    private static bool Opens(string address)
    {
        try
        {
            using Process? _ = AsThePerson.Start(new ProcessStartInfo(address) { UseShellExecute = true });
            return true;
        }
        catch (InvalidOperationException) { return false; }
    }

    /// <summary>
    /// Windows Security, where a file an antivirus stopped can be allowed (Microsoft Learn, "Launch the Windows Settings app"). It names
    /// the antivirus in use. No documented address opens its list of stopped files, so the words say where that is.
    /// </summary>
    internal const string WindowsSecurityAddress = "ms-settings:windowsdefender";

    internal const string OpenSecurityLabel = NoticeRules.OpenSecurityLabel;

    internal const string CheckAgainLabel = "Check again";

    /// <summary>False when it did not open.</summary>
    internal Func<bool> OpenWindowsSecurity { get; set; } = () =>
    {
        if (TestOpenWindowsSecurity is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.WindowsSecurity);
        return Opens(WindowsSecurityAddress);
    };

    internal static Func<bool>? TestOpenWindowsSecurity { get; set; }

    /// <summary>Check again leads after this, and the line says where to allow the program.</summary>
    private async Task OpenSecurityPressedAsync()
    {
        if (!await OpenedAsync(WindowsSecurityAddress, OpenWindowsSecurity, SecurityNotOpened, () => _status.IsProgramBlocked)) { return; }
        if (!_status.NoteSecurityOpened()) { return; }   // open already, or no longer blocked
        _securityOpened = Clock();
        if (_shown is { Reading: null } && !_asking && !_acting) { ApplyView(_status.Show(null, Clock())); }
    }

    private DateTimeOffset _securityOpened = DateTimeOffset.MinValue;

    /// <summary>
    /// How long after a button took another's place a press is still the one before's (<c>DESIGN_SYSTEM.md</c> section 6).
    /// </summary>
    internal static readonly TimeSpan SecondPress = TimeSpan.FromMilliseconds(500);

    internal const string SecurityNotOpened = "Windows Security did not open. Try again.";

    internal const string WindowsSettingsNotOpened = "Windows Settings did not open. Try again.";

    internal const string DownloadPageNotOpened = "The download page did not open. Try again.";

    /// <summary>
    /// Forgets the block and looks again. A program the antivirus took away is then said to be missing; otherwise Start sharing is offered.
    /// </summary>
    private async Task CheckAgainAsync()
    {
        _acting = true;
        ASecond.IsEnabled = AAction.IsEnabled = false;
        try
        {
            _ = _status.NoteProgramBlocked(false);
            await LookAgainAtSharingAsync();
            await AskAsync(waitIfBusy: true);
        }
        catch (OperationCanceledException)
        {
            // the window was closed while it looked
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // the next look shows what is true
        }
        finally
        {
            _acting = false;
            if (!_closed.IsCancellationRequested)
            {
                if (_shown is { } view) { ApplyView(view); }
                // by the person, while it looked
                bool moved = FocusManager.GetFocusedElement(this) is UIElement { IsEnabled: true, IsVisible: true } now && now != this && now != AScroll && now != AAction && now != ASecond;
                if (!moved) { FocusAfterItsButton(); }   // Windows took the keyboard off it while it was disabled
            }
        }
    }

    private void ShowAboutWindow() => OpenAbout();

    private void OpenAbout(bool showNews = false)
    {
        if (_about is { } open)
        {
            if (open.WindowState == WindowState.Minimized) { open.WindowState = WindowState.Normal; }
            _ = open.Activate();
            return;
        }
        _about = new AboutWindow(News) { Owner = this, OpensWhatsNew = showNews };
        if (!_status.AccountCanApprove) { _about.ForStandardAccount(); }   // no answer may name a button this account does not have
        try { _ = ShowModal(_about); }
        finally { _about = null; }
    }

    internal const string NothingChanged = "Nothing was changed.";

    internal const string SettingsUnreadable = "Settings could not be read. Try again.";

    internal const string SettingsUnreadableWhy = "If it happens again, save a log file from About.";

    internal const string SettingsNotOpened = "Settings did not open. Try again.";

    /// <summary>
    /// Every note a press can leave in the hero's line. Each is held to the line's eight words, except the refused start, which says in
    /// full what to do; a test counts them.
    /// </summary>
    internal static IEnumerable<string> AllNotes =>
        Enum.GetValues<ControlResult>().SelectMany(r => Enum.GetValues<ControlAction>().Select(a => SnowflakeServiceControl.Sentence(r, a))).Where(s => s.Length > 0).Distinct().Concat([NothingChanged, SettingsUnreadable, SettingsNotOpened, StillWorking, SecurityNotOpened, WindowsSettingsNotOpened, DownloadPageNotOpened, ElevatedProgressModel.NothingChangedLine, ElevatedProgressModel.PartDoneLine]);

    /// <summary>A start that Windows took, noted from outside a press.</summary>
    internal void NoteStartAccepted(DateTimeOffset at)
    {
        _status.NoteStartAccepted(at);
        _probedAt = DateTimeOffset.MinValue;
    }

    internal const string StillWorking = "Still working. Try again in a moment.";

    /// <summary>The tray's Start sharing where something has to be put right first.</summary>
    internal async Task PutRightFromTrayAsync()
    {
        if (BringProgressForward()) { return; }
        if (_acting) { Note(StillWorking); return; }
        await PutRightAsync();
    }

    /// <summary>A progress window comes forward instead: About over it would switch it off.</summary>
    internal void ShowAboutFromTray()
    {
        if (BringProgressForward()) { return; }
        ShowAbout();
    }

    /// <summary>A progress window comes forward instead, as for About.</summary>
    internal void ShowConnectionsFromTray()
    {
        if (BringProgressForward()) { return; }
        ShowConnections();
    }

    internal void NoteNotInstalled() => _status.NoteNotInstalled();

    /// <summary>
    /// Leaves how a helper run ended in the hero's line, so it is still there after the progress window closes: nothing when it worked,
    /// else a short true sentence (<see cref="FailureLine"/>). The whole reason is on the progress window.
    /// </summary>
    private void NoteHowItEnded(ElevatedOutcome outcome)
    {
        if (outcome.Result.Done || outcome.Result.Reason == SnowflakeSummary.SettingsWereResetSentence) { Note(string.Empty); }
        else if (outcome.Declined) { Note(NothingChanged); }
        else
        {
            string line = FailureLine(outcome.Result);
            string reason = outcome.Result.Reason?.Trim() ?? string.Empty;
            // The full reason is longer than the line, so it goes behind Learn more. The note's minute starts when the progress window
            // closes, not when the run ended.
            Note(line, Timeout.InfiniteTimeSpan, reason == line ? string.Empty : reason);
            int kept = _noteNumber;
            Task closed;
            try { closed = ProgressClosed(); }
            catch (InvalidOperationException) { closed = Task.CompletedTask; }
            if (closed.IsCompleted) { KeepFailureFor(kept); }
            else { _ = closed.ContinueWith(_ => Dispatcher.InvokeAsync(() => KeepFailureFor(kept)), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default); }
        }
    }

    /// <summary><see cref="DateTimeOffset.MaxValue"/> while the note waits for the progress window to close.</summary>
    internal DateTimeOffset NoteUntil => _noteUntil;

    /// <summary>
    /// Note number <paramref name="kept"/> stays for <see cref="FailureNoteDuration"/> from now, unless another has taken its place.
    /// </summary>
    private void KeepFailureFor(int kept)
    {
        if (kept == _noteNumber && _note.Length > 0) { _noteUntil = Clock() + FailureNoteDuration; }
    }

    /// <summary>Completes when the progress window a run left on screen is closed, or at once if there is none.</summary>
    internal Func<Task> ProgressClosed { get; set; } = null!;

    private Task WhenProgressClosed()
    {
        ProgressWindow? open = OwnedWindows.OfType<ProgressWindow>().LastOrDefault(p => p.IsVisible);
        if (open is null) { return Task.CompletedTask; }
        TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        open.Closed += (_, _) => closed.TrySetResult();
        return closed.Task;
    }

    /// <summary>
    /// The progress window's line if it fits (<see cref="HeroLineWords"/>), else "Nothing was changed." or "It may be only part done."
    /// </summary>
    internal static string FailureLine(ElevatedResult result) => ElevatedProgressModel.FailureLine(result, HeroLineWords);

    /// <summary>The design's rule, counted by <c>WordBudgetTests</c>.</summary>
    internal const int HeroLineWords = 8;

    /// <summary>How far a press got with the helper: it decides what can truthfully be said when something throws.</summary>
    private enum Helper
    {
        /// <summary>Nothing can have been changed.</summary>
        NotAsked,

        /// <summary>What it did is not known.</summary>
        Asked,

        /// <summary>Only the look at the result failed, and the next reading shows that.</summary>
        Answered,
    }

    /// <summary>
    /// "Nothing was changed" only if the helper was never asked; after that it may be only part done. The exception's own text is never
    /// shown or kept.
    /// </summary>
    private void NoteFailedBefore(Helper helper)
    {
        if (helper == Helper.Answered) { return; }
        ElevatedResult result = helper == Helper.NotAsked
            ? new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true)
            : new ElevatedResult(false, ElevatedFlow.DidNotFinish, Undone: false);
        NoteHowItEnded(new ElevatedOutcome(result, Declined: false));
    }

    internal const string CheckingStatus = "Checking";

    /// <summary>
    /// Shows <paramref name="text"/> in place of the state's line (empty clears it) and <paramref name="why"/> behind Learn more. It stays
    /// ten seconds; <see cref="Timeout.InfiniteTimeSpan"/> keeps it until it is given a time.
    /// </summary>
    internal void Note(string text, TimeSpan? keep = null, string why = "")
    {
        _noteNumber++;
        _note = text;
        _noteMore = text.Length == 0 ? string.Empty : why;
        _noteUntil = text.Length == 0 ? DateTimeOffset.MinValue : keep == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : Clock() + (keep ?? NoteDuration);
        _noteLevel = AHero.Level;   // the note goes when this changes
        _noteAction = _action;
        _why = _noteMore;
        ShowMore();
        if (text.Length == 0) { return; }
        AHero.Line = text;   // now, not at the next reading
        AHero.AnnounceAgain();   // a second try that fails for the same reason is still news
    }

    private SummaryLevel _noteLevel;

    private ControlAction _noteAction;

    private string _noteMore = string.Empty;

    private int _noteNumber;
}
