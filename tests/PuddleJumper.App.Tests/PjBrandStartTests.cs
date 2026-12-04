// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Media;
using Sgc.Shell.Design;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

/// <summary>The family's look at the start of the app (issue #230): the application holds it and follows Windows, and a window names its style.</summary>
public sealed class PjBrandStartTests
{
    private static string Read(string relative) => File.ReadAllText(Repo.File(relative));

    [Fact]
    public void TheApplicationMergesTheFamilysLookAndFollowsWindowsOnce()
    {
        Assert.Contains("pack://application:,,,/Sgc.Shell;component/Design/Brand.xaml", Read("src/PuddleJumper.App/App.xaml"), StringComparison.Ordinal);
        string start = Read("src/PuddleJumper.App/App.xaml.cs");
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Count(start, @"BrandTheme\.Follow\(Resources\)"));   // once: each call would listen to Windows again
        Assert.True(start.IndexOf("BrandTheme.Follow", StringComparison.Ordinal) < start.IndexOf("new AppShell", StringComparison.Ordinal), "the look is in place before the first window is made");
    }

    [Fact]
    public void TheApplicationsResourcesHaveTheShapeTheLiveTestUsesAFileMergedIntoTheTopLevelDictionaryAndNothingElse()
    {
        // BrandLiveTests follows a window's resources, because a test beside the others cannot make an Application; it is a fair stand-in only while the application's are the same
        // shape. PjAppLookTests runs the real Application, in a process of its own (#248)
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
}
