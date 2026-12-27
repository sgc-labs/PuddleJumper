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
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App;

/// <summary>The small print (the GPL-3.0 notice, and that the app is not the Tor Project's) sits behind a closed disclosure.</summary>
public partial class AboutWindow : Window
{
    /// <summary>The notice GPL-3.0 section 0 asks for.</summary>
    internal const string LegalText = "Copyright (C) 2026 SGC Labs contributors. This program comes with ABSOLUTELY NO WARRANTY. " +
        "This is free software, and you are welcome to redistribute it under the terms of the GNU General Public License, version 3 or later.";

    /// <summary>
    /// The design caps the window's words (section 10), so the fuller account is behind Learn more in the main window before the first
    /// start.
    /// </summary>
    internal const string Sentence = "Lets people whose internet is censored connect through this PC.";

    /// <summary>The words of <see cref="Sentence"/> that stay on one line.</summary>
    private const string LastOfTheSentence = "connect through this PC.";

    internal const string SnowflakeText = "Puddle Jumper uses Snowflake, from the Tor Project, but is not made or endorsed by the Tor Project.";

    /// <summary>Opened when LICENSE is not beside the program.</summary>
    internal const string LicenceOnline = "https://www.gnu.org/licenses/gpl-3.0.html";

    internal const string SourceOnline = "https://github.com/sgc-labs/PuddleJumper";

    /// <summary>GitHub's forms for this repository: a problem, or a security problem in private.</summary>
    internal const string ReportOnline = SourceOnline + "/issues/new/choose";

    /// <summary>
    /// Under Save a log file and Report a problem, and true of both: the file is only written, and the other button only opens a page.
    /// </summary>
    internal const string ReportLine = "Nothing is sent by itself. Reports are public.";

    /// <summary>Opened when the file is not beside the program.</summary>
    internal const string NoticesOnline = SourceOnline + "/blob/main/THIRD-PARTY-NOTICES.md";

    internal const string ChangesOnline = SourceOnline + "/blob/main/CHANGELOG.md";

    private readonly Func<ProcessStartInfo, Process?> _start;
    private readonly string _programDir;
    private readonly Func<bool> _prefersStill;
    private readonly PropertyChangedEventHandler _motionChanged;
    private readonly EventHandler _tierChanged;
    private bool _watching;
    private IDisposable? _seen;
    private bool _markHigh;

    public AboutWindow() : this(new ReleaseNews()) { }

    /// <param name="news">Shared with the main window and the tray.</param>
    internal AboutWindow(ReleaseNews news) : this(AsThePerson.Start, AppContext.BaseDirectory, PuddleJumperMark.PrefersStill, news) =>
        Away = Task.Run;   // Windows can take seconds to open a page

    /// <param name="start">Opens a file or address: <see cref="AsThePerson.Start"/> outside the tests, so never with administrator
    /// rights.</param>
    /// <param name="programDir">Where LICENSE would be.</param>
    internal AboutWindow(Func<ProcessStartInfo, Process?> start, string programDir) : this(start, programDir, PuddleJumperMark.PrefersStill) { }

    internal AboutWindow(Func<ProcessStartInfo, Process?> start, string programDir, Func<bool> prefersStill) : this(start, programDir, prefersStill, new ReleaseNews()) { }

    internal AboutWindow(Func<ProcessStartInfo, Process?> start, string programDir, Func<bool> prefersStill, ReleaseNews news)
    {
        News = news;
        BrandWindow.Prepare(this);   // a test has no application look
        InitializeComponent();
        WindowBar.Give(this, PuddleJumperMark.Image, over: BarOver.Band);
        AOpenNew.Content = UpdatedWhileOpen.Button;
        AOpenNew.Click += (_, _) => OpenNewVersion();
        _start = start;
        _programDir = programDir;
        _prefersStill = prefersStill;
        CancellationTokenSource closing = new();
        _closing = closing.Token;
        _close = () =>
        {
            closing.Cancel();
            closing.Dispose();
        };
        _updateChanged = (_, _) => ShowNewer();
        UpdateNotice notice = new(News.Update, OpenDownloadPage);   // before the window's own handler, which reads its words
        (_notice, _noticeDone) = (notice, notice.Dispose);
        News.Update.Changed += _updateChanged;
        ShowNewer();   // one found before the window was made
        _motionChanged = OnSystemParameterChanged;
        _tierChanged = (_, _) => RefreshMotion();
        _seen = BrandMotion.WatchSeen(this, UpdateMotion);   // the mark moves only while someone can see it
        AVersion.Text = "Version " + VersionOf(typeof(AboutWindow).Assembly);
        // the line breaks before it, not one word from the end
        AWhat.Text = Sentence.Replace(LastOfTheSentence, LastOfTheSentence.Replace(' ', '\u00A0'), StringComparison.Ordinal);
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

    /// <summary>Each question a heading with its answer under it, and the legal FAQ button right under the answer about the law.</summary>
    private void AddAnswers(IReadOnlyList<SafetyAnswers.Answer> answers)
    {
        AAnswers.Children.Clear();
        foreach (SafetyAnswers.Answer answer in answers)
        {
            int top = AAnswers.Children.Count == 0 ? 4 : 12;
            TextBlock question = DialogLook.Line(this, "Brand.Style.Text.Section", answer.Question, top);
            Heading.SetLevel(question, 2);
            _ = AAnswers.Children.Add(question);
            _ = AAnswers.Children.Add(DialogLook.Line(this, "Brand.Style.Text.Secondary", answer.Reply, top: 4));
            if (answer == SafetyAnswers.Legal) { _ = AAnswers.Children.Add(ALegalFaq); }
        }
    }

    /// <summary>The rest are behind All changes.</summary>
    internal const int MostNews = 4;

    /// <summary>Hidden when there is no entry: a build of its own, or a version that added nothing.</summary>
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
            AutomationProperties.SetName(line, WhatsNew.Spoken(text));   // as in AddAnswers
            _ = ANewsLines.Children.Add(line);
        }
    }

    /// <summary>The lines under "What's new", as a screen reader is given them.</summary>
    internal IReadOnlyList<string> Changes => [.. ANewsLines.Children.OfType<TextBlock>().Select(AutomationProperties.GetName)];

    /// <summary>Set by the main window's What's new.</summary>
    internal bool OpensWhatsNew { get; init; }

    /// <summary>
    /// Opens "What's new" with the keyboard on its header; nothing when the window has no entry. The keyboard goes there first: that
    /// scrolls the header into view, which after the opening would undo the disclosure's own scroll to what it opened (sgc-shared's
    /// ScrollAccess.RevealWhenOpened).
    /// </summary>
    internal void OpenWhatsNew()
    {
        if (ANews.Visibility != Visibility.Visible) { return; }
        ANews.ApplyTemplate();
        if (ANews.Template?.FindName("AHeader", ANews) is UIElement header) { FocusManager.SetFocusedElement(this, header); }
        ANews.IsExpanded = true;
    }

    internal void ForStandardAccount() => AddAnswers(SafetyAnswers.ForStandardAccount);

    /// <summary>Each question with its answer, top to bottom.</summary>
    internal IReadOnlyList<string> Answers => [.. AAnswers.Children.OfType<TextBlock>().Select(t => t.Text).Chunk(2).Select(pair => string.Join(' ', pair))];

    internal PuddleJumperMark? Mark { get; private set; }

    /// <summary>From shown until closed.</summary>
    internal bool IsWatchingMotionSettings => _watching;

    /// <summary>
    /// Only when the mark would look different, so a moving one does not restart its cycle. In high contrast it is still whatever the
    /// animation settings say.
    /// </summary>
    internal void RefreshMotion()
    {
        if (!_watching || Mark is null) { return; }
        if ((_markHigh || _prefersStill()) != Mark.IsStill) { SetMark(); }
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Windows' animation effects switched, or hardware drawing lost or regained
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
        _close();                                     // nothing is said into a closed window
        News.Update.Changed -= _updateChanged;        // the news outlives the window
        _noticeDone();
        Mark?.Stop();
        Mark = null;
        AMark.Child = null;
        base.OnClosed(e);
    }

    private void SetMark()
    {
        Mark?.Stop();
        _markHigh = Contrast.IsHigh;
        Mark = PuddleJumperMark.Create(_prefersStill());
        AMark.Child = Mark.Root;
        UpdateMotion();
    }

    /// <summary>For when high contrast goes on or off while the window is open.</summary>
    private void RedrawMark()
    {
        if (!_watching || Contrast.IsHigh == _markHigh) { return; }   // a moving mark does not start its cycle again for nothing
        SetMark();
    }

    private void UpdateMotion() => Mark?.SetShown(BrandMotion.IsSeen(this));   // DESIGN_SYSTEM.md section 9.5

    private void OnSystemParameterChanged(object? sender, PropertyChangedEventArgs e)
    {
        bool contrast = Contrast.IsHighContrastSetting(e);
        if (!contrast && !MotionPreference.IsMotionSetting(e)) { return; }
        if (!Dispatcher.CheckAccess()) { _ = Dispatcher.InvokeAsync(contrast ? RedrawMark : RefreshMotion); return; }
        if (contrast) { RedrawMark(); } else { RefreshMotion(); }
    }

    /// <summary>The informational version without its build metadata: '0.8.0-beta', not '0.8.0-beta+abc123'.</summary>
    internal static string VersionOf(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString(3) ?? "?";
        int plus = version.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? version : version[..plus];
    }

    /// <summary>
    /// Opens <paramref name="file"/> if it is beside the program (Notepad, for a file with no extension), else <paramref name="online"/> in
    /// the browser.
    /// </summary>
    internal static ProcessStartInfo StartFor(string programDir, string file, string online)
    {
        string path = Path.Join(programDir, file);
        if (!File.Exists(path)) { return Page(online); }
        ProcessStartInfo notepad = new(Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32", "notepad.exe")) { UseShellExecute = false };
        notepad.ArgumentList.Add(path);
        return notepad;
    }

    private static ProcessStartInfo Page(string address) => new(address) { UseShellExecute = true };

    private Task OpenPageAsync(string address) => OpenAsync(Page(address), address);

    /// <summary>Runs a start off the window's thread; at once in a window that is given its start.</summary>
    internal Func<Func<bool>, Task<bool>> Away { get; init; } = opens => Task.FromResult(opens());

    private bool _opening;

    /// <summary>One at a time. A file that does not open has its page tried too, so what is said of the page is true.</summary>
    private async Task OpenAsync(ProcessStartInfo info, string online)
    {
        if (_opening) { return; }
        _opening = true;
        bool opened;
        try { opened = await Away(() => Opens(info) || (info.FileName != online && Opens(Page(online)))); }
        finally { _opening = false; }
        if (_closing.IsCancellationRequested) { return; }
        if (opened) { ShowResult(null); return; }
        ShowResult(AProblem);   // shown before it is said: a screen reader does not see a hidden line
        // on its own line an address does not break after its slashes
        LiveRegion.Say(AProblem, DidNotOpenText + "\n" + online, always: true);
        InView(AProblemRow);
    }

    private bool Opens(ProcessStartInfo info)
    {
        try
        {
            using Process? _ = _start(info);
            return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException) { return false; }
    }

    /// <summary>With the address on a line of its own under it.</summary>
    internal const string DidNotOpenText = "The page did not open. Try again, or go to";

    /// <summary>In the place of the line under the two buttons for getting help; null brings that line back.</summary>
    private void ShowResult(FrameworkElement? result)
    {
        AReportState.Visibility = result == AReportState ? Visibility.Visible : Visibility.Collapsed;
        AProblemRow.Visibility = AProblem.Visibility = result == AProblem ? Visibility.Visible : Visibility.Collapsed;
        AReportAbout.Visibility = result is null ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>The button may be in view while the line under it is not.</summary>
    private static void InView(FrameworkElement result)
    {
        result.UpdateLayout();
        result.BringIntoView();
    }

    /// <summary>Windows' own save box: the path chosen, or null when the person cancels.</summary>
    internal Func<string, string?>? ChooseFile { get; set; }

    /// <summary>
    /// Why a folder may not be trusted to hold the helper's log, or null; when not set, <see cref="Sgc.Core.AdminOnly.CheckChain"/>
    /// decides.
    /// </summary>
    internal Func<string, string?>? LogCheck { get; set; }

    /// <summary>With logs off nothing is saved unless the helper has something recorded.</summary>
    internal Func<bool> LogsAreOff { get; set; } = () => PuddleJumper.Core.SnowflakeLogChoice.TurnedOff(PuddleJumper.Core.SnowflakeProxy.ConfPath);

    /// <summary>The report's part about the sharing program.</summary>
    internal Func<string> SharingPart { get; set; } = PuddleJumper.Core.SharingRecord.ThisPc;

    internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

    private async void OnReport(object sender, RoutedEventArgs e) => await SaveReportSafelyAsync();

    /// <inheritdoc />
    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (OpensWhatsNew) { OpenWhatsNew(); }
        SayAsItOpens();
    }

    /// <summary>
    /// An update that was going on, or had failed, before the window opened: said once, unless it has moved on and said so.
    /// </summary>
    private void SayAsItOpens()
    {
        if (_toldOfUpdate is not { } known) { return; }
        LiveRegion.WhenOpened(ANewState, heard =>
        {
            if (heard && _toldOfUpdate == known) { LiveRegion.Announce(ANewState); }
        });
    }

    /// <summary>What it came to is said beside the button, and nothing is ever thrown.</summary>
    internal async Task SaveReportSafelyAsync()
    {
        try { await SaveReportAsync(); }
        catch (Exception)
        {
            if (!_closing.IsCancellationRequested) { ShowReportState(SupportReportFile.NotSaved); }
        }
    }

    /// <summary>
    /// Asks nothing when there is nothing to report. Closed meanwhile, the window says nothing more, but a file the person chose is still
    /// written.
    /// </summary>
    internal async Task SaveReportAsync()
    {
        AReport.IsEnabled = false;
        ShowResult(null);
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
                _ = AReport.Focus();   // a disabled button loses the keyboard
            }
        }
        // Said last: a screen reader that says the button as the keyboard comes back to it would cut short a sentence that came before.
        if (!_closing.IsCancellationRequested) { ShowReportState(cameTo); }
    }

    private string? ChooseWithSaveBox(string suggested)
    {
        Microsoft.Win32.SaveFileDialog box = SaveBox(suggested, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        bool? chosen;
        // About, and what is under it, are off while the box is up, for a screen reader too
        using (ModalOwner.Hold(this)) { chosen = (ShowSaveBox ?? (b => b.ShowDialog(this)))(box); }
        return chosen == true ? box.FileName : null;
    }

    /// <summary>Whether a file was chosen in Windows' save box.</summary>
    internal Func<Microsoft.Win32.SaveFileDialog, bool?>? ShowSaveBox { get; set; }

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
        // Shown before it is said: a screen reader skips a collapsed block, and WPF raises no live-region change for a Text change by
        // itself.
        ShowResult(AReportState);
        LiveRegion.Say(AReportState, sentence, always: true);
        InView(AReportState);
    }

    internal const string CheckingText = "Checking…";

    internal const string NewestText = "This is the newest version.";

    /// <summary>Offline, an error, or an answer that was not as expected.</summary>
    internal const string CouldNotCheckText = "Could not check. Try again later.";

    /// <summary>For a copy whose own version was withdrawn, when nothing newer is out.</summary>
    internal const string WithdrawnText = "This version was withdrawn.";

    internal void OnLicence(object sender, RoutedEventArgs e) => _ = OpenAsync(StartFor(_programDir, "LICENSE", LicenceOnline), LicenceOnline);

    internal void OnSource(object sender, RoutedEventArgs e) => _ = OpenPageAsync(SourceOnline);

    internal void OnReportProblem(object sender, RoutedEventArgs e) => _ = OpenPageAsync(ReportOnline);

    internal void OnAllChanges(object sender, RoutedEventArgs e) => _ = OpenPageAsync(ChangesOnline);

    internal void OnLegalFaq(object sender, RoutedEventArgs e) => _ = OpenPageAsync(SafetyAnswers.LegalFaq);

    internal void OnNotices(object sender, RoutedEventArgs e) => _ = OpenAsync(StartFor(_programDir, "THIRD-PARTY-NOTICES.md", NoticesOnline), NoticesOnline);
}
