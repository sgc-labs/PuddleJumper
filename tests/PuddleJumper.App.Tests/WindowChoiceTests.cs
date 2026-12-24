// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Shell;

namespace PuddleJumper.App.Tests;

/// <summary>The person's theme and "Keep on top of other windows": what is kept, where, and what an odd or unreadable value comes to. In a key of the test's own.</summary>
public sealed class WindowChoiceTests
{
    private static void InAKey(Action<RegistryKey> test)
    {
        string root = @"Software\PuddleJumperTest-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using RegistryKey user = Registry.CurrentUser.CreateSubKey(root, writable: true);
            test(user);
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(root, throwOnMissingSubKey: false); }
    }

    [Fact]
    public void ANewPcHasWindowsThemeAndPlainWindows() => InAKey(user => Assert.Equal((ThemeChoice.SameAsWindows, false), WindowChoice.Read(user)));

    [Fact]
    public void EachChoiceIsKeptAsANumberAndLeavesNothingOnceItIsAsOnANewPc() => InAKey(user =>
    {
        WindowChoice.Write(user, WindowChoice.ThemeName, (int)ThemeChoice.Dark);
        WindowChoice.Write(user, WindowChoice.OnTopName, 1);
        Assert.Equal((ThemeChoice.Dark, true), WindowChoice.Read(user));
        using (RegistryKey key = user.OpenSubKey(SnowflakeOperations.PersonalKeyPath)!)
        {
            Assert.Equal(["KeepOnTop", "Theme"], key.GetValueNames().Order(StringComparer.Ordinal));
            Assert.All(key.GetValueNames(), n => Assert.Equal(RegistryValueKind.DWord, key.GetValueKind(n)));
        }
        WindowChoice.Write(user, WindowChoice.ThemeName, (int)ThemeChoice.Light);
        Assert.Equal((ThemeChoice.Light, true), WindowChoice.Read(user));
        WindowChoice.Write(user, WindowChoice.ThemeName, (int)ThemeChoice.SameAsWindows);
        WindowChoice.Write(user, WindowChoice.OnTopName, 0);
        Assert.Equal((ThemeChoice.SameAsWindows, false), WindowChoice.Read(user));
        using RegistryKey software = user.OpenSubKey("Software")!;
        Assert.Empty(software.GetSubKeyNames());
        WindowChoice.Write(user, WindowChoice.OnTopName, 0);   // nothing there to take away
    });

    [Fact]
    public void AnOddValueCountsAsNeverChosen() => InAKey(user =>
    {
        using RegistryKey key = user.CreateSubKey(SnowflakeOperations.PersonalKeyPath, writable: true);
        foreach (object odd in new object[] { 3, -1, "2", new byte[] { 2 } })
        {
            key.SetValue(WindowChoice.ThemeName, odd);
            key.SetValue(WindowChoice.OnTopName, odd);
            Assert.Equal((ThemeChoice.SameAsWindows, false), WindowChoice.Read(user));
        }
    });

    /// <summary>Settings writes both choices; the app has to read them as it starts, and its main window has to follow the second.</summary>
    [Fact]
    public void TheAppStartsWithBothChoices() => Sta.Run(() =>
    {
        string start = System.IO.File.ReadAllText(Repo.File("src/PuddleJumper.App/App.xaml.cs"));
        int applied = start.IndexOf("WindowChoice.Apply()", StringComparison.Ordinal);
        Assert.True(applied > 0, "the app does not read the choices when it starts");
        Assert.True(applied < start.IndexOf("BrandTheme.FollowWhile(Resources)", StringComparison.Ordinal), "the first window would start in another theme");
        MainWindow w = new();
        Assert.True(AppLook.GetKeepsOnTop(w));   // the windows it owns come with it
        w.Close();
    });

    [Fact]
    public void AWriteThatWorksIsSeenAtOnce() => Sta.Run(() =>
    {
        Action<string, int>? before = WindowChoice.TestWrite;
        try
        {
            WindowChoice.TestWrite = (_, _) => { };
            WindowChoice.WriteTheme(ThemeChoice.Dark);
            WindowChoice.WriteOnTop(true);
            Assert.Equal((ThemeChoice.Dark, true), (AppLook.Theme, AppLook.OnTop));
        }
        finally
        {
            AppLook.UseTheme(ThemeChoice.SameAsWindows);
            AppLook.KeepOnTop(false);
            WindowChoice.TestWrite = before;
        }
    });

    /// <summary>The kept choice is written first and put to work after, so one that Windows refuses changes nothing on screen.</summary>
    [Fact]
    public void ARefusedWriteChangesNothingOnScreen() => Sta.Run(() =>
    {
        Action<string, int>? before = WindowChoice.TestWrite;
        try
        {
            WindowChoice.TestWrite = (_, _) => throw new UnauthorizedAccessException();
            Assert.Throws<UnauthorizedAccessException>(() => WindowChoice.WriteTheme(ThemeChoice.Dark));
            Assert.Throws<UnauthorizedAccessException>(() => WindowChoice.WriteOnTop(true));
            Assert.Equal((ThemeChoice.SameAsWindows, false), (AppLook.Theme, AppLook.OnTop));
        }
        finally { WindowChoice.TestWrite = before; }
    });
}
