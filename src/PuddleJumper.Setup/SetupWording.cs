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
/// Every word Puddle Jumper's setup window shows (DESIGN_SYSTEM.md sections 10 and 11; docs\design\puddle-jumper-design.md, "Setup window"): one statement per
/// page, a line of eight words or fewer, the facts a person must see before installing on show, the rest behind Learn more. The words the app says too are the
/// app's own, and PjSetupWordingTests holds them to it.
/// </summary>
internal static class SetupWording
{
    /// <summary>The app's program, from the 64-bit Program Files folder: where the MSI puts it (installer\Package.wxs) and what "Open Puddle Jumper" starts.</summary>
    internal const string ProgramPath = @"PuddleJumper\current\PuddleJumper.App.exe";

    /// <summary>
    /// What Puddle Jumper does, said plainly on the first page (#156): it shares part of this PC's connection, and with whom (the app's own sentence is about "you"; before installing it
    /// is about this PC). "Some of": the app shares a part of the connection, never all of it (SharingNotice's "Some of your internet connection").
    /// </summary>
    internal const string What = "Puddle Jumper shares some of this PC's internet connection with people whose internet is censored.";

    /// <summary>The answer to "can they reach my files?", the same sentence Set up gives (the app's SharingNotice.NoFiles, issue #12).</summary>
    internal const string NoFiles = "Nobody who connects can reach your files through Puddle Jumper.";

    /// <summary>Installing shares nothing: the app asks first, with Set up (the setup notice).</summary>
    internal const string NothingYet = "Nothing is shared until you set it up.";

    /// <summary><see cref="NothingYet"/> where the person cannot set it up (<see cref="FactsFor"/>).</summary>
    internal const string NothingUntilAnAdministrator = "Nothing is shared until an administrator sets it up.";

    // Under "Options" on a first install's page, never on an update or a repair, and never read or saved by a silent install. The keys, values and arguments are the
    // app's ReleaseChoice and SignInStart, which this program does not compile in.

    /// <summary>The app's own choice (Settings' "Check for new versions", #111), on unless turned off, with what the check sends and to whom (PRIVACY.md).</summary>
    internal static SetupChoice NewVersions { get; } = new()
    {
        Label = "Check for new versions",
        Line = "Asks GitHub daily; it sees your internet address.",
        Key = @"Software\SGC Labs\Puddle Jumper",
        Value = "CheckForNewVersions",
        OnArguments = "--check-for-new-versions=on",
        OffArguments = "--check-for-new-versions=off",
        NotSaved = "Set Check for new versions in Settings.",
    };

    /// <summary>
    /// Settings' "Open Puddle Jumper when I sign in" (#95), on unless turned off. The app writes it itself (the Run entry names the installed program), and once turned off, setting
    /// sharing up leaves it off (#158).
    /// </summary>
    internal static SetupChoice StartAtSignIn { get; } = new()
    {
        Label = "Open Puddle Jumper when I sign in",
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
        Install = Page("Install Puddle Jumper?", "It is for everyone who uses this PC.",
            [What, NoFiles, NothingYet],
            [
                "It uses Tor's Snowflake technology, and is not made by the Tor Project.",
                "Removing Puddle Jumper later, from the app or from Windows' list of installed apps, also removes the sharing it set up.",
                "It is free, open-source software. About shows its licence once Puddle Jumper is installed.",
            ],
            "Install"),
        // "closes": the setup ends the open copies its account may end just before the package runs (#147), and the MSI ends any left before its files are
        // replaced (installer\Package.wxs, #139), in an update and a repair alike; nothing starts it again but "Open Puddle Jumper" on the last page
        Update = Page("Update Puddle Jumper?", "Puddle Jumper closes while it updates.",
            more: ["If sharing is set up, it carries on with the same settings and totals."], primary: "Update"),
        Repair = Page("Puddle Jumper is installed", "Repair puts back any missing files.", more: ["Puddle Jumper closes while it is repaired."], primary: "Repair"),
        // the removal takes only sharing Puddle Jumper set up (SnowflakeOperations.UninstallRemoval, onlyPuddleJumpers): sharing the Chappa'ai app set up stays. The page does not say so (#182): a person the app sent to Windows' list has just had all sharing removed, so the line misled them. Someone who opens the list on their own still keeps the Chappa'ai app's sharing; the app's README and the long release notes say so
        Remove = Page("Remove Puddle Jumper?", "The sharing it set up goes too.",
            more: ["Anyone using it is moved to another volunteer. You can install Puddle Jumper again later."], primary: "Remove"),
        Working = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Installing Puddle Jumper", "Copying Puddle Jumper's files"),
            [SetupJob.Update] = Page("Updating Puddle Jumper", "Replacing Puddle Jumper's files"),
            [SetupJob.Repair] = Page("Repairing Puddle Jumper", "Putting back Puddle Jumper's files"),
            [SetupJob.Remove] = Page("Removing Puddle Jumper", "Removing sharing and files"),
        },
        Done = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Puddle Jumper is installed", "Open it to set up sharing.", primary: "Open Puddle Jumper"),
            [SetupJob.Update] = Page("Puddle Jumper is updated", "If sharing was set up, it carries on.", primary: "Open Puddle Jumper"),
            [SetupJob.Repair] = Page("Puddle Jumper is repaired", "Its files are back in place.", primary: "Open Puddle Jumper"),
            [SetupJob.Remove] = Page("Puddle Jumper is removed"),
        },
        // Windows replaces or removes some of the files only when the PC restarts (exit code 3010): the job is not done until then, the page has only Close,
        // and the setup never restarts the PC itself (sgc-labs/sgc-shared#94)
        RestartNeeded = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Restart this PC to finish the installation", "Then open Puddle Jumper."),
            [SetupJob.Update] = Page("Restart this PC to finish the update", "Then open Puddle Jumper."),
            [SetupJob.Repair] = Page("Restart this PC to finish the repair", "Then open Puddle Jumper."),
            [SetupJob.Remove] = Page("Restart this PC to finish the removal"),
        },
        Failed = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Puddle Jumper was not installed", "Nothing on this PC was changed.", more: [Retry]),
            [SetupJob.Update] = Page("Puddle Jumper was not updated", "The version you had is still installed.", more: [Retry]),
            [SetupJob.Repair] = Page("Puddle Jumper was not repaired", more: [Retry]),
            [SetupJob.Remove] = Page("Puddle Jumper was not removed", StoppedRemoval, more: [Retry], primary: "Open Puddle Jumper"),
        },
        // Once Windows began changing the PC, the MSI may already have closed the app (#139) and the setup cannot tell whether it was open (sgc-shared#72):
        // so neither page says nothing was changed, and each offers "Open Puddle Jumper" when the program is there
        CancelledMidJob = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Update] = Page("The update was stopped", "Puddle Jumper may have been closed.", more: [PutBack], primary: "Open Puddle Jumper"),
            [SetupJob.Repair] = Page("The repair was stopped", "Puddle Jumper may have been closed.", more: [PutBack], primary: "Open Puddle Jumper"),
        },
        FailedMidJob = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Update] = Page("Puddle Jumper was not updated", "Puddle Jumper may have been closed.", more: [PutBack, Retry], primary: "Open Puddle Jumper"),
            [SetupJob.Repair] = Page("Puddle Jumper was not repaired", "Puddle Jumper may have been closed.", more: [PutBack, Retry], primary: "Open Puddle Jumper"),
        },
        Cancelled = Page("Nothing was changed"),
        RemoveCancelled = Page("Puddle Jumper was not removed", StoppedRemoval, primary: "Open Puddle Jumper"),
        RemoveStoppedWithoutApp = SharingMayBeOff,
        // Windows refused the job its permission before anything ran (error 1260, #151, #155): the setup ran nothing, and a restart would not change this PC's
        // settings. A removal's page holds from the app too: the app's own removal asks the same permission, so it could not have removed sharing first
        Blocked = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Puddle Jumper was not installed", "Nothing on this PC was changed.", more: [Refused("installation", "install")]),
            [SetupJob.Update] = Page("Puddle Jumper was not updated", "Nothing on this PC was changed.", more: [Refused("update", "update")]),
            [SetupJob.Repair] = Page("Puddle Jumper was not repaired", "Nothing on this PC was changed.", more: [Refused("repair", "repair")]),
            [SetupJob.Remove] = Page("Puddle Jumper was not removed", "Nothing on this PC was changed.", more: [Refused("removal", "remove")]),
        },
        WindowFailed = Page("Puddle Jumper's setup could not open its window", "Nothing was changed."),
        // Windows' own yes-or-no message, before the window, where .NET Framework 4.8 is missing: an install, update or repair stops before anything is done, and
        // yes opens Microsoft's page for 4.8 (sgc-shared's FrameworkCheck). Never shown in a quiet or passive run, nor for a removal, which goes on
        FrameworkNeeded = Page("Puddle Jumper's setup needs .NET Framework 4.8", "Nothing was changed. Open Microsoft's page?"),
        NewerInstalled = Page("A newer Puddle Jumper is installed", "Nothing was changed."),
        // the button opens Windows Update in Settings (ms-settings:windowsupdate, the shared window's OpenWindowsUpdate)
        WindowsUpdates = Page("Windows needs its updates first", "Install them, then run this again.",
            more: [WindowsUpdatesMore], primary: "Open Windows Update"),
        // below build 14393 (Windows 10 1607), the oldest Windows the .NET the app is built on runs on: the app could never start (sgc-labs/sgc-shared#89)
        WindowsTooOld = Page("Puddle Jumper needs a newer Windows", "Nothing was changed.",
            more: ["Puddle Jumper runs on Windows 11, and on Windows 10 from version 1607."]),
        Preparing = "Getting ready",
        CancelButton = "Cancel",
        CloseButton = "Close",
        RemoveButton = "Remove Puddle Jumper…",
        LearnMoreButton = "Learn more",
        // every job is for the whole PC (installer\Package.wxs, perMachine), so Windows asks its permission when the button is pressed, unless the setup already has it
        GoHelp = "Windows may ask for your permission next.",
        CheckingStatus = "Checking…",
        // under a finished install, update or repair: the folder the MSI put the app in (installer\Package.wxs, Program Files), filled in by the shared window (#160)
        InstalledIn = "Installed in {folder}",
        // when a button's app or Settings page could not be started as the person signed in (sgc-shared's UnelevatedShell): the page stays, with Close
        NotOpened = "Open {name} from the Start menu.",
        // Windows took the start but had not answered when the setup stopped waiting: it may still open, so this says only that it has not yet
        NotOpenedYet = "{name} is taking a while to open.",
        SettingsName = "Settings",
    };

    /// <summary>What to do about the Windows updates (#92): the shared setup window refuses a Windows 10 the app cannot start on.</summary>
    internal const string WindowsUpdatesMore = "Puddle Jumper needs the latest Windows updates. Install all of them, restart the PC, then run this again.";

    // A removal started from the app has removed sharing before the setup starts, and the removal's own sharing step has no rollback: a stopped or failed
    // removal never says that nothing was changed, but one Windows refused its permission outright (Blocked).
    // with the program gone there is nothing to open and no button for it, so the page does not ask
    private const string SharingMayBeOff = "Sharing may be off.";
    private const string StoppedRemoval = SharingMayBeOff + " Open Puddle Jumper.";

    // Burn rolls an update or a repair back when it stops after Windows began (sgc-shared#72)
    private const string PutBack = "Windows put back what was there before.";

    private const string Retry = "Windows stopped with error {code}. Restart this PC, then run this again.";

    // "{code}" stays for the shared setup window to fill in
    private static string Refused(string job, string verb) =>
        "Windows stopped with error {code}: this PC's settings refused the permission the " + job + " needs. Ask an administrator of this PC to " + verb + " Puddle Jumper.";

    /// <summary>The band's mark, for the eye only: the name beside it says "Puddle Jumper" (as the setup notice's band). It has no size of its own: it fills the square the
    /// setup band gives it (<c>Brand.Size.Mark.Setup</c>, set by <c>Brand.Style.Header.Setup</c>'s MarkSize).</summary>
    private static Viewbox BandMark() => new()
    {
        Child = PuddleJumperMark.Create(still: true).Root,
        Stretch = Stretch.Uniform,
    };

    /// <summary>What the family's setup window is given. The 0.8.0 beta was a Velopack release: once opened, it left Velopack's copy in the person's profile, which an update with the window removes (sgc-labs/PuddleJumper#141).</summary>
    internal static SetupFacts Facts { get; } = new("Puddle Jumper", BandMark, Words, ProgramPath)
    {
        EarlierVelopackAppId = "PuddleJumper",
        WindowPlacesApp = "Puddle Jumper",   // the name the app gives Placement.Use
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

    /// <summary>
    /// The facts for the person who will open the app. A standard account cannot approve Set up there, so the install's first page and its finished page say that
    /// an administrator sets sharing up, not that the person does (sgc-labs/PuddleJumper#201). <see cref="Facts"/> for an administrator, elevated or not, and
    /// when Windows would not say.
    /// </summary>
    /// <param name="token">The setup program's own token, which Burn starts as the person who opened the setup.</param>
    /// <param name="signedInIsAnother">The setup runs as another account than the one signed in (<see cref="SignedInAccount"/>). Elevated as well, "Open Puddle
    /// Jumper" starts the app as the signed-in person, whose account this token says nothing about: the words that hold for any account are used.</param>
    internal static SetupFacts FactsFor(ProcessToken? token, bool signedInIsAnother = false) =>
        token is { CanApproveItself: false } || (token is { Elevated: true } && signedInIsAnother)
            ? Facts with
            {
                Words = Words with
                {
                    Install = Words.Install with { Facts = [.. Words.Install.Facts.Select(fact => fact == NothingYet ? NothingUntilAnAdministrator : fact)] },
                    Done = Words.Done.ToDictionary(page => page.Key, page => page.Key == SetupJob.Install ? page.Value with { Line = "An administrator has to set up sharing." } : page.Value),
                },
            }
            : Facts;
}
