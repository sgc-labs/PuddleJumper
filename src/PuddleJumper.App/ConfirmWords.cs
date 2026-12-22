// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper's confirmations, in the shape set by docs\design\puddle-jumper-design.md section 11.6: a question, one line saying
/// what happens, "Learn more" for the detail, and two buttons that say what they do. Anything a person must know before agreeing goes on the line.
/// Settings and the main window pass a <see cref="ConfirmCopy"/> to the dialog, so tests check the exact words shown, button labels included.
/// </summary>
internal static class ConfirmWords
{
    /// <summary>The "no" button's label while a person turns logs off and says they keep the logs: the save of everything else still goes ahead.</summary>
    internal const string KeepWhatIsThere = "Keep what is there";

    /// <summary>The "no" button of the button that deletes the logs: nothing is saved.</summary>
    internal const string KeepThem = "Keep the logs";

    /// <summary>The "no" button of the question for a lowered number of people.</summary>
    internal const string DoNotSave = "Do not save";

    /// <summary>The button that closes Settings and leaves the changes unsaved.</summary>
    internal const string CloseUnsavedYes = "Close without saving";

    /// <summary>The button that goes back to Settings with the changes still there.</summary>
    internal const string CloseUnsavedNo = "Go back";

    /// <summary>The button that starts sharing while Tor is on this PC.</summary>
    internal const string TorYes = "Start sharing anyway";

    /// <summary>The button that does not.</summary>
    internal const string TorNo = "Do not start sharing";

    /// <summary>Remove Puddle Jumper, sharing included, by its own setup program, which asks nothing more itself.</summary>
    /// <param name="helping">Sharing is running, or the app could not tell (<c>MainWindow.HelpingNow</c>): only then does the line say that anyone moves.</param>
    internal static ConfirmCopy RemoveApp(bool helping = true) => new(
        "Remove Puddle Jumper from this PC?",
        "Sharing stops for good, and its settings, logs and totals are deleted." + (helping ? " Anyone using it is moved to another volunteer's computer." : string.Empty),
        "Sharing that another app started is left as it is.",
        AppUninstall.YesLabel,
        AppUninstall.NoLabel,
        Removes: true, AsksForPermission: true);

    /// <summary>
    /// Asks before deleting the logs. The line says what goes, that it is for good, what is spared (the totals)
    /// and what else gets saved, because the person must know these before agreeing.
    /// </summary>
    /// <param name="keep">Label of the button that keeps the logs. When logs are being turned off, "Keep what is there" says the save still goes ahead.</param>
    /// <param name="savesOthers">True when the window's other changes are saved with the delete. The line says so, not Learn more.</param>
    /// <param name="turnsOff">True when Save was pressed with logs turned off. That change is saved whichever button is pressed, and the line says so.</param>
    internal static ConfirmCopy DeleteLogs(string keep, bool savesOthers = false, bool turnsOff = false) => new(
        "Delete the logs?",
        "They are deleted for good. Your totals are kept." + (savesOthers ? " Your other changes are saved too." : "") + (turnsOff ? " Turning logs off is saved either way." : ""),
        string.Empty,
        "Delete logs",
        keep,
        keep == KeepWhatIsThere ? "Keeps the logs. The rest is saved. " + ConfirmWindow.AsksForPermissionHelp : "Keeps the logs. Nothing is saved.",
        Removes: true, AsksForPermission: true);

    /// <summary>Close Settings with unsaved changes. "No" goes back to the window with the changes kept.</summary>
    internal static ConfirmCopy CloseUnsaved { get; } = new(
        "Close without saving?",
        "Your changes will be lost.",
        string.Empty,
        CloseUnsavedYes,
        CloseUnsavedNo);

    /// <summary>The app was replaced by an upgrade while it was open: the one thing to do is open the new version.</summary>
    internal static ConfirmCopy OpenNewVersion { get; } = new(
        "Open the new version?",
        "A newer Puddle Jumper is installed, so this one cannot make changes.",
        string.Empty,
        UpdatedWhileOpen.Button,
        "Not now",
        GoesAheadIsMain: true);

    /// <summary>
    /// Add or update the list of countries. Sharing that is on stops for a moment; sharing that a person stopped is left stopped.
    /// </summary>
    /// <param name="action">The Settings button text, such as "Update the list of countries".</param>
    internal static ConfirmCopy UpdateCountries(string action)
    {
        bool add = action.StartsWith("Add", StringComparison.Ordinal);
        return new(
            action + "?",
            "If sharing is on, it stops for a moment. Anyone you are helping moves to another volunteer.",
            string.Empty,
            add ? "Add" : "Update",
            "Not now",
            GoesAheadIsMain: true, AsksForPermission: true);
    }

    /// <summary>
    /// Confirm lowering the number of people at once. <paramref name="warning"/> says what the change does
    /// and is shown whole as the line (it is <c>SnowflakeSettingsForm.Warning</c>).
    /// <paramref name="no"/> is the text of the button that does not save.
    /// </summary>
    internal static ConfirmCopy SaveDisconnects(string warning, string no) => new("Lower how many people at once?", warning, string.Empty, "Save the change", no, GoesAheadIsMain: true, AsksForPermission: true);

    /// <summary>
    /// Confirm starting sharing while Tor is on this PC. The heading says what was found (<see cref="TorOnPc.Headline"/>), not a question:
    /// the reason comes first and the two buttons carry the choice. The warning (<see cref="TorOnPc.Warning"/>) is the line, shown whole and never cut.
    /// <paramref name="asksForPermission"/> is true when the yes goes straight to Windows' permission prompt (<see cref="ControlAction.PutRight"/>).
    /// </summary>
    internal static ConfirmCopy TorOnThisPc(string warning, bool asksForPermission = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(warning);
        return new(TorOnPc.Headline(warning), warning, TorOnPc.LearnMore, TorYes, TorNo, AsksForPermission: asksForPermission);
    }
}
