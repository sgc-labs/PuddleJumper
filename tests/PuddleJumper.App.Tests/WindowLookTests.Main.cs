// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjMain = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class WindowLookTests
{
    private static PjMain Shown()
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        return w;
    }

    // ---- the state: a shape as well as a colour (the family's hero) ----

    private static FrameworkElement Part(PjMain w, string name) => (FrameworkElement)(w.AHero.Template.FindName(name, w.AHero) ?? throw new InvalidOperationException(name + " is not in the hero's template"));

    [Fact]
    public void EachLevelEvenWarningHasItsOwnShapeOnlyGoodHasTheGate() => Sta.Run(() =>
    {
        PjMain w = Shown();
        Looks.ShowOutOfSight(w);
        string[] shapes = ["AShapeGood", "AShapePaused", "AShapeWarning", "AShapeProblem"];
        (ProxyState State, string Shape)[] cases =
        [
            (ProxyState.Running, "AShapeGood"),             // a disc
            (ProxyState.PausedByUser, "AShapePaused"),      // a ring
            (ProxyState.Error, "AShapeProblem"),            // a diamond
        ];
        foreach ((ProxyState state, string shape) in cases)
        {
            w.Apply(Running with { State = state }, DateTimeOffset.Now);
            w.UpdateLayout();
            Assert.Equal([shape], [.. shapes.Where(s => Part(w, s).IsVisible)]);   // exactly one shape, so the state is not the colour alone
            Assert.Equal(state == ProxyState.Running, Part(w, "AEmblemRing").IsVisible);
        }
        w.Apply(Running with { BrokerOk = false }, DateTimeOffset.Now);   // people are connected but a Tor Project server did not answer: working, with a warning
        w.UpdateLayout();
        Assert.Equal(["AShapeWarning"], [.. shapes.Where(s => Part(w, s).IsVisible)]);
        w.Close();
    });

    [Fact]
    public void RingPlaysWhenSharingConnectsNotOnOpen() => Sta.Run(() =>
    {
        // the signature moment (DESIGN_SYSTEM.md section 9.3, sgc-labs/sgc-shared#51): played once when a paused or failed sharing connects, never for a state already reached
        using IDisposable motion = MotionPreference.Force(still: false);   // Windows allows motion, whatever this PC says
        PjMain w = Shown();
        Looks.ShowOutOfSight(w);
        try
        {
            System.Windows.Shapes.Shape ring = (System.Windows.Shapes.Shape)Part(w, "AEmblemRing");
            w.Apply(Running, DateTimeOffset.Now);   // the first state the window shows: already working
            w.UpdateLayout();
            Assert.False(Dashed(ring), "the state it opens on is not played");
            w.Apply(Running with { State = ProxyState.PausedByUser }, DateTimeOffset.Now);
            w.Apply(Running, DateTimeOffset.Now);   // continued: sharing connects again while the window is open
            w.UpdateLayout();
            Assert.True(Dashed(ring));   // drawn round as it locks in
            Assert.True(Sta.Until(() => !Dashed(ring)), "and it ends as the still ring");
            w.Apply(Running with { BrokerOk = false }, DateTimeOffset.Now);
            w.Apply(Running, DateTimeOffset.Now);   // a warning clearing is not a connection: it was working all along
            Assert.False(Dashed(ring));
        }
        finally { w.Close(); }
    });

    /// <summary>Whether the ring is drawn as a dash going round (it locks in), not whole (a ring with no dash has an empty list or none).</summary>
    private static bool Dashed(System.Windows.Shapes.Shape ring) => ring.StrokeDashArray is { Count: > 0 };

    [Fact]
    public void HighContrastSwitchRedrawsTheMark() => Sta.Run(() =>
    {
        PjMain w = new();
        UseHighContrastColours(w);
        Looks.ShowOutOfSight(w);
        object? before = w.AHeader.Mark;
        Assert.IsType<MarkView>(before);
        using (Contrast.Force(true)) { w.RefreshLook(); }
        Assert.NotSame(before, w.AHeader.Mark);   // a fresh picture of the logo, not the one that was on screen
        using (Contrast.Force(false)) { w.RefreshLook(); }
        Assert.IsType<MarkView>(w.AHeader.Mark);
        w.Close();
    });

    [Fact]
    public void HighContrastStateShapeIsTextColour() => Sta.Run(() =>
    {
        using (Contrast.Force(true))
        {
            PjMain w = new();   // built in high contrast, so it wears the high contrast tokens
            UseHighContrastColours(w);
            Looks.ShowOutOfSight(w);
            foreach ((ProxyState state, string shape) in new[] { (ProxyState.Running, "AShapeGood"), (ProxyState.Error, "AShapeProblem") })
            {
                w.Apply(Running with { State = state }, DateTimeOffset.Now);
                Looks.LayOutAt(w, 1);   // the box read below is then the picture's
                Looks.Pixels px = new(Looks.Picture(w, 1, HighBack));
                Rect box = Box(Part(w, shape), w, 1);
                Assert.Equal(HighText, px.At((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2))));   // the theme's colour; the shape and the words say the level
            }
            w.Close();
        }
    });

    [Fact]
    public void ContrastIsWatchedOnlyWhileOpen() => Sta.Run(() =>
    {
        System.Reflection.FieldInfo? f = typeof(SystemParameters).GetField(nameof(SystemParameters.StaticPropertyChanged), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(f);
        PjMain w = new();
        int Listeners() => (f.GetValue(null) as Delegate)?.GetInvocationList().Count(d => ReferenceEquals(d.Target, w)) ?? 0;   // this window's, not another test's
        Assert.Equal(0, Listeners());   // not before it is shown
        Looks.ShowOutOfSight(w);
        Assert.Equal(1, Listeners());
        w.Close();
        Assert.Equal(0, Listeners());
    });
}
