// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;

namespace PuddleJumper.Core;

/// <summary>One TCP port something listens on: where, and which process.</summary>
/// <param name="Address">The address it listens on.</param>
/// <param name="Port">The port.</param>
/// <param name="ProcessId">The process that listens.</param>
public sealed record TcpListenerEntry(IPAddress Address, int Port, int ProcessId);

/// <summary>One TCP connection's end on this PC: its own address and port, the other end's, and the process that holds this end.</summary>
/// <param name="Local">This end's address.</param>
/// <param name="LocalPort">This end's port.</param>
/// <param name="Remote">The other end's address.</param>
/// <param name="RemotePort">The other end's port.</param>
/// <param name="ProcessId">The process that holds this end.</param>
public sealed record TcpConnectionEntry(IPAddress Local, int LocalPort, IPAddress Remote, int RemotePort, int ProcessId);

/// <summary>
/// Which process listens on a port, and which holds a connection (Windows' TCP tables with owners). A Snowflake proxy's status page is
/// believed only when it came from the proxy's own process: the page is read over a connection to 127.0.0.1, and the process that took
/// that very connection is looked up before anything is sent on it (<see cref="ServerOf(int, int)"/>). Another program on the port is
/// not the proxy however well it imitates the page.
/// </summary>
public static class ProxyListeners
{
    private const int AfInet = 2, AfInet6 = 23, TableOwnerPidListener = 3, TableOwnerPidConnections = 4, NoError = 0, InsufficientBuffer = 122;

    /// <summary>The TCP listeners on this PC, with their owners (IPv4 and IPv6).</summary>
    /// <exception cref="Win32Exception">Windows would not say.</exception>
    public static IReadOnlyList<TcpListenerEntry> Read() => [.. Table(AfInet, TableOwnerPidListener, ParseV4), .. Table(AfInet6, TableOwnerPidListener, ParseV6)];

    /// <summary>
    /// Null when what takes a connection to 127.0.0.1:<paramref name="port"/> is <paramref name="processId"/>, listening there alone, and that process listens on the
    /// port nowhere but on this PC; otherwise why not, as a plain sentence. Windows gives a connection to the listener on its exact address before one on every
    /// address (0.0.0.0), and a program of another account cannot listen on the exact address the proxy holds (Microsoft Learn, "Using SO_REUSEADDR and
    /// SO_EXCLUSIVEADDRUSE"): so a program listening on the same port at another address (every address, [::1], 127.0.0.2) is beside the proxy, never in its
    /// place, and is no reason to doubt its page.
    /// </summary>
    public static string? Problem(IEnumerable<TcpListenerEntry> listeners, int port, int processId)
    {
        ArgumentNullException.ThrowIfNull(listeners);
        TcpListenerEntry[] there = [.. listeners.Where(l => l.Port == port)];
        if (there.Length == 0) { return "nothing listens on its port"; }
        if (processId > 0 && there.Any(l => l.ProcessId == processId && !IPAddress.IsLoopback(l.Address))) { return "its port is open to more than this PC"; }
        TcpListenerEntry[] taking = [.. there.Where(l => l.Address.Equals(IPAddress.Loopback))];
        if (taking.Length == 0) { return there.All(l => l.ProcessId == processId) ? "nothing listens on its port" : "something other than Puddle Jumper listens on its port"; }
        if (processId <= 0 || taking.Any(l => l.ProcessId != processId)) { return "something other than Puddle Jumper listens on its port"; }
        return null;
    }

    /// <summary>
    /// The process at the other end of this program's connection from 127.0.0.1:<paramref name="localPort"/> to 127.0.0.1:<paramref name="port"/>: Windows' row for that
    /// end (local 127.0.0.1:<paramref name="port"/>, remote 127.0.0.1:<paramref name="localPort"/>) names the process that took the connection. 0 when there is no such row.
    /// </summary>
    /// <exception cref="Win32Exception">Windows would not say.</exception>
    public static int ServerOf(int port, int localPort) => ServerOf(Table(AfInet, TableOwnerPidConnections, ParseConnectionsV4), port, localPort);

    /// <summary>As <see cref="ServerOf(int, int)"/>, from rows already read. Two rows for the one connection (which Windows never gives) are no answer.</summary>
    public static int ServerOf(IEnumerable<TcpConnectionEntry> connections, int port, int localPort)
    {
        ArgumentNullException.ThrowIfNull(connections);
        TcpConnectionEntry[] ends = [.. connections.Where(c => c.LocalPort == port && c.RemotePort == localPort && c.Local.Equals(IPAddress.Loopback) && c.Remote.Equals(IPAddress.Loopback))];
        return ends.Length == 1 ? ends[0].ProcessId : 0;
    }

    /// <summary>The rows of an IPv4 <c>MIB_TCPTABLE_OWNER_PID</c> of connections: the same six numbers as <see cref="ParseV4"/>, with the remote end kept.</summary>
    internal static IReadOnlyList<TcpConnectionEntry> ParseConnectionsV4(byte[] table)
    {
        ArgumentNullException.ThrowIfNull(table);
        List<TcpConnectionEntry> rows = [];
        int count = Count(table, 24);
        for (int i = 0; i < count; i++)
        {
            int at = 4 + (i * 24);
            rows.Add(new TcpConnectionEntry(new IPAddress(BitConverter.ToUInt32(table, at + 4)), Port(table, at + 8), new IPAddress(BitConverter.ToUInt32(table, at + 12)), Port(table, at + 16), BitConverter.ToInt32(table, at + 20)));
        }
        return rows;
    }

    /// <summary>The rows of an IPv4 <c>MIB_TCPTABLE_OWNER_PID</c>: a count, then per row the state, local address, local port, remote address, remote port and owning process (six 32-bit numbers).</summary>
    internal static IReadOnlyList<TcpListenerEntry> ParseV4(byte[] table)
    {
        ArgumentNullException.ThrowIfNull(table);
        List<TcpListenerEntry> rows = [];
        int count = Count(table, 24);
        for (int i = 0; i < count; i++)
        {
            int at = 4 + (i * 24);
            rows.Add(new TcpListenerEntry(new IPAddress(BitConverter.ToUInt32(table, at + 4)), Port(table, at + 8), BitConverter.ToInt32(table, at + 20)));
        }
        return rows;
    }

    /// <summary>The rows of an IPv6 <c>MIB_TCP6TABLE_OWNER_PID</c>: a count, then per row the local address (16 bytes), its scope, the local port, the remote address (16 bytes), its scope, the remote port, the state and the owning process.</summary>
    internal static IReadOnlyList<TcpListenerEntry> ParseV6(byte[] table)
    {
        ArgumentNullException.ThrowIfNull(table);
        List<TcpListenerEntry> rows = [];
        int count = Count(table, 56);
        for (int i = 0; i < count; i++)
        {
            int at = 4 + (i * 56);
            rows.Add(new TcpListenerEntry(new IPAddress(table.AsSpan(at, 16), BitConverter.ToUInt32(table, at + 16)), Port(table, at + 20), BitConverter.ToInt32(table, at + 52)));
        }
        return rows;
    }

    private static int Count(byte[] table, int rowBytes)
    {
        if (table.Length < 4) { return 0; }
        int count = BitConverter.ToInt32(table, 0);
        return count < 0 || (long)count * rowBytes + 4 > table.Length ? throw new InvalidDataException("The TCP table is shorter than it says.") : count;
    }

    private static int Port(byte[] table, int at) => (table[at] << 8) | table[at + 1];   // the port is in network order, in the low 16 bits of a 32-bit number

    private static List<T> Table<T>(int family, int tableClass, Func<byte[], IReadOnlyList<T>> parse)
    {
        int size = 16 * 1024;
        for (int attempt = 0; attempt < 8; attempt++)   // the table can grow between asking its size and reading it
        {
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                int result = NativeMethods.GetExtendedTcpTable(buffer, ref size, false, family, tableClass, 0);
                if (result == NoError)
                {
                    byte[] bytes = new byte[size];
                    Marshal.Copy(buffer, bytes, 0, size);
                    return [.. parse(bytes)];
                }
                if (result != InsufficientBuffer) { throw new Win32Exception(result); }
                size += 4096;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        throw new Win32Exception(InsufficientBuffer);
    }

    private static class NativeMethods
    {
        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int GetExtendedTcpTable(IntPtr table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool sort, int family, int tableClass, uint reserved);
    }
}
