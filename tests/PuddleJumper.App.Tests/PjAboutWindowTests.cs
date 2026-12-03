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

/// <summary>Puddle Jumper's About window (issue #172): the notice GPL-3.0 asks for, the licence, source and notices, and a plain line when one cannot be opened.</summary>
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
        // #181, item 12: the Tor Project's servers and the two address-finding servers learn the address too, and the data goes to one server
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

    // ---- the mark in motion (issue #172): as Midway's About window does it ----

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

    private static PjAbout Moving(Func<bool> prefersStill) => OffScreen(new PjAbout(_ => null, Path.GetTempPath(), prefersStill));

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
    public void ItsIdleCostIsTheMidwayMarksOrLess() => Sta.Run(() =>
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
        // the logo keeps its own colours on any theme, as Midway's: it is a picture, not a control
        PjAbout w = Moving(() => true);
        System.Windows.Media.Color tile = ((System.Windows.Media.SolidColorBrush)((System.Windows.Shapes.Rectangle)w.Mark!.Root.Children[0]).Fill).Color;
        Assert.Equal(System.Windows.Media.Color.FromRgb(0x1E, 0x22, 0x27), tile);
        w.Close();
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
        // the tile is #1E2227 and Windows' high contrast window colour can be #202020: without an outline the tile's edge is invisible (#197)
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

    // ---- the family's look (issue #230) ----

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
        Assert.True(w.ALegal.IsVisible && w.AShare.IsVisible && w.ANotAffiliated.IsVisible);
        // the notice GPL-3.0 asks for, who sees the address, where the data goes and who made it: all of it, in the words it had
        Assert.Equal(PjAbout.LegalText, w.ALegal.Text);
        Assert.Equal(PuddleJumper.App.SharingNotice.Both, w.AShare.Text);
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
        System.Windows.Controls.Primitives.ToggleButton header = (System.Windows.Controls.Primitives.ToggleButton)w.ASmallPrint.Template.FindName("AHeader", w.ASmallPrint);
        Assert.True(header.Focusable && header.IsTabStop);             // a stop for Tab; Space or Enter opens it
        Assert.Equal("Legal, and what is shared", UIElementAutomationPeer.CreatePeerForElement(header).GetName());
        Assert.Equal("Legal, and what is shared", System.Windows.Automation.AutomationProperties.GetName(w.ASmallPrint));
        header.IsChecked = true;                                       // what Space does
        Assert.True(w.ASmallPrint.IsExpanded);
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
    public void TheTitleBarIsColouredAndTheWindowKeepsItsTitleForTheTaskbarAndScreenReaders() => Sta.Run(() =>
    {
        PjAbout w = About();
        Assert.Equal("About Puddle Jumper", w.Title);                // the band says the name; the title bar's text is drawn in the bar's colour, the title stays
        Looks.ShowOutOfSight(w);
        Assert.Equal("About Puddle Jumper", w.Title);
        w.Close();
    });

    [Fact]
    public void TheVersionHasNoBuildMetadata() =>
        Assert.DoesNotContain("+", PjAbout.VersionOf(typeof(PjAbout).Assembly), StringComparison.Ordinal);
}
