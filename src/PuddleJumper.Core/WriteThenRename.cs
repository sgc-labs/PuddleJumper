// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors

using System.ComponentModel;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>Where a test can look, or stand in for a power cut.</summary>
internal enum ReplaceStep
{
    /// <summary>What an earlier, cut write left has been taken away.</summary>
    LeftoverGone,

    /// <summary>Beside the old one, empty.</summary>
    Made,

    /// <summary>All the new bytes are on the disk.</summary>
    Written,

    /// <summary>Read back, and as asked for.</summary>
    Checked,

    Renamed,
}

/// <summary>For tests. The app has none.</summary>
internal sealed class ReplaceHooks
{
    /// <summary>What the folder holds at each call is what a cut at that moment leaves.</summary>
    public Action<ReplaceStep>? After { get; init; }

    /// <summary>Between two tries of the rename; the real wait when null.</summary>
    public Action<TimeSpan>? Wait { get; init; }

    /// <summary>
    /// The new file while it is open, from <see cref="ReplaceStep.Made"/> to just before <see cref="ReplaceStep.Renamed"/>: nobody else can
    /// open it then, a test included.
    /// </summary>
    public SafeNode? File { get; internal set; }
}

/// <summary>
/// Replaces a file in the proxy's folder so that a sign-out, restart or power cut leaves the old file or the new one, never a mix. The
/// content goes to the name plus <see cref="Suffix"/>, is flushed and read back, then takes the old name in one step through the handle it
/// was written with, so what gets the name is the file that was checked. Only administrators can change the folder, and every step works by
/// name relative to its handle, never by a path a link could redirect.
/// </summary>
internal static class WriteThenRename
{
    public const string Suffix = ".new";

    /// <summary>A running proxy briefly holds its settings file open when it reads it, and an open file cannot be replaced.</summary>
    public const int RenameTries = 5;

    private static readonly TimeSpan RenameWait = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// A failure before the new file is whole and checked removes it and leaves the name as it was. A failure in the look at the file
    /// afterwards leaves what is under the name in doubt: a caller that can put the old bytes back does so.
    /// </summary>
    /// <param name="securityDescriptor">Owner and permissions for the new file, or null to inherit the folder's.</param>
    /// <exception cref="IOException">The new file was not written as given, or could not take the old file's place.</exception>
    /// <exception cref="UnsafePathException">What is at the new file's name is a link, has another name too, or is not the file that was
    /// written. Nothing was renamed.</exception>
    /// <exception cref="RenameNotConfirmedException">It took the old file's place, but the look at what is under the name then
    /// failed.</exception>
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
            // shared with no one, so nobody can change it or move it away between the check and the rename
            using SafeNode file = SafeFs.CreateChild(folder, beside, directory: false, securityDescriptor, exclusive: true, toRename: true);
            if (hooks is not null) { hooks.File = file; }
            hooks?.After?.Invoke(ReplaceStep.Made);
            SafeFs.ReplaceAll(file, bytes);   // writes, and flushes to the disk before it returns
            hooks?.After?.Invoke(ReplaceStep.Written);
            if (!SafeFs.ReadAll(file, bytes.Length + 1).AsSpan().SequenceEqual(bytes)) { throw new IOException($"{name} was not written as given."); }
            hooks?.After?.Invoke(ReplaceStep.Checked);
            Rename(folder, file, beside, name, hooks);
        }
        catch
        {
            try { Delete(folder, beside); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The next write, or the removal of the folder, takes it away.
            }
            throw;
        }
        finally
        {
            if (hooks is not null) { hooks.File = null; }
        }
        hooks?.After?.Invoke(ReplaceStep.Renamed);
    }

    private static void Rename(SafeNode folder, SafeNode file, string from, string to, ReplaceHooks? hooks)
    {
        for (int tries = 1; ; tries++)
        {
            try
            {
                SafeFs.RenameChild(folder, file, from, to, replace: true);
                return;
            }
            // access denied, or in use: a reader has the old file open. Not SafeFs.StillHeld: that has waited its second already
            catch (IOException e) when (tries < RenameTries && e.InnerException is Win32Exception { NativeErrorCode: 5 or 32 })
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
        }
    }
}
