// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.AccessControl;
using System.Text.RegularExpressions;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Edits a service's SDDL so the user's account gets the rights Puddle Jumper's setup gives it: query, start, stop, read,
/// and pause/continue for a Snowflake proxy. It never grants the right to change the service configuration.
/// Other rules, the DACL flags, owner, group and SACL are left as they were.
/// </summary>
public static partial class ServiceSddl
{
    /// <summary>query, start, stop and read: CC LC SW RP WP LO RC (a relay's rights).</summary>
    public const string StartStopRights = "CCLCSWRPWPLORC";

    /// <summary>The same plus pause and continue (DT): a Snowflake proxy's rights.</summary>
    public const string StartStopPauseRights = "CCLCSWRPWPDTLORC";

    /// <summary>
    /// What everyone signed in at the PC gets on a Snowflake proxy's service when sharing is theirs to start and stop: query, start, and pause and
    /// continue (CC LC SW RP DT LO RC). No stop (WP), no change, no delete, no writing of its rules.
    /// </summary>
    public const string EveryoneRights = "CCLCSWRPDTLORC";

    /// <summary>Everyone signed in at the PC, as Windows writes the group in SDDL: the Interactive group (S-1-5-4).</summary>
    public const string Everyone = "IU";

    /// <summary>The rule <see cref="WithEveryone"/> adds.</summary>
    public static string EveryoneRule => $"(A;;{EveryoneRights};;;{Everyone})";

    /// <summary>
    /// Removes that one rule from the service's SDDL and, if <paramref name="grant"/> is true, adds it back. Windows' own rule for the group
    /// (fewer rights, written differently) and every other rule are left as they were.
    /// </summary>
    /// <exception cref="ArgumentException">The SDDL is not a service SDDL.</exception>
    public static string WithEveryone(string sddl, bool grant)
    {
        ArgumentNullException.ThrowIfNull(sddl);
        Match m = ServiceDacl().Match(sddl.Trim());
        if (!m.Success) { throw new ArgumentException("Unexpected service permissions: " + sddl, nameof(sddl)); }
        List<string> kept = [.. AceList().Matches(m.Groups["aces"].Value).Select(a => a.Value).Where(a => !string.Equals(a, EveryoneRule, StringComparison.OrdinalIgnoreCase))];
        if (grant) { kept.Add(EveryoneRule); }
        return m.Groups["pre"].Value + "D:" + m.Groups["flags"].Value + string.Concat(kept) + m.Groups["rest"].Value;
    }

    /// <summary>The account as Windows writes it in SDDL: this PC's built-in Administrator (RID 500) is LA, its Guest LG, any other account its SID.</summary>
    public static string Trustee(string userSid)
    {
        RequireUser(userSid);
        return new RawSecurityDescriptor("O:" + userSid).GetSddlForm(AccessControlSections.Owner)[2..];
    }

    /// <summary>Removes every rule for the account from the service's SDDL and, if <paramref name="grant"/> is true, adds one back.</summary>
    /// <param name="sddl">The current SDDL, as printed by <c>sc sdshow</c>.</param>
    /// <param name="userSid">SID of a local or domain user account.</param>
    /// <param name="rights"><see cref="StartStopRights"/> or <see cref="StartStopPauseRights"/>.</param>
    /// <exception cref="ArgumentException">The SID is not a user account, the SDDL is not a service SDDL, or the rights are not allowed.</exception>
    public static string WithUser(string sddl, string userSid, bool grant, string rights = StartStopRights)
    {
        ArgumentNullException.ThrowIfNull(sddl);
        if (rights is not (StartStopRights or StartStopPauseRights)) { throw new ArgumentException("Rights Puddle Jumper does not grant.", nameof(rights)); }
        string who = Trustee(userSid);
        Match m = ServiceDacl().Match(sddl.Trim());
        if (!m.Success) { throw new ArgumentException("Unexpected service permissions: " + sddl, nameof(sddl)); }
        string mine = ";" + who + ")";
        List<string> kept = [.. AceList().Matches(m.Groups["aces"].Value).Select(a => a.Value).Where(a => !a.EndsWith(mine, StringComparison.OrdinalIgnoreCase))];
        if (grant) { kept.Add($"(A;;{rights};;;{who})"); }
        return m.Groups["pre"].Value + "D:" + m.Groups["flags"].Value + string.Concat(kept) + m.Groups["rest"].Value;
    }

    /// <summary>
    /// The accounts the service's rules let start and stop it as setup lets a person: every allow rule (<c>A</c>, no flags) whose rights are exactly
    /// <see cref="StartStopPauseRights"/> or <see cref="StartStopRights"/>, as Windows writes the account (<see cref="Trustee"/>).
    /// Windows' own rules for a service never have exactly these rights, so an empty list means no account was given them.
    /// </summary>
    /// <param name="sddl">The current SDDL, as printed by <c>sc sdshow</c>.</param>
    /// <exception cref="ArgumentException">The SDDL is not a service SDDL.</exception>
    public static IReadOnlyList<string> PeopleGranted(string sddl)
    {
        ArgumentNullException.ThrowIfNull(sddl);
        Match m = ServiceDacl().Match(sddl.Trim());
        if (!m.Success) { throw new ArgumentException("Unexpected service permissions: " + sddl, nameof(sddl)); }
        List<string> people = [];
        foreach (Match ace in AceList().Matches(m.Groups["aces"].Value))
        {
            string[] parts = ace.Value[1..^1].Split(';');
            if (parts.Length == 6 && parts[0] == "A" && parts[1].Length == 0 && parts[2] is StartStopPauseRights or StartStopRights) { people.Add(parts[5]); }
        }
        return people;
    }

    /// <summary>The SIDs of the people's accounts among <see cref="PeopleGranted"/>; a rule for anything else names nobody.</summary>
    /// <exception cref="ArgumentException">The SDDL is not a service SDDL.</exception>
    public static IReadOnlyList<string> PeopleNamed(string sddl)
    {
        List<string> people = [];
        foreach (string trustee in PeopleGranted(sddl))
        {
            try { people.Add(SidOf(trustee)); }
            catch (ArgumentException) { }   // not a person's account
        }
        return [.. people.Distinct(StringComparer.OrdinalIgnoreCase)];   // one person may have two rules
    }

    /// <summary>
    /// The account's SID from the way Windows writes it in a rule (<see cref="Trustee"/>: a SID, or LA or LG for this PC's built-in accounts).
    /// </summary>
    /// <exception cref="ArgumentException">It is not a local or domain user account.</exception>
    public static string SidOf(string trustee)
    {
        ArgumentNullException.ThrowIfNull(trustee);
        string? sid;
        try { sid = new RawSecurityDescriptor("O:" + trustee).Owner?.Value; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or FormatException) { sid = null; }
        if (sid is null) { throw new ArgumentException($"Not an account: '{trustee}'.", nameof(trustee)); }
        RequireUser(sid);
        return sid;
    }

    private static void RequireUser(string userSid)
    {
        ArgumentNullException.ThrowIfNull(userSid);
        // the elevated helper's own rule for an account, not a second one that could differ
        if (!AppPeerRule.HasUserSidShape(userSid)) { throw new ArgumentException($"Not a local or domain user account: '{userSid}'.", nameof(userSid)); }
    }

    [GeneratedRegex(@"^(?<pre>(?:[OG]:[^:()]*?)*)D:(?<flags>[A-Z]*)(?<aces>(?:\([^()]*\))*)(?<rest>(?:S:.*)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceDacl();

    [GeneratedRegex(@"\([^()]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex AceList();
}