// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

/// <summary>Windows Firewall's kinds of network (NET_FW_PROFILE_TYPE2), as bits.</summary>
[Flags]
public enum FirewallProfiles
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>NET_FW_PROFILE2_DOMAIN.</summary>
    Domain = 1,

    /// <summary>NET_FW_PROFILE2_PRIVATE.</summary>
    Private = 2,

    /// <summary>NET_FW_PROFILE2_PUBLIC.</summary>
    Public = 4,
}

/// <summary>
/// Whether Windows Firewall uses rules made on this PC on the networks it is on now (INetFwPolicy2.LocalPolicyModifyState, issue #108). Windows gives one
/// answer for all of them, with S_FALSE in place of S_OK when it holds for only some (Microsoft Learn, "Working with Multiple Profiles").
/// </summary>
public enum LocalRulesUse
{
    /// <summary>It could not be read.</summary>
    NotRead,

    /// <summary>NET_FW_MODIFY_STATE_OK: a rule made on this PC takes effect.</summary>
    Used,

    /// <summary>NET_FW_MODIFY_STATE_OK with S_FALSE: on some of the networks, not all.</summary>
    UsedOnSome,

    /// <summary>NET_FW_MODIFY_STATE_GP_OVERRIDE: group policy controls the profile, so a rule made on this PC does not take effect.</summary>
    IgnoredByPolicy,

    /// <summary>NET_FW_MODIFY_STATE_GP_OVERRIDE with S_FALSE: on some of the networks.</summary>
    IgnoredByPolicyOnSome,

    /// <summary>NET_FW_MODIFY_STATE_INBOUND_BLOCKED: unsolicited inbound traffic is not allowed. Windows says nothing more, so whether rules made on this PC are used is not known.</summary>
    InboundBlocked,

    /// <summary>NET_FW_MODIFY_STATE_INBOUND_BLOCKED with S_FALSE: on some of the networks.</summary>
    InboundBlockedOnSome,

    /// <summary>An answer this version does not know.</summary>
    NotKnown,
}

/// <summary>
/// What Windows Firewall says of itself for the home network rule (issue #108): the rule can be made and still do nothing while Windows Firewall is off, or
/// while a group policy stops it using rules made on this PC. Read with no administrator rights (<see cref="WindowsHomeNetworkBlocks.ReadState"/>).
/// </summary>
public sealed record FirewallState
{
    /// <summary>The kinds of network the PC is on now (CurrentProfileTypes, which can hold more than one), or null when it could not be read.</summary>
    public FirewallProfiles? Current { get; init; }

    /// <summary>Those of <see cref="Current"/> for which Windows Firewall's setting on this PC is on (FirewallEnabled, which reads the PC's own setting: a group policy can override it).</summary>
    public FirewallProfiles On { get; init; }

    /// <summary>Those for which it is off. A kind in <see cref="Current"/> and in neither could not be read.</summary>
    public FirewallProfiles Off { get; init; }

    /// <summary>Whether it uses rules made on this PC.</summary>
    public LocalRulesUse LocalRules { get; init; }
}

/// <summary>The three things read from Windows Firewall's policy, each giving Windows' HRESULT (S_FALSE kept), so a test can stand in for Windows Firewall.</summary>
internal interface IFirewallPolicy
{
    /// <summary>CurrentProfileTypes.</summary>
    int CurrentProfileTypes(out int profiles);

    /// <summary>FirewallEnabled for one kind of network.</summary>
    int FirewallEnabled(int profile, out bool enabled);

    /// <summary>LocalPolicyModifyState.</summary>
    int LocalPolicyModifyState(out int state);
}
