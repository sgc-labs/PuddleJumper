// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class DisclosureOneNameTests
{
    [Fact]
    public void IsItSafeForMeInAboutIsOneButton() => Sta.Run(() =>
    {
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        ShowAndOpenAndClose(w, w.ASafe, "Is it safe for me", w.ALegalFaq);
    });

    private static void ShowAndOpenAndClose(Window w, DisclosureHeader heading, string name, params Button[] inside)
    {
        Looks.ShowOutOfSight(w);
        Looks.Settle(w);
        Assert.True(heading.IsVisible, name + " is not on show, so there is nothing to read");

        // what a screen reader walks: one element of that name, and it is the button
        List<AutomationPeer> view = Looks.ControlView(w);
        AutomationPeer one = Assert.Single(view, p => p.GetName() == name);
        Assert.Equal(AutomationControlType.Button, one.GetAutomationControlType());
        Assert.True(one.IsKeyboardFocusable());
        IExpandCollapseProvider provider = Assert.IsAssignableFrom<IExpandCollapseProvider>(one.GetPattern(PatternInterface.ExpandCollapse));   // it still says opened or closed
        Assert.Equal(ExpandCollapseState.Collapsed, provider.ExpandCollapseState);

        // and nothing else of that name that the keyboard could be on, in the whole tree, hidden parts included
        Assert.Single(Looks.RawView(w), p => p.GetName() == name && p.IsKeyboardFocusable());
        Assert.DoesNotContain(view, p => p.GetName() == name && p.GetAutomationControlType() == AutomationControlType.Group);

        // one stop for the keyboard: the heading, and nothing of what is closed
        List<IInputElement> stops = Looks.TabStops(w);
        Assert.Contains(heading, stops);
        Assert.DoesNotContain(stops, inside.Contains);

        // opening it from the reader's side opens it, and the text that opens is a control of its own, not the name again
        provider.Expand();
        Looks.Settle(w);
        Assert.True(heading.IsChecked);
        Assert.Equal(ExpandCollapseState.Expanded, provider.ExpandCollapseState);
        Assert.Single(Looks.ControlView(w), p => p.GetName() == name);
        Assert.Equal(inside, Looks.TabStops(w).Except(stops));   // only the buttons that opened with it
        provider.Collapse();
        Assert.False(heading.IsChecked);
        w.Close();
    }
}
