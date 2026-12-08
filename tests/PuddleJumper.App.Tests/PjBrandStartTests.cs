// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Media;
using Sgc.Shell.Design;
using PjMain = PuddleJumper.App.MainWindow;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>The family's look at the start of the app (issue #24): the application holds it and follows Windows, and a window names its style.</summary>
public sealed class PjBrandStartTests
{
    private static string Read(string relative) => File.ReadAllText(Repo.File(relative));

    [Fact]
    public void TheApplicationMergesTheFamilysLookAndFollowsWindowsOnce()
    {
        Assert.Contains("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml", Read("src/PuddleJumper.App/App.xaml"), StringComparison.Ordinal);
        string start = Read("src/PuddleJumper.App/App.xaml.cs");
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(start, @"BrandTheme\.FollowWhile\(Resources\)"));   // once: each call would listen to Windows again; FollowWhile, so the app lets go of Windows' events when it ends
        Assert.True(start.IndexOf("BrandTheme.Follow", StringComparison.Ordinal) < start.IndexOf("new AppShell", StringComparison.Ordinal), "the look is in place before the first window is made");
    }

    [Fact]
    public void TheApplicationsResourcesHaveTheShapeTheLiveTestUsesAFileMergedIntoTheTopLevelDictionaryAndNothingElse()
    {
        // BrandLiveTests follows a window's resources, because a test beside the others cannot make an Application; it is a fair stand-in only while the application's are the same
        // shape. PjAppLookTests runs the real Application, in a process of its own (#19)
        System.Xml.Linq.XDocument app = System.Xml.Linq.XDocument.Parse(Read("src/PuddleJumper.App/App.xaml"));
        System.Xml.Linq.XNamespace p = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
        System.Xml.Linq.XElement resources = Assert.Single(app.Root!.Elements(p + "Application.Resources")).Elements().Single();
        Assert.Equal(p + "ResourceDictionary", resources.Name);
        Assert.DoesNotContain(resources.Attributes(), a => a.Name.LocalName == "Source");          // no file of its own at the top: the tokens go there, over the light ones in Brand.xaml
        System.Xml.Linq.XElement merged = Assert.Single(resources.Elements(p + "ResourceDictionary.MergedDictionaries")).Elements().Single();
        Assert.Equal("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml", (string?)merged.Attribute("Source"));
        Assert.Single(resources.Descendants(p + "ResourceDictionary"));   // the one Brand.xaml, no other dictionary
    }

    [Fact]
    public void TheMainWindowNamesTheWindowStyleSoTheApplicationsLookReachesIt()
    {
        string xaml = Read("src/PuddleJumper.App/MainWindow.xaml");
        Assert.Contains("Style=\"{DynamicResource Brand.Style.Window}\"", xaml, StringComparison.Ordinal);
    }

    [Fact]
    public void AWindowBuiltWithNoApplicationLookWearsOneOfItsOwnInTheColoursWindowsAsksFor() => Sta.Run(() =>
    {
        Assert.False(BrandWindow.AppHasLook);   // a test has no App.xaml
        foreach (BrandMode mode in new[] { BrandMode.Light, BrandMode.Dark })
        {
            using IDisposable forced = BrandTheme.Force(mode);
            PjMain w = new();
            Assert.Same(w.FindResource(BrandWindow.WindowStyle), w.Style);
            Color page = Assert.IsType<SolidColorBrush>(w.Background).Color;
            Color expected = Assert.IsType<SolidColorBrush>(BrandTheme.Tokens(mode)["Brand.Window"]).Color;
            Assert.Equal(expected, page);
            w.Close();
        }
    });

    [Fact]
    public void ColouringTheTitleBarNeverThrowsWhetherOrNotTheWindowHasAHandleYet() => Sta.Run(() =>
    {
        PjMain w = new();
        BrandWindow.ColourTitleBar(w, hideTitle: true);
        Looks.ShowOutOfSight(w);
        BrandWindow.ColourTitleBar(w, hideTitle: false);
        w.Close();
    });

    [Fact]
    public void AWindowMadeBeforeHighContrastIsSwitchedAndShownAfterItHasTheTitleBarOfTheSetWindowsAsksForWhenItIsShown() => Sta.Run(() =>
    {
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable watch = BrandTitleBar.Watch(set);
        Shown(on: true);
        Shown(on: false);

        void Shown(bool on)
        {
            PjMain w;
            using (Sgc.Shell.Contrast.Force(!on)) { w = new PjMain(); }   // made, and its title bar asked for, in one set
            try
            {
                using IDisposable now = Sgc.Shell.Contrast.Force(on);     // high contrast switched before it is shown, with no report reaching it yet
                Looks.ShowOutOfSight(w);
                IntPtr handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
                (IntPtr, int, int, int)[] its = set.Where(s => s.Window == handle && s.Attribute == BrandTitleBar.AttributeCaptionColor).ToArray();
                Assert.NotEmpty(its);
                Assert.All(its, s => Assert.Equal(on ? BrandTitleBar.Default : BrandTitleBar.Surface, s.Item3));   // never drawn in the set it was made in
            }
            finally { w.Close(); }
        }
    });
}
