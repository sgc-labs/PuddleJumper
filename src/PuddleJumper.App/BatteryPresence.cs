// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PuddleJumper.App;

/// <summary>
/// Whether Windows reports a battery in this PC (issue sgc-labs/Chappaai#253), so "Pause on battery" is shown only where it can matter: a desktop PC has none. It is a question of what is shown and said, never of what is
/// saved: hiding the choice leaves the setting as it is (a drive moved to a laptop still pauses on battery). A UPS that Windows reports as a battery counts as one, and pausing on it is right. Windows'
/// <c>GetSystemPowerStatus</c> says so in <c>BatteryFlag</c>: 128 is "no system battery" and 255 is "unknown"; the choice is hidden only for a clear "no battery", and shown when the answer is unknown or the call fails.
/// </summary>
internal static class BatteryPresence
{
    /// <summary>The <c>BatteryFlag</c> bit for "no system battery".</summary>
    internal const byte NoSystemBattery = 128;

    /// <summary>The <c>BatteryFlag</c> value for "status unknown".</summary>
    internal const byte StatusUnknown = 255;

    /// <summary>
    /// Whether the choice is shown, given what the call said. Shown when the call failed (nothing is hidden on a guess), when the answer is unknown (255, which has the no-battery bit set too) and
    /// whenever the "no system battery" bit is not set; hidden only when it is, alone or with bits that say nothing about a battery.
    /// </summary>
    /// <param name="callWorked">Whether <c>GetSystemPowerStatus</c> returned true.</param>
    /// <param name="batteryFlag">The <c>BatteryFlag</c> it gave.</param>
    internal static bool IsShown(bool callWorked, byte batteryFlag) =>
        !callWorked || batteryFlag == StatusUnknown || (batteryFlag & NoSystemBattery) == 0;

    /// <summary>For the tests: what answers instead of Windows (they must not depend on the PC they run on); null in the running app.</summary>
    internal static Func<bool>? Reader { get; set; }

    /// <summary>Whether Windows reports a battery, or could not say (true then); read each time, since a PC can gain or lose one.</summary>
    internal static bool Reported() => Reader is { } fake ? fake() : Read(AskWindows);

    /// <summary>
    /// Whether the choice is shown, by what <paramref name="ask"/> answers: Windows' own call in the running app (<see cref="AskWindows"/>); a test gives an answer, or a failure, in its place.
    /// A call that throws one of the errors of a native call counts as "could not say", so the choice is shown.
    /// </summary>
    /// <param name="ask">What asks Windows: whether the call worked, and the <c>BatteryFlag</c> it gave.</param>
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

    /// <summary>Windows' answer: whether <c>GetSystemPowerStatus</c> worked, and the <c>BatteryFlag</c> it filled in.</summary>
    internal static (bool Worked, byte BatteryFlag) AskWindows()
    {
        bool worked = NativeMethods.GetSystemPowerStatus(out SystemPowerStatus status);
        return (worked, status.BatteryFlag);
    }

    /// <summary>For the tests: answers as if Windows said there is (or is not) a battery, until the result is disposed.</summary>
    /// <param name="present">What to answer.</param>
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
