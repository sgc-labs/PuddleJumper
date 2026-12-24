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
    [Fact]
    public void SettingsShowsNoSentenceUntilAnInfoGlyphIsPressed() => Sta.Run(() =>
    {
        int closed = Shown(BrandMode.Light, new SettingsMock());
        Assert.InRange(closed, 40, 76);   // the mock keeps the logs, so it has the line under Delete logs on show
        Assert.True(Behind(BrandMode.Light, new SettingsMock(), new SettingsMock(notesOpen: true)) >= 80, "the notes exist, behind their eight glyphs, and the mock opens all eight");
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
    private static (int Shown, int Behind) RealSettings(bool installed, SnowflakeSettings settings, int? speed, GeoIpReport? report, bool battery = true, bool standard = false)
    {
        Sta.UseDispatcherContext();
        using IDisposable power = BatteryPresence.Force(battery);   // read as the window is made: "Pause on battery" is there only on a PC that has a battery
        SettingsWindow w = new(settings, speed, signIn: installed ? false : null)
        {
            ProgramCheck = new NeverReplaced(),
            ReadCountries = (_, _) => Task.FromResult(report),
        };
        if (installed) { w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null); }   // the installed copy's second removal button
        if (standard) { w.ForStandardAccount(); }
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

    // Each state's word budget. The count may be the budget or one under it: a sentence added or cut fails here.
    // Change the number and the design table together.
    public static TheoryData<string, bool, bool, bool, int, string, bool> SettingsStates => new()
    {
        { "usual", false, false, false, 72, "current", true },
        { "standard account", false, false, false, 84, "current", true },
        { "standard account, installed copy", true, false, false, 98, "current", true },
        { "usual, installed copy", true, false, false, 90, "current", true },
        { "usual, no battery", false, false, false, 69, "current", false },
        { "speed unreadable", false, false, true, 82, "current", true },
        { "spread ticked", false, true, false, 84, "current", true },
        { "speed limit on", false, false, false, 77, "current", true },
        { "country button", false, false, false, 78, "missing", true },
        { "countries could not be checked", false, false, false, 75, "none", true },
        { "list of countries old", false, false, false, 81, "old", true },
        { "everything at once", true, true, false, 116, "old", true },
        { "everything at once, speed unreadable", true, true, true, 115, "none", true },
    };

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
        Assert.True(behind >= 85, $"{state}: the explanations are not behind the glyphs ({behind} words)");
        Assert.True(behind <= 100, $"{state}: {behind} words behind the glyphs is an essay");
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
}
