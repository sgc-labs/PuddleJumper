// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace PjPack;

/// <summary>
/// How Puddle Jumper's MSI closes an open copy of the app before it replaces or removes its files (sgc-labs/PuddleJumper#139; <c>installer\Package.wxs</c>;
/// docs\decisions.md): WiX's own <c>util:CloseApplication</c>. Its immediate action asks every window of every copy on the installing
/// person's desktop to end its session, then waits; the deferred action it writes to the install's script ends, as the system, any copy still running,
/// in any session. That action does not wait for the copies it ended to be gone, so a second row makes it wait (sgc-labs/PuddleJumper#321). These are the rules the built MSI is held to (WiX's util extension 7.0.1, its source CloseApps.cpp and UtilExtension_Platform.wxi),
/// so a change to the WiX source that breaks one fails the pack.
/// </summary>
public static class AppClose
{
    /// <summary>The table WiX's util extension keeps the programs to close in.</summary>
    public const string Table = "Wix4CloseApplication";

    /// <summary>The immediate action: sends the messages, waits, and writes the deferred one to the script.</summary>
    public const string ActionName = "Wix4CloseApplications_X64";

    /// <summary>The deferred action, run as the system from the script: ends any copy still running.</summary>
    public const string DeferredName = "Wix4CloseApplicationsDeferred_X64";

    /// <summary>WiX's action, pulled in with the other two, that asks for a restart only when the deferred one found a reason to (never here: no restart is asked).</summary>
    public const string RebootCheckName = "Wix4CheckRebootRequired_X64";

    /// <summary>The DLL in the MSI's Binary table that the three actions run from. It is not installed.</summary>
    public const string BinaryName = "Wix4UtilCA_X64";

    /// <summary>Every custom action the closing brings into the MSI.</summary>
    public static IReadOnlyList<string> Actions { get; } = [ActionName, DeferredName, RebootCheckName];

    /// <summary>
    /// 1 (a DLL in the Binary table) for the immediate action; 1 + 1024 (deferred) + 2048 (no impersonation: as the system) for the deferred one; 1 + 64
    /// (continue on failure) for the restart check (Microsoft Learn, "Custom Action Types", "Custom Action In-Script Execution Options").
    /// </summary>
    public static IReadOnlyDictionary<string, int> ActionTypes { get; } = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        [ActionName] = 1, [DeferredName] = 1 + 1024 + 2048, [RebootCheckName] = 1 + 64,
    };

    /// <summary>Each action's entry point in WiX's DLL (the CustomAction table's Target column; UtilExtension_Platform.wxi).</summary>
    public static IReadOnlyDictionary<string, string> EntryPoints { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [ActionName] = "WixCloseApplications", [DeferredName] = "WixCloseApplicationsDeferred", [RebootCheckName] = "WixCheckRebootRequired",
    };

    /// <summary>The program closed, by its file name.</summary>
    public const string Target = PackFacts.MainExe;

    /// <summary>EndSessionMessage: WM_QUERYENDSESSION, then WM_ENDSESSION, with ENDSESSION_CLOSEAPP (CloseApps.cpp, CLOSEAPP_ATTRIBUTE_ENDSESSIONMESSAGE).</summary>
    public const int EndSessionMessage = 0x8;

    /// <summary>
    /// ElevatedEndSessionMessage, the second row's only attribute (CLOSEAPP_ATTRIBUTE_ELEVATEDENDSESSIONMESSAGE): the deferred action sends the message to any window it can still
    /// reach, then waits for every copy to be gone, the ones the first row ended included. Without it Windows Installer can meet a file a copy still holds, and asks for a restart.
    /// With TerminateProcess or RebootPrompt beside it the row would act on the first row's process numbers, which WiX does not clear between rows.
    /// </summary>
    public const int WaitForClosed = 0x10;

    /// <summary>TerminateProcess: any copy still running is ended by the deferred action (CLOSEAPP_ATTRIBUTE_TERMINATEPROCESS).</summary>
    public const int TerminateProcess = 0x20;

    /// <summary>
    /// What must not be set in the first row: WM_CLOSE (0x1: the app's window only hides to the tray), RebootPrompt (0x2: the deferred action would ask for a restart instead
    /// of ending the copy), the elevated messages (0x4, 0x10: the copies on the person's desktop have been asked already) and PromptToContinue (0x40: a question the
    /// setup window never shows).
    /// </summary>
    public const int Forbidden = 0x1 | 0x2 | 0x4 | 0x10 | 0x40;

    /// <summary>
    /// The timeout, in milliseconds (WiX keeps the seconds given as milliseconds): each message to each of the app's windows may take up to this long, then
    /// the asked copies are given up to this long to end. Any copy still running is ended later, when the deferred action runs.
    /// </summary>
    public const int TimeoutMilliseconds = 5000;

    /// <summary>How long the second row waits, at most, for the copies to be gone, in milliseconds.</summary>
    public const int WaitMilliseconds = 10000;

    /// <summary>The exit code an ended copy is given.</summary>
    public const int TerminateExitCode = 1;

    /// <summary>
    /// What is wrong with the closing in these tables, each as a sentence; empty when it is there exactly as designed. Fail closed: a missing or third row,
    /// another program, a condition, a missing or forbidden setting, another wait, another type or another place is a problem.
    /// </summary>
    public static IReadOnlyList<string> Problems(IMsiTables msi)
    {
        ArgumentNullException.ThrowIfNull(msi);
        List<string> problems = [];
        string[][] rows = [.. msi.Rows(Table, "CloseApplication", "Target", "Condition", "Attributes", "TerminateExitCode", "Timeout", "Sequence", "Property")];
        if (rows.Length != 2 || rows.Any(r => Number(r[6]) is null) || Number(rows[0][6]) == Number(rows[1][6]))
        {
            problems.Add($"The MSI has {rows.Length} rows in {Table}, not 2 in a set order for {Target}: an open copy of the app would not be closed, and gone, before its files are replaced (#139, #321).");
        }
        else
        {
            if (rows.Any(r => r[7].Length > 0)) { problems.Add($"{Table} sets a property of the MSI: none is designed."); }
            rows = [.. rows.OrderBy(r => Number(r[6]))];   // the order the action takes them in
            string[] row = rows[0], wait = rows[1];
            if (!string.Equals(row[1], Target, StringComparison.OrdinalIgnoreCase)) { problems.Add($"{Table} closes '{row[1]}', not {Target}."); }
            if (row[2].Length > 0) { problems.Add($"{Table} closes {Target} only when '{row[2]}': it must close it every time."); }
            int attributes = Number(row[3]) ?? -1;
            if (attributes < 0 || (attributes & EndSessionMessage) == 0) { problems.Add($"{Table} does not ask the app to end its session (attributes '{row[3]}'): the open copy is not asked to close."); }
            if (attributes < 0 || (attributes & TerminateProcess) == 0) { problems.Add($"{Table} does not end a copy still running (attributes '{row[3]}'): a copy in another session would keep running."); }
            if (attributes < 0 || (attributes & Forbidden) != 0) { problems.Add($"{Table} has attributes '{row[3]}': a restart prompt, WM_CLOSE, an elevated message or a question to continue is not designed."); }
            if (Number(row[4]) != TerminateExitCode) { problems.Add($"{Table} ends the app with exit code '{row[4]}', not {TerminateExitCode}."); }
            if (Number(row[5]) != TimeoutMilliseconds) { problems.Add($"{Table} waits '{row[5]}' ms, not {TimeoutMilliseconds}."); }
            if (!string.Equals(wait[1], Target, StringComparison.OrdinalIgnoreCase) || wait[2].Length > 0 || Number(wait[3]) != WaitForClosed || Number(wait[5]) != WaitMilliseconds)
            {
                problems.Add($"{Table} does not wait for {Target} to be gone after ending it (target '{wait[1]}', condition '{wait[2]}', attributes '{wait[3]}', wait '{wait[5]}' ms): a file still held would ask for a restart.");
            }
        }

        string[][] actions = [.. msi.Rows("CustomAction", "Action", "Type", "Source", "Target")];
        foreach ((string name, int type) in ActionTypes)
        {
            string[]? action = actions.FirstOrDefault(a => a[0] == name);
            if (action is null) { problems.Add($"The MSI has no {name} custom action."); continue; }
            if (action[1] != type.ToString(CultureInfo.InvariantCulture)) { problems.Add($"{name} has type {action[1]}, not {type}."); }
            if (action[2] != BinaryName) { problems.Add($"{name} runs from '{action[2]}', not WiX's {BinaryName}."); }
            if (action[3] != EntryPoints[name]) { problems.Add($"{name} runs '{action[3]}' in {BinaryName}, not {EntryPoints[name]}."); }
        }

        string[][] sequence = [.. msi.Rows("InstallExecuteSequence", "Action", "Condition", "Sequence")];
        if (sequence.FirstOrDefault(s => s[0] == DeferredName) is not null) { problems.Add($"{DeferredName} is in the InstallExecuteSequence table: only {ActionName} may write it to the script."); }
        if (sequence.FirstOrDefault(s => s[0] == ActionName) is not { } placed) { problems.Add($"{ActionName} is not in the InstallExecuteSequence table: the app would never be closed."); }
        else
        {
            if (placed[1].Length > 0) { problems.Add($"{ActionName} runs only when '{placed[1]}': it must run every time."); }
            if (PlaceProblem(sequence, placed[2]) is { } place) { problems.Add(place); }
        }
        return problems;
    }

    /// <summary>
    /// Why the immediate action's place is not after RemoveExistingProducts (nothing that writes to the script may come between InstallInitialize and it:
    /// ICE63) and before RemoveFiles and InstallFiles, or null.
    /// </summary>
    private static string? PlaceProblem(string[][] sequence, string place)
    {
        int? at = Number(place), initialize = SequenceOf(sequence, "InstallInitialize"), existing = SequenceOf(sequence, "RemoveExistingProducts"),
            removeFiles = SequenceOf(sequence, "RemoveFiles"), installFiles = SequenceOf(sequence, "InstallFiles");
        if (initialize is null || existing is null || removeFiles is null || installFiles is null) { return "The MSI's InstallExecuteSequence has no InstallInitialize, RemoveExistingProducts, RemoveFiles or InstallFiles."; }
        return at is { } n && n > Math.Max(initialize.Value, existing.Value) && n < Math.Min(removeFiles.Value, installFiles.Value)
            ? null
            : $"{ActionName} is at sequence '{place}', not after InstallInitialize ({initialize}) and RemoveExistingProducts ({existing}) and before RemoveFiles ({removeFiles}) and InstallFiles ({installFiles}).";
    }

    private static int? Number(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : null;

    private static int? SequenceOf(string[][] sequence, string action) => sequence.FirstOrDefault(s => s[0] == action) is { } row ? Number(row[2]) : null;
}
