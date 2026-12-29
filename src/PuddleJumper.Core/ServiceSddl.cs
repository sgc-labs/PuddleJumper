// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.AccessControl;
using System.Text.RegularExpressions;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Edits a service's SDDL so that an account gets the rights setup gives it, never the right to change the service's configuration. Other
/// rules, the DACL flags, owner, group and SACL are left as they were.
/// </summary>
public static partial class ServiceSddl
{
    /// <summary>A relay's rights: query, start, stop and read.</summary>
    public const string StartStopRights = "CCLCSWRPWPLORC";

    /// <summary>A Snowflake proxy's rights: the same plus pause and continue (DT).</summary>
    public const string StartStopPauseRights = "CCLCSWRPWPDTLORC";

    /// <summary>
    /// For everyone signed in at the PC, on a Snowflake proxy's service: query, start, and pause and continue. No stop (WP), no change, no
    /// delete, no writing of its rules.
    /// </summary>
    public const string EveryoneRights = "CCLCSWRPDTLORC";

    /// <summary>The Interactive group (S-1-5-4).</summary>
    public const string Everyone = "IU";

    public static string EveryoneRule => $"(A;;{EveryoneRights};;;{Everyone})";

    /// <summary>
    /// Removes that one rule and, if <paramref name="grant"/> is true, adds it back. Windows' own rule for the group has fewer rights, is
    /// written differently, and stays.
    /// </summary>
    /// <exception cref="ArgumentException">Not a service SDDL.</exception>
    public static string WithEveryone(string sddl, bool grant)
    {
        ArgumentNullException.ThrowIfNull(sddl);
        Match m = ServiceDacl().Match(sddl.Trim());
        if (!m.Success) { throw new ArgumentException("Unexpected service permissions: " + sddl, nameof(sddl)); }
        List<string> kept = [.. AceList().Matches(m.Groups["aces"].Value).Select(a => a.Value).Where(a => !string.Equals(a, EveryoneRule, StringComparison.OrdinalIgnoreCase))];
        if (grant) { kept.Add(EveryoneRule); }
        return m.Groups["pre"].Value + "D:" + m.Groups["flags"].Value + string.Concat(kept) + m.Groups["rest"].Value;
    }

    /// <summary>
    /// As Windows writes it in SDDL: the built-in Administrator (RID 500) is LA, the Guest LG, any other account its SID.
    /// </summary>
    public static string Trustee(string userSid)
    {
        RequireUser(userSid);
        return new RawSecurityDescriptor("O:" + userSid).GetSddlForm(AccessControlSections.Owner)[2..];
    }

    /// <summary>Removes every rule for the account and, if <paramref name="grant"/> is true, adds one back.</summary>
    /// <param name="sddl">As printed by <c>sc sdshow</c>.</param>
    /// <param name="rights"><see cref="StartStopRights"/> or <see cref="StartStopPauseRights"/>.</param>
    /// <exception cref="ArgumentException">Not a user account, not a service SDDL, or other rights.</exception>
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
    /// The accounts, as <see cref="Trustee"/> writes them, whose allow rule (<c>A</c>, no flags) has exactly
    /// <see cref="StartStopPauseRights"/> or <see cref="StartStopRights"/>. Windows' own rules for a service never have exactly these.
    /// </summary>
    /// <exception cref="ArgumentException">Not a service SDDL.</exception>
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

    /// <summary>The SIDs among <see cref="PeopleGranted"/> that are people's accounts.</summary>
    /// <exception cref="ArgumentException">Not a service SDDL.</exception>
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

    /// <summary>The account's SID from what <see cref="Trustee"/> writes.</summary>
    /// <exception cref="ArgumentException">Not a local or domain user account.</exception>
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
        // The elevated helper's own rule for an account: a second one could differ.
        if (!AppPeerRule.HasUserSidShape(userSid)) { throw new ArgumentException($"Not a local or domain user account: '{userSid}'.", nameof(userSid)); }
    }

    [GeneratedRegex(@"^(?<pre>(?:[OG]:[^:()]*?)*)D:(?<flags>[A-Z]*)(?<aces>(?:\([^()]*\))*)(?<rest>(?:S:.*)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex ServiceDacl();

    [GeneratedRegex(@"\([^()]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex AceList();
}