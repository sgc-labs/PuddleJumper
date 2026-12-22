// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Globalization;
using System.IO;
using System.Text;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// Saves a text log file: the helper's masked log, then what Windows and the sharing program report (<see cref="PuddleJumper.Core.SharingRecord"/>). Nothing is sent.
/// Needs no administrator rights: both parts hold only words from fixed lists, and the log is read only when its folder is writable by administrators alone.
/// </summary>
internal static class SupportReportFile
{
    /// <summary>The label on the button in About, and the title of the save box.</summary>
    internal const string ButtonLabel = "Save a log file";

    /// <summary>The button's help text in About: what the file is and that nothing is sent (it is true: the file is only written where the person chooses).</summary>
    internal const string WhatItIs = "A text file for someone helping you. Nothing is sent.";

    /// <summary>Said when the helper recorded nothing and logs are turned off in Settings. With logs on there is always a file to save.</summary>
    internal const string NothingBecauseOff = "Nothing to save. Logs are turned off in Settings.";

    /// <summary>Said when the file was written. Keep this text true to the file: it holds only what
    /// <see cref="SupportReport"/> and <see cref="PuddleJumper.Core.SharingRecord"/> write, and nothing else of the PC
    /// (no folders, account or computer names, or addresses). Nothing was sent.</summary>
    internal const string Saved = "Saved. It says what was done and when, and how sharing has run. It has no folders, account or computer names, or addresses.";

    /// <summary>Said when the file could not be written where the person chose.</summary>
    internal const string NotSaved = "The log file could not be saved there. Try another folder.";

    /// <summary>The name offered in the save box.</summary>
    internal const string SuggestedName = "Puddle Jumper log file.txt";

    /// <summary>
    /// Opens the save box in Documents rather than the program's folder in Program Files, where a standard user may not save.
    /// Null if Windows gives no Documents folder; the box then chooses.
    /// </summary>
    internal static string? StartFolder(string documents) => string.IsNullOrWhiteSpace(documents) ? null : documents;

    /// <summary>The app's name as the report prints it.</summary>
    internal const string AppName = "Puddle Jumper";

    /// <summary>In the file in place of the helper's part, when there is no log of the helper's, it could not be read safely, or it holds no run.</summary>
    internal const string NoHelperLog = "There is no log to read of what the helper that makes changes on this PC did.";

    /// <summary>
    /// The helper's report followed by the sharing program's part. A new install's helper has recorded nothing, and an ordinary Start or Stop does not use it:
    /// the sharing program's part is still made then. Null only when the helper has nothing to report and logs are turned off.
    /// </summary>
    /// <param name="logsOff">Whether logs are turned off in Settings; asked only when the helper has nothing to report.</param>
    /// <param name="check">Folder trust check; tests may replace it.</param>
    /// <param name="sharing">Builds the sharing program's part; tests may replace it.</param>
    internal static string? Make(string helperFolder, string version, DateTime nowUtc, Func<bool> logsOff, Func<string, string?>? check = null, Func<string>? sharing = null)
    {
        string? helper = SupportReport.Build(SupportLogStore.ReadFrom(helperFolder, check), AppName, version, nowUtc);
        if (helper is null && logsOff()) { return null; }
        return (helper ?? WithoutHelper(version, nowUtc)) + (sharing ?? PuddleJumper.Core.SharingRecord.ThisPc)();
    }

    /// <summary>The first lines as <see cref="SupportReport"/> writes them, then that there is no log of the helper's.</summary>
    private static string WithoutHelper(string version, DateTime nowUtc) =>
        $"Log file from {AppName}, version {version}\r\nMade {nowUtc.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture)} UTC\r\n\r\n{NoHelperLog}\r\n";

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
