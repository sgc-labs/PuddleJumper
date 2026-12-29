// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.Runtime.CompilerServices;
using PuddleJumper.Core;
using Sgc.Core;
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
        // nor on how this PC writes numbers and dates ("4.6 MB", "13 Nov 2026"): a test of another country's way sets it for itself
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        LibraryNames.Give();   // the library's sentences name the app, and its speed limit, as the programs' start does
        TextScale.Reader = () => 100;
        ScrollAccess.TestScreenOf = ScreenLimits.ScreenOf;   // the screen a window out of sight is on, and, with SGC_EMULATE_SMALL_SCREEN=1, the runner's (Sgc.TestSupport's ScreenLimits)
        ScreenLimits.MadeUpScreenInUse = () => ScrollAccess.MadeUpWorkAreaInUse;   // a window on a made-up screen can be as big as it
        BrandTheme.Reader = () => BrandMode.Light;   // and never on its theme: a window is drawn in the light set unless the test says otherwise
        Sgc.Shell.Design.BrandMotion.SessionReader = () => new(false, false);   // nor on whether it is locked or disconnected (tests run while nobody is at the PC)
        MotionPreference.HoldStill();   // nor on its animation setting: every change lands at once in its final state, and a test of motion asks for it (MotionPreference.Force)
        BatteryPresence.Reader = () => true;   // nor on whether it has a battery: "Pause on battery" is there unless the test says the PC has none
        SharingProgramReader.TestReader = _ => Task.FromResult(SharingProgramState.UpToDate);   // nor on the sharing program installed here: nothing to put right first, unless the test sets ReadSharingProgram
        // nor on whether this PC shares (PuddleJumper#1): the proxy does not answer, and the question to Windows about its service is still out, as a
        // window sees in its first moments on a PC that never set it up; a test that needs a state sets Probe or Read itself
        MainWindow.TestRead = _ => Task.FromResult<SnowflakeReading?>(null);
        MainWindow.TestProbe = async cancel => { await Task.Delay(Timeout.Infinite, cancel); return ControlResult.NotInstalled; };
        MainWindow.TestDetails = (_, _) => Task.FromResult(ServiceDetails.None);   // and nothing more is known of it: no stop on file, not switched off, not about to be started by Windows, open to this account
        // and not on the program file, the lists of countries, the service or the installer of the PC it runs on (PuddleJumper#1): each place a window asks the
        // PC something has a stand-in here, RealPcEndOfRun fails the run if any was reached for real, and a test that needs another answer sets the window's own
        ThisProgram.TestCheck = new NeverReplaced();
        MainWindow.TestReadCountsOn = () => false;
        MainWindow.TestRunAction = (_, _) => Task.FromResult(ControlResult.Done);
        SettingsWindow.TestReadCountries = (_, _) => Task.FromResult<GeoIpReport?>(null);
        SettingsWindow.ShowCountriesCard = true;   // the card is hidden in the app (#249); its tests look at it, and the tests of the shipped window turn it off for their own window
        SettingsWindow.TestStartUninstall = _ => UninstallStart.Failed;
        // the places that change this PC or wait on its screen: the helper is never started (a test that presses Start sharing or Save gets the answer of a person who said no to Windows' question),
        // nobody is signed in as anyone in particular, the installed copy is never started, and the settings file, the speed limit, the Tor services and the edition of Windows of this PC are not read
        RefusalFixes.TestRun = (_, _) => Task.FromResult(new ElevatedOutcome(new ElevatedResult(false, ElevatedRunner.CouldNotGoAhead, Undone: true), Declined: true));
        RealPc.TestUserSid = () => "S-1-5-21-1000-2000-3000-1001";
        UpdatedWhileOpen.TestOpenNew = () => { };
        MainWindow.TestReadSettings = () => null;
        MainWindow.TestReadSpeedMbit = () => 0;
        MainWindow.TestCheckTor = () => null;
        RealPc.TestHomeEdition = () => false;
        SignInStart.TestRead = () => false;
        SignInStart.TestWrite = _ => { };
        MainWindow.TestOpenDownloadPage = () => { };   // and no browser is opened
        MainWindow.TestOpenWindowsSecurity = () => true;   // nor Windows Security
        MainWindow.TestOpenPcSettings = _ => true;   // nor its Settings
        PageOpener.TestAway = opens => Task.FromResult(opens());   // answered at once; PageOpenerTests has the slow and the late answers
        ConnectionsWindow.TestCopyToClipboard = _ => true;   // nor the person's clipboard
        ReleaseCheck.TestUpdate = () => UpdateStandIn.Nothing(ReleaseCheck.Source);   // and the internet is never asked for the newest version, nor anything downloaded: nothing is found
        ReleaseChoice.TestRead = () => true;   // the person's choice to check is the one a new PC has, and is never written
        ReleaseChoice.TestWrite = _ => { };
        WindowChoice.TestRead = () => (Sgc.Shell.ThemeChoice.SameAsWindows, false);   // nor are the person's theme and "Keep on top": a new PC's, and never written
        WindowChoice.TestWrite = (_, _) => { };
        VersionSeen.TestRead = () => null;   // the last version started is never read or written: a new install
        VersionSeen.TestWrite = _ => { };
        Sta.Prepare = XamlWarmUp.Run;   // runs before the first test body (not here: this thread holds the module's start-up lock), with the Text size already fixed
    }
}

/// <summary>The program on disk is the one that is running: what every window a test builds answers when it asks whether an upgrade replaced it.</summary>
internal sealed class NeverReplaced : IProgramReplaced
{
    public Task<bool> HasBeenReplacedAsync() => Task.FromResult(false);
}

/// <summary>Tests that change the one process-wide Text size reader run alone, never beside a test that draws a window.</summary>
[CollectionDefinition("TextScale", DisableParallelization = true)]
public sealed class TextScaleSerial;
