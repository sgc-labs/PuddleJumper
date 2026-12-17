// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// Explains what setting up Puddle Jumper means before Set up does anything, with every detail behind "Exactly what is shared".
/// Closes with true when the person chooses Set up.
/// More: docs/csharp-design-notes.md, "Setup notice keyboard and reader".
/// </summary>
public partial class SetupNoticeWindow : Window
{
    /// <summary>Builds the window with its words.</summary>
    public SetupNoticeWindow()
    {
        BrandWindow.Prepare(this);   // a window with no application look (a test) wears one of its own
        InitializeComponent();
        Title = SetupNotice.WindowTitle;
        DialogLook.Follow(this, hideTitle: true, () => AHeader.Mark = NewBandMark());   // the band says the name, so the title bar draws neither the name nor the small icon, on every Windows and in high contrast
        AHeader.Mark = NewBandMark();
        AHeading.Text = SetupNotice.Heading;
        foreach (string line in SetupNotice.Lines)
        {
            TextBlock text = DialogLook.Line(this, "Brand.Style.Text.Body", line, top: 8);
            _ = ALines.Children.Add(text);
        }
        // The keyboard starts on the heading, and its name holds the heading and every line,
        // so a screen reader hears the consent as one announcement. Lines announced separately cut each other short.
        // The window has no description and the lines panel gives a reader no children,
        // so the consent is read once, not three times.
        AutomationProperties.SetName(AHeading, SetupNotice.Spoken);
        ASaid.SaidBy = AHeading;
        AutomationProperties.SetHelpText(ASetUp, SetupNotice.SetUpHelp);   // the buttons say only what they do: the consent is the heading's name, said once, not again at every button
        AutomationProperties.SetHelpText(ACancel, SetupNotice.CancelHelp);
        AExact.Header = SetupNotice.ExactlyHeader;
        AutomationProperties.SetName(AExact, SetupNotice.ExactlyHeader);
        // the answer first (issue #45): each line of what is shared leads with it in bold, then the rest of the account
        foreach (SetupNotice.SharedItem item in SetupNotice.Shared)
        {
            TextBlock line = DialogLook.Line(this, "Brand.Style.Text.Secondary", string.Empty, top: 8);
            line.Inlines.Add(new System.Windows.Documents.Run(item.Lead) { FontWeight = FontWeights.SemiBold });
            line.Inlines.Add(new System.Windows.Documents.Run(" " + item.Rest));
            AutomationProperties.SetName(line, item.Text);   // a line built from runs has no Text of its own: a screen reader is given the whole line as its name
            _ = AParagraphs.Children.Add(line);
        }
        foreach (string paragraph in SetupNotice.Paragraphs.Skip(SetupNotice.Shared.Count))
        {
            _ = AParagraphs.Children.Add(DialogLook.Line(this, "Brand.Style.Text.Secondary", paragraph, top: 8));
        }
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "What setting up Puddle Jumper means, scrolling text");
        ASetUp.Click += (_, _) => Choose();
        PreviewKeyDown += OnPreviewKeyDown;
        System.Windows.Input.FocusManager.AddGotFocusHandler(this, OnFocusMoved);   // the focus the window holds, which a window that is not the active one has too (a test)
    }

    /// <summary>
    /// An Enter pressed on the question agrees to nothing (neither button is the default), and a person who sees nothing happen is told why, under the heading, once (sgc-labs/Chappaai#286), whether the keyboard is on the question or on the scrolling text; the line goes when the keyboard moves on to a button. A key that repeats
    /// does not count: the Enter that opened this window may still be held down, and the person has not pressed anything here. The key is not handled, so nothing else about Enter changes.
    /// </summary>
    private void OnPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Enter || e.IsRepeat || !(ReferenceEquals(e.OriginalSource, AHeading) || ReferenceEquals(e.OriginalSource, AScroll)) || AHint.Visibility == Visibility.Visible) { return; }
        AHint.Visibility = Visibility.Visible;   // shown before it is said: a hidden line is not in what a screen reader sees
        LiveRegion.Say(AHint, SetupNotice.EnterHint, always: true);
    }

    /// <summary>The keyboard went to a button or the disclosure: "Press Tab to reach Set up" is then out of date, so it goes (and is said again if the keyboard comes back and Enter is pressed there).</summary>
    private void OnFocusMoved(object sender, RoutedEventArgs e)
    {
        if (AHint.Visibility != Visibility.Visible) { return; }
        if (ReferenceEquals(e.OriginalSource, AHeading) || ReferenceEquals(e.OriginalSource, AScroll)) { return; }
        AHint.Visibility = Visibility.Collapsed;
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
