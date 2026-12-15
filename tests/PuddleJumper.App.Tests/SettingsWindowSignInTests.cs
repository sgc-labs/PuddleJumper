// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

// "Open Puddle Jumper when I sign in" is in Settings, not the tray menu (#95). It is the person's own Run entry, so Save writes it without asking Windows' permission; only the
// installed copy offers it (#68), and any other copy shows no such switch.
public sealed partial class SettingsWindowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheSignInSwitchShowsWhatWindowsHolds(bool on) => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), signIn: on);
        Assert.Equal(on, w.ASignIn.IsChecked == true);
        Assert.Equal(Visibility.Visible, w.ASignInCard.Visibility);
        Assert.Equal(Visibility.Visible, w.ASignInTitle.Visibility);
        Assert.Equal("Open Puddle Jumper when I sign in", w.ASignIn.Content);
        // on show whichever way it is set (#89): turning it off leaves sharing to start with Windows, as the help text says too
        Assert.Equal("Sharing starts with Windows either way.", w.ASignInNote.Text);
        Assert.Equal(Visibility.Visible, w.ASignInNote.Visibility);
        Assert.EndsWith(w.ASignInNote.Text, System.Windows.Automation.AutomationProperties.GetHelpText(w.ASignIn), StringComparison.Ordinal);
        Assert.False(w.HasUnsavedChanges);
        w.Close();
    });

    [Fact]
    public void ACopyThatIsNotTheInstalledOneHasNoSignInSwitch() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), signIn: null);
        Assert.Equal(Visibility.Collapsed, w.ASignInCard.Visibility);
        Assert.Equal(Visibility.Collapsed, w.ASignInTitle.Visibility);
        w.ASignIn.IsChecked = true;   // cannot be reached, but even so it is no change
        Assert.False(w.HasUnsavedChanges);
        w.Close();
    });

    [Fact]
    public void TheSignInSwitchChangedIsAChangeAndBackAgainIsNot() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), signIn: false);
        w.ASignIn.IsChecked = true;
        Assert.True(w.HasUnsavedChanges);
        w.ASignIn.IsChecked = false;
        Assert.False(w.HasUnsavedChanges);
        w.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveWritesTheSignInSwitchAloneWithoutTheHelperAndCloses(bool was) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, signIn: was);
        w.ASignIn.IsChecked = !was;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal([!was], p.SignInWrites);
        Assert.Empty(p.Saved);   // nothing for the helper: no permission question
        Assert.Empty(p.HelperRuns);
    });

    [Fact]
    public void SaveWritesTheSignInSwitchAndTheOtherChanges() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, signIn: false);
        w.ASignIn.IsChecked = true;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal([true], p.SignInWrites);
        Assert.Single(p.Saved);
    });

    [Fact]
    public void SaveWithTheSignInSwitchUnchangedNeverWritesIt() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, signIn: true);
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Empty(p.SignInWrites);
    });

    [Fact]
    public void WhenWindowsRefusesTheSignInSwitchSaveSaysSoAndStaysOpen() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { SignInThrows = new UnauthorizedAccessException() };
        SettingsWindow w = Make(p, signIn: false);
        w.ASignIn.IsChecked = true;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible));
        Assert.Equal(SettingsWindow.SignInRefused, w.AProblem.Text);
        Assert.False(p.Closed);
        Assert.Empty(p.Saved);   // nothing else saved either: the person sees the window as they left it
        Assert.True(w.HasUnsavedChanges);
        w.Close();
    });

    [Theory]
    [InlineData(true)]    // the person said no to Windows' permission question
    [InlineData(false)]   // the helper ran and did not finish
    public void ASaveThatDoesNotGoThroughPutsTheSignInChoiceBackSoNothingWasChanged(bool declined) => Sta.Run(() =>
    {
        // #118: "nothing was changed" is said, so the sign-in entry written first is written back as it was
        Sta.UseDispatcherContext();
        Probe p = new() { Declined = declined, SaveDone = false };
        SettingsWindow w = Make(p, signIn: false);
        w.ASignIn.IsChecked = true;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal([true, false], p.SignInWrites);   // saved, then put back: Windows holds what it held before
        Assert.False(p.Closed);
        Assert.True(w.ASignIn.IsChecked);               // the person's choice stays on show, unsaved, as every other edit does
        Assert.True(w.HasUnsavedChanges);
        if (declined) { Assert.Equal(SettingsWindow.PermissionNotGiven, w.AProblem.Text); }
        w.Close();
    });

    [Fact]
    public void WhenWindowsWillNotPutTheSignInChoiceBackTheWindowSaysThatIsWhatChanged() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Declined = true, SaveDone = false, SignInWritesBeforeRefusal = 1 };
        SettingsWindow w = Make(p, signIn: false);
        w.ASignIn.IsChecked = true;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal([true], p.SignInWrites);   // the one write that went through
        Assert.Equal(SettingsWindow.OnlySignInChanged, w.AProblem.Text);
        Assert.DoesNotContain("nothing was changed", w.AProblem.Text, StringComparison.OrdinalIgnoreCase);
        Assert.InRange(w.AProblem.Text.Split(' ').Length, 1, 8);
        w.Close();
    });
}
