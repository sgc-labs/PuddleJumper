// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PuddleJumper.App;

/// <summary>
/// "Pause on battery" is shown only where Windows reports a battery. Hiding it leaves the saved setting as it is, so a drive moved to a
/// laptop still pauses. A UPS reported as a battery counts, and pausing on it is right.
/// </summary>
internal static class BatteryPresence
{
    /// <summary>A bit of <c>GetSystemPowerStatus</c>'s <c>BatteryFlag</c>.</summary>
    internal const byte NoSystemBattery = 128;

    /// <summary>The whole value of <c>BatteryFlag</c> when Windows does not know.</summary>
    internal const byte StatusUnknown = 255;

    /// <summary>The unknown value has the "no system battery" bit set too, and is shown.</summary>
    internal static bool IsShown(bool callWorked, byte batteryFlag) =>
        !callWorked || batteryFlag == StatusUnknown || (batteryFlag & NoSystemBattery) == 0;

    /// <summary>Null in the app. A test must not depend on the PC it runs on.</summary>
    internal static Func<bool>? Reader { get; set; }

    /// <summary>True when Windows could not say. Read each time, since a PC can gain or lose a battery.</summary>
    internal static bool Reported() => Reader is { } fake ? fake() : Read(AskWindows);

    /// <summary>True when the call itself fails.</summary>
    internal static bool Read(Func<(bool Worked, byte BatteryFlag)> ask)
    {
        ArgumentNullException.ThrowIfNull(ask);
        try
        {
            (bool worked, byte flag) = ask();
            return IsShown(worked, flag);
        }
        catch (Exception e) when (e is Win32Exception or DllNotFoundException or EntryPointNotFoundException or MarshalDirectiveException)
        {
            return true;   // not sure is not "no battery"
        }
    }

    internal static (bool Worked, byte BatteryFlag) AskWindows()
    {
        bool worked = NativeMethods.GetSystemPowerStatus(out SystemPowerStatus status);
        return (worked, status.BatteryFlag);
    }

    /// <summary>For the tests: Windows' answer until the result is disposed.</summary>
    internal static IDisposable Force(bool present)
    {
        Func<bool>? before = Reader;
        Reader = () => present;
        return new Undo(() => Reader = before);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemPowerStatus
    {
        public byte AcLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public uint BatteryLifeTime;
        public uint BatteryFullLifeTime;
    }

    private static class NativeMethods
    {
        [DllImport("kernel32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetSystemPowerStatus(out SystemPowerStatus status);
    }
}
