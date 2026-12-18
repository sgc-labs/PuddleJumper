// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

/// <summary>
/// Detects Windows Home. Home ignores the PC's local Group Policy store, where the speed limit is kept, so the limit has no effect there.
/// </summary>
public static class WindowsEdition
{
    /// <summary>
    /// True if <paramref name="editionId"/> (the EditionID under HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion) is a Home edition.
    /// Home editions all start with "Core". Returns false for other editions and for null.
    /// </summary>
    public static bool IsHome(string? editionId) => editionId is not null && editionId.StartsWith("Core", StringComparison.OrdinalIgnoreCase);
}
