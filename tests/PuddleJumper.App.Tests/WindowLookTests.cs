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
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// How Puddle Jumper's windows look to people who need something other than the default (issue #35, #36): high contrast, 125 to 200
/// percent scaling on small screens, sentences a half longer than ours (a translation), and people who ask for less motion. Windows are
/// shown out of sight and pictured with WPF's own renderer, in the real Fluent theme where the look of controls matters.
/// </summary>
public sealed partial class WindowLookTests
{
    private static readonly Looks.Theme[] Themes = [Looks.Theme.Light, Looks.Theme.Dark];
    private static readonly bool[] HighOrNot = [true, false];
    private static readonly string[] SourceProjects = ["PuddleJumper.App", "Sgc.Shell"];   // the second is the shared library's: in the library's folder when it is a submodule

    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static readonly Color HighBack = Colors.Black;
    private static readonly Color HighText = Colors.White;
    private static readonly Color HighGray = Color.FromRgb(0x3F, 0xF2, 0x3F);

    private static readonly SnowflakeReading Running = new()
    {
        State = ProxyState.Running,
        ClientsNow = 3,
        NatType = "open",
        BrokerOk = true,
        BridgeOk = true,
        Version = "0.9.0",
        DayConnections = 5,
        PeriodConnections = 41,
        DayKB = 350,
        PeriodKB = 4600,
    };

    private static PjAbout About() => new(_ => null, Path.GetTempPath(), () => true);

    private static PjSettings Settings() => new(Now, 0);

    private static PjMain Shown()
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        return w;
    }

    private static SolidColorBrush Frozen(Color c)
    {
        SolidColorBrush b = new(c);
        b.Freeze();
        return b;
    }

    /// <summary>Gives the window the colours Windows' "high contrast black" theme gives (the system colour resources an element reads), so what the app asks of them can be seen.</summary>
    private static void UseHighContrastColours(Window w)
    {
        w.Resources[SystemColors.WindowBrushKey] = Frozen(HighBack);
        w.Resources[SystemColors.WindowTextBrushKey] = Frozen(HighText);
        w.Resources[SystemColors.ControlBrushKey] = Frozen(HighBack);
        w.Resources[SystemColors.ControlTextBrushKey] = Frozen(HighText);
        w.Resources[SystemColors.GrayTextBrushKey] = Frozen(HighGray);
        // the family's high contrast tokens are built from the colours (not the brushes) of the same system keys
        w.Resources[SystemColors.WindowColorKey] = HighBack;
        w.Resources[SystemColors.WindowTextColorKey] = HighText;
        w.Resources[SystemColors.ControlColorKey] = HighBack;
        w.Resources[SystemColors.ControlTextColorKey] = HighText;
        w.Resources[SystemColors.GrayTextColorKey] = HighGray;
    }

    private static Rect Box(FrameworkElement e, Window w, double scale)
    {
        Rect r = e.TransformToAncestor(w).TransformBounds(new Rect(e.RenderSize));
        return new Rect(r.X * scale, r.Y * scale, r.Width * scale, r.Height * scale);
    }

    /// <summary>How far the strongest pixel in the box goes from the background towards the text colour: 1 is the text colour itself, 0.75 is text dimmed to three quarters.</summary>
    private static double Strength(Looks.Pixels px, Rect box, Color back, Color text)
    {
        double dr = text.R - back.R, dg = text.G - back.G, db = text.B - back.B;
        double length2 = (dr * dr) + (dg * dg) + (db * db);
        double best = 0;
        for (int y = (int)Math.Max(0, box.Top); y < Math.Min(px.Height, box.Bottom); y++)
        {
            for (int x = (int)Math.Max(0, box.Left); x < Math.Min(px.Width, box.Right); x++)
            {
                Color c = px.At(x, y);
                double t = (((c.R - back.R) * dr) + ((c.G - back.G) * dg) + ((c.B - back.B) * db)) / length2;
                best = Math.Max(best, t);
            }
        }
        return best;
    }

    // ---- no colour of its own ----

    private static IEnumerable<string> Sources(string pattern) =>
        SourceProjects.SelectMany(p => Directory.EnumerateFiles(Repo.Src(p), pattern, SearchOption.TopDirectoryOnly));

    [GeneratedRegex(@"#[0-9A-Fa-f]{3,8}\b|\b(Foreground|Background|Fill|Stroke|BorderBrush|Color)\s*=\s*""(?!\{|Transparent"")|\bOpacity\s*=\s*""", RegexOptions.None)]
    private static partial Regex XamlColour();

    [GeneratedRegex(@"Color\.From|new SolidColorBrush|new LinearGradientBrush|\bBrushes\.|\bColors\.", RegexOptions.None)]
    private static partial Regex CodeColour();

    [Fact]
    public void NoWindowsXamlSetsAColourOrDimsAnythingItself()
    {
        // A colour written into a window is a colour that high contrast cannot change. Windows' own colours come from the theme (and secondary
        // text from SecondaryText, which is at full strength in high contrast).
        List<string> found = [];
        foreach (string file in Sources("*.xaml"))
        {
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                if (XamlColour().IsMatch(lines[i])) { found.Add(Path.GetFileName(file) + ":" + (i + 1) + "  " + lines[i].Trim()); }
            }
        }
        Assert.Empty(found);
    }

    [Fact]
    public void ColoursInCodeAreOnlyTheLogoAndTheTrayArtwork()
    {
        Dictionary<string, string> allowed = new(StringComparer.OrdinalIgnoreCase)
        {
            ["PuddleJumperMark.cs"] = "the logo is a picture on its own dark tile, as any logo is (WCAG 1.4.3 and 1.4.11 exempt logotypes); it is the same in light and dark by design, and in high contrast it is the one-colour mark in Windows' text colour (PuddleJumperMarkTests)",
            ["TrayIconImage.cs"] = "the tray icon's pixel maps; it has its own high contrast palette (TrayLook), tested in PuddleJumperTrayIconTests",
            ["TrayIconPainter.cs"] = "as TrayIconImage.cs",
            ["TrayLook.cs"] = "as TrayIconImage.cs",
            ["TrayMarkSet.cs"] = "as TrayIconImage.cs",
            ["HistoryPalette.cs"] = "the History charts' colours, in one place: blue and yellow worked out from the window's text colour, 3 to 1 or better on both themes, and Windows' own colours in high contrast (HistoryViewsTests)",
            ["MonthChartView.cs"] = "draws the 12-month chart in HistoryPalette's colours only, so high contrast gets Windows' own",
            ["CalendarView.cs"] = "draws the calendar's days in HistoryPalette's colours only, so high contrast gets Windows' own",
        };
        List<string> found = [];
        foreach (string file in Sources("*.cs"))
        {
            string name = Path.GetFileName(file);
            if (allowed.ContainsKey(name)) { continue; }
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                if (CodeColour().IsMatch(lines[i])) { found.Add(name + ":" + (i + 1) + "  " + lines[i].Trim()); }
            }
        }
        Assert.Empty(found);
        foreach (string name in allowed.Keys)
        {
            Assert.Contains(Sources("*.cs"), f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase));   // an allowance for a file that is gone is removed
        }
    }

    [Fact]
    public void NothingInTheseWindowsMovesExceptTheAboutMarkWhichStandsStillWhenAskedTo()
    {
        Regex motion = new(@"Storyboard|Animation|BeginAnimation|Transition|RenderTransform", RegexOptions.None, TimeSpan.FromSeconds(5));
        foreach (string file in Sources("*.xaml").Concat(Sources("*.cs")))
        {
            string name = Path.GetFileName(file);
            if (name is "PuddleJumperMark.cs" or "MotionPreference.cs") { continue; }   // the mark, and the setting that stops it
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                // a comment about animation is not animation
                string code = lines[i].Contains("//", StringComparison.Ordinal) ? lines[i][..lines[i].IndexOf("//", StringComparison.Ordinal)] : lines[i];
                Assert.False(motion.IsMatch(code), name + ":" + (i + 1) + "  " + lines[i].Trim());
            }
        }
    }

    /// <summary>Every scroll area a Puddle Jumper window puts in its content wears the family's scroll style: a thin thumb, no track, no arrows, the inside focus mark (DESIGN_SYSTEM section 7).</summary>
    [Fact]
    public void EveryScrollAreaInEveryWindowWearsTheFamilysScrollStyle() => Sta.Run(() =>
    {
        PjMain main = new();
        main.Apply(Running, DateTimeOffset.Now);
        Window[] windows =
        [
            main,
            new PjSettings(Now, 0),
            new PjAbout(_ => null, Path.GetTempPath(), () => true),
            new PuddleJumper.App.SetupNoticeWindow(),
            new ConfirmWindow(PjMain.AppName, PuddleJumper.App.ConfirmWords.RemoveSharing),
            new ProgressWindow(PjMain.AppName),
        ];
        foreach (Window w in windows)
        {
            Looks.ShowOutOfSight(w);
            IReadOnlyList<string> bare = Tree.UnstyledScrollAreas(w);
            Assert.True(bare.Count == 0, w.GetType().Name + ": " + string.Join(", ", bare) + " without the family's scroll style");
            w.Close();
        }
    });

    // ---- the state: a shape as well as a colour (the family's hero) ----

    private static FrameworkElement Part(PjMain w, string name) => (FrameworkElement)(w.AHero.Template.FindName(name, w.AHero) ?? throw new InvalidOperationException(name + " is not in the hero's template"));

    [Fact]
    public void EachLevelOfTheMainWindowHasAShapeNoOtherHasAndOnlyTheGoodOneHasTheGate() => Sta.Run(() =>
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
    public void TheRingLocksInWhenSharingConnectsWhileTheWindowIsOpenAndNotForTheStateItOpensOn() => Sta.Run(() =>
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
    public void WhenHighContrastIsSwitchedWhileTheWindowIsOpenItsTitleBarAndMarkAreDrawnAgain() => Sta.Run(() =>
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
    public void InHighContrastTheStateShapeIsWindowsTextColourForEveryLevel() => Sta.Run(() =>
    {
        using (Contrast.Force(true))
        {
            PjMain w = new();   // built in high contrast, so it wears the high contrast tokens
            UseHighContrastColours(w);
            Looks.ShowOutOfSight(w);
            foreach ((ProxyState state, string shape) in new[] { (ProxyState.Running, "AShapeGood"), (ProxyState.Error, "AShapeProblem") })
            {
                w.Apply(Running with { State = state }, DateTimeOffset.Now);
                Looks.LayOutAt(w, 1);   // the box read below is then the picture's (sgc-labs/PuddleJumper#229)
                Looks.Pixels px = new(Looks.Picture(w, 1, HighBack));
                Rect box = Box(Part(w, shape), w, 1);
                Assert.Equal(HighText, px.At((int)(box.X + (box.Width / 2)), (int)(box.Y + (box.Height / 2))));   // the theme's colour; the shape and the words say the level
            }
            w.Close();
        }
    });

    [Fact]
    public void TheMainWindowWatchesForHighContrastOnlyWhileItIsOpen() => Sta.Run(() =>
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

    // ---- text that is dimmed outside high contrast and never in it ----

    [Fact]
    public void SecondaryTextIsThreeQuartersStrongAndFullStrengthInHighContrastAndFollowsTheSwitch() => Sta.Run(() =>
    {
        TextBlock note = new() { Text = "a note" };
        SecondaryText.SetDim(note, true);
        using (Contrast.Force(false))
        {
            Assert.Equal(0.75, note.Opacity);
            Assert.Equal(0.75, SecondaryText.Opacity);
            using (Contrast.Force(true))
            {
                Assert.Equal(1.0, note.Opacity);   // an element that is already on screen changes with the switch
                Assert.Equal(1.0, SecondaryText.Opacity);
            }
            Assert.Equal(0.75, note.Opacity);
        }
        SecondaryText.SetDim(note, false);
        Assert.Equal(1.0, note.Opacity);           // dropped: back to the normal opacity
        Assert.False(SecondaryText.GetDim(note));
        Assert.True(Contrast.IsHighContrastSetting(new System.ComponentModel.PropertyChangedEventArgs(nameof(SystemParameters.HighContrast))));
        Assert.False(Contrast.IsHighContrastSetting(new System.ComponentModel.PropertyChangedEventArgs(nameof(SystemParameters.ClientAreaAnimation))));
    });

    [Fact]
    public void InHighContrastEveryTextIsWindowsTextColourAndNoneIsDimmed() => Sta.Run(() =>
    {
        // forced colours: white on black. The strongest pixel of each text must be the text colour itself, secondary text included.
        foreach (bool high in HighOrNot)
        {
            using IDisposable force = Contrast.Force(high);
            PjAbout about = About();
            PjSettings settings = Settings();
            PjMain main = Shown();
            main.ALearn.IsExpanded = true;   // what is behind Learn more is text too
            main.APast.IsExpanded = true;
            settings.ASpeedInfo.IsChecked = true;   // and so is what is behind an "i"
            about.ASmallPrint.IsExpanded = true;   // and what is behind the small print
            foreach (Window w in new Window[] { about, settings, main })
            {
                UseHighContrastColours(w);
                Looks.ShowOutOfSight(w);
            }
            (Window Window, FrameworkElement Primary, FrameworkElement Secondary)[] cases =
            [
                (about, about.AWhat, about.ALegal),
                (settings, settings.ALimitPeople, settings.ASpeedNote),
                (main, Part(main, "AHeadline"), main.ADetails),
            ];
            foreach ((Window w, FrameworkElement primary, FrameworkElement secondary) in cases)
            {
                if (!high) { continue; }   // outside high contrast every window wears the family's own colours (BrandTokenTests holds their contrast), not the theme's
                Looks.LayOutAt(w, 1);
                Looks.Pixels px = new(Looks.Picture(w, 1, HighBack));
                Assert.Equal(HighBack, px.At(2, 2));   // the window is the theme's background colour
                double p = Strength(px, Box(primary, w, 1), HighBack, HighText);
                double s = Strength(px, Box(secondary, w, 1), HighBack, HighText);
                Assert.True(p >= 0.9, w.GetType().Name + " primary text " + p.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
                if (high) { Assert.True(s >= 0.9, w.GetType().Name + " secondary text in high contrast " + s.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)); }
                else { Assert.True(s <= 0.85, w.GetType().Name + " secondary text outside it " + s.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)); }   // it is dimmed, so the measure tells the two apart
            }
            about.Close();
            settings.Close();
            main.Close();
        }
    });

    // ---- 125 to 200 percent on a small screen ----

    /// <summary>Device-pixel work areas (screen less the taskbar) of common screens and the scales they run at, as the height in WPF's units a window may have.</summary>
    public static TheoryData<string, double, double> Screens => new()
    {
        { "1366x768 at 100%", 720, 1.0 },
        { "1366x768 at 125%", 720, 1.25 },
        { "1366x768 at 150%", 720, 1.5 },
        { "1920x1080 at 125%", 1032, 1.25 },
        { "1920x1080 at 150%", 1032, 1.5 },
        { "1920x1080 at 200%", 1032, 2.0 },
        { "2560x1440 at 150%", 1392, 1.5 },
        { "2560x1440 at 200%", 1392, 2.0 },
    };

    private static void CheckFits(Window w, string where, double scale, Looks.Theme theme, IEnumerable<Button> buttons, ScrollViewer scroll)
    {
        Looks.ShowOutOfSight(w);
        Looks.LayOutAt(w, scale);   // the layout checked is the one for that scale, not the machine's own (sgc-labs/PuddleJumper#229)
        Assert.True(w.ActualHeight <= w.MaxHeight + 0.5, where + ": the window is " + w.ActualHeight + " tall on a screen " + w.MaxHeight + " tall");
        Size client = w.RenderSize;
        Looks.Pixels px = new(Looks.Picture(w, scale, Looks.Backdrop(theme)));
        foreach (Button b in buttons)
        {
            Rect box = b.TransformToAncestor(w).TransformBounds(new Rect(b.RenderSize));
            Assert.True(b.IsVisible, where + ": " + b.Name + " is not there");
            Assert.True(box.Bottom <= client.Height + 0.5 && box.Top >= 0, where + ": " + b.Name + " is off the window (" + box + " in " + client + ")");   // never cut off by the screen
            Assert.True(px.NotBackground(Looks.Backdrop(theme), (int)(box.X * scale), (int)(box.Y * scale), (int)(box.Right * scale), (int)(box.Bottom * scale)) > 20, where + ": " + b.Name + " is not drawn");
        }
        foreach (TextBlock t in Looks.Walk(w).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 0))
        {
            Rect box = t.TransformToAncestor(w).TransformBounds(new Rect(t.RenderSize));
            Assert.True(box.Left >= -0.5 && box.Right <= client.Width + 0.5, where + ": '" + t.Text + "' runs off the side (" + box + " in " + client + ")");
        }
        Assert.Equal(ScrollAccess.NeedsScrolling(scroll.ScrollableHeight), scroll.IsTabStop);   // when it scrolls the keyboard can reach it; when it does not (a pixel of rounding is not scrolling, sgc-labs/Chappaai#256) Tab skips it
    }

    /// <summary>Buttons in the scrolling part: after scrolling to the end each is inside what the person sees, and drawn.</summary>
    private static void CheckReachedByScrolling(PjSettings w, string where, double scale, Looks.Theme theme, IEnumerable<Button> buttons)
    {
        Looks.LayOutAt(w, scale);
        w.AScroll.ScrollToEnd();
        w.UpdateLayout();
        Looks.Pixels px = new(Looks.Picture(w, scale, Looks.Backdrop(theme)));
        foreach (Button b in buttons)
        {
            Assert.True(b.IsVisible, where + ": " + b.Name + " is not there");
            Rect inScroll = b.TransformToAncestor(w.AScroll).TransformBounds(new Rect(b.RenderSize));
            Assert.True(inScroll.Top >= -0.5 && inScroll.Bottom <= w.AScroll.ViewportHeight + 0.5, where + ": " + b.Name + " is out of view at the end of the scroll (" + inScroll + " in " + w.AScroll.ViewportHeight + ")");
            Rect box = b.TransformToAncestor(w).TransformBounds(new Rect(b.RenderSize));
            Assert.True(px.NotBackground(Looks.Backdrop(theme), (int)(box.X * scale), (int)(box.Y * scale), (int)(box.Right * scale), (int)(box.Bottom * scale)) > 20, where + ": " + b.Name + " is not drawn");
        }
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public void EveryWindowFitsTheScreenAtThatScaleWithItsButtonsInView(string screen, double heightDevicePixels, double scale) => Sta.Run(() =>
    {
        double height = heightDevicePixels / scale;   // what the window may be, in WPF's units
        foreach (Looks.Theme theme in Themes)
        {
            string where = screen + " " + theme;
            PjAbout about = About();
            Looks.UseFluent(about, theme);
            about.MaxHeight = height;
            CheckFits(about, where + " About", scale, theme, [about.AClose], about.AScroll);
            about.Close();

            PjSettings settings = Settings();
            Looks.UseFluent(settings, theme);
            settings.MaxHeight = height;
            settings.AProblem.Visibility = Visibility.Visible;
            settings.AProblem.Text = "Type a number from 1 to 200, or turn the limit off.";
            settings.UninstallPlan = new PuddleJumper.App.AppUninstallPlan(PuddleJumper.App.UninstallKind.Package, @"C:\ProgramData\Package Cache\{11111111-2222-3333-4444-555555555555}\PuddleJumperSetup-0.9.0.exe");   // the installed copy's extra button, which wraps beside the other
            CheckFits(settings, where + " Settings", scale, theme, [settings.ASave, settings.AClose], settings.AScroll);   // the removals are in the scrolling part: reached by scrolling or Tab, not always in view
            CheckReachedByScrolling(settings, where + " Settings", scale, theme, [settings.ARemove, settings.ARemoveAll]);   // and when scrolled to the end they are in view and drawn
            settings.Close();

            PjMain main = Shown();
            Looks.UseFluent(main, theme);
            main.MaxHeight = height;
            CheckFits(main, where + " Main", scale, theme, [main.AAction, main.ASettings, main.AAbout], main.AScroll);
            main.Close();
        }
    });

    [Fact]
    public void OnTheSmallestScreenTheSettingsScrollAndTheirButtonsStayInViewWhileTheTextCanBeReachedFromTheKeyboard() => Sta.Run(() =>
    {
        PjSettings w = Settings();
        Looks.UseFluent(w, Looks.Theme.Light);
        w.MaxHeight = 480;   // 1920x1080 at 200% is 516 units; this is the 1366x768 at 150%
        Looks.ShowOutOfSight(w);
        Assert.True(w.AScroll.ScrollableHeight > 0);   // it really does not fit: the scroll viewer is doing the work
        Assert.True(w.AScroll.IsTabStop && w.AScroll.Focusable);
        Assert.True(w.ASave.IsVisible && w.ASave.TransformToAncestor(w).TransformBounds(new Rect(w.ASave.RenderSize)).Bottom <= w.RenderSize.Height);
        w.Close();
    });

    [RealScreenFact]
    public void AWindowIsNeverTallerThanTheScreensUsableAreaAndNeverShorterThanItsMinimum() => Sta.Run(() =>
    {
        Window w = new() { MinHeight = 200 };
        ScrollAccess.FitToScreen(w);
        Assert.Equal(Math.Max(200, SystemParameters.WorkArea.Height), w.MaxHeight);
        Window tall = new() { MinHeight = 100000 };
        ScrollAccess.FitToScreen(tall);
        Assert.Equal(100000, tall.MaxHeight);   // never a maximum below the minimum, which WPF would refuse
    });

    // ---- sentences a half longer ----

    /// <summary>Makes every sentence on the window half as long again, the way a translation can be.</summary>
    private static void Lengthen(DependencyObject root)
    {
        static string Longer(string s)
        {
            string[] words = s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int extra = Math.Max(1, (words.Length + 1) / 2);
            return s + " " + string.Join(' ', Enumerable.Range(0, extra).Select(i => words[i % words.Length]));
        }
        foreach (DependencyObject d in Looks.Walk(root))
        {
            switch (d)
            {
                case TextBlock t when t.Text.Length > 0: t.Text = Longer(t.Text); break;
                case ContentControl { Content: string s } c when s.Length > 0: c.Content = Longer(s); break;
            }
        }
    }

    private static void CheckNothingRunsOff(Window w, string where)
    {
        Looks.ShowOutOfSight(w);
        Size client = w.RenderSize;
        foreach (FrameworkElement e in Looks.Walk(w).OfType<FrameworkElement>().Where(e => e.IsVisible && e is TextBlock or Button or CheckBox or TextBox))
        {
            Rect box = e.TransformToAncestor(w).TransformBounds(new Rect(e.RenderSize));
            Assert.True(box.Left >= -0.5 && box.Right <= client.Width + 0.5, where + ": " + e.GetType().Name + " " + e.Name + " runs off the side (" + box + " in " + client + ")");
        }
        foreach (TextBlock t in Looks.Walk(w).OfType<TextBlock>().Where(t => t.IsVisible && t.TextWrapping == TextWrapping.Wrap))
        {
            // a sentence that wraps has all its lines: the box is as tall as the lines need, not cut to something shorter
            Assert.True(t.ActualHeight >= t.FontSize, where + ": '" + t.Text + "' has no room");
        }
    }

    [Fact]
    public void SentencesAHalfLongerWrapInsteadOfRunningOffTheSideOrBeingCut() => Sta.Run(() =>
    {
        foreach (Looks.Theme theme in Themes)
        {
            PjAbout about = About();
            Looks.UseFluent(about, theme);
            PjSettings settings = Settings();
            Looks.UseFluent(settings, theme);
            settings.AProblem.Visibility = Visibility.Visible;
            settings.AProblem.Text = "Type a number from 1 to 200, or turn the limit off.";
            PjMain main = Shown();
            Looks.UseFluent(main, theme);
            main.Width = main.MinWidth;   // the narrowest the window can be
            ProgressWindow progress = new();
            Looks.UseFluent(progress, theme);
            progress.End(new ElevatedResult(false, "The proxy could not be set up because Windows would not let the helper start, so nothing was changed.", Undone: true));
            foreach (Window w in new Window[] { about, settings, main, progress })
            {
                Lengthen(w);
                CheckNothingRunsOff(w, theme + " " + w.GetType().Name);
                w.Close();
            }
        }
    });

    [Fact]
    public void LongerSentencesMakeTheWindowTallerOrScrollNeverCutOffTheButtons() => Sta.Run(() =>
    {
        PjAbout w = About();
        Looks.UseFluent(w, Looks.Theme.Light);
        PjAbout plain = About();
        Looks.UseFluent(plain, Looks.Theme.Light);
        Looks.ShowOutOfSight(plain);
        double before = plain.ActualHeight;
        plain.Close();
        Lengthen(w);
        Looks.ShowOutOfSight(w);
        Assert.True(w.ActualHeight > before || w.AScroll.ScrollableHeight > 0);   // it made room or it scrolls
        Assert.True(w.AClose.TransformToAncestor(w).TransformBounds(new Rect(w.AClose.RenderSize)).Bottom <= w.RenderSize.Height);
        w.Close();
    });
}
