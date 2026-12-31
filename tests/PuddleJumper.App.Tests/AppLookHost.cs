// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell.Design;
using Sgc.Tray;
using PjApp = PuddleJumper.App.App;
using PjMain = PuddleJumper.App.MainWindow;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>
/// The test project's own entry point (it replaces the empty one the test SDK writes, <c>GenerateProgramFile</c> is off). Run with nothing it does nothing, as
/// that one did. Run with <see cref="Switch"/> (by <see cref="PjAppLookTests"/>, in a process of its own: there is one Application to a process and it cannot be
/// made again, and the other tests build their windows with none) it does what the installed app does at the start for its look and checks the look path the
/// window tests cannot reach: the real <c>App</c> with App.xaml's resources, <c>BrandTheme.Follow</c> on them, the main window and the tray's real menu.
/// </summary>
internal static class AppLookHost
{
    /// <summary>The argument that runs the check.</summary>
    internal const string Switch = "--app-look";

    /// <summary>The argument that runs only the check of a tray menu that is open while Windows changes theme (<see cref="CheckOpenedMenuFollows"/>).</summary>
    internal const string OpenedMenuSwitch = "--app-look-opened-menu";

    /// <summary>What the check writes last when every step passed.</summary>
    internal const string Done = "app look: every check passed";

    [STAThread]
    private static int Main(string[] args)
    {
        Action? check = args switch
        {
            [Switch] => Check,
            [OpenedMenuSwitch] => CheckOpenedMenuFollows,
            _ => null,
        };
        if (check is null) { return 0; }
        try
        {
            check();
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

    /// <summary>What App.Main and App.OnStartup do for the look, and nothing else: no lock, no tray icon in the real tray, no proxy. Starts in the light set.</summary>
    private static PjApp Start(out IDisposable forced)
    {
        PjApp app = new();
        app.InitializeComponent();   // App.xaml: Brand.xaml merged into the application's resources
        forced = BrandTheme.Force(BrandMode.Light);   // the machine's own theme is left out: each set is asked for in turn
        BrandTheme.Follow(app.Resources);   // as OnStartup does, before the first window
        Assert.True(BrandWindow.AppHasLook, "the application holds no Brand.Style.Window: App.xaml's merge is missing");
        return app;
    }

    /// <summary>Windows changes to <paramref name="mode"/>: the forced set is swapped and Windows' own message is sent, then the window settles.</summary>
    private static void Change(ref IDisposable forced, BrandMode mode, Window w)
    {
        forced.Dispose();
        forced = BrandTheme.Force(mode);
        BrandTheme.WindowsChanged();   // what Windows' own messages do
        Settle(w);
    }

    /// <summary>The tray's entries as TrayHost gives them while sharing is off.</summary>
    private static IReadOnlyList<TrayMenuItem> Entries() => TrayModel.Of(SnowflakeSummary.Of(null), ControlAction.Start).Menu;

    private static Color CardColour(ContextMenu menu) => Assert.IsType<SolidColorBrush>(Card(menu).Background).Color;

    private static Color TokenColour(BrandMode mode, string key) => ((SolidColorBrush)BrandTheme.Tokens(mode)[key]).Color;

    private static void Check()
    {
        PjApp app = Start(out IDisposable forced);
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
        SortedSet<string> inCode = [];
        foreach (string file in Directory.EnumerateFiles(src, "*.cs", SearchOption.TopDirectoryOnly))
        {
            // every key the code names, styles and colours alike (Settings sets the warning's colour by its key); a file name such as "Brand.xaml" is not a key
            foreach (Match m in Regex.Matches(File.ReadAllText(file), "\"(Brand\\.[A-Za-z][\\w.]*)\"").Where(m => !m.Groups[1].Value.EndsWith(".xaml", StringComparison.Ordinal))) { inCode.Add(m.Groups[1].Value); }
        }
        Assert.Contains("Brand.Style.ContextMenu", inCode);
        Assert.Contains("Brand.DangerText", inCode);   // SettingsWindow.Form.cs sets the problem line's colour by its key: the pattern reaches colours, not only styles
        named.UnionWith(inCode);
        foreach (string key in named) { Assert.True(app.TryFindResource(key) is not null, $"{key}, which Puddle Jumper names, is not found from the application"); }
        Step($"{defined.Length} keys ({styleKeys.Length} styles) defined and {named.Count} keys named are found from the application");

        // the main window wears the application's look and holds none of its own (BrandWindow.Prepare adds nothing when the application has it)
        PjMain w = new();
        Assert.Empty(w.Resources.MergedDictionaries);
        Assert.Same(app.FindResource(BrandWindow.WindowStyle), w.Style);
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);

        // the tray's real menu, as TrayHost sets it (it is not opened: an open menu takes the mouse, and the icon is never put in the tray)
        using PjTrayIcon icon = PjTrayIcon.Real();
        icon.SetMenu(Entries(), _ => { });
        ContextMenu menu = icon.MenuNow();
        Assert.Empty(menu.Resources.MergedDictionaries);
        Assert.Same(app.FindResource("Brand.Style.ContextMenu"), menu.Style);
        foreach (MenuItem item in menu.Items.OfType<MenuItem>()) { Assert.Same(app.FindResource("Brand.Style.MenuItem"), item.Style); }
        Assert.Same(app.FindResource("Brand.Style.MenuSeparator"), menu.Items.OfType<Separator>().Single().Style);
        Border card = Card(menu);
        Assert.Equal(new CornerRadius(12), card.CornerRadius);   // the rounded card the design gives the tray menu
        Assert.False(menu.HasDropShadow);
        Step("the main window and the tray menu take their styles from the application");

        // Windows changing theme and high contrast: the application's tokens are swapped, the open window follows, every key Puddle Jumper names is found and every
        // colour it names comes from the set that is in, and a tray menu made then wears the new set
        ResourceDictionary lightTokens = BrandTheme.Tokens(BrandMode.Light);
        // three since the notices and the state mark came from the library, which tests their colours in every set itself
        Assert.True(named.Count(lightTokens.Contains) >= 3, "Puddle Jumper names fewer than three colours: the keys are no longer collected");
        BrandMode last = BrandMode.Light;
        foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast, BrandMode.Light, BrandMode.Dark })
        {
            Change(ref forced, mode, w);
            last = mode;
            Color window = TokenColour(mode, "Brand.Window");
            Color cardColour = TokenColour(mode, "Brand.Card");
            Assert.True(((SolidColorBrush)app.FindResource("Brand.Window")).Color == window, $"{mode}: the application's Brand.Window is not the set's");
            Assert.True(Assert.IsType<SolidColorBrush>(w.Background).Color == window, $"{mode}: the open main window's background is {w.Background}, not {window}");
            ResourceDictionary set = BrandTheme.Tokens(mode);
            foreach (string key in named)
            {
                object? found = app.TryFindResource(key);
                Assert.True(found is not null, $"{mode}: {key}, which Puddle Jumper names, is not found from the application");
                if (!lightTokens.Contains(key)) { continue; }   // a style or a size: the same in every set
                // a colour must come from the set that is in: Brand.xaml keeps the light set under it, so a key missing from this set would still be found, in light colours
                Assert.True(set.Contains(key), $"{mode}: {key}, which Puddle Jumper names, is not in {BrandTheme.TokenFile(mode)} (it is found in the light set under it)");
                if (set[key] is SolidColorBrush want) { Assert.True(Assert.IsType<SolidColorBrush>(found).Color == want.Color, $"{mode}: {key} is {found}, not the set's {want.Color}"); }
            }
            Color fresh = CardColour(icon.MenuNow());
            Assert.True(fresh == cardColour, $"{mode}: the tray menu's card is {fresh}, not {cardColour}");
            Assert.Empty(w.Resources.MergedDictionaries);   // the swap is the application's: nothing was copied into the window
            Assert.Single(app.Resources.MergedDictionaries, d => d.Source is { } s && s.OriginalString.EndsWith(BrandTheme.TokenFile(mode), StringComparison.Ordinal));
            Step($"{mode}: the open window follows, every named key is found, and a tray menu made now wears the set");
        }

        forced.Dispose();
        w.Close();
    }

    /// <summary>Windows changes theme or contrast while the tray menu is open: it stays open and wears the new set.</summary>
    private static void CheckOpenedMenuFollows()
    {
        PjApp app = Start(out IDisposable forced);
        PjMain w = new();   // the open main window, as in the installed app, so that Windows' message has a window to reach
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        using ShellTrayIcon shared = new(MainWindow.AppName, (what, error) => Step(what + ": " + error));
        using PjTrayIcon icon = new(shared);
        icon.SetState("Switched off", SummaryLevel.Paused, null);
        icon.SetMenu(Entries(), _ => { });
        shared.Taskbar.ShowContextMenu(default);
        ContextMenu menu = shared.Taskbar.ContextMenu;
        Assert.True(shared.IsMenuOpen, "the menu did not open: this check cannot tell a menu that closed from one that was never open");
        try
        {
            foreach (BrandMode mode in new[] { BrandMode.Dark, BrandMode.Light, BrandMode.HighContrast, BrandMode.Dark, BrandMode.HighContrast, BrandMode.Light })
            {
                Change(ref forced, mode, w);
                Assert.True(shared.IsMenuOpen, $"{mode}: the open menu was closed by the change");
                Color want = TokenColour(mode, "Brand.Card");
                Assert.True(CardColour(menu) == want, $"{mode}: the open menu has the card {CardColour(menu)}, not the set's {want}");
                Color text = TokenColour(mode, "Brand.Text");
                Assert.True(Assert.IsType<SolidColorBrush>(menu.Items.OfType<MenuItem>().First().Foreground).Color == text, $"{mode}: the open menu's text did not follow the set");
                Step($"{mode}: the open menu wears the set");
            }
            Border card = Card(menu);
            Assert.False(Sta.Until(() => !ReferenceEquals(card, Card(menu)), MenuLook.SettleAfter + TimeSpan.FromSeconds(1)),
                "one change drew the open menu twice");
            Reload(app.Resources, BrandMode.Light);
            BrandTheme.WindowsChanged();
            Settle(w);
            Assert.NotSame(card, Card(menu));
            Step("one change draws the open menu once, and a set put in again draws it again");
        }
        finally { menu.IsOpen = false; }
        forced.Dispose();
        w.Close();
    }

    /// <summary>What the application's follower does when it puts the same set in again.</summary>
    private static void Reload(ResourceDictionary resources, BrandMode mode)
    {
        ResourceDictionary current = BrandTheme.TokenSetIn(resources) ?? throw new InvalidOperationException("the application holds no token set");
        Assert.True(Replace(resources, current, BrandTheme.Tokens(mode)), "the token set was not found to replace");
    }

    private static bool Replace(ResourceDictionary inside, ResourceDictionary current, ResourceDictionary with)
    {
        int at = inside.MergedDictionaries.IndexOf(current);
        if (at < 0) { return inside.MergedDictionaries.Any(inner => Replace(inner, current, with)); }
        inside.MergedDictionaries[at] = with;
        return true;
    }

    /// <summary>The card the menu's template draws, with the template applied (the menu is never opened).</summary>
    private static Border Card(ContextMenu menu)
    {
        menu.ApplyTemplate();   // false when it was applied before: the card is there either way
        Assert.True(VisualTreeHelper.GetChildrenCount(menu) == 1, "the menu's template was not applied");
        Grid root = Assert.IsType<Grid>(VisualTreeHelper.GetChild(menu, 0));   // the card, over the element that casts its shadow
        return Assert.IsType<Border>(root.Children[root.Children.Count - 1]);
    }

    private static void Settle(Window w)
    {
        w.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);   // the follower's swap, queued by WindowsChanged, and the re-resolved references after it
        Looks.Settle(w);
    }
}
