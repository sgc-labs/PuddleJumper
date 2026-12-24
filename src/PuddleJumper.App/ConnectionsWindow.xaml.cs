// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App;

/// <summary>What there is to say about connections besides the state: the figures, the countries and the months that are over.</summary>
/// <param name="Figures">Today's figure and the month's, or null while there are none.</param>
/// <param name="Countries">The sentence on where connections came from, or empty.</param>
/// <param name="Past">The finished months, newest first.</param>
/// <param name="Checked">When it was looked at, to the minute, or empty where this account sees no numbers of now.</param>
/// <param name="Days">What was counted on each day, today last, for the chart; null where this account sees none, or there is nothing to say of days.</param>
/// <param name="Nothing">What the window says while there is nothing to show.</param>
internal sealed record ConnectionNumbers(IReadOnlyList<SnowflakeSummary.Figure>? Figures, string Countries, IReadOnlyList<PastMonth> Past, string Checked, IReadOnlyList<DayCount>? Days, string Nothing)
{
    /// <summary>What the figures count, to a screen reader; the hourly numbers leave out the connections that are open.</summary>
    internal string Counts => (Checked == Hourly ? "Finished connections." : "Open and finished connections.") + " Data sent and received.";

    /// <summary>Said when sharing did not answer, or was never started.</summary>
    internal const string NoneNow = "No numbers to show just now.";

    /// <summary>Said on an account sharing's numbers are closed to.</summary>
    internal const string NotHere = "Numbers are not shown on this Windows account.";

    /// <summary>In the footer's place for the time, on an account that sees the hourly numbers.</summary>
    internal const string Hourly = "Updated every hour";

    /// <summary>Whether there is anything to show.</summary>
    internal bool Any => Figures is not null || Countries.Length > 0 || Past.Count > 0;

    /// <summary>The numbers of a look at sharing.</summary>
    /// <param name="view">The look.</param>
    /// <param name="countsOn">Whether the proxy counts by country; nothing is said of countries while it does not.</param>
    internal static ConnectionNumbers Of(ProxyView view, bool countsOn)
    {
        IReadOnlyList<SnowflakeSummary.Figure>? figures = view.Counted;
        bool closed = view.Summary.HasNoSharingHere && !view.Summary.IsFirstStart;
        return new(
            figures,
            view.Reading is null || !countsOn ? string.Empty : CountryNames.Sentence(view.Reading.Countries),
            view.Reading?.PastMonths ?? [],
            closed || view.Summary.IsFirstStart ? (figures is null ? string.Empty : Hourly) : "Checked " + view.Taken.ToLocalTime().ToString("t", CultureInfo.CurrentCulture),
            figures is null || view.Reading is not { } reading ? null : DaysOf(reading, view.Taken.ToLocalTime().Date),
            view.Summary.IsOnElsewhere ? NotHere : NoneNow);
    }

    /// <summary>The finished days and today, which counts who is connected now, as its figure does. Null when nothing was counted on any of them and there are other numbers on show: the chart would say "Nothing counted yet." beside them.</summary>
    private static List<DayCount>? DaysOf(SnowflakeReading reading, DateTime today)
    {
        long open = reading.State == ProxyState.Running ? Math.Max(0, reading.ClientsNow) : 0;
        List<DayCount> days = [.. reading.PastDays.Select(day => new DayCount(day.Day.ToDateTime(TimeOnly.MinValue), day.Connections, day.KB * 1000.0)).Where(day => day.Day < today)];
        days.Add(new DayCount(today, Math.Max(0, reading.DayConnections) + open, Math.Max(0, reading.DayKB) * 1000.0));
        return (reading.PastMonths.Count > 0 || reading.PeriodConnections > 0 || reading.PeriodKB > 0) && !days.Any(day => day.Counted) ? null : days;
    }
}

/// <summary>The Connections window: the totals, where connections came from, and the past months with their Copy. It is told of each look the main window makes.</summary>
public partial class ConnectionsWindow : Window
{
    /// <summary>Makes the window, with nothing to show yet.</summary>
    public ConnectionsWindow()
    {
        BrandWindow.Prepare(this);   // a window with no application look (a test) wears one of its own
        InitializeComponent();
        WindowBar.Give(this, PuddleJumperMark.Image);
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "Connections, scrolling text");
    }

    /// <summary>Shows the numbers of a look at sharing.</summary>
    /// <param name="numbers">The numbers.</param>
    internal void Apply(ConnectionNumbers numbers)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        ANothing.Text = numbers.Nothing;
        ANothing.Visibility = numbers.Any ? Visibility.Collapsed : Visibility.Visible;
        ShowFigures(numbers.Figures);
        AutomationProperties.SetHelpText(AToday, numbers.Counts);
        AutomationProperties.SetHelpText(ASince, numbers.Counts);
        ACountries.Text = numbers.Countries;
        ACountries.Visibility = numbers.Countries.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        ShowDays(numbers.Days);
        ShowPast(numbers.Past);
        AChecked.Text = numbers.Checked;
    }

    /// <summary>Shows the two figures, or nothing while there are none (the numbers of a proxy that did not answer would be a guess).</summary>
    private void ShowFigures(IReadOnlyList<SnowflakeSummary.Figure>? figures)
    {
        AFigures.Visibility = figures is null ? Visibility.Collapsed : Visibility.Visible;
        if (figures is null) { return; }
        MainWindow.Fill(AToday, figures[0]);
        MainWindow.Fill(ASince, figures[1]);
    }

    private IReadOnlyList<DayCount> _days = [];

    /// <summary>Shows the days, or nothing where there are none to see. The same days again leave the chart alone, and so what a person points at in it.</summary>
    private void ShowDays(IReadOnlyList<DayCount>? days)
    {
        ADays.Visibility = days is null ? Visibility.Collapsed : Visibility.Visible;
        if (days is null || days.SequenceEqual(_days)) { return; }
        _days = days;
        ADays.Margin = days.Any(day => day.Counted) ? new Thickness(0, 24, 0, 0) : new Thickness(0, 8, 0, 0);   // a chart is a part of its own; "Nothing counted yet." belongs to the lines above it
        ADays.Show(days, days[days.Count - 1].Day);
    }

    /// <summary>The months on show, so the rows are made again only when they are different ones: a person reading them is not disturbed by each look at the proxy.</summary>
    private IReadOnlyList<PastMonth> _past = [];

    /// <summary>Shows the finished months, newest first, or nothing when there are none.</summary>
    private void ShowPast(IReadOnlyList<PastMonth> months)
    {
        APast.Visibility = months.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (months.SequenceEqual(_past)) { return; }
        _past = months;
        APastRows.Children.Clear();
        foreach (PastMonth month in months) { _ = APastRows.Children.Add(PastRow(month)); }
        APastState.Text = string.Empty;   // what was copied is no longer what is on show
        APastState.Visibility = Visibility.Collapsed;
    }

    private static EdgeRow PastRow(PastMonth month)
    {
        TextBlock title = new() { Text = month.Title };
        title.SetResourceReference(StyleProperty, "Brand.Style.Text.Body");
        TextBlock detail = new() { Text = month.Detail };
        detail.SetResourceReference(StyleProperty, "Brand.Style.Text.Secondary");
        return new EdgeRow { Gap = 12, Margin = new Thickness(0, 4, 0, 4), Children = { title, detail } };
    }

    /// <summary>Said when the past months are on the clipboard.</summary>
    internal const string PastCopied = "Copied.";

    /// <summary>Said when they are not: another program was using the clipboard.</summary>
    internal const string PastNotCopied = "Could not copy. Try again.";

    private void OnCopyPast(object sender, RoutedEventArgs e)
    {
        APastState.Visibility = Visibility.Visible;
        LiveRegion.Say(APastState, CopyToClipboard(PastMonths.CopyText(_past)) ? PastCopied : PastNotCopied, always: true);   // again, if it is pressed again
        APastState.UpdateLayout();   // it was not there a moment ago, and it is under the button, which may be at the foot of what is seen
        APastState.BringIntoView();
    }

    /// <summary>Puts text on the clipboard; false when Windows would not (another program has it open). A test sets its own.</summary>
    internal Func<string, bool> CopyToClipboard { get; set; } = text =>
    {
        if (TestCopyToClipboard is { } fake) { return fake(text); }
        RealPc.Counts.Reached(RealPcSeam.Clipboard);
        try { Clipboard.SetText(text); return true; }
        catch (System.Runtime.InteropServices.ExternalException) { return false; }
    };

    /// <summary>Test override for <see cref="CopyToClipboard"/> in every window unless a test sets its own; null in the app.</summary>
    internal static Func<string, bool>? TestCopyToClipboard { get; set; }
}
