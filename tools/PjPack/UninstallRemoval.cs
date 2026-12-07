// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace PjPack;

/// <summary>An MSI whose tables can be changed as well as read. Changes are held until <see cref="Commit"/> (a transaction); disposing without it drops them.</summary>
public interface IMsiEditor : IMsiTables
{
    /// <summary>Adds one row to a table: the named columns and their values (text or a whole number). Fails when a row with that key is already there.</summary>
    void Insert(string table, params (string Column, object Value)[] row);

    /// <summary>Takes out the rows of a table whose <paramref name="keyColumn"/> is exactly <paramref name="key"/> (none is not a failure). The names are plain: a table's is letters and digits only; a column's and the key are letters, digits and underscores.</summary>
    void Delete(string table, string keyColumn, string key);

    /// <summary>Writes every change made since the MSI was opened.</summary>
    void Commit();

    /// <summary>Whether the MSI has this table, with rows or without (a table it does not have reads as no rows, so <see cref="IMsiTables.Rows"/> cannot tell).</summary>
    bool HasTable(string table);

    /// <summary>Makes a table the MSI does not have: its columns and primary key as Windows Installer's CREATE TABLE takes them (only PjPack's own definitions are passed).</summary>
    void CreateTable(string table, string columns);
}

/// <summary>
/// The one custom action PjPack adds to the MSI vpk makes (issue sgc-labs/Chappaai#222, docs\packaging-puddle-jumper.md, "Uninstall and the proxy"): when Windows
/// removes Puddle Jumper completely, the installed helper removes the proxy as well. It runs as the system (deferred, no impersonation), can never
/// fail or hold up the removal (continue on failure; the helper ends with exit code 0 anyway), runs only for a complete removal and never for an
/// upgrade or a repair, and runs while the helper still exists (after InstallInitialize, before RemoveFiles).
/// The same step takes out vpk's own install and uninstall hooks (<see cref="HookActions"/>, sgc-labs/PuddleJumper#57): they only start the app with
/// the person's rights and environment, and the app does nothing in them, so nothing starts the managed app from the MSI any more.
/// </summary>
public static class UninstallRemoval
{
    /// <summary>The action's name in the CustomAction and InstallExecuteSequence tables.</summary>
    public const string ActionName = "PjRemoveSharingOnUninstall";

    /// <summary>
    /// Type 18 (an executable that is a file installed with the product) + 64 (continue whatever it returns) + 1024 (deferred: runs in the install script)
    /// + 2048 (no impersonation: it runs as the Windows Installer service's own account, not as the person).
    /// </summary>
    public const int ActionType = 18 + 64 + 1024 + 2048;

    /// <summary>The helper's one argument for this (<c>ElevatedUninstallJob.Argument</c>; a test keeps the two equal).</summary>
    public const string ActionTarget = "--remove-for-uninstall";

    /// <summary>
    /// Only for a complete removal (<c>REMOVE="ALL"</c>: set by Windows' list of apps and by a command-line uninstall, not by a repair or an install) and never when the
    /// installer is removing this product because a newer one is replacing it (<c>UPGRADINGPRODUCTCODE</c> is set only then, by RemoveExistingProducts).
    /// </summary>
    public const string Condition = "REMOVE=\"ALL\" AND NOT UPGRADINGPRODUCTCODE";

    /// <summary>
    /// vpk's install and uninstall hooks, each a custom action that sets its data (<c>[INSTALLFOLDER]"[RustMainExeFileName]"[RustAppVersion]</c>) and one that runs Velopack's DLL, which starts
    /// the main program with the version (sgc-labs/PuddleJumper#57). Read from the 0.8.0 MSI: the install pair at 4003 and 4004 on <c>NOT REMOVE</c>, the uninstall pair at 3498 and 3499 on <c>REMOVE="ALL"</c>.
    /// The program ends at once in them (<c>InstallHooks</c>), and the shortcuts, the record in Windows' list of apps and the markers come from the MSI's own tables, so nothing is lost by taking them out.
    /// </summary>
    public static IReadOnlyList<string> HookActions { get; } = ["SetInstallHookData", "InstallHookDeferred", "SetUninstallHookData", "UninstallHookDeferred"];

    /// <summary>
    /// vpk's channel patch (sgc-labs/PuddleJumper#96): run as the system on install, upgrade and repair, it reads <c>[OriginalDatabase]</c> and rewrites
    /// <c>current\sq.version</c>'s update channel. Puddle Jumper has no updater and no channel, so the pair comes out.
    /// </summary>
    public static IReadOnlyList<string> ChannelActions { get; } = ["SetPatchChannelData", "PatchChannelDeferred"];

    /// <summary>The action that sets the data of vpk's cleanup, which runs as the system on every complete removal, an upgrade's included.</summary>
    public const string CleanupDataAction = "SetRustCleanupData";

    /// <summary>
    /// What the cleanup is given (sgc-labs/PuddleJumper#96): the install folder and the app's id, without vpk's third part, <c>[TempFolder]</c>. Given that,
    /// Velopack 1.2.161's <c>CleanupDeferred</c> also deletes <c>velopack_&lt;id&gt;</c> in the person's own TEMP as the system, and the person sets where
    /// TEMP is. With no third part it skips that and still deletes the install folder and the system account's own <c>LOCALAPPDATA\&lt;id&gt;</c>.
    /// </summary>
    public const string CleanupData = "[INSTALLFOLDER]\"[RustAppId]";

    /// <summary>
    /// Folders the person running the installer decides, which no action running as the system may be given (sgc-labs/PuddleJumper#96). <c>[%</c> is any
    /// environment variable: a setter runs in the installing person's process, so every one of them is theirs.
    /// </summary>
    public static IReadOnlyList<string> PersonPaths { get; } = ["[TempFolder]", "[LocalAppDataFolder]", "[AppDataFolder]", "[PersonalFolder]", "[DesktopFolder]", "[OriginalDatabase]", "[%"];

    /// <summary>Where it goes in InstallExecuteSequence: after InstallInitialize and before RemoveFiles (3500), where vpk's own uninstall hook (3498, 3499) used to be.</summary>
    public const int Sequence = 3450;

    private const string HelperPath = @"current\" + PackFacts.HelperExe;

    /// <summary>The File table keys of the helper in the MSI (it should be exactly one).</summary>
    public static IReadOnlyList<string> HelperKeys(IMsiTables msi) =>
        [.. ReleaseInspector.FileKeys(msi).Where(f => string.Equals(f.Path, HelperPath, StringComparison.OrdinalIgnoreCase)).Select(f => f.Key)];

    /// <summary>
    /// Adds the action and its place in the sequence unless they are there, exactly as they must be. Returns true when it changed the tables (the caller then
    /// commits). Throws <see cref="InvalidOperationException"/>, with nothing changed, when the MSI is not one the action can be added to as designed: no
    /// helper or more than one, an action of that name that differs, another action in the place, or no room in the sequence.
    /// </summary>
    public static bool Apply(IMsiEditor msi)
    {
        ArgumentNullException.ThrowIfNull(msi);
        IReadOnlyList<string> keys = HelperKeys(msi);
        if (keys.Count != 1) { throw new InvalidOperationException($"The MSI holds {keys.Count} files named {HelperPath}; it must hold exactly one for the removal action to run."); }
        string key = keys[0];
        string[][] actions = [.. msi.Rows("CustomAction", "Action", "Type", "Source", "Target")];
        string[][] sequence = [.. msi.Rows("InstallExecuteSequence", "Action", "Condition", "Sequence")];
        if (SequenceProblem(sequence) is { } room) { throw new InvalidOperationException(room); }
        string[]? action = actions.FirstOrDefault(a => a[0] == ActionName);
        string[]? placed = sequence.FirstOrDefault(s => s[0] == ActionName);
        if (action is not null && !(action[1] == ActionType.ToString(CultureInfo.InvariantCulture) && action[2] == key && action[3] == ActionTarget))
        {
            throw new InvalidOperationException($"The MSI already has an action called {ActionName} that is not the one PjPack adds.");
        }
        if (placed is not null && !(placed[1] == Condition && placed[2] == Sequence.ToString(CultureInfo.InvariantCulture)))
        {
            throw new InvalidOperationException($"The MSI already places {ActionName} somewhere other than where PjPack puts it.");
        }
        if (placed is null && sequence.Any(s => s[2] == Sequence.ToString(CultureInfo.InvariantCulture)))
        {
            throw new InvalidOperationException($"Another action is already at sequence number {Sequence}.");
        }
        bool changed = false;
        if (action is null)
        {
            msi.Insert("CustomAction", ("Action", ActionName), ("Type", ActionType), ("Source", key), ("Target", ActionTarget));
            changed = true;
        }
        if (placed is null)
        {
            msi.Insert("InstallExecuteSequence", ("Action", ActionName), ("Condition", Condition), ("Sequence", Sequence));
            changed = true;
        }
        foreach (string drop in HookActions.Concat(ChannelActions))
        {
            if (actions.Any(a => a[0] == drop) || sequence.Any(q => q[0] == drop))
            {
                msi.Delete("CustomAction", "Action", drop);
                msi.Delete("InstallExecuteSequence", "Action", drop);
                changed = true;
            }
        }
        if (actions.FirstOrDefault(a => a[0] == CleanupDataAction) is { } cleanup && cleanup[3] != CleanupData)
        {
            msi.Delete("CustomAction", "Action", CleanupDataAction);
            msi.Insert("CustomAction", ("Action", CleanupDataAction), ("Type", int.Parse(cleanup[1], NumberStyles.None, CultureInfo.InvariantCulture)), ("Source", cleanup[2]), ("Target", CleanupData));
            changed = true;
        }
        if (changed) { msi.Commit(); }
        return changed;
    }

    /// <summary>Why the sequence has no room for the action where it goes (it must come after InstallInitialize and before RemoveFiles and InstallFiles), or null.</summary>
    private static string? SequenceProblem(string[][] sequence)
    {
        int? initialize = SequenceOf(sequence, "InstallInitialize"), costFinalize = SequenceOf(sequence, "CostFinalize"), removeFiles = SequenceOf(sequence, "RemoveFiles"), installFiles = SequenceOf(sequence, "InstallFiles");
        if (initialize is null || costFinalize is null || removeFiles is null || installFiles is null) { return "The MSI's InstallExecuteSequence has no InstallInitialize, CostFinalize, RemoveFiles or InstallFiles."; }
        return Sequence > Math.Max(initialize.Value, costFinalize.Value) && Sequence < Math.Min(removeFiles.Value, installFiles.Value)
            ? null
            : $"Sequence number {Sequence} is not after InstallInitialize ({initialize}) and before RemoveFiles ({removeFiles}) and InstallFiles ({installFiles}), where the helper still exists.";
    }

    private static int? SequenceOf(string[][] sequence, string action) =>
        sequence.FirstOrDefault(s => s[0] == action) is { } row && int.TryParse(row[2], NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : null;

    /// <summary>
    /// What is wrong with the removal action in these tables, each as a sentence; empty when it is there exactly as designed. Fail closed: a missing row,
    /// another type, another file, another argument, another condition or another place is a problem, and so is any other action that starts the helper.
    /// </summary>
    public static IReadOnlyList<string> Problems(IMsiTables msi)
    {
        ArgumentNullException.ThrowIfNull(msi);
        List<string> problems = [];
        IReadOnlyList<string> keys = HelperKeys(msi);
        string[][] actions = [.. msi.Rows("CustomAction", "Action", "Type", "Source", "Target")];
        string[][] sequence = [.. msi.Rows("InstallExecuteSequence", "Action", "Condition", "Sequence")];
        string[]? action = actions.FirstOrDefault(a => a[0] == ActionName);
        string[]? placed = sequence.FirstOrDefault(s => s[0] == ActionName);
        if (action is null) { problems.Add($"The MSI has no {ActionName} custom action: uninstalling from Windows' list of apps would leave the proxy running."); }
        else
        {
            if (action[1] != ActionType.ToString(CultureInfo.InvariantCulture)) { problems.Add($"{ActionName} has type {action[1]}, not {ActionType} (an installed program, deferred, with no impersonation, continuing on failure)."); }
            if (keys.Count != 1 || action[2] != keys[0]) { problems.Add($"{ActionName} does not run {HelperPath} (its source is '{action[2]}')."); }
            if (action[3] != ActionTarget) { problems.Add($"{ActionName} gives the helper '{action[3]}', not {ActionTarget}."); }
        }
        if (placed is null) { problems.Add($"{ActionName} is not in the InstallExecuteSequence table: it would never run."); }
        else
        {
            if (placed[1] != Condition) { problems.Add($"{ActionName} runs on '{placed[1]}', not on {Condition}: an upgrade or a repair could remove the proxy."); }
            string? room = SequenceProblem(sequence);
            if (room is not null || placed[2] != Sequence.ToString(CultureInfo.InvariantCulture))
            {
                problems.Add($"{ActionName} is at sequence '{placed[2]}', not {Sequence}, between InstallInitialize and RemoveFiles{(room is null ? string.Empty : " (" + room + ")")}.");
            }
        }
        foreach (string hook in HookActions.Where(h => actions.Any(a => a[0] == h) || sequence.Any(q => q[0] == h)))
        {
            problems.Add($"{hook} is still in the MSI: vpk's hook would start the program with administrator rights and the person's own environment when the installer is run that way (sgc-labs/PuddleJumper#57).");
        }
        foreach (string[] other in actions.Where(a => a[0] != ActionName && keys.Contains(a[2], StringComparer.Ordinal)))
        {
            problems.Add($"{other[0]} also starts the helper: only {ActionName} may.");
        }
        foreach (string channel in ChannelActions.Where(c => actions.Any(a => a[0] == c) || sequence.Any(q => q[0] == c)))
        {
            problems.Add($"{channel} is still in the MSI: it reads the installer's own path as the system and changes the installed files, for an update channel Puddle Jumper does not have (sgc-labs/PuddleJumper#96).");
        }
        if (actions.FirstOrDefault(a => a[0] == CleanupDataAction) is { } cleanup && cleanup[3] != CleanupData)
        {
            problems.Add($"{CleanupDataAction} gives vpk's cleanup '{cleanup[3]}', not {CleanupData}: with a third part it deletes in that folder as the system (sgc-labs/PuddleJumper#96).");
        }
        problems.AddRange(PersonPathProblems(actions));
        return problems;
    }

    /// <summary>
    /// Every action that runs as the system (deferred, no impersonation) and is given, by the type-51 action that sets its data, a folder the person decides
    /// (<see cref="PersonPaths"/>), each as a sentence (sgc-labs/PuddleJumper#96). The data of a deferred action is the property of its own name, which a
    /// type-51 action sets: its Source is the deferred action's name and its Target the value.
    /// </summary>
    public static IEnumerable<string> PersonPathProblems(string[][] actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        foreach (string[] system in actions.Where(a => int.TryParse(a[1], NumberStyles.None, CultureInfo.InvariantCulture, out int type) && (type & 1024) != 0 && (type & 2048) != 0))
        {
            // 51 is the base type (the low six bits); the flags above it (continue on error, run once, ...) do not change what it sets
            foreach (string[] setter in actions.Where(a => int.TryParse(a[1], NumberStyles.None, CultureInfo.InvariantCulture, out int t) && (t & 63) == 51 && a[2] == system[0]))
            {
                string? path = PersonPaths.FirstOrDefault(p => setter[3].Contains(p, StringComparison.OrdinalIgnoreCase));
                if (path is not null) { yield return $"{setter[0]} gives {system[0]}, which runs as the system, {path}: a folder the person decides (sgc-labs/PuddleJumper#96)."; }
            }
        }
    }

    /// <summary>Adds the action to an MSI file, on a copy that is checked before it replaces the original (<see cref="MsiPatch.PatchFile"/>).</summary>
    /// <returns>True when the MSI was changed, false when it already had the action.</returns>
    public static bool PatchFile(string msiPath, Func<string, IMsiEditor> openForWrite, Func<string, IMsiTables> openForRead) =>
        MsiPatch.PatchFile(msiPath, Apply, Problems, openForWrite, openForRead);
}
