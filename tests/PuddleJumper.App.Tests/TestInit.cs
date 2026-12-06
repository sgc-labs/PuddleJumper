// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.CompilerServices;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Sgc.TestSupport;

namespace PuddleJumper.App.Tests;

/// <summary>Before any test: the tests never depend on this PC's Windows settings.</summary>
internal static class TestInit
{
    /// <summary>
    /// Windows' Text size is what the person set on the PC the tests run on, so a test that draws a window would draw it at 150% there and
    /// expect 100%. Every test starts at 100%; a test of the setting says otherwise (<c>TextScale.Force</c>, or the serial "TextScale" collection).
    /// </summary>
    [ModuleInitializer]
    internal static void Init()
    {
        TextScale.Reader = () => 100;
        ScrollAccess.TestScreenOf = ScreenLimits.ScreenOf;   // the screen a window out of sight is on, and, with SGC_EMULATE_SMALL_SCREEN=1, the runner's (Sgc.TestSupport's ScreenLimits)
        ScreenLimits.MadeUpScreenInUse = () => ScrollAccess.MadeUpWorkAreaInUse;   // a window on a made-up screen can be as big as it
        BrandTheme.Reader = () => BrandMode.Light;   // and never on its theme: a window is drawn in the light set unless the test says otherwise
        BatteryPresence.Reader = () => true;   // nor on whether it has a battery: "Pause on battery" is there unless the test says the PC has none
        SharingProgramReader.TestReader = _ => Task.FromResult(SharingProgramState.UpToDate);   // nor on the sharing program installed here: no update card, no line about it, unless the test sets ReadSharingProgram
        // nor on whether this PC shares (PuddleJumper#1): the proxy does not answer, and the question to Windows about its service is still out, as a
        // window sees in its first moments on a PC that never set it up; a test that needs a state sets Probe or Read itself
        MainWindow.TestRead = _ => Task.FromResult<SnowflakeReading?>(null);
        MainWindow.TestProbe = async cancel => { await Task.Delay(Timeout.Infinite, cancel); return ControlResult.NotInstalled; };
        Sta.Prepare = XamlWarmUp.Run;   // runs before the first test body (not here: this thread holds the module's start-up lock), with the Text size already fixed
    }
}

/// <summary>Tests that change the one process-wide Text size reader run alone, never beside a test that draws a window.</summary>
[CollectionDefinition("TextScale", DisableParallelization = true)]
public sealed class TextScaleSerial;
