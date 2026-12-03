// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Text;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// "Save a support report" (issue #180): the report of what the app's elevated helper did, made from the helper's masked log, written to a file the
/// person chooses. Nothing here needs administrator approval: the log is readable by every account (it holds only words from a fixed list), and it is
/// read only when the folder it is in can be changed by administrators alone.
/// </summary>
internal static class SupportReportFile
{
    /// <summary>Said when there is no log, it could not be read safely, or it holds no run.</summary>
    internal const string NothingYet = "Puddle Jumper has not recorded anything to report yet.";

    /// <summary>Said instead when there is nothing to report because the person turned logs off in Settings (issue #202): it says why and where to change it.</summary>
    internal const string NothingBecauseOff = "Logs are turned off in Settings, so Puddle Jumper has recorded nothing to report. Turn them on there if you want a report next time.";

    /// <summary>Said when the file was written. True to the report: it says what was done and when (<see cref="SupportReport"/>), and holds nothing else of the PC.</summary>
    internal const string Saved = "Saved. You can send that file to whoever is helping you. It says what was done and when, and has no folders, account or computer names or addresses in it.";

    /// <summary>Said when the file could not be written where the person chose.</summary>
    internal const string NotSaved = "The report could not be saved there. Try another folder.";

    /// <summary>The name offered in the save box.</summary>
    internal const string SuggestedName = "Puddle Jumper support report.txt";

    /// <summary>
    /// The folder the save box opens in: the person's Documents, so it never opens in the program's own folder (Program Files, where a standard user may
    /// not save and where Windows would then offer its own "save in Documents instead" question). Null if Windows gives none: the box then chooses.
    /// </summary>
    internal static string? StartFolder(string documents) => string.IsNullOrWhiteSpace(documents) ? null : documents;

    /// <summary>The app's name as the report prints it.</summary>
    internal const string AppName = "Puddle Jumper";

    /// <summary>The report for the log kept beside the app's helper, or null when there is nothing to report.</summary>
    /// <param name="helperFolder">The folder the helper runs from (the app's own).</param>
    /// <param name="version">The app's version.</param>
    /// <param name="nowUtc">The time the report is made.</param>
    /// <param name="check">Why a folder may not be trusted, or null; the real check unless a test says otherwise.</param>
    internal static string? Make(string helperFolder, string version, DateTime nowUtc, Func<string, string?>? check = null) =>
        SupportReport.Build(SupportLogStore.ReadFrom(helperFolder, check), AppName, version, nowUtc);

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
