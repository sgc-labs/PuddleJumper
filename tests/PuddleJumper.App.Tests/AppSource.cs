// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace PuddleJumper.App.Tests;

internal static class AppSource
{
    /// <summary>Every file of one of the app's classes, for a rule that only the text shows: a class may be in several files.</summary>
    internal static string Of(string type) =>
        string.Join('\n', Directory.GetFiles(Repo.File("src/PuddleJumper.App"), type + ".*cs").Order(StringComparer.Ordinal).Select(File.ReadAllText));
}
