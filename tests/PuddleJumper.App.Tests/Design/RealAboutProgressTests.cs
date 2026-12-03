// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The About window and the progress window the way a person gets them (issue #230), not only as mock-ups: held to the design's word budget, to the mock-up's
/// own words, and drawn in the three colour sets. With <c>PJ_DESIGN_OUT</c> set the pictures are written as PNGs (the gallery's way), so what the real
/// windows look like can be put beside <c>docs\design\dialogs-*.png</c>.
/// </summary>
public sealed class RealAboutProgressTests
{
    private static void Settle(Window w)
    {
        Looks.ShowOutOfSight(w);
        w.UpdateLayout();
    }

    /// <summary>The window's contents laid out and counted (the words a person can read as it opens).</summary>
    private static int Shown(Window w)
    {
        Settle(w);
        return WordBudgetTests.Words((FrameworkElement)w.Content);
    }

    private static AboutWindow About() => new(_ => null, Path.GetTempPath(), () => true);

    // ---- About ----

    [Fact]
    public void TheRealAboutWindowStaysWithinItsBudgetAndTheSmallPrintIsBehindItsDisclosure() => Sta.Run(() =>
    {
        AboutWindow w = About();
        int shown = Shown(w);
        Assert.True(shown <= 34, $"{shown} words on show in the real About window, budget 34");
        Assert.True(shown >= 18, $"{shown} words is too few to be the window");
        Assert.False(w.ASmallPrint.IsExpanded);                               // closed until a person opens it
        Assert.False(w.ALegal.IsVisible || w.AShare.IsVisible || w.ANotAffiliated.IsVisible);
        w.ASmallPrint.IsExpanded = true;
        w.UpdateLayout();
        int all = WordBudgetTests.Words((FrameworkElement)w.Content);
        Assert.InRange(all - shown, 50, 130);                                  // the small print is all still there, and not an essay
        Assert.True(w.ALegal.IsVisible && w.AShare.IsVisible && w.ANotAffiliated.IsVisible);
        w.Close();
    });

    [Fact]
    public void TheRealAboutWindowSaysWhatTheMockUpSaysSoThePicturesAreTrue() => Sta.Run(() =>
    {
        AboutWindow w = About();
        AboutMock mock = new();
        Assert.Equal(mock.AWhat.Text, w.AWhat.Text);
        foreach ((Button real, Button drawn) in new[] { (w.ALicence, mock.ALicence), (w.ASource, mock.ASource), (w.ANotices, mock.ANotices), (w.AReport, mock.AReport), (w.AClose, mock.AClose) })
        {
            Assert.Equal(drawn.Content, real.Content);
            Assert.Equal(System.Windows.Automation.AutomationProperties.GetName(drawn), System.Windows.Automation.AutomationProperties.GetName(real));
            Assert.Equal(System.Windows.Automation.AutomationProperties.GetHelpText(drawn), System.Windows.Automation.AutomationProperties.GetHelpText(real));
        }
        Assert.Equal(mock.ASmallPrint.Header, w.ASmallPrint.Header);
        Assert.Equal("Legal, and what is shared", w.ASmallPrint.Header);
        // the three paragraphs of the mock-up's small print, word for word, in the real window's
        string[] drawnPrint = [.. ((StackPanel)mock.ASmallPrint.Content).Children.OfType<TextBlock>().Select(t => t.Text)];
        string[] realPrint = [w.ALegal.Text, w.AShare.Text, w.ANotAffiliated.Text];
        Assert.Equal(AboutWindow.LegalText, drawnPrint[0]);
        Assert.Equal(SharingNotice.Both, drawnPrint[1]);
        Assert.Equal(drawnPrint, realPrint);
        w.Close();
    });

    [Fact]
    public void TheSentenceOnShowIsTheDesignsAndItIsNotTheLongerAccountTheSetupNoticeKeeps() => Sta.Run(() =>
    {
        AboutWindow w = About();
        Assert.Equal("Shares a little of this PC's internet with people whose own is censored.", w.AWhat.Text);
        Assert.Equal(AboutWindow.Sentence, w.AWhat.Text);
        Assert.True(w.AWhat.Text.Split(' ').Length <= 14);
        Assert.DoesNotContain("proxy", w.AWhat.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Stargate", w.AWhat.Text, StringComparison.OrdinalIgnoreCase);
        w.Close();
    });

    // ---- Progress ----

    private static ProgressWindow Working()
    {
        ProgressWindow w = new("Puddle Jumper");
        w.Step(new ElevatedProgress(3, 6, "Setting the speed limit"));
        return w;
    }

    private static ProgressWindow Done()
    {
        ProgressWindow w = Working();
        w.End(new ElevatedResult(true, null, Undone: false));
        return w;
    }

    private static ProgressWindow Failed(ElevatedFix? fix = null)
    {
        ProgressWindow w = Working();
        w.End(new ElevatedResult(false, ElevatedRunner.PutBack, Undone: true), fix, fix is null ? null : _ => { });
        return w;
    }

    [Fact]
    public void TheRealProgressWindowStaysWithinTheBudgetInEveryStage() => Sta.Run(() =>
    {
        foreach ((string stage, Func<ProgressWindow> make, int budget) in new (string, Func<ProgressWindow>, int)[] { ("working", Working, 8), ("done", Done, 4), ("failed", () => Failed(), 20) })
        {
            ProgressWindow w = make();
            int words = Shown(w);
            Assert.True(words <= budget, $"{stage}: {words} words in the real window, budget {budget}");
            Assert.True(words >= 1, stage);
            w.Close();
        }
    });

    [Fact]
    public void TheRealProgressWindowSaysWhatTheMockUpSaysInEveryStage() => Sta.Run(() =>
    {
        foreach ((ProgressStage stage, Func<ProgressWindow> make) in new (ProgressStage, Func<ProgressWindow>)[] { (ProgressStage.Working, Working), (ProgressStage.Done, Done), (ProgressStage.Failed, () => Failed()) })
        {
            ProgressWindow w = make();
            ProgressMock mock = new(stage);
            Settle(w);
            Assert.Equal(mock.AHero.Visibility, w.AHero.Visibility);
            Assert.Equal(mock.AHero.Headline, w.AHero.Headline);
            Assert.Equal(mock.AHero.Level, w.AHero.Level);
            Assert.Equal(mock.AButtons.Visibility, w.AFooter.Visibility);
            Assert.Equal(mock.ABar.Visibility, w.ABar.Visibility);
            Assert.Equal(mock.ASay.Visibility, w.ASay.Visibility);
            if (stage != ProgressStage.Done) { Assert.Equal(mock.ASay.Text, w.ASay.Text); }
            w.Close();
        }
    });

    // ---- the pictures ----

    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    /// <summary>The window as it is drawn for a person, in one set (the real theme of high contrast cannot be switched on from a test, so its colours are stood in).</summary>
    private static RenderTargetBitmap Shot(BrandMode mode, Func<Window> make, Action<Window>? then = null)
    {
        using IDisposable brand = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        Window w = make();
        if (mode == BrandMode.HighContrast)
        {
            foreach ((object key, Color colour) in Scenes.HighContrastBlack) { w.Resources[key] = colour; }
        }
        then?.Invoke(w);
        Settle(w);
        // what the window holds (the frame is drawn around it by the gallery, as Windows would): its own page colour, then its content
        FrameworkElement content = (FrameworkElement)w.Content;
        RenderTargetBitmap picture = new((int)Math.Ceiling(content.ActualWidth), (int)Math.Ceiling(content.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        DrawingVisual page = new();
        using (DrawingContext dc = page.RenderOpen()) { dc.DrawRectangle(w.Background, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight)); }
        picture.Render(page);
        picture.Render(content);
        picture.Freeze();
        w.Close();
        return picture;
    }

    private static Border Cell(BrandMode mode, string title, RenderTargetBitmap shot, bool hideTitle)
    {
        Border framed = Scenes.Framed(mode, title, new Image { Source = shot, Stretch = Stretch.None, SnapsToDevicePixels = true }, hideTitle);
        framed.Margin = new Thickness(0, 0, 28, 28);
        framed.VerticalAlignment = VerticalAlignment.Top;
        framed.HorizontalAlignment = HorizontalAlignment.Left;
        return framed;
    }

    private static void Emit(BrandMode mode, string name, params Border[] cells)
    {
        WrapPanel sheet = new() { Width = 1590, Orientation = Orientation.Horizontal };
        foreach (Border cell in cells) { _ = sheet.Children.Add(cell); }
        BitmapSource picture = Scenes.Picture(Scenes.Host(mode, sheet), mode);
        Assert.True(picture.PixelWidth > 100 && picture.PixelHeight > 100, name);
        if (Scenes.OutFolder is { } folder) { Scenes.Save(picture, Path.Combine(folder, $"{name}-{Scenes.Slug(mode)}.png")); }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealAboutWindowDrawsClosedAndOpen(BrandMode mode) => Sta.Run(() =>
    {
        RenderTargetBitmap closed = Shot(mode, About);
        RenderTargetBitmap open = Shot(mode, About, w => ((AboutWindow)w).ASmallPrint.IsExpanded = true);
        Assert.True(open.PixelHeight > closed.PixelHeight, "opening the small print makes room for it");
        Emit(mode, "real-about", Cell(mode, "About Puddle Jumper", closed, hideTitle: true), Cell(mode, "About Puddle Jumper", open, hideTitle: true));
    });

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheRealProgressWindowDrawsWorkingDoneAndNotFinished(BrandMode mode) => Sta.Run(() =>
    {
        ElevatedFix fix = new(ElevatedFixKind.GetInstaller, "https://example.test/");
        Emit(
            mode,
            "real-progress",
            Cell(mode, "Puddle Jumper", Shot(mode, Working), hideTitle: false),
            Cell(mode, "Puddle Jumper: Done", Shot(mode, Done), hideTitle: false),
            Cell(mode, "Puddle Jumper: It did not finish", Shot(mode, () => Failed()), hideTitle: false),
            Cell(mode, "Puddle Jumper: It did not finish", Shot(mode, () => Failed(fix)), hideTitle: false));
    });
}
