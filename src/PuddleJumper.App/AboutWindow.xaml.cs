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
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App;

/// <summary>
/// The About window: the mark, name and version, the update to a newer version, answers to "Is it safe for me?", what is new, and the buttons for getting help.
/// The licence, source, notices and small print (the GPL-3.0 notice, and that it is not the Tor Project's) sit behind a closed disclosure.
/// </summary>
public partial class AboutWindow : Window
{
    /// <summary>The notice GPL-3.0 section 0 asks for: copyright, no warranty, the right to pass it on.</summary>
    internal const string LegalText = "Copyright (C) 2026 SGC Labs contributors. This program comes with ABSOLUTELY NO WARRANTY. " +
        "This is free software, and you are welcome to redistribute it under the terms of the GNU General Public License, version 3 or later.";

    /// <summary>The one line About shows on what Puddle Jumper is. The design caps the window at 59 words (section 10), so the fuller account is behind Learn more in the main window before the first start.</summary>
    internal const string Sentence = "Lets people whose internet is censored connect through this PC.";

    /// <summary>The words of <see cref="Sentence"/> that stay on one line.</summary>
    private const string LastOfTheSentence = "connect through this PC.";

    /// <summary>Whose Snowflake is, and that Puddle Jumper is not the Tor Project's; shown in the small print.</summary>
    internal const string SnowflakeText = "Puddle Jumper uses Snowflake, from the Tor Project, but is not made or endorsed by the Tor Project.";

    /// <summary>The GNU copy of the licence, opened when LICENSE is not beside the program.</summary>
    internal const string LicenceOnline = "https://www.gnu.org/licenses/gpl-3.0.html";

    /// <summary>Where this program's source is.</summary>
    internal const string SourceOnline = "https://github.com/sgc-labs/PuddleJumper";

    /// <summary>GitHub's page of forms for this repository: a problem, or a security problem in private.</summary>
    internal const string ReportOnline = SourceOnline + "/issues/new/choose";

    /// <summary>The line under Save a log file and Report a problem, true of both: the file is only written, and the other button only opens a page. A report on GitHub is public.</summary>
    internal const string ReportLine = "Nothing is sent by itself. Reports are public.";

    /// <summary>The notices for other software, opened when the file is not beside the program.</summary>
    internal const string NoticesOnline = SourceOnline + "/blob/main/THIRD-PARTY-NOTICES.md";

    /// <summary>Every change in every version, on the project's own page.</summary>
    internal const string ChangesOnline = SourceOnline + "/blob/main/CHANGELOG.md";

    private readonly Func<ProcessStartInfo, Process?> _start;
    private readonly string _programDir;
    private readonly Func<bool> _prefersStill;
    private readonly PropertyChangedEventHandler _motionChanged;
    private readonly EventHandler _tierChanged;
    private bool _watching;
    private IDisposable? _seen;
    private bool _markHigh;

    /// <summary>Builds the window. Links open through <see cref="AsThePerson.Start"/>, so they never run with administrator rights,
    /// and LICENSE is looked for in the program directory.</summary>
    public AboutWindow() : this(new ReleaseNews()) { }

    /// <summary>The same with the app's news of a newer version, shared with the main window and the tray.</summary>
    internal AboutWindow(ReleaseNews news) : this(AsThePerson.Start, AppContext.BaseDirectory, PuddleJumperMark.PrefersStill, news) { }

    /// <summary>Builds the window; <paramref name="start"/> opens a file or address (<see cref="AsThePerson.Start"/>, never with administrator rights, outside the tests) and <paramref name="programDir"/> is where LICENSE would be.</summary>
    internal AboutWindow(Func<ProcessStartInfo, Process?> start, string programDir) : this(start, programDir, PuddleJumperMark.PrefersStill) { }

    /// <summary>Builds the window, asking <paramref name="prefersStill"/> whether the mark should be still (<see cref="PuddleJumperMark.PrefersStill"/> outside the tests).</summary>
    internal AboutWindow(Func<ProcessStartInfo, Process?> start, string programDir, Func<bool> prefersStill) : this(start, programDir, prefersStill, new ReleaseNews()) { }

    /// <summary>Builds the window with everything given.</summary>
    internal AboutWindow(Func<ProcessStartInfo, Process?> start, string programDir, Func<bool> prefersStill, ReleaseNews news)
    {
        News = news;
        BrandWindow.Prepare(this);   // a window with no application look (a test) wears one of its own
        InitializeComponent();
        WindowBar.Give(this, PuddleJumperMark.Image, over: BarOver.Band);
        AOpenNew.Content = UpdatedWhileOpen.Button;
        AOpenNew.Click += (_, _) => OpenNewVersion();
        _start = start;
        _programDir = programDir;
        _prefersStill = prefersStill;
        CancellationTokenSource closing = new();
        _closing = closing.Token;
        _close = closing.Cancel;
        _updateChanged = (_, _) => ShowNewer();
        UpdateNotice notice = new(News.Update, () => OpenDownloadPage());   // before the window's own handler: its words are the new ones when that is called
        (_notice, _noticeDone) = (notice, notice.Dispose);
        News.Update.Changed += _updateChanged;
        ShowNewer();   // one found before the window was made is on show from the start
        _motionChanged = OnSystemParameterChanged;
        _tierChanged = (_, _) => RefreshMotion();
        _seen = BrandMotion.WatchSeen(this, UpdateMotion);   // shown or hidden, minimised or restored, the PC locked or disconnected: the mark moves only while someone can see it
        AVersion.Text = "Version " + VersionOf(typeof(AboutWindow).Assembly);
        AWhat.Text = Sentence.Replace(LastOfTheSentence, LastOfTheSentence.Replace(' ', '\u00A0'), StringComparison.Ordinal);   // the line breaks before it, not one word from the end
        AutomationProperties.SetName(AWhat, Sentence);
        AReportAbout.Text = ReportLine;
        ALegal.Text = LegalText;
        ASnowflake.Text = SnowflakeText;
        AddAnswers(SafetyAnswers.All);
        ShowChanges(WhatsNew.Running);
        ScrollAccess.FitToScreen(this);
        ABehind.Follow(AScroll, ABanner);
        ScrollAccess.KeyboardReachable(AScroll, "About Puddle Jumper, scrolling text");
        SetMark();
    }

    /// <summary>Fills "Is it safe for me?": each question a heading with its answer under it, and the legal FAQ button right under the answer about the law.</summary>
    private void AddAnswers(IReadOnlyList<SafetyAnswers.Answer> answers)
    {
        AAnswers.Children.Clear();
        foreach (SafetyAnswers.Answer answer in answers)
        {
            TextBlock question = DialogLook.Line(this, "Brand.Style.Text.Subtitle", answer.Question, top: AAnswers.Children.Count == 0 ? 4 : 12);
            Heading.SetLevel(question, 2);
            _ = AAnswers.Children.Add(question);
            _ = AAnswers.Children.Add(DialogLook.Line(this, "Brand.Style.Text.Secondary", answer.Reply, top: 2));
            if (answer == SafetyAnswers.Legal) { _ = AAnswers.Children.Add(ALegalFaq); }
        }
    }

    /// <summary>The most lines "What's new" shows: the rest are behind All changes.</summary>
    internal const int MostNews = 4;

    /// <summary>Fills "What's new" with the first lines of <paramref name="entry"/>, the file's bold kept. Hidden when there is none (a build of its own, or a version that added nothing).</summary>
    internal void ShowChanges(WhatsNew? entry)
    {
        ANewsLines.Children.Clear();
        ANews.Visibility = entry is null ? Visibility.Collapsed : Visibility.Visible;
        if (entry is null) { return; }
        ANews.Header = WhatsNew.Title;
        AutomationProperties.SetName(ANews, WhatsNew.Title);
        foreach (string text in entry.Added.Take(MostNews))
        {
            TextBlock line = DialogLook.Line(this, "Brand.Style.Text.Secondary", string.Empty, top: ANewsLines.Children.Count == 0 ? 4 : 8);
            foreach ((string words, bool bold) in WhatsNew.Spans(text))
            {
                line.Inlines.Add(new System.Windows.Documents.Run(words) { FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal });
            }
            AutomationProperties.SetName(line, WhatsNew.Spoken(text));   // a line built from runs has no Text of its own: a screen reader is given the whole line as its name
            _ = ANewsLines.Children.Add(line);
        }
    }

    /// <summary>The lines under "What's new", top to bottom, each as a screen reader is given it.</summary>
    internal IReadOnlyList<string> Changes => [.. ANewsLines.Children.OfType<TextBlock>().Select(AutomationProperties.GetName)];

    /// <summary>True to open "What's new" as the window shows, in view, with the keyboard on its header; set by the main window's What's new.</summary>
    internal bool OpensWhatsNew { get; init; }

    /// <summary>
    /// Opens "What's new" with the keyboard on its header, as if the person had pressed it; nothing when the window has no entry. The disclosure scrolls what it opened
    /// into view by itself (sgc-shared's ScrollAccess.RevealWhenOpened). The keyboard is put on the header before it opens, so a request to bring the header into view, made
    /// when it takes the keyboard, comes before the reveal's and cannot undo it (DisclosureRevealTests opens it so, with the keyboard really on the header).
    /// </summary>
    internal void OpenWhatsNew()
    {
        if (ANews.Visibility != Visibility.Visible) { return; }
        ANews.ApplyTemplate();
        if (ANews.Template?.FindName("AHeader", ANews) is UIElement header) { FocusManager.SetFocusedElement(this, header); }
        ANews.IsExpanded = true;
    }

    /// <summary>Makes the answers the ones a standard account gets (<see cref="SafetyAnswers.ForStandardAccount"/>).</summary>
    internal void ForStandardAccount() => AddAnswers(SafetyAnswers.ForStandardAccount);

    /// <summary>The questions behind "Is it safe for me?", each with its answer, top to bottom.</summary>
    internal IReadOnlyList<string> Answers => [.. AAnswers.Children.OfType<TextBlock>().Select(t => t.Text).Chunk(2).Select(pair => string.Join(' ', pair))];

    /// <summary>The mark now shown, moving or still.</summary>
    internal PuddleJumperMark? Mark { get; private set; }

    /// <summary>True while the window listens for Windows' animation settings changing: from shown until closed.</summary>
    internal bool IsWatchingMotionSettings => _watching;

    /// <summary>Redraws the mark only when it would then look different, so a moving mark does not restart its cycle: in high contrast it is still whatever the animation settings say.</summary>
    internal void RefreshMotion()
    {
        if (!_watching || Mark is null) { return; }
        if ((_markHigh || _prefersStill()) != Mark.IsStill) { SetMark(); }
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
        News.Update.Changed -= _updateChanged;        // the news outlives the window: it lets go of it
        _noticeDone();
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

    /// <summary>High contrast went on or off while the window is open: the mark is drawn again, in one colour or in its own.</summary>
    private void RedrawMark()
    {
        if (!_watching || Contrast.IsHigh == _markHigh) { return; }   // not when nothing changed: a moving mark does not start its cycle again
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
            ShowResult(null);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            ShowResult(AProblem);   // shown before it is said: a hidden line is not in what a screen reader sees
            LiveRegion.Say(AProblem, DidNotOpenText + "\n" + online, always: true);   // again, if it happens again. The address starts its own line, so it never breaks right after its two slashes
            InView(AProblemRow);
        }
    }

    /// <summary>Said when a page or file did not open, with its address on a line of its own under it.</summary>
    internal const string DidNotOpenText = "The page did not open. Try again, or go to";

    /// <summary>Puts what a press came to in the place of the line under the two buttons for getting help, or brings that line back. Only one of them is ever on show.</summary>
    private void ShowResult(FrameworkElement? result)
    {
        AReportState.Visibility = result == AReportState ? Visibility.Visible : Visibility.Collapsed;
        AProblemRow.Visibility = AProblem.Visibility = result == AProblem ? Visibility.Visible : Visibility.Collapsed;
        AReportAbout.Visibility = result is null ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Scrolls a result into view: the button may be in view while the line under it is not, or, for a link further up, neither.</summary>
    private static void InView(FrameworkElement result)
    {
        result.UpdateLayout();
        result.BringIntoView();
    }

    /// <summary>Asks the person where to save the report, offering a name; the path chosen, or null when they cancel. The real one is Windows' own save box.</summary>
    internal Func<string, string?>? ChooseFile { get; set; }

    /// <summary>Why a folder may not be trusted to hold the helper's log, or null; null here means the real check (<see cref="Sgc.Core.AdminOnly.CheckChain"/>).</summary>
    internal Func<string, string?>? LogCheck { get; set; }

    /// <summary>True when logs are turned off in Settings: nothing is saved then unless the helper has something recorded. Reads the proxy's settings file unless a test replaces it.</summary>
    internal Func<bool> LogsAreOff { get; set; } = () => PuddleJumper.Core.SnowflakeLogChoice.TurnedOff(PuddleJumper.Core.SnowflakeProxy.ConfPath);

    /// <summary>The report's part about the sharing program; this PC's unless a test replaces it.</summary>
    internal Func<string> SharingPart { get; set; } = PuddleJumper.Core.SharingRecord.ThisPc;

    /// <summary>The time a report is made (UTC); the clock unless a test says otherwise.</summary>
    internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

    private async void OnReport(object sender, RoutedEventArgs e) => await SaveReportSafelyAsync();

    /// <inheritdoc />
    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (OpensWhatsNew) { OpenWhatsNew(); }
    }

    /// <summary>Saves the record as its button does; what it came to is said beside the button, and nothing is ever thrown.</summary>
    internal async Task SaveReportSafelyAsync()
    {
        try { await SaveReportAsync(); }
        catch (Exception)
        {
            if (!_closing.IsCancellationRequested) { ShowReportState(SupportReportFile.NotSaved); }   // never an unhandled error from a button
        }
    }

    /// <summary>
    /// Saves the support report where the person chooses. Reads the log and writes the file off the UI thread,
    /// and asks nothing when there is nothing to report. Closed meanwhile, the window asks and says nothing more; a file the person chose is still written.
    /// </summary>
    internal async Task SaveReportAsync()
    {
        AReport.IsEnabled = false;   // not twice at once
        ShowResult(null);   // what the last press came to is not left up beside the next
        string cameTo;
        try
        {
            string version = VersionOf(typeof(AboutWindow).Assembly);
            DateTime now = UtcNow();
            string? report = await Task.Run(() => SupportReportFile.Make(_programDir, version, now, LogsAreOff, LogCheck, SharingPart));
            if (_closing.IsCancellationRequested) { return; }
            if (report is null) { cameTo = SupportReportFile.NothingBecauseOff; }
            else
            {
                string? path = (ChooseFile ?? ChooseWithSaveBox)(SupportReportFile.SuggestedName);
                if (path is null) { return; }   // they cancelled: nothing to say
                cameTo = await Task.Run(() => SupportReportFile.Write(path, report));
            }
        }
        finally
        {
            if (!_closing.IsCancellationRequested)
            {
                AReport.IsEnabled = true;
                _ = AReport.Focus();   // keyboard focus stays on the button that was pressed
            }
        }
        // Said last: a screen reader that says the button as the keyboard comes back to it would cut short a sentence that came before.
        if (!_closing.IsCancellationRequested) { ShowReportState(cameTo); }
    }

    private string? ChooseWithSaveBox(string suggested)
    {
        Microsoft.Win32.SaveFileDialog box = SaveBox(suggested, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        bool? chosen;
        using (ModalOwner.Hold(this)) { chosen = (ShowSaveBox ?? (b => b.ShowDialog(this)))(box); }   // About, and what is under it, are off while the box is up, for a screen reader too
        return chosen == true ? box.FileName : null;
    }

    /// <summary>Shows Windows' save box and says whether a file was chosen; Windows' own box unless a test swaps it for one that does not open.</summary>
    internal Func<Microsoft.Win32.SaveFileDialog, bool?>? ShowSaveBox { get; set; }

    /// <summary>
    /// Builds the report's save box without showing it, so a test can read it: titled with the button's words,
    /// a .txt file, asks before replacing a file, and opens in Documents.
    /// </summary>
    /// <param name="documents">The Documents folder, or empty when Windows gives none.</param>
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

    internal void ShowReportState(string sentence)
    {
        // Show it before saying it: a screen reader skips a collapsed block, and WPF raises no
        // live-region change for a Text change by itself. Always, since the same sentence can repeat.
        ShowResult(AReportState);
        LiveRegion.Say(AReportState, sentence, always: true);
        InView(AReportState);
    }

    /// <summary>Shown while About checks for a newer version.</summary>
    internal const string CheckingText = "Checking…";

    internal const string NewestText = "This is the newest version.";

    /// <summary>Said when the list of releases could not be read: offline, an error, or an answer that was not as expected.</summary>
    internal const string CouldNotCheckText = "Could not check. Try again later.";

    /// <summary>Said by a copy whose own version was withdrawn, when nothing newer is out.</summary>
    internal const string WithdrawnText = "This version was withdrawn.";

    /// <summary>The app's news of a newer version, shared with the main window and the tray; its own when About is opened by itself (a test).</summary>
    internal ReleaseNews News { get; }

    private readonly EventHandler _updateChanged;

    /// <summary>The words on the button that updates to a newer version, under this copy's own version.</summary>
    internal static string UpdateText(ReleaseVersion newer) => "Update to " + newer;

    /// <summary>The words on the button when this copy cannot update itself: it opens the download page.</summary>
    internal static string GetVersionText(ReleaseVersion newer) => "Get newer version " + newer;

    /// <summary>Whether the button for the newer version only opens the download page: this copy cannot update itself, or the setup could not be started.</summary>
    private bool OnlyThePage => News.Update.Step is UpdateStep.PageOnly or UpdateStep.NotStarted;

    /// <summary>What a screen reader says the button does when it opens the download page.</summary>
    internal const string GetVersionHelp = "Opens the download page in your browser.";

    /// <summary>What a screen reader says of the button that updates: a newer version is out, and what comes after the press.</summary>
    internal static string UpdateHelp(ReleaseVersion newer) => $"Version {newer} is out. Windows asks for your permission.";

    private readonly INotice _notice;   // the update in words, the same as the main window's
    private readonly Action _noticeDone;
    private string? _toldOfUpdate;           // what was last said of it under the button; null when the line there is not of the update

    /// <summary>
    /// Replaces the check button with the one for the newer version, and back when there is none any more, with how far the update is under it. Keyboard focus on
    /// the check moves with it, so a screen reader reads the new button. The main window announces finds by the timed check.
    /// </summary>
    private void ShowNewer()
    {
        UpdateStep step = News.Update.Step;
        ReleaseVersion? newer = step == UpdateStep.None ? null : News.Update.Version;
        bool wasOnCheck = ACheckNew.IsKeyboardFocused || AOpenPage.IsKeyboardFocused || AOpenNew.IsKeyboardFocused, wasOnGet = AGetNew.IsKeyboardFocused;
        if (newer is not null)
        {
            AGetNew.Content = OnlyThePage ? GetVersionText(newer) : UpdateText(newer);
            AutomationProperties.SetHelpText(AGetNew, OnlyThePage ? GetVersionHelp : UpdateHelp(newer));
            AOpenPage.Visibility = AOpenNew.Visibility = Visibility.Collapsed;
        }
        AGetNew.IsEnabled = step is not (UpdateStep.Downloading or UpdateStep.SetupStarting or UpdateStep.SetupOpen);   // on its way already
        (newer is null ? ACheckNew : AGetNew).Visibility = Visibility.Visible;   // shown before it takes the focus, so it can
        (newer is null ? AGetNew : ACheckNew).Visibility = Visibility.Collapsed;
        // one blue button in the window: the update while it can be pressed, else Close, which Enter presses in either case
        AClose.SetResourceReference(StyleProperty, newer is not null && AGetNew.IsEnabled ? "Brand.Style.Button.Secondary" : "Brand.Style.Button.Primary");
        ShowProgress(step);
        if (newer is null) { if (wasOnGet) { _ = ACheckNew.Focus(); } }
        else if (wasOnCheck) { _ = AGetNew.Focus(); }
        else if (wasOnGet && !AGetNew.IsEnabled) { _ = AClose.Focus(); }
    }

    /// <summary>How far the update is, under its button; nothing while it only waits for the press. A screen reader hears each step once, and no percentages.</summary>
    private void ShowProgress(UpdateStep step)
    {
        NoticeWords? words = step is UpdateStep.None or UpdateStep.Found or UpdateStep.PageOnly ? null : _notice.Words;
        if (words is null)
        {
            if (_toldOfUpdate is not null || step != UpdateStep.None) { ANewState.Visibility = ANewRow.Visibility = Visibility.Collapsed; }   // a check's own answer stays
            _toldOfUpdate = null;
            return;
        }
        if (words.News == _toldOfUpdate) { ANewState.Text = words.Text; return; }   // only the number is another
        _toldOfUpdate = words.News;
        ShowNewState(words.Text, step is UpdateStep.Stopped or UpdateStep.FailedCheck or UpdateStep.NoSpace or UpdateStep.NotStarted ? SummaryLevel.Problem : null);
    }

    /// <summary>Opens the installed copy and ends this one, when an installer replaced the app while it was open. Tests replace it.</summary>
    internal Action OpenNewVersion { get; set; } = UpdatedWhileOpen.OpenNew;

    /// <summary>Opens the fixed download page; the main window's own when it opens About.</summary>
    internal Action OpenDownloadPage { get; init; } = MainWindow.OpenTheDownloadPage;

    private readonly CancellationToken _closing;
    private readonly Action _close;

    private async void OnCheckNew(object sender, RoutedEventArgs e) => await CheckNewAsync();

    /// <summary>
    /// Handles "Check for a newer version": one request for the release list, then shows the button for the newer version or says the result.
    /// Never throws, and says nothing alarming when it cannot check.
    /// </summary>
    internal async Task CheckNewAsync()
    {
        if (!ACheckNew.IsEnabled) { return; }
        ACheckNew.IsEnabled = false;   // not twice at once
        AOpenPage.Visibility = AOpenNew.Visibility = Visibility.Collapsed;
        ShowNewState(CheckingText, null);
        string said;
        try
        {
            UpdateAnswer answer = await News.Update.CheckAsync(_closing);   // the main window's line and the tray hear of a newer one too
            if (_closing.IsCancellationRequested) { return; }
            said = answer switch   // "newest" only when that is known; a newer one is shown below
            {
                UpdateAnswer.UpToDate => NewestText,
                UpdateAnswer.OpenAgain => UpdatedWhileOpen.Sentence,
                UpdateAnswer.Withdrawn => WithdrawnText,
                _ => CouldNotCheckText,
            };
        }
        catch (OperationCanceledException) { return; }   // the window was closed while it asked
        catch (Exception e) when (e is not OutOfMemoryException) { said = CouldNotCheckText; }
        finally
        {
            if (!_closing.IsCancellationRequested) { ACheckNew.IsEnabled = true; }
        }
        if (News.Update.Step != UpdateStep.None)
        {
            ShowNewer();
            if (!FocusUnlessMoved(AGetNew)) { LiveRegion.Announce(AGetNew); }   // the pressed button is gone, so the keyboard goes to the one in its place, which says the newer version; a person who moved on is told
            return;
        }
        bool openNew = said == UpdatedWhileOpen.Sentence;
        AOpenNew.Visibility = openNew ? Visibility.Visible : Visibility.Collapsed;   // before it takes the focus, so it can
        _ = FocusUnlessMoved(openNew ? AOpenNew : ACheckNew);   // keyboard focus stays on the button that was pressed, or goes to the one the answer asks for
        ShowNewState(said, said switch { NewestText => SummaryLevel.Good, UpdatedWhileOpen.Sentence => SummaryLevel.Warning, _ => SummaryLevel.Problem });
        AOpenPage.Visibility = said is CouldNotCheckText or WithdrawnText ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// Puts the keyboard on <paramref name="to"/>, unless the person moved it to something else in the window while it asked (which can take ten seconds). Where
    /// About scrolls, Windows moves it from the pressed button, which is off while it asks, to the scrolling area: that is not the person's doing. False when they moved it.
    /// </summary>
    private bool FocusUnlessMoved(Button to)
    {
        if (FocusManager.GetFocusedElement(this) is UIElement { IsEnabled: true, IsVisible: true } now && now != this && now != ACheckNew && now != AScroll) { return now == to; }
        _ = to.Focus();
        return true;
    }

    /// <summary>Says what the check or the update is doing or came to. A shape goes with what went well or wrong, none with what is still going on.</summary>
    private void ShowNewState(string sentence, SummaryLevel? level)
    {
        if (level is { } shape) { ANewMark.Level = shape; }
        ANewMark.Visibility = level is null ? Visibility.Collapsed : Visibility.Visible;
        ANewState.Visibility = ANewRow.Visibility = Visibility.Visible;
        LiveRegion.Say(ANewState, sentence, always: true);   // again, if the same answer comes again on the next press
    }

    /// <summary>The button for the newer version: starts the update, whose steps are then said under it, or opens the download page for a copy that cannot update itself.</summary>
    private void OnGetNew(object sender, RoutedEventArgs e)
    {
        if (OnlyThePage) { OpenDownloadPage(); return; }
        AppUpdate update = News.Update;
        _ = update.Step switch
        {
            UpdateStep.Ready => update.InstallAsync(),
            UpdateStep.Found or UpdateStep.Stopped or UpdateStep.FailedCheck or UpdateStep.NoSpace => update.UpdateAsync(),
            _ => Task.CompletedTask,
        };
    }

    private void OnOpenPage(object sender, RoutedEventArgs e) => OpenDownloadPage();

    internal void OnLicence(object sender, RoutedEventArgs e) => Open(StartFor(_programDir, "LICENSE", LicenceOnline), LicenceOnline);

    internal void OnSource(object sender, RoutedEventArgs e) => Open(new ProcessStartInfo(SourceOnline) { UseShellExecute = true }, SourceOnline);

    internal void OnReportProblem(object sender, RoutedEventArgs e) => Open(new ProcessStartInfo(ReportOnline) { UseShellExecute = true }, ReportOnline);

    internal void OnAllChanges(object sender, RoutedEventArgs e) => Open(new ProcessStartInfo(ChangesOnline) { UseShellExecute = true }, ChangesOnline);

    internal void OnLegalFaq(object sender, RoutedEventArgs e) => Open(new ProcessStartInfo(SafetyAnswers.LegalFaq) { UseShellExecute = true }, SafetyAnswers.LegalFaq);

    internal void OnNotices(object sender, RoutedEventArgs e) => Open(StartFor(_programDir, "THIRD-PARTY-NOTICES.md", NoticesOnline), NoticesOnline);
}
