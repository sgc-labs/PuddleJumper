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
public sealed partial class WordBudgetTests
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
            string? text = node switch { TextBlock t => t.AllText(), TextBox b => b.Text, _ => null };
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

    [Fact]
    public void TheTrayMenuIsSixChoicesAndTheNoteIsOneLine()
    {
        static int Count(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        SnowflakeReading reading = new() { State = ProxyState.Running, ClientsNow = 3, BrokerOk = true, DayConnections = 5, DayKB = 350 };
        TrayModel most = TrayModel.Of(new ProxyView(reading, SnowflakeSummary.Of(reading), ControlAction.Stop, DateTimeOffset.UnixEpoch));
        Assert.Equal(6, most.Menu.Count);
        Assert.InRange(Count(most.State) + most.Menu.Sum(item => Count(item.Text)), 15, 21);
        Assert.InRange(Count(PjShell.ClosedToTrayNote), 10, 16);
    }
}
