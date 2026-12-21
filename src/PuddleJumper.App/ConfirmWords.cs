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

    /// <summary>Remove sharing, the app stays (Settings, Remove sharing).</summary>
    internal static ConfirmCopy RemoveSharing { get; } = new(
        "Remove sharing from this PC?",
        "Puddle Jumper stays. Anyone using sharing moves to another volunteer's computer, and the sharing program and its settings, logs and totals are deleted.",
        "You can start sharing again later. Sharing that another app started is left as it is. Windows asks for your permission next.",
        "Remove sharing",
        "Keep it",
        Removes: true, AsksForPermission: true);

    /// <summary>
    /// <see cref="RemoveSharing"/> as it is said now: only sharing that is helping people moves anyone. A pause, a switched-off service or one that did not start
    /// has nobody to move, so the line says only what is deleted.
    /// </summary>
    /// <param name="helping">Sharing is running, or the app could not tell (<c>MainWindow.HelpingNow</c>).</param>
    internal static ConfirmCopy RemoveSharingFor(bool helping) => helping ? RemoveSharing : RemoveSharing with
    {
        Line = "Puddle Jumper stays. The sharing program and its settings, logs and totals are deleted.",
    };

    /// <summary>Remove what is left of sharing, from the main window.</summary>
    internal static ConfirmCopy RemoveLeftover { get; } = new(
        "Remove what is left of sharing?",
        "Nothing else is deleted. Then you can start sharing again.",
        "Puddle Jumper stays on this PC. Sharing that another app started is left as it is. Windows asks for your permission next.",
        "Remove",
        "Not now",
        Removes: true, AsksForPermission: true);

    /// <summary>Remove sharing that another Windows account set up, from the main window. The line says that it goes for every account.</summary>
    internal static ConfirmCopy RemoveOthersSharing { get; } = new(
        "Remove sharing from this PC?",
        "It is removed for every account: anyone using it moves to another volunteer's computer, and its program, settings, logs and totals are deleted.",
        "Puddle Jumper stays on this PC. Then you can start sharing in this account. Sharing that another app started is left as it is. Windows asks for your permission next.",
        "Remove sharing",
        "Keep it",
        Removes: true, AsksForPermission: true);

    /// <summary><see cref="RemoveOthersSharing"/> as it is said now, by the rule of <see cref="RemoveSharingFor"/>.</summary>
    /// <param name="helping">Sharing is running, or the app could not tell.</param>
    internal static ConfirmCopy RemoveOthersSharingFor(bool helping) => helping ? RemoveOthersSharing : RemoveOthersSharing with
    {
        Line = "It is removed for every account: its program, settings, logs and totals are deleted.",
    };

    /// <summary>Remove Puddle Jumper, removing sharing first. Settings, the only place that asks it, opens only where this account has sharing.</summary>
    /// <param name="kind">Whether the app's own package removes it, or the person does so from Windows' list of installed apps.</param>
    /// <param name="helping">Sharing is running, or the app could not tell: only then does the line say anyone moves, by the rule of <see cref="RemoveSharingFor"/>.</param>
    internal static ConfirmCopy RemoveApp(UninstallKind kind, bool helping = true)
    {
        ConfirmCopy copy = RemoveAppHelping(kind);
        return helping ? copy : copy with { Line = copy.Line.Replace(AppAnyoneMoves, " The sharing program and its settings,", StringComparison.Ordinal) };
    }

    // what RemoveApp's line says of a person using sharing; without it the line names what is deleted
    private const string AppAnyoneMoves = " Anyone using it is moved to another volunteer's computer, and its program, settings,";

    private static ConfirmCopy RemoveAppHelping(UninstallKind kind) => kind == UninstallKind.Package
        ? new(
            "Remove Puddle Jumper from this PC?",
            "Sharing is removed first, then Puddle Jumper. Anyone using it is moved to another volunteer's computer, and its program, settings, logs and totals are deleted.",
            "Then Puddle Jumper closes and Windows removes it. Windows asks for your permission for each of the two steps. Sharing that another app started is left as it is. You can install it and start sharing again later.",
            AppUninstall.YesLabel,
            AppUninstall.NoLabel,
            Removes: true, AsksForPermission: true)
        : new(
            "Remove Puddle Jumper from this PC?",
            "Sharing is removed first, then Windows' list of installed apps opens and you remove Puddle Jumper there. Anyone using it is moved to another volunteer's computer, and its program, settings, logs and totals are deleted.",
            "In the list, you press Uninstall beside Puddle Jumper (on Windows 11, under its three dots). Windows asks for your permission for each step. Sharing that another app started is left as it is. You can install it and start sharing again later.",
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
        "The sharing log, its crash log and the log of changes are deleted for good. The totals are not." + (savesOthers ? " Your other changes in this window are saved with it." : "") + (turnsOff ? " Turning logs off is saved either way." : ""),
        "Logs help work out what went wrong. Windows asks for your permission first.",
        "Delete logs",
        keep,
        keep == KeepWhatIsThere ? "Keeps the logs. Your other changes are still saved." : "Keeps the logs. Nothing is saved.",
        Removes: true, AsksForPermission: true);

    /// <summary>
    /// Said by each question that leads to the helper's update, which closes sharing's folders to every account but this one, administrators, SYSTEM and the service
    /// (<see cref="SnowflakeLayoutRights"/>). A PC set up by 0.9.0 let every account read them until then.
    /// </summary>
    internal const string OnlyThisAccount = "Afterwards, only this Windows account can see how sharing is going.";

    /// <summary>Put the newer sharing program in place (Settings, Update Snowflake): what the person must know before agreeing is on the line.</summary>
    internal static ConfirmCopy UpdateSharing { get; } = new(
        "Update Snowflake?",
        "Anyone being helped moves to another volunteer's computer after a short pause. If sharing was paused, it runs for up to 30 seconds first, then pauses again.",
        "Your settings and totals are kept. " + OnlyThisAccount + " Windows asks for your permission next.",
        "Update Snowflake",
        "Not now",
        GoesAheadIsMain: true, AsksForPermission: true);

    /// <summary>
    /// Put back the Snowflake that ships with this app when the one in use came with no version of it.
    /// That one may be newer, so this is not called an update. Same operation, so same consequences.
    /// </summary>
    internal static ConfirmCopy ReplaceSharing { get; } = new(
        "Replace Snowflake?",
        "Anyone being helped moves to another volunteer's computer after a short pause. If sharing was paused, it runs for up to 30 seconds first, then pauses again.",
        "Snowflake goes back to the version that comes with Puddle Jumper, which may be older. Your settings and totals are kept. " + OnlyThisAccount + " Windows asks for your permission next.",
        "Replace Snowflake",
        "Not now",
        GoesAheadIsMain: true, AsksForPermission: true);

    /// <summary>Copy Snowflake back from the app's folder when it is missing. Nobody is being helped then, since it cannot run.</summary>
    internal static ConfirmCopy PutBackSharing { get; } = new(
        "Put back Snowflake?",
        "Snowflake (the program that does the sharing) is copied again from Puddle Jumper's folder. Sharing can start again once it is back.",
        "Your settings and totals are kept. " + OnlyThisAccount + " Windows asks for your permission next.",
        "Put back Snowflake",
        "Not now",
        GoesAheadIsMain: true, AsksForPermission: true);

    /// <summary>The question for the sharing program's button in each state that offers it.</summary>
    internal static ConfirmCopy ForSharing(SharingProgramState state) => state switch
    {
        SharingProgramState.Missing => PutBackSharing,
        SharingProgramState.NeedsRepair => FinishUpdate,
        SharingProgramState.Different => ReplaceSharing,
        _ => UpdateSharing,
    };

    /// <summary>Finish an update that was cut short. Nobody is being helped then, since sharing cannot start until it is finished.</summary>
    internal static ConfirmCopy FinishUpdate { get; } = new(
        "Finish updating Snowflake?",
        "Snowflake is the program that does the sharing. Sharing cannot start until it is finished. Your settings and totals are kept.",
        OnlyThisAccount + " Windows asks for your permission next.",
        "Finish updating",
        "Not now",
        GoesAheadIsMain: true, AsksForPermission: true);

    /// <summary>Close Settings with unsaved changes. "No" goes back to the window with the changes kept.</summary>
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
        "Not now",
        GoesAheadIsMain: true);

    /// <summary>
    /// Add or update the list of countries. Sharing stops for a moment. A paused sharing runs for up to 30 seconds first,
    /// because the helper starts it and pauses it again once its page answers.
    /// </summary>
    /// <param name="action">The Settings button text, such as "Update the list of countries".</param>
    internal static ConfirmCopy UpdateCountries(string action)
    {
        bool add = action.StartsWith("Add", StringComparison.Ordinal);
        return new(
            action + "?",
            "Sharing stops for a moment, and anyone being helped moves to another volunteer's computer. If sharing was paused, it runs for up to 30 seconds first, then pauses again.",
            "It adds or updates the list Puddle Jumper uses to count the people it helps by country. Windows asks for your permission next.",
            add ? "Add" : "Update",
            "Not now",
            GoesAheadIsMain: true, AsksForPermission: true);
    }

    /// <summary>
    /// Confirm lowering the number of people at once. <paramref name="warning"/> says what the change does
    /// and is shown whole as the line (it is <c>SnowflakeSettingsForm.Warning</c>).
    /// <paramref name="no"/> is the text of the button that does not save.
    /// </summary>
    internal static ConfirmCopy SaveDisconnects(string warning, string no) => new("Lower how many people at once?", warning, AsksNext, "Save the change", no, GoesAheadIsMain: true, AsksForPermission: true);

    /// <summary>Said by a question whose yes goes straight to Windows' permission prompt, when nothing else is to be said behind Learn more.</summary>
    internal const string AsksNext = "Windows asks for your permission next.";

    /// <summary>
    /// Confirm starting sharing while Tor is on this PC. The heading says what was found (<see cref="TorOnPc.Headline"/>), not a question:
    /// the reason comes first and the two buttons carry the choice. The warning (<see cref="TorOnPc.Warning"/>) is the line, shown whole and never cut.
    /// <paramref name="asksForPermission"/> is true when the yes goes straight to the helper: the question asked again after the helper found Tor,
    /// once the setup notice was already agreed to. The first question leads to the setup notice, so its yes wears no shield.
    /// </summary>
    internal static ConfirmCopy TorOnThisPc(string warning, bool asksForPermission = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(warning);
        string more = TorOnPc.LearnMore(warning);
        if (asksForPermission) { more = more.Length == 0 ? AsksNext : more + " " + AsksNext; }
        return new(TorOnPc.Headline(warning), warning, more, TorYes, TorNo, AsksForPermission: asksForPermission);
    }
}
