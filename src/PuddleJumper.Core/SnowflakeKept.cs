// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Text;
using System.Text.Json;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// What was kept of sharing that is being made again, in one file beside the proxy's folder. It is written before anything is cleared and
/// taken away once the new sharing holds it, so a run that is cut short in between loses nothing: the next one finds it here.
/// </summary>
public interface IProxyKept
{
    /// <summary>Writes the file whole, or leaves it as it was. The folder it goes in is made when it is not there.</summary>
    /// <exception cref="IOException">It could not be written.</exception>
    void Save(string root, byte[] content);

    /// <summary>
    /// The file's content; empty when it is there and cannot be read or trusted; null when there is none, or when others can change the
    /// folder it would be in.
    /// </summary>
    /// <exception cref="IOException">Another program holds it just now (<see cref="KeptSharing.IsHeld"/>).</exception>
    byte[]? Read(string root);

    /// <summary>Takes the file away, if it is there.</summary>
    void Forget(string root);
}

/// <summary>
/// The real file: in the folder the proxy's folder goes in, which only administrators can change, and readable by administrators and the
/// system only.
/// </summary>
public sealed class ProxyKeptFile : IProxyKept
{
    /// <summary>What goes after the folder's name.</summary>
    public const string Suffix = ".kept";

    /// <summary>More than the settings and the totals can come to.</summary>
    internal const int MaxBytes = 512 * 1024;

    private const string FileSddl = "O:BAG:SYD:P(A;;FA;;;SY)(A;;FA;;;BA)";

    /// <inheritdoc />
    public void Save(string root, byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Length > MaxBytes) { throw new IOException("Too much to keep."); }
        (string parent, string name) = Place(root);
        _ = ProxyFolder.MakeParent(parent, name[..^Suffix.Length]);   // gone with the proxy's folder, when somebody deleted both
        using SafeNode folder = OpenParent(parent);
        SafeFs.EnablePrivileges();   // setting the owner of a new file needs them
        WriteThenRename.Replace(folder, name, content, SafeFs.FromSddl(FileSddl));
    }

    /// <inheritdoc />
    public byte[]? Read(string root)
    {
        (string parent, string name) = Place(root);
        SafeNode folder;
        try { folder = OpenParent(parent); }
        // no folder, or one where anybody could have put the file
        catch (Exception e) when (e is IOException or UnauthorizedAccessException && !KeptSharing.IsHeld(e)) { return null; }
        using (folder)
        {
            try
            {
                using SafeNode file = SafeFs.OpenChild(folder, name, directory: false, SafeAccess.Read);
                return AdminOnly.CheckDescriptor(name, SafeFs.GetSecurity(file)) is null ? SafeFs.ReadAll(file, MaxBytes) : [];
            }
            catch (Exception e) when (SafeFs.IsNotThere(e)) { return null; }
            // Its own rules let administrators in, so a refusal is another program's doing: an antivirus, or one that still has a deleted
            // file open. Not a damaged file, for which sharing would be made again.
            catch (Exception e) when (KeptSharing.IsDenied(e)) { throw KeptSharing.AsHeld(e); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && !KeptSharing.IsHeld(e)) { return []; }
        }
    }

    /// <inheritdoc />
    public void Forget(string root)
    {
        (string parent, string name) = Place(root);
        try
        {
            using SafeNode folder = OpenParent(parent);
            foreach (string file in new[] { name + WriteThenRename.Suffix, name })   // the first is what a cut write leaves
            {
                try { SafeFs.DeleteChild(folder, file); }
                catch (Exception e) when (SafeFs.IsNotThere(e)) { }
            }
        }
        catch (Exception e) when (SafeFs.IsNotThere(e)) { }   // no folder, so no file
    }

    private static (string Parent, string Name) Place(string root)
    {
        string full = Path.GetFullPath(root).TrimEnd('\\');
        return (Path.GetDirectoryName(full) ?? throw new ArgumentException("Not a folder in another.", nameof(root)), Path.GetFileName(full) + Suffix);
    }

    // the folder checked is the folder used
    private static SafeNode OpenParent(string parent) => AdminOnly.OpenChecked(parent, directory: true);
}

/// <summary>What is kept of sharing that is made again.</summary>
/// <param name="Settings">Its settings, or null for the starting ones.</param>
/// <param name="RateMbit">Its speed limit, 0 for none, or null when Windows did not say: the limit is then left as it is, and goes on
/// holding.</param>
/// <param name="LimitLost">It may have had a data limit that could not be read back.</param>
/// <param name="Totals">What it had shared.</param>
/// <param name="Reader">The account that saw its numbers and settings, or null when none was named.</param>
internal sealed record KeptSharing(SnowflakeSettings? Settings, int? RateMbit, bool LimitLost, IReadOnlyDictionary<string, byte[]> Totals, string? Reader = null)
{
    /// <summary>What the file holds. The settings are the settings file's own text, read back by its own strict reader.</summary>
    private sealed record Saved(string? Settings, int? RateMbit, bool LimitLost, Dictionary<string, byte[]>? Totals, string? Reader = null);

    internal static KeptSharing Nothing(bool limitLost) => new(null, 0, limitLost, new Dictionary<string, byte[]>());

    /// <summary>
    /// Whether a read failed only because another program holds the file just now: it says nothing about what is in it, and is worth trying
    /// again.
    /// </summary>
    internal static bool IsHeld(Exception e) =>
        e is IOException && (e.InnerException is Win32Exception inner ? inner.NativeErrorCode : e.HResult & 0xFFFF) is SharingViolation or LockViolation or LockBeingReleased;

    /// <summary>Whether Windows refused to open the file.</summary>
    internal static bool IsDenied(Exception e) => e is UnauthorizedAccessException || (e is IOException && (e.InnerException is Win32Exception inner ? inner.NativeErrorCode : e.HResult & 0xFFFF) == AccessDenied);

    /// <summary>The same refusal, said as a file that is held just now (<see cref="IsHeld"/>).</summary>
    internal static IOException AsHeld(Exception e) => new(e.Message, new Win32Exception(SharingViolation));

    // Win32 error codes; the last is ERROR_OPLOCK_BREAK_IN_PROGRESS
    private const int AccessDenied = 5, SharingViolation = 32, LockViolation = 33, LockBeingReleased = 742;

    /// <summary>Whether there is anything a failed run could lose.</summary>
    internal bool IsWorthSaving => Settings is not null || RateMbit != 0 || LimitLost || Totals.Count != 0 || Reader is not null;

    internal byte[] ToBytes() =>
        JsonSerializer.SerializeToUtf8Bytes(new Saved(Settings is null ? null : SnowflakeConf.Write(Settings), RateMbit, LimitLost, new(Totals), Reader));

    /// <summary>There was such a file and it could not be read, so a data limit may be lost with it.</summary>
    internal bool Damaged { get; private init; }

    /// <summary>What is there is only what a removal could not delete: nothing of it counts, the person its rules name included.</summary>
    internal bool Removed { get; private init; }

    internal static KeptSharing NothingAfterARemoval => Nothing(limitLost: false) with { Removed = true };

    private static KeptSharing NotRead => Nothing(limitLost: true) with { Damaged = true };

    /// <summary>
    /// What the bytes hold, or null when there are none. Bytes that are not such a file are <see cref="Damaged"/>. Settings that do not
    /// read back count as a lost limit.
    /// </summary>
    internal static KeptSharing? From(byte[]? bytes)
    {
        if (bytes is null) { return null; }
        Saved? saved;
        try { saved = JsonSerializer.Deserialize<Saved>(bytes); }
        catch (JsonException) { return NotRead; }
        if (saved?.Totals is null) { return NotRead; }   // they are always written, if only as none
        SnowflakeSettings? settings = null;
        // read also when the limit was lost: the rest is kept
        bool read = saved.Settings is null || SnowflakeConf.TryParse(saved.Settings, out settings, out _);
        bool lost = saved.LimitLost || !read;
        return new KeptSharing(settings, saved.RateMbit is { } rate ? Math.Clamp(rate, 0, SnowflakeProxy.MaxMbit) : null, lost, WithContent(saved.Totals),
            saved.Reader is { } reader && AppPeerRule.HasUserSidShape(reader) ? reader : null);

        // a file with nothing for its content is not one to put back
        static Dictionary<string, byte[]> WithContent(Dictionary<string, byte[]> totals) => totals.Where(t => t.Value is not null).ToDictionary(StringComparer.Ordinal);
    }
}
