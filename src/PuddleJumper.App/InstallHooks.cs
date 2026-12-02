// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Velopack;

namespace PuddleJumper.App;

/// <summary>
/// What Puddle Jumper does when its installer (Velopack, per machine, docs\packaging-puddle-jumper.md) starts it to say something happened:
/// "installed", "updated", "about to be uninstalled" or "what version are you" (the packing tool asks that, to see the startup code is there).
/// Velopack ends the program after each of these, so none of them ever reaches a window, the tray or the one-copy lock. They are told
/// to the library here and nowhere else, and this file is the only one in the app that names it.
/// <para>
/// What is deliberately not here, and why (each is checked by <c>InstallHooksTests</c>):
/// no callback for any hook, so an install, an update or an uninstall changes nothing of the PC's but the installed files, and the proxy
/// (a Windows service run from its own folder) is never touched by one, and the elevated helper is never started by one; no update
/// check, so the app makes no network connection of its own at start or at any other time; and no "apply an update at start", which the
/// library does by default and would apply a package that was left in its packages folder.
/// </para>
/// </summary>
internal static class InstallHooks
{
    /// <summary>Runs the library's startup code with this app's choices. Must be called first, before any window, tray icon, lock or file is made.</summary>
    /// <param name="args">The command line, which is what tells the library which hook (if any) it has been started for.</param>
    internal static void Run(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        Configure(VelopackApp.Build()).SetArgs(args).Run();
    }

    /// <summary>The app's choices, applied to a builder (separate so a test can look at the result without running the hooks).</summary>
    internal static VelopackApp Configure(VelopackApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.SetAutoApplyOnStartup(false);
    }
}
