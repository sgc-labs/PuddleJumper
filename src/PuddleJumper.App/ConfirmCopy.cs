// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>
/// The words of one confirmation, in the shape the design gives every one (issue #230, <c>docs\design\puddle-jumper-design.md</c> section 11.6): the question, one line
/// that says what happens, "Learn more" for the rest, and two buttons that say what they do. Nothing a person must know before agreeing is behind Learn more
/// alone: who is disconnected, what is deleted and what else is saved is on the line, and what is behind it is the reason, the detail and what Windows asks.
/// The long sentences the callers pass (<c>SettingsWindow.RemoveQuestion</c> and the others, which the Settings window's tests and the vocabulary test hold) are
/// recognised by <see cref="For"/> and shown in these words; a sentence it does not know is shown whole, never cut.
/// </summary>
/// <param name="Question">The question, in the one title.</param>
/// <param name="Line">What happens, in a sentence or two; empty for none.</param>
/// <param name="More">What is behind Learn more; empty for no Learn more.</param>
/// <param name="Yes">What the button that goes ahead says it does.</param>
/// <param name="No">What the button that changes nothing says.</param>
/// <param name="NoHelp">What a screen reader says the "no" button does, when that is not "Changes nothing." (the button that keeps the logs while the rest is still saved).</param>
internal sealed record ConfirmCopy(string Question, string Line, string More, string Yes, string No, string? NoHelp = null)
{
    /// <summary>What a screen reader says for the window and for the button that has the keyboard: the question and its line, so that what is being agreed to is heard before a button is pressed.</summary>
    internal string Spoken => string.Join(" ", new[] { Question, Line }.Where(part => !string.IsNullOrWhiteSpace(part)));

    /// <summary>The "no" button's label while a person turns logs off and says they keep the logs: the save of everything else still goes ahead.</summary>
    internal const string KeepWhatIsThere = "Keep what is there";

    /// <summary>Remove sharing but keep the app (Settings, Remove sharing but keep the app).</summary>
    internal static ConfirmCopy RemoveSharing { get; } = new(
        "Remove sharing from this PC?",
        "Anyone using it is disconnected, and its files and totals are deleted.",
        "Puddle Jumper stays on this PC. If the Midway app set this up, it is removed for Midway too. You can set it up again later. Windows asks for your permission next.",
        "Remove sharing",
        "Keep it");

    /// <summary>Remove Puddle Jumper itself (Settings, Remove Puddle Jumper), which also removes sharing first.</summary>
    /// <param name="kind">How the app will be removed: by its own package, or by Windows' list of installed apps.</param>
    internal static ConfirmCopy RemoveApp(UninstallKind kind) => kind == UninstallKind.Package
        ? new(
            "Remove Puddle Jumper from this PC?",
            "Sharing is removed first, then Puddle Jumper. Anyone using it is disconnected, and its files and totals are deleted.",
            "If the Midway app set sharing up, it is removed for Midway too. Then Puddle Jumper closes and Windows removes it. Windows asks for your permission for each of the two steps. You can install it and set it up again later.",
            AppUninstall.YesLabel,
            AppUninstall.NoLabel)
        : new(
            "Remove Puddle Jumper from this PC?",
            "Sharing is removed first, then Windows' list of installed apps opens and you remove Puddle Jumper there. Anyone using it is disconnected, and its files and totals are deleted.",
            "If the Midway app set sharing up, it is removed for Midway too. In the list, you press Uninstall beside Puddle Jumper. Windows asks for your permission for each step. You can install it and set it up again later.",
            AppUninstall.YesLabel,
            AppUninstall.NoLabel);

    /// <summary>
    /// Delete the logs kept so far. What is deleted, that it is for good, what is spared and that the other settings being changed are saved too are on the line, because
    /// the person must know them before agreeing; the caller's "no" button is <paramref name="keep"/> (when logs are being turned off, "Keep what is there" says the save still goes ahead).
    /// </summary>
    /// <param name="keep">What the button that keeps them says.</param>
    internal static ConfirmCopy DeleteLogs(string keep) => new(
        "Delete the logs?",
        "Puddle Jumper's log, its record of crashes and its note of what it did are deleted for good. The totals are not. Any other changes you made in Settings are saved too.",
        "The logs are the short notes kept for working out what went wrong. Windows asks for your permission with the save.",
        "Delete logs",
        keep,
        keep == KeepWhatIsThere ? "Keeps the logs. Your other changes are still saved." : "Keeps the logs. Nothing is saved.");

    /// <summary>Add or update the list of countries; the consequence (sharing stops for a moment) is on the line.</summary>
    /// <param name="action">What the button in Settings says, such as "Update the list of countries".</param>
    internal static ConfirmCopy UpdateCountries(string action)
    {
        bool add = action.StartsWith("Add", StringComparison.Ordinal);
        return new(
            action + "?",
            "If Puddle Jumper is sharing, it stops for a moment and starts again, so anyone it is helping is disconnected.",
            "It adds or updates the list of countries used for counts. Windows asks for your permission first.",
            add ? "Add" : "Update",
            "Not now");
    }

    /// <summary>
    /// Changing the number of people at once; the consequence is the line (<c>SnowflakeSettingsForm.Warning</c> is the words, shown whole).
    /// </summary>
    /// <param name="warning">What changing it does.</param>
    /// <param name="no">What the button that does not save says.</param>
    internal static ConfirmCopy SaveDisconnects(string warning, string no) => new("Save the change?", warning, string.Empty, "Save the change", no);

    /// <summary>The sentence that starts the warning when the number of people at once changes (the whole of it is the line).</summary>
    internal const string CapacityWarningStart = "Changing how many people can use it at once disconnects anyone using it now.";

    /// <summary>The words that Settings' question for adding or updating the list of countries start with.</summary>
    private static readonly string[] CountryActions = ["Update the list of countries", "Add the list of countries"];

    /// <summary>The design's words for one of the app's known questions, or null when the sentence is not one of them (see the class remarks).</summary>
    /// <param name="text">The sentence the caller asks.</param>
    /// <param name="no">What the caller's button that changes nothing says (kept, since the caller knows what "no" means where it asks).</param>
    internal static ConfirmCopy? Known(string text, string no)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text == SettingsWindow.RemoveQuestion) { return RemoveSharing with { No = no }; }
        if (text == SettingsWindow.DeleteLogsQuestion) { return DeleteLogs(no); }
        foreach (UninstallKind kind in Enum.GetValues<UninstallKind>())
        {
            if (text == AppUninstall.Question(new AppUninstallPlan(kind, null))) { return RemoveApp(kind) with { No = no }; }
        }
        if (text.StartsWith(CapacityWarningStart, StringComparison.Ordinal)) { return SaveDisconnects(text, no); }
        foreach (string action in CountryActions)
        {
            if (text.StartsWith(action + "? ", StringComparison.Ordinal) && text.Contains("anyone it is helping at that moment is disconnected", StringComparison.Ordinal))
            {
                return UpdateCountries(action) with { No = no };
            }
        }
        return null;
    }

    /// <summary>
    /// The confirmation's words for the sentence a caller passes: the design's words when it is one of the known questions (<see cref="Known"/>), else the sentence
    /// split where it has a paragraph (the last paragraph is the question and the rest what happens) and otherwise shown whole.
    /// </summary>
    /// <param name="text">The sentence the caller asks.</param>
    /// <param name="yes">What the button that goes ahead says.</param>
    /// <param name="no">What the button that changes nothing says.</param>
    internal static ConfirmCopy For(string text, string yes, string no)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(yes);
        ArgumentException.ThrowIfNullOrWhiteSpace(no);
        if (Known(text, no) is { } known) { return known; }
        string[] paragraphs = text.Split(["\r\n\r\n", "\n\n"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (paragraphs.Length > 1) { return new ConfirmCopy(paragraphs[^1], string.Join(" ", paragraphs[..^1]), string.Empty, yes, no); }
        return text.EndsWith('?') ? new ConfirmCopy(text, string.Empty, string.Empty, yes, no) : new ConfirmCopy(string.Empty, text, string.Empty, yes, no);
    }
}
