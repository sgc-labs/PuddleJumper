// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Xunit.Abstractions;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// A page that changes with its own scroll bar can go round for ever where it almost fits: the bar shows, the page then fits, the bar goes.
/// Each window is taken through every height round that point, and may change its mind only a few times at each.
/// </summary>
public sealed class PjHeightLoopTests(ITestOutputHelper output)
{
    private const int MostChanges = 6;
    private const int Below = 60;   // three lines of the largest text: what twelve units of width can save
    private const int Above = 10;

    public static TheoryData<string, double, int> Cases()
    {
        TheoryData<string, double, int> cases = [];
        foreach (string window in new[] { "Settings", "Settings, all open", "About", "Connections" })
        {
            foreach (double scale in new[] { 1.0, 1.25, 1.5, 1.75, 2.25 })
            {
                foreach (int text in new[] { 100, 225 }) { cases.Add(window, scale, text); }
            }
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void NoHeightKeepsTheScrollBarComingAndGoing(string window, double scale, int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        using IDisposable look = PjLooks.Force(BrandMode.Light);
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, 4000, 20000));
        (Window w, ScrollViewer scroll) = Open(window);
        PjLooks.Dress(w, BrandMode.Light);
        Looks.ShowOutOfSight(w);
        Looks.LayOutAt(w, scale);
        bool toItsContent = w.SizeToContent == SizeToContent.Height;
        double height = 0;
        int changes = 0;
        var bar = DependencyPropertyDescriptor.FromProperty(ScrollViewer.ComputedVerticalScrollBarVisibilityProperty, typeof(ScrollViewer));
        EventHandler counted = (_, _) =>
        {
            // a loop in the layout never comes back to the test: an empty page ends it
            if (++changes > MostChanges) { ((UIElement)scroll.Content).Visibility = Visibility.Collapsed; }
        };
        bar.AddValueChanged(scroll, counted);
        try
        {
            To(w, 15000, toItsContent);
            double fits = Math.Ceiling(w.ActualHeight - scroll.ViewportHeight + ((UIElement)scroll.Content).DesiredSize.Height);
            output.WriteLine($"all of it is seen from {fits} up, {w.ActualWidth:0.##} wide");
            HashSet<Visibility> seen = [];
            // down past the point and up again: which way the height comes from can decide
            foreach (int step in Enumerable.Range(-Below, Below + Above + 1).Reverse().Concat(Enumerable.Range(-Below, Below + Above + 1)))
            {
                height = fits + step;
                changes = 0;
                To(w, height, toItsContent);
                seen.Add(scroll.ComputedVerticalScrollBarVisibility);
                Assert.True(changes <= MostChanges, $"the scroll bar keeps coming and going at {height:0.##}");
                Assert.True(w.IsMeasureValid && w.IsArrangeValid, $"still being laid out at {height:0.##}");
            }
            Assert.Equal(2, seen.Count);   // the point was among them
        }
        finally
        {
            bar.RemoveValueChanged(scroll, counted);
            w.Close();
        }
    });

    /// <summary>Gives the window a height as the app does: its own, or the most it may grow to with its content.</summary>
    private static void To(Window w, double height, bool toItsContent)
    {
        w.MinHeight = 0;
        w.MaxHeight = toItsContent ? height : double.PositiveInfinity;
        if (!toItsContent) { w.Height = height; }
        w.UpdateLayout();
        w.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
    }

    private static (Window, ScrollViewer) Open(string window)
    {
        switch (window)
        {
            case "About":
                AboutWindow about = new(_ => null, AppContext.BaseDirectory);
                return (about, about.AScroll);
            case "Connections":
                ConnectionsWindow connections = ConnectionsScenes.With(ConnectionsScenes.Full);
                return (connections, connections.AScroll);
            default:
                SnowflakeSettings now = SnowflakeSettings.Default(SnowflakePorts.Lowest);
                PjSettings settings = window == "Settings" ? new(now, 20) : SettingsScenes.Busiest(now, replaced: false);
                return (settings, settings.AScroll);
        }
    }
}
