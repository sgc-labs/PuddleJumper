// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

// Setting sharing up turns "Start when I sign in" on (#158), so the app is in the tray after a restart. A copy that does not offer the choice, a person for whom it is
// already on, and Windows refusing the write all leave it as it was.
public sealed class SignInStartTests
{
    [Fact]
    public void SettingUpTurnsItOnWhenItIsOff()
    {
        List<bool> written = [];
        Assert.True(SignInStart.TurnOnAfterSetUp(() => false, written.Add));
        Assert.Equal([true], written);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void ItIsLeftAloneWhenAlreadyOnOrNotOffered(bool? state)
    {
        List<bool> written = [];
        Assert.False(SignInStart.TurnOnAfterSetUp(() => state, written.Add));
        Assert.Empty(written);
    }

    [Fact]
    public void WindowsRefusingTheWriteIsNotAnError()
    {
        Assert.False(SignInStart.TurnOnAfterSetUp(() => false, _ => throw new UnauthorizedAccessException()));
        Assert.False(SignInStart.TurnOnAfterSetUp(() => false, _ => throw new IOException()));
        Assert.False(SignInStart.TurnOnAfterSetUp(() => false, _ => throw new System.Security.SecurityException()));
    }

    [Fact]
    public void OnlyASetUpThatWorkedTurnsItOn()
    {
        string main = File.ReadAllText(Repo.File("src/PuddleJumper.App/MainWindow.xaml.cs"));
        int turnOn = main.IndexOf("SignInStart.TurnOnAfterSetUp()", StringComparison.Ordinal);
        Assert.True(turnOn > 0, "Set up no longer turns Start when I sign in on");
        Assert.Equal(1, main.Split("SignInStart.TurnOnAfterSetUp()").Length - 1);
        int done = main.LastIndexOf("if (outcome.Result.Done)", turnOn, StringComparison.Ordinal);
        int setUp = main.LastIndexOf("RunSetUp(_closed)", turnOn, StringComparison.Ordinal);
        Assert.True(done > setUp && setUp > 0, "Only a set-up that worked turns it on");
        Assert.True(main.IndexOf("NoteHowItEnded(outcome);", done, StringComparison.Ordinal) > turnOn, "It is turned on inside Set up's done branch");
    }
}
