// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

/// <summary>Puddle Jumper's About window (issue #33): the notice GPL-3.0 asks for, the licence, source and notices, and a plain line when one cannot be opened.</summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed class PjAboutWindowTests
{
    private static void Click(System.Windows.Controls.Primitives.ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    [Fact]
    public void ItShowsTheVersionTheNoticeAndWhatSharingMeans() => Sta.Run(() =>
    {
        PjAbout w = new(_ => null, Path.GetTempPath());
        Assert.Equal(PjAbout.Sentence, w.AWhat.Text);                  // the one sentence on show; the setup notice keeps the longer account of what it is
        Assert.Equal("Puddle Jumper is not affiliated with the Tor Project. Tor is a trademark of The Tor Project, Inc.", w.ANotAffiliated.Text);
        Assert.StartsWith("Version ", w.AVersion.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("+", w.AVersion.Text, StringComparison.Ordinal);
        Assert.Contains("ABSOLUTELY NO WARRANTY", w.ALegal.Text, StringComparison.Ordinal);
        Assert.Contains("GNU General Public License, version 3 or later", w.ALegal.Text, StringComparison.Ordinal);
        Assert.Contains("network address", w.AShare.Text, StringComparison.Ordinal);
        // #32, item 12: the Tor Project's servers and the two address-finding servers learn the address too, and the data goes to one server
        Assert.Equal(PuddleJumper.App.SharingNotice.Both, w.AShare.Text);
        Assert.Contains("the Tor Project's servers Puddle Jumper talks to", w.AShare.Text, StringComparison.Ordinal);
        Assert.Contains("one run by Google and one by BlackBerry", w.AShare.Text, StringComparison.Ordinal);
        Assert.Contains("to the Tor Project's Snowflake server, and nowhere else", w.AShare.Text, StringComparison.Ordinal);
        Assert.NotNull(w.Mark);
        Assert.Same(w.Mark.Root, w.AMark.Child);
        w.Close();
    });

    [Fact]
    public void WithTheFilesBesideTheProgramItOpensThemInNotepadElseOnline() => Sta.Run(() =>
    {
        string dir = Path.Combine(Path.GetTempPath(), "pjabout-" + Guid.NewGuid().ToString("N")[..8]);
        _ = Directory.CreateDirectory(dir);
        try
        {
            List<ProcessStartInfo> started = [];
            PjAbout w = new(i => { started.Add(i); return null; }, dir);
            Click(w.ALicence);
            Click(w.ANotices);
            Assert.True(started[0].UseShellExecute);
            Assert.Equal(PjAbout.LicenceOnline, started[0].FileName);
            Assert.Equal(PjAbout.NoticesOnline, started[1].FileName);
            File.WriteAllText(Path.Combine(dir, "LICENSE"), "x");
            File.WriteAllText(Path.Combine(dir, "THIRD-PARTY-NOTICES.md"), "x");
            Click(w.ALicence);
            Click(w.ANotices);
            Assert.EndsWith("notepad.exe", started[2].FileName, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(Path.Combine(dir, "LICENSE"), Assert.Single(started[2].ArgumentList));
            Assert.Equal(Path.Combine(dir, "THIRD-PARTY-NOTICES.md"), Assert.Single(started[3].ArgumentList));
            Click(w.ASource);
            Assert.Equal(PjAbout.SourceOnline, started[4].FileName);
            w.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void IfSomethingCannotBeOpenedItSaysWhereToFindIt() => Sta.Run(() =>
    {
        PjAbout w = new(_ => throw new Win32Exception(1155), Path.GetTempPath());
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);
        Click(w.ASource);
        Assert.Equal(Visibility.Visible, w.AProblem.Visibility);
        Assert.Contains(PjAbout.SourceOnline, w.AProblem.Text, StringComparison.Ordinal);
        w.Close();
    });

    // ---- the mark in motion (issue #33): as Chappa'ai's About window does it ----

    /// <summary>Off screen and shown without taking the focus, so the tests never disturb the desktop.</summary>
    private static PjAbout OffScreen(PjAbout w)
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = -20000;
        w.Top = -20000;
        w.ShowActivated = false;
        w.ShowInTaskbar = false;
        return w;
    }

    internal static PjAbout Moving(Func<bool> prefersStill) => OffScreen(new PjAbout(_ => null, Path.GetTempPath(), prefersStill));

    /// <summary>Who listens to SystemParameters.StaticPropertyChanged now, read from the event's own field.</summary>
    private static Delegate[] MotionListeners()
    {
        FieldInfo? f = typeof(SystemParameters).GetField(nameof(SystemParameters.StaticPropertyChanged), BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(f);
        return (f.GetValue(null) as Delegate)?.GetInvocationList() ?? [];
    }

    /// <summary>Who listens to RenderCapability.TierChanged on this thread now (WPF keeps it per thread, on the dispatcher's MediaContext).</summary>
    private static Delegate[] TierListeners()
    {
        Type? media = typeof(System.Windows.Media.Visual).Assembly.GetType("System.Windows.Media.MediaContext");
        Assert.NotNull(media);
        MethodInfo? from = media.GetMethod("From", BindingFlags.NonPublic | BindingFlags.Static, [typeof(System.Windows.Threading.Dispatcher)]);
        Assert.NotNull(from);
        object? context = from.Invoke(null, [System.Windows.Threading.Dispatcher.CurrentDispatcher]);
        Assert.NotNull(context);
        FieldInfo? f = media.GetField("TierChanged", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(f);
        return (f.GetValue(context) as Delegate)?.GetInvocationList() ?? [];
    }

    /// <summary>Tells the window, through its real subscription, that Windows changed <paramref name="name"/>.</summary>
    private static void SettingChanged(PjAbout w, string name)
    {
        Delegate[] mine = [.. MotionListeners().Where(d => ReferenceEquals(d.Target, w))];
        Assert.Single(mine);
        _ = mine[0].DynamicInvoke(null, new PropertyChangedEventArgs(name));
    }

    [Fact]
    public void TheMarkMovesWhileShownStopsWhenHiddenOrMinimisedAndLetsGoOnClose() => Sta.Run(() =>
    {
        PjAbout w = Moving(() => false);
        Assert.False(w.IsWatchingMotionSettings);
        Assert.False(w.Mark!.IsMoving);                              // built, not shown: nothing runs
        w.Show();
        Assert.True(w.IsWatchingMotionSettings);
        PuddleJumper.App.PuddleJumperMark m = w.Mark!;
        Assert.False(m.IsStill);
        Assert.True(m.IsMoving);
        Assert.True(PuddleJumperMarkTests.Animated(m));
        Assert.True(Sta.Until(() => PuddleJumperMarkTests.Now(m) > TimeSpan.FromMilliseconds(300)));

        // hidden or minimised the storyboard is not paused but released: WPF keeps working every frame for a paused one
        w.Hide();
        Assert.False(m.IsMoving);
        Assert.True(Sta.Until(() => !PuddleJumperMarkTests.Animated(m)));
        TimeSpan at = m.StoppedAt;
        Assert.True(at > TimeSpan.FromMilliseconds(300));
        w.Show();
        Assert.True(m.IsMoving);
        Assert.True(PuddleJumperMarkTests.Animated(m));
        Assert.InRange(PuddleJumperMarkTests.Now(m), at, at + TimeSpan.FromSeconds(1));   // carries on, not from the start

        w.WindowState = WindowState.Minimized;
        Assert.False(m.IsMoving);
        Assert.True(Sta.Until(() => !PuddleJumperMarkTests.Animated(m)));
        w.WindowState = WindowState.Normal;
        Assert.True(m.IsMoving);
        w.Close();
        Assert.False(m.IsMoving);                                    // the storyboard is stopped and released
        Assert.Null(w.Mark);
        Assert.Null(w.AMark.Child);
    });

    [Fact]
    public void WithAnimationEffectsOffOrOverRemoteDesktopTheMarkStandsStill() => Sta.Run(() =>
    {
        PjAbout w = Moving(() => true);
        w.Show();
        Assert.True(w.Mark!.IsStill);
        Assert.False(w.Mark.IsMoving);
        Assert.Equal(PuddleJumper.App.PuddleJumperMark.StillStars, w.Mark.Sky.Children.Count);   // mark.svg's own picture
        w.Close();
    });

    [Fact]
    public void ItSwitchesBetweenMovingAndStillWhileOpen() => Sta.Run(() =>
    {
        bool still = false;
        PjAbout w = Moving(() => still);
        w.Show();
        PuddleJumper.App.PuddleJumperMark moving = w.Mark!;
        Assert.False(moving.IsStill);
        Assert.True(moving.IsMoving);

        still = true;                                                // animation effects switched off
        SettingChanged(w, nameof(SystemParameters.ClientAreaAnimation));
        Assert.NotSame(moving, w.Mark);
        Assert.True(w.Mark!.IsStill);
        Assert.Same(w.Mark.Root, w.AMark.Child);
        Assert.False(moving.IsMoving);                               // the old storyboard is stopped and released

        still = false;                                               // the Remote Desktop session ended
        SettingChanged(w, nameof(SystemParameters.IsRemoteSession));
        Assert.False(w.Mark!.IsStill);
        Assert.True(w.Mark.IsMoving);                                // on screen, so it moves at once
        Assert.Same(w.Mark.Root, w.AMark.Child);
        w.Close();
    });

    [Fact]
    public void ItKeepsTheMarkWhenNothingItCaresAboutChanged() => Sta.Run(() =>
    {
        bool still = false;
        PjAbout w = Moving(() => still);
        w.Show();
        PuddleJumper.App.PuddleJumperMark m = w.Mark!;
        SettingChanged(w, nameof(SystemParameters.ClientAreaAnimation));   // told, but still moving: not restarted
        Assert.Same(m, w.Mark);
        Assert.True(m.IsMoving);
        still = true;
        SettingChanged(w, nameof(SystemParameters.HighContrast));          // not one the mark follows
        Assert.Same(m, w.Mark);
        w.RefreshMotion();                                                 // as on losing hardware drawing
        Assert.NotSame(m, w.Mark);
        Assert.True(w.Mark!.IsStill);
        w.Close();
    });

    [Fact]
    public void ItStopsListeningForSettingsOnCloseAndNeverBeforeItIsShown() => Sta.Run(() =>
    {
        bool still = false;
        PjAbout w = Moving(() => still);
        Assert.DoesNotContain(MotionListeners(), d => ReferenceEquals(d.Target, w));
        Assert.DoesNotContain(TierListeners(), d => ReferenceEquals(d.Target, w));
        still = true;
        w.RefreshMotion();
        Assert.False(w.Mark!.IsStill);                               // not listening yet: nothing redrawn
        w.Show();
        Assert.Contains(MotionListeners(), d => ReferenceEquals(d.Target, w));
        Assert.Contains(TierListeners(), d => ReferenceEquals(d.Target, w));
        w.Close();
        Assert.False(w.IsWatchingMotionSettings);
        // really gone from WPF's lists, not only marked as off: either would keep the closed window alive
        Assert.DoesNotContain(MotionListeners(), d => ReferenceEquals(d.Target, w));
        Assert.DoesNotContain(TierListeners(), d => ReferenceEquals(d.Target, w));
        w.RefreshMotion();
        Assert.Null(w.Mark);                                         // nothing is drawn again once closed
        Assert.Null(w.AMark.Child);
    });

    [Fact]
    public void ScreenReadersHearTheLogosDescription() => Sta.Run(() =>
    {
        // a plain Viewbox has no automation peer, so its name was never read out
        PjAbout w = Moving(() => false);
        w.Show();
        AutomationPeer? peer = UIElementAutomationPeer.CreatePeerForElement(w.AMark);
        Assert.NotNull(peer);
        Assert.Equal(AutomationControlType.Image, peer.GetAutomationControlType());
        Assert.StartsWith("Puddle Jumper's logo", peer.GetName(), StringComparison.Ordinal);
        Assert.True(peer.IsContentElement());
        Assert.Null(peer.GetChildren());                             // one picture, not dozens of shapes
        w.Close();
    });

    [Fact]
    public void ItsIdleCostIsTheChappaaiMarksOrLess() => Sta.Run(() =>
    {
        // nothing runs for a window that is not shown, and nothing is left running after it closes
        PjAbout w = Moving(() => false);
        PuddleJumper.App.PuddleJumperMark m = w.Mark!;
        Assert.False(PuddleJumperMarkTests.Animated(m));
        w.Show();
        w.Hide();
        Assert.True(Sta.Until(() => !PuddleJumperMarkTests.Animated(m)));
        w.Show();
        w.Close();
        Assert.True(Sta.Until(() => !PuddleJumperMarkTests.Animated(m)));
    });

    [Fact]
    public void TheMarkIsNotChangedByHighContrastOrTheTheme() => Sta.Run(() =>
    {
        // the logo keeps its own colours on any theme, as Chappa'ai's: it is a picture, not a control
        PjAbout w = Moving(() => true);
        System.Windows.Media.Color tile = ((System.Windows.Media.SolidColorBrush)((System.Windows.Shapes.Rectangle)w.Mark!.Root.Children[0]).Fill).Color;
        Assert.Equal(System.Windows.Media.Color.FromRgb(0x1E, 0x22, 0x27), tile);
        w.Close();
    });

    private static readonly bool[] MovingOrStill = [true, false];

    [Fact]
    public void TheAboutWindowsRingIsOneBlueWhetherTheMarkMovesOrStandsStill() => Sta.Run(() =>
    {
        // issue #80: no blue-to-orange gradient on the ring; orange is only the craft's engine glow
        foreach (bool moving in MovingOrStill)
        {
            PjAbout w = Moving(() => !moving);
            var ring = (System.Windows.Shapes.Path)w.Mark!.Root.Children[5];
            var stroke = Assert.IsType<System.Windows.Media.SolidColorBrush>(ring.Stroke);
            Assert.Equal(System.Windows.Media.Color.FromRgb(0x33, 0x8C, 0xED), stroke.Color);
            Assert.Equal(moving, w.Mark.Story is not null);
            w.Close();
        }
    });

    private static List<System.Windows.Media.Color> EdgePixels(PjAbout w)
    {
        // the middle row of the logo across the tile's left edge (the rim is 1 pixel wide at the banner's 96 px picture, about 6 px in):
        // a few pixels either side, as where exactly the rim lands depends on how the machine rounds the layout
        w.Background = SystemColors.WindowBrush;
        Looks.ShowOutOfSight(w);
        Looks.Pixels px = new(Looks.Picture(w, 1, SystemColors.WindowColor));
        System.Windows.Point left = w.AMark.TransformToAncestor((FrameworkElement)w.Content).Transform(new System.Windows.Point(0, 0));
        int x0 = (int)Math.Round(left.X), y = (int)Math.Round(left.Y) + 48;
        return [.. Enumerable.Range(3, 12).Select(d => px.At(x0 + d, y))];
    }

    private static bool Near(System.Windows.Media.Color a, System.Windows.Media.Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 30;

    [Fact]
    public void InHighContrastTheLogosDarkTileHasAnEdgeInTheTextColour() => Sta.Run(() =>
    {
        // the tile is #1E2227 and Windows' high contrast window colour can be #202020: without an outline the tile's edge is invisible (sgc-labs/Chappaai#197)
        System.Windows.Media.Color text = SystemColors.WindowTextColor;
        using (Sgc.Shell.Contrast.Force(true))
        {
            PjAbout w = Moving(() => true);
            List<System.Windows.Media.Color> edge = EdgePixels(w);
            Assert.True(edge.Any(c => Near(c, text)), "no pixel across the tile's edge is the text colour " + text + ": " + string.Join(" ", edge));
            w.Close();
        }
        using (Sgc.Shell.Contrast.Force(false))
        {
            PjAbout w = Moving(() => true);
            Assert.DoesNotContain(EdgePixels(w), c => Near(c, text));   // outside high contrast the rim is the logo's own dark grey
            w.Close();
        }
    });

    [Fact]
    public void TheLogosEdgeInHighContrastFollowsWindowsFromOneContrastThemeToAnotherWhileTheWindowIsOpen() => Sta.Run(() =>
    {
        // Windows' text colour changes (high contrast black to white), the answer to "is high contrast on" stays yes, and the logo is not drawn again:
        // its edge has to be a reference to the colour, not the one brush that was Windows' text colour when it was drawn
        static System.Windows.Media.SolidColorBrush Frozen(System.Windows.Media.Color c)
        {
            System.Windows.Media.SolidColorBrush b = new(c);
            b.Freeze();
            return b;
        }
        // a one pixel edge is blended with what is beside it, so a pixel counts as the colour when its strongest channel is much the strongest (the logo's own colours are its one blue and the orange of the craft's engine glow, never this red or this pure blue)
        static bool IsRed(System.Windows.Media.Color c) => c.R >= 150 && c.G <= 70 && c.B <= 70;
        static bool IsBlue(System.Windows.Media.Color c) => c.B >= 150 && c.R <= 70 && c.G <= 70;
        using (Sgc.Shell.Contrast.Force(true))
        {
            PjAbout w = Moving(() => true);
            w.Resources[SystemColors.WindowTextBrushKey] = Frozen(System.Windows.Media.Colors.Red);
            w.UpdateLayout();
            List<System.Windows.Media.Color> start = EdgePixels(w);
            Assert.True(start.Any(IsRed), "the edge is not the first theme's text colour: " + string.Join(" ", start));
            w.Resources[SystemColors.WindowTextBrushKey] = Frozen(System.Windows.Media.Colors.Blue);
            w.UpdateLayout();
            List<System.Windows.Media.Color> edge = EdgePixels(w);
            Assert.True(edge.Any(IsBlue), "the edge did not change to the second theme's text colour: " + string.Join(" ", edge));
            Assert.DoesNotContain(edge, IsRed);
            w.Close();
        }
    });

    [Fact]
    public void TheLogoIsDrawnAgainWhenHighContrastIsSwitchedWhileTheWindowIsOpen() => Sta.Run(() =>
    {
        using (Sgc.Shell.Contrast.Force(false))
        {
            PjAbout w = Moving(() => true);
            w.Show();
            PuddleJumper.App.PuddleJumperMark before = w.Mark!;
            SettingChanged(w, nameof(SystemParameters.HighContrast));
            Assert.Same(before, w.Mark);   // nothing changed: not drawn again
            using (Sgc.Shell.Contrast.Force(true))
            {
                SettingChanged(w, nameof(SystemParameters.HighContrast));
                Assert.NotSame(before, w.Mark);
                Assert.Same(w.Mark!.Root, w.AMark.Child);
            }
            w.Close();
        }
    });

    // ---- the family's look (issue #24) ----

    private static Style Resolved(FrameworkElement owner, string key) => (Style)owner.FindResource(key);

    [Fact]
    public void TheBannerHoldsTheMovingMarkTheNameAndTheVersion() => Sta.Run(() =>
    {
        PjAbout w = Moving(() => false);
        Assert.Same(Resolved(w, "Brand.Style.Banner"), w.ABanner.Style);
        Assert.Same(w.AMark, w.ABanner.Mark);                        // the mark in the band is the one the window moves
        Assert.Equal("Puddle Jumper", w.ABanner.Title);
        Assert.Same(w.AVersion, w.ABanner.Actions);                  // the version sits under the name, in the band's muted colour
        w.Show();
        Assert.True(w.Mark!.IsMoving);                               // in motion, as before, while shown
        Assert.Same(w.Mark.Root, w.AMark.Child);
        w.Close();
    });

    [Fact]
    public void TheButtonsAreQuietForTheThreeThingsToOpenSecondaryForTheReportAndMainForClose() => Sta.Run(() =>
    {
        PjAbout w = About();
        foreach (System.Windows.Controls.Button quiet in new[] { w.ALicence, w.ASource, w.ANotices }) { Assert.Same(Resolved(w, "Brand.Style.Button.Quiet"), quiet.Style); }
        Assert.Same(Resolved(w, "Brand.Style.Button.Secondary"), w.AReport.Style);
        Assert.Same(Resolved(w, "Brand.Style.Button.Primary"), w.AClose.Style);
        Assert.Same(Resolved(w, "Brand.Style.Window"), w.Style);
        w.Close();
    });

    private static PjAbout About() => new(_ => null, Path.GetTempPath(), () => true);

    [Fact]
    public void TheSmallPrintIsBehindAClosedDisclosureThatKeepsEveryFactItHeld() => Sta.Run(() =>
    {
        PjAbout w = About();
        Looks.ShowOutOfSight(w);
        Assert.False(w.ASmallPrint.IsExpanded);
        Assert.False(w.ALegal.IsVisible);
        Assert.False(w.AShare.IsVisible);
        Assert.False(w.ANotAffiliated.IsVisible);
        Assert.Equal("Legal, and what is shared", w.ASmallPrint.Header);
        w.ASmallPrint.IsExpanded = true;
        w.UpdateLayout();
        Assert.True(w.ALegal.IsVisible && w.AShare.IsVisible && w.ASnowflake.IsVisible && w.ANotAffiliated.IsVisible);
        // the notice GPL-3.0 asks for, who sees the address, where the data goes and who made it: all of it, in the words it had
        Assert.Equal(PjAbout.LegalText, w.ALegal.Text);
        Assert.Equal(PuddleJumper.App.SharingNotice.Both, w.AShare.Text);
        // what Snowflake is, in our own words, and whose it is: the one paragraph in About that names it, before the line that says it is not affiliated
        Assert.Equal(PjAbout.SnowflakeText, w.ASnowflake.Text);
        Assert.Contains("Snowflake is technology from the Tor Project", w.ASnowflake.Text, StringComparison.Ordinal);
        Assert.Contains("through volunteers' computers", w.ASnowflake.Text, StringComparison.Ordinal);
        Assert.Contains("not made by or endorsed by the Tor Project", w.ASnowflake.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("official", w.ASnowflake.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("proxy", w.ASnowflake.Text, StringComparison.OrdinalIgnoreCase);
        Assert.True(PuddleJumper.App.AboutWindow.SnowflakeText.Split(' ').Length <= 34, "a short paragraph");
        System.Windows.Controls.StackPanel print = (System.Windows.Controls.StackPanel)w.ASmallPrint.Content;
        Assert.True(print.Children.IndexOf(w.AShare) < print.Children.IndexOf(w.ASnowflake) && print.Children.IndexOf(w.ASnowflake) < print.Children.IndexOf(w.ANotAffiliated));
        Assert.Contains("ABSOLUTELY NO WARRANTY", w.ALegal.Text, StringComparison.Ordinal);
        Assert.Contains("redistribute it", w.ALegal.Text, StringComparison.Ordinal);
        Assert.Contains("network address", w.AShare.Text, StringComparison.Ordinal);
        Assert.Contains("nowhere else", w.AShare.Text, StringComparison.Ordinal);
        Assert.Contains("not affiliated with the Tor Project", w.ANotAffiliated.Text, StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void TheDisclosureCanBeOpenedFromTheKeyboardAndIsNamedForAScreenReader() => Sta.Run(() =>
    {
        PjAbout w = About();
        Looks.ShowOutOfSight(w);
        Sgc.Shell.Design.DisclosureHeader header = Assert.IsType<Sgc.Shell.Design.DisclosureHeader>(w.ASmallPrint.Template.FindName("AHeader", w.ASmallPrint));
        Assert.True(header.Focusable && header.IsTabStop);             // a stop for Tab
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(header);
        Assert.Equal("Legal, and what is shared", peer.GetName());
        Assert.Equal("Legal, and what is shared", System.Windows.Automation.AutomationProperties.GetName(w.ASmallPrint));
        // a screen reader is told expanded or collapsed (not on or off), and it follows the window
        System.Windows.Automation.Provider.IExpandCollapseProvider state = (System.Windows.Automation.Provider.IExpandCollapseProvider)peer.GetPattern(PatternInterface.ExpandCollapse)!;
        Assert.Null(peer.GetPattern(PatternInterface.Toggle));
        Assert.Equal(System.Windows.Automation.ExpandCollapseState.Collapsed, state.ExpandCollapseState);
        _ = header.Focus();
        Assert.True(Looks.Press(w, System.Windows.Input.Key.Space));   // the real key: it opens the small print, and does not press Close
        Assert.True(w.ASmallPrint.IsExpanded);
        Assert.True(w.IsVisible);
        Assert.Equal(System.Windows.Automation.ExpandCollapseState.Expanded, state.ExpandCollapseState);
        Assert.True(Looks.Press(w, System.Windows.Input.Key.Enter));   // Enter closes it again; it does not press Close either, though Close is the window's default button
        Assert.False(w.ASmallPrint.IsExpanded);
        Assert.True(w.IsVisible);
        Assert.Equal(System.Windows.Automation.ExpandCollapseState.Collapsed, state.ExpandCollapseState);
        w.Close();
    });

    [Fact]
    public void OpeningTheSmallPrintNeverPushesCloseOffTheScreen() => Sta.Run(() =>
    {
        // a screen 700 tall that is not there, with About sitting low on it: the small print adds height, and the window moves up to make room for it
        Rect screen = new(-10000, -10000, 1000, 700);
        using IDisposable area = Sgc.Shell.ScrollAccess.UseWorkArea(_ => screen);
        PjAbout w = About();
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.ShowActivated = false;
        w.Left = screen.Left;
        w.Top = screen.Top + 50;
        w.Show();
        w.UpdateLayout();
        Assert.Equal(screen.Height, w.MaxHeight);   // what FitToScreen itself makes of this screen: never taller than it, scrolling inside it instead
        double closedHeight = w.ActualHeight;
        w.Top = screen.Bottom - closedHeight - 10;   // sitting low on the screen, with a little room under it
        Assert.True(w.Top + closedHeight <= screen.Bottom + 0.5, "closed, it fits: " + closedHeight);
        w.ASmallPrint.IsExpanded = true;
        w.UpdateLayout();
        Assert.True(w.ActualHeight > closedHeight, "the small print adds height");
        Rect close = w.AClose.TransformToAncestor(w).TransformBounds(new Rect(w.AClose.RenderSize));
        double closeBottom = w.Top + (w.ActualHeight - w.RenderSize.Height) + close.Bottom;   // the window's own frame above the content, then Close inside it
        Assert.True(w.Top + w.ActualHeight <= screen.Bottom + 0.5, "the window ends at " + (w.Top + w.ActualHeight) + " on a screen that ends at " + screen.Bottom);
        Assert.True(closeBottom <= screen.Bottom + 0.5, "Close ends at " + closeBottom);
        Assert.True(w.Top >= screen.Top - 0.5);
        w.Close();
    });

    [Theory]
    [InlineData(Sgc.Shell.Design.BrandMode.Light)]
    [InlineData(Sgc.Shell.Design.BrandMode.Dark)]
    public void TheWindowWearsTheColoursOfTheSetWindowsAsksFor(Sgc.Shell.Design.BrandMode mode) => Sta.Run(() =>
    {
        using IDisposable forced = Sgc.Shell.Design.BrandTheme.Force(mode);
        PjAbout w = About();
        System.Windows.Media.Color page = Assert.IsType<System.Windows.Media.SolidColorBrush>(w.Background).Color;
        Assert.Equal(Assert.IsType<System.Windows.Media.SolidColorBrush>(Sgc.Shell.Design.BrandTheme.Tokens(mode)["Brand.Window"]).Color, page);
        w.Close();
    });

    [Fact]
    public void TheTitleBarIsColouredInTheBrandsSurfaceWithItsTextHiddenAndTheWindowKeepsItsTitleForTheTaskbarAndScreenReaders() => Sta.Run(() =>
    {
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable watch = Sgc.Shell.Design.BrandTitleBar.Watch(set);   // takes any Windows as one that can colour a title bar, and tells what is set
        PjAbout w = About();
        Assert.Equal("About Puddle Jumper", w.Title);                // the banner says the name; the title bar's text is drawn in the bar's colour, the title stays
        Looks.ShowOutOfSight(w);
        Assert.Equal("About Puddle Jumper", w.Title);
        IntPtr handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        Assert.NotEqual(IntPtr.Zero, handle);
        int Value(int attribute) => set.Last(s => s.Window == handle && s.Attribute == attribute).Value;
        Assert.Equal(Sgc.Shell.Design.BrandTitleBar.Surface, Value(Sgc.Shell.Design.BrandTitleBar.AttributeCaptionColor));   // the banner's dark surface
        Assert.Equal(Sgc.Shell.Design.BrandTitleBar.Surface, Value(Sgc.Shell.Design.BrandTitleBar.AttributeTextColor));      // the title's colour is the bar's: not seen, still there
        Assert.Equal(Sgc.Shell.Design.BrandTitleBar.Edge, Value(Sgc.Shell.Design.BrandTitleBar.AttributeBorderColor));
        Assert.Equal(1, Value(Sgc.Shell.Design.BrandTitleBar.AttributeUseImmersiveDarkMode));
        w.Close();
    });

    [Fact]
    public void WhenHighContrastIsSwitchedWhileAboutIsOpenItsTitleBarGoesBackToWindowsOwnColoursAndComesBack() => Sta.Run(() =>
    {
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable watch = Sgc.Shell.Design.BrandTitleBar.Watch(set);
        using IDisposable off = Sgc.Shell.Contrast.Force(false);
        PjAbout w = About();
        Looks.ShowOutOfSight(w);
        IntPtr handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        int Last(int attribute) => set.Last(s => s.Window == handle && s.Attribute == attribute).Value;
        Assert.Equal(Sgc.Shell.Design.BrandTitleBar.Surface, Last(Sgc.Shell.Design.BrandTitleBar.AttributeCaptionColor));
        using (Sgc.Shell.Contrast.Force(true))
        {
            SettingChanged(w, nameof(SystemParameters.HighContrast));
            Assert.Equal(Sgc.Shell.Design.BrandTitleBar.Default, Last(Sgc.Shell.Design.BrandTitleBar.AttributeCaptionColor));   // Windows' own
            Assert.Equal(Sgc.Shell.Design.BrandTitleBar.Default, Last(Sgc.Shell.Design.BrandTitleBar.AttributeTextColor));
            Assert.Equal(0, Last(Sgc.Shell.Design.BrandTitleBar.AttributeUseImmersiveDarkMode));
        }
        SettingChanged(w, nameof(SystemParameters.HighContrast));
        Assert.Equal(Sgc.Shell.Design.BrandTitleBar.Surface, Last(Sgc.Shell.Design.BrandTitleBar.AttributeCaptionColor));
        w.Close();
    });

    [Fact]
    public void OnWindowsThatCannotColourATitleBarTheBannerStillSaysTheNameOnce() => Sta.Run(() =>
    {
        using IDisposable older = Sgc.Shell.Design.BrandTitleBar.PretendOlderWindows();   // Windows 10: above a band the title bar draws no title and no icon on every Windows (DESIGN_SYSTEM.md section 5), so the band says the name once
        PjAbout w = About();
        Assert.Equal("About Puddle Jumper", w.Title);   // the window's name, for the taskbar and a screen reader, though the title bar does not draw it
        Looks.ShowOutOfSight(w);
        System.Windows.Controls.TextBlock name = Assert.IsType<System.Windows.Controls.TextBlock>(w.ABanner.Template.FindName("AName", w.ABanner));
        Assert.Equal(Visibility.Visible, name.Visibility);
        Assert.True(w.AMark.IsVisible);   // the mark stays
        w.Close();
    });

    [Fact]
    public void WhereWindowsColoursTheTitleBarTheBannerKeepsItsName() => Sta.Run(() =>
    {
        using IDisposable watch = Sgc.Shell.Design.BrandTitleBar.Watch([]);   // any Windows as one that can
        PjAbout w = About();
        Looks.ShowOutOfSight(w);
        System.Windows.Controls.TextBlock name = Assert.IsType<System.Windows.Controls.TextBlock>(w.ABanner.Template.FindName("AName", w.ABanner));
        Assert.Equal(Visibility.Visible, name.Visibility);
        w.Close();
    });

    [Fact]
    public void WhereWindowsCanColourATitleBarItTookEveryColourAboutAskedFor() => Sta.Run(() =>
    {
        if (Environment.OSVersion.Version.Build < 22000) { return; }   // Windows 10: there is no title bar colour to set, and Windows answers that it does not know the attribute
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable watch = Sgc.Shell.Design.BrandTitleBar.Watch(set);
        using IDisposable off = Sgc.Shell.Contrast.Force(false);
        PjAbout w = About();
        Looks.ShowOutOfSight(w);
        IntPtr handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        (IntPtr Window, int Attribute, int Value, int Result)[] mine = [.. set.Where(s => s.Window == handle)];
        Assert.Equal(5, mine.Length);                       // dark mode, caption, text and border, and no small icon or title drawn (#104)
        Assert.All(mine, s => Assert.Equal(0, s.Result));   // what Windows answered: S_OK for each, so the numbers are attributes it knows
        w.Close();
    });

    [Fact]
    public void TheVersionHasNoBuildMetadata() =>
        Assert.DoesNotContain("+", PjAbout.VersionOf(typeof(PjAbout).Assembly), StringComparison.Ordinal);
}
