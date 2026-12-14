// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;
using Sgc.Shell;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper's own confirmations, in the shape the design gives every one (issue #24, <c>docs\design\puddle-jumper-design.md</c> section 11.6): the question, one line
/// that says what happens, "Learn more" for the rest, and two buttons that say what they do. Nothing a person must know before agreeing is behind Learn more
/// alone: who is moved to another volunteer, what is deleted and what else is saved is on the line, and what is behind it is the reason, the detail and what Windows asks.
/// The windows that ask (Settings and the main window) hand a <see cref="ConfirmCopy"/> to the dialog, so the words a test holds are the words on screen, button labels included;
/// nothing is recognised from a long sentence.
/// </summary>
internal static class ConfirmWords
{
    /// <summary>The "no" button's label while a person turns logs off and says they keep the logs: the save of everything else still goes ahead.</summary>
    internal const string KeepWhatIsThere = "Keep what is there";

    /// <summary>The "no" button of the button that deletes the logs: nothing is saved.</summary>
    internal const string KeepThem = "Keep them";

    /// <summary>The "no" button of the question for a lowered number of people.</summary>
    internal const string DoNotSave = "Do not save";

    /// <summary>The button that closes Settings and leaves the changes unsaved.</summary>
    internal const string CloseUnsavedYes = "Close without saving";

    /// <summary>The button that goes back to Settings with the changes still there.</summary>
    internal const string CloseUnsavedNo = "Go back";

    /// <summary>The button that sets up while Tor is on this PC.</summary>
    internal const string TorYes = "Set it up anyway";

    /// <summary>The button that does not.</summary>
    internal const string TorNo = "Do not set it up";

    /// <summary>Remove sharing but keep the app (Settings, Remove sharing but keep the app).</summary>
    internal static ConfirmCopy RemoveSharing { get; } = new(
        "Remove sharing from this PC?",
        "Anyone using it is moved to another volunteer, and the sharing program and its settings, logs and totals are deleted.",
        "Puddle Jumper stays on this PC. If the Chappa'ai app set this up, it is removed for Chappa'ai too. You can set it up again later. Windows asks for your permission next.",
        "Remove sharing",
        "Keep it",
        Removes: true);

    /// <summary>Remove Puddle Jumper itself (Settings, Remove Puddle Jumper), which also removes sharing first.</summary>
    /// <param name="kind">How the app will be removed: by its own package, or by Windows' list of installed apps.</param>
    internal static ConfirmCopy RemoveApp(UninstallKind kind) => kind == UninstallKind.Package
        ? new(
            "Remove Puddle Jumper from this PC?",
            "Sharing is removed first, then Puddle Jumper. Anyone using it is moved to another volunteer, and its program, settings, logs and totals are deleted.",
            "If the Chappa'ai app set sharing up, it is removed for Chappa'ai too. Then Puddle Jumper closes and Windows removes it. Windows asks for your permission for each of the two steps. You can install it and set it up again later.",
            AppUninstall.YesLabel,
            AppUninstall.NoLabel,
            Removes: true)
        : new(
            "Remove Puddle Jumper from this PC?",
            "Sharing is removed first, then Windows' list of installed apps opens and you remove Puddle Jumper there. Anyone using it is moved to another volunteer, and its program, settings, logs and totals are deleted.",
            "If the Chappa'ai app set sharing up, it is removed for Chappa'ai too. In the list, you press Uninstall beside Puddle Jumper (on Windows 11, under its three dots). Windows asks for your permission for each step. You can install it and set it up again later.",
            AppUninstall.YesLabel,
            AppUninstall.NoLabel,
            Removes: true);

    /// <summary>
    /// Delete the logs kept so far. What is deleted, that it is for good, what is spared and that the other settings being changed are saved too are on the line, because
    /// the person must know them before agreeing; the caller's "no" button is <paramref name="keep"/> (when logs are being turned off, "Keep what is there" says the save still goes ahead).
    /// </summary>
    /// <param name="keep">What the button that keeps them says.</param>
    /// <param name="savesOthers">True when other changes made in the window are saved with it (the button that deletes the logs saves them too): said on the line, not behind Learn more.</param>
    /// <param name="turnsOff">True when Save was pressed with logs turned off: whichever button is pressed, turning logs off is saved (sgc-labs/Chappaai#286), which the line says.</param>
    internal static ConfirmCopy DeleteLogs(string keep, bool savesOthers = false, bool turnsOff = false) => new(
        "Delete the logs?",
        "Puddle Jumper's log, its record of crashes and its note of what it did are deleted for good. The totals are not." + (savesOthers ? " Your other changes in this window are saved with it." : "") + (turnsOff ? " Turning logs off is saved either way." : ""),
        "The logs are the short notes kept for working out what went wrong. Windows asks for your permission with the save.",
        "Delete logs",
        keep,
        keep == KeepWhatIsThere ? "Keeps the logs. Your other changes are still saved." : "Keeps the logs. Nothing is saved.",
        Removes: true);

    /// <summary>Put the newer sharing program in place (Settings, Update Snowflake): what the person must know before agreeing is on the line.</summary>
    internal static ConfirmCopy UpdateSharing { get; } = new(
        "Update Snowflake?",
        "Anyone Puddle Jumper is helping carries on after a short pause. Paused sharing runs for up to 30 seconds, then pauses again.",
        "They are moved to another volunteer. Your settings and totals are kept. If a newer list of countries is ready, it is added at the same time. Windows asks for your permission next.",
        "Update Snowflake",
        "Not now");

    /// <summary>
    /// Put back the version of Snowflake that comes with this app when the one in use is one no version of the app came with (#97): it may be newer, so it is
    /// not called an update. The same operation as an update, so the same consequences.
    /// </summary>
    internal static ConfirmCopy ReplaceSharing { get; } = new(
        "Replace Snowflake?",
        "Anyone Puddle Jumper is helping carries on after a short pause. Paused sharing runs for up to 30 seconds, then pauses again.",
        "They are moved to another volunteer. Snowflake goes back to the version that comes with Puddle Jumper, which may be older. Your settings and totals are kept. If a newer list of countries is ready, it is added at the same time. Windows asks for your permission next.",
        "Replace Snowflake",
        "Not now");

    /// <summary>Copy the sharing program back from the app's folder when it has gone from its own (#81, the main window's Put back Snowflake): nobody is being helped then, since it cannot run.</summary>
    internal static ConfirmCopy PutBackSharing { get; } = new(
        "Put back Snowflake?",
        "Snowflake is copied again from Puddle Jumper's folder. Sharing can start again once it is back.",
        "Your settings and totals are kept. Windows asks for your permission next.",
        "Put back Snowflake",
        "Not now");

    /// <summary>The question for the sharing program's button in each state that offers it.</summary>
    internal static ConfirmCopy ForSharing(SharingProgramState state) => state switch
    {
        SharingProgramState.Missing => PutBackSharing,
        SharingProgramState.NeedsRepair => FinishUpdate,
        SharingProgramState.Different => ReplaceSharing,
        _ => UpdateSharing,
    };

    /// <summary>Finish an update that was cut short (the same button, the same operation): nobody is being helped then, since sharing cannot start until it is finished.</summary>
    internal static ConfirmCopy FinishUpdate { get; } = new(
        "Finish updating Snowflake?",
        "Sharing cannot start until it is finished. Your settings and totals are kept.",
        "Windows asks for your permission next.",
        "Finish updating",
        "Not now");

    /// <summary>Close Settings with something changed and not saved (issue #46): "no" goes back to the window, changes and all.</summary>
    internal static ConfirmCopy CloseUnsaved { get; } = new(
        "Close without saving?",
        "What you changed in Settings is not saved.",
        string.Empty,
        CloseUnsavedYes,
        CloseUnsavedNo,
        "Goes back to Settings. Your changes are still there.");

    /// <summary>The app was replaced by an upgrade while it was open: the one thing to do is open the new version.</summary>
    internal static ConfirmCopy OpenNewVersion { get; } = new(
        "Open the new version?",
        "Puddle Jumper was updated while it was open, so this copy cannot make changes any more.",
        string.Empty,
        UpdatedWhileOpen.Button,
        "Not now");

    /// <summary>
    /// Add or update the list of countries; the consequence (sharing stops for a moment) is on the line. A paused sharing runs for up to 30 seconds (the helper starts it and pauses it again
    /// once its page answers, within the start limit; #62).
    /// </summary>
    /// <param name="action">What the button in Settings says, such as "Update the list of countries".</param>
    internal static ConfirmCopy UpdateCountries(string action)
    {
        bool add = action.StartsWith("Add", StringComparison.Ordinal);
        return new(
            action + "?",
            "If Puddle Jumper is sharing, it stops for a moment, and anyone it is helping carries on after a short pause.",
            "It adds or updates the list of countries used for counts. Paused sharing runs for up to 30 seconds, then pauses again. Windows asks for your permission first.",
            add ? "Add" : "Update",
            "Not now");
    }

    /// <summary>
    /// Lowering the number of people at once; the consequence is the line (<c>SnowflakeSettingsForm.Warning</c> is the words, shown whole).
    /// </summary>
    /// <param name="warning">What changing it does.</param>
    /// <param name="no">What the button that does not save says.</param>
    internal static ConfirmCopy SaveDisconnects(string warning, string no) => new("Save the change?", warning, string.Empty, "Save the change", no);

    /// <summary>
    /// Setting up while Tor is on this PC: the warning is the line, shown whole and never cut, and the question is the one title.
    /// </summary>
    /// <param name="warning">The warning (<see cref="TorOnPc.Warning"/>).</param>
    internal static ConfirmCopy TorOnThisPc(string warning)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(warning);
        return new("Do you want to set it up anyway?", warning, string.Empty, TorYes, TorNo);
    }
}
