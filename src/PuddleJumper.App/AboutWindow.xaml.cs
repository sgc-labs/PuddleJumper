// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App;

/// <summary>
/// The About window (issues #33 and #24): a banner with the moving mark, the name and the version, one sentence on what Puddle Jumper is, the licence, the
/// source and the notices for the software it carries, and the button that saves a record for troubleshooting. A beginner's questions before they share are answered behind "Is it safe for me?" (#89).
/// The small print is behind a closed disclosure: the notice GPL-3.0 asks for
/// (copyright, no warranty, the right to pass it on), what sharing means for the person who installs it, and that it is not the Tor Project's.
/// </summary>
public partial class AboutWindow : Window
{
    /// <summary>The notice GPL-3.0 section 0 asks for: copyright, no warranty, the right to pass it on.</summary>
    internal const string LegalText = "Copyright (C) 2026 SGC Labs contributors. This program comes with ABSOLUTELY NO WARRANTY. " +
        "This is free software, and you are welcome to redistribute it under the terms of the GNU General Public License, version 3 or later.";

    /// <summary>The one sentence About says on show about what Puddle Jumper is (the design's word budget for the window is 59 words, section 10; the longer account of what it is stays in the setup notice).</summary>
    internal const string Sentence = "Lets people whose internet is censored connect through this PC.";

    /// <summary>What sharing means for the person who installs it (the same as the README and the confirmation before Set up say).</summary>
    internal const string ShareText = SharingNotice.Both;

    /// <summary>What Snowflake is, in Puddle Jumper's own words, and whose it is: the Tor Project's, not Puddle Jumper's. Behind the small print, next to the line that says Puddle Jumper is not affiliated with the Tor Project.</summary>
    internal const string SnowflakeText = "Snowflake is technology from the Tor Project that lets people reach the internet through volunteers' computers. Puddle Jumper uses it, but is not made by or endorsed by the Tor Project.";

    /// <summary>The GNU copy of the licence, opened when LICENSE is not beside the program.</summary>
    internal const string LicenceOnline = "https://www.gnu.org/licenses/gpl-3.0.html";

    /// <summary>Where this program's source is.</summary>
    internal const string SourceOnline = "https://github.com/sgc-labs/PuddleJumper";

    /// <summary>The notices for other software, opened when the file is not beside the program.</summary>
    internal const string NoticesOnline = SourceOnline + "/blob/main/THIRD-PARTY-NOTICES.md";

    private readonly Func<ProcessStartInfo, Process?> _start;
    private readonly string _programDir;
    private readonly Func<bool> _prefersStill;
    private readonly PropertyChangedEventHandler _motionChanged;
    private readonly EventHandler _tierChanged;
    private bool _watching;
    private IDisposable? _seen;
    private bool _markHigh;

    /// <summary>Builds the window.</summary>
    public AboutWindow() : this(AsThePerson.Start, AppContext.BaseDirectory) { }

    /// <summary>Builds the window; <paramref name="start"/> opens a file or address (<see cref="AsThePerson.Start"/>, never with administrator rights, outside the tests) and <paramref name="programDir"/> is where LICENSE would be.</summary>
    internal AboutWindow(Func<ProcessStartInfo, Process?> start, string programDir) : this(start, programDir, PuddleJumperMark.PrefersStill) { }

    /// <summary>Builds the window, asking <paramref name="prefersStill"/> whether the mark should be still (<see cref="PuddleJumperMark.PrefersStill"/> outside the tests).</summary>
    internal AboutWindow(Func<ProcessStartInfo, Process?> start, string programDir, Func<bool> prefersStill)
    {
        BrandWindow.Prepare(this);   // a window with no application look (a test) wears one of its own
        InitializeComponent();
        BrandWindow.ColourTitleBar(this, hideTitle: true);   // the banner says the name, so the title bar's text is drawn in its own colour (the window keeps its Title)
        _start = start;
        _programDir = programDir;
        _prefersStill = prefersStill;
        CancellationTokenSource closing = new();   // as the main window's: cancelled once, when the window closes, and left to the collector after
        _closing = closing.Token;
        _close = closing.Cancel;
        _found = (_, _) => ShowNewer();
        _news.Found += _found;
        _motionChanged = OnSystemParameterChanged;
        _tierChanged = (_, _) => RefreshMotion();
        _seen = BrandMotion.WatchSeen(this, UpdateMotion);   // shown or hidden, minimised or restored, the PC locked or disconnected: the mark moves only while someone can see it
        AVersion.Text = "Version " + VersionOf(typeof(AboutWindow).Assembly);
        AWhat.Text = Sentence;
        AReportAbout.Text = SupportReportFile.WhatItIs;
        AShare.Text = ShareText;
        ALegal.Text = LegalText;
        ASnowflake.Text = SnowflakeText;
        AddAnswers(SafetyAnswers.All);
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "About Puddle Jumper, scrolling text");
        SetMark();
    }

    /// <summary>
    /// Puts a beginner's questions behind "Is it safe for me?" (#89): each a line that leads with the question in bold, as the setup notice's "Exactly what is shared" does, and the button
    /// that opens the Tor Project's legal FAQ straight under the answer about the law.
    /// </summary>
    private void AddAnswers(IReadOnlyList<SafetyAnswers.Answer> answers)
    {
        AAnswers.Children.Clear();
        bool first = true;
        foreach (SafetyAnswers.Answer answer in answers)
        {
            TextBlock line = DialogLook.Line(this, "Brand.Style.Text.Caption", string.Empty, top: first ? 0 : 8);
            line.Inlines.Add(new System.Windows.Documents.Run(answer.Question) { FontWeight = FontWeights.SemiBold });
            line.Inlines.Add(new System.Windows.Documents.Run(" " + answer.Reply));
            AutomationProperties.SetName(line, answer.Text);   // a line built from runs has no Text of its own: a screen reader is given the whole line as its name
            _ = AAnswers.Children.Add(line);
            if (answer == SafetyAnswers.Legal) { _ = AAnswers.Children.Add(ALegalFaq); }
            first = false;
        }
    }

    /// <summary>Makes the answers the ones a standard account gets (<see cref="SafetyAnswers.ForStandardAccount"/>).</summary>
    /// <param name="mayPause">Whether Windows lets this account start and pause sharing.</param>
    internal void ForStandardAccount(bool mayPause) => AddAnswers(SafetyAnswers.ForStandardAccount(mayPause));

    /// <summary>The lines behind "Is it safe for me?", top to bottom, each as a screen reader is given it (the button under the answer about the law left out).</summary>
    internal IReadOnlyList<string> Answers => [.. AAnswers.Children.OfType<TextBlock>().Select(AutomationProperties.GetName)];

    /// <summary>The mark now shown, moving or still.</summary>
    internal PuddleJumperMark? Mark { get; private set; }

    /// <summary>True while the window listens for Windows' animation settings changing: from shown until closed.</summary>
    internal bool IsWatchingMotionSettings => _watching;

    /// <summary>
    /// Redraws the mark if Windows' animation settings now ask for the other kind, moving or still. Left alone otherwise, so a
    /// moving mark does not start its cycle again.
    /// </summary>
    internal void RefreshMotion()
    {
        if (!_watching || Mark is null) { return; }
        if (_prefersStill() != Mark.IsStill) { SetMark(); }
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Windows' animation effects switched, or hardware drawing lost or regained, while it is open: moving or still at once
        SystemParameters.StaticPropertyChanged += _motionChanged;
        RenderCapability.TierChanged += _tierChanged;
        _watching = true;
    }

    /// <inheritdoc />
    protected override void OnClosed(EventArgs e)
    {
        if (_watching)
        {
            SystemParameters.StaticPropertyChanged -= _motionChanged;
            RenderCapability.TierChanged -= _tierChanged;
            _watching = false;
        }
        _seen?.Dispose();
        _seen = null;
        _close();                                     // a check still asking is let go: nothing is said into a closed window
        News.Found -= _found;                         // the news outlives the window: it lets go of it
        Mark?.Stop();                                 // nothing keeps animating once it is closed
        Mark = null;
        AMark.Child = null;
        base.OnClosed(e);
    }

    /// <summary>(Re)draws the mark, moving or still; it moves only while the window shows.</summary>
    private void SetMark()
    {
        Mark?.Stop();
        _markHigh = Contrast.IsHigh;
        Mark = PuddleJumperMark.Create(_prefersStill());
        AMark.Child = Mark.Root;
        UpdateMotion();
    }

    /// <summary>High contrast went on or off while the window is open: the title bar and the mark are drawn again, in one colour or in its own.</summary>
    private void RedrawMark()
    {
        if (!_watching || Contrast.IsHigh == _markHigh) { return; }   // not when nothing changed: a moving mark does not start its cycle again
        BrandWindow.ColourTitleBar(this, hideTitle: true);            // high contrast gets Windows' own title bar, and the brand's comes back with it
        SetMark();
    }

    private void UpdateMotion() => Mark?.SetShown(BrandMotion.IsSeen(this));   // DESIGN_SYSTEM.md section 9.5: nothing moves that nobody can see

    private void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        bool contrast = Contrast.IsHighContrastSetting(e);
        if (!contrast && !MotionPreference.IsMotionSetting(e)) { return; }
        if (!Dispatcher.CheckAccess()) { _ = Dispatcher.InvokeAsync(contrast ? RedrawMark : RefreshMotion); return; }
        if (contrast) { RedrawMark(); } else { RefreshMotion(); }
    }

    /// <summary>The version to show: the informational version without its build metadata ('0.8.0-beta', not '0.8.0-beta+abc123'; the label stays).</summary>
    internal static string VersionOf(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString(3) ?? "?";
        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }

    /// <summary>How to open <paramref name="file"/> if it is beside the program (Notepad, for a file with no extension), else <paramref name="online"/> in the browser.</summary>
    internal static ProcessStartInfo StartFor(string programDir, string file, string online)
    {
        string path = Path.Combine(programDir, file);
        if (!File.Exists(path)) { return new ProcessStartInfo(online) { UseShellExecute = true }; }
        ProcessStartInfo notepad = new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "notepad.exe")) { UseShellExecute = false };
        notepad.ArgumentList.Add(path);
        return notepad;
    }

    private void Open(ProcessStartInfo info, string online)
    {
        try
        {
            using Process? _ = _start(info);
            AProblem.Visibility = Visibility.Collapsed;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            AProblem.Visibility = Visibility.Visible;   // shown before it is said: a hidden line is not in what a screen reader sees
            // The address starts its own line, so it never breaks right after "https://".
            LiveRegion.Say(AProblem, "It could not be opened here. You can find it at\n" + online, always: true);   // again, if it happens again
        }
    }

    /// <summary>Asks the person where to save the report, offering a name; the path chosen, or null when they cancel. The real one is Windows' own save box.</summary>
    internal Func<string, string?>? ChooseFile { get; set; }

    /// <summary>Why a folder may not be trusted to hold the helper's log, or null; null here means the real check (<see cref="Sgc.Core.AdminOnly.CheckChain"/>).</summary>
    internal Func<string, string?>? LogCheck { get; set; }

    /// <summary>True when the person turned logs off in Settings (issue sgc-labs/Chappaai#202), so an empty report is said to be why; the proxy's settings file unless a test says otherwise.</summary>
    internal Func<bool> LogsAreOff { get; set; } = () => PuddleJumper.Core.SnowflakeLogChoice.TurnedOff(PuddleJumper.Core.SnowflakeProxy.ConfPath);

    /// <summary>The record's part about the sharing program (issue #105); this PC's unless a test says otherwise.</summary>
    internal Func<string> SharingPart { get; set; } = PuddleJumper.Core.SharingRecord.ThisPc;

    /// <summary>The time a report is made (UTC); the clock unless a test says otherwise.</summary>
    internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

    private async void OnReport(object sender, RoutedEventArgs e) => await SaveReportSafelyAsync();

    /// <summary>True when the record is to be saved as soon as the window shows: the main window's button for a problem opens About for it (#119).</summary>
    internal bool SavesReportWhenShown { get; init; }

    /// <inheritdoc />
    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (!SavesReportWhenShown) { return; }
        AReport.BringIntoView();   // what the save came to is said beside the button, so it is in view
        _ = SaveReportSafelyAsync();
    }

    /// <summary>Saves the record as its button does; what it came to is said beside the button, and nothing is ever thrown.</summary>
    internal async Task SaveReportSafelyAsync()
    {
        try { await SaveReportAsync(); }
        catch (Exception)
        {
            ShowReportState(SupportReportFile.NotSaved);   // never an unhandled error from a button
        }
    }

    /// <summary>
    /// Saves the record for troubleshooting (the support report of issue sgc-labs/Chappaai#180) where the person chooses. The log is read, and the file written, off the window's thread; nothing is
    /// asked of the person when there is nothing to report.
    /// </summary>
    internal async Task SaveReportAsync()
    {
        AReport.IsEnabled = false;   // not twice at once
        AReportState.Visibility = Visibility.Collapsed;   // what the last press came to is not left up beside the next
        try
        {
            string version = VersionOf(typeof(AboutWindow).Assembly);
            DateTime now = UtcNow();
            string? report = await Task.Run(() => SupportReportFile.Make(_programDir, version, now, LogCheck, SharingPart));
            if (report is null)
            {
                ShowReportState(LogsAreOff() ? SupportReportFile.NothingBecauseOff : SupportReportFile.NothingYet);
                return;
            }
            string? path = (ChooseFile ?? ChooseWithSaveBox)(SupportReportFile.SuggestedName);
            if (path is null) { return; }   // they cancelled: nothing to say
            ShowReportState(await Task.Run(() => SupportReportFile.Write(path, report)));
        }
        finally
        {
            AReport.IsEnabled = true;
            _ = AReport.Focus();   // keyboard focus stays on the button that was pressed
        }
    }

    private string? ChooseWithSaveBox(string suggested)
    {
        Microsoft.Win32.SaveFileDialog box = SaveBox(suggested, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        bool? chosen;
        using (ModalOwner.Hold(this)) { chosen = (ShowSaveBox ?? (b => b.ShowDialog(this)))(box); }   // About, and what is under it, are off while the box is up, for a screen reader too (issue sgc-labs/Chappaai#325)
        return chosen == true ? box.FileName : null;
    }

    /// <summary>Shows Windows' save box and says whether a file was chosen; Windows' own box unless a test swaps it for one that does not open.</summary>
    internal Func<Microsoft.Win32.SaveFileDialog, bool?>? ShowSaveBox { get; set; }

    /// <summary>
    /// The save box for the record, as it is shown (not shown here, so a test reads what it says): titled with the button's own words (issue sgc-labs/Chappaai#252), offering the record's name as a text file, asking
    /// before it replaces a file, and opening in Documents.
    /// </summary>
    /// <param name="suggested">The file name offered.</param>
    /// <param name="documents">The person's Documents folder, or empty when Windows gives none.</param>
    internal static Microsoft.Win32.SaveFileDialog SaveBox(string suggested, string documents) => new()
    {
        Title = SupportReportFile.ButtonLabel,
        FileName = suggested,
        DefaultExt = ".txt",
        AddExtension = true,
        Filter = "Text file (*.txt)|*.txt",
        OverwritePrompt = true,
        InitialDirectory = SupportReportFile.StartFolder(documents),
    };

    private void ShowReportState(string sentence)
    {
        // shown first, then said (issue #63): a collapsed block is not in what a screen reader sees, and WPF raises no
        // live-region change for a Text change by itself. Always, because the same sentence can come again on the next press.
        AReportState.Visibility = Visibility.Visible;
        LiveRegion.Say(AReportState, sentence, always: true);
    }

    /// <summary>Said while About asks whether a newer version is out (#111).</summary>
    internal const string CheckingText = "Checking…";

    /// <summary>Said when this is the newest version.</summary>
    internal const string NewestText = "This is the newest version.";

    /// <summary>Said when the list of releases could not be read: offline, an error, or an answer that was not as expected.</summary>
    internal const string CouldNotCheckText = "Could not check. Try again later.";

    /// <summary>Asks for the newest published version; null when it could not be found. <see cref="ReleaseCheck.NewestAsync"/> unless a test sets its own.</summary>
    internal Func<CancellationToken, Task<ReleaseVersion?>> CheckReleases { get; init; } = ReleaseCheck.NewestAsync;

    /// <summary>The app's news of a newer version, shared with the main window and the tray; a window of its own when About is opened by itself (a test).</summary>
    internal ReleaseNews News
    {
        get => _news;
        init
        {
            _news.Found -= _found;
            _news = value;
            _news.Found += _found;
            ShowNewer();   // one found before the window was made is on show from the start
        }
    }

    private ReleaseNews _news = new();
    private readonly EventHandler _found;

    /// <summary>The words on the button that gets a newer version, under this copy's own version.</summary>
    internal static string GetVersionText(ReleaseVersion newer) => "Get version " + newer;

    /// <summary>
    /// Once a newer version is known, the button that gets it stands under the version in place of the check. A keyboard that was on the check moves with it, so a
    /// screen reader says what is there now; a find by the timed check is said by the main window.
    /// </summary>
    private void ShowNewer()
    {
        if (News.Newer is not { } newer) { return; }
        bool wasOnCheck = ACheckNew.IsKeyboardFocused;
        AGetNew.Content = GetVersionText(newer);
        AGetNew.Visibility = Visibility.Visible;   // shown before it takes the focus, so it can
        ACheckNew.Visibility = Visibility.Collapsed;
        ANewState.Visibility = Visibility.Collapsed;
        if (wasOnCheck) { _ = AGetNew.Focus(); }
    }

    /// <summary>Opens the fixed download page; the main window's own when it opens About.</summary>
    internal Action OpenDownloadPage { get; init; } = MainWindow.OpenTheDownloadPage;

    private readonly CancellationToken _closing;
    private readonly Action _close;

    private async void OnCheckNew(object sender, RoutedEventArgs e) => await CheckNewAsync();

    /// <summary>
    /// The "Check for a newer version" button: one request for the list of releases, then either the button that gets the newer version in its place, or what it came to
    /// said under it. Never throws; nothing alarming is said when it cannot check.
    /// </summary>
    internal async Task CheckNewAsync()
    {
        if (!ACheckNew.IsEnabled) { return; }
        ACheckNew.IsEnabled = false;   // not twice at once
        ShowNewState(CheckingText);
        string said;
        try
        {
            ReleaseVersion? newest = await CheckReleases(_closing);
            if (_closing.IsCancellationRequested) { return; }
            if (newest is null || !News.KnowsRunning) { said = CouldNotCheckText; }   // without this copy's own version, nothing can be compared
            else
            {
                _ = News.Offer(newest);   // the main window's card and the tray hear of it too
                said = NewestText;
            }
        }
        catch (OperationCanceledException) { return; }   // the window was closed while it asked
        catch (Exception e) when (e is not OutOfMemoryException) { said = CouldNotCheckText; }
        finally
        {
            if (!_closing.IsCancellationRequested) { ACheckNew.IsEnabled = true; }
        }
        if (News.Newer is not null)
        {
            ShowNewer();
            FocusUnlessMoved(AGetNew);   // the pressed button is gone, so the keyboard goes to the one in its place, which says the newer version
            return;
        }
        FocusUnlessMoved(ACheckNew);   // keyboard focus stays on the button that was pressed
        ShowNewState(said);
    }

    /// <summary>Puts the keyboard on <paramref name="to"/>, unless the person moved it to something else in the window while it asked (which can take ten seconds).</summary>
    private void FocusUnlessMoved(Button to)
    {
        if (FocusManager.GetFocusedElement(this) is UIElement { IsEnabled: true, IsVisible: true } now && now != this && now != ACheckNew) { return; }
        _ = to.Focus();
    }

    private void ShowNewState(string sentence)
    {
        ANewState.Visibility = Visibility.Visible;
        LiveRegion.Say(ANewState, sentence, always: true);   // again, if the same answer comes again on the next press
    }

    private void OnGetNew(object sender, RoutedEventArgs e) => OpenDownloadPage();

    internal void OnLicence(object sender, RoutedEventArgs e) => Open(StartFor(_programDir, "LICENSE", LicenceOnline), LicenceOnline);

    internal void OnSource(object sender, RoutedEventArgs e) => Open(new ProcessStartInfo(SourceOnline) { UseShellExecute = true }, SourceOnline);

    internal void OnLegalFaq(object sender, RoutedEventArgs e) => Open(new ProcessStartInfo(SafetyAnswers.LegalFaq) { UseShellExecute = true }, SafetyAnswers.LegalFaq);

    internal void OnNotices(object sender, RoutedEventArgs e) => Open(StartFor(_programDir, "THIRD-PARTY-NOTICES.md", NoticesOnline), NoticesOnline);
}
