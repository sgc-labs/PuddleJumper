// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// What setting Puddle Jumper up means, shown before the Set up button does anything (issue #24): a few short lines that are always on show (who connects, what
/// they can see and who else learns it, that the person does not see what passes through, that there is no data or speed limit unless one is set in Settings, that it starts with
/// Windows and that it can be paused or removed, and that Windows asks for permission next), and, one click away behind "Exactly what is shared", every fact the notice held
/// (<see cref="SetupNotice.Paragraphs"/>). Closes with true when the person chooses Set up. The keyboard starts on the question and neither button is the window's default, so Enter (even held, from
/// the button that opened this) agrees to nothing before the person has read it, and Enter on Set up works once Tab has put the keyboard there. A screen reader is given the consent once (issue #15):
/// the heading that has the keyboard is named with the question and every line, the window has no description repeating it, and the lines on show are left out of the tree (pointing at them
/// finds the heading), so the consent should be heard as the keyboard lands, before Set up can be pressed (nothing else is announced as the window opens; what a reader says has not been run).
/// The window's title, <see cref="SetupNotice.WindowTitle"/>, says what the window is, for a screen reader saying the window's name as it opens.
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
            TextBlock text = DialogLook.Line(this, "Brand.Style.Text.Body", line, top: 10);
            _ = ALines.Children.Add(text);
        }
        // The consent is said as ONE announcement: the keyboard starts on the heading, and the heading's name is the heading and the four lines, so the announcement of where the keyboard is
        // says all of it, once (before, four lines announced at once as the window opened were each cut short by the next, and by the heading's own announcement). Its own words are
        // the start of its name, and the eye sees a heading and four lines. It is in the screen reader's tree only there (issue #15): the window carries no description repeating it,
        // and the panel of lines shows them to the eye but gives a reader no children, so reading the window through says the consent once, not three times. Pointing at the lines finds the
        // heading, so a reader's mouse or touch reading says the consent there too.
        AutomationProperties.SetName(AHeading, SetupNotice.Spoken);
        ALines.SaidBy = AHeading;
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

/// <summary>
/// A panel of lines whose words a screen reader is given elsewhere (issue #15): the setup notice names its heading with the question and every line, so the lines themselves are shown to the eye
/// and left out of the tree a reader walks. Without this, reading the window through said each line twice: in the heading's name and as text of its own. Pointing at the lines (a screen reader's
/// mouse or touch reading, which asks what is under a point) finds <see cref="SaidBy"/>, the element whose name holds them, so pointing at them reads them rather than an unnamed group.
/// </summary>
public sealed class SaidByHeading : StackPanel
{
    /// <summary>The element whose name says these lines (the setup notice's heading): what pointing at them finds.</summary>
    public UIElement? SaidBy { get; set; }

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(SaidByHeading owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override List<AutomationPeer>? GetChildrenCore() => null;   // the words are the heading's name

        /// <summary>A point on the lines is a point on the words the heading's name says: the heading, not this unnamed group.</summary>
        protected override AutomationPeer? GetPeerFromPointCore(Point point)
        {
            AutomationPeer? here = base.GetPeerFromPointCore(point);   // this group when the point is on the lines, else nothing
            if (here is null || owner.SaidBy is null) { return here; }
            return UIElementAutomationPeer.CreatePeerForElement(owner.SaidBy) ?? here;
        }

        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        protected override string GetClassNameCore() => nameof(SaidByHeading);
    }
}
