// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.TestSupport;
using PjWindow = PuddleJumper.App.MainWindow;

namespace PuddleJumper.App.Tests;

// Starting sharing for the first time turns "Open Puddle Jumper when I sign in to Windows" on, so the app is in the tray after a restart. A copy that does not offer the choice, a person for whom it is
// already on, and Windows refusing the write all leave it as it was.
public sealed class SignInStartTests
{
    [Fact]
    public void TheFirstStartTurnsItOnWhenItIsOff()
    {
        List<bool> written = [];
        Assert.True(SignInStart.TurnOnAfterFirstStart(() => false, written.Add));
        Assert.Equal([true], written);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public void ItIsLeftAloneWhenAlreadyOnOrNotOffered(bool? state)
    {
        List<bool> written = [];
        Assert.False(SignInStart.TurnOnAfterFirstStart(() => state, written.Add));
        Assert.Empty(written);
    }

    [Fact]
    public void WindowsRefusingTheWriteIsNotAnError()
    {
        Assert.False(SignInStart.TurnOnAfterFirstStart(() => false, _ => throw new UnauthorizedAccessException()));
        Assert.False(SignInStart.TurnOnAfterFirstStart(() => false, _ => throw new IOException()));
        Assert.False(SignInStart.TurnOnAfterFirstStart(() => false, _ => throw new System.Security.SecurityException()));
    }

    [Fact]
    public void OnceTurnedOffAStartLeavesItOff()
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(root, writable: true);
            Assert.False(SignInStart.Refused(user));   // never chosen: the first Start may turn it on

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
    public void SwitchedOffInWindowsStartupAppsAStartLeavesItOff(byte flag, bool refused)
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

    /// <summary>In the window and in the elevated run; whether it is the first is asked before the start is remembered.</summary>
    [Theory]
    [InlineData(false, ControlResult.Done, true)]
    [InlineData(false, ControlResult.Changing, true)]   // taken, and slow
    [InlineData(false, ControlResult.Refused, false)]
    [InlineData(true, ControlResult.Done, false)]
    public void OnlyAFirstStartWindowsTookTurnsItOn(bool startedBefore, ControlResult answer, bool turnsOn) => Sta.Run(() =>
    {
        Assert.Equal(turnsOn, TurnedOnByAStart(startedBefore, answer, SharingProgramState.UpToDate));
        Assert.Equal(turnsOn, TurnedOnByAStart(startedBefore, answer, SharingProgramState.NeedsRepair));
    });

    private static bool TurnedOnByAStart(bool startedBefore, ControlResult answer, SharingProgramState program)
    {
        Sta.UseDispatcherContext();
        bool started = startedBefore;
        List<bool> written = [];
        bool elevated = false;
        PjWindow w = new(new ProxyStatus { HasShared = () => true, HasStarted = () => started, RememberStarted = () => started = true })
        {
            Read = _ => Task.FromResult<SnowflakeReading?>(null),
            Probe = _ => Task.FromResult(ControlResult.NotRunning),
            Settle = TimeSpan.Zero,
            ReadSharingProgram = _ => Task.FromResult(program),
            AskYesNo = _ => true,
            RunAction = (_, _) => Task.FromResult(answer),
            RunPutRight = async (start, cancel) =>
            {
                elevated = true;
                _ = await start(cancel);
                return new ElevatedOutcome(new ElevatedResult(true, null, Undone: false), Declined: false);
            },
        };
        Action<bool>? before = SignInStart.TestWrite;
        SignInStart.TestWrite = written.Add;
        try
        {
            Task poll = w.PollAsync();
            Assert.True(Sta.Until(() => poll.IsCompleted));
            w.AAction.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.True(Sta.Until(() => !w.IsActing));
        }
        finally
        {
            SignInStart.TestWrite = before;
            w.Close();
        }
        Assert.Equal(program == SharingProgramState.NeedsRepair, elevated);
        return written is [true];
    }
}
