// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Automation;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

// "Check for new versions" (#111) is in Settings' Privacy card, on unless the person turns it off. It is the person's own choice, kept in their part of the
// registry, so Save writes it without asking Windows' permission, as it does "Open Puddle Jumper when I sign in".
public sealed partial class SettingsWindowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheReleasesSwitchShowsTheChoiceKept(bool on) => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), checkReleases: on);
        Assert.Equal(on, w.ACheckReleases.IsChecked == true);
        Assert.Equal("Check for new versions", w.ACheckReleases.Content);
        Assert.Equal(Visibility.Visible, w.ACheckReleases.Visibility);
        Assert.Equal(SettingsWindow.ReleasesNoteText, w.AReleasesNote.Text);
        Assert.Equal("About checking for new versions", AutomationProperties.GetName(w.AReleasesInfo));
        Assert.False(w.HasUnsavedChanges);
        w.Close();
    });

    [Fact]
    public void TheReleasesNoteSaysWhatIsAskedOfWhomAndThatNothingIsDownloaded()
    {
        string note = SettingsWindow.ReleasesNoteText;
        Assert.Contains("after it starts, then about once a day while it runs", note, StringComparison.Ordinal);
        Assert.Contains("GitHub", note, StringComparison.Ordinal);
        Assert.Contains("internet address", note, StringComparison.Ordinal);
        Assert.Contains("Nothing is downloaded or installed.", note, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReleasesSwitchChangedIsAChangeAndBackAgainIsNot() => Sta.Run(() =>
    {
        SettingsWindow w = Make(new Probe(), checkReleases: true);
        w.ACheckReleases.IsChecked = false;
        Assert.True(w.HasUnsavedChanges);
        w.ACheckReleases.IsChecked = true;
        Assert.False(w.HasUnsavedChanges);
        w.Close();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SaveWritesTheReleasesSwitchAloneWithoutTheHelperAndCloses(bool was) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, checkReleases: was);
        w.ACheckReleases.IsChecked = !was;
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Equal([!was], p.ReleaseWrites);
        Assert.Empty(p.SignInWrites);
        Assert.Empty(p.Saved);   // nothing for the helper: no permission question
        Assert.Empty(p.HelperRuns);
    });

    [Fact]
    public void SaveWithTheReleasesSwitchUnchangedNeverWritesIt() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new();
        SettingsWindow w = Make(p, checkReleases: true);
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.Empty(p.ReleaseWrites);
    });

    [Fact]
    public void WhenWindowsRefusesTheReleasesSwitchSaveSaysSoPutsTheSignInBackAndStaysOpen() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { ReleasesThrows = new UnauthorizedAccessException() };
        SettingsWindow w = Make(p, signIn: false, checkReleases: true);
        w.ASignIn.IsChecked = true;
        w.ACheckReleases.IsChecked = false;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible));
        Assert.Equal(SettingsWindow.SignInRefused, w.AProblem.Text);
        Assert.Equal([true, false], p.SignInWrites);   // written, then put back as it was
        Assert.False(p.Closed);
        Assert.Empty(p.Saved);
        Assert.True(w.HasUnsavedChanges);
        w.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASaveThatDoesNotGoThroughPutsTheReleasesChoiceBack(bool declined) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Declined = declined, SaveDone = false };
        SettingsWindow w = Make(p, checkReleases: true);
        w.ACheckReleases.IsChecked = false;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal([false, true], p.ReleaseWrites);
        Assert.False(p.Closed);
        Assert.False(w.ACheckReleases.IsChecked);   // the person's choice stays on show, unsaved
        Assert.True(w.HasUnsavedChanges);
        w.Close();
    });

    [Fact]
    public void WhenWindowsWillNotPutEitherChoiceBackTheWindowSaysBothChanged() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Declined = true, SaveDone = false, SignInWritesBeforeRefusal = 1, ReleaseWritesBeforeRefusal = 1 };
        SettingsWindow w = Make(p, signIn: false, checkReleases: true);
        w.ASignIn.IsChecked = true;
        w.ACheckReleases.IsChecked = false;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal(SettingsWindow.OnlyBothChanged, w.AProblem.Text);
        w.Close();
    });

    [Fact]
    public void WhenWindowsWillNotPutTheReleasesChoiceBackTheWindowSaysThatIsWhatChanged() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Declined = true, SaveDone = false, ReleaseWritesBeforeRefusal = 1 };
        SettingsWindow w = Make(p, checkReleases: true);
        w.ACheckReleases.IsChecked = false;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Equal(SettingsWindow.OnlyReleasesChanged, w.AProblem.Text);
        Assert.InRange(w.AProblem.Text.Split(' ').Length, 1, 8);
        w.Close();
    });

    [Fact]
    public void WhenPuttingBackFailsUnexpectedlyTheWindowNamesOnlyTheChoiceStillChanged() => Sta.Run(() =>
    {
        // the save throws, and putting the choice back throws something no one expected: only the choice that was written, and is still as saved, is named
        Sta.UseDispatcherContext();
        Probe p = new() { SaveThrows = new InvalidOperationException(), ReleaseWritesBeforeRefusal = 1, ReleaseRefusal = new NotSupportedException() };
        SettingsWindow w = Make(p, signIn: false, checkReleases: true);
        w.ACheckReleases.IsChecked = false;
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => w.AProblem.Visibility == Visibility.Visible && w.ASave.IsEnabled));
        Assert.Empty(p.SignInWrites);
        Assert.Equal([false], p.ReleaseWrites);
        Assert.Equal(SettingsWindow.OnlyReleasesChanged, w.AProblem.Text);
        w.Close();
    });

    [Fact]
    public void OnlyOwnChoicesChangedNamesExactlyWhatWindowsWouldNotPutBack()
    {
        Assert.Equal(SettingsWindow.OnlyBothChanged, SettingsWindow.OnlyOwnChoicesChanged(signIn: true, releases: true));
        Assert.Equal(SettingsWindow.OnlySignInChanged, SettingsWindow.OnlyOwnChoicesChanged(signIn: true, releases: false));
        Assert.Equal(SettingsWindow.OnlyReleasesChanged, SettingsWindow.OnlyOwnChoicesChanged(signIn: false, releases: true));
        Assert.Null(SettingsWindow.OnlyOwnChoicesChanged(signIn: false, releases: false));
    }
}
