// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace PuddleJumper.Core;

/// <summary>A Windows Firewall rule, as far as telling whether it stops the sharing program needs (netfw.h, INetFwRule).</summary>
/// <param name="Program">The program it is for, or null for every program.</param>
/// <param name="Service">The service it is for, or null for any.</param>
/// <param name="OneAdapterOnly">It names the adapters it is for.</param>
internal sealed record FirewallRule(string Name, bool Enabled, int Direction, int Action, int Profiles, int Protocol, string? Program, string? Service,
    string? RemoteAddresses, string? LocalAddresses, string? RemotePorts, string? LocalPorts, string? InterfaceTypes, bool OneAdapterOnly = false);

/// <summary>
/// Reads <see cref="PcState"/> from Windows. It needs no administrator, changes nothing and sends nothing. What Windows does not say, or does not say for certain, is left out.
/// </summary>
public static class WindowsPcState
{
    private const int Outbound = 2, Block = 0, AnyProtocol = 256, TcpProtocol = 6, UdpProtocol = 17;

    /// <summary>What Windows says now.</summary>
    /// <param name="failing">Sharing is failing: also looks for a firewall rule that stops the sharing program, which means reading every rule.</param>
    public static PcState Read(bool failing)
    {
        FirewallState? wall = WindowsHomeNetworkBlocks.ReadState();
        return new PcState
        {
            Offline = failing && IsOffline(Route(IPAddress.Parse("203.0.113.1")), Route(IPAddress.Parse("2001:db8::1")), Connectivity()),   // addresses kept for documentation (RFC 5737, RFC 3849): only the way there is looked up
            Firewall = OffOf(wall, AnotherFirewallIsOn),
            Blocked = failing ? BlockedOf(wall, Rules, Path.Combine(SnowflakeProxy.RootPath, SnowflakeLayout.ExeName), SnowflakeProxy.ServiceName) : BlockedTraffic.None,
        };
    }

    /// <summary>
    /// Whether Windows Firewall is certainly off for a network this PC is on. A group policy can turn it on whatever this PC's own setting says, so under one nothing is said.
    /// Its setting is one for IPv4 and IPv6.
    /// </summary>
    internal static FirewallOff OffOf(FirewallState? wall, Func<bool> another)
    {
        if (wall is not { Off: not FirewallProfiles.None } || wall.LocalRules is not (LocalRulesUse.Used or LocalRulesUse.InboundBlocked)) { return FirewallOff.No; }
        return another() ? FirewallOff.AnotherIsOn : FirewallOff.Off;
    }

    /// <summary>
    /// What Windows Firewall stops the sharing program sending, by a rule made on this PC: an enabled outbound block for that program, or for every program, on every network this PC is on, to any address
    /// and port. A narrower rule is not named, as sharing may still work beside it. The home network rule is narrower: it is for home addresses only.
    /// </summary>
    internal static BlockedTraffic BlockedOf(FirewallState? wall, Func<IEnumerable<FirewallRule>> rules, string program, string service)
    {
        if (wall is not { Current: { } current } || current == FirewallProfiles.None || wall.On != current || wall.LocalRules is not (LocalRulesUse.Used or LocalRulesUse.InboundBlocked)) { return BlockedTraffic.None; }
        BlockedTraffic blocked = BlockedTraffic.None;
        try
        {
            foreach (FirewallRule r in rules())
            {
                if (!r.Enabled || r.Direction != Outbound || r.Action != Block || (r.Profiles & (int)current) != (int)current) { continue; }
                if (!string.IsNullOrEmpty(r.Program) && !SameProgram(r.Program, program)) { continue; }
                if (!string.IsNullOrEmpty(r.Service) && !string.Equals(r.Service, service, StringComparison.OrdinalIgnoreCase)) { continue; }
                if (r.OneAdapterOnly || !Any(r.RemoteAddresses) || !Any(r.LocalAddresses) || !Any(r.RemotePorts) || !Any(r.LocalPorts)
                    || !(Any(r.InterfaceTypes) || string.Equals(r.InterfaceTypes, "All", StringComparison.OrdinalIgnoreCase))) { continue; }
                blocked |= r.Protocol switch
                {
                    AnyProtocol => BlockedTraffic.Tcp | BlockedTraffic.Udp,
                    TcpProtocol => BlockedTraffic.Tcp,
                    UdpProtocol => BlockedTraffic.Udp,
                    _ => BlockedTraffic.None,
                };
            }
        }
        catch (Exception e) when (WindowsHomeNetworkBlocks.IsFirewallFailure(e) || e is InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
        {
            return BlockedTraffic.None;
        }
        return blocked;

        static bool Any(string? value) => string.IsNullOrEmpty(value) || value == "*";
    }

    private static bool SameProgram(string named, string program)
    {
        try { return string.Equals(SystemEnvironment.Expand(named), program, StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ArgumentException) { return false; }
    }

    /// <summary>Every rule made on this PC that blocks something going out; the others are not read whole.</summary>
    private static IEnumerable<FirewallRule> Rules()
    {
        dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!)!;
        try
        {
            foreach (dynamic rule in policy.Rules)
            {
                try
                {
                    if ((int)rule.Direction != Outbound || (int)rule.Action != Block || !(bool)rule.Enabled) { continue; }
                    yield return new FirewallRule((string?)rule.Name ?? string.Empty, true, Outbound, Block, (int)rule.Profiles, (int)rule.Protocol, (string?)rule.ApplicationName, (string?)rule.ServiceName,
                        (string?)rule.RemoteAddresses, (string?)rule.LocalAddresses, (string?)rule.RemotePorts, (string?)rule.LocalPorts, (string?)rule.InterfaceTypes, rule.Interfaces is not null);
                }
                finally { _ = Marshal.ReleaseComObject(rule); }
            }
        }
        finally { _ = Marshal.ReleaseComObject(policy); }
    }

    // ---- another maker's firewall ----

    /// <summary>
    /// Whether Windows Security Center lists a firewall that is on and is not Windows' own. Windows' own is told by its settings program, which is the same in every language;
    /// its name is not. False when Windows does not say.
    /// </summary>
    private static bool AnotherFirewallIsOn()
    {
        const int Firewall = 1;   // WSC_SECURITY_PROVIDER_FIREWALL
        object? list = null;
        try
        {
            list = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("17072F7B-9ABE-4A74-A261-1EB76B55107A"), throwOnError: true)!)!;   // WSCProductList
            IWSCProductList products = (IWSCProductList)list;
            if (products.Initialize(Firewall) != 0 || products.GetCount(out int count) != 0) { return false; }
            List<(int State, string? Path)> found = [];
            for (uint i = 0; i < count; i++)
            {
                if (products.GetItem(i, out IWscProduct product) != 0) { continue; }
                if (product.GetProductState(out int state) == 0 && product.GetRemediationPath(out string? path) == 0) { found.Add((state, path)); }
                _ = Marshal.ReleaseComObject(product);
            }
            return IsAnother(found);
        }
        catch (Exception e) when (e is COMException or InvalidCastException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or TypeLoadException)
        {
            return false;
        }
        finally
        {
            if (list is not null) { _ = Marshal.ReleaseComObject(list); }
        }
    }

    /// <summary>Whether one of these registered firewalls (its state, 0 for on, and what opens its settings) is on and is not Windows' own.</summary>
    internal static bool IsAnother(IEnumerable<(int State, string? Path)> firewalls) =>
        firewalls.Any(f => f.State == 0 && !string.IsNullOrWhiteSpace(f.Path) && !f.Path.TrimEnd().EndsWith("firewall.cpl", StringComparison.OrdinalIgnoreCase));

    // ---- offline ----

    /// <summary>Whether Windows has a way to an address; null when it does not say.</summary>
    internal enum Way
    {
        NotKnown,
        There,
        None,
    }

    /// <summary>
    /// Offline is said only when there is no way out over IPv4 and none over IPv6, and Windows does not say that there is internet. "No internet" from Windows alone is not enough: that is
    /// told by reaching a Microsoft server, which a web filter can stop. A virtual adapter leads nowhere by itself, so it does not hide that the PC is offline; a VPN that keeps its
    /// way out while the network under it is gone does.
    /// </summary>
    internal static bool IsOffline(Way v4, Way v6, int connectivity) => v4 == Way.None && v6 == Way.None && connectivity is not (InternetAccess or LimitedInternetAccess);

    private const int InternetAccess = 3, LimitedInternetAccess = 4, NotTold = 0;   // NL_NETWORK_CONNECTIVITY_LEVEL_HINT (nldef.h)

    private static Way Route(IPAddress to)
    {
        // SOCKADDR_IN and SOCKADDR_IN6 (ws2def.h, ws2ipdef.h): the family, then the port, then, for IPv6, the flow, then the address
        bool six = to.AddressFamily == AddressFamily.InterNetworkV6;
        byte[] address = new byte[six ? 28 : 16];
        BinaryPrimitives.WriteUInt16LittleEndian(address, (ushort)(six ? 23 : 2));
        to.GetAddressBytes().CopyTo(address, six ? 8 : 4);
        try
        {
            return NativeMethods.GetBestInterfaceEx(address, out _) switch
            {
                0 => Way.There,
                1231 or 1232 or 1168 => Way.None,   // ERROR_NETWORK_UNREACHABLE, ERROR_HOST_UNREACHABLE, ERROR_NOT_FOUND
                _ => Way.NotKnown,
            };
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return Way.NotKnown; }
    }

    private static int Connectivity()
    {
        try
        {
            byte[] hint = new byte[12];   // NL_NETWORK_CONNECTIVITY_HINT: the level, the cost, then flags
            return NativeMethods.GetNetworkConnectivityHint(hint) == 0 ? BinaryPrimitives.ReadInt32LittleEndian(hint) : NotTold;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return NotTold; }   // before Windows 10 2004
    }

    private static class NativeMethods
    {
        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetBestInterfaceEx(byte[] destination, out uint index);

        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetNetworkConnectivityHint(byte[] hint);
    }

    // iwscapi.h, in vtable order after IDispatch; only what is called here
    [ComImport, Guid("722A338C-6E8E-4E72-AC27-1417FB0C81C2"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IWSCProductList
    {
        [PreserveSig]
        int Initialize(int provider);

        [PreserveSig]
        int GetCount(out int count);

        [PreserveSig]
        int GetItem(uint index, out IWscProduct product);
    }

    [ComImport, Guid("8C38232E-3A45-4A27-92B0-1A16A975F669"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface IWscProduct
    {
        [PreserveSig]
        int GetProductName([MarshalAs(UnmanagedType.BStr)] out string? name);

        [PreserveSig]
        int GetProductState(out int state);

        [PreserveSig]
        int GetSignatureStatus(out int status);

        [PreserveSig]
        int GetRemediationPath([MarshalAs(UnmanagedType.BStr)] out string? path);
    }
}
