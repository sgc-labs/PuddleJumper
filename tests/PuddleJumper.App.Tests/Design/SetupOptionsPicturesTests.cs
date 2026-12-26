// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
extern alias setup;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sgc.Setup;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjSetup = setup::PuddleJumper.Setup;

namespace PuddleJumper.App.Tests.Design;

/// <summary>
/// The pictures of the setup window before a first install, with **Options** closed and open, in Puddle Jumper's own words. With <c>PJ_DESIGN_OUT</c> set they are written
/// as <c>setup-options-closed-*.png</c> and <c>setup-options-open-*.png</c>, at 100% and 150%, in the three colour sets; open also
/// at the biggest text (<c>setup-options-open-225-*.png</c>) and with the privacy page's address, shown when no browser opens (<c>setup-options-address-*.png</c>).
/// Then the pages whose words depend on sharing, in each of their forms (<c>setup-remove-*.png</c>, <c>setup-installed-*.png</c>, <c>setup-updated-*.png</c>).
/// </summary>
public sealed class SetupOptionsPicturesTests
{
    public static TheoryData<BrandMode> Modes => new() { BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast };

    [Theory]
    [MemberData(nameof(Modes))]
    public void TheFirstPageWithOptionsClosedAndOpenIsDrawn(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable brand = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        SetupWindow w = Open(PjSetup.SetupWording.Facts, mode);
        try
        {
            w.Offer([true, true]);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, PjSetup.SetupWording.Words, 0));
            Looks.ShowOutOfSight(w);
            Looks.Settle(w);
            Save(w, "setup-options-closed", mode);

            PressOptions(w);
            Looks.Settle(w);
            Save(w, "setup-options-open", mode);

            w.ShowAddress(SetupLink.Privacy);
            Looks.Settle(w);
            Save(w, "setup-options-address", mode);
        }
        finally { w.MayClose = true; w.Close(); }
    });

    [Fact]
    public void TheFirstPageWithOptionsOpenIsDrawnAtTheBiggestText() => Sta.Run(() =>
    {
        using IDisposable brand = BrandTheme.Force(BrandMode.Light);
        using IDisposable size = TextScale.Force(225);
        SetupWindow w = new(PjSetup.SetupWording.Facts);
        try
        {
            w.Offer([true, true]);
            w.Present(SetupScreens.For(SetupStep.Ready, SetupJob.Install, SetupRefusal.None, PjSetup.SetupWording.Words, 0));
            Looks.ShowOutOfSight(w);
            PressOptions(w);
            Looks.Settle(w);
            Save(w, "setup-options-open-225", BrandMode.Light);
        }
        finally { w.MayClose = true; w.Close(); }
    });

    private static readonly int[] TextSizes = [100, 225];

    /// <summary>The removal's question, and the last page after an install and an update, for each thing setup can see of sharing.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void ThePagesThatDependOnSharingAreDrawnInEveryForm(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable brand = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        foreach (int percent in TextSizes)
        {
            using IDisposable size = TextScale.Force(percent);
            string text = percent == 100 ? "" : "-225";
            foreach (PjSetup.SharingOnThisPc now in Enum.GetValues<PjSetup.SharingOnThisPc>())
            {
                SetupWords words = PjSetup.SetupWording.WordsFor(PjSetup.SharingOnThisPc.Running, now);
                foreach ((string name, SetupStep step, SetupJob job) in new[]
                    { ("remove", SetupStep.Ready, SetupJob.Remove), ("installed", SetupStep.Done, SetupJob.Install), ("updated", SetupStep.Done, SetupJob.Update) })
                {
                    SetupWindow w = Open(PjSetup.SetupWording.Facts with { Words = words }, mode);
                    try
                    {
                        w.Present(SetupScreens.For(step, job, SetupRefusal.None, words, programThere: true));
                        Looks.ShowOutOfSight(w);
                        Looks.Settle(w);
                        Save(w, $"setup-{name}-{now.ToString().ToLowerInvariant()}{text}", mode);
                    }
                    finally { w.MayClose = true; w.Close(); }
                }
            }
        }
    });

    /// <summary>The last page of a removal that left files of sharing, whose full path must be readable at every text size, and the first page where only files are there.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void ARemovalThatLeftFilesIsDrawnInEveryForm(BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable brand = BrandTheme.Force(mode);
        using IDisposable contrast = Contrast.Force(mode == BrandMode.HighContrast);
        const string folder = @"C:\ProgramData\SGC Labs\Snowflake";
        string[] one = [folder], both = [folder, folder + ".kept"];
        foreach (int percent in (ReadOnlySpan<int>)[100, 150, 225])
        {
            using IDisposable size = TextScale.Force(percent);
            foreach ((string name, PjSetup.SharingOnThisPc before, string[] left, SetupStep step, bool restart) in new[]
            {
                ("left", PjSetup.SharingOnThisPc.Running, one, SetupStep.Done, false),
                ("left-both", PjSetup.SharingOnThisPc.Running, both, SetupStep.Done, true),
                ("left-unknown", PjSetup.SharingOnThisPc.None, both, SetupStep.Done, false),
                ("files-only", PjSetup.SharingOnThisPc.None, one, SetupStep.Ready, false),
            })
            {
                SetupWords words = PjSetup.SetupWording.WordsFor(before, PjSetup.SharingOnThisPc.None, left);
                SetupWindow w = Open(PjSetup.SetupWording.Facts with { Words = words }, mode);
                try
                {
                    w.Present(SetupScreens.For(step, SetupJob.Remove, SetupRefusal.None, words, restartRequired: restart));
                    Looks.ShowOutOfSight(w);
                    Looks.Settle(w);
                    Save(w, $"setup-remove-{name}-{percent}", mode);
                }
                finally { w.MayClose = true; w.Close(); }
            }
        }
    });

    private static SetupWindow Open(SetupFacts facts, BrandMode mode)
    {
        SetupWindow w = new(facts);
        if (mode == BrandMode.HighContrast)
        {
            foreach ((object key, Color colour) in Scenes.HighContrastBlack) { w.Resources[key] = colour; }
        }
        return w;
    }

    private static void PressOptions(SetupWindow w)
    {
        ButtonBase options = Assert.IsAssignableFrom<ButtonBase>(w.FindName("AOptions"));
        Assert.Equal(Visibility.Visible, options.Visibility);
        AutomationPeer heard = UIElementAutomationPeer.CreatePeerForElement(options);
        Assert.IsAssignableFrom<IExpandCollapseProvider>(heard.GetPattern(PatternInterface.ExpandCollapse)).Expand();
        Looks.Settle(w);
        Assert.Equal(Visibility.Visible, Assert.IsAssignableFrom<FrameworkElement>(w.FindName("ATicks")).Visibility);
    }

    private static void Save(Window w, string name, BrandMode mode)
    {
        w.UpdateLayout();
        foreach (double scale in Scenes.Scales)
        {
            BitmapSource shot = Looks.Picture(w, scale, Scenes.Backdrop(mode));
            Assert.True(shot.PixelWidth > 100 && shot.PixelHeight > 100, name);
            if (w.TryFindResource("Brand.HeaderRim") is not SolidColorBrush rim) { throw new InvalidOperationException($"{name}: the window has no rim colour for its edge."); }
            if (mode == BrandMode.HighContrast) { Assert.Equal(Colors.White, rim.Color); }   // the stand-in's white, so the black page does not run into the black behind it
            // the edge Windows draws round a window (left, right and bottom), which a picture of the client area lacks (sgc-labs/sgc-shared#178)
            if (Scenes.OutFolder is { } folder) { Scenes.Save(WindowEdge.Add(shot, rim.Color, scale), Path.Join(folder, $"{name}-{Scenes.Slug(mode)}{Scenes.At(scale)}.png")); }
        }
    }
}
