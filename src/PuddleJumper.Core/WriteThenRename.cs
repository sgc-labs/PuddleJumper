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
/// Replaces a file in the proxy's folder so a sign-out, restart or power cut leaves either the old file or the new one, never a mix.
/// The content goes to the name plus <see cref="Suffix"/>, is flushed and read back, then takes the old name in one atomic step
/// (<see cref="SafeFs.RenameChild"/>). The next write, or removing the folder, clears a leftover from a cut write.
/// Security: only administrators can change the proxy's folder, and every step works by name relative to the folder's handle,
/// never by a path a link could redirect.
/// </summary>
internal static class WriteThenRename
{
    /// <summary>What goes after a file's name for the new content, while it is being written.</summary>
    public const string Suffix = ".new";

    /// <summary>
    /// How many times the rename is tried, 100 ms apart. A running proxy briefly holds its settings file open when it reads it,
    /// and an open file cannot be replaced.
    /// </summary>
    public const int RenameTries = 5;

    private static readonly TimeSpan RenameWait = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// Writes <paramref name="bytes"/> to <paramref name="name"/> in <paramref name="folder"/>, replacing the file there, if there is one.
    /// Nothing under that name changes until the new file is whole and checked, and a failure up to then removes the new file and leaves the name as it was.
    /// A failure in the look at the file afterwards leaves what is under the name in doubt: a caller that can put the old bytes back does so.
    /// </summary>
    /// <param name="securityDescriptor">Owner and permissions for the new file (from <see cref="SafeFs.FromSddl"/>), or null to inherit the folder's.</param>
    /// <param name="hooks">For tests.</param>
    /// <exception cref="IOException">The new file was not written as given, or could not take the old file's place.</exception>
    /// <exception cref="UnsafePathException">The file now under the name is not the one that was written and checked.</exception>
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
            // The file under the name must be the one we wrote and checked, not another dropped at the .new name before the rename.
            // Only administrators can change the folder, so this is a second line of defence.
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
