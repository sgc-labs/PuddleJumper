// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.RegularExpressions;

namespace Sgc.Core;

/// <summary>
/// The sc.exe command lines a Snowflake proxy's service needs (from tools\Snowflake-Setup.ps1), each as the argument list for
/// <see cref="IScRunner"/>, and the readers for what sc.exe prints. A service name is checked once, here, so no command line is
/// ever built from one that is not a plain name.
/// </summary>
public static partial class SnowflakeServiceCommands
{
    /// <summary>What a Snowflake proxy service says about itself in the services list.</summary>
    public const string Description = "A Snowflake proxy set up by Midway: it helps people in countries that block Tor to connect to it.";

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

    /// <summary>The service's own SID.</summary>
    public static string[] ShowSid(string name) => ["showsid", Name(name)];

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

    /// <summary>The service's state and process.</summary>
    public static string[] QueryWithProcess(string name) => ["queryex", Name(name)];

    /// <summary>Asks a running or paused service to read its settings again (its ParamChange control); a stopped one reads them when it starts.</summary>
    public static string[] ParamChange(string name) => ["control", Name(name), "paramchange"];

    /// <summary>Sets how the service starts: auto, delayed-auto, demand or disabled.</summary>
    public static string[] StartType(string name, string type) =>
        type is "auto" or "delayed-auto" or "demand" or "disabled" ? ["config", Name(name), "start=", type] : throw new ArgumentException($"Not a start type: {type}", nameof(type));

    /// <summary>The service's configuration: its command line, start type and account.</summary>
    public static string[] QueryConfig(string name) => ["qc", Name(name)];

    /// <summary>The service's command line from <c>sc qc</c>'s output (exactly as Windows keeps it), or null.</summary>
    public static string? ParseImagePath(string output)
    {
        Match m = ImagePathLine().Match(output ?? string.Empty);
        return m.Success ? m.Groups[1].Value.TrimEnd('\r', ' ') : null;
    }

    /// <summary>The start type from <c>sc qc</c>'s output, as <c>sc config start=</c> takes it (auto, delayed-auto, demand, disabled), or null for a type this does not know.</summary>
    public static string? ParseStartType(string output)
    {
        Match m = StartTypeLine().Match(output ?? string.Empty);
        if (!m.Success) { return null; }
        return m.Groups[1].Value switch
        {
            "2" => m.Groups[2].Value.Contains("DELAYED", StringComparison.Ordinal) ? "delayed-auto" : "auto",
            "3" => "demand",
            "4" => "disabled",
            _ => null,
        };
    }

    /// <summary>The service SID from <c>sc showsid</c>'s output, or null.</summary>
    public static string? ParseServiceSid(string output)
    {
        Match m = ServiceSidLine().Match(output ?? string.Empty);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>The state from <c>sc queryex</c>'s output (RUNNING, STOPPED, PAUSED, START_PENDING...), or null.</summary>
    public static string? ParseState(string output)
    {
        Match m = StateLine().Match(output ?? string.Empty);
        return m.Success ? m.Groups[1].Value : null;
    }

    /// <summary>The process id from <c>sc queryex</c>'s output (0 when it is not running), or null.</summary>
    public static int? ParseProcessId(string output)
    {
        Match m = PidLine().Match(output ?? string.Empty);
        return m.Success && int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int pid) ? pid : null;
    }

    private static string Name(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!ServiceName().IsMatch(name)) { throw new ArgumentException($"Not a service name: '{name}'.", nameof(name)); }
        return name;
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_-]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceName();

    [GeneratedRegex(@"SERVICE SID:\s*(S-1-5-80(?:-[0-9]+){5})\b", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceSidLine();

    [GeneratedRegex(@"^\s*BINARY_PATH_NAME\s*:[ \t]*(.+)$", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex ImagePathLine();

    [GeneratedRegex(@"^\s*START_TYPE\s*:\s*([0-9]+)\s+[A-Z_]+(\s*\([A-Z ]+\))?", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex StartTypeLine();

    [GeneratedRegex(@"^\s*STATE\s*:\s*[0-9]+\s+([A-Z_]+)", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex StateLine();

    [GeneratedRegex(@"^\s*PID\s*:\s*([0-9]+)", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex PidLine();
}