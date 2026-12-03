// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Sgc.Core;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The word budget (issue #223): the owner's complaint was that the screens explain everything all the time, so each window has a hard limit on the
/// words that are on show when it opens. Whatever more needs saying is behind a closed "Learn more" or an info glyph. The limits are in
/// docs\design\puddle-jumper-design.md; the mock-ups, which hold the exact new copy, are counted here.
/// </summary>
public sealed class WordBudgetTests
{
    /// <summary>The words a person can read in a window as it opens: text that is shown (not collapsed, as a closed disclosure's is), counting only words (not symbols or icons).</summary>
    /// <param name="root">The window's contents, laid out.</param>
    internal static int Words(FrameworkElement root)
    {
        ArgumentNullException.ThrowIfNull(root);
        int total = 0;
        void Walk(DependencyObject node)
        {
            if (node is UIElement { Visibility: not Visibility.Visible }) { return; }
            string? text = node switch { TextBlock t => t.Text, TextBox b => b.Text, _ => null };
            if (text is not null) { total += text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(w => w.Any(char.IsLetterOrDigit)); }
            if (node is Visual)
            {
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) { Walk(VisualTreeHelper.GetChild(node, i)); }
            }
        }
        Walk(root);
        return total;
    }

    private static int Lay(BrandMode mode, FrameworkElement mock, bool open)
    {
        Border host = Scenes.Host(mode, mock);
        if (open) { Open(mock); }
        host.Measure(new Size(2000, 2000));
        host.Arrange(new Rect(0, 0, host.DesiredSize.Width, host.DesiredSize.Height));
        host.UpdateLayout();
        return Words(mock);
    }

    /// <summary>Opens every disclosure and info glyph, as a person who asks for everything would.</summary>
    private static void Open(DependencyObject node)
    {
        if (node is Expander e) { e.IsExpanded = true; }
        if (node is ToggleButton { Style: not null } t && t.Style == t.TryFindResource("Brand.Style.InfoGlyph")) { t.IsChecked = true; }
        foreach (object child in LogicalTreeHelper.GetChildren(node)) { if (child is DependencyObject d) { Open(d); } }
    }

    /// <summary>The words on show when the window opens.</summary>
    private static int Shown(BrandMode mode, FrameworkElement mock) => Lay(mode, mock, open: false);

    /// <summary>The words that appear only when a person opens the disclosures: the explanation, kept but not in the way.</summary>
    private static int Behind(BrandMode mode, FrameworkElement closed, FrameworkElement open) => Lay(mode, open, open: true) - Lay(mode, closed, open: false);

    // the budget of each window: what is on show when it opens (docs\design\puddle-jumper-design.md, "Word budget")
    [Theory]
    [InlineData("not set up", 18)]
    [InlineData("ready", 30)]
    [InlineData("limited", 32)]
    [InlineData("helping", 26)]
    [InlineData("paused", 30)]
    [InlineData("warning", 34)]
    [InlineData("problem", 30)]
    public void TheMainWindowStaysWithinItsBudgetInEveryState(string state, int budget) => Sta.Run(() =>
    {
        MainMockState mock = MainMockState.All.Single(s => s.Name == state);
        int words = Shown(BrandMode.Light, new MainMock(mock));
        Assert.True(words <= budget, $"{state}: {words} words, budget {budget}");
        Assert.True(words >= 8, $"{state}: {words} words is too few to be the window");   // the count must see the text, or the budget means nothing
    });

    /// <summary>The real main window in a state, laid out and counted: the budget is held by the window the person gets, not only by the mock-up.</summary>
    private static (int Shown, int Behind) RealMain(string state)
    {
        SnowflakeReading? reading = state switch
        {
            "ready" => new() { State = ProxyState.Running, NatType = "open", BrokerOk = true, BridgeOk = true, DayConnections = 0, PeriodConnections = 0 },
            "limited" => new() { State = ProxyState.Running, NatType = "moderate", BrokerOk = true, BridgeOk = true, DayConnections = 5, DayKB = 350, PeriodConnections = 41, PeriodKB = 4600 },
            "helping" => new() { State = ProxyState.Running, ClientsNow = 3, NatType = "open", BrokerOk = true, BridgeOk = true, DayConnections = 5, DayKB = 350, PeriodConnections = 41, PeriodKB = 4600 },
            "paused" => new() { State = ProxyState.PausedByUser, DayConnections = 5, DayKB = 350, PeriodConnections = 41, PeriodKB = 4600 },
            "warning" => new() { State = ProxyState.Running, NatType = "open", BrokerOk = false, DayConnections = 5, DayKB = 350, PeriodConnections = 41, PeriodKB = 4600 },
            "problem" => new() { State = ProxyState.Error, DayConnections = 5, DayKB = 350, PeriodConnections = 41, PeriodKB = 4600 },
            _ => null,
        };
        MainWindow w = new();
        if (state == "not set up") { w.NoteNotInstalled(); }
        w.Apply(reading, new DateTimeOffset(2026, 12, 2, 10, 42, 0, TimeSpan.Zero));
        Looks.ShowOutOfSight(w);
        FrameworkElement content = (FrameworkElement)w.Content;
        int shown = Words(content);
        w.ALearn.IsExpanded = true;
        w.UpdateLayout();
        int all = Words(content);
        w.Close();
        return (shown, all - shown);
    }

    [Theory]
    [InlineData("not set up", 18)]
    [InlineData("ready", 30)]
    [InlineData("limited", 32)]
    [InlineData("helping", 26)]
    [InlineData("paused", 30)]
    [InlineData("warning", 34)]
    [InlineData("problem", 30)]
    public void TheRealMainWindowStaysWithinItsBudgetInEveryStateAndTheExplanationIsBehindLearnMore(string state, int budget) => Sta.Run(() =>
    {
        (int shown, int behind) = RealMain(state);
        Assert.True(shown <= budget, $"{state}: {shown} words on show in the real window, budget {budget}");
        Assert.True(shown >= 8, $"{state}: {shown} words is too few to be the window");
        Assert.True(behind >= 5, $"{state}: the explanation is not behind Learn more ({behind} words)");
        Assert.True(behind <= 40, $"{state}: {behind} words behind Learn more is an essay");
    });

    [Fact]
    public void SettingsShowsNoSentenceUntilAnInfoGlyphIsPressed() => Sta.Run(() =>
    {
        int closed = Shown(BrandMode.Light, new SettingsMock());
        Assert.InRange(closed, 40, 60);
        Assert.True(Behind(BrandMode.Light, new SettingsMock(), new SettingsMock()) >= 20, "the notes exist, behind their glyphs");
    });

    /// <summary>The real Settings window, laid out and counted: the words on show as it opens and the words behind its "i" buttons.</summary>
    private static (int Shown, int Behind) RealSettings(bool installed, string countState)
    {
        SettingsWindow w = new(new SnowflakeSettings(10, 12345, 0, 1, true, true), 0);
        if (installed) { w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null); }   // the installed copy's second removal button
        w.ACountryState.Text = countState;
        Looks.ShowOutOfSight(w);
        FrameworkElement content = (FrameworkElement)w.Content;
        int shown = Words(content);
        foreach (ToggleButton glyph in Looks.Walk(w).OfType<ToggleButton>().Where(g => g.Style == g.TryFindResource("Brand.Style.InfoGlyph"))) { glyph.IsChecked = true; }
        w.UpdateLayout();
        int all = Words(content);
        w.Close();
        return (shown, all - shown);
    }

    [Theory]
    [InlineData(false, "On")]
    [InlineData(true, "Checking…")]
    [InlineData(true, "Could not check")]
    public void TheRealSettingsWindowStaysWithinItsBudgetAndEveryExplanationIsBehindItsGlyph(bool installed, string countState) => Sta.Run(() =>
    {
        (int shown, int behind) = RealSettings(installed, countState);
        Assert.True(shown <= 60, $"{shown} words on show in the real Settings window, budget 60");
        Assert.True(shown >= 40, $"{shown} words is too few to be the window");
        Assert.True(behind >= 60, $"the explanations are not behind the glyphs ({behind} words)");   // the speed and logs notes alone are about 120
    });

    /// <summary>
    /// The setup notice's budget: its heading, its four lines (who connects, what they and the Tor Project's, Google's and BlackBerry's servers can see, no data or speed limit and
    /// the rest of what is agreed, and that Windows asks next), the band, "Exactly what is shared" and the two buttons. It is larger than the other windows' because it may not
    /// leave out a fact a person might refuse over, and it is the true number (docs\design\puddle-jumper-design.md, section 10).
    /// </summary>
    private const int SetupNoticeBudget = 86;

    [Fact]
    public void TheSetupNoticeKeepsConsentInFourShortLinesAndTheRestBehindExactlyWhatIsShared() => Sta.Run(() =>
    {
        int shown = Shown(BrandMode.Light, new SetupNoticeMock());
        Assert.InRange(shown, SetupNoticeBudget - 8, SetupNoticeBudget);
        Assert.True(Behind(BrandMode.Light, new SetupNoticeMock(), new SetupNoticeMock()) >= 120, "the full account is still there, behind its disclosure");
    });

    /// <summary>The real setup notice, laid out and counted: the budget is held by the window the person gets (the same words as the mock-up, which reads them from it).</summary>
    [Fact]
    public void TheRealSetupNoticeKeepsConsentInFourShortLinesAndTheRestBehindExactlyWhatIsShared() => Sta.Run(() =>
    {
        PuddleJumper.App.SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        FrameworkElement content = (FrameworkElement)w.Content;
        int shown = Words(content);
        w.AExact.IsExpanded = true;
        w.UpdateLayout();
        int behind = Words(content) - shown;
        w.Close();
        Assert.True(shown <= SetupNoticeBudget, $"{shown} words on show in the real setup notice, budget {SetupNoticeBudget}");
        Assert.True(shown >= SetupNoticeBudget - 8, $"{shown} words is too few for the window: a fact a person might refuse over was left out (budget {SetupNoticeBudget})");
        Assert.True(behind >= 120, $"{behind} words behind Exactly what is shared: the account was cut");
    });

    /// <summary>A real confirmation counted as it opens: the question, one line and the buttons, with Learn more closed.</summary>
    private static (int Shown, int Behind) RealConfirm(PuddleJumper.App.ConfirmCopy copy)
    {
        PuddleJumper.App.ConfirmWindow w = new(copy);
        Looks.ShowOutOfSight(w);
        FrameworkElement content = (FrameworkElement)w.Content;
        int shown = Words(content);
        w.AMore.IsExpanded = true;
        w.UpdateLayout();
        int all = Words(content);
        w.Close();
        return (shown, all - shown);
    }

    /// <summary>
    /// The words on show in each real question, as the real window is counted (the question, its line, "Learn more" and two buttons), and the words behind its Learn more, which are
    /// the budget the design document's section 10 states for it. A question that must say a consequence on its line (who is disconnected, what is deleted, what else is saved, a
    /// Tor warning shown whole) is longer than eight words, and the number here is the true one: no question meets its budget by leaving a consequence out.
    /// </summary>
    private static readonly Dictionary<string, (int Shown, int Behind)> QuestionBudgets = new()
    {
        ["Remove sharing"] = (23, 32),
        ["Remove Puddle Jumper (package)"] = (32, 42),
        ["Remove Puddle Jumper (installed apps)"] = (42, 40),
        ["Delete the logs (button)"] = (41, 21),
        ["Delete the logs (turning logs off)"] = (43, 21),
        ["Update the list of countries"] = (30, 17),
        ["Add the list of countries"] = (30, 17),
        ["Changed number of people"] = (32, 0),
        ["Tor bridge warning"] = (70, 0),
        ["Tor unreadable warning"] = (82, 0),
    };

    [Fact]
    public void EveryRealQuestionIsHeldToItsOwnTrueBudgetInTheRealWindow() => Sta.Run(() =>
    {
        List<string> measured = [];
        List<string> wrong = [];
        foreach (PuddleJumper.App.Tests.ConfirmCopies.Real q in PuddleJumper.App.Tests.ConfirmCopies.Questions)
        {
            (int shown, int behind) = RealConfirm(q.Copy);
            measured.Add($"{q.Name}: {shown} on show, {behind} behind");
            (int budgetShown, int budgetBehind) = QuestionBudgets[q.Name];
            if (shown > budgetShown || shown < budgetShown - 3) { wrong.Add($"{q.Name} shows {shown} words, budget {budgetShown}"); }   // the budget is the true number: a question that grows or shrinks says so here and in the design
            if (behind > budgetBehind || behind < budgetBehind - 6) { wrong.Add($"{q.Name} has {behind} words behind Learn more, budget {budgetBehind}"); }
        }
        Assert.Equal(PuddleJumper.App.Tests.ConfirmCopies.Questions.Count, QuestionBudgets.Count);
        Assert.True(wrong.Count == 0, string.Join("; ", wrong) + " | " + string.Join("; ", measured));
        Assert.True(QuestionBudgets["Remove sharing"].Shown <= 28, "the design's removal question stays within 28 words");
    });

    [Fact]
    public void AboutShowsOneSentenceAndItsButtons() => Sta.Run(() =>
    {
        Assert.InRange(Shown(BrandMode.Light, new AboutMock()), 18, 34);
        Assert.True(Behind(BrandMode.Light, new AboutMock(), new AboutMock()) >= 50, "the small print is behind its disclosure");
    });

    [Fact]
    public void TheRemovalQuestionIsOneSentence() => Sta.Run(() => Assert.InRange(Shown(BrandMode.Light, new ConfirmMock()), 12, 28));

    [Theory]
    [InlineData(ProgressStage.Working, 8)]
    [InlineData(ProgressStage.Done, 4)]
    [InlineData(ProgressStage.Failed, 20)]
    public void TheProgressWindowSaysLittle(ProgressStage stage, int budget) => Sta.Run(() =>
    {
        int words = Shown(BrandMode.Light, new ProgressMock(stage));
        Assert.True(words <= budget, $"{stage}: {words} words, budget {budget}");
        Assert.True(words >= 1);
    });

    [Fact]
    public void TheTrayMenuIsSixChoicesAndTheNoteIsOneLine() => Sta.Run(() => Assert.InRange(Shown(BrandMode.Light, new TrayMock()), 20, 48));
}
