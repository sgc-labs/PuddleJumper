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
        Assert.True(Behind(BrandMode.Light, new SettingsMock(), new SettingsMock(notesOpen: true)) >= 80, "the notes exist, behind their six glyphs, and the mock opens all six");
    });

    private static readonly SnowflakeSettings Usual = new(10, 12345, 0, 1, true, true);

    /// <summary>The window's own settings in the busiest way they can be set: a monthly amount, spread over the days.</summary>
    private static readonly SnowflakeSettings Spread = Usual with { CapGB = 50, CapSpread = true };

    private static readonly GeoIpReport CountsCurrent = new(GeoIpState.Current, new DateTime(2026, 11, 13, 0, 0, 0, DateTimeKind.Utc), false);

    private static readonly GeoIpReport ListMissing = new(GeoIpState.NotThere, null, true);

    private static readonly GeoIpReport ListOld = new(GeoIpState.Old, new DateTime(2026, 5, 13, 0, 0, 0, DateTimeKind.Utc), false);

    private sealed class NeverReplaced : PuddleJumper.App.IProgramReplaced
    {
        public Task<bool> HasBeenReplacedAsync() => Task.FromResult(false);
    }

    /// <summary>
    /// The real Settings window with a countries report that the window itself looks up (so its own Loaded handler can only say the same), laid out and counted: the
    /// words on show as it opens and the words behind its "i" buttons.
    /// </summary>
    private static (int Shown, int Behind) RealSettings(bool installed, SnowflakeSettings settings, int? speed, GeoIpReport? report)
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = new(settings, speed)
        {
            ProgramCheck = new NeverReplaced(),
            ReadSharingProgram = _ => Task.FromResult(SharingProgramState.UpToDate),
            ReadCountries = (_, _) => Task.FromResult(report),
        };
        if (installed) { w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null); }   // the installed copy's second removal button
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.ACountryText.Visibility == Visibility.Visible), "the countries report was never shown");   // so the count is of the state that is meant
        FrameworkElement content = (FrameworkElement)w.Content;
        int shown = Words(content);
        foreach (ToggleButton glyph in Looks.Walk(w).OfType<ToggleButton>().Where(g => g.Style == g.TryFindResource("Brand.Style.InfoGlyph"))) { glyph.IsChecked = true; }
        w.UpdateLayout();
        int all = Words(content);
        w.Close();
        return (shown, all - shown);
    }

    // every state that puts a sentence on show that is not there in the usual one, each held to a budget of its own (measured 49 to 88; the usual state is held to the design's 60)
    public static TheoryData<string, bool, bool, bool, int, string> SettingsStates => new()
    {
        { "usual", false, false, false, 60, "current" },
        { "usual, installed copy", true, false, false, 60, "current" },
        { "speed unreadable", false, false, true, 62, "current" },
        { "spread ticked", false, true, false, 68, "current" },
        { "speed limit on", false, false, false, 63, "current" },
        { "country button", false, false, false, 57, "missing" },
        { "countries could not be checked", false, false, false, 61, "none" },
        { "list of countries old", false, false, false, 61, "old" },
        { "everything at once", true, true, false, 90, "old" },
        { "everything at once, speed unreadable", true, true, true, 90, "none" },
    };

    [Theory]
    [MemberData(nameof(SettingsStates))]
    public void TheRealSettingsWindowStaysWithinItsBudgetInEveryStateAndEveryExplanationIsBehindItsGlyph(string state, bool installed, bool spread, bool speedUnknown, int budget, string countries) => Sta.Run(() =>
    {
        GeoIpReport? report = countries switch { "current" => CountsCurrent, "missing" => ListMissing, "old" => ListOld, _ => null };
        int? speed = speedUnknown ? null : state is "speed limit on" or "everything at once" ? 20 : 0;
        (int shown, int behind) = RealSettings(installed, spread ? Spread : Usual, speed, report);
        Assert.True(shown <= budget, $"{state}: {shown} words on show in the real Settings window, budget {budget}");
        Assert.True(shown >= 40, $"{state}: {shown} words is too few to be the window");
        Assert.True(behind >= 100, $"{state}: the explanations are not behind the glyphs ({behind} words)");   // the speed and logs notes alone are about 120
        Assert.True(behind <= 260, $"{state}: {behind} words behind the glyphs is an essay");
    });

    [Fact]
    public void EachStateThatAddsASentenceAddsOnlyThatSentenceToTheUsualCount() => Sta.Run(() =>
    {
        (int usual, _) = RealSettings(false, Usual, 0, CountsCurrent);
        (int unreadable, _) = RealSettings(false, Usual, null, CountsCurrent);
        (int spread, _) = RealSettings(false, Spread, 0, CountsCurrent);
        (int missing, _) = RealSettings(false, Usual, 0, ListMissing);
        Assert.True(unreadable > usual, "an unreadable speed says so on show");
        Assert.True(spread > usual, "a spread that is ticked says what it does at the limit on show");
        Assert.True(missing != usual, "the country button is counted");
        Assert.InRange(unreadable - usual, 1, 16);
        Assert.InRange(spread - usual, 1, 24);
    });

    [Fact]
    public void TheSetupNoticeKeepsConsentInThreeShortLinesAndTheRestBehindExactlyWhatIsShared() => Sta.Run(() =>
    {
        int shown = Shown(BrandMode.Light, new SetupNoticeMock());
        Assert.InRange(shown, 40, 60);
        Assert.True(Behind(BrandMode.Light, new SetupNoticeMock(), new SetupNoticeMock()) >= 120, "the full account is still there, behind its disclosure");
    });

    /// <summary>The real setup notice, laid out and counted: the budget is held by the window the person gets (the same words as the mock-up, which reads them from it).</summary>
    [Fact]
    public void TheRealSetupNoticeKeepsConsentInThreeShortLinesAndTheRestBehindExactlyWhatIsShared() => Sta.Run(() =>
    {
        PuddleJumper.App.SetupNoticeWindow w = new();
        Looks.ShowOutOfSight(w);
        FrameworkElement content = (FrameworkElement)w.Content;
        int shown = Words(content);
        w.AExact.IsExpanded = true;
        w.UpdateLayout();
        int behind = Words(content) - shown;
        w.Close();
        Assert.True(shown <= 60, $"{shown} words on show in the real setup notice, budget 60");
        Assert.True(shown >= 40, $"{shown} words is too few to be the window");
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

    [Fact]
    public void TheRealRemovalQuestionIsHeldToTheDesignsBudgetAndEveryOtherQuestionStaysShort() => Sta.Run(() =>
    {
        (int shown, int behind) = RealConfirm(PuddleJumper.App.ConfirmCopy.RemoveSharing);
        Assert.True(shown <= 28, $"{shown} words on show in the real removal question, budget 28");
        Assert.True(shown >= 12);
        Assert.True(behind >= 20, $"{behind} words behind Learn more: the detail was cut");
        foreach (PuddleJumper.App.ConfirmCopy copy in PuddleJumper.App.Tests.ConfirmCopies.All)
        {
            (int s, int b) = RealConfirm(copy);
            Assert.True(s <= 40, $"{copy.Question}: {s} words on show");          // a question with a consequence on its line is longer than the removal question, and still short
            Assert.True(b <= 60, $"{copy.Question}: {b} words behind Learn more is an essay");
        }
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
