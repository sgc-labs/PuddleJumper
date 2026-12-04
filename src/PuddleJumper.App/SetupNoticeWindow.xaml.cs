// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// What setting Puddle Jumper up means, shown before the Set up button does anything (issue #230): a few short lines that are always on show (who connects, what
/// they can see and who else learns it, that the person does not see what passes through, how many at once and that there is no data or speed limit, that it starts with
/// Windows and that it can be paused or removed, and that Windows asks for permission next), and, one click away behind "Exactly what is shared", every fact the notice held
/// (<see cref="SetupNotice.Paragraphs"/>). Closes with true when the person chooses Set up. The keyboard starts on the question and neither button is the window's default, so Enter (even held, from
/// the button that opened this) agrees to nothing before the person has read it, and Enter on Set up works once Tab has put the keyboard there. A screen reader is given the heading and every line as the
/// window's description, and the heading that has the keyboard is named with all of them, so the consent should be heard as the keyboard lands, before Set up can be pressed (nothing else is
/// announced as the window opens; what a reader says has not been run).
/// </summary>
public partial class SetupNoticeWindow : Window
{
    /// <summary>Builds the window with its words.</summary>
    public SetupNoticeWindow()
    {
        BrandWindow.Prepare(this);   // a window with no application look (a test) wears one of its own
        InitializeComponent();
        DialogLook.Follow(this, hideTitle: true, () => AHeader.Mark = NewBandMark());   // the band says the name, so the title bar's text is drawn in the bar's own colour
        AHeader.Mark = NewBandMark();
        AHeading.Text = SetupNotice.Heading;
        foreach (string line in SetupNotice.Lines)
        {
            TextBlock text = DialogLook.Line(this, "Brand.Style.Text.Body", line, top: 10);
            _ = ALines.Children.Add(text);
        }
        // The consent is said as ONE announcement: the keyboard starts on the heading, and the heading's name is the heading and the four lines, so the announcement of where the keyboard is
        // says all of it, once (before, four lines announced at once as the window opened were each cut short by the next, and by the heading's own announcement). Its own words are
        // the start of its name; the window's description holds the same words, and the eye sees a heading and four lines.
        AutomationProperties.SetName(AHeading, SetupNotice.Spoken);
        AutomationProperties.SetHelpText(this, SetupNotice.Spoken);   // the whole of what is on show, as the window's description
        AutomationProperties.SetHelpText(ASetUp, SetupNotice.SetUpHelp);   // the buttons say only what they do: the consent is read from the window, once, not again at every button
        AutomationProperties.SetHelpText(ACancel, SetupNotice.CancelHelp);
        AExact.Header = SetupNotice.ExactlyHeader;
        AutomationProperties.SetName(AExact, SetupNotice.ExactlyHeader);
        foreach (string paragraph in SetupNotice.Paragraphs)
        {
            _ = AParagraphs.Children.Add(DialogLook.Line(this, "Brand.Style.Text.Secondary", paragraph, top: 8));
        }
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "What setting up Puddle Jumper means, scrolling text");
        ASetUp.Click += (_, _) => Choose();
    }

    /// <summary>The band's mark, for the eye only: the name beside it says "Puddle Jumper", so a screen reader skips the long description the mark has elsewhere.</summary>
    private static Viewbox NewBandMark() => new()   // a plain Viewbox has no automation peer, so a screen reader skips it
    {
        Width = 36,
        Height = 36,
        Child = PuddleJumperMark.Create(still: true).Root,
        Stretch = System.Windows.Media.Stretch.Uniform,
    };

    /// <summary>True once the person chose Set up (also when the window was not shown as a dialog, as in a test).</summary>
    internal bool Chosen { get; private set; }

    private void Choose()
    {
        Chosen = true;
        try { DialogResult = true; }
        catch (InvalidOperationException) { Close(); }   // not shown with ShowDialog: only closing is left
    }

    /// <inheritdoc />
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (Owner is null) { WindowStartupLocation = WindowStartupLocation.CenterScreen; }   // no window to centre over (it is in the tray)
    }
}
