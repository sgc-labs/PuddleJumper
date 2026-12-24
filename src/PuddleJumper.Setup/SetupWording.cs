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
using PuddleJumper.App;
using Sgc.Core;
using Sgc.Setup;

namespace PuddleJumper.Setup;

/// <summary>
/// Every word the setup window shows: a short line per page (aim for eight words), the facts a person must see before installing up front, the rest behind Learn more. Words the
/// app also says must match the app's own. More: docs/csharp-design-notes.md, "Setup window wording".
/// </summary>
internal static class SetupWording
{
    /// <summary>Under the 64-bit Program Files folder, where the MSI puts it (installer\Package.wxs).</summary>
    internal const string ProgramPath = @"PuddleJumper\current\PuddleJumper.App.exe";

    /// <summary>In the words the main window uses before the first start.</summary>
    internal const string What = "People whose internet is censored will connect through this PC.";

    /// <summary>Only as strong as the code: the sharing program just passes data to the Tor Project's Snowflake server and opens no files.</summary>
    internal const string NoFiles = "They can see this PC's internet address. They cannot reach your files through Puddle\u00A0Jumper.";

    /// <summary>The last step of an install gets sharing ready and leaves it stopped (SnowflakeInstall).</summary>
    internal const string NothingYet = "Nothing is shared until you press Start sharing.";

    // "Options": on a first install only, and never read or saved by a silent one. Keys, values and arguments match the app's ReleaseChoice and SignInStart, which this program
    // does not compile in.

    /// <summary>The line says what the check sends and to whom (PRIVACY.md).</summary>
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

    /// <summary>The app writes the Run entry itself. Once turned off here, the first Start sharing leaves it off.</summary>
    internal static SetupChoice StartAtSignIn { get; } = new()
    {
        Label = "Open Puddle Jumper when I sign in to Windows",
        DoneByProgram = true,
        RunValue = "PuddleJumper",   // SnowflakeOperations.StartEntryName
        Key = @"Software\SGC Labs\Puddle Jumper",
        Value = "StartAtSignIn",
        OnArguments = "--start-at-sign-in=on",
        OffArguments = "--start-at-sign-in=off",
        NotSaved = "In Settings, choose whether it opens at sign-in.",
    };

    /// <summary>The MSI makes it, keeps it over an update or a repair and removes it with the app (installer\Package.wxs).</summary>
    internal static SetupAddition DesktopShortcut { get; } = new()
    {
        Label = "Add a desktop shortcut",
        Variable = "DesktopShortcut",
    };

    // for a page that cannot name one state of sharing
    private const string ThenStart = "Open Puddle Jumper, then press Start sharing.";

    private static SetupPage Page(string headline, string line = "", string[]? facts = null, string[]? more = null, string primary = "") =>
        new(headline, line, facts ?? [], more ?? [], primary);

    /// <summary>The words that depend on sharing are for a PC where it is there: stopped before an install, running before a removal (<see cref="WordsFor"/>).</summary>
    internal static SetupWords Words { get; } = new()
    {
        Checking = Page("Checking this PC…"),
        // For every account (perMachine in installer\Package.wxs), and every account signed in at the PC may start and stop sharing (SnowflakeInstall gives the right).
        Install = Page("Install Puddle Jumper?", "",
            [What, NoFiles, NothingYet],
            [
                "Every account on this PC can start and stop sharing.",
                "It uses Snowflake, from the Tor Project, but is not made by the Tor Project.",
                "Removing Puddle Jumper also removes the sharing it started.",
                "It is free, open-source software.",
            ],
            "Install"),
        // The setup closes open copies of the app just before the package runs, and the MSI any left before it replaces files (installer\Package.wxs). Only "Open Puddle Jumper" on the
        // last page starts it again. "Was started", not "you started": another account may have started it. The last step puts the new sharing program in, which ends the connections of
        // the moment (SnowflakeInstall).
        Update = Page("Update Puddle Jumper?", "Puddle Jumper closes while it updates.",
            more:
            [
                "If sharing is on, it stops for a moment. Its settings and totals are kept.",
                "If sharing was removed, it is set up again and left stopped.",
                "Every account on this PC can start and stop sharing.",
            ], primary: "Update"),
        // A repair only runs where the app is installed, and leaves the sharing service alone (installer\Package.wxs: the last step is for NOT Installed).
        Repair = Page("Repair Puddle Jumper?", "Already installed. Repair puts back missing files.", more: ["Puddle Jumper closes while it repairs.", "If sharing is on, it stays on."], primary: "Repair"),
        // Only sharing Puddle Jumper started goes (SnowflakeOperations.UninstallRemoval); sharing set up by the Chappa'ai app stays.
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
        // Windows replaces or removes some files only on restart (exit code 3010). The page has only Close, and the setup never restarts the PC itself.
        RestartNeeded = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Restart this PC to finish the installation", "Then open Puddle Jumper."),
            [SetupJob.Update] = Page("Restart this PC to finish the update", "Then open Puddle Jumper."),
            [SetupJob.Repair] = Page("Restart this PC to finish the repair", "Then open Puddle Jumper."),
            [SetupJob.Remove] = Page("Restart this PC to finish the removal"),
        },
        Failed = new Dictionary<SetupJob, SetupPage>
        {
            // Windows puts the files back, but it had begun, so the page claims nothing more than its headline
            [SetupJob.Install] = Page("Puddle Jumper was not installed", facts: [Reason, Retry]),
            [SetupJob.Update] = Page("Puddle Jumper was not updated", OldStays, facts: [Reason, Retry]),
            [SetupJob.Repair] = Page("Puddle Jumper was not repaired", StillThere, facts: [Reason, Retry]),
            [SetupJob.Remove] = Page("Puddle Jumper was not removed", MayBeOn, facts: [Reason, MayBeDeleted, Retry], primary: "Open Puddle Jumper"),
        },
        // The MSI may have closed the app by then, and the setup cannot tell whether it was open: these pages never say nothing was changed, and offer "Open Puddle Jumper" when the
        // program is there.
        CancelledMidJob = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Update] = Page("The update was stopped", "Puddle Jumper may have been closed.", more: [PutBack], primary: "Open Puddle Jumper"),
            [SetupJob.Repair] = Page("The repair was stopped", "Puddle Jumper may have been closed.", more: [PutBack], primary: "Open Puddle Jumper"),
        },
        FailedMidJob = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Update] = Page("Puddle Jumper was not updated", "Puddle Jumper may have been closed.", facts: [Reason, Retry], more: [PutBack], primary: "Open Puddle Jumper"),
            [SetupJob.Repair] = Page("Puddle Jumper was not repaired", "Puddle Jumper may have been closed.", facts: [Reason, Retry], more: [PutBack], primary: "Open Puddle Jumper"),
        },
        Cancelled = Page("Nothing was changed"),
        // Not "was not removed": a stopped removal may have removed sharing already.
        RemoveCancelled = Page("The removal was stopped", MayBeOff, facts: [MayBeDeleted], primary: "Open Puddle Jumper"),
        RemoveStoppedWithoutApp = MayBeOn,
        // Windows refused by its own rules: its permission (error 1260), or Windows Installer the package (1625), when the setup has closed the app already. So the line says what is on
        // the PC, not that nothing happened, and a restart, which would not change this PC's settings, is not the advice.
        Blocked = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Puddle Jumper was not installed", facts: [BlockedReason], more: [Refused("install")]),
            [SetupJob.Update] = Page("Puddle Jumper was not updated", OldStays, facts: [BlockedReason], more: [Refused("update")]),
            [SetupJob.Repair] = Page("Puddle Jumper was not repaired", StillThere, facts: [BlockedReason], more: [Refused("repair")]),
            [SetupJob.Remove] = Page("Puddle Jumper was not removed", StillThere, facts: [BlockedReason], more: [Refused("remove")]),
        },
        Busy = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Puddle Jumper was not installed", BusyLine, facts: [BusyReason]),
            [SetupJob.Update] = Page("Puddle Jumper was not updated", BusyLine, facts: [BusyReason]),
            [SetupJob.Repair] = Page("Puddle Jumper was not repaired", BusyLine, facts: [BusyReason]),
        },
        WindowFailed = Page("Puddle Jumper's setup could not open its window", "Nothing was changed."),
        // Windows' own yes-or-no message, before the window. Yes opens Microsoft's page for 4.8 (shared FrameworkCheck). Not shown in quiet or passive runs, nor for a removal, which
        // goes on.
        FrameworkNeeded = Page("Puddle Jumper's setup needs .NET Framework 4.8, a free part of Windows", "Nothing was changed. Open Microsoft's page?"),
        // the button opens the newer copy, when its program is at the installed path
        NewerInstalled = Page("A newer Puddle Jumper is installed", "Nothing was changed.", primary: "Open Puddle Jumper"),
        // the button opens Windows Update in Settings
        WindowsUpdates = Page("Windows needs its updates first", "Install them, then run this again.",
            more: [WindowsUpdatesMore], primary: "Open Windows Update"),
        // The app's .NET runs on no Windows below build 14393 (Windows 10 version 1607). An older Windows 10 is told that it needs its updates.
        WindowsTooOld = Page("Puddle Jumper needs a newer Windows", "It needs Windows 10 version 1607 or later.",
            [NothingChanged],
            ["If this is Windows 10, install all its updates first."]),
        RestartFirst = Page("Restart this PC first", "Then try again."),
        FilesLost = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("The installation did not finish", InstallAgain, [GetIt]),
            [SetupJob.Update] = Page("The update did not finish", InstallAgain, [GetIt, Kept]),
            [SetupJob.Repair] = Page("The repair did not finish", InstallAgain, [GetIt, Kept]),
        },
        Preparing = "Getting ready",
        CancelButton = "Cancel",
        CloseButton = "Close",
        RemoveButtonSpoken = "Remove Puddle Jumper…",
        LearnMoreButton = "Learn more",
        // Every job is for the whole PC, so Windows asks when the button is pressed, unless the setup already has permission.
        GoHelp = "Windows may ask for your permission.",
        CheckingStatus = "Checking…",
        // the page stays, with Close
        NotOpened = "{name} did not open. Open it from the Start menu.",
        // Windows took the start but had not answered when the setup stopped waiting, so the line holds either way
        NotOpenedYet = "{name} may open. If not, open it from the Start menu.",
        SettingsName = "Settings",
    };

    /// <summary>For a Windows 10 the app cannot start on, which the shared setup window refuses.</summary>
    internal const string WindowsUpdatesMore = "Install all of them, then restart this PC.";

    // The removal's own sharing step has no rollback: only a removal stopped before its package began (Cancelled) or refused its permission outright (Blocked) says that nothing was
    // changed.
    private const string MayBeOff = "Sharing may be off.", MayBeOn = "Sharing may be on.";

    private const string NothingChanged = "Nothing was changed.";

    private const string OldStays = "The version you had is still installed.", StillThere = "It is still installed.";

    // as the app's own question says it (ConfirmWords.RemoveApp)
    private const string Deleted = "Settings, logs and totals are deleted.";

    // for a PC where the sharing may be another app's, which stays
    private const string DeletedOfIt = "Settings, logs and totals of that sharing are deleted.";

    // the removal's line where nobody is using sharing now
    private const string OursGoes = "Sharing Puddle Jumper started is removed.";

    // the last page of a removal that could not take all of sharing's files, and what goes before their full path
    private const string StillLeft = "Some sharing files are still on this PC.", CanDelete = "An administrator can delete ", MayStillBeOn = "Sharing may still be on.";

    // the removal's line where the sharing may be another app's
    private const string OursStops = "Sharing Puddle Jumper started stops for good.";

    // the setup cannot tell how far a stopped removal came, and what is deleted is not put back
    private const string MayBeDeleted = "Settings, logs and totals may be deleted.";

    // up front on the remove page, not only behind Learn more
    private const string AnyoneMoves = "Anyone using it moves to another volunteer's computer.";

    // the setup could not see whether sharing runs (SharingOnThisPc.Unknown)
    private const string AnyoneMovesIfOn = "If sharing is on, anyone using it moves to another volunteer's computer.";

    // Burn rolls an update or repair back when it stops after Windows began.
    private const string PutBack = "Windows put back what was there before.";

    // Windows' own error number, filled in by the shared setup window
    private const string Reason = "Windows stopped it (error {code}).";

    // error 1618: Windows Installer does one at a time
    private const string BusyLine = "Let the other installation finish, then try again.", BusyReason = "Windows is busy with another installation (error {code}).";

    // error 1260, or Windows Installer's 1625: before Windows changed anything, so nothing was stopped part way
    private const string BlockedReason = "Windows did not let it start (error {code}).";

    private const string Retry = "Restart this PC, then try again.";

    private const string InstallAgain = "Restart this PC, then install Puddle Jumper again.";

    private const string GetIt = "Download it at github.com/sgc-labs/PuddleJumper/releases.";

    private const string Kept = "Its settings and totals are kept.";

    private static string Refused(string verb) =>
        "This PC's settings refused permission. Ask an administrator of this PC to " + verb + " Puddle Jumper.";

    /// <summary>The 0.8.0 beta used Velopack and left its copy in the person's profile; an update with the window removes it.</summary>
    internal static SetupFacts Facts { get; } = new("Puddle Jumper", PuddleJumperMark.Image, Words, ProgramPath)
    {
        Craft = PuddleJumperCraft.Draw,
        LicencePage = "https://github.com/sgc-labs/PuddleJumper/blob/main/LICENSE",
        PrivacyPage = "https://github.com/sgc-labs/PuddleJumper/blob/main/PRIVACY.md",
        EarlierVelopackAppId = "PuddleJumper",
        WindowPlacesApp = "Puddle Jumper",   // the name the app gives Placement.Use
        OneCopyName = "SGCLabs.PuddleJumper",   // PjShell.OneCopyName: the app listens on this lock to be asked to close
        Options = new SetupOptions
        {
            Button = "Options",
            Saving = "Saving your choices",
            Choices = [NewVersions, StartAtSignIn],
            Additions = [DesktopShortcut],
        },
    };

    /// <summary>The words are looked at again as the Remove page opens, before another try and at the end, since sharing can change under an open window.</summary>
    /// <param name="before">What the setup saw of the sharing service when it started.</param>
    /// <param name="now">Reads it again; quick, and never throws.</param>
    /// <param name="left">The files of sharing that are there (<see cref="SharingLeftovers.Read()"/>); quick, and never throws.</param>
    internal static SetupFacts FactsFor(SharingOnThisPc before, Func<SharingOnThisPc> now, Func<IReadOnlyList<string>> left) =>
        Facts with { Words = RemovalUnended(WordsFor(before, before, left())), WordsNow = () => WordsFor(before, now(), left()) };

    // the words from the start say nothing of what a removal left: none has run
    private static SetupWords RemovalUnended(SetupWords words) => AtTheEnd(words, page => page with { Line = string.Empty, Facts = [], Stays = false });

    /// <summary>
    /// "Nothing is shared until you press Start sharing" is said only where nothing is shared now. After an install, the last page says what became of sharing: a job ends well for
    /// Windows even when its last step could not get sharing ready.
    /// </summary>
    /// <param name="before">Sharing as the setup started.</param>
    /// <param name="now">Sharing as the page opens.</param>
    /// <param name="left">The files of sharing that are there as the page opens; null for none.</param>
    internal static SetupWords WordsFor(SharingOnThisPc before, SharingOnThisPc now, IReadOnlyList<string>? left = null)
    {
        SetupWords words = RemovalWords(Words, now);
        if (left is { Count: > 0 }) { words = WithLeftovers(words, before, now, left); }
        else if (now == SharingOnThisPc.Running) { words = AtTheEnd(words, page => page with { Line = MayStillBeOn, Stays = true }); }   // read as a removal ends, it left the service
        if (now is not (SharingOnThisPc.None or SharingOnThisPc.Stopped)) { words = words with { Install = words.Install with { Facts = [What, NoFiles] } }; }
        Dictionary<SetupJob, SetupPage> done = words.Done.ToDictionary(page => page.Key, page => page.Value);
        done[SetupJob.Install] = now switch
        {
            SharingOnThisPc.None => NotReady(done[SetupJob.Install]),
            SharingOnThisPc.Stopped => done[SetupJob.Install],
            SharingOnThisPc.Running => done[SetupJob.Install] with { Line = "Sharing is on." },
            _ => done[SetupJob.Install] with { Line = "Open it to see whether sharing is on." },
        };
        if (now == SharingOnThisPc.None) { done[SetupJob.Update] = NotReady(done[SetupJob.Update]); }
        // it was on and the update starts it again, but it did not come up
        else if (before == SharingOnThisPc.Running && now == SharingOnThisPc.Stopped) { done[SetupJob.Update] = done[SetupJob.Update] with { Line = "Sharing did not start.", Facts = [ThenStart] }; }
        return words with { Done = done };

        static SetupPage NotReady(SetupPage page) => page with { Line = "Sharing is not ready yet.", Facts = [ThenStart] };
    }

    /// <summary>
    /// The removal's words where files of sharing are on this PC. With no service there is still something to delete, so the first page says so, in words that hold if another app put it there. The
    /// last page names what is still there, and stays open to be read. That an administrator can delete it is said only when the service carried Puddle Jumper's record as the setup started and
    /// is gone now: the helper or Windows Installer took it away as ours (Package.wxs, DeleteServices). With the service still there, the removal did not end as it should, so only the names are said, and
    /// where it is up, that sharing may still be on. Where another app's service stays, nothing is said at all.
    /// </summary>
    private static SetupWords WithLeftovers(SetupWords words, SharingOnThisPc before, SharingOnThisPc now, IReadOnlyList<string> left)
    {
        if (now == SharingOnThisPc.None) { words = words with { Remove = words.Remove with { Line = OursGoes, Facts = [DeletedOfIt] } }; }
        if (now == SharingOnThisPc.NotKnownOurs) { return words; }
        bool ours = before is SharingOnThisPc.Running or SharingOnThisPc.Stopped && now == SharingOnThisPc.None;
        string[] named = ours ? [CanDelete + string.Join(" and ", left) + "."] : [.. left];
        return AtTheEnd(words, page => page with { Line = now == SharingOnThisPc.Running ? MayStillBeOn : StillLeft, Facts = named, Stays = true });
    }

    /// <summary>The words with a removal's last page, and the one that asks for a restart, changed.</summary>
    private static SetupWords AtTheEnd(SetupWords words, Func<SetupPage, SetupPage> change)
    {
        return words with { Done = Changed(words.Done), RestartNeeded = Changed(words.RestartNeeded) };

        Dictionary<SetupJob, SetupPage> Changed(IReadOnlyDictionary<SetupJob, SetupPage> pages) =>
            pages.ToDictionary(page => page.Key, page => page.Key == SetupJob.Remove ? change(page.Value) : page.Value);
    }

    /// <summary>
    /// Stopped sharing has nobody to move, and with no sharing at all the page and the work say nothing about it. A stopped or failed removal still says sharing may be off: the app
    /// can have put sharing in after this looked. Sharing not known to be Puddle Jumper's may be another app's and stay, so only what Puddle Jumper started is named. Where Windows
    /// would not say, the point says who moves "if sharing is on".
    /// </summary>
    internal static SetupWords RemovalWords(SetupWords words, SharingOnThisPc sharing) => sharing switch
    {
        SharingOnThisPc.Running => words,
        SharingOnThisPc.Stopped => words with { Remove = words.Remove with { Line = OursGoes, Facts = [Deleted] } },
        SharingOnThisPc.None => words with
        {
            Remove = words.Remove with { Line = "Puddle Jumper's files are removed from this PC.", Facts = [] },
            Working = words.Working.ToDictionary(page => page.Key, page => page.Key == SetupJob.Remove ? page.Value with { Line = "Removing Puddle Jumper's files" } : page.Value),
        },
        SharingOnThisPc.NotKnownOurs => words with { Remove = words.Remove with { Line = OursStops, Facts = [DeletedOfIt] } },
        _ => words with { Remove = words.Remove with { Line = OursStops, Facts = [DeletedOfIt, AnyoneMovesIfOn] } },
    };
}
