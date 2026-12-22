// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace PjPack;

/// <summary>
/// What keeps sharing from being left on with no app to stop it: at a complete removal Windows Installer itself stops and deletes the sharing service, if the
/// helper (<see cref="UninstallRemoval"/>), which runs first, has not. It needs no file of ours, so a helper that is gone, busy or cut short does not matter;
/// when Windows cannot do it, the removal fails (<c>installer\Package.wxs</c>; docs\packaging-puddle-jumper.md, "Uninstall and the proxy").
/// The row that names the service cannot say whose it is, so the two standard actions that read it carry the condition: the service's own registry key, which only
/// administrators can write, says Puddle Jumper made it, and it runs our sharing program. The MSI is held to these exact rows, and to no other row for a service.
/// </summary>
public static class ServiceRemoval
{
    /// <summary>The sharing service, as PuddleJumper.Core's SnowflakeProxy.ServiceName.</summary>
    public const string Service = "SgcSnowflake";

    /// <summary>32 (stop at an uninstall) + 128 (delete at an uninstall): nothing at an install (Microsoft Learn, "ServiceControl table").</summary>
    public const int Event = 32 + 128;

    /// <summary>Wait until the service has stopped (one that says it is still stopping is given longer), and fail when it has not.</summary>
    public const string Wait = "1";

    /// <summary>The standard actions that read the row, in the order Windows Installer asks for.</summary>
    public static IReadOnlyList<string> Actions { get; } = ["StopServices", "DeleteServices"];

    /// <summary>What the service's own key says: which app made it, and its command line. Searched for at every run (AppSearch).</summary>
    public const string AppProperty = "PJSHARINGAPP", ProgramProperty = "PJSHARINGPROGRAM";

    private const string Search = "AppSearch";

    /// <summary>The other tables a search can read from.</summary>
    private static readonly string[] OtherPlaces = ["CompLocator", "IniLocator", "DrLocator", "Signature"];

    /// <summary>The service's key, and the two values read from it.</summary>
    public const string Key = @"SYSTEM\CurrentControlSet\Services\" + Service, AppValue = "SgcApp", ProgramValue = "ImagePath";

    /// <summary>
    /// A complete removal, never the removal of the old version inside an update, of a service that is ours. A condition cannot hold a quotation mark
    /// (Microsoft Learn, "Conditional Statement Syntax"), so the command line is held to the program's place in it, not to all of it.
    /// </summary>
    public const string Condition = UninstallRemoval.Condition + " AND " + AppProperty + "=\"PuddleJumper\" AND " + ProgramProperty + "><\"\\SGC Labs\\Snowflake\\sgc-snowflake.exe\"";

    /// <summary>What is wrong with the rows, each as a sentence; empty when they are there exactly as designed. Fail closed, as <see cref="UninstallRemoval.Problems"/>.</summary>
    public static IReadOnlyList<string> Problems(IMsiTables msi)
    {
        ArgumentNullException.ThrowIfNull(msi);
        List<string> problems = [];
        string[][] rows = [.. msi.Rows("ServiceControl", "Name", "Event", "Arguments", "Wait", "Component_")];
        if (rows is not [var row]) { problems.Add($"The MSI has {rows.Length} rows in its ServiceControl table, not one: an uninstall could leave sharing on, or it changes another service."); }
        else
        {
            if (row[0] != Service) { problems.Add($"The ServiceControl row names the service '{row[0]}', not {Service}."); }
            if (row[1] != Event.ToString(CultureInfo.InvariantCulture)) { problems.Add($"The ServiceControl row has event {row[1]}, not {Event} (stop and delete, at an uninstall only)."); }
            if (row[2].Length > 0) { problems.Add($"The ServiceControl row gives the service arguments ('{row[2]}')."); }
            if (row[3] != Wait) { problems.Add($"The ServiceControl row has wait '{row[3]}', not {Wait}: a stop that failed would pass."); }
            // with the app's program: a component every install has and every complete removal takes away
            string app = msi.Rows("File", "File", "Component_").Where(f => ReleaseInspector.FileKeys(msi).Any(k => k.Key == f[0] && k.Path == @"current\" + PackFacts.MainExe)).Select(f => f[1]).FirstOrDefault(string.Empty);
            if (app.Length == 0 || row[4] != app) { problems.Add($"The ServiceControl row goes with the component '{row[4]}', not with {PackFacts.MainExe}'s."); }
            // 256: a 64-bit component and nothing more. One that is permanent is never removed, so its service step would never run (Microsoft Learn, "Component table")
            if (msi.Rows("Component", "Component", "Attributes", "Condition").Where(c => c[0] == app).ToArray() is not [[_, "256", ""]])
            {
                problems.Add($"{PackFacts.MainExe}'s component has a condition, or is not a plain 64-bit one: an uninstall could leave sharing on.");
            }
            if (msi.Rows("Condition").Count > 0) { problems.Add("The MSI has a Condition table that changes what is installed: an uninstall could leave sharing on."); }
        }

        string[][] sequence = [.. msi.Rows("InstallExecuteSequence", "Action", "Condition", "Sequence")];
        foreach (string action in Actions)
        {
            string[][] places = [.. sequence.Where(s => s[0] == action)];
            if (places is not [var placed]) { problems.Add($"{action} is {places.Length} times in the InstallExecuteSequence table, not once."); }
            else if (placed[1] != Condition) { problems.Add($"{action} runs on '{placed[1]}', not on {Condition}: it could take a service that is not ours, or take ours at an update."); }
            if (msi.Rows("InstallUISequence", "Action").Concat(msi.Rows("AdminExecuteSequence", "Action")).Concat(msi.Rows("AdvtExecuteSequence", "Action")).Any(r => r[0] == action))
            {
                problems.Add($"{action} is in another sequence than InstallExecuteSequence.");
            }
        }
        if (sequence.Where(s => s[0] == Search).ToArray() is not [[_, "", _]]) { problems.Add($"{Search} is not in the InstallExecuteSequence table once and with no condition: a quiet uninstall could not tell whose the service is, and would leave sharing on."); }
        foreach (string property in new[] { "REMOVE", "UPGRADINGPRODUCTCODE" })
        {
            if (InstallReady.Sets(msi, [.. msi.Rows("CustomAction", "Action", "Type", "Source", "Target")], property)) { problems.Add($"The MSI sets {property}: only Windows Installer may say what is a complete removal."); }
        }
        string[] order = [Search, UninstallRemoval.ActionName, .. Actions, "RemoveFiles"];
        int?[] at = [.. order.Select(a => sequence.FirstOrDefault(s => s[0] == a) is { } found && int.TryParse(found[2], NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : (int?)null)];
        if (at.Any(n => n is null) || at.Zip(at.Skip(1)).Any(pair => pair.First >= pair.Second)) { problems.Add($"The order is not {string.Join(", ", order)}: the helper goes first, and nothing is removed from under a service that is on."); }

        problems.AddRange(SearchProblems(msi, AppProperty, AppValue));
        problems.AddRange(SearchProblems(msi, ProgramProperty, ProgramValue));
        return problems;
    }

    /// <summary>
    /// The MSI reads a property from the service's key, as it stands and in the 64-bit registry, and from no other place. It is carried over from the search of a run that shows
    /// Windows Installer's own window (SecureCustomProperties): the search is not made twice (Microsoft Learn, "AppSearch action"). An administrator can still give it on the
    /// command line, where it counts when the key has no such value; they could delete any service themselves.
    /// </summary>
    private static IEnumerable<string> SearchProblems(IMsiTables msi, string property, string value)
    {
        string[][] searches = [.. msi.Rows("AppSearch", "Property", "Signature_").Where(r => r[0] == property)];
        string[][] places = searches is [var search] ? [.. msi.Rows("RegLocator", "Signature_", "Root", "Key", "Name", "Type").Where(r => r[0] == search[1])] : [];
        bool elsewhere = searches.Any(s => OtherPlaces.Any(table => msi.Rows(table, table == "Signature" ? "Signature" : "Signature_").Any(r => r[0] == s[1])));
        if (elsewhere || places is not [var place] || place[1] != "2" || place[2] != Key || place[3] != value || place[4] != "18")
        {
            yield return $"{property} is not read from {value} in HKLM\\{Key}, once and as it stands: an uninstall could not tell whose the service is.";
        }
        string secure = msi.Rows("Property", "Property", "Value").FirstOrDefault(p => p[0] == "SecureCustomProperties") is { } listed ? listed[1] : string.Empty;
        if (!secure.Split(';').Contains(property, StringComparer.Ordinal)) { yield return $"{property} is not in SecureCustomProperties: a run with a window would lose it, and leave sharing on."; }
        if (InstallReady.Sets(msi, [.. msi.Rows("CustomAction", "Action", "Type", "Source", "Target")], property, searchToo: false)) { yield return $"The MSI sets {property} itself, and not from the service's own key."; }
    }
}
