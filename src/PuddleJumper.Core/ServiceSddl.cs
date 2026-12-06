// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.AccessControl;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>
/// A service's permissions (SDDL) with the person's account given exactly what Chappa'ai's setup gives it (port of Get-RestartSddl and
/// Get-SnowflakeUserSddl from tools\ChappaaiAdmin.ps1 and ChappaaiSnowflake.ps1): query, start, stop, read and, for a Snowflake proxy,
/// pause and continue; never a right to change how the service is configured. Every other rule, the DACL's flags, the owner and group
/// and the SACL are kept as they were.
/// </summary>
public static partial class ServiceSddl
{
    /// <summary>query, start, stop and read: CC LC SW RP WP LO RC (a relay's rights).</summary>
    public const string StartStopRights = "CCLCSWRPWPLORC";

    /// <summary>The same plus pause and continue (DT): a Snowflake proxy's rights.</summary>
    public const string StartStopPauseRights = "CCLCSWRPWPDTLORC";

    /// <summary>The account as Windows writes it in SDDL: this PC's built-in Administrator (RID 500) is LA, its Guest LG, any other account its SID.</summary>
    public static string Trustee(string userSid)
    {
        RequireUser(userSid);
        return new RawSecurityDescriptor("O:" + userSid).GetSddlForm(AccessControlSections.Owner)[2..];
    }

    /// <summary>The service's SDDL with every rule for the account removed and, when <paramref name="grant"/>, exactly one added back.</summary>
    /// <param name="sddl">The service's current SDDL (from <c>sc sdshow</c>).</param>
    /// <param name="userSid">A local or domain user account (S-1-5-21 and four numbers).</param>
    /// <param name="grant">False to take the account's rules away and add none.</param>
    /// <param name="rights">The access rights to grant: <see cref="StartStopRights"/> or <see cref="StartStopPauseRights"/>.</param>
    /// <exception cref="ArgumentException">Not a user account, not a service SDDL, or rights this class does not grant.</exception>
    public static string WithUser(string sddl, string userSid, bool grant, string rights = StartStopRights)
    {
        ArgumentNullException.ThrowIfNull(sddl);
        if (rights is not (StartStopRights or StartStopPauseRights)) { throw new ArgumentException("Rights Chappa'ai does not grant.", nameof(rights)); }
        string who = Trustee(userSid);
        Match m = ServiceDacl().Match(sddl.Trim());
        if (!m.Success) { throw new ArgumentException("Unexpected service permissions: " + sddl, nameof(sddl)); }
        string mine = ";" + who + ")";
        List<string> kept = [.. AceList().Matches(m.Groups["aces"].Value).Select(a => a.Value).Where(a => !a.EndsWith(mine, StringComparison.OrdinalIgnoreCase))];
        if (grant) { kept.Add($"(A;;{rights};;;{who})"); }
        return m.Groups["pre"].Value + "D:" + m.Groups["flags"].Value + string.Concat(kept) + m.Groups["rest"].Value;
    }

    private static void RequireUser(string userSid)
    {
        ArgumentNullException.ThrowIfNull(userSid);
        if (!UserSid().IsMatch(userSid)) { throw new ArgumentException($"Not a local or domain user account: '{userSid}'.", nameof(userSid)); }
    }

    [GeneratedRegex(@"^S-1-5-21(-[0-9]+){4}\z", RegexOptions.CultureInvariant)]
    private static partial Regex UserSid();

    [GeneratedRegex(@"^(?<pre>(?:[OG]:[^:()]*?)*)D:(?<flags>[A-Z]*)(?<aces>(?:\([^()]*\))*)(?<rest>(?:S:.*)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceDacl();

    [GeneratedRegex(@"\([^()]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex AceList();
}