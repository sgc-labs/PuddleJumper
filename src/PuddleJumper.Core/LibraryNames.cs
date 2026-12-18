// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Names the shared library needs but cannot know: the app's name and its speed limit's name.
/// Both programs (the window and the elevated helper) must set them before the library says anything.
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
