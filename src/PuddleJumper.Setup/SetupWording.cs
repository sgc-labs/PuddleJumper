// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PuddleJumper.App;
using Sgc.Core;
using Sgc.Setup;

namespace PuddleJumper.Setup;

/// <summary>
/// Every word the setup window shows: one statement per page, a short line (aim for eight words), the facts a person must see before installing up front, the rest behind Learn more.
/// PjSetupWordingTests checks that the words the app also says match the app's own.
/// More: docs/csharp-design-notes.md, "Setup window wording".
/// </summary>
internal static class SetupWording
{
    /// <summary>The app's program, from the 64-bit Program Files folder: where the MSI puts it (installer\Package.wxs) and what "Open Puddle Jumper" starts.</summary>
    internal const string ProgramPath = @"PuddleJumper\current\PuddleJumper.App.exe";

    /// <summary>Who connects, said on the first page in the words the main window uses before the first start.</summary>
    internal const string What = "People whose internet is censored will connect through this PC.";

    /// <summary>What those people see, and the answer to "can they reach my files?". Only as strong as the code: the sharing program just passes data to the Tor Project's Snowflake server and opens no files.</summary>
    internal const string NoFiles = "They can see this PC's internet address. They cannot reach your files through Puddle\u00A0Jumper.";

    /// <summary>Installing shares nothing: the last step gets sharing ready and leaves it stopped (SnowflakeInstall), and the app's Start sharing button starts it.</summary>
    internal const string NothingYet = "Nothing is shared until you press Start sharing.";

    // Shown under "Options" on a first install only, never on an update or repair, and never read or saved by a silent install.
    // Keys, values and arguments match the app's ReleaseChoice and SignInStart, which this program does not compile in.

    /// <summary>The app's "Check for new versions" setting, on unless turned off. The line says what the check sends and to whom (PRIVACY.md).</summary>
    internal static SetupChoice NewVersions { get; } = new()
    {
        Label = "Check for new versions",
        Line = "GitHub sees your internet address at each check.",
        Key = @"Software\SGC Labs\Puddle Jumper",
        Value = "CheckForNewVersions",
        OnArguments = "--check-for-new-versions=on",
        OffArguments = "--check-for-new-versions=off",
        NotSaved = "In Settings, choose whether it checks for new versions.",
    };

    /// <summary>
    /// The app's "Open Puddle Jumper when I sign in to Windows" setting, on unless turned off. The app writes the Run entry itself.
    /// Once turned off, the first Start sharing leaves it off.
    /// </summary>
    internal static SetupChoice StartAtSignIn { get; } = new()
    {
        Label = "Open Puddle Jumper when I sign in to Windows",
        DoneByProgram = true,
        RunValue = "PuddleJumper",   // SnowflakeOperations.StartEntryName: the entry the app writes
        Key = @"Software\SGC Labs\Puddle Jumper",
        Value = "StartAtSignIn",
        OnArguments = "--start-at-sign-in=on",
        OffArguments = "--start-at-sign-in=off",
        NotSaved = "In Settings, choose whether it opens at sign-in.",
    };

    /// <summary>A shortcut on the desktop, not ticked. The MSI makes it, keeps it over an update or a repair and removes it with the app (installer\Package.wxs).</summary>
    internal static SetupAddition DesktopShortcut { get; } = new()
    {
        Label = "Add a desktop shortcut",
        Variable = "DesktopShortcut",
    };

    private static SetupPage Page(string headline, string line = "", string[]? facts = null, string[]? more = null, string primary = "") =>
        new(headline, line, facts ?? [], more ?? [], primary);

    /// <summary>The words.</summary>
    internal static SetupWords Words { get; } = new()
    {
        Checking = Page("Checking this PC…"),
        // Installed for every account (perMachine, with the Start menu shortcut for all users, in installer\Package.wxs), and every account signed in at the PC may start and stop sharing (SnowflakeInstall gives the right).
        Install = Page("Install Puddle Jumper?", "",
            [What, NoFiles, NothingYet],
            [
                "Every account on this PC can start and stop sharing.",
                "It uses Snowflake, from the Tor Project, but is not made by the Tor Project.",
                "Removing Puddle Jumper also removes the sharing it started.",
                "It is free, open-source software.",
            ],
            "Install"),
        // The setup closes open copies of the app just before the package runs, and the MSI closes any left before replacing files (installer\Package.wxs).
        // This holds for updates and repairs. Only "Open Puddle Jumper" on the last page starts it again.
        // "Was started", not "you started": another account may have started it.
        // The last step of an update puts the new sharing program in, which ends the connections of the moment (SnowflakeInstall).
        Update = Page("Update Puddle Jumper?", "Puddle Jumper closes while it updates.",
            more:
            [
                "If sharing is on, it stops for a moment. Its settings and totals are kept.",
                "If sharing was removed, it is set up again and left stopped.",
                "Every account on this PC can start and stop sharing.",
            ], primary: "Update"),
        // The line says the app is installed (a repair only runs where it is); Learn more says what a repair does.
        Repair = Page("Repair Puddle Jumper?", "Already installed. Repair puts back missing files.", more: ["Puddle Jumper closes while it is repaired."], primary: "Repair"),
        // The removal takes only sharing Puddle Jumper started (SnowflakeOperations.UninstallRemoval); sharing set up by the Chappa'ai app stays.
        // The app's README says so.
        Remove = Page("Remove Puddle Jumper?", "Sharing stops for good.",
            [Deleted, AnyoneMoves], primary: "Remove"),
        Working = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Installing Puddle Jumper", "Copying files and getting sharing ready"),
            [SetupJob.Update] = Page("Updating Puddle Jumper", "Replacing files and updating sharing"),
            [SetupJob.Repair] = Page("Repairing Puddle Jumper", "Putting back Puddle Jumper's files"),
            [SetupJob.Remove] = Page("Removing Puddle Jumper", "Removing sharing, then Puddle Jumper"),
        },
        Done = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Puddle Jumper is installed", "Open it to start sharing.", primary: "Open Puddle Jumper"),
            [SetupJob.Update] = Page("Puddle Jumper is updated", "Sharing is on only if it was before.", primary: "Open Puddle Jumper"),
            [SetupJob.Repair] = Page("Puddle Jumper is repaired", "Its files are back in place.", primary: "Open Puddle Jumper"),
            [SetupJob.Remove] = Page("Puddle Jumper is removed"),
        },
        // Windows replaces or removes some files only on restart (exit code 3010), so the job is not done until then.
        // The page has only Close, and the setup never restarts the PC itself.
        RestartNeeded = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Restart this PC to finish the installation", "Then open Puddle Jumper."),
            [SetupJob.Update] = Page("Restart this PC to finish the update", "Then open Puddle Jumper."),
            [SetupJob.Repair] = Page("Restart this PC to finish the repair", "Then open Puddle Jumper."),
            [SetupJob.Remove] = Page("Restart this PC to finish the removal"),
        },
        Failed = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Puddle Jumper was not installed", "Nothing on this PC was changed.", facts: [Reason], more: [Retry]),
            [SetupJob.Update] = Page("Puddle Jumper was not updated", "The version you had is still installed.", facts: [Reason], more: [Retry]),
            [SetupJob.Repair] = Page("Puddle Jumper was not repaired", "It is still installed.", facts: [Reason], more: [Retry]),
            [SetupJob.Remove] = Page("Puddle Jumper was not removed", MayBeOn, facts: [Reason, MayBeDeleted], more: [Retry], primary: "Open Puddle Jumper"),
        },
        // Once Windows has begun changing the PC, the MSI may have closed the app, and the setup cannot tell whether it was open.
        // So these pages never say nothing was changed, and offer "Open Puddle Jumper" when the program is there.
        CancelledMidJob = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Update] = Page("The update was stopped", "Puddle Jumper may have been closed.", more: [PutBack], primary: "Open Puddle Jumper"),
            [SetupJob.Repair] = Page("The repair was stopped", "Puddle Jumper may have been closed.", more: [PutBack], primary: "Open Puddle Jumper"),
        },
        FailedMidJob = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Update] = Page("Puddle Jumper was not updated", "Puddle Jumper may have been closed.", facts: [Reason], more: [PutBack, Retry], primary: "Open Puddle Jumper"),
            [SetupJob.Repair] = Page("Puddle Jumper was not repaired", "Puddle Jumper may have been closed.", facts: [Reason], more: [PutBack, Retry], primary: "Open Puddle Jumper"),
        },
        Cancelled = Page("Nothing was changed"),
        // Not "was not removed": a stopped removal may have removed sharing already, so the page says it was stopped, as the update's and the repair's do.
        RemoveCancelled = Page("The removal was stopped", MayBeOff, facts: [MayBeDeleted], primary: "Open Puddle Jumper"),
        RemoveStoppedWithoutApp = MayBeOn,
        // Windows refused the job its permission (error 1260) before anything ran: the setup ran nothing,
        // and a restart would not change this PC's settings.
        Blocked = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Puddle Jumper was not installed", "Nothing on this PC was changed.", facts: [BlockedReason], more: [Refused("install")]),
            [SetupJob.Update] = Page("Puddle Jumper was not updated", "Nothing on this PC was changed.", facts: [BlockedReason], more: [Refused("update")]),
            [SetupJob.Repair] = Page("Puddle Jumper was not repaired", "Nothing on this PC was changed.", facts: [BlockedReason], more: [Refused("repair")]),
            [SetupJob.Remove] = Page("Puddle Jumper was not removed", "Nothing on this PC was changed.", facts: [BlockedReason], more: [Refused("remove")]),
        },
        Busy = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Puddle Jumper was not installed", BusyLine, facts: [BusyReason]),
            [SetupJob.Update] = Page("Puddle Jumper was not updated", BusyLine, facts: [BusyReason]),
            [SetupJob.Repair] = Page("Puddle Jumper was not repaired", BusyLine, facts: [BusyReason]),
        },
        WindowFailed = Page("Puddle Jumper's setup could not open its window", "Nothing was changed."),
        // Windows' own yes-or-no message, shown before the window when .NET Framework 4.8 is missing. An install, update or repair stops;
        // yes opens Microsoft's page for 4.8 (shared FrameworkCheck). Not shown in quiet or passive runs, nor for a removal, which goes on.
        // 4.8 is named with what it is, a free part of Windows, since the page it opens is Microsoft's.
        FrameworkNeeded = Page("Puddle Jumper's setup needs .NET Framework 4.8, a free part of Windows", "Nothing was changed. Open Microsoft's page?"),
        // the button opens the newer copy, when its program is at the installed path
        NewerInstalled = Page("A newer Puddle Jumper is installed", "Nothing was changed.", primary: "Open Puddle Jumper"),
        // the button opens Windows Update in Settings (ms-settings:windowsupdate, the shared window's OpenWindowsUpdate)
        WindowsUpdates = Page("Windows needs its updates first", "Install them, then run this again.",
            more: [WindowsUpdatesMore], primary: "Open Windows Update"),
        // Below build 14393 (Windows 10 version 1607), the oldest Windows the app's .NET runs on, the app could never start.
        // A Windows 10 older than that is below what the app needs too, so Learn more says it needs its updates.
        WindowsTooOld = Page("Puddle Jumper needs a newer Windows", "It needs Windows 10 version 1607 or later.",
            [NothingChanged],
            ["If this is Windows 10, install all its updates first."]),
        Preparing = "Getting ready",
        CancelButton = "Cancel",
        CloseButton = "Close",
        RemoveButton = "Remove Puddle Jumper…",
        LearnMoreButton = "Learn more",
        // Every job is for the whole PC (perMachine in installer\Package.wxs), so Windows asks for permission when the button is pressed, unless the setup already has it.
        GoHelp = "Windows may ask for your permission.",
        CheckingStatus = "Checking…",
        // Under a finished install, update or repair: the Program Files folder the MSI used. The shared window fills in {folder}.
        InstalledIn = "Installed in {folder}",
        // when a button's app or Settings page could not be started as the person signed in (sgc-shared's UnelevatedShell): the page stays, with Close
        NotOpened = "{name} did not open. Open it from the Start menu.",
        // Windows took the start but had not answered when the setup stopped waiting: it may have opened or failed, so the line holds either way
        NotOpenedYet = "{name} may open. If not, open it from the Start menu.",
        SettingsName = "Settings",
    };

    /// <summary>What to do about Windows updates; the shared setup window refuses a Windows 10 the app cannot start on.</summary>
    internal const string WindowsUpdatesMore = "Install all of them, then restart this PC.";

    // The removal's own sharing step has no rollback: a stopped or failed removal never says that nothing was changed, but one
    // stopped before its package began (Cancelled) or refused its permission outright (Blocked).
    // with the program gone there is nothing to open and no button for it, so the page does not ask
    private const string MayBeOff = "Sharing may be off.", MayBeOn = "Sharing may be on.";

    private const string NothingChanged = "Nothing was changed.";

    // what goes for good with sharing, as the app's own question says it (ConfirmWords.RemoveApp)
    private const string Deleted = "Settings, logs and totals are deleted.";

    // the same where the sharing on this PC may be another app's, which stays: only what Puddle Jumper started goes (the line above it names that)
    private const string DeletedOfIt = "Settings, logs and totals of that sharing are deleted.";

    // the same of a removal that did not finish: the setup cannot tell how far it came, and what is deleted is not put back
    private const string MayBeDeleted = "Settings and totals may be deleted.";

    // what removing does to a person using it now: said up front on the remove page, not only behind Learn more
    private const string AnyoneMoves = "Anyone using it moves to another volunteer's computer.";

    // the same where the setup could not see whether sharing runs (SharingOnThisPc.Unknown)
    private const string AnyoneMovesIfOn = "If sharing is on, anyone using it moves to another volunteer's computer.";

    // Burn rolls an update or repair back when it stops after Windows began.
    private const string PutBack = "Windows put back what was there before.";

    // what is known of why: Windows' own error number, filled in by the shared setup window. Windows Installer or Burn ended a job it had begun.
    private const string Reason = "Windows stopped it (error {code}).";

    // another installation is running (error 1618): Windows Installer does one at a time
    private const string BusyLine = "Let the other installation finish, then try again.", BusyReason = "Windows is busy with another installation (error {code}).";

    // a rule of this PC refused the job (error 1260, or Windows Installer's 1625) before it changed anything, so nothing was stopped part way
    private const string BlockedReason = "Windows did not let it start (error {code}).";

    private const string Retry = "Restart this PC, then try again.";

    private static string Refused(string verb) =>
        "This PC's settings refused permission. Ask an administrator of this PC to " + verb + " Puddle Jumper.";

    /// <summary>The band's mark, for the eye only; the name beside it says "Puddle Jumper". It fills the square the setup band gives it.</summary>
    private static Viewbox BandMark() => new()
    {
        Child = PuddleJumperMark.Create(still: true).Root,
        Stretch = Stretch.Uniform,
    };

    /// <summary>What the shared setup window is given. The 0.8.0 beta used Velopack and left its copy in the person's profile; an update with the window removes it.</summary>
    internal static SetupFacts Facts { get; } = new("Puddle Jumper", BandMark, Words, ProgramPath)
    {
        EarlierVelopackAppId = "PuddleJumper",
        WindowPlacesApp = "Puddle Jumper",   // the name the app gives Placement.Use
        OneCopyName = "SGCLabs.PuddleJumper",   // PjShell.OneCopyName: the app's one-copy lock, which it listens on to be asked to close
        Options = new SetupOptions
        {
            Button = "Options",
            Saving = "Saving your choices",
            Choices = [NewVersions, StartAtSignIn],
            Additions = [DesktopShortcut],
            PrivacyLabel = "Privacy policy",
            PrivacyPage = "https://github.com/sgc-labs/PuddleJumper/blob/main/PRIVACY.md",
        },
    };

    /// <summary>The facts for this PC: the removal's pages say sharing stops, or that anyone moves, only where it can be so. Every account may start sharing, so nothing else differs.</summary>
    /// <param name="sharing">What the setup saw of the sharing service when it started (<see cref="SharingService.Read"/>).</param>
    internal static SetupFacts FactsFor(SharingOnThisPc sharing) =>
        sharing == SharingOnThisPc.Running ? Facts : Facts with { Words = RemovalWords(Words, sharing) };

    /// <summary>
    /// The removal's words for what is on this PC. <see cref="Words"/> holds those for running sharing. Stopped sharing has nobody to move;
    /// with no sharing at all the page and the work say nothing about it. A stopped or failed removal still says sharing may be off: the app can have put sharing in after this looked.
    /// Sharing not known to be Puddle Jumper's may be another app's and stay, so nobody is said to move. Where Windows would not say, the line holds either way and the point says who moves "if sharing is on".
    /// </summary>
    internal static SetupWords RemovalWords(SetupWords words, SharingOnThisPc sharing) => sharing switch
    {
        SharingOnThisPc.Running => words,
        SharingOnThisPc.Stopped => words with { Remove = words.Remove with { Line = "Sharing it started is removed.", Facts = [Deleted] } },
        SharingOnThisPc.None => words with
        {
            Remove = words.Remove with { Line = "Its files are removed from this PC.", Facts = [] },
            Working = words.Working.ToDictionary(page => page.Key, page => page.Key == SetupJob.Remove ? page.Value with { Line = "Removing Puddle Jumper's files" } : page.Value),
        },
        SharingOnThisPc.NotKnownOurs => words with { Remove = words.Remove with { Line = "Any sharing it started stops and is removed.", Facts = [DeletedOfIt] } },
        _ => words with { Remove = words.Remove with { Line = "Any sharing it started stops and is removed.", Facts = [DeletedOfIt, AnyoneMovesIfOn] } },
    };
}
