// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>Whether the sharing program that is set up is the one that comes with this app.</summary>
public enum SharingProgramState
{
    /// <summary>The state could not be told (unreadable, too big, or the bundled copy is not the pinned one). Nothing is offered.</summary>
    Unknown = 0,

    /// <summary>Sharing is not set up on this PC.</summary>
    NotSetUp,

    /// <summary>The program in use is the one that comes with this app.</summary>
    UpToDate,

    /// <summary>The program in use came with an earlier version of the app, and the bundled one replaces it at the next install or by Start sharing (Windows asks once).</summary>
    UpdateReady,

    /// <summary>
    /// An update was cut short between its two renames: the program is missing and the old one sits beside it, so sharing cannot start.
    /// Start sharing or the next install finishes the job: the helper puts the old program back first, then carries on.
    /// It is offered only when the bundled program is the pinned one, as for <see cref="UpdateReady"/>.
    /// </summary>
    NeedsRepair,

    /// <summary>
    /// The program in use is neither the bundled one nor one from an earlier version: a newer app's, or a changed file.
    /// Start sharing or the next install puts the bundled one back, as for <see cref="UpdateReady"/>.
    /// </summary>
    Different,

    /// <summary>
    /// Sharing is set up (its folder and setup's marker exist) but the program is gone, with no old one beside it; for example an antivirus removed it.
    /// One button puts the bundled one back (Windows asks once). It is offered only when that is the pinned one, as for <see cref="UpdateReady"/>.
    /// </summary>
    Missing,

    /// <summary>
    /// Sharing is set up but its program is missing, and the bundled copy is gone too or is not the pinned one.
    /// The app cannot start or repair it; installing Puddle Jumper again brings the copy back.
    /// </summary>
    NoCopy,
}

/// <summary>What <see cref="SharingProgramUpdate.Presence"/> finds on disk: whether sharing's folder and its program are there.</summary>
public enum SharingProgramPresence
{
    /// <summary>It could not tell.</summary>
    Unknown = 0,

    /// <summary>Sharing's folder is not there.</summary>
    NoFolder,

    /// <summary>The folder is there and the program is in it.</summary>
    Program,

    /// <summary>The folder is there and the program is not.</summary>
    NoProgram,
}

/// <summary>
/// Tells whether the sharing program in use is the one this version comes with, by hashing it and comparing with the pinned hash.
/// Only the account that set up sharing can read the program; under any other account it cannot tell, and nothing is offered.
/// Reads at most <see cref="MaxBytes"/> bytes and does not throw. Hashing a large file is slow, so the app calls <see cref="CheckAsync"/>.
/// It checks the attributes (refusing a link or a folder), then opens by path, so a name swapped for a link in between would be read through.
/// That is safe because this class changes nothing, and the elevated helper checks everything again, by handle.
/// </summary>
public static class SharingProgramUpdate
{
    /// <summary>The most bytes the program may have (the helper's limit too).</summary>
    public const long MaxBytes = 64L * 1024 * 1024;

    /// <summary>Reads the state on a background thread, since hashing a large file is slow.</summary>
    /// <param name="proxyRoot">The proxy's folder.</param>
    /// <param name="pinnedSha256">SHA-256 of the program this version comes with.</param>
    /// <param name="installedExe">The bundled program; it must be the pinned one for an update to be offered. Null means do not look.</param>
    /// <param name="cancel">Stops the reading; the result is then <see cref="SharingProgramState.Unknown"/>.</param>
    /// <param name="earlierSha256">Hashes of programs earlier versions came with. A match gives <see cref="SharingProgramState.UpdateReady"/>; any other program gives <see cref="SharingProgramState.Different"/>.</param>
    public static Task<SharingProgramState> CheckAsync(string proxyRoot, string pinnedSha256, string? installedExe = null, IReadOnlyCollection<string>? earlierSha256 = null, CancellationToken cancel = default) =>
        Task.Run(() => Check(proxyRoot, pinnedSha256, installedExe, earlierSha256, cancel), CancellationToken.None);

    /// <summary>
    /// Whether another account or program can change sharing's folder or the one above it, by the helper's own rule: the helper then
    /// refuses every run. False for a folder this account cannot look at, and for an empty one, which a set-up replaces.
    /// </summary>
    public static bool IsOpenToOthers(string proxyRoot) => IsOpenToOthers(proxyRoot, RightsOf);

    internal static bool IsOpenToOthers(string proxyRoot, Func<string, byte[]> rightsOf)
    {
        ArgumentNullException.ThrowIfNull(proxyRoot);
        if (!HasSomethingInIt(proxyRoot)) { return false; }
        if (OthersCanChange(proxyRoot, parent: false, rightsOf)) { return true; }
        return Path.GetDirectoryName(proxyRoot) is { } above && OthersCanChange(above, parent: true, rightsOf);
    }

    private static byte[] RightsOf(string folder)
    {
        using SafeNode node = SafeFs.OpenRoot(folder, directory: true);
        return SafeFs.GetSecurity(node);
    }

    private static bool HasSomethingInIt(string folder)
    {
        try { return Directory.EnumerateFileSystemEntries(folder).Any(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Each folder is looked at on its own: the one above sharing's is closed to this account on a PC that is as it should be, which stops a look down the path.</summary>
    internal static bool OthersCanChange(string folder, bool parent, Func<string, byte[]>? rightsOf = null)
    {
        try { return AdminOnly.CheckDescriptor(folder, (rightsOf ?? RightsOf)(folder), parent) is not null; }
        catch (UnsafePathException) { return true; }   // a link, which the helper refuses too
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }   // not known: as if it had not been looked at
    }

    /// <summary>Reads files, so do not call it on a window's thread.</summary>
    /// <param name="installedExe">The bundled program; it must be the pinned one for an update to be offered. Null means do not look.</param>
    /// <param name="earlierSha256">Hashes of programs earlier versions came with. A match gives <see cref="SharingProgramState.UpdateReady"/>; any other program gives <see cref="SharingProgramState.Different"/>.</param>
    /// <param name="cancel">If cancelled, the result is <see cref="SharingProgramState.Unknown"/>.</param>
    public static SharingProgramState Check(string proxyRoot, string pinnedSha256, string? installedExe = null, IReadOnlyCollection<string>? earlierSha256 = null, CancellationToken cancel = default)
    {
        try
        {
            if (string.IsNullOrEmpty(proxyRoot) || !Path.IsPathFullyQualified(proxyRoot) || pinnedSha256 is null || pinnedSha256.Length != 64 || !pinnedSha256.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return SharingProgramState.Unknown;
            }
            // Not Directory.Exists, which is false too for a folder this account may not look into.
            try { if ((File.GetAttributes(proxyRoot) & FileAttributes.Directory) == 0) { return SharingProgramState.NotSetUp; } }
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return SharingProgramState.NotSetUp; }
            string program = Path.Combine(proxyRoot, SnowflakeLayout.ExeName);
            string? inUse = Hash(program, cancel);
            if (inUse is null)
            {
                if (Path.Exists(program)) { return SharingProgramState.Unknown; }   // there, but not a file this app may read: nothing is offered
                string old = Path.Combine(proxyRoot, SnowflakeLayout.OldExeName);
                if (!Path.Exists(old))
                {
                    // Program gone with nothing beside it, e.g. removed by an antivirus. Only reported for a folder our setup made (its marker), as the helper requires.
                    if (!File.Exists(Path.Combine(proxyRoot, SnowflakeLayout.MarkerName))) { return SharingProgramState.Unknown; }
                    return Offerable(pinnedSha256, installedExe, cancel) ? SharingProgramState.Missing : SharingProgramState.NoCopy;
                }
                // A run cut short between its renames: no program at its name, and the old one (a plain file) beside it.
                if (Hash(old, cancel) is null) { return SharingProgramState.Unknown; }
                return Offerable(pinnedSha256, installedExe, cancel) ? SharingProgramState.NeedsRepair : SharingProgramState.NoCopy;
            }
            if (string.Equals(inUse, pinnedSha256, StringComparison.Ordinal)) { return SharingProgramState.UpToDate; }
            if (!Offerable(pinnedSha256, installedExe, cancel)) { return SharingProgramState.Unknown; }
            return earlierSha256 is not null && earlierSha256.Contains(inUse, StringComparer.Ordinal) ? SharingProgramState.UpdateReady : SharingProgramState.Different;
        }
        catch (Exception)
        {
            return SharingProgramState.Unknown;   // never an exception: whatever went wrong, nothing is offered
        }
    }

    /// <summary>
    /// What is on disk, without reading the program: cheap enough for every poll, so a window can tell when to look again with <see cref="CheckAsync"/>.
    /// Does not throw; <see cref="SharingProgramPresence.Unknown"/> when it cannot tell.
    /// </summary>
    public static SharingProgramPresence Presence(string proxyRoot)
    {
        try
        {
            if (string.IsNullOrEmpty(proxyRoot) || !Path.IsPathFullyQualified(proxyRoot)) { return SharingProgramPresence.Unknown; }
            if (!Directory.Exists(proxyRoot)) { return SharingProgramPresence.NoFolder; }
            return Path.Exists(Path.Combine(proxyRoot, SnowflakeLayout.ExeName)) ? SharingProgramPresence.Program : SharingProgramPresence.NoProgram;
        }
        catch (Exception)
        {
            return SharingProgramPresence.Unknown;
        }
    }

    /// <summary>The helper puts in place only the copy that comes with the app, and only when it is the pinned one: no button for a run that would be refused.</summary>
    private static bool Offerable(string pinnedSha256, string? installedExe, CancellationToken cancel) =>
        installedExe is null || string.Equals(Hash(installedExe, cancel), pinnedSha256, StringComparison.Ordinal);

    /// <summary>The file's SHA-256, or null when it is not a plain file, is too big, or cannot be read in full.</summary>
    private static string? Hash(string path, CancellationToken cancel)
    {
        try
        {
            FileInfo info = new(path);
            if (!info.Exists || (info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0 || info.Length > MaxBytes) { return null; }
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[81920];
            long total = 0;
            int got;
            while ((got = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancel.ThrowIfCancellationRequested();
                total += got;
                if (total > MaxBytes) { return null; }   // it grew while it was read
                hash.AppendData(buffer, 0, got);
            }
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }
}
