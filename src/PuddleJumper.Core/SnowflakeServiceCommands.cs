// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>
/// The sc.exe command lines a Snowflake proxy's service needs (from tools\Snowflake-Setup.ps1), each as the argument list for
/// <see cref="IScRunner"/>. No sc command is judged by its words: changes are judged by the exit code and the failure number (<see cref="ScResult.Ok"/>,
/// <see cref="ScResult.Said"/>), start and stop by the state Windows reports afterwards, and the app's Start, Pause and Continue
/// (<see cref="SnowflakeServiceControl"/>) by the exit code alone. The one read, <see cref="SdShow"/>, prints the permissions as SDDL, which Windows
/// does not translate. No label sc.exe prints is read, because Windows
/// translates them (issue #58): what a service is and does is read through <see cref="IServiceQuery"/>. A service name is checked once, here,
/// so no command line is ever built from one that is not a plain name.
/// </summary>
public static partial class SnowflakeServiceCommands
{
    /// <summary>What a Snowflake proxy service says about itself in the services list.</summary>
    public const string Description = "A Snowflake proxy from SGC Labs: it helps people in countries that block Tor to connect to it.";

    /// <summary>The only privilege the proxy needs.</summary>
    public const string Privilege = "SeChangeNotifyPrivilege";

    /// <summary>Creates the service, not started: its own process, run as LocalService, started by hand until setup has finished.</summary>
    public static string[] Create(string name, string displayName, string imagePath) =>
        ["create", Name(name), "binPath=", imagePath, "DisplayName=", displayName, "type=", "own", "start=", "demand", "obj=", @"NT AUTHORITY\LocalService"];

    /// <summary>The description shown in the services list.</summary>
    public static string[] Describe(string name) => ["description", Name(name), Description];

    /// <summary>Gives the service its own identity (a service SID), so folder rights can be given to it alone.</summary>
    public static string[] SidType(string name) => ["sidtype", Name(name), "unrestricted"];

    /// <summary>Takes away every privilege but the one it needs.</summary>
    public static string[] Privs(string name) => ["privs", Name(name), Privilege];

    /// <summary>Windows restarts it after a minute, twice, then after five minutes; the counter resets after a day.</summary>
    public static string[] FailureActions(string name) => ["failure", Name(name), "reset=", "86400", "actions=", "restart/60000/restart/60000/restart/300000"];

    /// <summary>Also restart it when the proxy ends itself cleanly with code 3 (it starts a fresh process every 50 runs, or after 200 error answers).</summary>
    public static string[] FailureFlag(string name) => ["failureflag", Name(name), "1"];

    /// <summary>Starts with Windows, after a short delay.</summary>
    public static string[] DelayedStart(string name) => ["config", Name(name), "start=", "delayed-auto"];

    /// <summary>The service's permissions as SDDL.</summary>
    public static string[] SdShow(string name) => ["sdshow", Name(name)];

    /// <summary>Sets the service's permissions.</summary>
    public static string[] SdSet(string name, string sddl) => ["sdset", Name(name), sddl];

    /// <summary>Starts, stops and deletes.</summary>
    public static string[] Start(string name) => ["start", Name(name)];

    /// <summary>Pauses a running service.</summary>
    public static string[] Pause(string name) => ["pause", Name(name)];

    /// <summary>Stops the service.</summary>
    public static string[] Stop(string name) => ["stop", Name(name)];

    /// <summary>Deletes the service (it goes when it is stopped and nothing holds it open).</summary>
    public static string[] Delete(string name) => ["delete", Name(name)];

    /// <summary>Asks a running or paused service to read its settings again (its ParamChange control); a stopped one reads them when it starts.</summary>
    public static string[] ParamChange(string name) => ["control", Name(name), "paramchange"];

    /// <summary>Sets how the service starts: auto, delayed-auto, demand or disabled.</summary>
    public static string[] StartType(string name, string type) =>
        type is "auto" or "delayed-auto" or "demand" or "disabled" ? ["config", Name(name), "start=", type] : throw new ArgumentException($"Not a start type: {type}", nameof(type));

    /// <summary>The name, when it is a plain service name; throws otherwise. Reads through <see cref="IServiceQuery"/> are held to the same names.</summary>
    internal static string CheckedName(string name) => Name(name);

    private static string Name(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!ServiceName().IsMatch(name)) { throw new ArgumentException($"Not a service name: '{name}'.", nameof(name)); }
        return name;
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_-]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceName();
}