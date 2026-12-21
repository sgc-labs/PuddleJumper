// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Shell.Design;
using Sgc.Shell;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The word budget: so that the screens do not explain everything all the time, each window has a hard limit on the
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
    [InlineData("needs administrator", 18)]
    [InlineData("ready", 35)]
    [InlineData("limited", 37)]
    [InlineData("helping", 33)]   // 30 until it said that sharing is working
    [InlineData("paused", 35)]
    [InlineData("warning", 37)]
    [InlineData("problem", 39)]   // 30 until its footer had the record's button; "data used" is a word longer on each tile
    [InlineData("program missing", 21)]
    [InlineData("program and copy missing", 24)]   // 20 until the line said which part is gone too (#260)
    [InlineData("program blocked", 27)]   // 23 until the line named the file and Check again came beside the button, 25 until it said whose file it is (#279)
    [InlineData("left behind", 28)]
    public void TheMainWindowStaysWithinItsBudgetInEveryState(string state, int budget) => Sta.Run(() =>
    {
        MainMockState mock = MainMockState.All.Single(s => s.Name == state);
        int words = Shown(BrandMode.Light, new MainMock(mock));
        Assert.True(words <= budget, $"{state}: {words} words, budget {budget}");
        Assert.True(words >= 8, $"{state}: {words} words is too few to be the window");   // the count must see the text, or the budget means nothing
    });

    /// <summary>The moment every real reading was taken at (the same everywhere, so a count never depends on this PC's clock or time zone).</summary>
    private static readonly DateTimeOffset Taken = new(2026, 12, 2, 10, 42, 0, TimeSpan.Zero);

    private static SnowflakeReading Counted(ProxyState state, string nat = "open", int people = 0, bool brokerOk = true, bool bridgeOk = true, int unopened = 0) => new()
    {
        State = state,
        ClientsNow = people,
        UnopenedInARow = unopened,
        NatType = nat,
        BrokerOk = brokerOk,
        BridgeOk = bridgeOk,
        BridgeRetryAt = bridgeOk ? null : Taken.AddMinutes(30),
        DayConnections = 5,
        DayKB = 350,
        PeriodConnections = 41,
        PeriodKB = 4600,
        PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),   // the normal case: "Connections this month" is three words
    };

    /// <summary>The states of the real main window that are counted, with the reading each one is given: every state the person can be in, the ones with a stricter network and the ones with a warning too.</summary>
    private static readonly Dictionary<string, SnowflakeReading?> RealStates = new()
    {
        ["ready"] = Counted(ProxyState.Running),
        ["ready, past months"] = Counted(ProxyState.Running) with { PastMonths = [new PastMonth(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), 350, 12)] },   // closed, as it opens: its two words
        ["limited"] = Counted(ProxyState.Running, nat: "moderate"),
        ["helping"] = Counted(ProxyState.Running, people: 3),
        ["helping, limited"] = Counted(ProxyState.Running, nat: "moderate", people: 3),
        ["paused"] = Counted(ProxyState.PausedByUser),
        ["warning"] = Counted(ProxyState.Running, brokerOk: false),
        ["warning, helping"] = Counted(ProxyState.Running, people: 3, brokerOk: false),
        ["warning, limited"] = Counted(ProxyState.Running, nat: "moderate", brokerOk: false),
        ["warning, tries again"] = Counted(ProxyState.Running, nat: "moderate", bridgeOk: false),
        ["warning, unreachable"] = Counted(ProxyState.Running, nat: "moderate", unopened: 6),   // #85
        ["problem"] = Counted(ProxyState.Error),
    };

    /// <summary>The real main window in a state, laid out and counted: the budget is held by the window the person gets, not only by the mock-up. The words on show, and the words behind Learn more.</summary>
    /// <param name="state">A key of <see cref="RealStates"/>, "not set up" or "checking".</param>
    /// <param name="culture">The language of the time and the date (a 12-hour clock says "AM" or "PM", which is a word).</param>
    /// <param name="note">What a button press just said, in the place of the state's own line, or null.</param>
    private static (int Shown, int Behind, int LineWords) RealMain(string state, string culture = "en-US", string? note = null)
    {
        System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(culture);   // this test's own thread: Sta.Run gives each test one
        try
        {
            ProxyStatus? without = MainMockState.WithoutProgram(state);
            MainWindow w = new(without ?? new ProxyStatus { AccountCanApprove = state != "needs administrator" });
            if (state is "not set up" or "needs administrator") { w.NoteNotInstalled(); }
            if (without is not null) { w.ApplyView(without.Show(null, Taken)); }
            else if (state == "not answering yet")
            {
                ProxyStatus status = new();   // what an open window is told after 15 seconds with no answer
                _ = status.Observe(null, Taken, forWindow: true);
                w.ApplyView(status.Observe(null, Taken + ProxyStatus.WindowPatience, forWindow: true)!);
            }
            else if (state != "checking") { w.Apply(state is "not set up" or "needs administrator" ? null : RealStates[state], Taken); }
            if (note is not null) { w.Note(note); }
            Looks.ShowOutOfSight(w);
            FrameworkElement content = (FrameworkElement)w.Content;
            int shown = Words(content);
            int line = w.AHero.Line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;   // the line on show, a note's or the state's own
            w.ALearn.IsExpanded = true;
            w.UpdateLayout();
            int all = Words(content);
            w.Close();
            return (shown, all - shown, line);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = before;
        }
    }

    private static readonly string[] Cultures = ["en-US", "en-AU", "de-DE", "ja-JP"];

    // What is on show in the real window, counted with a 12-hour clock (the time says "AM" or "PM": a word the mock-up's "10:42" has not) and a start date
    // for the period ("Connections this month"), which is what a person normally sees.
    [Theory]
    [InlineData("checking", 10)]
    [InlineData("not answering yet", 21)]
    [InlineData("not set up", 18)]
    [InlineData("needs administrator", 18)]
    [InlineData("ready", 35)]
    [InlineData("limited", 37)]
    [InlineData("helping", 33)]   // 30 until it said that sharing is working
    [InlineData("helping, limited", 37)]
    [InlineData("ready, past months", 37)]
    [InlineData("paused", 35)]
    [InlineData("warning", 37)]
    [InlineData("warning, helping", 36)]
    [InlineData("warning, limited", 37)]
    [InlineData("warning, tries again", 37)]
    [InlineData("warning, unreachable", 38)]   // #85
    [InlineData("problem", 39)]   // 30 until its footer had the record's button; "data used" is a word longer on each tile
    [InlineData("program missing", 21)]
    [InlineData("program and copy missing", 24)]
    [InlineData("program blocked", 27)]
    [InlineData("left behind", 28)]
    public void RealMainWindowFitsBudgetInEveryCulture(string state, int budget) => Sta.Run(() =>
    {
        foreach (string culture in Cultures)
        {
            (int shown, _, _) = RealMain(state, culture);
            Assert.True(shown <= budget, $"{state} ({culture}): {shown} words on show in the real window, budget {budget}");
            Assert.True(shown >= 8, $"{state} ({culture}): {shown} words is too few to be the window");
        }
    });

    [Theory]
    [InlineData("not set up", 5, 40)]
    [InlineData("needs administrator", 5, 40)]
    [InlineData("ready", 5, 104)]
    [InlineData("limited", 5, 127)]
    [InlineData("helping", 5, 104)]
    [InlineData("helping, limited", 5, 127)]
    [InlineData("paused", 5, 40)]
    [InlineData("warning", 5, 65)]
    [InlineData("warning, helping", 5, 65)]
    [InlineData("warning, limited", 5, 65)]
    [InlineData("warning, tries again", 5, 71)]   // the retry time and the stricter network, and who to ask
    [InlineData("warning, unreachable", 5, 65)]
    [InlineData("problem", 5, 40)]
    [InlineData("program missing", 5, 40)]
    [InlineData("program and copy missing", 5, 40)]
    [InlineData("program blocked", 5, 40)]
    [InlineData("left behind", 5, 40)]
    public void TheExplanationIsBehindLearnMoreAndIsNotAnEssay(string state, int least, int most) => Sta.Run(() =>
    {
        (_, int behind, _) = RealMain(state);
        Assert.True(behind >= least, $"{state}: the explanation is not behind Learn more ({behind} words)");
        Assert.True(behind <= most, $"{state}: {behind} words behind Learn more is an essay");
    });

    /// <summary>What a button press says takes the place of the state's line for a few seconds: it is a line, so at most eight words, and it never takes the window past what it holds.</summary>
    [Fact]
    [Trait("Tier", "Slow")]   // the full run and the push run it; tests\check.ps1 -Quick leaves it out (docs\review-checklist.md)
    public void NotesAreAtMostEightWordsAndFitEveryStateBudget() => Sta.Run(() =>
    {
        Dictionary<string, int> budget = new()
        {
            ["not set up"] = 18, ["ready"] = 35, ["limited"] = 37, ["helping"] = 33, ["helping, limited"] = 37, ["paused"] = 35,
            ["warning"] = 37, ["warning, helping"] = 36, ["warning, limited"] = 37, ["warning, tries again"] = 37, ["warning, unreachable"] = 38, ["problem"] = 39,
        };
        IReadOnlyList<string> notes = [.. MainWindow.AllNotes];
        Assert.True(notes.Count >= 8, "the notes were not found");   // five service answers worth a note, and the window's own three
        foreach (string note in notes)
        {
            // a line aims for eight words; the refused start says in full what to do, as clear beats short there, and wraps to a second line
            int words = note == SnowflakeServiceControl.SwitchedOffInWindows ? 15 : 8;
            Assert.InRange(note.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length, 1, words);
            foreach ((string state, int most) in budget)
            {
                (int shown, _, _) = RealMain(state, note: note);
                (_, _, int line) = RealMain(state);   // the state's own line, which the note replaces: a state with a short line (or none) has room for a longer note
                int allowed = most - line + words;
                Assert.True(shown <= allowed, $"{state} with the note '{note}': {shown} words on show, budget {allowed} (the state's {most} with its line of {line} words made {words})");
            }
        }
    });

    /// <summary>The list above is only as good as it is complete: a sentence written straight into a call of Note, anywhere in the window, must be one the list counts.</summary>
    [Fact]
    public void EveryNoteCallIsAmongTheCountedNotes()
    {
        string source = System.IO.File.ReadAllText(Repo.File("src/PuddleJumper.App/MainWindow.xaml.cs"));
        string[] literals = [.. System.Text.RegularExpressions.Regex.Matches(source, "\\bNote\\(\\s*\"((?:[^\"\\\\]|\\\\.)*)\"").Select(m => m.Groups[1].Value)];
        Assert.NotEmpty(literals);   // the scan finds the calls there are
        HashSet<string> counted = [.. MainWindow.AllNotes];
        foreach (string literal in literals) { Assert.True(counted.Contains(literal), $"Note(\"{literal}\") is in the window but is not among the notes that are counted: add it to MainWindow.AllNotes (or give it a constant that is there)"); }
    }

    [Fact]
    public void SettingsShowsNoSentenceUntilAnInfoGlyphIsPressed() => Sta.Run(() =>
    {
        int closed = Shown(BrandMode.Light, new SettingsMock());
        Assert.InRange(closed, 40, 74);   // the mock keeps the logs, so it has the line under Delete logs on show as well as the sign-in line; 66 since Check for new versions, 71 since Pause on a limited-data connection
        Assert.True(Behind(BrandMode.Light, new SettingsMock(), new SettingsMock(notesOpen: true)) >= 80, "the notes exist, behind their seven glyphs, and the mock opens all seven");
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
    private static (int Shown, int Behind) RealSettings(bool installed, SnowflakeSettings settings, int? speed, GeoIpReport? report, bool battery = true, bool standard = false, bool leftBehind = false)
    {
        Sta.UseDispatcherContext();
        using IDisposable power = BatteryPresence.Force(battery);   // read as the window is made: "Pause on battery" is there only on a PC that has a battery
        SettingsWindow w = new(settings, speed, signIn: installed ? false : null)
        {
            ProgramCheck = new NeverReplaced(),
            ReadSharingProgram = _ => Task.FromResult(leftBehind ? SharingProgramState.NotSetUp : SharingProgramState.UpToDate),
            ReadCountries = (_, _) => Task.FromResult(report),
        };
        if (installed) { w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null); }   // the installed copy's second removal button
        if (standard) { w.ForStandardAccount(); }
        if (leftBehind) { w.ForLeftBehind(); }
        Looks.ShowOutOfSight(w);
        if (leftBehind) { Looks.Settle(w); }   // no countries to look at
        else { Assert.True(Sta.Until(() => w.ACountryText.Visibility == Visibility.Visible), "the countries report was never shown"); }   // so the count is of the state that is meant
        FrameworkElement content = (FrameworkElement)w.Content;
        int shown = Words(content);
        foreach (ToggleButton glyph in Looks.Walk(w).OfType<ToggleButton>().Where(g => g.Style == g.TryFindResource("Brand.Style.InfoGlyph"))) { glyph.IsChecked = true; }
        w.UpdateLayout();
        int all = Words(content);
        w.Close();
        return (shown, all - shown);
    }

    // Each state's word budget. The count may be the budget or one under it: a sentence added or cut fails here.
    // Change the number and the design table together.
    public static TheoryData<string, bool, bool, bool, int, string, bool> SettingsStates => new()
    {
        { "usual", false, false, false, 64, "current", true },
        { "standard account", false, false, false, 76, "current", true },
        { "standard account, installed copy", true, false, false, 92, "current", true },
        { "usual, installed copy", true, false, false, 83, "current", true },
        { "usual, no battery", false, false, false, 61, "current", false },
        { "speed unreadable", false, false, true, 74, "current", true },
        { "spread ticked", false, true, false, 80, "current", true },
        { "speed limit on", false, false, false, 70, "current", true },
        { "country button", false, false, false, 71, "missing", true },
        { "countries could not be checked", false, false, false, 67, "none", true },
        { "list of countries old", false, false, false, 73, "old", true },
        { "everything at once", true, true, false, 114, "old", true },
        { "everything at once, speed unreadable", true, true, true, 112, "none", true },
    };

    // Part of sharing left behind: the limits, the logs and the countries are not shown, so it says less than the usual window; held exactly like the others.
    [Theory]
    [InlineData(false, 27, 101)]
    [InlineData(true, 46, 101)]
    public void LeftBehindSettingsHoldsItsWordBudget(bool installed, int budget, int behindBudget) => Sta.Run(() =>
    {
        (int shown, int behind) = RealSettings(installed, SnowflakeSettings.Default(SnowflakePorts.Lowest), 0, CountsCurrent, leftBehind: true);
        Assert.True(shown <= budget && shown >= budget - 1 && behind <= behindBudget && behind >= behindBudget - 1,
            $"left behind (installed {installed}): {shown} words on show, budget {budget}; {behind} words behind the glyphs, budget {behindBudget}");
    });

    [Theory]
    [MemberData(nameof(SettingsStates))]
    public void RealSettingsHoldsBudgetAndHidesExplanations(string state, bool installed, bool spread, bool speedUnknown, int budget, string countries, bool battery) => Sta.Run(() =>
    {
        GeoIpReport? report = countries switch { "current" => CountsCurrent, "missing" => ListMissing, "old" => ListOld, _ => null };
        int? speed = speedUnknown ? null : state is "speed limit on" or "everything at once" ? 20 : 0;
        (int shown, int behind) = RealSettings(installed, spread ? Spread : Usual, speed, report, battery, standard: state.StartsWith("standard account", StringComparison.Ordinal));
        Assert.True(shown <= budget, $"{state}: {shown} words on show in the real Settings window, budget {budget}");
        Assert.True(shown >= budget - 1, $"{state}: {shown} words on show, which is more than one under its budget {budget}: the budget is the true number, so change it on purpose (and the design's table)");
        Assert.True(shown >= 40, $"{state}: {shown} words is too few to be the window");
        Assert.True(behind >= 100, $"{state}: the explanations are not behind the glyphs ({behind} words)");   // the speed and logs notes alone are about 120
        Assert.True(behind <= 260, $"{state}: {behind} words behind the glyphs is an essay");
    });

    /// <summary>
    /// A fact line that Settings puts on show while it applies is a short sentence (the design's "about 16 words at most", section 10): the speed could not be read, the speed limit is a guide, what
    /// spreading the month does at its limit (with and without an amount typed), and why country counts are off or old. Counted on the real window's own text, in the worst case of each.
    /// </summary>
    [Fact]
    public void SettingsFactLinesAreAtMostSixteenWords() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = new(Spread, 20)
        {
            ProgramCheck = new NeverReplaced(),
            ReadSharingProgram = _ => Task.FromResult(SharingProgramState.UpToDate),
            ReadCountries = (_, _) => Task.FromResult<GeoIpReport?>(ListOld),
        };
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.ACountryText.Visibility == Visibility.Visible));
        List<(string Name, string Text)> lines =
        [
            ("speed could not be read", SettingsWindow.SpeedUnknownText),
            ("connection cost could not be read", SettingsWindow.MeteredUnknownText),
            ("speed limit is a guide", w.ASpeedGuide.Text),
            ("why Delete logs is greyed out", w.ADeleteLogsNote.Text),
            ("spread, with an amount", w.ASpreadNote.Text),
            ("spread, with no amount yet", SettingsWindow.SpreadWithoutAmount),
            ("countries old", w.ACountryReason.Text),
        ];
        foreach (GeoIpReport? other in new GeoIpReport?[] { ListMissing with { Fixable = false }, new GeoIpReport(GeoIpState.Unreadable, null, false) }) { lines.Add(("countries off: " + other?.State, SettingsWindow.CountryReason(other))); }   // a look that could not be made has no reason line: its button says Check again
        w.AGB.Text = "999999";   // the longest figure a day's share can be said with
        lines.Add(("spread, the largest amount", w.ASpreadNote.Text));
        foreach ((string name, string text) in lines)
        {
            int words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            Assert.True(words is >= 1 and <= 16, $"{name}: '{text}' is {words} words");
        }
        w.Close();
    });

    [Fact]
    public void ExtraStatesAddOnlyTheirSentenceToSettings() => Sta.Run(() =>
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

    /// <summary>
    /// The setup notice's budget: its heading, its lines (who connects, what they and the Tor Project's, Google's and BlackBerry's servers can see, no data or speed limit unless one is set and
    /// the rest of what is agreed), the band, "Exactly what is shared", the last line under it (that Windows asks next) and the two buttons, and on a PC with a battery one more line, to remove sharing in Settings before going to work,
    /// school or a country that blocks Tor (107 on a PC with none; both were 5 words fewer until the line about Pause said a restart ends it, #252, one more until the heading "Set up sharing?" became "Start sharing?", #277,
    /// and 5 fewer until the line about Google's and BlackBerry's servers said what they do, "that help find this address", #279). It is larger than the other windows' because it may not leave out a fact a person might refuse over, and it is the true
    /// number (docs\design\puddle-jumper-design.md, section 10).
    /// </summary>
    private const int SetupNoticeBudget = 122;

    /// <summary>The same on a PC with no battery, which has no travel line.</summary>
    private const int SetupNoticeBudgetNoBattery = 107;

    [Fact]
    public void SetupNoticeMockFitsBudgetWithDetailsBehind() => Sta.Run(() =>
    {
        int shown = Shown(BrandMode.Light, new SetupNoticeMock());
        Assert.InRange(shown, SetupNoticeBudget - 1, SetupNoticeBudget);
        Assert.True(Behind(BrandMode.Light, new SetupNoticeMock(), new SetupNoticeMock()) >= 120, "the full account is still there, behind its disclosure");
    });

    /// <summary>The real setup notice, laid out and counted: the budget is held by the window the person gets (the same words as the mock-up, which reads them from it).</summary>
    [Fact]
    public void RealSetupNoticeFitsBudgetWithAndWithoutBattery() => Sta.Run(() =>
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
        Assert.True(shown >= SetupNoticeBudget - 1, $"{shown} words is too few for the window: a fact a person might refuse over was left out (budget {SetupNoticeBudget})");
        Assert.True(behind >= 120, $"{behind} words behind Exactly what is shared: the account was cut");
        using (BatteryPresence.Force(false))
        {
            PuddleJumper.App.SetupNoticeWindow none = new();
            Looks.ShowOutOfSight(none);
            int without = Words((FrameworkElement)none.Content);
            none.Close();
            Assert.InRange(without, SetupNoticeBudgetNoBattery - 1, SetupNoticeBudgetNoBattery);   // no travel line on a PC with no battery
        }
    });

    /// <summary>A real confirmation counted as it opens: the question, one line and the buttons, with Learn more closed.</summary>
    private static (int Shown, int Behind) RealConfirm(Sgc.Shell.ConfirmCopy copy)
    {
        Sgc.Shell.ConfirmWindow w = new(PuddleJumper.App.MainWindow.AppName, copy);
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
    /// the budget the design document's section 10 states for it. A question that must say a consequence on its line (who is moved to another volunteer's computer, what is deleted, what else is saved, a
    /// Tor warning shown whole) is longer than eight words, and the number here is the true one: no question meets its budget by leaving a consequence out.
    /// </summary>
    private static readonly Dictionary<string, (int Shown, int Behind)> QuestionBudgets = new()
    {
        ["Remove sharing"] = (34, 23),   // that Puddle Jumper stays is on the line; Learn more says another app's sharing is left (30 and 23 until #251 said whose files are deleted; 24 behind until "set it up again" became "start sharing again", #277)
        ["Remove Puddle Jumper (package)"] = (38, 39),   // 40 behind until "set it up again" became "start sharing again" (#277)
        ["Remove Puddle Jumper (installed apps)"] = (48, 44),   // 40 until the Windows 11 three dots; 45 behind until "set it up again" became "start sharing again" (#277)
        ["Delete the logs (button)"] = (29, 13),
        ["Delete the logs (turning logs off)"] = (38, 13),
        ["Delete the logs (button, other changes saved with it)"] = (39, 13),
        ["Update Snowflake"] = (35, 23),   // what the update does to people being helped, as tested; #214: what Snowflake is
        ["Finish updating Snowflake"] = (30, 17),
        ["Replace Snowflake"] = (35, 38),   // as Update Snowflake, and that the version that comes back may be older
        ["Put back Snowflake"] = (32, 23),   // the program gone, copied again from the app's folder
        ["Remove what is left"] = (22, 23),
        ["Remove another account's sharing"] = (34, 31),   // set up under another Windows account: it goes for every account (32 behind until "set it up again" became "start sharing again", #277)
        ["Remove sharing (helping nobody)"] = (25, 23),   // paused, stopped or not started: nobody moves, so the line says only what is deleted; Learn more as the running form (#277)
        ["Remove Puddle Jumper (package, helping nobody)"] = (31, 39),   // the same rule; Learn more as the running form (#277)
        ["Remove Puddle Jumper (installed apps, helping nobody)"] = (41, 44),
        ["Remove another account's sharing (helping nobody)"] = (25, 31),
        ["Open the new version"] = (26, 0),
        ["Close Settings without saving"] = (16, 0),
        ["Update the list of countries"] = (39, 23),   // the paused case is on the line, with who is moved; 22 behind until it said what the list is for (#260)
        ["Add the list of countries"] = (39, 23),
        ["Changed number of people"] = (41, 6),   // the save goes straight to the helper: Learn more says Windows asks for permission next (39 and none behind until then, #284)
        ["Tor bridge warning"] = (42, 14),   // the heading says what was found and the line what it means; what a bridge is went behind Learn more (67 on show and none behind until #277)
        ["Tor unreadable warning"] = (68, 0),   // 85 until the heading said what was found (#277)
        ["Tor could not be checked warning"] = (63, 0),   // 92 until the heading said what was found (#277)
        ["Tor found after all"] = (75, 6),   // 88 until the heading said what was found (#277); asked after the helper found Tor, its yes goes straight to Windows' prompt and Learn more says so (73 and none behind until #284)
        ["Tor bridge found after all"] = (42, 20),   // as Tor bridge warning, and Learn more also says Windows asks for permission next (#284)
    };

    [Fact]
    public void EachQuestionKeepsItsShownAndBehindWordBudgets() => Sta.Run(() =>
    {
        List<string> measured = [];
        List<string> wrong = [];
        foreach (PuddleJumper.App.Tests.ConfirmCopies.Real q in PuddleJumper.App.Tests.ConfirmCopies.Questions)
        {
            (int shown, int behind) = RealConfirm(q.Copy);
            measured.Add($"{q.Name}: {shown} on show, {behind} behind");
            (int budgetShown, int budgetBehind) = QuestionBudgets[q.Name];
            if (shown > budgetShown || shown < budgetShown - 1) { wrong.Add($"{q.Name} shows {shown} words, budget {budgetShown}"); }   // the budget is the true number, held exactly (at most one under): a question that grows or shrinks says so here and in the design
            if (behind > budgetBehind || behind < budgetBehind - 1) { wrong.Add($"{q.Name} has {behind} words behind Learn more, budget {budgetBehind}"); }
        }
        Assert.Equal(PuddleJumper.App.Tests.ConfirmCopies.Questions.Count, QuestionBudgets.Count);
        Assert.True(wrong.Count == 0, string.Join("; ", wrong) + " | " + string.Join("; ", measured));
        Assert.True(QuestionBudgets["Remove sharing"].Shown <= 34, "the design's removal question stays within 34 words");   // 28 until #126 put who is moved to another volunteer's computer on the line
    });

    [Fact]
    public void AboutShowsOneSentenceAndItsButtons() => Sta.Run(() =>
    {
        Assert.InRange(Shown(BrandMode.Light, new AboutMock()), 54, 55);   // exact: 55, as the drawing has no What's new (the window has it, and 57 words: RealAboutProgressTests); 58 until the saved file was called a log file (#260). Of these the line under Save a log file is 18 and Check for a newer version 5
        Assert.True(Behind(BrandMode.Light, new AboutMock(), new AboutMock()) >= 50, "the small print is behind its disclosure");
    });

    [Fact]
    public void TheRemovalQuestionIsOneSentence() => Sta.Run(() => Assert.InRange(Shown(BrandMode.Light, new ConfirmMock()), 12, 34));   // who is moved to another volunteer's computer is on the line

    [Theory]
    [InlineData(ProgressStage.Working, 8)]
    [InlineData(ProgressStage.Done, 4)]
    [InlineData(ProgressStage.Failed, 24)]
    public void TheProgressWindowSaysLittle(ProgressStage stage, int budget) => Sta.Run(() =>
    {
        int words = Shown(BrandMode.Light, new ProgressMock(stage));
        Assert.True(words <= budget, $"{stage}: {words} words, budget {budget}");
        Assert.True(words >= 1);
    });

    [Fact]
    public void TheTrayMenuIsSixChoicesAndTheNoteIsOneLine() => Sta.Run(() => Assert.InRange(Shown(BrandMode.Light, new TrayMock()), 20, 48));
}
