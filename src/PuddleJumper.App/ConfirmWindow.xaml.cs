// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using Midway.Shell;

namespace PuddleJumper.App;

/// <summary>
/// A question with two buttons that say what they do ("Remove the proxy" and "Keep it"), or a notice with one (issue #196). It is an app
/// window rather than Windows' message box so that it follows Windows' Text size like every other window of the app. The button that changes
/// nothing has the keyboard, and Enter and Esc both press it, as in the message box it replaces; going ahead takes a click or Tab and Space.
/// </summary>
public partial class ConfirmWindow : Window
{
    /// <summary>The label of a notice's one button.</summary>
    internal const string OkLabel = "OK";

    /// <summary>Builds a question.</summary>
    /// <param name="text">The question, in plain words.</param>
    /// <param name="yes">What the button that goes ahead says it does.</param>
    /// <param name="no">What the button that changes nothing says.</param>
    public ConfirmWindow(string text, string yes, string no)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(yes);
        ArgumentException.ThrowIfNullOrWhiteSpace(no);
        InitializeComponent();
        AText.Text = text;
        AYes.Content = yes;
        ANo.Content = no;
        AutomationProperties.SetName(AYes, yes);
        AutomationProperties.SetName(ANo, no);
        AutomationProperties.SetHelpText(AYes, "Goes ahead, as the question says.");
        AutomationProperties.SetHelpText(ANo, "Changes nothing.");
        AutomationProperties.SetName(this, Title);
        ScrollAccess.FitToScreen(this);
        ScrollAccess.KeyboardReachable(AScroll, "The question, scrolling text");
        AYes.Click += (_, _) => Choose();
    }

    /// <summary>True once the person chose the button that goes ahead (also when the window was not shown as a dialog, as in a test).</summary>
    internal bool Chosen { get; private set; }

    /// <summary>A notice has one button, which closes it.</summary>
    internal bool IsNotice { get; private init; }

    /// <summary>Builds a notice: a sentence and one button that closes it.</summary>
    /// <param name="text">What to tell the person.</param>
    internal static ConfirmWindow Notice(string text)
    {
        ConfirmWindow w = new(text, OkLabel, OkLabel) { IsNotice = true };
        w.AYes.Visibility = Visibility.Collapsed;
        AutomationProperties.SetHelpText(w.ANo, "Closes this message.");
        return w;
    }

    /// <summary>Asks the question and returns whether the person chose to go ahead. Closing it any other way is no.</summary>
    /// <param name="owner">The window it belongs to, or null (it is then centred on the screen).</param>
    /// <param name="text">The question.</param>
    /// <param name="yes">What the button that goes ahead says.</param>
    /// <param name="no">What the button that changes nothing says.</param>
    internal static bool Ask(Window? owner, string text, string yes, string no)
    {
        ConfirmWindow w = new(text, yes, no) { Owner = owner is { IsVisible: true } ? owner : null };
        _ = w.ShowDialog();
        return w.Chosen;
    }

    /// <summary>Tells the person something, with one button to close it.</summary>
    /// <param name="owner">The window it belongs to, or null.</param>
    /// <param name="text">What to tell them.</param>
    internal static void Tell(Window? owner, string text)
    {
        ConfirmWindow w = Notice(text);
        w.Owner = owner is { IsVisible: true } ? owner : null;
        _ = w.ShowDialog();
    }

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
