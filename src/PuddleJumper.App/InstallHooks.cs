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
    /// <returns>True when the program was started only to be told that something happened: nothing is left to do and it must end.</returns>
    internal static bool Run(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        // The library's startup code is run only when the installer started the program to say something happened. Run() on any other start
        // makes the library look for its installation and, as a standard user (Program Files is not writable), copy its Update.exe into the
        // account's own folder (%LocalAppData%\PuddleJumper\Update.exe) and open a log file there (%LocalAppData%\velopack\velopack_PuddleJumper.log,
        // which holds paths of the account). Both are the managed library's doing, not the native launcher's (read from Velopack 1.2.161's
        // metadata: WindowsVelopackLocator's constructor), and an app that never updates itself wants neither, so a normal start skips it.
        if (!IsInstallerHook(args)) { return false; }
        // Told that it was installed, updated or is about to be removed: the app registers no callback for any of them, so all the library would
        // do is write its log into the account, make an empty "packages" folder in the install folder (both seen in a VM, #226) and end. It ends without it.
        if (IsNotice(args)) { return true; }
        Configure(VelopackApp.Build()).SetArgs(args).Run();   // "what version are you", which the packing tool asks, and anything a later library adds
        return false;
    }

    /// <summary>The installer's four notices, in either of the library's spellings, in any place.</summary>
    private static readonly string[] Notices = ["install", "updated", "obsolete", "uninstall"];

    /// <summary>True when <paramref name="args"/> carry one of the installer's notices, which ask nothing of the app.</summary>
    internal static bool IsNotice(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Any(a => a is not null && Notices.Any(n => a.Equals("--veloapp-" + n, StringComparison.OrdinalIgnoreCase) || a.Equals("--squirrel-" + n, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// True when <paramref name="args"/> carry a word the library ends the program on (<c>--veloapp-install</c>, <c>--veloapp-updated</c>,
    /// <c>--veloapp-obsolete</c>, <c>--veloapp-uninstall</c>, and the four spelled <c>--squirrel-</c>). Wider than the library's own test on
    /// purpose: any argument starting <c>--veloapp-</c> or <c>--squirrel-</c>, in any place, is let through to it, so a hook is never skipped.
    /// </summary>
    internal static bool IsInstallerHook(string[] args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Any(a => a is not null && (a.StartsWith("--veloapp-", StringComparison.OrdinalIgnoreCase) || a.StartsWith("--squirrel-", StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>The app's choices, applied to a builder (separate so a test can look at the result without running the hooks).</summary>
    internal static VelopackApp Configure(VelopackApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.SetAutoApplyOnStartup(false);
    }
}
