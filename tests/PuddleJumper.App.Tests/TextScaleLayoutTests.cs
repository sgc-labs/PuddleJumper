// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjAbout = PuddleJumper.App.AboutWindow;
using PjMain = PuddleJumper.App.MainWindow;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Bigger text (150 and 225 percent), on screens at 100, 150 and 200 percent scaling: no window clips anything, whatever the
/// combination; the main window's footer wraps at its narrowest with labels far longer than ours; and the program says it is per-monitor DPI aware (one shared manifest).
/// </summary>
[Trait("Screen", "Size")]   // also run on the runner's small screen emulated (tests\check.ps1, Sgc.TestSupport's ScreenLimits)
public sealed class TextScaleLayoutTests
{
    private static readonly SnowflakeSettings Now = new(10, 12345, 0, 1, true, true);

    private static readonly SnowflakeReading Running = new()
    {
        State = ProxyState.Running,
        ClientsNow = 3,
        NatType = "unrestricted",
        BrokerOk = true,
        BridgeOk = true,
        Version = "0.9.0",
        DayConnections = 5,
        PeriodConnections = 41,
        DayKB = 350,
        PeriodKB = 4600,
    };

    private static readonly int[] SmallSizes = [16, 20];
    private const double DesignedWidth = 512;   // SettingsWindow.xaml's Width

    private const string LongLabel = "A label much longer than ours";

    private static PjMain ShownMain()
    {
        PjMain w = new();
        w.Apply(Running, DateTimeOffset.Now);
        return w;
    }

    /// <summary>The busiest the main window gets: a warning with the retry time and a stricter network, a note from a button press in the place of the line, and Learn more open.</summary>
    private static PjMain ShownBusiestMain()
    {
        PjMain w = new();
        // the bridge (not the broker) not answering, with the time it tries again: that is the longest explanation there is (70 words, the retry time among them)
        w.Apply(Running with { ClientsNow = 0, BridgeOk = false, BridgeRetryAt = DateTimeOffset.Now.AddMinutes(20), NatType = "moderate", PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) }, DateTimeOffset.Now);
        Assert.Contains("It tries again at about", w.ADetails.Text, StringComparison.Ordinal);   // the busiest one is the one laid out, not a shorter one
        w.Note(SnowflakeServiceControl.Sentence(ControlResult.Refused, ControlAction.Start));   // the longest of the notes
        w.ALearn.IsExpanded = true;
        return w;
    }

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            foreach (DependencyObject inner in Visuals(VisualTreeHelper.GetChild(root, i))) { yield return inner; }
        }
    }

    /// <summary>The window's own area (what is inside its frame and title bar), which is what its content is laid out in.</summary>
    private static FrameworkElement Frame(Window w) => (FrameworkElement)w.Content;

    private static Rect Box(FrameworkElement e, Window w) => e.TransformToAncestor(Frame(w)).TransformBounds(new Rect(e.RenderSize));

    private static bool InsideScroller(DependencyObject e)
    {
        for (DependencyObject? p = VisualTreeHelper.GetParent(e); p is not null; p = VisualTreeHelper.GetParent(p))
        {
            if (p is ScrollViewer) { return true; }
        }
        return false;
    }

    /// <summary>Shows the window on a screen of that size and scale, and checks nothing is clipped, drawn off the window or left out.</summary>
    private static void CheckNothingClipped(Window w, string where, double scale, BrandMode theme, double workWidth, double workHeight)
    {
        PjLooks.Dress(w, theme);
        // the screen is made up (a work area that holds the place the window is shown at), and the window is held to it by the rule that holds it in the app; a MaxHeight set here to the screen's
        // height would be the same number as the real screen's on a runner whose usable height is 720, and the rule would then take it for its own and raise it
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, workWidth, workHeight));
        Looks.ShowOutOfSight(w);
        Looks.LayOutAt(w, scale);   // after it is shown: before, only the window itself took the scale
        Size client = Frame(w).RenderSize;
        Assert.True(w.ActualHeight <= workHeight + 0.5, where + ": the window is " + w.ActualHeight + " tall on a screen " + workHeight + " tall");
        Assert.True(w.ActualWidth <= workWidth + 0.5, where + ": the window is " + w.ActualWidth + " wide on a screen " + workWidth + " wide");

        foreach (FrameworkElement e in Visuals(w).OfType<FrameworkElement>().Where(e => e.IsVisible && e is TextBlock or ButtonBase or TextBox))
        {
            Rect box = Box(e, w);
            Assert.True(box.Left >= -0.5 && box.Right <= client.Width + 0.5, where + ": " + e.GetType().Name + " " + e.Name + " runs off the side (" + box + " in " + client + ")");
            if (!InsideScroller(e))
            {
                Assert.True(box.Top >= -0.5 && box.Bottom <= client.Height + 0.5, where + ": " + e.GetType().Name + " " + e.Name + " is cut off at the bottom (" + box + " in " + client + ")");
            }
        }

        // the words inside a button are inside the button
        foreach (ButtonBase b in Visuals(w).OfType<ButtonBase>().Where(b => b.IsVisible))
        {
            Rect outer = Box(b, w);
            foreach (TextBlock t in Visuals(b).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 0))
            {
                Rect inner = Box(t, w);
                Assert.True(inner.Left >= outer.Left - 0.5 && inner.Right <= outer.Right + 0.5 && inner.Top >= outer.Top - 0.5 && inner.Bottom <= outer.Bottom + 0.5,
                    where + ": '" + t.Text + "' is cut off by its button (" + inner + " in " + outer + ")");
            }
        }

        // a sentence that wraps has all its lines, and a scrolling area is on the keyboard's way exactly when it scrolls
        foreach (TextBlock t in Visuals(w).OfType<TextBlock>().Where(t => t.IsVisible && t.TextWrapping == TextWrapping.Wrap && t.Text.Length > 0))
        {
            Assert.True(t.ActualHeight >= t.FontSize, where + ": '" + t.Text + "' has no room");
        }
        foreach (ScrollViewer s in Visuals(w).OfType<ScrollViewer>().Where(s => s.Name == "AScroll"))
        {
            // the window's own rule: an overhang of a unit or less is not scrolling (ScrollAccess)
            Assert.True(ScrollAccess.NeedsScrolling(s.ScrollableHeight) == s.IsTabStop,
                where + ": " + s.Name + " has ScrollableHeight " + s.ScrollableHeight + " and IsTabStop " + s.IsTabStop + ", against ScrollAccess.NeedsScrolling");
        }

        // and it is really drawn: not a blank window
        Looks.Pixels px = new(Looks.Picture(w, scale, Design.Scenes.Backdrop(theme)));
        Assert.True(px.NotBackground(Design.Scenes.Backdrop(theme), 0, 0, px.Width, px.Height) > 200, where + ": nothing is drawn");
    }

    /// <summary>The work areas of three real screens: 1366x768 at 100%, 1920x1080 at 150%, 2560x1440 at 200% (the taskbar taken off).</summary>
    public static TheoryData<int, double, double, double> Combinations()
    {
        TheoryData<int, double, double, double> data = new();
        foreach (int percent in new[] { 100, 150, 225 })
        {
            data.Add(percent, 1.0, 1366, 720);
            data.Add(percent, 1.5, 1920 / 1.5, 1032 / 1.5);
            data.Add(percent, 2.0, 2560 / 2.0, 1392 / 2.0);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(Combinations))]
    [Trait("Tier", "Slow")]   // the full run and the push run it; tests\check.ps1 -Quick leaves it out (docs\review-checklist.md)
    public void NoWindowClipsAnythingAtThatTextSizeOnThatScreen(int percent, double scale, double workWidth, double workHeight) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        foreach (BrandMode theme in PjLooks.All)
        {
            using IDisposable look = PjLooks.Force(theme);
            string where = percent + "% text at " + (int)(scale * 100) + "% scaling, " + theme + ": ";
            PjMain main = ShownMain();
            CheckNothingClipped(main, where + "Main", scale, theme, workWidth, workHeight);
            main.Close();

            PjMain busiest = ShownBusiestMain();
            CheckNothingClipped(busiest, where + "Main, a warning with everything open", scale, theme, workWidth, workHeight);
            busiest.Close();

            foreach (bool replaced in SettingsScenes.EitherWay)
            {
                // the busiest the window really gets (SettingsScenes): sharing to update with a problem said and every note open, or this copy replaced while it was open
                PjSettings settings = SettingsScenes.Busiest(Now, replaced);
                string scene = where + "Settings, " + (replaced ? "replaced while open" : "sharing to update");
                CheckNothingClipped(settings, scene, scale, theme, workWidth, workHeight);
                // the strips and the footer sit outside the scrolling choices: with them on show on a small screen the choices must still have room to be read (before the strips scrolled inside two fifths of the window, 17 was all that was left at 225% on a 1080p screen at 150%)
                Assert.True(settings.AScroll.ViewportHeight >= 200, scene + ": the choices have only " + settings.AScroll.ViewportHeight + " of height left");
                // if the messages scroll (by the window's own rule) the keyboard can reach them, and if not they are not a stop
                Assert.True(ScrollAccess.NeedsScrolling(settings.AStrips.ScrollableHeight) == settings.AStrips.IsTabStop,
                    scene + ": AStrips has ScrollableHeight " + settings.AStrips.ScrollableHeight + " and IsTabStop " + settings.AStrips.IsTabStop + ", against ScrollAccess.NeedsScrolling");
                settings.Close();
            }

            PjAbout about = new(_ => null, Path.GetTempPath(), () => true);
            CheckNothingClipped(about, where + "About", scale, theme, workWidth, workHeight);
            about.Close();

            foreach (ConfirmCopy copy in ConfirmCopies.All)
            {
                Sgc.Shell.ConfirmWindow question = new(PuddleJumper.App.MainWindow.AppName, copy);
                question.AMore.IsExpanded = true;   // the longest it ever is: everything is open
                CheckNothingClipped(question, where + "Question " + copy.Question + " open", scale, theme, workWidth, workHeight);
                question.Close();
            }

            Sgc.Shell.ConfirmWindow closed = new(PuddleJumper.App.MainWindow.AppName, PuddleJumper.App.ConfirmWords.RemoveSharing);
            CheckNothingClipped(closed, where + "Question", scale, theme, workWidth, workHeight);
            closed.Close();

            PuddleJumper.App.SetupNoticeWindow setup = new();
            CheckNothingClipped(setup, where + "Setup notice", scale, theme, workWidth, workHeight);
            setup.Close();

            PuddleJumper.App.SetupNoticeWindow setupOpen = new();
            setupOpen.AExact.IsExpanded = true;
            CheckNothingClipped(setupOpen, where + "Setup notice, exactly what is shared open", scale, theme, workWidth, workHeight);
            setupOpen.Close();

            Sgc.Shell.ConfirmWindow notice = Sgc.Shell.ConfirmWindow.Notice(PuddleJumper.App.MainWindow.AppName, PuddleJumper.App.RefusalFixes.CouldNotOpen);
            CheckNothingClipped(notice, where + "Notice", scale, theme, workWidth, workHeight);
            notice.Close();

            ProgressWindow progress = new();
            progress.End(new ElevatedResult(false, "It could not finish, so nothing was changed. Try again in a minute.", Undone: true));
            progress.AMore.IsExpanded = true;   // the longest it is: the whole reason is open
            CheckNothingClipped(progress, where + "Progress", scale, theme, workWidth, workHeight);
            progress.Close();

            // the family's look: About with its small print open, and the progress window in its other stages
            PjAbout openAbout = new(_ => null, Path.GetTempPath(), () => true);
            openAbout.ASmallPrint.IsExpanded = true;
            CheckNothingClipped(openAbout, where + "About, small print open", scale, theme, workWidth, workHeight);
            openAbout.Close();

            ProgressWindow working = new("Puddle Jumper");
            working.Step(new ElevatedProgress(3, 6, "Setting the speed limit and the rest of what it needs"));
            CheckNothingClipped(working, where + "Progress, working", scale, theme, workWidth, workHeight);
            working.Close();

            ProgressWindow done = new("Puddle Jumper");
            done.End(new ElevatedResult(true, null, Undone: false));
            CheckNothingClipped(done, where + "Progress, done", scale, theme, workWidth, workHeight);
            done.Close();

            ProgressWindow fixable = new("Puddle Jumper");
            fixable.End(new ElevatedResult(false, ElevatedLauncher.NotProtected, Undone: true), new ElevatedFix(ElevatedFixKind.OpenInstalledCopy, "C:\\x\\y.exe"), _ => { });
            fixable.AMore.IsExpanded = true;
            CheckNothingClipped(fixable, where + "Progress, with a fix", scale, theme, workWidth, workHeight);
            fixable.Close();
        }
    });

    [Fact]
    public void PeopleBoxesFitTheirBiggestNumberAtBiggestText() => Sta.Run(() => PjLooks.Each(mode =>
    {
        using IDisposable size = TextScale.Force(225);
        PjSettings w = new(Now, 0);
        PjLooks.Dress(w, mode);
        w.APeople.Text = "88888";
        w.AGB.Text = "88888";
        w.ASpeed.Text = "88888";
        w.ADay.Text = "28";
        Looks.ShowOutOfSight(w);
        foreach (TextBox box in new[] { w.APeople, w.AGB, w.ASpeed, w.ADay })
        {
            // the text's own width fits in the box, inside its padding and border, with no scrolling sideways
            Rect last = box.GetRectFromCharacterIndex(box.Text.Length - 1, trailingEdge: true);
            Assert.True(last.Right <= box.ActualWidth - box.Padding.Right - 1, box.Name + ": '" + box.Text + "' does not fit in " + box.ActualWidth);
            Assert.Equal(0, box.HorizontalOffset);
        }
        w.Close();
    }));

    /// <summary>
    /// The sub-rows of Settings (the month's start day, Spread it across the month, the notes under it, Delete logs) start where the words of the switch above them start, MEASURED at every
    /// text size: the switch's track grows with the text and the gap after it does not, so the indent has to be made the same way (it was a plain 58, right only at 100%).
    /// </summary>
    [Theory]
    [InlineData(100)]
    [InlineData(125)]
    [InlineData(150)]
    [InlineData(200)]
    [InlineData(225)]
    public void SubRowsLineUpWithTheirSwitchWords(int percent) => Sta.Run(() => PjLooks.Each(mode =>
    {
        using IDisposable size = TextScale.Force(percent);
        PjSettings w = new(Now with { CapGB = 50, CapSpread = true }, 20);   // the spread note is on show
        PjLooks.Dress(w, mode);
        w.ASpreadInfo.IsChecked = true;                                       // and the note behind its glyph
        w.MaxHeight = 5000;
        Looks.ShowOutOfSight(w);
        Assert.Equal(Visibility.Visible, w.ASpreadNote.Visibility);
        double Left(FrameworkElement e) => Box(e, w).Left;
        double words = Left(Visuals(w.ALimitMonth).OfType<TextBlock>().Single());   // where the words of "Limit data each month" start
        double track = Left(w.ALimitMonth);                                         // and where its switch starts, which is where its sub-rows' switches start
        Assert.True(words > track + 40, "the words start " + (words - track) + " after the switch");
        Assert.Equal(words, Left(w.ADayLabel), 0.6);
        Assert.Equal(words, Left(w.ASpread), 0.6);                                   // a switch inside a switch's row starts where the words above start
        Assert.Equal(words, Left(w.ASpreadNote), 0.6);
        Assert.Equal(words, Left(w.ASpreadInfoNote), 0.6);
        Assert.Equal(words, Left(Visuals(w.ADeleteLogs).OfType<TextBlock>().Single()), 0.6);   // the button's own padding is fixed, so it is the words that line up
        Assert.Equal(words, Left(w.ADeleteLogsNote), 0.6);                        // on show while the logs are kept
        // and the other cards' switches put their words in the same place, so the whole window has one left edge for words
        Assert.Equal(words, Left(Visuals(w.ALimitSpeed).OfType<TextBlock>().Single()), 0.6);
        w.Close();
    }));

    /// <summary>
    /// The words of Settings' labels never touch the number box beside them (a 12 px gutter, Brand.Space.3, on the 4 px grid): measured at 100% and 225% text, the right edge of each label's
    /// words is at least 12 px short of its box's left edge, and the four boxes still share one left edge (DESIGN_SYSTEM.md section 4).
    /// </summary>
    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void LabelsKeepAGutterFromTheNumberBoxes(int percent) => Sta.Run(() => PjLooks.Each(mode =>
    {
        using IDisposable size = TextScale.Force(percent);
        PjSettings w = new(Now with { CapGB = 50, CapSpread = true }, 20);
        PjLooks.Dress(w, mode);
        w.ALimitPeople.IsChecked = true;
        w.ALimitSpeed.IsChecked = true;
        w.MaxHeight = 5000;
        Looks.ShowOutOfSight(w);
        (FrameworkElement Label, TextBox Box)[] pairs =
        [
            (Visuals(w.ALimitPeople).OfType<TextBlock>().Single(), w.APeople),
            (Visuals(w.ALimitMonth).OfType<TextBlock>().Single(), w.AGB),
            (w.ADayLabel, w.ADay),
            (Visuals(w.ALimitSpeed).OfType<TextBlock>().Single(), w.ASpeed),
        ];
        foreach ((FrameworkElement label, TextBox box) in pairs)
        {
            double wordsRight = Box(label, w).Left + Math.Min(label.RenderSize.Width, ((TextBlock)label).DesiredSize.Width);
            double clearance = Box(box, w).Left - wordsRight;
            Assert.True(clearance >= 12 - 0.6, box.Name + ": the words end " + clearance + " px before the box at " + percent + "%");
        }

        double left = Box(w.APeople, w).Left;
        foreach (TextBox box in new[] { w.AGB, w.ADay, w.ASpeed }) { Assert.Equal(left, Box(box, w).Left, 0.6); }
        w.Close();
    }));

    /// <summary>
    /// At 100% text and the window's designed width, each label beside a number box is one line: the gutter before the boxes does not make "Limit people at once",
    /// "Limit data each month", "Count months from day" or "Limit speed" wrap. A line is the label's own line height (its style's, or the font's line spacing where the style sets none).
    /// Held at the height the window really has on a small screen (the work area of 1366 by 768 with the taskbar, and of a common 1080p laptop at 150%), where the
    /// choices scroll and the scroll bar shows, and on a tall screen where nothing scrolls; in light, dark and high contrast, whose window edge makes the inside the
    /// narrowest; and at 100% and 150% screen scale, where the widths are rounded to whole pixels of the screen.
    /// </summary>
    public static TheoryData<double, bool, BrandMode, double> LabelCases()
    {
        TheoryData<double, bool, BrandMode, double> cases = new();
        foreach (BrandMode mode in PjLooks.All)
        {
            foreach (double scale in new[] { 1.0, 1.5 })
            {
                cases.Add(720, true, mode, scale);
                cases.Add(1032 / 1.5, true, mode, scale);
                cases.Add(2000, false, mode, scale);
            }
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(LabelCases))]
    public void NumberBoxLabelsAreOneLineAtDesignedSize(double workHeight, bool scrolls, BrandMode mode, double scale) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(100);
        using IDisposable look = PjLooks.Force(mode);
        PjSettings w = new(Now with { CapGB = 50, CapSpread = true }, 20);
        PjLooks.Dress(w, mode);
        // a made-up screen of that height, as CheckNothingClipped has: a MaxHeight of 720 set here is the emulated runner's own usable height, which the rule that holds the window
        // to its screen takes for its own and raises (to the out-of-sight screen's 2160), so nothing would scroll
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, 1920, workHeight));
        Looks.ShowOutOfSight(w);
        Looks.LayOutAt(w, scale);
        w.UpdateLayout();
        string where = mode + " at " + (int)(scale * 100) + "% scaling, " + workHeight + " high: ";
        Assert.Equal(DesignedWidth, w.ActualWidth, 0.5);   // the designed width, not one the test chose
        Assert.Equal(scrolls ? Visibility.Visible : Visibility.Collapsed, w.AScroll.ComputedVerticalScrollBarVisibility);   // the case this height is for
        TextBlock[] labels =
        [
            Visuals(w.ALimitPeople).OfType<TextBlock>().Single(),
            Visuals(w.ALimitMonth).OfType<TextBlock>().Single(),
            w.ADayLabel,
            Visuals(w.ALimitSpeed).OfType<TextBlock>().Single(),
        ];
        foreach (TextBlock label in labels)
        {
            double line = double.IsNaN(label.LineHeight) ? label.FontFamily.LineSpacing * label.FontSize : label.LineHeight;
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double wants = label.DesiredSize.Width;
            label.InvalidateMeasure();
            w.UpdateLayout();
            Assert.True(label.ActualHeight < line * 1.5, where + "\"" + label.Text + "\" is " + label.ActualHeight + " px high, more than one line of " + line + " px; it needs " + wants + " and has " + label.ActualWidth);
        }
        w.Close();
    });

    /// <summary>
    /// An error or a note must never be out of sight: with the update cards on show and the strip scrolled down, the sentence said last is inside the strip's visible part, at the
    /// text sizes where the strip scrolls, on a small screen and a large one. Before, it was last in the strip and sat about 64 pixels below the visible part at 150% text and 154 to 167 at 225%.
    /// </summary>
    [Theory]
    [InlineData(150, 1.0, 1366, 720)]
    [InlineData(150, 1.5, 1920 / 1.5, 1032 / 1.5)]
    [InlineData(150, 2.0, 2560 / 2.0, 1392 / 2.0)]
    [InlineData(225, 1.0, 1366, 720)]
    [InlineData(225, 1.5, 1920 / 1.5, 1032 / 1.5)]
    [InlineData(225, 2.0, 2560 / 2.0, 1392 / 2.0)]
    public void NewestMessageNeverFallsBelowTheStripAtAnyScale(int percent, double scale, double workWidth, double workHeight) => Sta.Run(() => PjLooks.Each(mode =>
    {
        using IDisposable size = TextScale.Force(percent);
        PjSettings w = new(Now with { CapGB = 50, CapSpread = true }, 20);
        PjLooks.Dress(w, mode);
        w.MaxHeight = workHeight;
        _ = SettingsScenes.Answer(w, SharingProgramState.UpdateReady);   // the update's strip above the message, as the sharing check shows it
        Looks.ShowOutOfSight(w);
        Looks.LayOutAt(w, scale);
        string where = percent + "% text at " + (int)(scale * 100) + "% scaling: ";
        Assert.True(w.ActualWidth <= workWidth + 0.5, where + "the window is wider than the screen");
        foreach ((string sentence, bool problem) in new[] { (PjSettings.PermissionNotGiven, false), (SettingsScenes.ProblemSaid, true) })
        {
            w.AStrips.ScrollToEnd();   // the person had scrolled the strip down to the update cards
            w.UpdateLayout();
            w.Say(sentence, problem);
            w.UpdateLayout();
            Rect strip = Box(w.AStrips, w);
            Rect said = Box(w.AProblem, w);
            Assert.True(said.Top >= strip.Top - 0.5 && said.Bottom <= strip.Bottom + 0.5,
                where + "the message (" + said + ") is outside the visible part of the strip (" + strip + "; scrollable " + w.AStrips.ScrollableHeight + ")");
        }
        w.Close();
    }));

    /// <summary>
    /// The "updated while it was open" notice is the first thing in the window, above the choices, in no scrolling part. When it arrives while a person is typing in a box
    /// (the box is greyed, its message goes and the keyboard goes to the notice's button) it is whole and in view, with room left for the choices, not only announced; and after a message is said while the keyboard is on its button,
    /// the keyboard is still somewhere that can be seen.
    /// </summary>
    [Theory]
    [InlineData(150, 1.0, 1366, 720)]
    [InlineData(225, 1.0, 1366, 720)]
    [InlineData(225, 1.5, 1920 / 1.5, 1032 / 1.5)]
    public void WhileOpenNoticeBelowAMessageAndKeyboardStayInSight(int percent, double scale, double workWidth, double workHeight) => Sta.Run(() => PjLooks.Each(mode =>
    {
        Sta.UseDispatcherContext();
        using IDisposable size = TextScale.Force(percent);
        PjSettings w = new(Now with { CapGB = 50, CapSpread = true }, 20);
        PjLooks.Dress(w, mode);
        w.MaxHeight = workHeight;
        SettingsScenes.ProgramIs program = SettingsScenes.Answer(w, SharingProgramState.UpdateReady);   // sharing to update; this copy not replaced yet
        Looks.ShowOutOfSight(w);
        Looks.LayOutAt(w, scale);
        Assert.Equal(Visibility.Collapsed, w.AStale.Visibility);
        string where = percent + "% text at " + (int)(scale * 100) + "% scaling: ";
        Assert.True(w.ActualWidth <= workWidth + 0.5, where + "the window is wider than the screen");
        // (1) a message is showing and the person is typing in a box when the notice arrives
        w.Say(SettingsScenes.ProblemSaid, isProblem: true);
        _ = w.APeople.Focus();
        w.UpdateLayout();
        program.Replaced = true;   // an update is installed while the window is open
        Task look = w.CheckProgramAsync();
        Assert.True(Sta.Until(() => look.IsCompleted));
        w.UpdateLayout();
        Assert.Equal(Visibility.Visible, w.AStale.Visibility);
        Assert.False(w.APeople.IsEnabled);   // what is typed now could not be saved
        Assert.Same(w.AOpenNew, System.Windows.Input.Keyboard.FocusedElement);
        Assert.Equal(Visibility.Collapsed, w.AProblem.Visibility);   // the earlier message went with it
        Assert.Equal(Visibility.Collapsed, w.AUpdate.Visibility);   // and the update's strip: the new copy offers the update itself
        // the notice is the first thing in the window: whole, above the choices, and in no scrolling part, so nothing hides it
        Size client = Frame(w).RenderSize;
        Rect notice = Box(w.AStale, w);
        Rect choices = Box(w.AScroll, w);
        Assert.True(notice.Top >= -0.5 && notice.Bottom <= choices.Top + 0.5 && notice.Right <= client.Width + 0.5,
            where + "the notice (" + notice + ") is not whole above the choices (" + choices + ") in " + client);
        Assert.True(choices.Height >= 80, where + "the choices have only " + choices.Height + " of height left under the notice");
        // (2) the keyboard is on the notice's button, and a message is said: the keyboard is in sight afterwards
        _ = w.AOpenNew.Focus();
        w.AStrips.ScrollToEnd();
        w.UpdateLayout();
        w.Say(SettingsScenes.ProblemSaid, isProblem: true);
        w.UpdateLayout();
        FrameworkElement focused = Assert.IsAssignableFrom<FrameworkElement>(System.Windows.Input.Keyboard.FocusedElement);
        Rect where2 = Box(focused, w);
        Rect strip = Box(w.AStrips, w);
        Assert.True(where2.Top >= -0.5 && where2.Bottom <= client.Height + 0.5, where + "the keyboard is on " + focused.GetType().Name + " at " + where2 + ", outside the window (" + client + ")");
        Rect said = Box(w.AProblem, w);
        Assert.True(said.Top >= strip.Top - 0.5 && said.Bottom <= strip.Bottom + 0.5, where + "and the message is not in sight (" + said + ")");
        w.Close();
    }));

    [Fact]
    public void FiguresStartInViewAtBiggestTextOnSmallScreen() => Sta.Run(() => PjLooks.Each(mode =>
    {
        // the emblem grows with the text, but not past one and a half times (it filled the window at 225% and pushed the figures out of sight)
        using IDisposable size = TextScale.Force(225);
        PjMain w = new();
        w.Apply(Running with { ClientsNow = 0, BrokerOk = false, PeriodStart = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) }, DateTimeOffset.Now);
        PjLooks.Dress(w, mode);
        w.MaxHeight = 720;   // a 1366x768 screen's work area
        Looks.ShowOutOfSight(w);
        FrameworkElement emblem = (FrameworkElement)w.AHero.Template.FindName("AEmblem", w.AHero);
        Rect shown = emblem.TransformToAncestor(Frame(w)).TransformBounds(new Rect(emblem.RenderSize));
        Assert.True(shown.Height <= 104 * 1.5 + 0.5, "the emblem is " + shown.Height + " tall");
        ScrollViewer scroll = w.AScroll;
        double top = Box(w.AToday, w).Top - Box(scroll, w).Top;
        Assert.True(top < scroll.ViewportHeight - 100, "the figures start at " + top + " in a viewport " + scroll.ViewportHeight + " tall: at least 100 of them must show without scrolling");
        w.Close();
    }));

    // ---- the footer ----

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void FooterWrapsLongLabelsAtNarrowestWidth(int percent) => Sta.Run(() => PjLooks.Each(mode =>
    {
        using IDisposable size = TextScale.Force(percent);
        PjMain w = ShownMain();
        PjLooks.Dress(w, mode);
        w.Width = w.MinWidth;   // the narrowest a person can make it (it grows with the text)
        string label = LongLabel + " and then some more words after that";   // more than one line at either text size, the narrowest width growing with the text
        w.AAction.Content = label;
        w.ASettings.Content = label;
        w.AAbout.Content = label;
        Looks.ShowOutOfSight(w);
        Assert.Equal(w.MinWidth, w.ActualWidth, 0.5);

        Rect action = Box(w.AAction, w), settings = Box(w.ASettings, w), about = Box(w.AAbout, w);
        double right = Frame(w).ActualWidth;
        foreach ((string name, Rect box) in new[] { ("action", action), ("settings", settings), ("about", about) })
        {
            Assert.True(box.Right <= right + 0.5, name + " runs off the window (" + box + ", edge " + right + ")");
            Assert.True(box.Bottom <= Frame(w).ActualHeight + 0.5, name + " is cut off at the bottom (" + box + ")");
        }
        Assert.False(action.IntersectsWith(settings) || action.IntersectsWith(about) || settings.IntersectsWith(about), "the buttons overlap: action " + action + ", settings " + settings + ", about " + about);
        // all the words are there: each button is as tall as its wrapped lines
        foreach (Button b in new[] { w.AAction, w.ASettings, w.AAbout })
        {
            TextBlock text = Visuals(b).OfType<TextBlock>().Single();
            Assert.True(text.ActualHeight > text.FontSize * 1.8, "'" + b.Name + "' did not wrap (" + text.ActualHeight + " tall)");
            Rect inner = Box(text, w), outer = Box(b, w);
            Assert.True(inner.Right <= outer.Right + 0.5 && inner.Bottom <= outer.Bottom + 0.5, b.Name + "'s words are cut off");
        }
        // the band's links are below its name, not beside it, and the footer's button is below the time, not beside it
        Rect title = Box(Visuals(w.AHeader).OfType<TextBlock>().First(t => t.Text == "Puddle Jumper"), w);
        Assert.True(settings.Top >= title.Bottom - 0.5 && about.Top >= title.Bottom - 0.5, "the band's links did not go below its name (" + title + ")");
        Assert.True(action.Top >= Box(w.AUpdated, w).Bottom - 0.5, "the button did not go below the time");
        w.Close();
    }));

    [Fact]
    public void WithRoomFooterAndHeaderLinksSitFlushOnOneLine() => Sta.Run(() => PjLooks.Each(mode =>
    {
        PjMain w = ShownMain();
        PjLooks.Dress(w, mode);
        Looks.ShowOutOfSight(w);   // 480 wide: room for all of it
        Rect action = Box(w.AAction, w), settings = Box(w.ASettings, w), about = Box(w.AAbout, w), updated = Box(w.AUpdated, w);
        // the footer: the time at the start, the button flush with the end of what the bar holds, on one line
        Border footer = Visuals(w).OfType<Border>().First(b => b.Child is EdgeRow);
        Rect bar = Box(footer, w);
        Assert.Equal(bar.Right - footer.Padding.Right, action.Right, 0.5);
        Assert.True(updated.Right < action.Left);
        Assert.True(Math.Abs((action.Top + action.Bottom - updated.Top - updated.Bottom) / 2) < action.Height, "the time and the button are not on one line");
        // the band: its links at the end, on the line of the name
        Rect title = Box(Visuals(w.AHeader).OfType<TextBlock>().First(t => t.Text == "Puddle Jumper"), w);
        Assert.Equal(settings.Bottom, about.Bottom, 0.5);
        Assert.True(settings.Right < about.Left);
        Assert.True(title.Right < settings.Left);
        Assert.Equal(Box(w.AHeader, w).Right - 16, about.Right, 1.0);   // the band keeps 16 at its end
        w.Close();
    }));

    // ---- high contrast: what a real switch showed ----

    [Fact]
    public void HighContrastPausedRingIsSolidTextColour() => Sta.Run(() =>
    {
        // A real switch to Windows' high contrast (RealDesktopTests, 2 December 2026) showed the ring, one line 1.15 pixels wide, as dim
        // grey at 16 and 20 pixels. Now it is wide enough for whole pixels of the text colour.
        Color text = Colors.White, window = Color.FromRgb(0x20, 0x20, 0x20);
        foreach (int size in SmallSizes)
        {
            BitmapSource icon = PuddleJumper.App.TrayIconImage.Render(SummaryLevel.Paused, new TrayLook(false, true, text, window, size));
            byte[] bytes = new byte[size * size * 4];
            icon.CopyPixels(bytes, size * 4, 0);
            int solid = 0;
            for (int i = 0; i < bytes.Length; i += 4)
            {
                if (bytes[i + 3] == 255 && bytes[i + 2] == text.R && bytes[i + 1] == text.G && bytes[i] == text.B) { solid++; }
            }
            // the mark of the program is solid text colour too, so count only the badge's own corner
            int badge = 0;
            for (int y = size / 2; y < size; y++)
            {
                for (int x = size / 2; x < size; x++)
                {
                    int i = ((y * size) + x) * 4;
                    if (bytes[i + 3] == 255 && bytes[i + 2] == text.R && bytes[i + 1] == text.G && bytes[i] == text.B) { badge++; }
                }
            }
            Assert.True(badge >= 8, size + " px: only " + badge + " pixels of the ring are the text colour in full (" + solid + " in the whole icon)");
        }
    });

    // ---- per-monitor DPI ----

    [Fact]
    public void ProgramDeclaresPerMonitorDpiV2() => ProgramManifest.AssertDeclaresPerMonitorDpiAwarenessVersionTwo("PuddleJumper.App");

    [Fact]
    public void TheProgramStillRunsAsTheUserWhoStartsIt() => ProgramManifest.AssertRunsAsTheUserWhoStartsIt("PuddleJumper.App");

    [Fact]
    public void TheProgramUsesTheSharedManifestFile() => ProgramManifest.AssertUsesTheSharedManifestFile("PuddleJumper.App");

    // the setup window ships its .NET Framework 4.8 build, where Windows tells the program its version only when its manifest names Windows 10:
    // without it, BrandTitleBar would see Windows 8 and leave the title bar light. One unconditional manifest, the shared one, for both builds
    [Fact]
    public void TheSetupWindowUsesTheSharedManifestFile() => ProgramManifest.AssertUsesTheSharedManifestFile("PuddleJumper.Setup");
}
