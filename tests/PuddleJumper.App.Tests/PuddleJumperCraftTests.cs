// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Sgc.Shell.Design;
using PjMark = PuddleJumper.App.PuddleJumperMark;

namespace PuddleJumper.App.Tests;

/// <summary>The craft by itself, for the picture at the top of a window, and the mark for the title bar.</summary>
public sealed class PuddleJumperCraftTests
{
    private static readonly BrandMode[] s_modes = [BrandMode.Light, BrandMode.Dark, BrandMode.HighContrast], s_coloured = [BrandMode.Light, BrandMode.Dark];
    private static readonly bool[] s_both = [true, false];
    private static readonly double[] s_scales = [1.0, 1.25, 1.5, 2.0];

    private static CraftLook Look(BrandMode mode, bool flying) => new(mode, flying, Brushes.White, Brushes.Black);

    private static List<GeometryDrawing> Parts(Drawing drawing) =>
        drawing is DrawingGroup group ? [.. group.Children.SelectMany(Parts)] : drawing is GeometryDrawing one ? [one] : [];

    private static Color Fill(GeometryDrawing part) => ((SolidColorBrush)part.Brush).Color;

    /// <summary>The library's picture asks for a craft about 100 long, its nose to the right and its middle at 0,0.</summary>
    [Fact]
    public void ItIsAboutAHundredLongAndPointsToTheRight() => Sta.Run(() =>
    {
        foreach (BrandMode mode in s_modes)
        {
            foreach (bool flying in s_both)
            {
                Drawing craft = PuddleJumper.App.PuddleJumperCraft.Draw(Look(mode, flying));
                Assert.True(craft.IsFrozen);
                Rect at = craft.Bounds;
                Assert.InRange(at.Width, 98, 110);
                Assert.InRange((at.Left + at.Right) / 2, -3, 8);
                Assert.Equal(0, at.Top + at.Bottom, 0.01);
                Assert.Equal(56, at.Right, 0.01);   // the pointed nose
            }
        }
    });

    /// <summary>A window's colours in high contrast follow Windows, so their brushes cannot be frozen; the picture takes the colour of the moment.</summary>
    [Fact]
    public void ItTakesWindowsLiveColours() => Sta.Run(() =>
    {
        SolidColorBrush live = new();
        System.Windows.Data.BindingOperations.SetBinding(live, SolidColorBrush.ColorProperty, new System.Windows.Data.Binding { Source = Colors.Yellow });
        Assert.False(live.CanFreeze);
        foreach (bool flying in s_both)
        {
            Drawing craft = PuddleJumper.App.PuddleJumperCraft.Draw(new CraftLook(BrandMode.HighContrast, flying, live, live));
            Assert.True(craft.IsFrozen);
            Assert.All(Parts(craft), part => Assert.Equal(Colors.Yellow, Fill(part)));
        }
    });

    [Fact]
    public void ItsShapesAreTheLogosOwn()
    {
        string svg = File.ReadAllText(Repo.File("assets/logo-pj/mark.svg")), mono = File.ReadAllText(Repo.File("assets/logo-pj/mark-mono.svg"));
        string[] drawn = [.. XDocument.Parse(svg).Descendants().Concat(XDocument.Parse(mono).Descendants()).Select(e => (string?)e.Attribute("d")).OfType<string>().Select(Plain)];
        foreach (string shape in new[] { PuddleJumper.App.PuddleJumperCraft.Engine, PuddleJumper.App.PuddleJumperCraft.Wings, PuddleJumper.App.PuddleJumperCraft.Edges, PuddleJumper.App.PuddleJumperCraft.Hull, PuddleJumper.App.PuddleJumperCraft.Canopy })
        {
            Assert.Contains(Plain(shape), drawn);
        }

        static string Plain(string d) => string.Concat(d.Where(c => !char.IsWhiteSpace(c) && c != ','));
    }

    /// <summary>Orange is the working engine's alone, and what stands still wears no colour of the family's pair (DESIGN_SYSTEM.md section 2.3).</summary>
    [Fact]
    public void TheEngineGlowsOnlyOnItsWayAndTheParkedCraftIsGrey() => Sta.Run(() =>
    {
        Color orange = PjMark.Hex("#E76624"), blue = PjMark.Hex("#338CED");
        foreach (BrandMode mode in s_coloured)
        {
            List<GeometryDrawing> flying = Parts(PuddleJumper.App.PuddleJumperCraft.Draw(Look(mode, true))), parked = Parts(PuddleJumper.App.PuddleJumperCraft.Draw(Look(mode, false)));
            Assert.Single(flying, p => Fill(p) == orange);
            Assert.DoesNotContain(parked, p => Fill(p) == orange || Fill(p) == blue);
            Assert.True(parked.Count < flying.Count);   // no wing edges where it stands
        }
    });

    [Fact]
    public void InHighContrastItIsWindowsTwoColours() => Sta.Run(() =>
    {
        foreach (bool flying in s_both)
        {
            Assert.All(Parts(PuddleJumper.App.PuddleJumperCraft.Draw(Look(BrandMode.HighContrast, flying))), p => Assert.True(p.Brush == Brushes.White || p.Brush == Brushes.Black));
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheTitleBarsMarkIsSquareStillAndFillsItsRoom(bool contrast) => Sta.Run(() =>
    {
        using IDisposable high = Sgc.Shell.Contrast.Force(contrast);
        DrawingImage mark = Assert.IsType<DrawingImage>(PjMark.Image());
        Assert.True(mark.IsFrozen);
        Assert.Equal(mark.Width, mark.Height, 0.01);
        List<GeometryDrawing> parts = Parts(mark.Drawing);
        Assert.True(parts.Count >= 3);
        if (contrast) { Assert.All(parts.Skip(1), p => Assert.Equal(SystemColors.WindowTextColor, ((SolidColorBrush)(p.Brush ?? p.Pen.Brush)).Color)); }
        else { Assert.Contains(parts, p => p.Pen?.Brush is SolidColorBrush b && b.Color == PjMark.Hex("#338CED")); }
        // 16 of the bar's points: it is seen, and it reaches the edges of its room
        foreach (double scale in s_scales)
        {
            int side = (int)(16 * scale);
            DrawingVisual v = new();
            using (DrawingContext dc = v.RenderOpen()) { dc.DrawImage(mark, new Rect(0, 0, 16, 16)); }
            RenderTargetBitmap shot = new(side, side, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            shot.Render(v);
            byte[] bytes = new byte[side * side * 4];
            shot.CopyPixels(bytes, side * 4, 0);
            int seen = Enumerable.Range(0, side * side).Count(i => bytes[(i * 4) + 3] > 128);
            Assert.InRange(seen / (double)(side * side), 0.15, 0.75);
        }
    });

    /// <summary>The pictures to look at: the craft in every look and the mark in the title bar's own size. Written only with PJ_DESIGN_OUT set.</summary>
    [Fact]
    public void ThePicturesAreWrittenForTheGallery() => Sta.Run(() =>
    {
        if (Environment.GetEnvironmentVariable("PJ_DESIGN_OUT") is not { Length: > 0 } folder) { return; }
        DrawingVisual v = new();
        using (DrawingContext dc = v.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(PjMark.Hex("#1E2227")), null, new Rect(0, 0, 640, 40));
            using (Sgc.Shell.Contrast.Force(false)) { dc.DrawImage(PjMark.Image(), new Rect(12, 12, 16, 16)); dc.DrawImage(PjMark.Image(), new Rect(44, 8, 24, 24)); }
            int x = 0;
            foreach (BrandMode mode in s_modes)
            {
                foreach (bool flying in s_both)
                {
                    dc.DrawRectangle(new SolidColorBrush(PjMark.Hex(mode == BrandMode.Light ? "#E1E9F3" : mode == BrandMode.Dark ? "#0A0D12" : "#000000")), null, new Rect(x, 40, 106, 90));
                    dc.PushTransform(new TranslateTransform(x + 50, 85));
                    dc.PushTransform(new ScaleTransform(.8, .8));
                    dc.DrawDrawing(PuddleJumper.App.PuddleJumperCraft.Draw(Look(mode, flying)));
                    dc.Pop();
                    dc.Pop();
                    x += 106;
                }
            }
        }
        RenderTargetBitmap shot = new(1280, 260, 192, 192, PixelFormats.Pbgra32);
        shot.Render(v);
        PngBitmapEncoder png = new();
        png.Frames.Add(BitmapFrame.Create(shot));
        using FileStream file = File.Create(System.IO.Path.Combine(folder, "craft-and-mark.png"));
        png.Save(file);
    });
}
