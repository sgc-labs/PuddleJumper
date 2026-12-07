// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;

namespace PjPack;

/// <summary>
/// The installer's refusal of a Windows 10 that is missing its updates (sgc-labs/PuddleJumper#92). .NET 9 and later mark a program as built for the processor's
/// shadow stack (CET), and on a CET-capable processor the runtime ends the program at once, before any of its code runs, when Windows' own ntdll.dll is older
/// than the one that fixed CET for it, 10.0.19041.5007 (dotnet/runtime#110920; seen on Windows 10 22H2 build 19045.2965, which closed at start, and
/// 19045.6456, which runs). The app cannot say so itself, so the MSI does: Windows Installer reads the build and the update number (UBR) from the registry
/// (AppSearch with two RegLocator rows), and a launch condition stops the install with plain words when they say Windows 10 (builds 19041 to 19045, which share
/// one ntdll.dll and one numbering of updates) with an update older than 5007. An update carries every earlier one, so a lower number cannot have the fix.
/// <para>
/// Not ntdll.dll's own version: inside an install Windows Installer runs as for Windows 8.1 (VersionNT 603) and reads the system's files as version 6, so a search
/// for 10.0.19041.5007 found nothing even on a Windows 10 that has it, and would refuse every PC, Windows 11 too (seen in the Windows 10 test VM, 7 Dec 2026). The
/// registry is read as it is.
/// </para>
/// <para>
/// It refuses only what the registry says: any other build, or a missing value, passes. The condition can only compare the update number as text (a raw read gives
/// "#6456"), which orders as numbers do while both have four digits, as Windows 10's numbers have since build 19045 began at 2006 (6456 in December 2026). A
/// fifth digit, 10000 or more, would be refused wrongly; at the pace of 2024 to 2026 (about 55 a month) that is more than five years away. A three-digit number
/// (an update from 2020, long out of support) may pass, as it would have before this check. A repair or a removal (<c>Installed</c>) is never stopped. vpk's MSI has none of the tables (Signature, left empty, RegLocator and AppSearch), so PjPack makes them, with their rows in the MSI's
/// _Validation table, and runs AppSearch in the install itself as well as in its pages, so a silent install checks too.
/// </para>
/// </summary>
public static class WindowsUpdatesCheck
{
    /// <summary>The property AppSearch sets to the build (<c>CurrentBuildNumber</c>, text such as 19045).</summary>
    public const string BuildProperty = "PJ_WINDOWS_BUILD";

    /// <summary>The property AppSearch sets to the update number (<c>UBR</c>, a number, which a raw registry read writes as <c>#6456</c>).</summary>
    public const string UpdateProperty = "PJ_WINDOWS_UBR";

    /// <summary>The RegLocator rows' keys.</summary>
    public const string BuildKey = "PjWindowsBuild", UpdateKey = "PjWindowsUbr";

    /// <summary>Where Windows keeps both values, under HKEY_LOCAL_MACHINE.</summary>
    public const string RegistryKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    /// <summary>Root 2, HKEY_LOCAL_MACHINE.</summary>
    public const int Root = 2;

    /// <summary>Type 2 (the value as it is) + 16 (the 64-bit registry: the MSI is for 64-bit Windows only).</summary>
    public const int Type = 2 + 16;

    /// <summary>The first and last build of Windows 10 version 2004 to 22H2, which take the same updates.</summary>
    public const int FirstBuild = 19041, LastBuild = 19045;

    /// <summary>The first update number whose ntdll.dll has the fix (10.0.19041.5007).</summary>
    public const int FirstFixedUpdate = 5007;

    /// <summary>
    /// Install unless it is a Windows 10 known to lack the update: a repair or a removal is never stopped, and nor is a PC whose values are missing or not what is
    /// expected.
    /// </summary>
    public static string Condition { get; } = string.Create(CultureInfo.InvariantCulture,
        $"Installed OR NOT ({BuildProperty} >= {FirstBuild} AND {BuildProperty} <= {LastBuild} AND {UpdateProperty} >= \"#1000\" AND {UpdateProperty} < \"#{FirstFixedUpdate}\")");

    /// <summary>What Windows Installer shows when it stops, in a box with an OK button, before anything is installed.</summary>
    public const string Message = "Puddle Jumper needs the latest Windows updates. Open Settings, choose Update & Security, then Windows Update, and install all the updates. Restart the PC, then run this installer again.";

    /// <summary>Where AppSearch goes in a sequence that lacks it: after FindRelatedProducts (25), before LaunchConditions (100), as Windows Installer's own order has it.</summary>
    public const int Sequence = 50;

    private static readonly string[] Sequences = ["InstallUISequence", "InstallExecuteSequence"];

    /// <summary>A table PjPack makes: its columns as Windows Installer creates them, and its rows in _Validation (Table, Column, Nullable, MinValue, MaxValue, KeyTable, KeyColumn, Category, Set, Description; empty is none) as Windows Installer's own schema has them.</summary>
    private sealed record Table(string Name, string Columns, string[][] Validation);

    private static readonly Table[] Tables =
    [
        // left empty: AppSearch looks every search up in it to know whether it is for a file, and fails with error 2228 when the MSI has no such table (seen 7 Dec 2026)
        new("Signature", "`Signature` CHAR(72) NOT NULL, `FileName` CHAR(255) NOT NULL, `MinVersion` CHAR(20), `MaxVersion` CHAR(20), `MinSize` LONG, `MaxSize` LONG, `MinDate` LONG, `MaxDate` LONG, `Languages` CHAR(255) PRIMARY KEY `Signature`",
        [
            ["Signature", "Signature", "N", "", "", "", "", "Identifier", "", "The table key. The Signature represents a unique file signature."],
            ["Signature", "FileName", "N", "", "", "", "", "Filename", "", "The name of the file. This may contain a \"short name|long name\" pair."],
            ["Signature", "MinVersion", "Y", "", "", "", "", "Text", "", "The minimum version of the file."],
            ["Signature", "MaxVersion", "Y", "", "", "", "", "Text", "", "The maximum version of the file."],
            ["Signature", "MinSize", "Y", "0", "2147483647", "", "", "", "", "The minimum size of the file."],
            ["Signature", "MaxSize", "Y", "0", "2147483647", "", "", "", "", "The maximum size of the file."],
            ["Signature", "MinDate", "Y", "0", "2147483647", "", "", "", "", "The minimum creation date of the file."],
            ["Signature", "MaxDate", "Y", "0", "2147483647", "", "", "", "", "The maximum creation date of the file."],
            ["Signature", "Languages", "Y", "", "", "", "", "Language", "", "The languages supported by the file."],
        ]),
        new("RegLocator", "`Signature_` CHAR(72) NOT NULL, `Root` SHORT NOT NULL, `Key` CHAR(255) NOT NULL, `Name` CHAR(255), `Type` SHORT PRIMARY KEY `Signature_`",
        [
            ["RegLocator", "Signature_", "N", "", "", "", "", "Identifier", "", "The table key. The Signature_ represents a unique file signature and is also the foreign key in the Signature table. If the type is 0, the registry values refers a directory, and _Signature is not a foreign key."],
            ["RegLocator", "Root", "N", "0", "3", "", "", "", "", "The predefined root key for the registry value, one of rrkEnum."],
            ["RegLocator", "Key", "N", "", "", "", "", "RegPath", "", "The key for the registry value."],
            ["RegLocator", "Name", "Y", "", "", "", "", "Formatted", "", "The registry value name."],
            ["RegLocator", "Type", "Y", "0", "18", "", "", "", "", "An integer value that determines if the registry value is a filename or a directory location or to be used as is w/o interpretation."],
        ]),
        new("AppSearch", "`Property` CHAR(72) NOT NULL, `Signature_` CHAR(72) NOT NULL PRIMARY KEY `Property`, `Signature_`",
        [
            ["AppSearch", "Property", "N", "", "", "", "", "Identifier", "", "The property associated with a Signature"],
            ["AppSearch", "Signature_", "N", "", "", "Signature;RegLocator;IniLocator;DrLocator;CompLocator", "1", "Identifier", "", "The Signature_ represents a unique file signature and is also the foreign key in the Signature, RegLocator, IniLocator, CompLocator and the DrLocator tables."],
        ]),
    ];

    private static readonly string[] ValidationColumns = ["Table", "Column", "Nullable", "MinValue", "MaxValue", "KeyTable", "KeyColumn", "Category", "Set", "Description"];

    /// <summary>Each search: the property, its RegLocator row (Signature_, Root, Key, Name, Type).</summary>
    private static readonly (string Property, string[] Locator)[] Searches =
    [
        (BuildProperty, [BuildKey, Root.ToString(CultureInfo.InvariantCulture), RegistryKey, "CurrentBuildNumber", Type.ToString(CultureInfo.InvariantCulture)]),
        (UpdateProperty, [UpdateKey, Root.ToString(CultureInfo.InvariantCulture), RegistryKey, "UBR", Type.ToString(CultureInfo.InvariantCulture)]),
    ];

    private static string[][] Locators(IMsiTables msi, string key) => [.. msi.Rows("RegLocator", "Signature_", "Root", "Key", "Name", "Type").Where(r => r[0] == key)];

    private static string[][] SearchesFor(IMsiTables msi, string property, string key) => [.. msi.Rows("AppSearch", "Property", "Signature_").Where(r => r[0] == property || r[1] == key)];

    private static string[][] Conditions(IMsiTables msi) => [.. msi.Rows("LaunchCondition", "Condition", "Description").Where(r => r[0] == Condition)];

    private static string[][] ValidationRows(IMsiTables msi, string table) => [.. msi.Rows("_Validation", ValidationColumns).Where(r => r[0] == table)];

    private static int? SequenceOf(IMsiTables msi, string sequence, string action) =>
        msi.Rows(sequence, "Action", "Sequence").FirstOrDefault(s => s[0] == action) is { } row && int.TryParse(row[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int n) ? n : null;

    /// <summary>Why the MSI is not one the check can be added to as designed, or null. Nothing here depends on whether the check is there yet.</summary>
    private static string? Refusal(IMsiTables msi)
    {
        foreach ((string property, string[] locator) in Searches)
        {
            if (msi.Rows("Property", "Property").Any(p => p[0] == property)) { return $"The MSI sets {property} in its Property table: the check would not read Windows' own value."; }
            if (msi.Rows("CustomAction", "Action", "Source").FirstOrDefault(a => a[1] == property) is { } setter) { return $"The MSI's action {setter[0]} sets {property}: the check would not read Windows' own value."; }
            string[][] locators = Locators(msi, locator[0]), searches = SearchesFor(msi, property, locator[0]);
            if (msi.Rows("Signature", "Signature").Any(r => r[0] == locator[0])) { return $"The MSI has a Signature row called {locator[0]}: Windows Installer would take the value for a file's path and look for that file."; }
            if (locators.Length > 0 && !locators[0].SequenceEqual(locator)) { return $"The MSI already has a RegLocator row called {locator[0]} that is not the one PjPack adds."; }
            if (searches.Length > 1 || (searches.Length == 1 && !searches[0].SequenceEqual([property, locator[0]]))) { return $"The MSI already searches for {property} or {locator[0]} in another way."; }
        }
        foreach (string sequence in Sequences)
        {
            int? launch = SequenceOf(msi, sequence, "LaunchConditions");
            if (launch is null) { return $"The MSI's {sequence} has no LaunchConditions: nothing would stop the install."; }
            int? search = SequenceOf(msi, sequence, "AppSearch");
            if (search is not null && search >= launch) { return $"The MSI's {sequence} runs AppSearch ({search}) after LaunchConditions ({launch}): the check would see no values and let every install through."; }
            if (search is null && (Sequence >= launch || msi.Rows(sequence, "Action", "Sequence").Any(s => s[1] == Sequence.ToString(CultureInfo.InvariantCulture))))
            {
                return $"The MSI's {sequence} has no room for AppSearch at {Sequence}, before LaunchConditions ({launch}).";
            }
        }
        if (Conditions(msi) is { Length: > 0 } conditions && conditions[0][1] != Message) { return "The MSI already has the launch condition with other words."; }
        foreach (Table table in Tables)
        {
            foreach (string[] row in ValidationRows(msi, table.Name))
            {
                if (!table.Validation.Any(v => v.SequenceEqual(row))) { return $"The MSI's _Validation table describes {table.Name}.{row[1]} otherwise than Windows Installer's own schema."; }
            }
        }
        return null;
    }

    /// <summary>
    /// Adds the check unless it is there exactly as it must be. Returns true when it changed the tables (and committed them). Throws <see cref="InvalidOperationException"/>,
    /// with nothing changed, when the MSI is not one the check can be added to as designed.
    /// </summary>
    public static bool Apply(IMsiEditor msi)
    {
        ArgumentNullException.ThrowIfNull(msi);
        if (Refusal(msi) is { } why) { throw new InvalidOperationException(why); }
        bool changed = false;
        bool validation = msi.HasTable("_Validation");
        foreach (Table table in Tables)
        {
            if (!msi.HasTable(table.Name))
            {
                msi.CreateTable(table.Name, table.Columns);
                changed = true;
            }
            if (!validation) { continue; }
            string[][] there = ValidationRows(msi, table.Name);
            foreach (string[] row in table.Validation.Where(v => !there.Any(t => t[1] == v[1])))
            {
                List<(string Column, object Value)> values = [];
                for (int i = 0; i < ValidationColumns.Length; i++)
                {
                    if (row[i].Length == 0) { continue; }   // an empty one is left null, as the schema's own rows have it
                    bool number = ValidationColumns[i] is "MinValue" or "MaxValue" or "KeyColumn";
                    values.Add((ValidationColumns[i], number ? int.Parse(row[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture) : row[i]));
                }
                msi.Insert("_Validation", [.. values]);
                changed = true;
            }
        }
        foreach ((string property, string[] locator) in Searches)
        {
            if (Locators(msi, locator[0]).Length == 0)
            {
                msi.Insert("RegLocator", ("Signature_", locator[0]), ("Root", Root), ("Key", locator[2]), ("Name", locator[3]), ("Type", Type));
                changed = true;
            }
            if (SearchesFor(msi, property, locator[0]).Length == 0)
            {
                msi.Insert("AppSearch", ("Property", property), ("Signature_", locator[0]));
                changed = true;
            }
        }
        if (Conditions(msi).Length == 0)
        {
            msi.Insert("LaunchCondition", ("Condition", Condition), ("Description", Message));
            changed = true;
        }
        foreach (string sequence in Sequences.Where(s => SequenceOf(msi, s, "AppSearch") is null))
        {
            msi.Insert(sequence, ("Action", "AppSearch"), ("Sequence", Sequence));
            changed = true;
        }
        if (changed) { msi.Commit(); }
        return changed;
    }

    /// <summary>What is wrong with the check in these tables, each as a sentence; empty when it is there exactly as designed.</summary>
    public static IReadOnlyList<string> Problems(IMsiTables msi)
    {
        ArgumentNullException.ThrowIfNull(msi);
        List<string> problems = [];
        if (Refusal(msi) is { } why) { problems.Add(why); }
        foreach ((string property, string[] locator) in Searches)
        {
            string[][] locators = Locators(msi, locator[0]), searches = SearchesFor(msi, property, locator[0]);
            if (locators.Length != 1 || !locators[0].SequenceEqual(locator)) { problems.Add($"The MSI does not read {locator[3]} from HKEY_LOCAL_MACHINE\\{RegistryKey} as it is (its RegLocator row {locator[0]}): an out-of-date Windows 10 would install an app that closes at start (sgc-labs/PuddleJumper#92)."); }
            if (searches.Length != 1 || !searches[0].SequenceEqual([property, locator[0]])) { problems.Add($"The MSI's AppSearch does not set {property} from {locator[0]}."); }
        }
        string[][] conditions = Conditions(msi);
        if (conditions.Length != 1 || conditions[0][1] != Message) { problems.Add($"The MSI has no launch condition '{Condition}' with the words for an out-of-date Windows."); }
        foreach (string sequence in Sequences)
        {
            int? search = SequenceOf(msi, sequence, "AppSearch"), launch = SequenceOf(msi, sequence, "LaunchConditions");
            if (search is null || launch is null || search >= launch) { problems.Add($"The MSI's {sequence} does not run AppSearch before LaunchConditions: {(sequence == "InstallExecuteSequence" ? "a silent install" : "an install from its pages")} would not be checked."); }
        }
        if (msi.Rows("_Validation", "Table").Count > 0)
        {
            foreach (Table table in Tables)
            {
                string[][] there = ValidationRows(msi, table.Name);
                if (there.Length != table.Validation.Length || !table.Validation.All(v => there.Any(t => t.SequenceEqual(v)))) { problems.Add($"The MSI's _Validation table does not describe {table.Name} as Windows Installer's own schema does."); }
            }
        }
        return problems;
    }

    /// <summary>Adds the check to an MSI file, on a copy that is checked before it replaces the original (<see cref="MsiPatch.PatchFile"/>).</summary>
    /// <returns>True when the MSI was changed, false when it already had the check.</returns>
    public static bool PatchFile(string msiPath, Func<string, IMsiEditor> openForWrite, Func<string, IMsiTables> openForRead) =>
        MsiPatch.PatchFile(msiPath, Apply, Problems, openForWrite, openForRead);
}
