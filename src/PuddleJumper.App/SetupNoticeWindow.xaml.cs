// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// What setting the proxy up means, shown before the Set up button does anything: what it shares, with whom, the choices it starts with,
/// that it starts with Windows and how to stop it (<see cref="SetupNotice"/>). Closes with true when the person chooses Set up.
/// </summary>
public partial class SetupNoticeWindow : Window
{
    /// <summary>Builds the window with its words.</summary>
    public SetupNoticeWindow()
    {
        InitializeComponent();
        AHeading.Text = SetupNotice.Heading;
        foreach (string paragraph in SetupNotice.Paragraphs)
        {
            _ = AParagraphs.Children.Add(new TextBlock { Text = paragraph, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) });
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
