// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Microsoft.Win32;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

// Setting sharing up turns "Open Puddle Jumper when I sign in to Windows" on, so the app is in the tray after a restart. A copy that does not offer the choice, a person for whom it is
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
    public void OnceTurnedOffSetUpLeavesItOff()
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(root, writable: true);
            Assert.False(SignInStart.Refused(user));   // never chosen: Set up may turn it on

            List<bool> entry = [];
            SignInStart.Write(user, on: false, entry.Add, was: true);
            Assert.True(SignInStart.Refused(user));
            SignInStart.Write(user, on: true, entry.Add, was: false);
            Assert.False(SignInStart.Refused(user));
            Assert.Equal([false, true], entry);
            using RegistryKey? key = user.OpenSubKey(ReleaseChoice.KeyPath);
            Assert.NotNull(key);
            Assert.Equal(1, key.GetValue(SignInStart.ValueName));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    [Theory]
    [InlineData(3, true)]    // what Windows writes when the person switches it off in Startup apps
    [InlineData(2, false)]   // and when they switch it on
    public void SwitchedOffInWindowsStartupAppsSetUpLeavesItOff(byte flag, bool refused)
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(root, writable: true);
            using (RegistryKey approved = user.CreateSubKey(Sgc.Core.StartWithWindows.ApprovedKeyPath, writable: true))
            {
                approved.SetValue(PuddleJumper.Core.SnowflakeOperations.StartEntryName, new byte[] { flag, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
            }
            Assert.Equal(refused, SignInStart.Refused(user));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void AChoiceWindowsDidNotTakeIsNotKept()
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(root, writable: true);
            Assert.Throws<UnauthorizedAccessException>(() => SignInStart.Write(user, on: false, _ => throw new UnauthorizedAccessException(), was: true));
            using RegistryKey? key = user.OpenSubKey(ReleaseChoice.KeyPath);
            Assert.Null(key);
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]   // it was so already: nothing to put back
    public void WhenTheChoiceCannotBeKeptTheEntryIsPutBack(bool on, bool was)
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using (Registry.CurrentUser.CreateSubKey(root, writable: true)) { }
            using RegistryKey user = Registry.CurrentUser.OpenSubKey(root)!;   // opened to read only: the choice cannot be written
            List<bool> entry = [];
            Assert.Throws<UnauthorizedAccessException>(() => SignInStart.Write(user, on, entry.Add, was));
            Assert.Equal(was == on ? [on] : [on, was], entry);

            // an entry that cannot be put back either: the first refusal is still the one told
            int calls = 0;
            Assert.Throws<UnauthorizedAccessException>(() => SignInStart.Write(user, on, _ => { if (++calls == 2) { throw new IOException(); } }, was));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void SetupsArgumentsAskForAChoiceAndOffWins()
    {
        Assert.Null(SignInStart.Asked([]));
        Assert.Null(SignInStart.Asked(["--tray", ReleaseChoice.OffArgument]));
        Assert.True(SignInStart.Asked([SignInStart.OnArgument]));
        Assert.False(SignInStart.Asked([SignInStart.OffArgument]));
        Assert.False(SignInStart.Asked([SignInStart.OnArgument, SignInStart.OffArgument]));
    }

    [Fact]
    public void OnlyASetUpThatWorkedTurnsItOn()
    {
        string main = File.ReadAllText(Repo.File("src/PuddleJumper.App/MainWindow.xaml.cs"));
        int turnOn = main.IndexOf("SignInStart.TurnOnAfterSetUp()", StringComparison.Ordinal);
        Assert.True(turnOn > 0, "Set up no longer turns Open Puddle Jumper when I sign in to Windows on");
        Assert.Equal(1, main.Split("SignInStart.TurnOnAfterSetUp()").Length - 1);
        int done = main.LastIndexOf("if (outcome.Result.Done)", turnOn, StringComparison.Ordinal);
        int setUp = main.LastIndexOf("RunSetUp(_closed)", turnOn, StringComparison.Ordinal);
        Assert.True(done > setUp && setUp > 0, "Only a set-up that worked turns it on");
        Assert.True(main.IndexOf("NoteHowItEnded(outcome);", done, StringComparison.Ordinal) > turnOn, "It is turned on inside Set up's done branch");
    }
}
