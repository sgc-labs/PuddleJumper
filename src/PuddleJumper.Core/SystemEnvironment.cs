// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace PuddleJumper.Core;

/// <summary>
/// Expands names such as %ProgramFiles% with Windows' own values for the whole PC, never this process's. The elevated helper gets a fixed
/// environment without them (lib/sgc-shared/docs/elevated-helper.md, "The launcher"), and the person's environment is theirs to change.
/// </summary>
public static class SystemEnvironment
{
    /// <summary>
    /// A command line can be no longer (Microsoft Learn, CreateProcessW). ExpandEnvironmentStringsForUser does not say what size it
    /// needs, so the room is fixed.
    /// </summary>
    private const int MaxChars = 32_767;

    /// <summary>
    /// A name that is not a system variable is left as written, as Windows does. Throws <see cref="Win32Exception"/> if Windows does not
    /// expand the text, as for a result that does not fit.
    /// </summary>
    public static string Expand(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!text.Contains('%', StringComparison.Ordinal)) { return text; }
        char[] buffer = new char[MaxChars];
        // no token: the system variables only, never the person's (Microsoft Learn, userenv.h)
        if (!NativeMethods.ExpandEnvironmentStringsForUserW(IntPtr.Zero, text, buffer, buffer.Length))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        int end = Array.IndexOf(buffer, '\0');
        return end < 0 ? throw new Win32Exception(0, "Windows gave an expanded string with no end.") : new string(buffer, 0, end);
    }

    private static class NativeMethods
    {
        [DllImport("userenv.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ExpandEnvironmentStringsForUserW(IntPtr token, string source, [Out] char[] destination, int size);
    }
}
