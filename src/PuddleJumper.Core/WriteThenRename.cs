// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

using System.ComponentModel;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>The moments of <see cref="WriteThenRename.Replace"/> a test can look at (and stand in for a cut at).</summary>
internal enum ReplaceStep
{
    /// <summary>A leftover of an earlier, cut write has been taken away.</summary>
    LeftoverGone,

    /// <summary>The new file exists beside the old one, empty.</summary>
    Made,

    /// <summary>The new file holds all the new bytes and they are on the disk.</summary>
    Written,

    /// <summary>The new file was read back and is what was asked for.</summary>
    Checked,

    /// <summary>The new file replaced the old one.</summary>
    Renamed,
}

/// <summary>What a test puts in to watch or slow <see cref="WriteThenRename.Replace"/>. The app has neither.</summary>
internal sealed class ReplaceHooks
{
    /// <summary>Called after each step. What the folder holds then is what a cut at that moment leaves.</summary>
    public Action<ReplaceStep>? After { get; init; }

    /// <summary>Waits between two tries of the rename (the real wait when null).</summary>
    public Action<TimeSpan>? Wait { get; init; }
}

/// <summary>
/// Replaces a file in the proxy's folder so that signing out, a restart or a power cut at any moment leaves a whole file: the old one or the
/// new one, never a mixture (sgc-labs/PuddleJumper#7). The new content goes to a file of the same name with <see cref="Suffix"/> after it, is
/// flushed to the disk and read back, and only then takes the old file's name in one step (<see cref="SafeFs.RenameChild"/>). A leftover of a
/// write that was cut is taken away at the start of the next one, and by the removal of the folder. The folder is the proxy's own, which only
/// administrators can change, and every step is by name relative to its handle, never by a path a link could redirect.
/// </summary>
internal static class WriteThenRename
{
    /// <summary>What goes after a file's name for the new content, while it is being written.</summary>
    public const string Suffix = ".new";

    /// <summary>
    /// How many times the rename is tried, a tenth of a second apart. A running proxy opens its settings file for an instant when it reads it,
    /// and a file open like that cannot be replaced until it is closed.
    /// </summary>
    public const int RenameTries = 5;

    private static readonly TimeSpan RenameWait = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Puts <paramref name="bytes"/> in <paramref name="folder"/> as <paramref name="name"/>, the file that was there or none. It is not
    /// changed until the new one is whole and checked; a failure at any step takes the new file away again and leaves the old one as it was.
    /// </summary>
    /// <param name="folder">The proxy's folder, opened.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="bytes">All of the new content.</param>
    /// <param name="securityDescriptor">The new file's owner and permissions (from <see cref="SafeFs.FromSddl"/>), or null to inherit the folder's.</param>
    /// <param name="hooks">For tests.</param>
    /// <exception cref="IOException">The new file was not written as given, or could not take the old one's place.</exception>
    /// <exception cref="UnsafePathException">The file that took the old one's place is not the one that was written and checked.</exception>
    public static void Replace(SafeNode folder, string name, byte[] bytes, byte[]? securityDescriptor, ReplaceHooks? hooks = null)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(bytes);
        string beside = name + Suffix;
        Delete(folder, beside);   // never trusted: it may be half written
        hooks?.After?.Invoke(ReplaceStep.LeftoverGone);
        try
        {
            string written;
            using (SafeNode file = SafeFs.CreateChild(folder, beside, directory: false, securityDescriptor))
            {
                written = file.FileId;
                hooks?.After?.Invoke(ReplaceStep.Made);
                SafeFs.ReplaceAll(file, bytes);   // writes, and flushes to the disk before it returns
                hooks?.After?.Invoke(ReplaceStep.Written);
                if (!SafeFs.ReadAll(file, bytes.Length + 1).AsSpan().SequenceEqual(bytes)) { throw new IOException($"{name} was not written as given."); }
                hooks?.After?.Invoke(ReplaceStep.Checked);
            }   // closed: a file that is open cannot be renamed
            Rename(folder, beside, name, hooks);
            // The file that now has the name must be the one made, written and checked above, not another put at the .new name between the close and the rename.
            // The folder is administrators' only, so nothing else can do that; this is a second line, not the first.
            using SafeNode now = SafeFs.OpenChild(folder, name, directory: false);
            if (!string.Equals(now.FileId, written, StringComparison.Ordinal)) { throw new UnsafePathException($"{name} is not the file that was written and checked; refused."); }
        }
        catch
        {
            try { Delete(folder, beside); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The write failed first; what it leaves is taken away by the next write or the removal of the folder.
            }
            throw;
        }
        hooks?.After?.Invoke(ReplaceStep.Renamed);
    }

    private static void Rename(SafeNode folder, string from, string to, ReplaceHooks? hooks)
    {
        for (int tries = 1; ; tries++)
        {
            try
            {
                SafeFs.RenameChild(folder, from, to, replace: true);
                return;
            }
            catch (IOException e) when (tries < RenameTries && e.InnerException is Win32Exception { NativeErrorCode: 5 or 32 })   // access denied, or in use: a reader has the old file open
            {
                if (hooks?.Wait is { } wait) { wait(RenameWait); }
                else { Thread.Sleep(RenameWait); }
            }
        }
    }

    private static void Delete(SafeNode folder, string name)
    {
        try
        {
            SafeFs.DeleteChild(folder, name);
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            // nothing there
        }
    }
}
