// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Sgc.Core;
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
    public void AStandardAccountHearsWhyItsChoicesAreOffOnceAsSettingsOpens() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe());
        Assert.Equal(string.Empty, Help(w.ATheme));
        w.ForStandardAccount();
        List<UIElement> said = [];
        using IDisposable watch = Sgc.Shell.LiveRegion.Watch(said);
        Looks.ShowOutOfSight(w);
        Assert.Same(w.ATheme, Looks.Focused(w));
        Assert.Equal(string.Empty, Help(w.ATheme));   // it is not about the theme, which this account can change
        Assert.True(Sta.Until(() => said.Contains(w.AStandardNote)));
        _ = Assert.Single(said, e => e == w.AStandardNote);
        Assert.Equal(string.Empty, Help(w.AKeepLogs));   // it has no button that deletes logs
        w.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CloseIsOffWhileASaveIsUnderWayAndBackAfterOneThatFails(bool throws) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = SharingRead(Make(new Probe(), Now with { CapGB = 100 }, speed: 8));
        TaskCompletionSource<ElevatedOutcome> answer = new();
        w.RunSave = _ => answer.Task;
        Looks.ShowOutOfSight(w);
        w.AGB.Text = "200";
        Assert.True(w.AClose.IsEnabled);
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.IsBusy && !w.ASave.IsEnabled));
        Assert.False(w.AClose.IsEnabled);
        if (throws) { answer.SetException(new InvalidOperationException()); }
        else { answer.SetResult(new ElevatedOutcome(new ElevatedResult(false, "It did not work.", Undone: true), Declined: false)); }
        Assert.True(Sta.Until(() => !w.IsBusy));
        Assert.True(w.AClose.IsEnabled);
        w.Close();
    });

    /// <summary>The progress window still holds Settings, all of it off, when a save that failed is over: what can be used after that is not read from what is off then.</summary>
    [Fact]
    public void TheBoxesCanBeUsedAfterASaveThatFailed() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = SharingRead(Make(new Probe(), Now with { CapGB = 100 }, speed: 8));
        UIElement all = (UIElement)w.Content;
        w.RunSave = _ =>
        {
            all.IsEnabled = false;
            return Task.FromResult(new ElevatedOutcome(new ElevatedResult(false, "It did not work.", Undone: true), Declined: false));
        };
        Looks.ShowOutOfSight(w);
        System.Windows.Media.Brush[] Inks() => [w.AThemeLabel.Foreground, w.ADayLabel.Foreground, w.AGBUnit.Foreground, w.ASpeedUnit.Foreground];
        System.Windows.Media.Brush[] before = Inks();
        w.AGB.Text = "200";
        Click(w.ASave);
        Assert.True(Sta.Until(() => !w.IsBusy && w.AProblem.Visibility == Visibility.Visible));
        all.IsEnabled = true;
        Assert.True(w.ASpeed.IsEnabled);
        Assert.Equal(before, Inks());
        w.Close();
    });

    [Theory]
    [InlineData(100)]
    [InlineData(225)]
    public void WhatIsWrongWithTheDayStartsWhereItsLabelDoes(int text) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(text);
        SettingsWindow w = Make(new Probe(), Now with { CapGB = 100 });
        Looks.ShowOutOfSight(w);
        w.ADay.Text = "40";
        Looks.Settle(w);
        Assert.True(w.ADayErrorText.IsVisible);
        Assert.Equal(Looks.Placed(w.ADayLabel, w.AScroll).Left, Looks.Placed(w.ADayErrorMark, w.AScroll).Left, 0.5);
        w.Close();
    });

    [Fact]
    public void TheSameWrongNumberTypedAgainIsSaidAgain() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = Make(new Probe(), Now with { CapGB = 100 });
        Looks.ShowOutOfSight(w);
        List<UIElement> said = [];
        using (LiveRegion.Watch(said))
        {
            foreach (string typed in (ReadOnlySpan<string>)["0", "5", "0"]) { w.AGB.Text = typed; }
        }
        Assert.Equal(2, said.Count(e => e == w.AGBErrorText));
        w.Close();
    });

    /// <summary>Save looks first whether this copy was replaced; a number made wrong during that look is said, and the window does not close as if there were nothing to save.</summary>
    [Fact]
    public void ANumberMadeWrongWhileSaveLooksKeepsTheWindowOpen() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, Now with { CapGB = 100 });
        Looks.ShowOutOfSight(w);
        w.AGB.Text = "200";
        p.Version.Hold = new();
        Click(w.ASave);
        w.AGB.Text = string.Empty;
        p.Version.Hold.SetResult(false);
        Assert.True(Sta.Until(() => !w.IsBusy && Looks.Focused(w) == w.AGB));
        Assert.False(p.Closed);
        Assert.Empty(p.Saved);
        Assert.Equal(Visibility.Visible, w.AGBError.Visibility);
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
