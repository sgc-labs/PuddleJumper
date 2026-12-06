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

/// <summary>
/// Which process listens on a port (Windows' TCP table with owners). A Snowflake proxy's status page is believed only when it is
/// the proxy's own process that listens there, on this PC alone: another program that took the port, or one that listens beside it,
/// is not the proxy however well it imitates the page.
/// </summary>
public static class ProxyListeners
{
    private const int AfInet = 2, AfInet6 = 23, TableOwnerPidListener = 3, NoError = 0, InsufficientBuffer = 122;

    /// <summary>The TCP listeners on this PC, with their owners (IPv4 and IPv6).</summary>
    /// <exception cref="Win32Exception">Windows would not say.</exception>
    public static IReadOnlyList<TcpListenerEntry> Read() => [.. Table(AfInet, ParseV4), .. Table(AfInet6, ParseV6)];

    /// <summary>Null when the only listeners on <paramref name="port"/> are on this PC's own address and owned by <paramref name="processId"/> (and there is one); otherwise why not, as a plain sentence.</summary>
    public static string? Problem(IEnumerable<TcpListenerEntry> listeners, int port, int processId)
    {
        ArgumentNullException.ThrowIfNull(listeners);
        TcpListenerEntry[] there = [.. listeners.Where(l => l.Port == port)];
        if (there.Length == 0) { return "nothing listens on its port"; }
        if (there.Any(l => !IPAddress.IsLoopback(l.Address))) { return "its port is open to more than this PC"; }
        if (processId <= 0 || there.Any(l => l.ProcessId != processId)) { return "something other than Puddle Jumper listens on its port"; }
        return null;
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

    private static List<TcpListenerEntry> Table(int family, Func<byte[], IReadOnlyList<TcpListenerEntry>> parse)
    {
        int size = 16 * 1024;
        for (int attempt = 0; attempt < 8; attempt++)   // the table can grow between asking its size and reading it
        {
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                int result = NativeMethods.GetExtendedTcpTable(buffer, ref size, false, family, TableOwnerPidListener, 0);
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
