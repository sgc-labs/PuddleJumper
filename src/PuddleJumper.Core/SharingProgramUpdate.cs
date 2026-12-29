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

    /// <summary>
    /// The program in use came with an earlier version of the app; the next install or Start sharing puts the bundled one in its place
    /// (Windows asks once).
    /// </summary>
    UpdateReady,

    /// <summary>As <see cref="UpdateReady"/>, for a program known to keep a stop through a restart.</summary>
    UpdateReadyKeepsStop,

    /// <summary>
    /// An update was cut short between its two renames: the program is missing and the old one sits beside it, so sharing cannot start.
    /// Start sharing or the next install finishes the job. Offered only when the bundled program is the pinned one, as for
    /// <see cref="UpdateReady"/>.
    /// </summary>
    NeedsRepair,

    /// <summary>
    /// The program in use is neither the bundled one nor one from an earlier version: a newer app's, or a changed file. Start sharing or
    /// the next install puts the bundled one back, as for <see cref="UpdateReady"/>.
    /// </summary>
    Different,

    /// <summary>
    /// Sharing is set up (its folder and setup's marker exist) but the program is gone, with no old one beside it, as when an antivirus
    /// removed it. One button puts the bundled one back, when that is the pinned one, as for <see cref="UpdateReady"/>.
    /// </summary>
    Missing,

    /// <summary>
    /// Sharing is set up but its program is missing, and the bundled copy is gone too or is not the pinned one. Installing Puddle Jumper
    /// again brings the copy back.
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
/// Tells whether the sharing program in use is the one this version comes with, by its hash. Only the account that set up sharing can read
/// the program; under any other it cannot tell, and nothing is offered. Reads at most <see cref="MaxBytes"/> bytes and does not throw. It
/// checks the attributes (refusing a link or a folder), then opens by path, so a name swapped for a link in between would be read through.
/// That is safe because this class changes nothing, and the elevated helper checks everything again, by handle.
/// </summary>
public static class SharingProgramUpdate
{
    /// <summary>The most bytes the program may have (the helper's limit too).</summary>
    public const long MaxBytes = 64L * 1024 * 1024;

    /// <summary>Reads the state on a background thread, since hashing a large file is slow.</summary>
    /// <param name="proxyRoot">The proxy's folder.</param>
    /// <param name="pinnedSha256">SHA-256 of the program this version comes with.</param>
    /// <param name="installedExe">The bundled program; it must be the pinned one for an update to be offered. Null means do not
    /// look.</param>
    /// <param name="cancel">Stops the reading; the result is then <see cref="SharingProgramState.Unknown"/>.</param>
    /// <param name="earlierSha256">Hashes of programs earlier versions came with. A match gives
    /// <see cref="SharingProgramState.UpdateReady"/>; any other program gives <see cref="SharingProgramState.Different"/>.</param>
    /// <param name="keepsStopSha256">Those of them that keep a stop through a restart.</param>
    public static Task<SharingProgramState> CheckAsync(
        string proxyRoot,
        string pinnedSha256,
        string? installedExe = null,
        IReadOnlyCollection<string>? earlierSha256 = null,
        IReadOnlyCollection<string>? keepsStopSha256 = null,
        CancellationToken cancel = default) =>
        Task.Run(() => Check(proxyRoot, pinnedSha256, installedExe, earlierSha256, keepsStopSha256, cancel), CancellationToken.None);

    /// <summary>
    /// Whether another account or program can change sharing's folder or the one above it, by the helper's own rule: the helper then
    /// refuses every run. False for an empty folder, which a set-up replaces. A set-up lets one person read sharing's folder, the one in
    /// the service's rules: refused to them it counts as open, and refused to anybody else it is as it should be.
    /// </summary>
    /// <param name="proxyRoot">Sharing's folder.</param>
    /// <param name="helperFollows">The helper runs next. It may look into a folder closed to this account, and puts its rights
    /// right.</param>
    public static bool IsOpenToOthers(string proxyRoot, bool helperFollows = false) =>
        IsOpenToOthers(proxyRoot, RightsOf,
            () => !helperFollows && NamesOnly(() => WindowsServiceQuery.Rules(SnowflakeProxy.ServiceName), ThisAccount));

    internal static bool IsOpenToOthers(string proxyRoot, Func<string, byte[]> rightsOf, Func<bool> mayRead)
    {
        ArgumentNullException.ThrowIfNull(proxyRoot);
        bool open = false, refused = false;
        try { open = AdminOnly.CheckDescriptor(proxyRoot, rightsOf(proxyRoot), parent: false) is not null; }
        catch (UnsafePathException) { return true; }   // a link, which the helper refuses too
        catch (Exception e) when (KeptSharing.IsDenied(e)) { refused = true; }
        catch (Exception e) when (e is not OutOfMemoryException) { }   // not known: as if it had not been looked at
        try
        {
            if (!Directory.EnumerateFileSystemEntries(proxyRoot).Any()) { return false; }
        }
        catch (Exception e) when (KeptSharing.IsDenied(e)) { refused = true; }
        catch (Exception e) when (KeptSharing.IsHeld(e)) { }   // a program can keep it from being listed, but not its rights from being read
        catch (IOException) { return false; }
        if (open || (refused && mayRead())) { return true; }
        return Path.GetDirectoryName(proxyRoot) is { } above && OthersCanChange(above, parent: true, rightsOf);
    }

    /// <summary>Whether the service's rules name this account and no other person. False when they cannot be read.</summary>
    internal static bool NamesOnly(Func<string?> rules, Func<string?> account)
    {
        try
        {
            return rules() is { } sddl && ServiceSddl.PeopleNamed(sddl) is [string one]
                && string.Equals(one, account(), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }
    }

    private static string? ThisAccount()
    {
        using System.Security.Principal.WindowsIdentity me = System.Security.Principal.WindowsIdentity.GetCurrent();
        return me.User?.Value;
    }

    internal static byte[] RightsOf(string folder)
    {
        using SafeNode node = SafeFs.OpenRootForPermissions(folder);
        return SafeFs.GetSecurity(node);
    }

    /// <summary>Each folder on its own: the one above sharing's is closed to this account, which stops a look down the path.</summary>
    internal static bool OthersCanChange(string folder, bool parent, Func<string, byte[]>? rightsOf = null)
    {
        try { return AdminOnly.CheckDescriptor(folder, (rightsOf ?? RightsOf)(folder), parent) is not null; }
        catch (UnsafePathException) { return true; }   // a link, which the helper refuses too
        catch (Exception e) when (e is not OutOfMemoryException) { return false; }   // not known: as if it had not been looked at
    }

    /// <summary>Reads files, so do not call it on a window's thread.</summary>
    /// <param name="installedExe">The bundled program; it must be the pinned one for an update to be offered. Null means do not
    /// look.</param>
    /// <param name="earlierSha256">Hashes of programs earlier versions came with. A match gives
    /// <see cref="SharingProgramState.UpdateReady"/>; any other program gives <see cref="SharingProgramState.Different"/>.</param>
    /// <param name="keepsStopSha256">Those of them that keep a stop through a restart.</param>
    /// <param name="cancel">If cancelled, the result is <see cref="SharingProgramState.Unknown"/>.</param>
    public static SharingProgramState Check(
        string proxyRoot,
        string pinnedSha256,
        string? installedExe = null,
        IReadOnlyCollection<string>? earlierSha256 = null,
        IReadOnlyCollection<string>? keepsStopSha256 = null,
        CancellationToken cancel = default)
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
            string program = Path.Join(proxyRoot, SnowflakeLayout.ExeName);
            string? inUse = Hash(program, cancel);
            if (inUse is null)
            {
                // there, but not a file this app may read: nothing is offered
                if (Path.Exists(program)) { return SharingProgramState.Unknown; }
                string old = Path.Join(proxyRoot, SnowflakeLayout.OldExeName);
                if (!Path.Exists(old))
                {
                    // Program gone with nothing beside it. Only reported for a folder our setup made (its marker), as the helper requires.
                    if (!File.Exists(Path.Join(proxyRoot, SnowflakeLayout.MarkerName))) { return SharingProgramState.Unknown; }
                    return Offerable(pinnedSha256, installedExe, cancel) ? SharingProgramState.Missing : SharingProgramState.NoCopy;
                }
                // A run cut short between its renames: no program at its name, and the old one (a plain file) beside it.
                if (Hash(old, cancel) is null) { return SharingProgramState.Unknown; }
                return Offerable(pinnedSha256, installedExe, cancel) ? SharingProgramState.NeedsRepair : SharingProgramState.NoCopy;
            }
            if (string.Equals(inUse, pinnedSha256, StringComparison.Ordinal)) { return SharingProgramState.UpToDate; }
            if (!Offerable(pinnedSha256, installedExe, cancel)) { return SharingProgramState.Unknown; }
            if (earlierSha256?.Contains(inUse, StringComparer.Ordinal) is not true) { return SharingProgramState.Different; }
            bool keepsStop = keepsStopSha256?.Contains(inUse, StringComparer.Ordinal) is true;
            return keepsStop ? SharingProgramState.UpdateReadyKeepsStop : SharingProgramState.UpdateReady;
        }
        catch (Exception)
        {
            return SharingProgramState.Unknown;   // never an exception: whatever went wrong, nothing is offered
        }
    }

    /// <summary>
    /// What is on disk, without reading the program: cheap enough for every poll, so a window can tell when to look again with
    /// <see cref="CheckAsync"/>. Does not throw; <see cref="SharingProgramPresence.Unknown"/> when it cannot tell.
    /// </summary>
    public static SharingProgramPresence Presence(string proxyRoot)
    {
        try
        {
            if (string.IsNullOrEmpty(proxyRoot) || !Path.IsPathFullyQualified(proxyRoot)) { return SharingProgramPresence.Unknown; }
            // as in Check: Directory.Exists and Path.Exists are false too for what this account may not look at
            if (!IsThere(proxyRoot, out FileAttributes kind) || (kind & FileAttributes.Directory) == 0) { return SharingProgramPresence.NoFolder; }
            bool there = IsThere(Path.Join(proxyRoot, SnowflakeLayout.ExeName), out _);
            return there ? SharingProgramPresence.Program : SharingProgramPresence.NoProgram;
        }
        catch (Exception)
        {
            return SharingProgramPresence.Unknown;
        }
    }

    private static bool IsThere(string path, out FileAttributes kind)
    {
        try
        {
            kind = File.GetAttributes(path);
            return true;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            kind = default;
            return false;
        }
    }

    /// <summary>The helper puts in place only the pinned copy that comes with the app: no button for a run that would be refused.</summary>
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
