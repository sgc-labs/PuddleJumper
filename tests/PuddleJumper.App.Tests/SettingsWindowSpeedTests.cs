// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Threading.Tasks;
using System.Windows;
using PuddleJumper.Core;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

// The sharing program holds the speed limit, on every edition of Windows, and an earlier one refuses a settings file with the line: so the switch works only
// with the program that comes with this version, says why while it does not, and Save then never sends a speed. Same probe as the rest of SettingsWindowTests.
public sealed partial class SettingsWindowTests
{
    /// <summary>Runs the look at the sharing program at once, which the window otherwise does as it opens; its answer is ready, so it is shown before this returns.</summary>
    private static SettingsWindow SharingRead(SettingsWindow w)
    {
        Assert.True(w.CheckSharingAsync().IsCompletedSuccessfully, "the look at the sharing program did not finish at once");
        return w;
    }

    [Theory]
    [InlineData(SharingProgramState.UpToDate, true, "")]
    [InlineData(SharingProgramState.UpdateReady, false, SettingsWindow.MeteredFirstText)]
    [InlineData(SharingProgramState.NeedsRepair, false, SettingsWindow.MeteredFirstText)]
    [InlineData(SharingProgramState.Different, false, SettingsWindow.MeteredFirstText)]
    [InlineData(SharingProgramState.Unknown, false, SettingsWindow.MeteredUnavailableText)]
    public void TheSpeedLimitNeedsTheSharingProgramOfThisVersionAndSaysWhy(SharingProgramState state, bool usable, string note) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = Make(new Probe { Sharing = state }, speed: 8);
        Looks.ShowOutOfSight(w);
        Assert.True(Sta.Until(() => w.ALimitSpeed.IsEnabled == usable && w.ASpeedUnknown.Text == note));
        Assert.Equal(usable, w.ASpeed.IsEnabled);
        Assert.Same(w.FindResource(usable ? "Brand.TextSecondary" : "Brand.TextDisabled"), w.ASpeedUnit.Foreground);
        Assert.Equal(note.Length > 0, w.ASpeedUnknown.IsVisible);   // said on show, not only behind the "i"
        Assert.Equal(usable, w.ASpeedGuide.IsVisible);
        Assert.Equal(note.Length > 0 ? SettingsWindow.SpeedGuideText + " " + note : SettingsWindow.SpeedGuideText, HelpOf(w.ALimitSpeed));   // and to a screen reader that reaches the switch
        Assert.EndsWith(note, HelpOf(w.ASpeedInfo), StringComparison.Ordinal);   // Tab skips the greyed switch and lands on its "i"
        Assert.True(w.ALimitSpeed.IsChecked);   // the limit in force is shown either way
        Assert.Equal("8", w.ASpeed.Text);
        Assert.False(w.HasUnsavedChanges);
        w.Close();
    });

    [Fact]
    public void TheSpeedLimitIsOffUntilTheSharingProgramIsRead() => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        SettingsWindow w = Make(new Probe(), speed: 8);
        TaskCompletionSource<SharingProgramState> look = new();
        w.ReadSharingProgram = _ => look.Task;
        Looks.ShowOutOfSight(w);
        Assert.False(w.ALimitSpeed.IsEnabled);
        Assert.False(w.ASpeed.IsEnabled);
        Assert.False(w.ASpeedUnknown.IsVisible);   // nothing is known yet, so nothing is said
        look.SetResult(SharingProgramState.UpToDate);
        Assert.True(Sta.Until(() => w.ALimitSpeed.IsEnabled && w.ASpeed.IsEnabled));
        w.Close();
    });

    [Theory]
    [InlineData(SharingProgramState.UpdateReady, 8)]
    [InlineData(SharingProgramState.UpdateReady, 0)]
    [InlineData(SharingProgramState.Unknown, 8)]
    public void ASaveWithAnotherSharingProgramNeverSendsASpeed(SharingProgramState state, int speed) => Sta.Run(() =>
    {
        Sta.UseDispatcherContext();
        Probe p = new() { Sharing = state };
        SettingsWindow w = SharingRead(Make(p, speed: speed));
        w.ALimitSpeed.IsChecked = speed == 0;   // whatever reaches the greyed switch and its box, they go back to what is in force
        w.ASpeed.Text = "3";
        w.ALimitSpeed.IsChecked = true;
        Assert.Equal(speed > 0, w.ALimitSpeed.IsChecked);
        w.APeople.Text = "20";
        Click(w.ASave);
        Assert.True(Sta.Until(() => p.Closed));
        Assert.False(p.Saved.Single().ContainsKey("rateMbit"));
    });

    [Fact]
    public void NothingAboutTheSpeedLimitNamesAWindowsEdition() => Sta.Run(() =>
    {
        SettingsWindow w = SharingRead(Make(new Probe(), speed: 8));
        Assert.True(w.ALimitSpeed.IsChecked);
        Assert.True(w.ALimitSpeed.IsEnabled);
        Assert.Equal(Visibility.Collapsed, w.ASpeedUnknown.Visibility);
        Assert.DoesNotContain("Windows", HelpOf(w.ALimitSpeed) + HelpOf(w.ASpeedInfo) + w.ASpeedNote.Text, StringComparison.Ordinal);
        w.Close();
    });
}
