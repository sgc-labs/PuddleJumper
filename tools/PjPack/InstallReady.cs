// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace PjPack;

/// <summary>
/// The second of Puddle Jumper's two custom actions in its MSI, beside <see cref="UninstallRemoval"/> (<c>installer\Package.wxs</c>): once an install or an
/// update has succeeded, the installed helper gets sharing ready and leaves it stopped. It runs as the system (a commit action, no impersonation), can never fail
/// the install, and never runs in a repair, a change or a removal. Its command line may name an account (Windows Installer's own <c>UserSID</c>), so it is held to
/// its exact text, and nothing in the MSI may set that property. A change to the WiX source that breaks one of these rules fails the pack.
/// </summary>
public static class InstallReady
{
    /// <summary>The action's name, in the CustomAction and InstallExecuteSequence tables.</summary>
    public const string ActionName = "PjReadySharing";

    /// <summary>
    /// 18 (run a program the MSI installed) + 64 (continue on failure: <c>Return="ignore"</c>) + 1024 and 512 (a commit action) + 2048 (no impersonation: as
    /// the system). Windows Installer's "Custom Action Types" and "Custom Action In-Script Execution Options" (Microsoft Learn).
    /// </summary>
    public const int ActionType = 18 + 64 + 1024 + 512 + 2048;

    /// <summary>What the helper is given: the word, and the account running the install as Windows Installer writes it.</summary>
    public const string ActionTarget = "--ready-for-install [UserSID]";

    /// <summary>A first install or an update. Installed is set in a repair, a change and a removal, the removal of the old version in an update included.</summary>
    public const string Condition = "NOT Installed";

    /// <summary>The property that names the account. Windows Installer alone may set it.</summary>
    public const string AccountProperty = "UserSID";

    /// <summary>The property the condition reads. Windows Installer alone may set it.</summary>
    public const string InstalledProperty = "Installed";

    /// <summary>What is wrong with the action in these tables, each as a sentence; empty when it is there exactly as designed. Fail closed, as <see cref="UninstallRemoval.Problems"/>.</summary>
    public static IReadOnlyList<string> Problems(IMsiTables msi)
    {
        ArgumentNullException.ThrowIfNull(msi);
        List<string> problems = [];
        IReadOnlyList<string> keys = UninstallRemoval.HelperKeys(msi);
        string[][] actions = [.. msi.Rows("CustomAction", "Action", "Type", "Source", "Target")];
        string[][] sequence = [.. msi.Rows("InstallExecuteSequence", "Action", "Condition", "Sequence")];
        string[][] rows = [.. actions.Where(a => a[0] == ActionName)], places = [.. sequence.Where(s => s[0] == ActionName)];
        if (rows is not [var action]) { problems.Add($"The MSI has {rows.Length} {ActionName} custom actions, not one: installing would not get sharing ready."); }
        else
        {
            if (action[1] != ActionType.ToString(CultureInfo.InvariantCulture)) { problems.Add($"{ActionName} has type {action[1]}, not {ActionType} (an installed program, on commit, with no impersonation, continuing on failure)."); }
            if (keys.Count != 1 || action[2] != keys[0]) { problems.Add($"{ActionName} does not run the helper (its source is '{action[2]}')."); }
            if (action[3] != ActionTarget) { problems.Add($"{ActionName} gives the helper '{action[3]}', not {ActionTarget}."); }
        }
        if (places is not [var placed]) { problems.Add($"{ActionName} is {places.Length} times in the InstallExecuteSequence table, not once."); }
        else
        {
            if (placed[1] != Condition) { problems.Add($"{ActionName} runs on '{placed[1]}', not on {Condition}: a repair could change sharing."); }
            int? at = Number(placed[2]), files = SequenceOf(sequence, "InstallFiles"), finalize = SequenceOf(sequence, "InstallFinalize");
            if (at is null || files is null || finalize is null || at <= files || at >= finalize)
            {
                problems.Add($"{ActionName} is at sequence '{placed[2]}', not after InstallFiles ({files}) and before InstallFinalize ({finalize}).");
            }
        }
        if (msi.Rows("InstallUISequence", "Action").Concat(msi.Rows("AdminExecuteSequence", "Action")).Concat(msi.Rows("AdvtExecuteSequence", "Action")).Any(r => r[0] == ActionName))
        {
            problems.Add($"{ActionName} is in another sequence than InstallExecuteSequence.");
        }
        if (Sets(msi, actions, AccountProperty)) { problems.Add($"The MSI sets {AccountProperty}: only Windows Installer may say who runs the install."); }
        if (Sets(msi, actions, InstalledProperty)) { problems.Add($"The MSI sets {InstalledProperty}: only Windows Installer may say whether this is a repair, and {ActionName} runs on it."); }
        return problems;
    }

    // whether anything in the MSI writes a property that is Windows Installer's: a value of its own, a folder of that name, a search, the search for older
    // versions, or an action (51 sets a property, 35 a folder's)
    internal static bool Sets(IMsiTables msi, string[][] actions, string property, bool searchToo = true) =>
        msi.Rows("Property", "Property").Concat(msi.Rows("Directory", "Directory")).Concat(searchToo ? msi.Rows("AppSearch", "Property") : []).Concat(msi.Rows("Upgrade", "ActionProperty")).Any(r => r[0] == property)
        || actions.Any(a => Number(a[1]) is { } type && (type & 63) is 51 or 35 && a[2] == property);

    private static int? Number(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : null;

    private static int? SequenceOf(string[][] sequence, string action) => sequence.FirstOrDefault(s => s[0] == action) is { } row ? Number(row[2]) : null;
}
