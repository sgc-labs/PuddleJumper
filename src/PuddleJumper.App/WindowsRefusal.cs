// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Security;

namespace PuddleJumper.App;

/// <summary>Windows would not let this account read or write a setting.</summary>
internal static class WindowsRefusal
{
    internal static bool Is(Exception e) => e is SecurityException or UnauthorizedAccessException or IOException;
}
