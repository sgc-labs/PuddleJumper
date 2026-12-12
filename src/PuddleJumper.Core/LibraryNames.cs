// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The names the shared library's sentences use, which the library does not know itself: the app's, and its speed limit's (sgc-labs/sgc-shared#85). Both of Puddle Jumper's
/// programs (the window and the helper that runs with permission) give them first, before anything can be said.
/// </summary>
public static class LibraryNames
{
    /// <summary>The app's name, as its sentences say it.</summary>
    public const string AppName = "Puddle Jumper";

    /// <summary>Gives the library the app's name and the Windows policy name of its speed limit (<c>SgcLabs-SgcSnowflake</c>).</summary>
    public static void Give()
    {
        AppIdentity.Name = AppName;
        AppIdentity.SpeedLimitName = SnowflakeProxy.SpeedLimitName(SnowflakeProxy.ServiceName);
    }
}
