// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Buffers.Binary;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace PuddleJumper.Core;

/// <summary>A Windows Firewall rule, as far as telling whether it stops the sharing program needs (netfw.h, INetFwRule).</summary>
/// <param name="Program">The program it is for, or null for every program.</param>
/// <param name="Service">The service it is for, or null for any.</param>
/// <param name="OnlySome">It is for some adapters, one Store app or some people only.</param>
internal sealed record FirewallRule(string Name, bool Enabled, int Direction, int Action, int Profiles, int Protocol, string? Program, string? Service,
    string? RemoteAddresses, string? LocalAddresses, string? RemotePorts, string? LocalPorts, string? InterfaceTypes, bool OnlySome = false);

/// <summary>
/// What Windows Firewall really does for one kind of network, with every policy counted in (MSFT_NetFirewallProfile, the active store).
/// </summary>
internal readonly record struct ActiveProfile(bool? On, bool? UsesLocalRules);

/// <summary>
/// Keeps two answers of <see cref="WindowsPcState.OffOf"/> for two minutes: that another maker's firewall is on, and that a policy has
/// Windows Firewall on although this PC's own setting says off. Both can be so for good, and the questions behind them are slow. No other
/// answer is kept: another firewall may still be starting, and "Windows Firewall is off." asks the person to do something. A kept answer
/// goes at once when Windows' quick one changes.
/// </summary>
/// <param name="clock">Milliseconds that only go forward.</param>
internal sealed class KeptFirewallAnswer(Func<long> clock)
{
    private const long KeptFor = 2 * 60 * 1000;

    private readonly Lock _gate = new();
    private FirewallState? _wall;
    private FirewallOff _answer;
    private long _until = long.MinValue;

    public FirewallOff Of(FirewallState? wall, Func<FirewallProfiles, ActiveProfile> active, Func<bool?> another)
    {
        lock (_gate)
        {
            if (clock() < _until && wall == _wall) { return _answer; }
            bool byPolicy = false;
            _answer = WindowsPcState.OffOf(wall, kind => { ActiveProfile inForce = active(kind); byPolicy |= inForce.On == true; return inForce; }, another);
            (_wall, _until) = (wall, byPolicy || _answer == FirewallOff.AnotherIsOn ? clock() + KeptFor : long.MinValue);
            return _answer;
        }
    }
}

/// <summary>
/// Reads <see cref="PcState"/> from Windows. It needs no administrator and changes nothing. What Windows does not say for certain is left
/// out.
/// </summary>
public static class WindowsPcState
{
    private const int Outbound = 2, Block = 0, AnyProtocol = 256, TcpProtocol = 6, UdpProtocol = 17;

    /// <summary>What Windows says now.</summary>
    /// <param name="failing">Sharing is failing: also looks for the reason.</param>
    public static PcState Read(bool failing)
    {
        FirewallState? wall = WindowsHomeNetworkBlocks.ReadState();
        FirewallOff off = Kept.Of(wall, Active, AnotherFirewallIsOn);
        if (!failing) { return new PcState { Firewall = off }; }
        // addresses kept for documentation (RFC 5737, RFC 3849): only the way there is looked up
        if (IsOffline(Route(IPAddress.Parse("203.0.113.1")), Route(IPAddress.Parse("2001:db8::1")), Connectivity(), Proxy())) { return new PcState { Offline = true, Firewall = off }; }
        return new PcState { Firewall = off, Blocked = BlockedNow(RulesForNow, rules => BlockedOf(wall, Active, rules, Path.Join(SnowflakeProxy.RootPath, SnowflakeLayout.ExeName), SnowflakeProxy.ServiceName)) };
    }

    private static readonly KeptFirewallAnswer Kept = new(() => Environment.TickCount64);

    /// <summary>
    /// What blocks sharing, by rules read just now: a rule read before is named only while it is there, as the person may have just taken
    /// it away.
    /// </summary>
    /// <param name="rulesForNow">The rules, read again whatever is kept when asked to; and whether they are ones read before.</param>
    /// <param name="blockedOf"><see cref="BlockedOf"/> for this PC.</param>
    internal static FirewallBlock BlockedNow(Func<bool, (IReadOnlyList<FirewallRule> Rules, bool Kept)> rulesForNow, Func<Func<IEnumerable<FirewallRule>>, FirewallBlock> blockedOf)
    {
        bool kept = false;
        FirewallBlock blocked = blockedOf(() => { (IReadOnlyList<FirewallRule> rules, kept) = rulesForNow(false); return rules; });
        return kept && blocked != default ? blockedOf(() => rulesForNow(true).Rules) : blocked;
    }

    /// <summary>
    /// Whether Windows Firewall is certainly off for every network this PC is on. This PC's own setting is asked first, since that is
    /// quick; a policy can overrule it, so only what is really in force counts. Its setting is one for IPv4 and IPv6.
    /// </summary>
    /// <param name="another">Whether another maker's firewall is on, or null when Windows does not say.</param>
    internal static FirewallOff OffOf(FirewallState? wall, Func<FirewallProfiles, ActiveProfile> active, Func<bool?> another)
    {
        if (wall is not { Current: { } current } || current == FirewallProfiles.None || wall.Off != current || !Each(current).All(p => active(p).On == false)) { return FirewallOff.No; }
        return another() switch { true => FirewallOff.AnotherIsOn, false => FirewallOff.Off, null => FirewallOff.OffAndNoMoreKnown };
    }

    private static IEnumerable<FirewallProfiles> Each(FirewallProfiles of) => new[] { FirewallProfiles.Domain, FirewallProfiles.Private, FirewallProfiles.Public }.Where(p => (of & p) != 0);

    /// <summary>
    /// What Windows Firewall stops the sharing program sending, by a rule made on this PC: an enabled outbound block for that program, or
    /// for every program, on every network this PC is on, to any address and port. A narrower rule, such as the home network's, is not
    /// named, as sharing may still work beside it.
    /// </summary>
    internal static FirewallBlock BlockedOf(FirewallState? wall, Func<FirewallProfiles, ActiveProfile> active, Func<IEnumerable<FirewallRule>> rules, string program, string service)
    {
        if (wall is not { Current: { } current } || current == FirewallProfiles.None || wall.On != current) { return default; }
        string? tcp = null, udp = null;
        foreach (FirewallRule r in rules())
        {
            if (!r.Enabled || r.OnlySome || r.Direction != Outbound || r.Action != Block || (r.Profiles & (int)current) != (int)current) { continue; }
            if (!string.IsNullOrEmpty(r.Program) && !SameProgram(r.Program, program)) { continue; }
            if (!string.IsNullOrEmpty(r.Service) && !string.Equals(r.Service, service, StringComparison.OrdinalIgnoreCase)) { continue; }
            if (!Any(r.RemoteAddresses) || !Any(r.LocalAddresses) || !Any(r.RemotePorts) || !Any(r.LocalPorts)
                || !(Any(r.InterfaceTypes) || string.Equals(r.InterfaceTypes, "All", StringComparison.OrdinalIgnoreCase))) { continue; }
            if (r.Protocol is AnyProtocol or TcpProtocol) { tcp ??= r.Name; }
            if (r.Protocol is AnyProtocol or UdpProtocol) { udp ??= r.Name; }
        }
        return (tcp ?? udp) is not null && Each(current).All(p => active(p) is { On: true, UsesLocalRules: true }) ? new(tcp, udp) : default;

        static bool Any(string? value) => string.IsNullOrEmpty(value) || value == "*";
    }

    private static bool SameProgram(string named, string program)
    {
        try { return string.Equals(SystemEnvironment.Expand(named), program, StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or ArgumentException) { return false; }
    }

    /// <summary>
    /// What is really in force for a kind of network. Asking Windows' management interface takes a moment, so only once there is something
    /// to confirm.
    /// </summary>
    internal static ActiveProfile Active(FirewallProfiles kind)
    {
        try
        {
            ManagementScope scope = new(@"\\.\root\StandardCimv2");
            scope.Connect();
            System.Management.EnumerationOptions options = new() { Context = new ManagementNamedValueCollection { { "PolicyStore", "ActiveStore" } }, Timeout = TimeSpan.FromSeconds(10) };
            using ManagementObjectSearcher searcher = new(scope, new ObjectQuery("SELECT * FROM MSFT_NetFirewallProfile"), options);
            using ManagementObjectCollection found = searcher.Get();
            foreach (ManagementBaseObject profile in found)
            {
                using (profile)
                {
                    // "MSFT|FW|FirewallProfile|Private", in every language
                    if (profile["InstanceID"] is string id && id.EndsWith("|" + kind, StringComparison.OrdinalIgnoreCase)) { return new(Told(profile["Enabled"]), Told(profile["AllowLocalFirewallRules"])); }
                }
            }
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { }
        return default;

        // GpoBoolean: 2 is "not configured"
        static bool? Told(object? value) => value is ushort n ? n switch { 0 => false, 1 => true, _ => null } : null;
    }

    private static readonly Lock RulesGate = new();
    private static IReadOnlyList<FirewallRule> _rules = [];
    private static long _rulesUntil = long.MinValue;

    /// <summary>
    /// The rules that block something going out, kept for five minutes: there can be a thousand rules, and reading them takes half a
    /// second.
    /// </summary>
    /// <param name="again">Reads them now, whatever is kept.</param>
    /// <returns>The rules, and whether they are ones read before. What could not be read is not kept: the next look tries again.</returns>
    private static (IReadOnlyList<FirewallRule> Rules, bool Kept) RulesForNow(bool again)
    {
        lock (RulesGate)
        {
            if (!again && Environment.TickCount64 < _rulesUntil) { return (_rules, true); }
            _rulesUntil = long.MinValue;
            try { _rules = [.. Rules()]; }
            catch (Exception e) when (WindowsHomeNetworkBlocks.IsFirewallFailure(e) || e is InvalidCastException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return ([], false); }
            _rulesUntil = Environment.TickCount64 + 5 * 60 * 1000;
            return (_rules, false);
        }
    }

    /// <summary>The rules made on this PC that block something going out; the others are not read whole.</summary>
    /// <param name="all">Every rule, for a test that they can be read.</param>
    internal static IEnumerable<FirewallRule> Rules(bool all = false)
    {
        dynamic policy = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2", throwOnError: true)!)!;
        try
        {
            foreach (dynamic rule in policy.Rules)
            {
                try
                {
                    if (!all && ((int)rule.Direction != Outbound || (int)rule.Action != Block || !(bool)rule.Enabled)) { continue; }
                    yield return RuleOf(rule);
                }
                finally { _ = Marshal.ReleaseComObject(rule); }
            }
        }
        finally { _ = Marshal.ReleaseComObject(policy); }
    }

    /// <summary>One of Windows' rules (INetFwRule3).</summary>
    internal static FirewallRule RuleOf(dynamic rule)
    {
        bool some = rule.Interfaces is not null || !string.IsNullOrEmpty((string?)rule.LocalAppPackageId) || !string.IsNullOrEmpty((string?)rule.LocalUserAuthorizedList) || !string.IsNullOrEmpty((string?)rule.LocalUserOwner);
        return new FirewallRule((string?)rule.Name ?? string.Empty, (bool)rule.Enabled, (int)rule.Direction, (int)rule.Action, (int)rule.Profiles, (int)rule.Protocol, (string?)rule.ApplicationName, (string?)rule.ServiceName,
            (string?)rule.RemoteAddresses, (string?)rule.LocalAddresses, (string?)rule.RemotePorts, (string?)rule.LocalPorts, (string?)rule.InterfaceTypes, some);
    }

    // ---- another maker's firewall ----

    /// <summary>
    /// Whether Windows Security Center lists a firewall that is on and is not Windows' own, which is told by its settings program, as its
    /// name differs by language. Null when Windows does not say: the service behind it starts a while after Windows.
    /// </summary>
    internal static bool? AnotherFirewallIsOn()
    {
        const int Firewall = 1;   // WSC_SECURITY_PROVIDER_FIREWALL
        object? list = null;
        try
        {
            // WSCProductList
            list = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("17072F7B-9ABE-4A74-A261-1EB76B55107A"), throwOnError: true)!)!;
            IWSCProductList products = (IWSCProductList)list;
            if (products.Initialize(Firewall) != 0 || products.GetCount(out int count) != 0) { return null; }
            List<(int State, string? Path)> found = [];
            for (uint i = 0; i < count; i++)
            {
                if (products.GetItem(i, out IWscProduct product) != 0) { return null; }
                bool told = product.GetProductState(out int state) == 0 & product.GetRemediationPath(out string? path) == 0;
                _ = Marshal.ReleaseComObject(product);
                if (!told) { return null; }
                found.Add((state, path));
            }
            return count == 0 ? null : IsAnother(found);   // Windows' own is always on the list: an empty one is not filled yet
        }
        catch (Exception e) when (e is COMException or InvalidCastException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or TypeLoadException)
        {
            return null;
        }
        finally
        {
            if (list is not null) { _ = Marshal.ReleaseComObject(list); }
        }
    }

    /// <summary>
    /// Whether one of these registered firewalls (its state, 0 for on, and what opens its settings) is on and is not Windows' own.
    /// </summary>
    internal static bool IsAnother(IEnumerable<(int State, string? Path)> firewalls) =>
        firewalls.Any(f => f.State == 0 && !string.IsNullOrWhiteSpace(f.Path) && !f.Path.TrimEnd().EndsWith("firewall.cpl", StringComparison.OrdinalIgnoreCase));

    // ---- offline ----

    /// <summary>Whether Windows has a way to an address.</summary>
    internal enum Way
    {
        NotKnown,
        There,
        None,
    }

    /// <summary>
    /// Offline is said only when there is no way out over IPv4 and none over IPv6, and Windows says there is no connection, or a local one
    /// only. "No internet" from Windows alone is not enough: that is told by reaching a Microsoft server, which a web filter can stop. A
    /// virtual adapter leads nowhere by itself, but it hides that the PC is offline where Windows looks for a proxy; a VPN that keeps its
    /// way out while the network under it is gone always does. A PC that goes through a proxy may have no way out of its own and be online:
    /// nothing is said where one is set, and where Windows looks for one by itself (its usual setting) only when there is no connection at
    /// all.
    /// </summary>
    internal static bool IsOffline(Way v4, Way v6, int connectivity, ProxyUse proxy) =>
        v4 == Way.None && v6 == Way.None && (connectivity == NoConnection || (connectivity == LocalOnly && proxy == ProxyUse.None)) && proxy != ProxyUse.SetOrNotKnown;

    // NL_NETWORK_CONNECTIVITY_LEVEL_HINT (nldef.h); 0 also for a moment as Windows starts
    private const int NotTold = 0, NoConnection = 1, LocalOnly = 2;

    /// <summary>How Windows is set to use a proxy.</summary>
    internal enum ProxyUse
    {
        /// <summary>One is set, for this person or for the PC, or Windows does not say.</summary>
        SetOrNotKnown,

        /// <summary>None is set, and Windows looks for one on the network by itself.</summary>
        LookedFor,

        None,
    }

    /// <summary>
    /// Reads the settings for this person (WinINet's) and for the PC (WinHTTP's). Only the settings: nothing is looked for on the network.
    /// </summary>
    internal static ProxyUse Proxy()
    {
        NativeMethods.PersonsProxy person = default;
        NativeMethods.PcsProxy pc = default;
        try
        {
            // WINHTTP_ACCESS_TYPE_NAMED_PROXY
            if (!NativeMethods.WinHttpGetDefaultProxyConfiguration(out pc) || pc.Access == 3) { return ProxyUse.SetOrNotKnown; }
            // ERROR_FILE_NOT_FOUND: this person has no such settings
            if (!NativeMethods.WinHttpGetIEProxyConfigForCurrentUser(out person)) { return Marshal.GetLastPInvokeError() == 2 ? ProxyUse.None : ProxyUse.SetOrNotKnown; }
            if (Any(person.Script) || Any(person.Proxy)) { return ProxyUse.SetOrNotKnown; }
            return person.LooksForOne != 0 ? ProxyUse.LookedFor : ProxyUse.None;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return ProxyUse.SetOrNotKnown; }
        finally
        {
            // GlobalAlloc's, and freeing none is nothing
            foreach (IntPtr text in new[] { person.Script, person.Proxy, person.Bypass, pc.Proxy, pc.Bypass }) { Marshal.FreeHGlobal(text); }
        }

        static bool Any(IntPtr text) => !string.IsNullOrWhiteSpace(Marshal.PtrToStringUni(text));
    }

    internal static Way Route(IPAddress to) =>
        Route(to, address => (NativeMethods.GetBestInterfaceEx(address, out uint named), named), Adapters);

    /// <summary>Whether there is a way to an address, by what Windows answers.</summary>
    /// <param name="to">The address.</param>
    /// <param name="best">Windows' answer for the address, and the adapter it names.</param>
    /// <param name="adapters">This PC's adapters, asked about the address.</param>
    internal static Way Route(IPAddress to, Func<byte[], (int Answer, uint Named)> best, Func<byte[], IReadOnlyCollection<Adapter>> adapters)
    {
        // SOCKADDR_IN and SOCKADDR_IN6 (ws2def.h, ws2ipdef.h): the family, then the port, then, for IPv6, the flow, then the address
        bool six = to.AddressFamily == AddressFamily.InterNetworkV6;
        byte[] address = new byte[28];
        BinaryPrimitives.WriteUInt16LittleEndian(address, (ushort)(six ? 23 : 2));
        to.GetAddressBytes().CopyTo(address, six ? 8 : 4);
        try
        {
            (int answer, uint named) = best(address);
            if (answer == 0) { return WayBy(named, adapters(address)); }
            return IsNoWay(answer) ? Way.None : Way.NotKnown;
        }
        catch (NetworkInformationException) { return Way.NotKnown; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return Way.NotKnown; }
    }

    // ERROR_NETWORK_UNREACHABLE, ERROR_HOST_UNREACHABLE, ERROR_NOT_FOUND; ERROR_NOT_SUPPORTED: this PC has no such family
    private static bool IsNoWay(int answer) => answer is 1231 or 1232 or 1168 or 50;

    /// <summary>A network adapter: its state, and Windows' answer when asked for a way to the address over it.</summary>
    internal readonly record struct Adapter(uint Index, OperationalStatus State, int Answer)
    {
        internal bool HasWay => !IsNoWay(Answer);

        internal bool IsDown => State is OperationalStatus.Down or OperationalStatus.NotPresent or OperationalStatus.LowerLayerDown;
    }

    /// <summary>
    /// Windows may still name an adapter that has lost its connection. That is no way out, unless another that may be up has one.
    /// </summary>
    internal static Way WayBy(uint named, IReadOnlyCollection<Adapter> adapters)
    {
        bool down = adapters.Any(a => a.Index == named && a.IsDown);
        bool another = adapters.Any(a => a.HasWay && !a.IsDown);
        return down && !another ? Way.None : Way.There;
    }

    internal static IReadOnlyCollection<Adapter> Adapters(byte[] address)
    {
        bool six = address[0] == 23;
        List<Adapter> found = [];
        byte[] route = new byte[104], source = new byte[28];   // MIB_IPFORWARD_ROW2, SOCKADDR_INET
        foreach (NetworkInterface one in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (!one.Supports(six ? NetworkInterfaceComponent.IPv6 : NetworkInterfaceComponent.IPv4)) { continue; }
            IPInterfaceProperties has = one.GetIPProperties();
            uint index = (uint)(six ? has.GetIPv6Properties().Index : has.GetIPv4Properties().Index);
            int answer = NativeMethods.GetBestRoute2(IntPtr.Zero, index, IntPtr.Zero, address, 0, route, source);
            found.Add(new Adapter(index, one.OperationalStatus, answer));
        }
        return found;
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
        internal static extern int GetBestRoute2(IntPtr luid, uint index, IntPtr from, byte[] to, uint sort, byte[] route, byte[] source);

        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetNetworkConnectivityHint(byte[] hint);

        [DllImport("winhttp.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool WinHttpGetIEProxyConfigForCurrentUser(out PersonsProxy config);

        [DllImport("winhttp.dll", ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool WinHttpGetDefaultProxyConfiguration(out PcsProxy config);

        /// <summary>WINHTTP_CURRENT_USER_IE_PROXY_CONFIG.</summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct PersonsProxy
        {
            public int LooksForOne;
            public IntPtr Script, Proxy, Bypass;
        }

        /// <summary>WINHTTP_PROXY_INFO.</summary>
        [StructLayout(LayoutKind.Sequential)]
        internal struct PcsProxy
        {
            public int Access;
            public IntPtr Proxy, Bypass;
        }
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
