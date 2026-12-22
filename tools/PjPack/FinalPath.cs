// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PjPack;

/// <summary>
/// Where a path really leads: links, junctions, short names, a drive letter made with subst and the <c>\\?\</c> form are all told as the one place on the disk, so two
/// names for one folder compare as one. What is not there yet is told by the folder above it that is.
/// </summary>
public static class FinalPath
{
    /// <exception cref="IOException">Windows would not say.</exception>
    public static string Of(string path)
    {
        string there = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        Stack<string> below = [];
        while (!Path.Exists(there) && Path.GetDirectoryName(there) is { } above)
        {
            below.Push(Path.GetFileName(there));
            there = above;
        }
        using SafeFileHandle handle = NativeMethods.CreateFileW(there, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);   // no access, share everything, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS (a folder)
        if (handle.IsInvalid) { throw Refused(path); }
        char[] name = new char[32768];
        uint length = NativeMethods.GetFinalPathNameByHandleW(handle, name, (uint)name.Length, 0);
        if (length == 0 || length >= name.Length) { throw Refused(path); }
        string real = new(name, 0, (int)length);
        real = real.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + real[8..] : real.StartsWith(@"\\?\", StringComparison.Ordinal) ? real[4..] : real;
        return below.Aggregate(real, Path.Combine);
    }

    /// <summary>Whether a folder is another, or anywhere inside it.</summary>
    public static bool IsInside(string folder, string other)
    {
        string a = Of(folder), b = Of(other);
        return a.Equals(b, StringComparison.OrdinalIgnoreCase) || a.StartsWith(Path.EndsInDirectorySeparator(b) ? b : b + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);   // a drive's root ends in its separator already
    }

    private static IOException Refused(string path) => new($"Windows would not say where {path} is: {new Win32Exception(Marshal.GetLastPInvokeError()).Message}");

    private static class NativeMethods
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, [Out] char[] name, uint length, uint flags);
    }
}
