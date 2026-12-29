// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>
/// The sc.exe argument lists a Snowflake proxy's service needs. No label sc.exe prints is read, because Windows translates them: changes
/// are judged by exit code and failure number, start and stop by the state Windows reports afterwards, and <see cref="SdShow"/>, the one
/// read, prints SDDL, which is not translated. Service names are checked here, so no command line is built from a name that is not plain.
/// </summary>
public static partial class SnowflakeServiceCommands
{
    public const string Description = "A Snowflake proxy from SGC Labs: it helps people in countries that block Tor to connect to it.";

    /// <summary>The only one the proxy needs.</summary>
    public const string Privilege = "SeChangeNotifyPrivilege";

    /// <summary>Run as LocalService, and started by hand until setup has finished.</summary>
    public static string[] Create(string name, string displayName, string imagePath) =>
        ["create", Name(name), "binPath=", imagePath, "DisplayName=", displayName, "type=", "own", "start=", "demand", "obj=", @"NT AUTHORITY\LocalService"];

    public static string[] Describe(string name) => ["description", Name(name), Description];

    /// <summary>A service SID, so folder rights can be given to the service alone.</summary>
    public static string[] SidType(string name) => ["sidtype", Name(name), "unrestricted"];

    /// <summary>Takes away every privilege but the one it needs.</summary>
    public static string[] Privs(string name) => ["privs", Name(name), Privilege];

    /// <summary>Windows restarts it after a minute, twice, then after five minutes; the counter resets after a day.</summary>
    public static string[] FailureActions(string name) => ["failure", Name(name), "reset=", "86400", "actions=", "restart/60000/restart/60000/restart/300000"];

    /// <summary>
    /// Also when the proxy ends itself cleanly with code 3: it starts a fresh process every 50 runs, or after 200 error answers.
    /// </summary>
    public static string[] FailureFlag(string name) => ["failureflag", Name(name), "1"];

    public static string[] DelayedStart(string name) => ["config", Name(name), "start=", "delayed-auto"];

    public static string[] SdShow(string name) => ["sdshow", Name(name)];

    public static string[] SdSet(string name, string sddl) => ["sdset", Name(name), sddl];

    public static string[] Start(string name) => ["start", Name(name)];

    public static string[] Pause(string name) => ["pause", Name(name)];

    public static string[] Stop(string name) => ["stop", Name(name)];

    /// <summary>It goes when it is stopped and nothing holds it open.</summary>
    public static string[] Delete(string name) => ["delete", Name(name)];

    /// <summary>Asks a running or paused service to read its settings again; a stopped one reads them when it starts.</summary>
    public static string[] ParamChange(string name) => ["control", Name(name), "paramchange"];

    public static string[] StartType(string name, string type) =>
        type is "auto" or "delayed-auto" or "demand" or "disabled" ? ["config", Name(name), "start=", type] : throw new ArgumentException($"Not a start type: {type}", nameof(type));

    /// <summary>Throws for a name that is not plain. Reads through <see cref="IServiceQuery"/> are held to the same names.</summary>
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