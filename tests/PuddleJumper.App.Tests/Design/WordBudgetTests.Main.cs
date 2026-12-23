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

public sealed partial class WordBudgetTests
{
    // the budget of each window: what is on show when it opens (docs\design\puddle-jumper-design.md, "Word budget")
    [Theory]
    [InlineData("ready to start", 30)]   // who connects and what they see, on show before the first Start
    [InlineData("needs administrator", 14)]
    [InlineData("sharing, no numbers", 16)]
    [InlineData("stopped, no numbers", 13)]
    [InlineData("needs putting right", 12)]
    [InlineData("switched off", 18)]
    [InlineData("settings reset", 19)]
    [InlineData("totals lost", 23)]
    [InlineData("ready", 32)]
    [InlineData("limited", 34)]
    [InlineData("helping", 32)]
    [InlineData("stopped", 36)]
    [InlineData("warning", 35)]
    [InlineData("problem", 35)]
    [InlineData("program missing", 19)]
    [InlineData("program and copy missing", 20)]
    [InlineData("program blocked", 27)]   // 23 until the line named the file and Check again came beside the button, 25 until it said whose file it is (#279)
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
        ["stopped"] = Counted(ProxyState.PausedByUser) with { Stop = new StopFound(true, Taken.AddDays(-2)), DayConnections = 0, DayKB = 0, PeriodConnections = 0, PeriodKB = 0 },
        ["warning"] = Counted(ProxyState.Running, brokerOk: false),
        ["warning, helping"] = Counted(ProxyState.Running, people: 3, brokerOk: false),
        ["warning, limited"] = Counted(ProxyState.Running, nat: "moderate", brokerOk: false),
        ["warning, tries again"] = Counted(ProxyState.Running, nat: "moderate", bridgeOk: false),
        ["warning, unreachable"] = Counted(ProxyState.Running, nat: "moderate", unopened: 6),   // #85
        ["problem"] = Counted(ProxyState.Error),
    };

    /// <summary>The real main window in a state, laid out and counted: the budget is held by the window the person gets, not only by the mock-up. The words on show, and the words behind Learn more.</summary>
    /// <param name="state">A key of <see cref="RealStates"/>, a state of <see cref="MainMockState.WithoutReading"/>, "not answering yet" or "checking".</param>
    /// <param name="culture">The language of the time and the date (a 12-hour clock says "AM" or "PM", which is a word).</param>
    /// <param name="note">What a button press just said, in the place of the state's own line, or null.</param>
    private static (int Shown, int Behind, int LineWords) RealMain(string state, string culture = "en-US", string? note = null)
    {
        System.Globalization.CultureInfo before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo(culture);   // this test's own thread: Sta.Run gives each test one
        try
        {
            ProxyStatus? without = MainMockState.WithoutReading(state);
            MainWindow w = new(without ?? new ProxyStatus());
            if (without is not null) { w.ApplyView(without.Show(null, Taken)); }
            else if (state == "not answering yet")
            {
                ProxyStatus status = new();   // what an open window is told after 15 seconds with no answer
                _ = status.Observe(null, Taken, forWindow: true);
                w.ApplyView(status.Observe(null, Taken + ProxyStatus.WindowPatience, forWindow: true)!);
            }
            else if (state != "checking") { w.Apply(RealStates[state], Taken); }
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
    [InlineData("checking", 4)]
    [InlineData("not answering yet", 21)]
    [InlineData("ready to start", 30)]   // who connects and what they see, on show before the first Start
    [InlineData("needs administrator", 14)]
    [InlineData("sharing, no numbers", 16)]
    [InlineData("stopped, no numbers", 13)]
    [InlineData("needs putting right", 12)]
    [InlineData("switched off", 18)]
    [InlineData("settings reset", 19)]
    [InlineData("totals lost", 23)]
    [InlineData("ready", 32)]
    [InlineData("limited", 34)]
    [InlineData("helping", 32)]
    [InlineData("helping, limited", 36)]
    [InlineData("ready, past months", 34)]
    [InlineData("stopped", 36)]
    [InlineData("warning", 35)]
    [InlineData("warning, helping", 35)]
    [InlineData("warning, limited", 35)]
    [InlineData("warning, tries again", 35)]
    [InlineData("warning, unreachable", 36)]
    [InlineData("problem", 35)]
    [InlineData("program missing", 19)]
    [InlineData("program and copy missing", 20)]
    [InlineData("program blocked", 27)]
    public void RealMainWindowFitsBudgetInEveryCulture(string state, int budget) => Sta.Run(() =>
    {
        foreach (string culture in Cultures)
        {
            (int shown, _, _) = RealMain(state, culture);
            Assert.True(shown <= budget, $"{state} ({culture}): {shown} words on show in the real window, budget {budget}");
            Assert.True(shown >= (state == "checking" ? 4 : 8), $"{state} ({culture}): {shown} words is too few to be the window");
        }
    });

    [Theory]
    [InlineData("ready to start", 5, 63)]   // every other fact a person might refuse over; +13: that Puddle Jumper opens at sign-in from now on (#278)
    [InlineData("sharing, no numbers", 5, 17)]   // +8: that numbers are not shown came here from the line on show (#278)
    [InlineData("stopped, no numbers", 0, 0)]
    [InlineData("needs putting right", 0, 0)]
    [InlineData("switched off", 0, 0)]
    [InlineData("needs administrator", 5, 29)]
    [InlineData("settings reset", 0, 0)]
    [InlineData("totals lost", 5, 34)]
    [InlineData("ready", 5, 26)]
    [InlineData("limited", 5, 41)]
    [InlineData("helping", 5, 26)]
    [InlineData("helping, limited", 5, 41)]
    [InlineData("stopped", 0, 0)]
    [InlineData("warning", 5, 28)]
    [InlineData("warning, helping", 5, 12)]
    [InlineData("warning, limited", 5, 28)]
    [InlineData("warning, tries again", 5, 35)]
    [InlineData("warning, unreachable", 5, 20)]
    [InlineData("problem", 5, 10)]
    [InlineData("program missing", 5, 21)]
    [InlineData("program and copy missing", 5, 18)]
    [InlineData("program blocked", 5, 25)]
    public void TheExplanationIsBehindLearnMoreAndIsNotAnEssay(string state, int least, int most) => Sta.Run(() =>
    {
        (_, int behind, _) = RealMain(state);
        Assert.True(behind >= least, $"{state}: the explanation is not behind Learn more ({behind} words)");
        Assert.True(behind <= most, $"{state}: {behind} words behind Learn more is an essay");
    });

    /// <summary>What a button press says takes the place of the state's line for a few seconds: it is a line, so at most eight words, and it never takes the window past what it holds.</summary>
    [Fact]
    [Trait("Tier", "Slow")]   // the full run and the push run it; tests\check.ps1 -Quick leaves it out (lib\sgc-shared\docs\review-checklist.md)
    public void NotesAreAtMostEightWordsAndFitEveryStateBudget() => Sta.Run(() =>
    {
        Dictionary<string, int> budget = new()
        {
            ["ready to start"] = 30, ["ready"] = 32, ["limited"] = 34, ["helping"] = 32, ["helping, limited"] = 36, ["stopped"] = 36,
            ["warning"] = 35, ["warning, helping"] = 35, ["warning, limited"] = 35, ["warning, tries again"] = 35, ["warning, unreachable"] = 36, ["problem"] = 35,
        };
        IReadOnlyList<string> notes = [.. MainWindow.AllNotes];
        Assert.True(notes.Count >= 8, "the notes were not found");   // five service answers worth a note, and the window's own three
        foreach (string note in notes)
        {
            const int words = 8;   // a line aims for eight words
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
}
