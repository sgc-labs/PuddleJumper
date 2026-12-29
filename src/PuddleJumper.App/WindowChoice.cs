// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// The theme, and whether the windows stay in front: Settings' "Window" section. Kept for the person, so saving needs no permission. A
/// choice put back to what a new PC has leaves no value behind.
/// </summary>
internal static class WindowChoice
{
    /// <summary>Holds a <see cref="ThemeChoice"/> by its number.</summary>
    internal const string ThemeName = SnowflakeOperations.ThemeName;

    /// <summary>At 1 the windows stay in front.</summary>
    internal const string OnTopName = SnowflakeOperations.KeepOnTopName;

    /// <summary>Null in the app.</summary>
    internal static Func<(ThemeChoice Theme, bool OnTop)>? TestRead { get; set; }

    /// <summary>Null in the app.</summary>
    internal static Action<string, int>? TestWrite { get; set; }

    /// <summary>As the app starts, before its first window is made.</summary>
    internal static void Apply()
    {
        (ThemeChoice theme, bool onTop) = Read();
        AppLook.UseTheme(theme);
        AppLook.KeepOnTop(onTop);
    }

    /// <summary>What a new PC has, where a choice was never made or cannot be read.</summary>
    internal static (ThemeChoice Theme, bool OnTop) Read()
    {
        if (TestRead is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.WindowChoice);
        return Read(Registry.CurrentUser);
    }

    internal static (ThemeChoice Theme, bool OnTop) Read(RegistryKey user)
    {
        ArgumentNullException.ThrowIfNull(user);
        try
        {
            using RegistryKey? key = user.OpenSubKey(SnowflakeOperations.PersonalKeyPath);
            ThemeChoice theme = key?.GetValue(ThemeName) switch { (int)ThemeChoice.Light => ThemeChoice.Light, (int)ThemeChoice.Dark => ThemeChoice.Dark, _ => ThemeChoice.SameAsWindows };
            return (theme, key?.GetValue(OnTopName) is 1);
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return (ThemeChoice.SameAsWindows, false);
        }
    }

    /// <summary>
    /// Changes every open window at once. Throws what the registry throws when Windows refuses, and then nothing changes on screen.
    /// </summary>
    internal static void WriteTheme(ThemeChoice theme)
    {
        Write(ThemeName, (int)theme);
        AppLook.UseTheme(theme);
    }

    /// <summary>Throws as <see cref="WriteTheme"/> does.</summary>
    internal static void WriteOnTop(bool on)
    {
        Write(OnTopName, on ? 1 : 0);
        AppLook.KeepOnTop(on);
    }

    private static void Write(string name, int value)
    {
        if (TestWrite is { } fake) { fake(name, value); return; }
        RealPc.Counts.Reached(RealPcSeam.WindowChoice);
        Write(Registry.CurrentUser, name, value);
    }

    /// <summary>A 0 takes the value away.</summary>
    internal static void Write(RegistryKey user, string name, int value)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (value != 0)
        {
            using RegistryKey made = user.CreateSubKey(SnowflakeOperations.PersonalKeyPath, writable: true);
            made.SetValue(name, value, RegistryValueKind.DWord);
            return;
        }
        using (RegistryKey? key = user.OpenSubKey(SnowflakeOperations.PersonalKeyPath, writable: true))
        {
            if (key is null) { return; }
            key.DeleteValue(name, throwOnMissingValue: false);
        }
        ReleaseChoice.TidyUp(user);
    }
}
