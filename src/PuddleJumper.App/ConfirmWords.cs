// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper's questions (docs\design\puddle-jumper-design.md, 11.6). What a person must know before agreeing goes on the line, never
/// under "Learn more".
/// </summary>
internal static class ConfirmWords
{
    /// <summary>For turning logs off while keeping the old ones: everything else is still saved.</summary>
    internal const string KeepWhatIsThere = "Keep what is there";

    /// <summary>The "no" when the button that deletes the logs asked: nothing is saved.</summary>
    internal const string KeepThem = "Keep the logs";

    internal const string DoNotSave = "Do not save";

    internal const string CloseUnsavedYes = "Close without saving";

    internal const string CloseUnsavedNo = "Go back";

    internal const string TorYes = "Start sharing anyway";

    internal const string TorNo = "Do not share";

    /// <summary>The setup program that this starts asks nothing more itself.</summary>
    /// <param name="helping">Sharing is running, or the app could not tell (<c>MainWindow.HelpingNow</c>).</param>
    internal static ConfirmCopy RemoveApp(bool helping = true) => new(
        "Remove Puddle Jumper from this PC?",
        "Sharing stops for good, and its settings, logs and totals are deleted." + (helping ? " Anyone using it is moved to another volunteer's computer." : string.Empty),
        "Sharing that another app started is left as it is.",
        AppUninstall.YesLabel,
        AppUninstall.NoLabel,
        Removes: true, AsksForPermission: true);

    /// <param name="keep">The label of the button that keeps the logs: <see cref="KeepWhatIsThere"/> or <see cref="KeepThem"/>.</param>
    /// <param name="savesOthers">The window's other changes are saved with the delete.</param>
    /// <param name="turnsOff">Save was pressed with logs turned off: that change is saved whichever button is pressed.</param>
    internal static ConfirmCopy DeleteLogs(string keep, bool savesOthers = false, bool turnsOff = false) => new(
        "Delete the logs?",
        "They are deleted for good. Your totals are kept." + (savesOthers ? " Your other changes are saved too." : "") + (turnsOff ? " Turning logs off is saved either way." : ""),
        string.Empty,
        "Delete logs",
        keep,
        keep == KeepWhatIsThere ? "Keeps the logs. The rest is saved. " + ConfirmWindow.AsksForPermissionHelp : "Keeps the logs. Nothing is saved.",
        Removes: true, AsksForPermission: true);

    internal static ConfirmCopy CloseUnsaved { get; } = new(
        "Close without saving?",
        "Your changes will be lost.",
        string.Empty,
        CloseUnsavedYes,
        CloseUnsavedNo);

    internal static ConfirmCopy OpenNewVersion { get; } = new(
        "Open the new version?",
        "A newer Puddle Jumper is installed, so this one cannot make changes.",
        string.Empty,
        UpdatedWhileOpen.Button,
        "Not now",
        GoesAheadIsMain: true);

    /// <param name="action">The Settings button's text, such as "Update the list of countries".</param>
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

    /// <param name="warning">Shown whole as the line (<c>SnowflakeSettingsForm.Warning</c>).</param>
    internal static ConfirmCopy SaveDisconnects(string warning, string no) => new("Lower how many people at once?", warning, string.Empty, "Save the change", no, GoesAheadIsMain: true, AsksForPermission: true);

    /// <param name="warning">Shown whole, never cut (<see cref="TorOnPc.Warning"/>). The heading says what was
    /// found, and is not a question.</param>
    /// <param name="asksForPermission">The yes goes straight to Windows' permission prompt (<see cref="ControlAction.PutRight"/>).</param>
    internal static ConfirmCopy TorOnThisPc(string warning, bool asksForPermission = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(warning);
        return new(TorOnPc.Headline(warning), warning, TorOnPc.LearnMore, TorYes, TorNo, AsksForPermission: asksForPermission);
    }
}
