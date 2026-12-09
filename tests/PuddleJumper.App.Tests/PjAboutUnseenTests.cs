// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Reflection;
using Microsoft.Win32;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

/// <summary>
/// About's moving mark stops while nobody can see it (DESIGN_SYSTEM.md section 9.5): with the PC locked or its Remote Desktop gone as well as hidden or minimised, through
/// the family's one rule (<c>BrandMotion.IsSeen</c> and <c>WatchSeen</c>). The lock is process-wide, so these run alone (the serial collection), never beside a window that breathes.
/// </summary>
[Collection("TextScale")]
public sealed class PjAboutUnseenTests
{
    [Fact]
    public void TheMarkStopsWhileThePcIsLockedOrDisconnectedAndMovesAgainWhenItIsBack() => Sta.Run(() =>
    {
        PjAbout w = PjAboutWindowTests.Moving(() => false);
        try
        {
            w.Show();
            PuddleJumperMark m = w.Mark!;
            Assert.True(m.IsMoving);
            Switch(SessionSwitchReason.SessionLock);
            Assert.True(Sta.Until(() => !m.IsMoving), "the mark moves with the PC locked");
            Switch(SessionSwitchReason.SessionUnlock);
            Assert.True(Sta.Until(() => m.IsMoving), "the mark does not move again when the PC is unlocked");
            Switch(SessionSwitchReason.RemoteDisconnect);
            Assert.True(Sta.Until(() => !m.IsMoving), "the mark moves for a Remote Desktop that has gone");
            Switch(SessionSwitchReason.RemoteConnect);
            Assert.True(Sta.Until(() => m.IsMoving), "the mark does not move again when Remote Desktop is back");
        }
        finally
        {
            Switch(SessionSwitchReason.SessionUnlock);
            Switch(SessionSwitchReason.ConsoleConnect);
            w.Close();
        }
    });

    // what SystemEvents does when Windows sends WM_WTSSESSION_CHANGE (as the shared library's BrandMotionTests raise it)
    private static void Switch(SessionSwitchReason reason)
    {
        object key = typeof(SystemEvents).GetField("s_onSessionSwitchEvent", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;
        MethodInfo raise = typeof(SystemEvents).GetMethod("RaiseEvent", BindingFlags.NonPublic | BindingFlags.Static, [typeof(object), typeof(object[])])!;
        _ = raise.Invoke(null, [key, new object?[] { null, new SessionSwitchEventArgs(reason) }]);
    }
}
