// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>The window and the elevated helper must both give the shared library these names before it says anything.</summary>
public static class LibraryNames
{
    public const string AppName = "Puddle Jumper";

    public static void Give()
    {
        AppIdentity.Name = AppName;
        AppIdentity.SpeedLimitName = SnowflakeProxy.SpeedLimitName(SnowflakeProxy.ServiceName);
    }
}
