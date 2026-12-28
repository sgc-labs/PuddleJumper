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
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class TextScaleLayoutTests
{
    private static readonly int[] SmallSizes = [16, 20];
    private const double DesignedWidth = 512;   // SettingsWindow.xaml's Width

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
        PjSettings w = new(Now with { CapGB = 50, CapSpread = true }, 20, signIn: true);   // the spread note is on show, and the note under the sign-in switch
        PjLooks.Dress(w, mode);
        w.ASpreadInfo.IsChecked = true;                                       // and the note behind its glyph
        SettingsScenes.Whole(w);
        Looks.ShowOutOfSight(w);
        Assert.Equal(Visibility.Visible, w.ASpreadNote.Visibility);
        double Left(FrameworkElement e) => Box(e, w).Left;
        double words = Left(Visuals(w.ALimitMonth).OfType<TextBlock>().Single());   // where the words of "Limit data each month" start
        double track = Left(w.ALimitMonth);                                         // and where its switch starts, which is where its sub-rows' switches start
        Assert.True(words > track + 40, "the words start " + (words - track) + " after the switch");
        Assert.Equal(words, Left(w.ADayLabel), 0.6);
        Assert.Equal(words, Left(w.ASpread), 0.6);                                   // a switch inside a switch's row starts where the words above start
        double nested = Left(Visuals(w.ASpread).OfType<TextBlock>().Single());
        Assert.Equal(nested, Left(w.ASpreadNote), 0.6);                               // and its own notes where its own words start
        Assert.Equal(nested, Left(w.ASpreadInfoNote), 0.6);
        Assert.Equal(words, Left(w.ADeleteLogs), 0.6);                               // the button's edge, not its words: an outline on no column looks like a mistake
        Assert.Equal(words, Left(w.ASignInNote), 0.6);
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
        SettingsScenes.Whole(w);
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
    /// choices scroll and the scroll bar shows; in light, dark and high contrast, whose window edge makes the inside the
    /// narrowest; and at 100% and 150% screen scale, where the widths are rounded to whole pixels of the screen.
    /// </summary>
    public static TheoryData<double, BrandMode, double> LabelCases()
    {
        TheoryData<double, BrandMode, double> cases = new();
        foreach (BrandMode mode in PjLooks.All)
        {
            foreach (double scale in new[] { 1.0, 1.5 })
            {
                cases.Add(720, mode, scale);
                cases.Add(1032 / 1.5, mode, scale);
            }
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(LabelCases))]
    public void NumberBoxLabelsAreOneLineAtDesignedSize(double workHeight, BrandMode mode, double scale) => Sta.Run(() =>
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
        Assert.Equal(Visibility.Visible, w.AScroll.ComputedVerticalScrollBarVisibility);   // the choices are taller than the window at any height it has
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
        _ = SettingsScenes.Answer(w);
        Looks.ShowOutOfSight(w);
        Looks.LayOutAt(w, scale);
        string where = percent + "% text at " + (int)(scale * 100) + "% scaling: ";
        Assert.True(w.ActualWidth <= workWidth + 0.5, where + "the window is wider than the screen");
        foreach ((string sentence, bool problem) in new[] { (PjSettings.PermissionNotGiven, false), (SettingsScenes.ProblemSaid, true) })
        {
            w.AStrips.ScrollToEnd();   // the person had scrolled the strip down
            w.UpdateLayout();
            w.Say(sentence, problem);
            w.UpdateLayout();
            Rect strip = Box(w.AStrips, w);
            Rect said = Box(w.AProblem, w);
            Assert.True(said.Top >= strip.Top - 0.5 && said.Bottom <= strip.Bottom + 0.5,
                where + "the message (" + said + ") is outside the visible part of the strip (" + strip + "; scrollable " + w.AStrips.ScrollableHeight + ")");
            Assert.Equal(28, strip.Right - said.Right, 0.5);   // a scroll bar lies in the margin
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
        SettingsScenes.ProgramIs program = SettingsScenes.Answer(w);   // this copy not replaced yet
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

    private static void CheckSettings(string where, double scale, BrandMode theme, double workWidth, double workHeight)
    {
        foreach (bool replaced in SettingsScenes.EitherWay)
        {
            // the busiest the window really gets (SettingsScenes): a problem said and every note open, or this copy replaced while it was open
            PjSettings settings = SettingsScenes.Busiest(Now, replaced);
            string scene = where + "Settings, " + (replaced ? "replaced while open" : "a problem said");
            CheckNothingClipped(settings, scene, scale, theme, workWidth, workHeight);
            // the strips and the footer sit outside the scrolling choices: with them on show on a small screen the choices must still have room to be read (before the strips scrolled inside two fifths of the window, 17 was all that was left at 225% on a 1080p screen at 150%)
            Assert.True(settings.AScroll.ViewportHeight >= 200, scene + ": the choices have only " + settings.AScroll.ViewportHeight + " of height left");
            // if the messages scroll (by the window's own rule) the keyboard can reach them, and if not they are not a stop
            Assert.True(ScrollAccess.NeedsScrolling(settings.AStrips.ScrollableHeight) == settings.AStrips.IsTabStop,
                scene + ": AStrips has ScrollableHeight " + settings.AStrips.ScrollableHeight + " and IsTabStop " + settings.AStrips.IsTabStop + ", against ScrollAccess.NeedsScrolling");
            settings.Close();
        }
    }
}
