// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

/// <summary>NET_FW_PROFILE_TYPE2.</summary>
[Flags]
public enum FirewallProfiles
{
    None = 0,

    Domain = 1,

    Private = 2,

    Public = 4,
}

/// <summary>
/// Whether Windows Firewall applies rules made on this PC (INetFwPolicy2.LocalPolicyModifyState). Windows gives one answer for all
/// the networks this PC is on now, and S_FALSE instead of S_OK when it holds for only some (Microsoft Learn, "Working with Multiple
/// Profiles").
/// </summary>
public enum LocalRulesUse
{
    NotRead,

    /// <summary>NET_FW_MODIFY_STATE_OK.</summary>
    Used,

    /// <summary>The same with S_FALSE.</summary>
    UsedOnSome,

    /// <summary>NET_FW_MODIFY_STATE_GP_OVERRIDE: a rule made on this PC does not take effect.</summary>
    IgnoredByPolicy,

    /// <summary>The same with S_FALSE.</summary>
    IgnoredByPolicyOnSome,

    /// <summary>
    /// NET_FW_MODIFY_STATE_INBOUND_BLOCKED. Windows does not say whether rules made on this PC are used.
    /// </summary>
    InboundBlocked,

    /// <summary>The same with S_FALSE.</summary>
    InboundBlockedOnSome,

    /// <summary>An answer this version does not know.</summary>
    NotKnown,
}

/// <summary>
/// The home network rule can exist and do nothing, if the firewall is off or a group policy stops it using rules made on this PC. Reading
/// this needs no administrator rights.
/// </summary>
public sealed record FirewallState
{
    /// <summary>The kinds of network the PC is on now, which can be several; null when it could not be read.</summary>
    public FirewallProfiles? Current { get; init; }

    /// <summary>
    /// Those of <see cref="Current"/> for which this PC's own setting is on (FirewallEnabled): a group policy can override it.
    /// </summary>
    public FirewallProfiles On { get; init; }

    /// <summary>Those for which it is off. A kind in <see cref="Current"/> and in neither could not be read.</summary>
    public FirewallProfiles Off { get; init; }

    public LocalRulesUse LocalRules { get; init; }
}

/// <summary>For tests to stand in for Windows Firewall. Each gives Windows' HRESULT, with S_FALSE kept.</summary>
internal interface IFirewallPolicy
{
    int CurrentProfileTypes(out int profiles);

    int FirewallEnabled(int profile, out bool enabled);

    int LocalPolicyModifyState(out int state);
}
