// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// Saves a text record for troubleshooting: the helper's masked log, then what Windows and the sharing program report (<see cref="PuddleJumper.Core.SharingRecord"/>). Nothing is sent.
/// Needs no administrator rights: both parts hold only words from fixed lists, and the log is read only when its folder is writable by administrators alone.
/// </summary>
internal static class SupportReportFile
{
    /// <summary>The label on the button in About, and the title of the save box.</summary>
    internal const string ButtonLabel = "Save a record for troubleshooting";

    /// <summary>The one line under the button in About: what the file is and that nothing is sent (it is true: the file is only written where the person chooses).</summary>
    internal const string WhatItIs = "Saves a text file about setup and sharing on this PC, for someone helping you. Nothing is sent.";

    /// <summary>Said when there is no log, it could not be read safely, or it holds no run.</summary>
    internal const string NothingYet = "Puddle Jumper has not recorded anything yet.";

    /// <summary>Said instead when there is nothing recorded because the person turned logs off in Settings (issue sgc-labs/Chappaai#202): it says why and where to change it.</summary>
    internal const string NothingBecauseOff = "Logs are turned off in Settings, so Puddle Jumper has recorded nothing. Turn them on there to have a record next time.";

    /// <summary>Said when the file was written. True to the record: it says what was done and when (<see cref="SupportReport"/>) and how sharing has run (<see cref="PuddleJumper.Core.SharingRecord"/>), and holds nothing else of the PC. Nothing was sent.</summary>
    internal const string Saved = "Saved. Nothing was sent. You can give that file to whoever is helping you. It says what was done and when and how sharing has run, and has no folders, account or computer names or addresses in it.";

    /// <summary>Said when the file could not be written where the person chose.</summary>
    internal const string NotSaved = "The record could not be saved there. Try another folder.";

    /// <summary>The name offered in the save box.</summary>
    internal const string SuggestedName = "Puddle Jumper record for troubleshooting.txt";

    /// <summary>
    /// The folder the save box opens in: the person's Documents, so it never opens in the program's own folder (Program Files, where a standard user may
    /// not save and where Windows would then offer its own "save in Documents instead" question). Null if Windows gives none: the box then chooses.
    /// </summary>
    internal static string? StartFolder(string documents) => string.IsNullOrWhiteSpace(documents) ? null : documents;

    /// <summary>The app's name as the report prints it.</summary>
    internal const string AppName = "Puddle Jumper";

    /// <summary>
    /// The helper's report followed by the sharing program's part, or null when the helper has nothing to report, so no record is made with logs off.
    /// </summary>
    /// <param name="check">Folder trust check; tests may replace it.</param>
    /// <param name="sharing">Builds the sharing program's part; tests may replace it.</param>
    internal static string? Make(string helperFolder, string version, DateTime nowUtc, Func<string, string?>? check = null, Func<string>? sharing = null) =>
        SupportReport.Build(SupportLogStore.ReadFrom(helperFolder, check), AppName, version, nowUtc) is { } helper
            ? helper + (sharing ?? PuddleJumper.Core.SharingRecord.ThisPc)()
            : null;

    /// <summary>Writes the report as plain text (ASCII, so any editor opens it); the sentence to show the person.</summary>
    internal static string Write(string path, string report)
    {
        try
        {
            File.WriteAllText(path, report, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return Saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return NotSaved;
        }
    }
}
