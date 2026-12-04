// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Sgc.Core;
using Sgc.Shell.Design;
using PjApp = PuddleJumper.App.App;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The test project's own entry point (it replaces the empty one the test SDK writes, <c>GenerateProgramFile</c> is off). Run with nothing it does nothing, as
/// that one did. Run with <see cref="Switch"/> (by <see cref="PjAppLookTests"/>, in a process of its own: there is one Application to a process and it cannot be
/// made again, and the other tests build their windows with none) it does what the installed app does at the start for its look and checks the look path the
/// window tests cannot reach (#248): the real <c>App</c> with App.xaml's resources, <c>BrandTheme.Follow</c> on them, the main window and the tray's real menu.
/// </summary>
internal static class AppLookHost
{
    /// <summary>The argument that runs the check.</summary>
    internal const string Switch = "--app-look";

    /// <summary>What the check writes last when every step passed.</summary>
    internal const string Done = "app look: every check passed";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args is not [Switch]) { return 0; }
        try
        {
            Check();
            Console.Out.WriteLine(Done);
            return 0;
        }
#pragma warning disable CA1031 // the parent test reads what failed from the output: any failure is reported, none is swallowed
        catch (Exception e)
#pragma warning restore CA1031
        {
            Console.Error.WriteLine(e.ToString());
            return 1;
        }
    }

    private static void Step(string what) => Console.Out.WriteLine("app look: " + what);

    private static void Check()
    {
        // what App.Main and App.OnStartup do for the look, and nothing else: no lock, no tray icon in the real tray, no proxy
        PjApp app = new();
        app.InitializeComponent();   // App.xaml: Brand.xaml merged into the application's resources
        IDisposable forced = BrandTheme.Force(BrandMode.Light);   // the machine's own theme is left out: each set is asked for in turn
        BrandTheme.Follow(app.Resources);   // as OnStartup does, before the first window
        Assert.True(BrandWindow.AppHasLook, "the application holds no Brand.Style.Window: App.xaml's merge is missing");
        Step("the application holds the look");

        // every style the family defines, and every Brand key Puddle Jumper's windows and tray name, is found from the application
        string styles = File.ReadAllText(Repo.LibraryFile("src/Sgc.Shell/Design/BrandStyles.xaml"));
        string[] defined = [.. Regex.Matches(styles, "x:Key=\"(Brand\\.[\\w.]+)\"").Select(m => m.Groups[1].Value).Distinct()];
        string[] styleKeys = [.. Regex.Matches(styles, "<Style\\b[^>]*\\bx:Key=\"(Brand\\.Style\\.[\\w.]+)\"").Select(m => m.Groups[1].Value).Distinct()];
        Assert.True(styleKeys.Length > 20, $"{styleKeys.Length} styles found in BrandStyles.xaml: the pattern no longer matches it");
        foreach (string key in defined) { Assert.True(app.TryFindResource(key) is not null, $"{key} is not found from the application"); }
        foreach (string key in styleKeys) { Assert.True(app.TryFindResource(key) is Style, $"{key} is not a style from the application"); }
        string src = Repo.Src("PuddleJumper.App");
        SortedSet<string> named = [];
        foreach (string file in Directory.EnumerateFiles(src, "*.xaml", SearchOption.TopDirectoryOnly))
        {
            string text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, "\\{(?:Dynamic|Static)Resource (Brand\\.[\\w.]+)\\}")) { named.Add(m.Groups[1].Value); }
        }
        foreach (string file in Directory.EnumerateFiles(src, "*.cs", SearchOption.TopDirectoryOnly))
        {
            foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"(Brand\\.Style\\.[\\w.]+)\"")) { named.Add(m.Groups[1].Value); }
        }
        Assert.Contains("Brand.Style.Window", named);
        Assert.Contains("Brand.Style.ContextMenu", named);
        foreach (string key in named) { Assert.True(app.TryFindResource(key) is not null, $"{key}, which Puddle Jumper names, is not found from the application"); }
        Step($"{defined.Length} keys ({styleKeys.Length} styles) defined and {named.Count} keys named are found from the application");

        // the main window wears the application's look and holds none of its own (BrandWindow.Prepare adds nothing when the application has it)
        PjMain w = new();
        Assert.Empty(w.Resources.MergedDictionaries);
        Assert.Same(app.FindResource(BrandWindow.WindowStyle), w.Style);
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);

        // the tray's real menu, as TrayHost sets it (it is not opened: an open menu takes the mouse, and the icon is never put in the tray)
        using ShellTrayIcon icon = new();
        icon.SetMenu(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start, startsWithWindows: true).Menu, _ => { });
        ContextMenu menu = icon.Menu!;
        Assert.Empty(menu.Resources.MergedDictionaries);
        Assert.Same(app.FindResource("Brand.Style.ContextMenu"), menu.Style);
        foreach (MenuItem item in menu.Items.OfType<MenuItem>()) { Assert.Same(app.FindResource("Brand.Style.MenuItem"), item.Style); }
        Assert.Same(app.FindResource("Brand.Style.MenuSeparator"), menu.Items.OfType<Separator>().Single().Style);
        Border card = Card(menu);
        Assert.Equal(new CornerRadius(12), card.CornerRadius);   // the rounded card the design gives the tray menu
        Assert.False(menu.HasDropShadow);
        Step("the main window and the tray menu take their styles from the application");

        // Windows changing theme and high contrast: the application's tokens are swapped, the open window follows, and a tray menu made then wears the new set
        foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast, BrandMode.Light, BrandMode.Dark })
        {
            forced.Dispose();
            forced = BrandTheme.Force(mode);
            BrandTheme.WindowsChanged();   // what Windows' own messages do
            Settle(w);
            ResourceDictionary tokens = BrandTheme.Tokens(mode);
            Color window = ((SolidColorBrush)tokens["Brand.Window"]).Color;
            Color cardColour = ((SolidColorBrush)tokens["Brand.Card"]).Color;
            Assert.True(((SolidColorBrush)app.FindResource("Brand.Window")).Color == window, $"{mode}: the application's Brand.Window is not the set's");
            Assert.True(Assert.IsType<SolidColorBrush>(w.Background).Color == window, $"{mode}: the open main window's background is {w.Background}, not {window}");
            // A menu made earlier and closed is not checked: no window holds it, so the application's swap does not reach it (its card kept the light set
            // when this was tried), and whether it catches up when it is next opened needs an open menu on the desktop, which a test must not put there (#248).
            using ShellTrayIcon fresh = new();
            fresh.SetMenu(TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start, startsWithWindows: true).Menu, _ => { });
            Border freshCard = Card(fresh.Menu!);
            Assert.True(Assert.IsType<SolidColorBrush>(freshCard.Background).Color == cardColour, $"{mode}: the tray menu's card is {freshCard.Background}, not {cardColour}");
            Assert.Empty(w.Resources.MergedDictionaries);   // the swap is the application's: nothing was copied into the window
            Assert.Single(app.Resources.MergedDictionaries, d => d.Source is { } s && s.OriginalString.EndsWith(BrandTheme.TokenFile(mode), StringComparison.Ordinal));
            Step($"{mode}: the open window follows, and a tray menu made now wears the set");
        }
        forced.Dispose();
        w.Close();
    }

    /// <summary>The card the menu's template draws, with the template applied (the menu is never opened).</summary>
    private static Border Card(ContextMenu menu)
    {
        Assert.True(menu.ApplyTemplate(), "the menu's template was not applied");
        return Assert.IsType<Border>(VisualTreeHelper.GetChild(menu, 0));
    }

    private static void Settle(Window w)
    {
        w.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);   // the follower's swap, queued by WindowsChanged, and the re-resolved references after it
        Looks.Settle(w);
    }
}
