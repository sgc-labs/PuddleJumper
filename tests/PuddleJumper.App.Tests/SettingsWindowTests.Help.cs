// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

// Why a control is off, said by a control the keyboard comes to: Tab passes over what is greyed out.
public sealed partial class SettingsWindowTests
{
    private static string Help(UIElement e) => (UIElementAutomationPeer.CreatePeerForElement(e) ?? throw new InvalidOperationException()).GetHelpText();

    [Fact]
    public void ABoxWithAWrongNumberSaysThatSaveIsOffAndWhatToType() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = SharingRead(Make(new Probe(), Now with { CapGB = 100 }, speed: 8));
        Looks.ShowOutOfSight(w);
        w.ALimitPeople.IsChecked = true;
        foreach ((TextBox box, string wrong, string type) in new[]
        {
            (w.APeople, "500", "Type a number from 1 to 200."), (w.AGB, "0", "Type a number from 1 to 999999."), (w.ADay, "31", "Type a day from 1 to 28."), (w.ASpeed, "0", "Type a number from 1 to 10000."),
        })
        {
            string right = box.Text, before = Help(box);
            box.Text = wrong;
            Assert.False(w.ASave.IsEnabled);
            Assert.Equal("You cannot save yet. " + type, Help(box));
            box.Text = right;
            Assert.True(w.ASave.IsEnabled);
            Assert.Equal(before, Help(box));
        }
        w.Close();
    });

    [Fact]
    public void WhereAStandardAccountsKeyboardStartsTheReasonIsSaid() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.Equal(string.Empty, Help(w.ATheme));
        w.ForStandardAccount();
        Looks.ShowOutOfSight(w);
        Assert.Same(w.ATheme, Looks.Focused(w));
        Assert.Equal(string.Join(" ", w.AStandardNote.Text.Split((char[])[(char)13, (char)10], StringSplitOptions.RemoveEmptyEntries)), Help(w.ATheme));
        Assert.Equal(string.Empty, Help(w.AKeepLogs));   // it has no button that deletes logs
        w.Close();
    });

    [Fact]
    public void KeepLogsSaysWhyDeleteLogsIsOff() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Looks.ShowOutOfSight(w);
        w.AKeepLogs.IsChecked = true;
        Assert.False(w.ADeleteLogs.IsEnabled);
        Assert.Equal(w.ADeleteLogsNote.Text, Help(w.AKeepLogs));
        w.AKeepLogs.IsChecked = false;
        Assert.True(w.ADeleteLogs.IsEnabled);
        Assert.Equal(string.Empty, Help(w.AKeepLogs));
        w.Close();
    });
}
