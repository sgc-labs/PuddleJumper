// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// What setting Puddle Jumper up means, shown before the Set up button does anything (issue #230): three short lines that are always on show (who connects, what
/// they can see and that the person does not see what passes through, how many at once, that it starts with Windows and that it can be paused or removed),
/// and, one click away behind "Exactly what is shared", every fact the notice held (<see cref="SetupNotice.Paragraphs"/>). Closes with true when the person chooses Set up.
/// </summary>
public partial class SetupNoticeWindow : Window
{
    /// <summary>Builds the window with its words.</summary>
    public SetupNoticeWindow()
    {
        BrandWindow.Prepare(this);   // a window with no application look (a test) wears one of its own
        InitializeComponent();
        DialogLook.Follow(this, hideTitle: true, () => AHeader.Mark = MainWindow.NewMark());   // the band says the name, so the title bar's text is drawn in the bar's own colour
        AHeader.Mark = MainWindow.NewMark();
        AHeading.Text = SetupNotice.Heading;
        foreach (string line in SetupNotice.Lines)
        {
            _ = ALines.Children.Add(DialogLook.Line(this, "Brand.Style.Text.Body", line, top: 10));
        }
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
