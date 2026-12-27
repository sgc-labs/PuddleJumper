// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.ExceptionServices;
using System.Security;
using System.Security.AccessControl;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>The Application event log sources in the real registry. Needs an elevated process to change anything.</summary>
public sealed partial class RegistryEventSources : IEventSources
{
    /// <summary>
    /// The registry value that marks an event source as Snowflake's, since eventcreate.exe makes sources that look alike.
    /// </summary>
    public const string MarkName = "SgcKind", MarkValue = "snowflake";

    private const string KeyBase = @"SYSTEM\CurrentControlSet\Services\EventLog\Application\";
    private readonly RegistryKey _hive = Registry.LocalMachine;
    private readonly Action? _made;

    /// <summary>The real registry.</summary>
    public RegistryEventSources()
    {
    }

    /// <summary>
    /// For tests: a key of the test's own in place of the machine's, and a call between making a source's key and writing in it.
    /// </summary>
    internal RegistryEventSources(RegistryKey hive, Action? made = null)
    {
        _hive = hive;
        _made = made;
    }

    /// <inheritdoc />
    public EventSourceKind KindOf(string name)
    {
        using RegistryKey? key = _hive.OpenSubKey(KeyFor(name));
        if (key is null) { return EventSourceKind.None; }
        // no source: what a making cut short before its first write left
        if (key.ValueCount == 0 && key.SubKeyCount == 0) { return EventSourceKind.Own; }
        string file = key.GetValue("EventMessageFile", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? string.Empty;
        string mark = key.GetValue(MarkName, string.Empty) as string ?? string.Empty;
        // The mark decides; the message file may be missing only on a source whose making was cut short (the mark is written first).
        return string.Equals(mark, MarkValue, StringComparison.Ordinal) && (file.Length == 0 || EventCreateFile().IsMatch(file)) ? EventSourceKind.Own : EventSourceKind.Other;
    }

    /// <inheritdoc />
    public void Create(string name)
    {
        // never adopt one that is there
        if (KindOf(name) != EventSourceKind.None) { throw new IOException("An event log source of this name exists already."); }
        using RegistryKey key = _hive.CreateSubKey(KeyFor(name), writable: true);
        try
        {
            _made?.Invoke();
            key.SetValue(MarkName, MarkValue, RegistryValueKind.String);   // first, so a half-made source is still known as this tool's
            key.SetValue("EventMessageFile", @"%SystemRoot%\System32\EventCreate.exe", RegistryValueKind.ExpandString);
            key.SetValue("TypesSupported", 7, RegistryValueKind.DWord);
            key.SetValue("CustomSource", 1, RegistryValueKind.DWord);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            // Left as it is: the undo of this step removes it, as it carries the mark or is empty.
            throw new InvalidOperationException("The event log source could not be written.", e);
        }
    }

    /// <inheritdoc />
    public bool RemoveOwn(string name)
    {
        if (KindOf(name) != EventSourceKind.Own) { return false; }
        _hive.DeleteSubKeyTree(KeyFor(name));
        return true;
    }

    private static string KeyFor(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!PlainName().IsMatch(name)) { throw new ArgumentException($"Not a plain name: '{name}'.", nameof(name)); }
        return KeyBase + name;
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_-]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainName();

    [GeneratedRegex(@"\\EventCreate\.exe\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex EventCreateFile();
}

/// <summary>
/// The record that Puddle Jumper made a service, as a value on the service's own key in the real registry. Writing needs an elevated
/// process.
/// </summary>
public sealed partial class RegistryServiceRecords : IServiceRecords
{
    /// <summary>The value's name and what it holds: the same app name the folder's marker carries in its app line.</summary>
    public const string RecordName = "SgcApp", RecordValue = "PuddleJumper";

    private const string KeyBase = @"SYSTEM\CurrentControlSet\Services\";

    /// <inheritdoc />
    public void Write(string service)
    {
        string path = KeyFor(service);
        try
        {
            using RegistryKey key = Registry.LocalMachine.OpenSubKey(path, writable: true) ?? throw new InvalidOperationException("The service is not there.");
            key.SetValue(RecordName, RecordValue, RegistryValueKind.String);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            throw new InvalidOperationException("The service's record could not be written.", e);
        }
    }

    /// <inheritdoc />
    public bool ProvesPuddleJumper(string service)
    {
        string path = KeyFor(service);
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(path);
            return key is not null && key.GetValueNames().Contains(RecordName, StringComparer.OrdinalIgnoreCase) && key.GetValueKind(RecordName) == RegistryValueKind.String
                && string.Equals(key.GetValue(RecordName) as string, RecordValue, StringComparison.Ordinal);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;   // a record that cannot be read proves nothing
        }
    }

    /// <inheritdoc />
    public bool NamesAnother(string service)
    {
        string path = KeyFor(service);
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(path);
            return key?.GetValue(RecordName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is { } found && found is not ("" or RecordValue);
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;   // nothing was read, so nothing is claimed: the folder's marker, which only administrators can write, decides
        }
    }

    private static string KeyFor(string service)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (!PlainName().IsMatch(service)) { throw new ArgumentException($"Not a plain name: '{service}'.", nameof(service)); }
        return KeyBase + service;
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_-]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainName();
}

/// <summary>
/// The proxy's folder on the real disk. Every step uses handles that never follow links. The folder is created with its permissions set,
/// then checked as admin-only. Needs an elevated process.
/// </summary>
/// <param name="delay">Waits between tries to delete a folder; tests replace it.</param>
public sealed class ProxyFolder(Func<TimeSpan, CancellationToken, Task>? delay = null) : IProxyFiles
{
    private const int DeleteTries = 10;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private readonly Action<string>? _parentDecided;

    /// <summary>
    /// For tests: <paramref name="parentDecided"/> runs in <see cref="Create"/> between the parent folder's check (or making) and its
    /// opening, so a test can change it as another account could.
    /// </summary>
    internal ProxyFolder(Func<TimeSpan, CancellationToken, Task>? delay, Action<string> parentDecided) : this(delay) => _parentDecided = parentDecided;

    /// <inheritdoc />
    public bool Exists(string root) => IsThere(root);

    private static bool IsThere(string root)
    {
        try
        {
            using SafeNode node = SafeFs.OpenRoot(root, directory: true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // a link, a file or a folder that cannot be opened is there: the checks that follow say what is wrong with it
            return !SafeFs.IsNotThere(e);
        }
    }

    /// <inheritdoc />
    public string? ParentProblem(string root)
    {
        string? parent = Path.GetDirectoryName(root);
        if (parent is null) { return $"{root} is not a folder that can be made."; }
        if (Exists(parent))
        {
            string? problem = AdminOnly.CheckChain(parent);
            // a folder some other account made first and left empty is replaced (Create)
            return problem is not null && IsEmptyFolderOfAnother(parent, Path.GetFileName(root)) ? null : problem;
        }
        string? above = Path.GetDirectoryName(parent);
        // The folder above (ProgramData) is a parent: it lets every account add folders, which the strict rule for the folder itself would
        // refuse.
        return above is not null && Exists(above) ? AdminOnly.CheckParentChain(above) : $"{parent} cannot be made.";
    }

    /// <inheritdoc />
    public bool LeftEmptyByAnother(string root)
    {
        string? parent = Path.GetDirectoryName(root);
        return parent is not null && Exists(root) && AdminOnly.Check(root) is not null
            && (IsEmptyFolderOfAnother(root) || IsEmptyFolderOfAnother(parent, Path.GetFileName(root)));
    }

    /// <summary>
    /// True for a non-link folder that is empty, or holds only an empty folder named <paramref name="only"/>: another account could make
    /// one first to block the proxy's own. A folder with anything else in it is left alone.
    /// </summary>
    private static bool IsEmptyFolderOfAnother(string folder, string? only = null)
    {
        try
        {
            string? above = Path.GetDirectoryName(folder);
            if (above is null || AdminOnly.CheckParentChain(above) is not null) { return false; }
            using SafeNode node = SafeFs.OpenRoot(folder, directory: true);   // a link is refused here
            IReadOnlyList<SafeEntry> entries = SafeFs.ListChildren(node);
            if (entries.Count == 0) { return true; }
            if (only is null || entries is not [{ IsDirectory: true, IsLink: false } one] || !one.Name.Equals(only, StringComparison.OrdinalIgnoreCase)) { return false; }
            using SafeNode inner = SafeFs.OpenChild(node, one.Name, directory: true);
            return SafeFs.ListChildren(inner).Count == 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Removes an empty folder another account made where the proxy's folder goes; true if it was removed. Windows refuses the delete if
    /// anything was put inside since the check, and refuses the new folder, which gets its permissions at creation, if one has appeared
    /// there since.
    /// </summary>
    private static bool ReplaceEmptyFolderOfAnother(string folder, string? only = null)
    {
        if (!IsEmptyFolderOfAnother(folder, only)) { return false; }
        try
        {
            SafeFs.EnablePrivileges();
            using SafeNode above = SafeFs.OpenRoot(Path.GetDirectoryName(folder)!, directory: true);
            if (only is not null)
            {
                using SafeNode node = SafeFs.OpenChild(above, Path.GetFileName(folder), directory: true);
                if (SafeFs.ListChildren(node) is [var one])
                {
                    // Looked at again: only the empty folder is taken away, never a file or a link put where it was.
                    if (!one.IsDirectory || one.IsLink || !one.Name.Equals(only, StringComparison.OrdinalIgnoreCase)) { return false; }
                    SafeFs.DeleteChild(node, one.Name);   // refused if something was put in it
                }
            }
            SafeFs.DeleteChild(above, Path.GetFileName(folder));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public bool IsEmpty(string root)
    {
        try
        {
            using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
            return SafeFs.ListChildren(folder).Count == 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Makes the folder above the proxy's when it is not there, for administrators only. Returns true if it was made here. It is decided
    /// now, not by what the setup saw earlier: a folder that is there must be admin-only, as another account may have made it since, and
    /// making one fails if it appeared meanwhile. It is looked for once: a second look could find a folder made between the two and skip
    /// both the check and the making.
    /// </summary>
    /// <param name="parent">The folder above.</param>
    /// <param name="name">The name of the proxy's folder in it.</param>
    internal static bool MakeParent(string parent, string name)
    {
        bool there = IsThere(parent);
        string? reason = null;
        if (there)
        {
            using SafeNode folder = SafeFs.OpenRoot(parent, directory: true);
            reason = AdminOnly.CheckDescriptor(parent, SafeFs.GetSecurity(folder), parent: true);
        }
        if (reason is null && there) { return false; }
        if (reason is not null && !ReplaceEmptyFolderOfAnother(parent, name)) { throw new UnsafePathException($"Refusing {parent}: {reason}"); }
        SafeFs.EnablePrivileges();   // setting the owner of a new folder needs them
        AdminOnly.CreateFolder(parent);   // fails if one has appeared since: it is never used
        return true;
    }

    /// <inheritdoc />
    public void Create(string root, string serviceSid, string? userSid, IReadOnlyDictionary<string, byte[]> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        string full = Path.GetFullPath(root).TrimEnd('\\');
        string parent = Path.GetDirectoryName(full) ?? throw new ArgumentException("Not a folder that can be made.", nameof(root));
        string name = Path.GetFileName(full);
        byte[] rootSecurity = SafeFs.FromSddl(SnowflakeLayoutRights.RootSddl(serviceSid, userSid));
        byte[] dataSecurity = SafeFs.FromSddl(SnowflakeLayoutRights.DataSddl(serviceSid, userSid));
        // only the owner is set (to administrators, not whoever runs this): the permissions are inherited from the folder
        byte[] fileSecurity = SafeFs.FromSddl("O:BAG:SY");
        SafeFs.EnablePrivileges();
        bool parentMade = MakeParent(parent, name);
        _parentDecided?.Invoke(parent);
        SafeNode? made = null;
        try
        {
            using SafeNode parentNode = SafeFs.OpenRoot(parent, directory: true);
            // Checked again on the handle the folder is created through, so whatever changed at the path since the earlier look, no one
            // else can delete, rename or change permissions of what is in the new folder.
            if (AdminOnly.CheckDescriptor(parent, SafeFs.GetSecurity(parentNode), parent: true) is { } parentNow) { throw new UnsafePathException($"Refusing {parent}: {parentNow}"); }
            // An empty folder another account made under the proxy's own name is taken away; one that stays makes the creating fail.
            if (Exists(full) && AdminOnly.Check(full) is not null) { _ = ReplaceEmptyFolderOfAnother(full); }
            made = SafeFs.CreateChild(parentNode, name, directory: true, rootSecurity);
            // The folder is ours (creating one that exists fails), and is checked before anything goes in it.
            if (AdminOnly.Check(full) is { } reason) { throw new UnsafePathException($"Refusing {full}: {reason}"); }
            // The marker goes in first: a setup cut short (power, a kill) from here on leaves a folder a removal knows as this proxy's.
            foreach ((string fileName, byte[] bytes) in files.OrderBy(f => f.Key == SnowflakeLayout.MarkerName ? 0 : 1))
            {
                using SafeNode file = SafeFs.CreateChild(made, fileName, directory: false, securityDescriptor: fileSecurity);
                SafeFs.ReplaceAll(file, bytes);
                if (!SafeFs.ReadAll(file, bytes.Length + 1).AsSpan().SequenceEqual(bytes)) { throw new IOException($"{fileName} was not written as given."); }
            }
            using (SafeFs.CreateChild(made, "data", directory: true, dataSecurity)) { }
        }
        catch
        {
            // If making it failed because one was there (another account got in first), it is not ours to touch.
            bool ours = made is not null;
            made?.Dispose();
            made = null;
            if (ours)
            {
                // A failed removal must not hide why setup failed. What it leaves holds the marker (written first), so the app's Remove can
                // delete it.
                try { RemoveNow(full); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            if (parentMade) { _ = RemoveEmptyParent(full); }   // a folder this call made above it goes too, if nothing else is in it
            throw;
        }
        finally
        {
            made?.Dispose();
        }
    }

    /// <inheritdoc />
    public bool IsUnfinished(string root)
    {
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        if (!SafeFs.ListChildren(folder).Any(e => e.IsDirectory && !e.IsLink && string.Equals(e.Name, "data", StringComparison.OrdinalIgnoreCase))) { return true; }
        using SafeNode data = SafeFs.OpenChild(folder, "data", directory: true);
        return SafeFs.ListChildren(data).All(e => string.Equals(e.Name, ProxyStop.FileName, StringComparison.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public bool BlocksAStart(string root)
    {
        try
        {
            using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
            using SafeNode data = SafeFs.OpenChild(folder, ProxyStop.DataFolder, directory: true);
            return ProxyData.BlocksAStart(data, Path.Join(root, ProxyStop.DataFolder));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// How many failures <see cref="ProtectFolders(string, string, string?)"/> goes past before it leaves the files that are left.
    /// </summary>
    private const int FailuresGonePast = 5;

    /// <inheritdoc />
    public void ProtectFolders(string root, string serviceSid, string? userSid, Action? changed = null) =>
        ProtectFolders(root, serviceSid, userSid, changed, before: null);

    /// <summary>
    /// Both folders get their permissions first, so nothing a file does leaves one open. What fails is thrown once everything else has its
    /// own. After <see cref="FailuresGonePast"/> failures no more files are tried: the sharing program can write in its data folder, and
    /// each file it holds costs a second. For the same reason a file in there that fails is left as it is, and what a start depends on goes
    /// first.
    /// </summary>
    /// <param name="changed">Called for each one whose permissions were others.</param>
    /// <param name="before">For tests: called with the name of the folder ("" for the proxy's own) or file about to be done.</param>
    internal static void ProtectFolders(string root, string serviceSid, string? userSid, Action? changed, Action<string>? before)
    {
        byte[] rootSecurity = SafeFs.FromSddl(SnowflakeLayoutRights.RootSddl(serviceSid, userSid));
        byte[] dataSecurity = SafeFs.FromSddl(SnowflakeLayoutRights.DataSddl(serviceSid, userSid));
        SafeFs.EnablePrivileges();
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true, SafeAccess.SetSecurity);
        ExceptionDispatchInfo? failed = null;
        int failures = 0;
        SafeNode? data = null;
        try
        {
            Try(string.Empty, () => Set(folder, rootSecurity));   // before the files, so a file made from here on starts with the new ones
            // The data folder's permissions are its own (protected), so the folder's change does not reach it or the files in it.
            Try("data", () =>
            {
                data = SafeFs.OpenChild(folder, "data", directory: true, SafeAccess.SetSecurity);
                Set(data, dataSecurity);
            });
            Files(folder, SnowflakeLayoutRights.RootFileDacl(serviceSid, userSid), inData: false);
            if (data is not null) { Files(data, SnowflakeLayoutRights.DataFileDacl(serviceSid, userSid), inData: true); }
        }
        finally { data?.Dispose(); }
        failed?.Throw();

        void Files(SafeNode node, string fileRights, bool inData)
        {
            IReadOnlyList<SafeEntry> entries = [];
            Try("*", () => entries = [.. SafeFs.ListChildren(node)]);
            foreach (SafeEntry entry in entries.OrderBy(e => inData && ProxyData.IsNeededToStart(e.Name) ? 0 : 1))
            {
                if (failures >= FailuresGonePast) { return; }
                // the data folder has its own; the program makes no other folder or link
                if (entry.IsDirectory || entry.IsLink) { continue; }
                Try(entry.Name, () =>
                {
                    try
                    {
                        // Opened for its permissions only, which another program holding the file open cannot prevent.
                        using SafeNode file = SafeFs.OpenChild(node, entry.Name, directory: false, SafeAccess.SetSecurity);
                        bool evenItsOwn = inData && ProxyData.IsNeededToStart(entry.Name);
                        if (WithFolderRights(SafeFs.GetSecurity(file), fileRights, evenItsOwn) is { } wanted) { Set(file, wanted); }
                    }
                    // gone since the list (the program writes its totals, and the app its settings, through a temporary file)
                    catch (Exception e) when (SafeFs.IsNotThere(e)) { }
                }, goPast: inData);
            }
        }

        void Set(SafeNode node, byte[] wanted)
        {
            if (SameRights(SafeFs.GetSecurity(node), wanted)) { return; }
            SafeFs.SetSecurity(node, wanted);
            changed?.Invoke();
        }

        void Try(string name, Action step, bool goPast = false)
        {
            try
            {
                before?.Invoke(name);
                step();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            {
                if (!goPast) { failed ??= ExceptionDispatchInfo.Capture(e); }
                failures++;
            }
        }
    }

    /// <summary>
    /// Whether something has the permissions wanted. A new file has no "inherited" mark on its entries when its folder's list has no
    /// "auto-inherited", and Windows still treats them as the folder's. In a list with "auto-inherited" it does not.
    /// </summary>
    internal static bool SameRights(byte[] now, byte[] wanted)
    {
        string has = SafeFs.ToSddl(now), plain = Plain(SafeFs.ToSddl(wanted));
        return Plain(has) == plain || has == plain.Replace("(A;ID;", "(A;;", StringComparison.Ordinal);
    }

    /// <summary>Without the "auto-inherited" mark, which gives nobody anything.</summary>
    private static string Plain(string sddl) => sddl
        .Replace("D:PAI(", "D:P(", StringComparison.Ordinal)
        .Replace("D:AI(", "D:(", StringComparison.Ordinal);

    /// <summary>
    /// Replaces the permissions a file inherits from its folder with <paramref name="fileDacl"/>, keeping owner and group.
    /// Returns null for a file with permissions of its own, which keeps them unless <paramref name="evenItsOwn"/>.
    /// </summary>
    internal static byte[]? WithFolderRights(byte[] current, string fileDacl, bool evenItsOwn = false)
    {
        RawSecurityDescriptor now = new(current, 0);
        if (!evenItsOwn && (now.ControlFlags & ControlFlags.DiscretionaryAclProtected) != 0) { return null; }
        now.DiscretionaryAcl = new RawSecurityDescriptor(fileDacl).DiscretionaryAcl;
        now.SetFlags((now.ControlFlags & ~ControlFlags.DiscretionaryAclProtected)
            | ControlFlags.DiscretionaryAclPresent | ControlFlags.DiscretionaryAclAutoInherited);
        byte[] changed = new byte[now.BinaryLength];
        now.GetBinaryForm(changed, 0);
        return changed;
    }

    /// <inheritdoc />
    public string? ReaderOf(string root)
    {
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
        return SnowflakeLayoutRights.ReaderIn(SafeFs.GetSecurity(folder));
    }

    /// <inheritdoc />
    public string? FolderProblem(string root) => AdminOnly.CheckChain(root);

    /// <inheritdoc />
    public string? ReadMarker(string root)
    {
        try
        {
            using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
            using SafeNode marker = SafeFs.OpenChild(folder, SnowflakeLayout.MarkerName, directory: false, SafeAccess.Read);
            // a marker someone else could write never decides what is removed
            if (AdminOnly.CheckDescriptor("the marker", SafeFs.GetSecurity(marker)) is not null) { return null; }
            return Encoding.ASCII.GetString(SafeFs.ReadAll(marker, SnowflakeLayout.MaxMarkerBytes));
        }
        catch (Exception e) when (KeptSharing.IsDenied(e)) { throw KeptSharing.AsHeld(e); }   // as in ProxyKeptFile.Read
        catch (Exception e) when (e is IOException or UnsafePathException && !KeptSharing.IsHeld(e))
        {
            return null;
        }
    }

    /// <inheritdoc />
    public async Task RemoveAsync(string root, CancellationToken cancel)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                RemoveNow(root);
                return;
            }
            // a link or an odd node is not going to go away by waiting
            catch (IOException e) when (attempt < DeleteTries && e is not UnsafePathException)
            {
                // the proxy lets go of its files a moment after it stops
                await _delay(TimeSpan.FromSeconds(2), cancel).ConfigureAwait(false);
            }
        }
    }

    /// <inheritdoc />
    public bool ParentAloneIsUnsafe(string root) => Path.GetDirectoryName(Path.GetFullPath(root).TrimEnd('\\')) is { } parent && Exists(parent)
        && AdminOnly.Check(parent) is not null && Path.GetDirectoryName(parent) is { } above && AdminOnly.CheckParentChain(above) is null;

    /// <inheritdoc />
    public bool ParentExists(string root) => Path.GetDirectoryName(Path.GetFullPath(root).TrimEnd('\\')) is { } parent && Exists(parent);

    /// <inheritdoc />
    public bool RemoveEmptyParent(string root)
    {
        string full = Path.GetFullPath(root).TrimEnd('\\');
        string? parent = Path.GetDirectoryName(full);
        string? above = parent is null ? null : Path.GetDirectoryName(parent);
        if (parent is null || above is null || !Exists(parent)) { return false; }
        try
        {
            if (AdminOnly.Check(parent) is not null) { return false; }   // a link, or a folder others can change: not ours to touch
            SafeFs.EnablePrivileges();
            using SafeNode folderAbove = SafeFs.OpenRoot(above, directory: true);
            SafeFs.DeleteChild(folderAbove, Path.GetFileName(parent));   // a folder is deleted only when it is empty
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;   // not empty, or in use: it stays
        }
    }

    /// <summary>
    /// How deep the folder is walked file by file; below, <see cref="SafeFs.DeleteTree"/> stops at the first held file but overflows at no
    /// depth.
    /// </summary>
    private const int MostFoldersDeep = 8;

    /// <summary>One go at the folder. What cannot be deleted keeps only the marker, and is thrown at the end.</summary>
    /// <param name="root">The proxy's folder.</param>
    /// <param name="listed">For tests: called with each name before it is deleted.</param>
    internal static void RemoveNow(string root, Action<string>? listed = null)
    {
        try
        {
            // Not opened to be deleted until it is empty: that is refused while another program has the folder itself open, and would keep
            // all that is in it.
            using (SafeNode folder = SafeFs.OpenRoot(root, directory: true))
            {
                if (RemoveEach(folder, 0, listed) is { } left) { ExceptionDispatchInfo.Throw(left); }
            }
            using SafeNode last = SafeFs.OpenRoot(root, directory: true, SafeAccess.Delete);
            SafeFs.DeleteTree(last, includeSelf: true);   // the marker, then the folder
        }
        catch (Exception e) when (SafeFs.IsNotThere(e)) { }   // already gone
    }

    /// <summary>
    /// Deletes what is in a folder, each thing by itself; at <paramref name="depth"/> 0 the marker is left. Null when all of it went, else
    /// the failure to tell of: a link or an odd node before a file that waiting may free.
    /// </summary>
    private static Exception? RemoveEach(SafeNode folder, int depth, Action<string>? listed)
    {
        Exception? left = null;
        foreach (SafeEntry entry in SafeFs.ListChildren(folder))
        {
            if (depth == 0 && entry.Name.Equals(SnowflakeLayout.MarkerName, StringComparison.OrdinalIgnoreCase)) { continue; }
            listed?.Invoke(entry.Name);
            try
            {
                if (!entry.IsDirectory || entry.IsLink)
                {
                    SafeFs.DeleteChild(folder, entry.Name);
                    continue;
                }
                if (depth == MostFoldersDeep)
                {
                    using SafeNode deep = SafeFs.OpenChild(folder, entry.Name, directory: true, SafeAccess.Delete);
                    SafeFs.DeleteTree(deep, includeSelf: true);
                    continue;
                }
                using (SafeNode inner = SafeFs.OpenChild(folder, entry.Name, directory: true))
                {
                    if (RemoveEach(inner, depth + 1, listed) is { } within)
                    {
                        left = Worse(left, within);
                        continue;
                    }
                }
                SafeFs.DeleteChild(folder, entry.Name);
            }
            catch (Exception e) when (SafeFs.IsNotThere(e)) { }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { left = Worse(left, e); }
        }
        return left;

        static Exception Worse(Exception? before, Exception now) => before is null || Rank(now) > Rank(before) ? now : before;

        static int Rank(Exception e) => e switch { UnsafePathException => 2, IOException => 1, _ => 0 };
    }
}

/// <summary>Reads the real PC's ports and waits for the proxy's status page.</summary>
/// <param name="sc">The service manager, used to see the service run.</param>
/// <param name="delay">Waits a second between checks; tests replace it.</param>
/// <param name="statusKeyPath">The status page's key of the proxy being waited for: by default the installed proxy's
/// (<see cref="SnowflakeProxy.StatusKeyPath"/>).</param>
public sealed partial class WindowsProxyRuntime(IServiceManager sc, Func<TimeSpan, CancellationToken, Task>? delay = null, string? statusKeyPath = null) : IProxyRuntime
{
    private readonly string _statusKeyPath = statusKeyPath ?? SnowflakeProxy.StatusKeyPath;

    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    /// <inheritdoc />
    public IReadOnlyCollection<int> ListeningPorts() => [.. IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(e => e.Port)];

    /// <inheritdoc />
    public IReadOnlyList<(int From, int To)> ReservedPorts()
    {
        List<(int From, int To)> all = [];
        foreach (string family in new[] { "ipv4", "ipv6" })
        {
            all.AddRange(ParseReserved(Netsh(family)));
        }
        return all;
    }

    /// <summary>The ranges in <c>netsh interface ipv4 show excludedportrange</c>'s output: a line of two numbers each.</summary>
    public static IReadOnlyList<(int From, int To)> ParseReserved(string output)
    {
        List<(int From, int To)> ranges = [];
        foreach (Match m in RangeLine().Matches(output ?? string.Empty))
        {
            if (int.TryParse(m.Groups[1].Value, out int from) && int.TryParse(m.Groups[2].Value, out int to) && from <= to && to <= 65535) { ranges.Add((from, to)); }
        }
        return ranges;
    }

    /// <inheritdoc />
    public async Task<string> WaitUpAsync(string service, int port, TimeSpan limit, CancellationToken cancel)
    {
        SnowflakeService control = new(sc, _delay);
        string why = "the service is not running";
        Stopwatch clock = Stopwatch.StartNew();   // the limit is real time: each look can take seconds itself
        while (clock.Elapsed < limit)
        {
            await _delay(TimeSpan.FromSeconds(1), cancel).ConfigureAwait(false);
            (SnowflakeReading? page, why) = await LookAsync(control, service, port, cancel).ConfigureAwait(false);
            if (page is not null) { return string.Empty; }
        }
        return why;
    }

    /// <inheritdoc />
    public async Task<bool> ReportsRateAsync(string service, int port, int mbit, TimeSpan limit, CancellationToken cancel)
    {
        SnowflakeService control = new(sc, _delay);
        Stopwatch clock = Stopwatch.StartNew();
        while (true)
        {
            if ((await LookAsync(control, service, port, cancel).ConfigureAwait(false)).Page is { RateMbit: { } holds } && holds == mbit) { return true; }
            if (clock.Elapsed >= limit) { return false; }
            await _delay(TimeSpan.FromSeconds(1), cancel).ConfigureAwait(false);
        }
    }

    /// <summary>One look at the status page of the service's own process, or null and why there is none.</summary>
    private async Task<(SnowflakeReading? Page, string Why)> LookAsync(SnowflakeService control, string service, int port, CancellationToken cancel)
    {
        string? state = await control.StateAsync(service, cancel).ConfigureAwait(false);
        int pid = state is "RUNNING" or "PAUSED" ? await control.ProcessIdAsync(service, cancel).ConfigureAwait(false) : 0;
        if (pid == 0) { return (null, $"the service is {(state ?? "gone").ToLowerInvariant().Replace('_', ' ')}"); }
        // Only the service's own process, listening on this PC alone, counts: another program on the port could imitate the status page.
        string? problem;
        try { problem = ProxyListeners.Problem(ProxyListeners.Read(), port, pid); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidDataException) { problem = "Windows would not say what listens on its port"; }
        if (problem is not null) { return (null, problem); }
        return await SnowflakeProxy.FetchAsync(port, pid, _statusKeyPath, SnowflakeProxy.FetchLimit, cancel).ConfigureAwait(false) is { } page ? (page, string.Empty) : (null, "its status page does not answer");
    }

    private static string Netsh(string family)
    {
        ProcessStartInfo start = new(Path.Join(Environment.SystemDirectory, "netsh.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        };
        foreach (string a in new[] { "interface", family, "show", "excludedportrange", "protocol=tcp" }) { start.ArgumentList.Add(a); }
        try
        {
            using Process? process = ScExe.StartWithoutPrivileges(start);
            if (process is null) { return string.Empty; }
            Task<string> text = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(15000)) { process.Kill(); return string.Empty; }   // the limit covers the whole run, not just the exit
            return text.Wait(5000) ? text.Result : string.Empty;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return string.Empty;
        }
    }

    [GeneratedRegex(@"^\s*([0-9]{1,5})\s+([0-9]{1,5})\b", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex RangeLine();
}

/// <summary>Reads the installed proxy's program once, only if administrators alone can change it and every folder above it.</summary>
/// <param name="path">The full path of the installed program.</param>
public sealed class InstalledExeSource(string path) : ISnowflakeExeSource
{
    private const int MaxBytes = 64 * 1024 * 1024;

    /// <inheritdoc />
    public byte[] Read()
    {
        try
        {
            using SafeNode file = AdminOnly.OpenChecked(path, directory: false, SafeAccess.Read);
            return SafeFs.ReadAll(file, MaxBytes);
        }
        catch (UnsafePathException e)
        {
            throw new UnsafePathException($"Refusing to use {path} as administrator: {e.Message}.");
        }
    }
}

/// <summary>
/// The inventory for the setup program's run: the services' command lines in the registry, and no file. Another Snowflake proxy is still
/// found by its service. Tor does not refuse this run, and the port is chosen from what is listening, so it needs nothing from a torrc.
/// </summary>
/// <param name="inner">The PC's inventory; only its look at the services' names is used.</param>
public sealed class RegistryOnlyInventory(IPcInventory inner) : IPcInventory
{
    /// <inheritdoc />
    public IReadOnlyList<TorService> TorServices() => [];

    /// <inheritdoc />
    public IReadOnlyList<string> SnowflakeServices() => inner.SnowflakeServices();

    /// <inheritdoc />
    public IReadOnlyList<int> SnowflakePorts() => [];
}

/// <summary>
/// Finds tor services and Snowflake proxies on the real PC, using the registry and files opened by handle without following links. A torrc
/// that cannot be read in full is reported as unreadable, not guessed at.
/// </summary>
public sealed class WindowsPcInventory : IPcInventory
{
    private const int MaxTextBytes = 1024 * 1024;
    private const string ServicesKey = @"SYSTEM\CurrentControlSet\Services";

    /// <inheritdoc />
    public IReadOnlyList<TorService> TorServices()
    {
        List<TorService> found = [];
        foreach ((string name, string image) in ImagePaths())
        {
            if (!image.Contains("tor.exe", StringComparison.OrdinalIgnoreCase)) { continue; }
            (string exe, string torrc) = TorOnPc.SplitImagePath(image);
            if (!string.Equals(Path.GetFileName(exe), "tor.exe", StringComparison.OrdinalIgnoreCase)) { continue; }
            (string? text, bool adminOnly) = ReadTorrc(torrc);
            found.Add(new TorService(name, torrc, text, exe, adminOnly, TorOnPc.SaysMore(image) || (DefaultsAreThere(AccountOf(name), ProfileOf) ?? Environment.IsPrivilegedProcess)));
        }
        return found;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SnowflakeServices() =>
        [.. ImagePaths().Where(s => s.Image.Contains(SnowflakeLayout.ExeName, StringComparison.OrdinalIgnoreCase)).Select(s => s.Name)];

    /// <inheritdoc />
    public IReadOnlyList<int> SnowflakePorts()
    {
        List<int> ports = [];
        foreach ((_, string image) in ImagePaths())
        {
            if (!image.Contains(SnowflakeLayout.ExeName, StringComparison.OrdinalIgnoreCase)) { continue; }
            string exe = TorOnPc.SplitImagePath(image).Exe;
            if (!Path.IsPathFullyQualified(exe)) { continue; }
            string? text = ReadText(Path.Combine(Path.GetDirectoryName(exe)!, SnowflakeLayout.ConfName));
            if (SnowflakeConf.TryParse(text, out SnowflakeSettings? settings, out _) && settings is not null) { ports.Add(settings.MetricsPort); }
        }
        return ports;
    }

    /// <summary>
    /// The command line of every service that has one. If a services key, list or value cannot be read, the whole look fails with
    /// <see cref="UnauthorizedAccessException"/>, because an unread key could hide a Tor bridge or another Snowflake proxy. Names such as
    /// %ProgramFiles% are expanded with the PC's system values (<see cref="SystemEnvironment.Expand"/>), whatever kind of registry value
    /// holds them: expanding can only find more.
    /// </summary>
    private static List<(string Name, string Image)> ImagePaths()
    {
        RegistryKey? root = null;
        try
        {
            return ImagePaths(
                () => (root = Registry.LocalMachine.OpenSubKey(ServicesKey))?.GetSubKeyNames() ?? [],
                name =>
                {
                    using RegistryKey? key = root!.OpenSubKey(name);
                    return key?.GetValue("ImagePath", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames);
                },
                SystemEnvironment.Expand);
        }
        finally { root?.Dispose(); }
    }

    /// <summary>
    /// The command lines of the services in <paramref name="names"/> via <paramref name="imagePathOf"/> (null for a service that is gone or
    /// has none), each put through <paramref name="expand"/>. One that is refused or fails throws <see cref="UnauthorizedAccessException"/>
    /// for the whole look.
    /// </summary>
    internal static List<(string Name, string Image)> ImagePaths(Func<IReadOnlyList<string>> names, Func<string, object?> imagePathOf, Func<string, string> expand)
    {
        try
        {
            List<(string, string)> all = [];
            foreach (string name in names())
            {
                string image = expand(imagePathOf(name) switch
                {
                    string one => one,
                    string[] many => string.Join(' ', many),   // a list value reads as one line, as the PowerShell's text cast did
                    _ => string.Empty,
                });
                if (image.Length > 0) { all.Add((name, image)); }
            }
            return all;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException or System.ComponentModel.Win32Exception)
        {
            throw new UnauthorizedAccessException("The services on this PC could not all be read.", e);
        }
    }

    /// <summary>
    /// Whether tor finds a <c>torrc-defaults</c> file, which it reads before its torrc and which can make it a bridge: in the <c>tor</c>
    /// folder of the roaming app data of the account the service runs as (get_windows_conf_root in tor's src/app/config/config.c). Null
    /// when that cannot be told: the account is not one of Windows' own service accounts, has no profile or no roaming app data (tor then
    /// looks in its current folder), or its folder cannot be opened. An app without administrator rights cannot open it; the helper looks
    /// again before anything is changed and takes null for a reason to ask.
    /// </summary>
    /// <param name="account">The service's account as Windows keeps it (<c>ObjectName</c>).</param>
    /// <param name="profileOf">The profile folder of an account's SID, or null.</param>
    internal static bool? DefaultsAreThere(string? account, Func<string, string?> profileOf)
    {
        // Only the accounts whose names are the same on every PC: looking up another one can ask a server on the network.
        string? sid = account?.ToUpperInvariant() switch
        {
            null or "" or "LOCALSYSTEM" or @".\LOCALSYSTEM" or @"NT AUTHORITY\SYSTEM" => "S-1-5-18",
            @"NT AUTHORITY\LOCALSERVICE" or @"NT AUTHORITY\LOCAL SERVICE" => "S-1-5-19",
            @"NT AUTHORITY\NETWORKSERVICE" or @"NT AUTHORITY\NETWORK SERVICE" => "S-1-5-20",
            _ => null,
        };
        if (sid is null || profileOf(sid) is not { } profile || !Path.IsPathFullyQualified(profile)) { return null; }
        // A 32-bit tor run as the system finds its profile below SysWOW64 (Microsoft Learn, "File System Redirector"). Not seen: one whose
        // profile there has no roaming app data, and so reads a file in its current folder, a Windows folder only administrators can
        // change.
        string[] profiles = [profile, profile.Replace(@"\System32\", @"\SysWOW64\", StringComparison.OrdinalIgnoreCase)];
        bool told = IsThere(Path.Join(profile, "AppData", "Roaming"), directory: true) == true;
        foreach (string one in profiles.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            bool? there = IsThere(Path.Join(one, "AppData", "Roaming", "tor", "torrc-defaults"), directory: false);
            if (there == true) { return true; }
            told &= there is not null;
        }
        return told ? false : null;

        static bool? IsThere(string path, bool directory)
        {
            try
            {
                using SafeNode node = SafeFs.OpenRoot(path, directory);
                return true;
            }
            catch (UnsafePathException) { return true; }   // a link, or the other kind: something is there
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return SafeFs.IsNotThere(e) ? false : null; }
        }
    }

    private static string? AccountOf(string service)
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(ServicesKey + @"\" + service);
            return key?.GetValue("ObjectName") as string;
        }
        // not null, which is the system's own account
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { return "?"; }
    }

    private static string? ProfileOf(string sid)
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ProfileList\" + sid);
            return key?.GetValue("ProfileImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string path ? SystemEnvironment.Expand(path) : null;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException or System.ComponentModel.Win32Exception) { return null; }
    }

    /// <summary>
    /// A torrc's text, and whether only administrators can change the file and every folder above it. One that others can change is still
    /// read, to see whether tor is a bridge and which ports it uses, but no file it names is used (<see cref="RelayGeoIpSource"/>).
    /// </summary>
    internal static (string? Text, bool AdminOnly) ReadTorrc(string path)
    {
        if (!Path.IsPathFullyQualified(path)) { return (null, false); }
        try
        {
            using SafeNode file = AdminOnly.OpenChecked(path, directory: false, SafeAccess.Read);
            return (Decode(SafeFs.ReadAll(file, MaxTextBytes)), true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return (ReadText(path), false);
        }
    }

    /// <summary>
    /// Reads a text file through its handle. Null if it cannot be read in full: not a full local path, a link, too big, or not plain text
    /// (UTF-16 counts as unreadable, not empty).
    /// </summary>
    internal static string? ReadText(string path)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path)) { return null; }
            using SafeNode file = SafeFs.OpenRoot(path, directory: false, SafeAccess.Read);
            return Decode(SafeFs.ReadAll(file, MaxTextBytes));
        }
        catch (Exception e) when (e is IOException or UnsafePathException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>UTF-8 text without its byte-order mark; null for UTF-16 (a mark, or any zero byte) which this does not read.</summary>
    internal static string? Decode(byte[] bytes)
    {
        if (bytes.Length >= 2 && ((bytes[0] == 0xFF && bytes[1] == 0xFE) || (bytes[0] == 0xFE && bytes[1] == 0xFF))) { return null; }
        if (Array.IndexOf(bytes, (byte)0) >= 0) { return null; }
        int skip = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, skip, bytes.Length - skip);
    }
}
