// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace PjPack;

/// <summary>
/// One of Puddle Jumper's own two custom actions in its MSI, with <see cref="InstallReady"/>; beside them is only WiX's closing of an open copy of the app (<see cref="AppClose"/>), and after it Windows Installer's own removal of the service (<see cref="ServiceRemoval"/>) (<c>installer\Package.wxs</c>; docs\packaging-puddle-jumper.md, "Uninstall and
/// the proxy"): when Windows removes Puddle Jumper completely, the installed helper removes the proxy as well. It runs as the system (deferred, no
/// impersonation), can never fail or hold up the removal (continue on failure; the helper ends with exit code 0 anyway), runs only for a complete
/// removal and never for an upgrade or a repair, and runs while the helper still exists (after InstallInitialize, before RemoveFiles). These are the
/// rules the built MSI is held to, so a change to the WiX source that breaks one fails the pack.
/// </summary>
public static class UninstallRemoval
{
    /// <summary>The action's name, in the CustomAction and InstallExecuteSequence tables.</summary>
    public const string ActionName = "PjRemoveSharingOnUninstall";

    /// <summary>
    /// 18 (run a program the MSI installed) + 64 (continue on failure: <c>Return="ignore"</c>) + 1024 (deferred) + 2048 (no impersonation: as the
    /// system). Windows Installer's "Custom Action Types" and "Custom Action In-Script Execution Options" (Microsoft Learn).
    /// </summary>
    public const int ActionType = 18 + 64 + 1024 + 2048;

    /// <summary>What the helper is given.</summary>
    public const string ActionTarget = "--remove-for-uninstall";

    /// <summary>
    /// Only a complete removal, never the removal of the old version inside an upgrade (Windows Installer sets UPGRADINGPRODUCTCODE there), and never a
    /// repair or a change.
    /// </summary>
    public const string Condition = "REMOVE=\"ALL\" AND NOT UPGRADINGPRODUCTCODE";

    /// <summary>
    /// Folders the person running the installer decides, which no action running as the system may be given. <c>[%</c> is any
    /// environment variable: a setter runs in the installing person's process, so every one of them is theirs.
    /// </summary>
    public static IReadOnlyList<string> PersonPaths { get; } = ["[TempFolder]", "[LocalAppDataFolder]", "[AppDataFolder]", "[PersonalFolder]", "[DesktopFolder]", "[OriginalDatabase]", "[%"];

    private const string HelperPath = @"current\" + PackFacts.HelperExe;

    /// <summary>The File table keys of the helper in the MSI (it should be exactly one).</summary>
    public static IReadOnlyList<string> HelperKeys(IMsiTables msi) =>
        [.. ReleaseInspector.FileKeys(msi).Where(f => string.Equals(f.Path, HelperPath, StringComparison.OrdinalIgnoreCase)).Select(f => f.Key)];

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
        if (action is null) { problems.Add($"The MSI has no {ActionName} custom action: uninstalling from Windows' list of apps would leave the proxy's folder and rules."); }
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
            if (PlaceProblem(sequence, placed[2]) is { } place) { problems.Add(place); }
        }
        foreach (string[] other in actions.Where(a => a[0] != ActionName && a[0] != InstallReady.ActionName && keys.Contains(a[2], StringComparer.Ordinal)))
        {
            problems.Add($"{other[0]} also starts the helper: only {ActionName} and {InstallReady.ActionName} may.");
        }
        problems.AddRange(PersonPathProblems(actions));
        return problems;
    }

    /// <summary>Why the action's place in the sequence is not after InstallInitialize and before RemoveFiles and InstallFiles, where the helper still exists, or null.</summary>
    private static string? PlaceProblem(string[][] sequence, string place)
    {
        int? at = Number(place), initialize = SequenceOf(sequence, "InstallInitialize"), costFinalize = SequenceOf(sequence, "CostFinalize"), removeFiles = SequenceOf(sequence, "RemoveFiles"), installFiles = SequenceOf(sequence, "InstallFiles");
        if (initialize is null || costFinalize is null || removeFiles is null || installFiles is null) { return "The MSI's InstallExecuteSequence has no InstallInitialize, CostFinalize, RemoveFiles or InstallFiles."; }
        return at is { } n && n > Math.Max(initialize.Value, costFinalize.Value) && n < Math.Min(removeFiles.Value, installFiles.Value)
            ? null
            : $"{ActionName} is at sequence '{place}', not after InstallInitialize ({initialize}) and before RemoveFiles ({removeFiles}) and InstallFiles ({installFiles}), where the helper still exists.";
    }

    private static int? Number(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : null;

    private static int? SequenceOf(string[][] sequence, string action) => sequence.FirstOrDefault(s => s[0] == action) is { } row ? Number(row[2]) : null;

    /// <summary>
    /// Every action that runs as the system (deferred, no impersonation) and is given, by the type-51 action that sets its data, a folder the person decides
    /// (<see cref="PersonPaths"/>), each as a sentence. The data of a deferred action is the property of its own name, which a
    /// type-51 action sets: its Source is the deferred action's name and its Target the value.
    /// </summary>
    public static IEnumerable<string> PersonPathProblems(string[][] actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        foreach (string[] system in actions.Where(a => Number(a[1]) is { } type && (type & 1024) != 0 && (type & 2048) != 0))
        {
            // 51 is the base type (the low six bits); the flags above it (continue on error, run once, ...) do not change what it sets
            foreach (string[] setter in actions.Where(a => Number(a[1]) is { } t && (t & 63) == 51 && a[2] == system[0]))
            {
                string? path = PersonPaths.FirstOrDefault(p => setter[3].Contains(p, StringComparison.OrdinalIgnoreCase));
                if (path is not null) { yield return $"{setter[0]} gives {system[0]}, which runs as the system, {path}: a folder the person decides (sgc-labs/PuddleJumper#96)."; }
            }
        }
    }
}
