// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Windows;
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
internal sealed record ConnectionNumbers(IReadOnlyList<SnowflakeSummary.Figure>? Figures, string Countries, IReadOnlyList<PastMonth> Past, string Checked)
{
    /// <summary>Whether there is anything to show.</summary>
    internal bool Any => Figures is not null || Countries.Length > 0 || Past.Count > 0;

    /// <summary>The numbers of a look at sharing.</summary>
    /// <param name="view">The look.</param>
    /// <param name="countsOn">Whether the proxy counts by country; nothing is said of countries while it does not.</param>
    internal static ConnectionNumbers Of(ProxyView view, bool countsOn) => new(
        view.Summary.IsFirstStart ? null : view.Figures,   // before the first Start there is nothing to count, and zeros would only be in the way
        view.Reading is null || !countsOn ? string.Empty : CountryNames.Sentence(view.Reading.Countries),
        view.Reading?.PastMonths ?? [],
        view.Summary.HasNoSharingHere ? string.Empty : "Checked " + view.Taken.ToLocalTime().ToString("t", CultureInfo.CurrentCulture));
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
        ANothing.Visibility = numbers.Any ? Visibility.Collapsed : Visibility.Visible;
        ShowFigures(numbers.Figures);
        ACountries.Text = numbers.Countries;
        ACountries.Visibility = numbers.Countries.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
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

    /// <summary>The months on show, so the rows are made again only when they are different ones: a person reading them is not disturbed by each look at the proxy.</summary>
    private IReadOnlyList<PastMonth> _past = [];

    /// <summary>Shows the finished months, newest first, or nothing when there are none.</summary>
    private void ShowPast(IReadOnlyList<PastMonth> months)
    {
        APast.Visibility = months.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (months.Count == 0) { APast.IsExpanded = false; }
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
