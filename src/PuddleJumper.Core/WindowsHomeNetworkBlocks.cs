// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace PuddleJumper.Core;

/// <summary>
/// Outbound Windows Firewall rules in this PC's own store that block one program from sending to <see cref="SnowflakeProxy.HomeNetworkAddresses"/>,
/// for every protocol and network profile. Made through HNetCfg.FwPolicy2, without starting PowerShell or netsh.
/// A block rule wins over allow rules, except an allow rule set to override blocks. It needs Windows Firewall on, a policy can tell
/// Windows to ignore rules made on the PC, and other programs' own filters are not affected. docs/for-it-departments.md lists the gaps.
/// Changing rules needs an elevated process; reading does not.
/// </summary>
public sealed partial class WindowsHomeNetworkBlocks : IHomeNetworkBlocks
{
    /// <summary>
    /// True if the exception means Windows Firewall failed (service stopped, access refused, value refused).
    /// Late-bound COM maps the error code to one of these .NET exceptions or a COMException.
    /// </summary>
    public static bool IsFirewallFailure(Exception e) => e is COMException or IOException or UnauthorizedAccessException or ArgumentException;

    private const int Outbound = 2, Block = 0, AnyProtocol = 256, AllProfiles = 0x7FFFFFFF, NotFound = unchecked((int)0x80070002);

    /// <summary>What Windows Firewall shows for the rule.</summary>
    internal const string Description = "Stops Puddle Jumper's sharing program sending anything to your home network.";

    /// <inheritdoc />
    public string? Find(string name)
    {
        CheckName(name);
        using Store store = new();
        return Find(store, name);
    }

    /// <inheritdoc />
    public void Create(string name, string exePath)
    {
        CheckName(name);
        ArgumentException.ThrowIfNullOrEmpty(exePath);
        if (!Path.IsPathFullyQualified(exePath) || exePath.StartsWith(@"\\", StringComparison.Ordinal) || !string.Equals(Path.GetFullPath(exePath), exePath, StringComparison.Ordinal))
        {
            throw new ArgumentException("The program's path is not a plain full path on this PC.", nameof(exePath));   // no UNC or \\?\ path, no '..', no '/'
        }
        using Store store = new();
        if (Find(store, name) is not null) { throw new InvalidOperationException("A home network block of this name exists already."); }
        object rule = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule", throwOnError: true)!)!;
        try
        {
            dynamic r = rule;
            r.Name = name;
            r.Description = Description;
            r.ApplicationName = exePath;
            r.Protocol = AnyProtocol;
            r.Direction = Outbound;
            r.Action = Block;
            r.Profiles = AllProfiles;
            r.RemoteAddresses = SnowflakeProxy.HomeNetworkAddresses;
            r.Grouping = "Puddle Jumper";
            r.Enabled = true;
            store.Rules.Add(rule);
        }
        finally
        {
            Release(rule);
        }
    }

    /// <inheritdoc />
    public void Remove(string name)
    {
        CheckName(name);
        using Store store = new();
        for (int i = 0; i < 16 && Find(store, name) is not null; i++) { store.Rules.Remove(name); }   // a rule of the same name made twice goes too; bounded, so a store that will not let go never hangs the helper
    }

    private static string? Find(Store store, string name)
    {
        object? rule = null;
        try
        {
            try { rule = store.Rules.Item(name); }
            catch (Exception e) when (e.HResult == NotFound) { return null; }   // late-bound COM turns the error code into FileNotFoundException, not a COMException
            string? app = (string?)((dynamic)rule!).ApplicationName;
            // A rule with no program applies to every program, so it exists but is not ours.
            // A rule saved from the Windows Firewall window may spell the folder as %ProgramData%, so expand it with the PC's system values:
            // the helper's own environment has no ProgramData (lib/sgc-shared/docs/elevated-helper.md).
            return app is null ? string.Empty : SystemEnvironment.Expand(app);
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new IOException("The program of a Windows Firewall rule could not be read.", e);   // a firewall failure (IsFirewallFailure), as a read that fails
        }
        finally
        {
            Release(rule);
        }
    }

    /// <summary>
    /// Reads whether Windows Firewall is on for the current networks and whether it uses local rules, for troubleshooting.
    /// Needs no administrator. Returns null if Windows Firewall cannot be queried; never throws.
    /// </summary>
    public static FirewallState? ReadState()
    {
        object? policy = null;
        try
        {
            policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!)!;
            return ReadState(new ComPolicy((INetFwPolicy2)policy));
        }
        catch (Exception e) when (IsFirewallFailure(e) || e is InvalidCastException)
        {
            return null;
        }
        finally
        {
            Release(policy);
        }
    }

    /// <summary>Reads the state from a firewall policy (real or test). A part Windows does not answer with S_OK (or S_FALSE meaning "some") is left unread.</summary>
    internal static FirewallState ReadState(IFirewallPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        FirewallProfiles? current = null;
        FirewallProfiles on = FirewallProfiles.None, off = FirewallProfiles.None;
        if (policy.CurrentProfileTypes(out int bits) == 0)
        {
            current = (FirewallProfiles)bits & (FirewallProfiles.Domain | FirewallProfiles.Private | FirewallProfiles.Public);
            foreach (FirewallProfiles one in new[] { FirewallProfiles.Domain, FirewallProfiles.Private, FirewallProfiles.Public })
            {
                // one kind at a time: FirewallEnabled takes only one, and CurrentProfileTypes can hold several (Microsoft Learn, INetFwPolicy2::get_FirewallEnabled)
                if ((current & one) == 0 || policy.FirewallEnabled((int)one, out bool enabled) != 0) { continue; }
                if (enabled) { on |= one; } else { off |= one; }
            }
        }
        int hr = policy.LocalPolicyModifyState(out int state);
        LocalRulesUse rules = hr is not (0 or 1) ? LocalRulesUse.NotRead : (state, hr == 0) switch   // S_FALSE (1): it holds on some of the networks, not all
        {
            (0, true) => LocalRulesUse.Used,
            (0, false) => LocalRulesUse.UsedOnSome,
            (1, true) => LocalRulesUse.IgnoredByPolicy,
            (1, false) => LocalRulesUse.IgnoredByPolicyOnSome,
            (2, true) => LocalRulesUse.InboundBlocked,
            (2, false) => LocalRulesUse.InboundBlockedOnSome,
            _ => LocalRulesUse.NotKnown,
        };
        return new FirewallState { Current = current, On = on, Off = off, LocalRules = rules };
    }

    /// <summary>Windows Firewall's policy, read through its own interface so that S_FALSE is kept (late-bound COM drops it).</summary>
    private sealed class ComPolicy(INetFwPolicy2 policy) : IFirewallPolicy
    {
        public int CurrentProfileTypes(out int profiles) => policy.GetCurrentProfileTypes(out profiles);

        public int FirewallEnabled(int profile, out bool enabled)
        {
            int hr = policy.GetFirewallEnabled(profile, out short value);
            enabled = value != 0;   // VARIANT_BOOL: -1 is true
            return hr;
        }

        public int LocalPolicyModifyState(out int state) => policy.GetLocalPolicyModifyState(out state);
    }

    // INetFwPolicy2 from netfw.idl (Windows SDK 10.0.26100), in vtable order.
    // Only three readers are called; the other members are placeholders that keep the slots in place.
    [ComImport, Guid("98325047-C671-4174-8D81-DEFCD3F03186"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface INetFwPolicy2
    {
        [PreserveSig]
        int GetCurrentProfileTypes(out int profileTypesBitmask);

        [PreserveSig]
        int GetFirewallEnabled(int profileType, out short enabled);

        void PutFirewallEnabled();
        void GetExcludedInterfaces();
        void PutExcludedInterfaces();
        void GetBlockAllInboundTraffic();
        void PutBlockAllInboundTraffic();
        void GetNotificationsDisabled();
        void PutNotificationsDisabled();
        void GetUnicastResponsesToMulticastBroadcastDisabled();
        void PutUnicastResponsesToMulticastBroadcastDisabled();
        void GetRules();
        void GetServiceRestriction();
        void EnableRuleGroup();
        void IsRuleGroupEnabled();
        void RestoreLocalFirewallDefaults();
        void GetDefaultInboundAction();
        void PutDefaultInboundAction();
        void GetDefaultOutboundAction();
        void PutDefaultOutboundAction();
        void GetIsRuleGroupCurrentlyEnabled();

        [PreserveSig]
        int GetLocalPolicyModifyState(out int modifyState);
    }

    /// <summary>Releases a COM object now instead of waiting for the garbage collector.</summary>
    private static void Release(object? com)
    {
        if (com is not null && Marshal.IsComObject(com)) { _ = Marshal.ReleaseComObject(com); }
    }

    /// <summary>Holds the firewall policy and its rules for one call and releases them at the end.</summary>
    private sealed class Store : IDisposable
    {
        private readonly object _policy;
        private readonly object _rules;

        public Store()
        {
            _policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!)!;
            try
            {
                _rules = ((dynamic)_policy).Rules;
            }
            catch
            {
                Release(_policy);
                throw;
            }
        }

        public dynamic Rules => _rules;

        public void Dispose()
        {
            Release(_rules);
            Release(_policy);
        }
    }

    private static void CheckName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!PlainName().IsMatch(name)) { throw new ArgumentException($"Not a plain rule name: '{name}'.", nameof(name)); }
    }

    [GeneratedRegex("^SgcLabs-[A-Za-z][A-Za-z0-9_-]{0,63}(-HomeNetwork)?\\z", RegexOptions.CultureInvariant)]   // a service's name, as the speed limit's, and the rule's own end
    private static partial Regex PlainName();
}
