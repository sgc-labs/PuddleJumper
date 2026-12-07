// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

/// <summary>
/// Which kind of Windows this is, as far as Puddle Jumper needs to know (issue #93). Windows Home keeps a speed limit Puddle Jumper makes but never applies it: Home does not
/// read the PC's own Group Policy store, where the limit lives (seen on 7 Dec 2026 on Windows 11 Home 26300, where a limit of 8 megabits a second for a test program let 40 MB through at full speed).
/// </summary>
public static class WindowsEdition
{
    /// <summary>
    /// True when <paramref name="editionId"/>, the EditionID Windows writes under HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion, names a Home edition: Core, CoreN,
    /// CoreSingleLanguage and CoreCountrySpecific all start with "Core". False for every other edition (Professional, Enterprise, Education and their kin) and when it is not known.
    /// </summary>
    public static bool IsHome(string? editionId) => editionId is not null && editionId.StartsWith("Core", StringComparison.OrdinalIgnoreCase);
}
