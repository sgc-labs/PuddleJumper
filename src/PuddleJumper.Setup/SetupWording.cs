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

    /// <summary>What Puddle Jumper is for, as the installer's first page said it (the app's own sentence is about "you"; before installing it is about this PC).</summary>
    internal const string What = "Puddle Jumper lets this PC help people in countries that block the open internet.";

    /// <summary>The answer to "can they reach my files?", the same sentence Set up gives (the app's SharingNotice.NoFiles, issue #12).</summary>
    internal const string NoFiles = "Nobody who connects can reach your files through Puddle Jumper.";

    /// <summary>Installing shares nothing: the app asks first, with Set up (the setup notice).</summary>
    internal const string NothingYet = "Nothing is shared until you set it up.";

    private static SetupPage Page(string headline, string line = "", string[]? facts = null, string[]? more = null, string primary = "") =>
        new(headline, line, facts ?? [], more ?? [], primary);

    /// <summary>The words.</summary>
    internal static SetupWords Words { get; } = new()
    {
        Checking = Page("Checking this PC"),
        Install = Page("Install Puddle Jumper?", "It is for everyone who uses this PC.",
            [What, NoFiles, NothingYet],
            [
                "It uses Tor's Snowflake technology, and is not made by the Tor Project.",
                "Removing Puddle Jumper later, from the app or from Windows' list of installed apps, also removes the sharing it set up.",
                "It is free software under the GNU General Public License, version 3 or later. You do not need to accept the licence to install or use it; About shows it once Puddle Jumper is installed.",
            ],
            "Install"),
        Update = Page("Update Puddle Jumper?", "Puddle Jumper closes while it updates.",
            more: ["Sharing carries on as it is set up, with the same settings and totals."], primary: "Update"),
        Repair = Page("Puddle Jumper is installed", "Repair puts back any missing files.", primary: "Repair"),
        // the removal takes only sharing Puddle Jumper set up (SnowflakeOperations.UninstallRemoval, onlyPuddleJumpers): sharing the Chappa'ai app set up stays
        Remove = Page("Remove Puddle Jumper?", "The sharing it set up goes too.",
            more: ["Anyone using it is moved to another volunteer. Sharing the Chappa'ai app set up is left as it is. You can install Puddle Jumper again later."], primary: "Remove"),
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
            [SetupJob.Update] = Page("Puddle Jumper is updated", primary: "Open Puddle Jumper"),
            [SetupJob.Repair] = Page("Puddle Jumper is repaired", primary: "Open Puddle Jumper"),
            [SetupJob.Remove] = Page("Puddle Jumper is removed"),
        },
        Failed = new Dictionary<SetupJob, SetupPage>
        {
            [SetupJob.Install] = Page("Puddle Jumper was not installed", "Nothing on this PC was changed.", more: [Retry]),
            [SetupJob.Update] = Page("Puddle Jumper was not updated", "The version you had is still installed.", more: [Retry]),
            [SetupJob.Repair] = Page("Puddle Jumper was not repaired", more: [Retry]),
            [SetupJob.Remove] = Page("Puddle Jumper was not removed", StoppedRemoval, more: [Retry]),
        },
        Cancelled = Page("Nothing was changed"),
        RemoveCancelled = Page("Puddle Jumper was not removed", StoppedRemoval),
        WindowFailed = Page("Puddle Jumper's setup could not open its window", "Nothing was changed."),
        // Windows' own yes-or-no message, before the window, where .NET Framework 4.8 is missing: an install, update or repair stops before anything is done, and
        // yes opens Microsoft's page for 4.8 (sgc-shared's FrameworkCheck). Never shown in a quiet or passive run, nor for a removal, which goes on
        FrameworkNeeded = Page("Puddle Jumper's setup needs .NET Framework 4.8", "Nothing was changed. Open Microsoft's page?"),
        NewerInstalled = Page("A newer Puddle Jumper is installed", "Nothing was changed."),
        WindowsUpdates = Page("Windows needs its updates first", "Install them, then run this again.",
            more: [WindowsUpdatesMore]),
        // the 0.8.0 beta came from Velopack, with an upgrade code of its own (docs\decisions.md, 9 Dec 2026): it is removed by hand first, or the two would share one folder
        RemoveEarlier = Page("The Puddle Jumper beta is installed", "Remove it first, then run this again.",
            more: ["It came from a different kind of installer, which this one cannot replace. In the list, find Puddle Jumper and uninstall it."],
            primary: "Open installed apps"),
        Preparing = "Getting ready",
        CancelButton = "Cancel",
        CloseButton = "Close",
        RemoveButton = "Remove Puddle Jumper…",
        LearnMoreButton = "Learn more",
        CheckingStatus = "Checking…",
    };

    /// <summary>What to do about the Windows updates (#92): the shared setup window refuses a Windows 10 the app cannot start on.</summary>
    internal const string WindowsUpdatesMore = "Puddle Jumper needs the latest Windows updates. Open Settings, choose Update & Security, then Windows Update, and install all the updates. Restart the PC, then run this again.";

    // A removal started from the app has removed sharing before the setup starts, and the removal's own sharing step has no rollback: a stopped or failed
    // removal never says that nothing was changed.
    private const string StoppedRemoval = "Sharing may be off. Open it to check.";

    private const string Retry = "Windows stopped with error {code}. Restart this PC, then run this again.";

    /// <summary>The band's mark, for the eye only: the name beside it says "Puddle Jumper" (as the setup notice's band).</summary>
    private static Viewbox BandMark() => new()
    {
        Width = 36,
        Height = 36,
        Child = PuddleJumperMark.Create(still: true).Root,
        Stretch = Stretch.Uniform,
    };

    /// <summary>The 0.8.0 beta's upgrade code, which Velopack gave its MSI (docs\decisions.md, 9 Dec 2026): an install of it is removed before this setup runs.</summary>
    internal const string BetaUpgradeCode = "{F6632131-55F1-56E9-BBEC-8ACC6C9D7780}";

    /// <summary>What the family's setup window is given.</summary>
    internal static SetupFacts Facts { get; } = new("Puddle Jumper", BandMark, Words, ProgramPath) { EarlierUpgradeCodes = [BetaUpgradeCode] };
}
