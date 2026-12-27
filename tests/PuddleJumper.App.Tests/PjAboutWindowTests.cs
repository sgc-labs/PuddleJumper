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

/// <summary>Puddle Jumper's About window: the notice GPL-3.0 asks for, the licence, source and notices, and a plain line when one cannot be opened.</summary>
[Collection("TextScale")]   // the text size is process-wide
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed class PjAboutWindowTests
{
    private static void Click(System.Windows.Controls.Primitives.ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private static readonly string[] WhoSeesTheAddress =
        ["The people you help", "the Tor Project's servers", "servers run by Google and BlackBerry that help find this address", "GitHub, for new versions of Puddle Jumper", "Sites those people visit cannot."];

    [Fact]
    public void ItShowsTheVersionTheNoticeAndWhatSharingMeans() => Sta.Run(() =>
    {
        PjAbout w = new(_ => null, Path.GetTempPath());
        Assert.Equal(PjAbout.Sentence, w.AWhat.Text.Replace('\u00A0', ' '));                  // the one sentence on show; the setup notice keeps the longer account of what it is
        Assert.Equal("Tor is a trademark of The Tor Project, Inc.", w.ANotAffiliated.Text);
        Assert.StartsWith("Version ", w.AVersion.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("+", w.AVersion.Text, StringComparison.Ordinal);
        Assert.Contains("ABSOLUTELY NO WARRANTY", w.ALegal.Text, StringComparison.Ordinal);
        Assert.Contains("GNU General Public License, version 3 or later", w.ALegal.Text, StringComparison.Ordinal);
        // #32, item 12: the Tor Project's servers and the two address-finding servers learn the address too, and the data goes to one server.
        // The answers say it, to every account.
        foreach (System.Collections.Generic.IReadOnlyList<PuddleJumper.App.SafetyAnswers.Answer> answers in new[] { PuddleJumper.App.SafetyAnswers.All, PuddleJumper.App.SafetyAnswers.ForStandardAccount })
        {
            string address = answers.Single(a => a.Question == "Who can see my internet address?").Reply;
            foreach (string who in WhoSeesTheAddress)
            {
                Assert.Contains(who, address, StringComparison.Ordinal);
            }
            Assert.Contains("goes only to the Tor Project's server", answers.Single(a => a.Question == "Can I see what they send?").Reply, StringComparison.Ordinal);
        }
        Assert.NotNull(w.Mark);
        Assert.Same(w.Mark.Root, w.AMark.Child);
        w.Close();
    });

    [Fact]
    public void LocalFilesOpenInNotepadElseOnline() => Sta.Run(() =>
    {
        string dir = Path.Join(Path.GetTempPath(), "pjabout-" + Guid.NewGuid().ToString("N")[..8]);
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
            File.WriteAllText(Path.Join(dir, "LICENSE"), "x");
            File.WriteAllText(Path.Join(dir, "THIRD-PARTY-NOTICES.md"), "x");
            Click(w.ALicence);
            Click(w.ANotices);
            Assert.EndsWith("notepad.exe", started[2].FileName, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(Path.Join(dir, "LICENSE"), Assert.Single(started[2].ArgumentList));
            Assert.Equal(Path.Join(dir, "THIRD-PARTY-NOTICES.md"), Assert.Single(started[3].ArgumentList));
            Click(w.ASource);
            Assert.Equal(PjAbout.SourceOnline, started[4].FileName);
            w.Close();
            // Notepad is missing or blocked: the page is what opens
            PjAbout noNotepad = new(i => { started.Add(i); return i.UseShellExecute ? null : throw new Win32Exception(2); }, dir);
            Click(noNotepad.ALicence);
            Assert.Equal(PjAbout.LicenceOnline, started[^1].FileName);
            Assert.Equal(Visibility.Collapsed, noNotepad.AProblem.Visibility);
            noNotepad.Close();
        }
        finally { Directory.Delete(dir, recursive: true); }
    });

    [Fact]
    public void IfSomethingCannotBeOpenedItSaysWhereToFindIt() => Sta.Run(() =>
    {
        bool fails = true;
        PjAbout w = new(_ => fails ? throw new Win32Exception(1155) : null, Path.GetTempPath());
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);
        Click(w.ASource);
        Assert.Equal(Visibility.Visible, w.AProblem.Visibility);
        Assert.Equal(PjAbout.DidNotOpenText + "\n" + PjAbout.SourceOnline, w.AProblem.Text);   // the address on its own line, not broken after "https://"
        Assert.Equal(Visibility.Visible, ((System.Windows.Controls.Grid)w.AProblem.Parent).Visibility);   // the diamond beside it shows with it
        Assert.Equal(Visibility.Collapsed, w.AReportAbout.Visibility);   // in the place of the line under the two buttons
        fails = false;
        Click(w.ASource);
        Assert.Equal((Visibility.Collapsed, Visibility.Collapsed, Visibility.Visible), (w.AProblem.Visibility, w.AProblemRow.Visibility, w.AReportAbout.Visibility));
        w.Close();
    });

    [Fact]
    public void APageIsOpenedOffTheWindowsThread() => Sta.Run(() =>
    {
        PjAbout w = new(new ReleaseNews());
        int window = Environment.CurrentManagedThreadId;
        Assert.True(w.Away(() => Environment.CurrentManagedThreadId != window).GetAwaiter().GetResult());
        w.Close();
    });

    /// <summary>Windows can take seconds: a second press opens nothing more, and a closed window says nothing.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ALateAnswerIsSaidOnlyInAnOpenWindow(bool closed) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        TaskCompletionSource<bool> answer = new();
        int asked = 0;
        PjAbout w = new(_ => null, Path.GetTempPath()) { Away = _ => { asked++; return answer.Task; } };
        Click(w.ASource);
        Click(w.ASource);
        Assert.Equal(1, asked);
        if (closed) { w.Close(); }
        answer.SetResult(false);
        bool Said() => w.AProblem.Visibility == Visibility.Visible;
        _ = Sta.Until(Said, TimeSpan.FromMilliseconds(250));
        Assert.Equal(!closed, Said());
        w.Close();
    });

    [Fact]
    public void NothingMovesSidewaysWhenThereIsAScrollBar() => Sta.Run(() =>
    {
        double tall = 3000;
        using IDisposable screen = Sgc.Shell.ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1000, tall));
        PjAbout w = About();
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        tall = w.ActualHeight + 12;   // room for the window as it opens, and not for the answers
        Sgc.Shell.ScrollAccess.FitToScreen(w);
        Assert.Equal(Visibility.Collapsed, w.AScroll.ComputedVerticalScrollBarVisibility);
        double[] before = Lefts();
        w.ASafe.IsExpanded = true;
        Looks.Settle(w);
        w.AScroll.ScrollToTop();
        Looks.Settle(w);
        Assert.Equal(Visibility.Visible, w.AScroll.ComputedVerticalScrollBarVisibility);
        Assert.Equal(before, Lefts());
        Assert.True(Looks.Placed(w.AAnswers, w.AScroll).Right <= Looks.Viewport(w.AScroll).Right - 12, "the answers go under the scroll bar");
        w.Close();

        double[] Lefts() => [.. new FrameworkElement[] { w.AMark, w.ACheckNew, w.AWhat, w.AReport }.Select(e => Math.Round(Looks.Placed(e, w.AScroll).Left, 1))];
    });

    /// <summary>The link is far up a window that scrolls, and the line for a page that did not open is at its foot: it comes into view.</summary>
    [Fact]
    public void WhatCameOfAPressIsScrolledIntoView() => Sta.Run(() =>
    {
        using IDisposable screen = Sgc.Shell.ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1000, 420));
        PjAbout w = new(_ => throw new Win32Exception(1155), Path.GetTempPath(), () => true);
        Looks.ShowOutOfSight(w);
        w.ASafe.IsExpanded = true;
        Looks.Settle(w);   // the answers scroll into view by themselves, a moment after they open
        w.AScroll.ScrollToTop();
        w.UpdateLayout();
        Rect seen = Looks.Viewport(w.AScroll);
        Assert.False(seen.Contains(Looks.Placed(w.AReportAbout, w.AScroll)), "the place of the line is in view already: the test is worth nothing");
        Click(w.ALegalFaq);
        Looks.Settle(w);
        Rect at = Looks.Placed(w.AProblemRow, w.AScroll);
        Assert.True(at.Top >= seen.Top - 1 && at.Bottom <= seen.Bottom + 1, $"the line is at {at.Top:0} to {at.Bottom:0}, and {seen.Top:0} to {seen.Bottom:0} is in view");
        w.Close();
    });

    [Fact]
    public void TheLinksToLicenceSourceAndNoticesComeFirstInLicenceAndLegal() => Sta.Run(() =>
    {
        PjAbout w = About();
        System.Windows.Controls.StackPanel print = (System.Windows.Controls.StackPanel)w.ASmallPrint.Content;
        System.Windows.Controls.WrapPanel links = Assert.IsType<System.Windows.Controls.WrapPanel>(print.Children[0]);   // wraps at large text, never off the edge
        Assert.Equal(new UIElement[] { w.ALicence, w.ASource, w.ANotices }, links.Children.Cast<UIElement>());
        w.Close();
    });

    [Fact]
    public void ButtonsThatStandUnderEachOtherKeepEightBetweenTheirOutlines() => Sta.Run(() =>
    {
        const double Outline = 2;   // a link's outline stands this far inside its height
        PjAbout w = About();
        Looks.ShowOutOfSight(w);
        w.ASmallPrint.IsExpanded = true;
        foreach (FrameworkElement one in new[] { w.ALicence, w.AReport })
        {
            ((FrameworkElement)one.Parent).Width = 150;   // one on each line, as at large text
        }
        Looks.Settle(w);
        Assert.Equal(8, Between(w.ALicence, w.ASource) + (2 * Outline), 0.5);
        Assert.Equal(8, Between(w.ASource, w.ANotices) + (2 * Outline), 0.5);
        Assert.Equal(8, Between(w.AReport, w.AReportProblem), 0.5);
        w.Close();

        double Between(FrameworkElement upper, FrameworkElement lower) =>
            Looks.Placed(lower, w.AScroll).Top - Looks.Placed(upper, w.AScroll).Bottom;
    });

    // ---- the mark in motion: as Chappa'ai's About window does it ----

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
    public void WithEffectsOffTheMarkStandsStill() => Sta.Run(() =>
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
    public void SettingsAreWatchedOnlyWhileShown() => Sta.Run(() =>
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
    public void TheMarkKeepsItsOwnColoursOutsideHighContrast() => Sta.Run(() =>
    {
        // the logo keeps its own colours in light and dark, as Chappa'ai's: it is a picture, not a control
        using IDisposable off = Sgc.Shell.Contrast.Force(false);
        PjAbout w = Moving(() => true);
        System.Windows.Media.Color tile = ((System.Windows.Media.SolidColorBrush)((System.Windows.Shapes.Rectangle)w.Mark!.Root.Children[0]).Fill).Color;
        Assert.Equal(System.Windows.Media.Color.FromRgb(0x1E, 0x22, 0x27), tile);
        w.Close();
    });

    private static readonly bool[] MovingOrStill = [true, false];

    [Fact]
    public void TheRingIsOneBlueMovingOrStill() => Sta.Run(() =>
    {
        // no blue-to-orange gradient on the ring; orange is only the craft's engine glow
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

    [Fact]
    public void HighContrastLogoFollowsTheThemeColour() => Sta.Run(() =>
    {
        using IDisposable on = Sgc.Shell.Contrast.Force(true);
        PjAbout w = Moving(() => false);   // moving is wanted, and the one-colour mark is still all the same
        Assert.True(w.Mark!.IsStill);
        Looks.ShowOutOfSight(w);
        System.Windows.Shapes.Path[] parts = PuddleJumperMarkTests.OneColourParts(w.Mark);
        foreach (System.Windows.Media.Color theme in new[] { System.Windows.Media.Colors.Red, System.Windows.Media.Colors.Blue })
        {
            // Windows' text colour changes (one contrast theme to another) and the logo is not drawn again: it has to be a reference to the colour
            w.Resources[SystemColors.WindowTextColorKey] = theme;
            w.UpdateLayout();
            Assert.Equal(theme, ((System.Windows.Media.SolidColorBrush)parts[0].Stroke).Color);
            Assert.Equal(theme, ((System.Windows.Media.SolidColorBrush)parts[1].Fill).Color);
        }
        w.Close();
    });

    [Fact]
    public void LogoIsRedrawnWhenHighContrastSwitches() => Sta.Run(() =>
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

    [Fact]
    public void InHighContrastTheMarkIsNotDrawnAgainForNothing() => Sta.Run(() =>
    {
        using IDisposable on = Sgc.Shell.Contrast.Force(true);
        PjAbout w = Moving(() => false);   // motion is wanted, and the one-colour mark is still: that is no reason to draw it again
        w.Show();
        PuddleJumper.App.PuddleJumperMark mark = w.Mark!;
        SettingChanged(w, nameof(SystemParameters.ClientAreaAnimation));
        w.RefreshMotion();
        Assert.Same(mark, w.Mark);
        w.Close();
    });

    // ---- the family's look ----

    private static Style Resolved(FrameworkElement owner, string key) => (Style)owner.FindResource(key);

    [Fact]
    public void TheBannerHoldsTheMovingMarkTheNameAndTheVersion() => Sta.Run(() =>
    {
        PjAbout w = Moving(() => false);
        Assert.Same(Resolved(w, "Brand.Style.Banner"), w.ABanner.Style);
        Assert.Same(w.AMark, w.ABanner.Mark);                        // the mark in the band is the one the window moves
        Assert.Equal("Puddle Jumper", w.ABanner.Title);
        Assert.Same(w.AVersion.Parent, w.ABanner.Actions);           // the version sits under the name, in the band's muted colour, with the newer version's button under it
        Assert.Same(w.AVersion, ((System.Windows.Controls.StackPanel)w.ABanner.Actions!).Children[0]);
        w.Show();
        Assert.True(w.Mark!.IsMoving);                               // in motion, as before, while shown
        Assert.Same(w.Mark.Root, w.AMark.Child);
        w.Close();
    });

    [Fact]
    public void EachButtonHasItsBrandStyle() => Sta.Run(() =>
    {
        PjAbout w = About();
        foreach (System.Windows.Controls.Button link in new[] { w.ALicence, w.ASource, w.ANotices, w.AAllChanges, w.ALegalFaq }) { Assert.Same(Resolved(w, "Brand.Style.Button.Link"), link.Style); }
        // and so is any other way out of a part that opens: one kind of link looks one way
        foreach (System.Windows.Controls.ContentControl part in new System.Windows.Controls.ContentControl[] { w.ASafe, w.ANews, w.ASmallPrint })
        {
            Assert.All(Inside((DependencyObject)part.Content).OfType<System.Windows.Controls.Button>(), b => Assert.Same(Resolved(w, "Brand.Style.Button.Link"), b.Style));
        }
        foreach (System.Windows.Controls.Button help in new[] { w.AReport, w.AReportProblem }) { Assert.Same(Resolved(w, "Brand.Style.Button.Secondary"), help.Style); }
        Assert.Same(Resolved(w, "Brand.Style.Button.Primary"), w.AClose.Style);
        Assert.Same(Resolved(w, "Brand.Style.Window"), w.Style);
        w.Close();
    });

    private static IEnumerable<DependencyObject> Inside(DependencyObject part) => LogicalTreeHelper.GetChildren(part).OfType<DependencyObject>().SelectMany(c => Inside(c).Prepend(c));

    /// <summary>With a part open the window scrolls: the banner's colour still reaches the edge, behind the bar.</summary>
    [Fact]
    public void TheBannerGoesOnBehindTheScrollBar() => Sta.Run(() =>
    {
        PjAbout w = About();
        Looks.ShowOutOfSight(w);
        Assert.Same(w.FindResource("Brand.Header"), w.ABehind.Fill);
        Assert.Same(w.AScroll.Parent, w.ABehind.Parent);
        System.Windows.Controls.Grid cell = (System.Windows.Controls.Grid)w.AScroll.Parent;
        Assert.True(cell.Children.IndexOf(w.ABehind) < cell.Children.IndexOf(w.AScroll));   // under it, so it hides nothing
        w.AScroll.VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Visible;
        Looks.Settle(w);
        System.Windows.Controls.Primitives.ScrollBar bar = (System.Windows.Controls.Primitives.ScrollBar)w.AScroll.Template.FindName("PART_VerticalScrollBar", w.AScroll);
        System.Windows.Media.Geometry? clip = ((UIElement)bar.Template.FindName("ATrack", bar)).Clip;
        Assert.Equal(w.ABanner.ActualHeight, clip!.Bounds.Top, 1.0);
        w.Close();
    });

    private static PjAbout About() => new(_ => null, Path.GetTempPath(), () => true);

    [Fact]
    public void SmallPrintStartsClosedAndKeepsEveryFact() => Sta.Run(() =>
    {
        PjAbout w = About();
        Looks.ShowOutOfSight(w);
        Assert.False(w.ASmallPrint.IsExpanded);
        Assert.False(w.ALegal.IsVisible);
        Assert.False(w.ANotAffiliated.IsVisible);
        Assert.Equal("Licence and legal", w.ASmallPrint.Header);
        w.ASmallPrint.IsExpanded = true;
        w.UpdateLayout();
        Assert.True(w.ALegal.IsVisible && w.ASnowflake.IsVisible && w.ANotAffiliated.IsVisible);
        // the notice GPL-3.0 asks for, whose Snowflake is and who did not make the app
        Assert.Equal(PjAbout.LegalText, w.ALegal.Text);
        // whose Snowflake is: the one paragraph in About that names it, before the line on the name Tor
        Assert.Equal(PjAbout.SnowflakeText, w.ASnowflake.Text);
        Assert.Contains("Snowflake, from the Tor Project", w.ASnowflake.Text, StringComparison.Ordinal);
        Assert.Contains("not made or endorsed by the Tor Project", w.ASnowflake.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("official", w.ASnowflake.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("proxy", w.ASnowflake.Text, StringComparison.OrdinalIgnoreCase);
        Assert.True(PuddleJumper.App.AboutWindow.SnowflakeText.Split(' ').Length <= 34, "a short paragraph");
        System.Windows.Controls.StackPanel print = (System.Windows.Controls.StackPanel)w.ASmallPrint.Content;
        Assert.True(print.Children.IndexOf(w.ALegal) < print.Children.IndexOf(w.ASnowflake) && print.Children.IndexOf(w.ASnowflake) < print.Children.IndexOf(w.ANotAffiliated));
        Assert.Contains("ABSOLUTELY NO WARRANTY", w.ALegal.Text, StringComparison.Ordinal);
        Assert.Contains("redistribute it", w.ALegal.Text, StringComparison.Ordinal);
        Assert.Contains("Tor is a trademark of The Tor Project, Inc.", w.ANotAffiliated.Text, StringComparison.Ordinal);
        w.Close();
    });

    [Fact]
    public void DisclosureWorksByKeyboardAndScreenReader() => Sta.Run(() =>
    {
        PjAbout w = About();
        Looks.ShowOutOfSight(w);
        Sgc.Shell.Design.DisclosureHeader header = Assert.IsType<Sgc.Shell.Design.DisclosureHeader>(w.ASmallPrint.Template.FindName("AHeader", w.ASmallPrint));
        Assert.True(header.Focusable && header.IsTabStop);             // a stop for Tab
        AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(header);
        Assert.Equal("Licence and legal", peer.GetName());
        Assert.Equal("Licence and legal", System.Windows.Automation.AutomationProperties.GetName(w.ASmallPrint));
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
        // a screen 800 tall that is not there, with About sitting low on it: the small print adds height, and the window moves up to make room for it (700 until
        // #89's "Is it safe for me?" made About, closed, as tall as that screen, where opening anything could add no height)
        Rect screen = new(-10000, -10000, 1000, 800);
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
        Assert.True(closedHeight < screen.Height - 20, $"closed, About ({closedHeight}) is shorter than the screen ({screen.Height}), or opening the small print could not add height");
        w.Top = screen.Bottom - closedHeight - 10;   // sitting low on the screen, with a little room under it
        Assert.True(w.Top + closedHeight <= screen.Bottom + 0.5, "closed, it fits: " + closedHeight);
        w.ASmallPrint.IsExpanded = true;
        w.UpdateLayout();
        Assert.True(w.ActualHeight > closedHeight, $"the small print adds height: {closedHeight} closed, {w.ActualHeight} open");
        Rect close = w.AClose.TransformToAncestor(w).TransformBounds(new Rect(w.AClose.RenderSize));
        double closeBottom = w.Top + (w.ActualHeight - w.RenderSize.Height) + close.Bottom;   // the window's own frame above the content, then Close inside it
        Assert.True(SeenFrame.Of(w).Bottom <= screen.Bottom + 0.5, "the window ends at " + SeenFrame.Of(w).Bottom + " on a screen that ends at " + screen.Bottom);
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
    public void ItHasTheFamilysTitleBarWithItsNameAndSnaps() => Sta.Run(() =>
    {
        PjAbout w = About();
        Sgc.Shell.Design.WindowBar bar = Assert.IsType<Sgc.Shell.Design.WindowBar>(Sgc.Shell.Design.WindowBar.GetBar(w));
        Looks.ShowOutOfSight(w);
        Assert.Equal("About Puddle Jumper", w.Title);
        Assert.Contains(Looks.Walk(bar).OfType<System.Windows.Controls.TextBlock>(), t => t.Text == "About Puddle Jumper" && t.IsVisible);
        Assert.Equal(["Move window", "Minimise", "Close"], Looks.ControlView(w).Where(p => p.GetAutomationControlType() == AutomationControlType.Button).Select(p => p.GetName()).TakeLast(3));
        Assert.True(Sgc.Shell.WindowSnap.GetSnaps(w));
        w.Close();
    });

    [Theory]
    [InlineData(100, 420)]
    [InlineData(125, 420)]
    [InlineData(150, 630)]
    [InlineData(225, 630)]
    public void ItGrowsOnceAt150Text(int percent, double wide) => Sta.Run(() =>
    {
        using IDisposable text = Sgc.Shell.TextScale.Force(percent);
        using IDisposable screen = Sgc.Shell.ScrollAccess.UseWorkArea(_ => new Rect(-10000, -10000, 1920, 4000));
        PjAbout w = About();
        Looks.ShowOutOfSight(w);
        Assert.Equal(wide, w.ActualWidth, 1.0);
        w.Close();
    });

    [Fact]
    public void OnOlderWindowsTheBannerShowsTheName() => Sta.Run(() =>
    {
        using IDisposable older = Sgc.Shell.Design.BrandTitleBar.PretendOlderWindows();   // Windows 10: the band says the name there too
        PjAbout w = About();
        Assert.Equal("About Puddle Jumper", w.Title);   // the window's name, for its title bar and a screen reader
        Looks.ShowOutOfSight(w);
        System.Windows.Controls.TextBlock name = Assert.IsType<System.Windows.Controls.TextBlock>(w.ABanner.Template.FindName("AName", w.ABanner));
        Assert.Equal(Visibility.Visible, name.Visibility);
        Assert.True(w.AMark.IsVisible);   // the mark stays
        w.Close();
    });

    [Fact]
    public void WindowsAcceptsEveryTitleBarColour() => Sta.Run(() =>
    {
        if (Environment.OSVersion.Version.Build < 22000) { return; }   // Windows 10: there is no title bar colour to set, and Windows answers that it does not know the attribute
        List<(IntPtr Window, int Attribute, int Value, int Result)> set = [];
        using IDisposable watch = Sgc.Shell.Design.BrandTitleBar.Watch(set);
        using IDisposable off = Sgc.Shell.Contrast.Force(false);
        PjAbout w = About();
        Looks.ShowOutOfSight(w);
        IntPtr handle = new System.Windows.Interop.WindowInteropHelper(w).Handle;
        (IntPtr Window, int Attribute, int Value, int Result)[] mine = [.. set.Where(s => s.Window == handle)];
        int[] colours = [Sgc.Shell.Design.BrandTitleBar.AttributeUseImmersiveDarkMode, Sgc.Shell.Design.BrandTitleBar.AttributeBorderColor,
            Sgc.Shell.Design.BrandTitleBar.AttributeCaptionColor, Sgc.Shell.Design.BrandTitleBar.AttributeTextColor];
        Assert.Equal(colours, mine.Select(s => s.Attribute).Distinct().Order());
        Assert.All(mine, s => Assert.Equal(0, s.Result));   // what Windows answered: S_OK for each, so the numbers are attributes it knows
        w.Close();
    });

    [Fact]
    public void TheVersionHasNoBuildMetadata() =>
        Assert.DoesNotContain("+", PjAbout.VersionOf(typeof(PjAbout).Assembly), StringComparison.Ordinal);
}
