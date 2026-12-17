// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Security.Cryptography;

namespace PuddleJumper.Core;

/// <summary>Whether the sharing program that is set up is the one that comes with this app.</summary>
public enum SharingProgramState
{
    /// <summary>It could not be told (the program could not be read, is not a file this app may read, is too big, or the copy that comes with the app is not the one this version was built with), so nothing is offered.</summary>
    Unknown = 0,

    /// <summary>Sharing is not set up on this PC.</summary>
    NotSetUp,

    /// <summary>The program in use is the one that comes with this app.</summary>
    UpToDate,

    /// <summary>The program in use is one an earlier version of the app came with, and the one that comes with this app is ready to be put in its place (one button, Windows asks once).</summary>
    UpdateReady,

    /// <summary>
    /// A run that replaces the program was cut short between its two renames: the program is not at its name and the old one is beside it, so sharing cannot start
    /// until it is put back. The same one button finishes it (the helper puts the old program back first, then goes on); it is offered only when the one that comes
    /// with the app is the pinned one, as for <see cref="UpdateReady"/>. Nothing else starts that repair: the app's button is the trigger.
    /// </summary>
    NeedsRepair,

    /// <summary>
    /// The program in use is neither the one that comes with this app nor one an earlier version came with: a newer version's (an older app put over a newer one),
    /// or a changed file. It is not called older (issue #97); the one that comes with this app can be put back with the same button, as for <see cref="UpdateReady"/>.
    /// </summary>
    Different,

    /// <summary>
    /// Sharing is set up (its folder and setup's marker are there) but the program is gone, with no old one beside it (#81): for example an antivirus removed it. The one that comes
    /// with the app can be put back with one button (Windows asks once); it is offered only when that is the pinned one, as for <see cref="UpdateReady"/>.
    /// </summary>
    Missing,

    /// <summary>
    /// Sharing is set up but its program is not at its name, and the copy that comes with the app cannot be put there: that copy is gone too, or is not the pinned one
    /// (#192). Nothing here can start or repair it: installing Puddle Jumper again brings the copy back.
    /// </summary>
    NoCopy,
}

/// <summary>
/// Tells whether the sharing program in use is the one this version of the app comes with (issue sgc-labs/Chappaai#233), by hashing the program (the
/// account that set sharing up can read it; under any other account it is not told, and nothing is offered) and comparing it with the one this version was built with. Reads one file
/// at most <see cref="MostBytes"/> long, and never throws. It does not open the file by handle as the helper does: it looks at the file's attributes and
/// refuses a link or a folder, then opens it by path for reading, so a name swapped for a link between the two steps would be read through (nothing is
/// written and nothing is offered on that account alone, since the helper checks all over again, and by handle). It is slow for a large file, so the app calls it away from
/// its window's thread (<see cref="CheckAsync"/>). Nothing here changes anything: the change is the elevated helper's, and it checks all
/// over again.
/// </summary>
public static class SharingProgramUpdate
{
    /// <summary>The most bytes the program may have (the helper's limit too).</summary>
    public const long MostBytes = 64L * 1024 * 1024;

    /// <summary>The state, read away from the caller's thread.</summary>
    /// <param name="proxyRoot">The proxy's folder.</param>
    /// <param name="pinnedSha256">The SHA-256 of the program this version comes with.</param>
    /// <param name="installedExe">The program that comes with the app (it must be the pinned one for an update to be offered), or null to not look.</param>
    /// <param name="cancel">Gives up the reading: the result is then <see cref="SharingProgramState.Unknown"/>.</param>
    /// <param name="earlierSha256">The SHA-256 of every program an earlier version came with: only one of these is <see cref="SharingProgramState.UpdateReady"/>; any other is <see cref="SharingProgramState.Different"/>.</param>
    public static Task<SharingProgramState> CheckAsync(string proxyRoot, string pinnedSha256, string? installedExe = null, IReadOnlyCollection<string>? earlierSha256 = null, CancellationToken cancel = default) =>
        Task.Run(() => Check(proxyRoot, pinnedSha256, installedExe, earlierSha256, cancel), CancellationToken.None);

    /// <summary>The state. Reads files: not for a window's thread.</summary>
    /// <param name="proxyRoot">The proxy's folder.</param>
    /// <param name="pinnedSha256">The SHA-256 of the program this version comes with.</param>
    /// <param name="installedExe">The program that comes with the app (it must be the pinned one for an update to be offered), or null to not look.</param>
    /// <param name="cancel">Gives up the reading: the result is then <see cref="SharingProgramState.Unknown"/>.</param>
    /// <param name="earlierSha256">The SHA-256 of every program an earlier version came with: only one of these is <see cref="SharingProgramState.UpdateReady"/>; any other is <see cref="SharingProgramState.Different"/>.</param>
    public static SharingProgramState Check(string proxyRoot, string pinnedSha256, string? installedExe = null, IReadOnlyCollection<string>? earlierSha256 = null, CancellationToken cancel = default)
    {
        try
        {
            if (string.IsNullOrEmpty(proxyRoot) || !Path.IsPathFullyQualified(proxyRoot) || pinnedSha256 is null || pinnedSha256.Length != 64 || !pinnedSha256.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')))
            {
                return SharingProgramState.Unknown;
            }
            if (!Directory.Exists(proxyRoot)) { return SharingProgramState.NotSetUp; }
            string program = Path.Combine(proxyRoot, SnowflakeLayout.ExeName);
            string? inUse = Hash(program, cancel);
            if (inUse is null)
            {
                if (Path.Exists(program)) { return SharingProgramState.Unknown; }   // there, but not a file this app may read: nothing is offered
                string old = Path.Combine(proxyRoot, SnowflakeLayout.OldExeName);
                if (!Path.Exists(old))
                {
                    // Gone with nothing beside it (#81), for example taken by an antivirus: said only of a folder this app's setup made (its marker), as the helper requires.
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

    /// <summary>The helper puts in place only the copy that comes with the app, and only when it is the pinned one: no button for a run that would be refused.</summary>
    private static bool Offerable(string pinnedSha256, string? installedExe, CancellationToken cancel) =>
        installedExe is null || string.Equals(Hash(installedExe, cancel), pinnedSha256, StringComparison.Ordinal);

    /// <summary>The file's SHA-256, or null when it is not a plain file, is too big, or cannot be read in full.</summary>
    private static string? Hash(string path, CancellationToken cancel)
    {
        try
        {
            FileInfo info = new(path);
            if (!info.Exists || (info.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Directory)) != 0 || info.Length > MostBytes) { return null; }
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan);
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[81920];
            long total = 0;
            int got;
            while ((got = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancel.ThrowIfCancellationRequested();
                total += got;
                if (total > MostBytes) { return null; }   // it grew while it was read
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
