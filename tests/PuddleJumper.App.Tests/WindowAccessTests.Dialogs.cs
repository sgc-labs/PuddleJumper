// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;

namespace PuddleJumper.App.Tests;

public sealed partial class WindowAccessTests
{
    [Fact]
    public void TheProgressWindowClosesOnlyOnceItEnds() => Sta.Run(() =>
    {
        ProgressWindow w = new();
        Looks.ShowOutOfSight(w);
        bool closed = false;
        w.Closed += (_, _) => closed = true;
        Assert.False(w.AClose.IsVisible);
        Looks.Type(w, Looks.Esc);                                      // while the helper works there is nothing to close it
        Looks.Type(w, Looks.Enter);
        Assert.False(closed);
        w.End(new ElevatedResult(true, null, Undone: false));
        Assert.Same(w.AClose, Looks.Focused(w));                       // the run ended: the keyboard is on Close
        Looks.Type(w, Looks.Enter);
        Assert.True(closed);
        ProgressWindow again = new();
        Looks.ShowOutOfSight(again);
        again.End(new ElevatedResult(false, "It did not work.", Undone: true));
        bool closedAgain = false;
        again.Closed += (_, _) => closedAgain = true;
        Looks.Type(again, Looks.Esc);
        Assert.True(closedAgain);
    });

    [Fact]
    public void TheProgressWindowAnnouncesOnlyNewSentences() => Sta.Run(() =>
    {
        ProgressWindow w = new();
        List<UIElement> said = [];
        using IDisposable watch = LiveRegion.Watch(said);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => said.Count > 0));   // as it opens it says what it is doing, once
        said.Clear();
        w.Step(new ElevatedProgress(1, 4, "Making the proxy's folder"));
        Assert.Empty(said);                                                // not open yet: nobody would hear it
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => said.Count > 0), "what the window opens on was not said");
        Assert.Same(w.ASay, Assert.Single(said));
        w.Step(new ElevatedProgress(1, 4, "Making the proxy's folder"));   // the same again: nothing new to say
        Assert.Single(said);
        w.Step(new ElevatedProgress(2, 4, "Installing the proxy"));
        Assert.Equal(2, said.Count);
        w.End(new ElevatedResult(true, null, Undone: false));
        Assert.Equal(3, said.Count);                                       // the end is told once, by the statement (it is on show, and is what a screen reader finds)
        Assert.Same(w.AHero, said[2]);                                      // the sentence, hidden then, is set without a word, for what reads the window's text
        Assert.Equal("Done.", w.ASay.Text);
        Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(w.ASay));
        w.Close();
    });
}
