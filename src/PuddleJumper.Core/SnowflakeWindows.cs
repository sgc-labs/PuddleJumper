// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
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
    /// <summary>The value that marks a source as a Snowflake setup's, beside the ones Windows uses (Windows' own eventcreate.exe makes sources that look alike otherwise).</summary>
    public const string MarkName = "SgcKind", MarkValue = "snowflake";

    private const string KeyBase = @"SYSTEM\CurrentControlSet\Services\EventLog\Application\";

    /// <inheritdoc />
    public EventSourceKind KindOf(string name)
    {
        using RegistryKey? key = Registry.LocalMachine.OpenSubKey(KeyFor(name));
        if (key is null) { return EventSourceKind.None; }
        string file = key.GetValue("EventMessageFile", string.Empty, RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? string.Empty;
        string mark = key.GetValue(MarkName, string.Empty) as string ?? string.Empty;
        // The mark decides; the message file may be missing only on a source whose making was cut short (the mark is written first).
        return string.Equals(mark, MarkValue, StringComparison.Ordinal) && (file.Length == 0 || EventCreateFile().IsMatch(file)) ? EventSourceKind.Own : EventSourceKind.Other;
    }

    /// <inheritdoc />
    public void Create(string name)
    {
        if (KindOf(name) != EventSourceKind.None) { throw new IOException("An event log source of this name exists already."); }   // never adopt one that is there
        using RegistryKey key = Registry.LocalMachine.CreateSubKey(KeyFor(name), writable: true);
        try
        {
            key.SetValue(MarkName, MarkValue, RegistryValueKind.String);   // first, so a half-made source is still known as this tool's
            key.SetValue("EventMessageFile", @"%SystemRoot%\System32\EventCreate.exe", RegistryValueKind.ExpandString);
            key.SetValue("TypesSupported", 7, RegistryValueKind.DWord);
            key.SetValue("CustomSource", 1, RegistryValueKind.DWord);
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            // Left as it is: the undo of this step removes it, as it carries the mark.
            throw new InvalidOperationException("The event log source could not be written.", e);
        }
    }

    /// <inheritdoc />
    public bool RemoveOwn(string name)
    {
        if (KindOf(name) != EventSourceKind.Own) { return false; }
        Registry.LocalMachine.DeleteSubKeyTree(KeyFor(name));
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
/// The proxy's folder on the real disk, every step through handles that never follow a link (docs/decisions.md): made with its
/// permissions set at creation, and checked admin-only straight after. Needs an elevated process.
/// </summary>
/// <param name="delay">Waits between tries to delete a folder (replaceable in tests).</param>
public sealed class ProxyFolder(Func<TimeSpan, CancellationToken, Task>? delay = null) : IProxyFiles
{
    private const int DeleteTries = 10;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;
    private readonly Action<string>? _parentDecided;

    /// <summary>For tests: <paramref name="parentDecided"/> runs in <see cref="Create"/> after the folder above was looked at (and made if it was
    /// not there) and before it is opened to build in, so a test can change that folder in between as another account could.</summary>
    internal ProxyFolder(Func<TimeSpan, CancellationToken, Task>? delay, Action<string> parentDecided) : this(delay) => _parentDecided = parentDecided;

    /// <inheritdoc />
    public bool Exists(string root)
    {
        try
        {
            _ = File.GetAttributes(root);
            return true;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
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
            return problem is not null && IsEmptyFolderOfAnother(parent, Path.GetFileName(root)) ? null : problem;   // a folder some other account made first and left empty is replaced (Create)
        }
        string? above = Path.GetDirectoryName(parent);
        // The folder above (ProgramData) is a parent: it lets every account add folders, which the strict rule for the folder itself would refuse.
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
    /// True for a folder that is not a link and has nothing in it, or nothing but an empty folder named <paramref name="only"/>: one any account could have made first in a folder that lets every account add
    /// folders, to keep the proxy's own from ever being made. Only such a folder is replaced; a folder with anything in it is never touched.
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
    /// Takes away an empty folder another account made where the proxy's goes, so the proxy's own can be made. The folder is deleted through the
    /// handle of the folder above, which Windows refuses if anything has been put inside it since it was looked at, and the new one is made with
    /// permissions set at creation, which Windows refuses if one has appeared since. True when it was taken away.
    /// </summary>
    private static bool ReplaceEmptyFolderOfAnother(string folder, string? only = null)
    {
        if (!IsEmptyFolderOfAnother(folder, only)) { return false; }
        try
        {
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
    public bool HoldsOnlyOurFiles(string root)
    {
        try
        {
            using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
            foreach (SafeEntry entry in SafeFs.ListChildren(folder))
            {
                bool known = entry.IsDirectory ? entry.Name.Equals("data", StringComparison.OrdinalIgnoreCase) : OurFileNames.Contains(entry.Name, StringComparer.OrdinalIgnoreCase);
                if (entry.IsLink || !known) { return false; }
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The marker is left out on purpose: a removal asks this only when ReadMarker found no marker it could trust, so a marker file that is there
    // but could not be read (too big, or one others could write) makes the folder not only ours, and it is left alone.
    private static readonly string[] OurFileNames = [SnowflakeLayout.ExeName, SnowflakeLayout.NewExeName, SnowflakeLayout.OldExeName, SnowflakeLayout.ConfName, GeoIpLists.V4Name, GeoIpLists.V6Name, SnowflakeLayout.ConfName + WriteThenRename.Suffix, GeoIpLists.V4Name + WriteThenRename.Suffix, GeoIpLists.V6Name + WriteThenRename.Suffix];

    /// <inheritdoc />
    public void Create(string root, string serviceSid, string userSid, IReadOnlyDictionary<string, byte[]> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        string full = Path.GetFullPath(root).TrimEnd('\\');
        string parent = Path.GetDirectoryName(full) ?? throw new ArgumentException("Not a folder that can be made.", nameof(root));
        string name = Path.GetFileName(full);
        byte[] rootSecurity = SafeFs.FromSddl(SnowflakeLayoutRights.RootSddl(serviceSid, userSid));
        byte[] dataSecurity = SafeFs.FromSddl(SnowflakeLayoutRights.DataSddl(serviceSid, userSid));
        byte[] fileSecurity = SafeFs.FromSddl("O:BAG:SY");   // only the owner is set (to administrators, not whoever runs this): the permissions are inherited from the folder
        SafeFs.EnablePrivileges();
        bool parentMade = false;
        // The folder above is decided now, not by what the setup saw earlier: a folder that is there must be admin-only (another account
        // may have made it since; the folders above it were checked by <see cref="ParentProblem"/> and only administrators can change them), and one that is not is made here, which fails if it appeared meanwhile.
        // It is looked for once: a second look could find a folder another account made between the two and skip both the check and the making.
        bool parentThere = Exists(parent);
        string? parentReason = null;
        if (parentThere)
        {
            using SafeNode above = SafeFs.OpenRoot(parent, directory: true);
            parentReason = AdminOnly.CheckDescriptor(parent, SafeFs.GetSecurity(above), parent: true);
        }
        if (parentReason is not null && !ReplaceEmptyFolderOfAnother(parent, name)) { throw new UnsafePathException($"Refusing {parent}: {parentReason}"); }
        if (parentReason is not null || !parentThere)
        {
            AdminOnly.CreateFolder(parent);   // fails if one has appeared since: it is never used
            parentMade = true;
        }
        _parentDecided?.Invoke(parent);
        SafeNode? made = null;
        try
        {
            using SafeNode parentNode = SafeFs.OpenRoot(parent, directory: true);
            // Checked again on the very handle the folder is made through, so whatever happened at that path since the look above, the folder
            // built in is owned by administrators and no one else can delete or rename what is in it or change its permissions.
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
            // Only a folder this call made is removed. If making it failed because one was there (another account got in first), it is not ours to touch.
            bool ours = made is not null;
            made?.Dispose();
            made = null;
            if (ours)
            {
                // A removal that fails here must not hide why the setup failed or keep the folder above from being cleaned up. What it leaves
                // holds the marker (written first), so the app's Remove takes it away.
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
    public void ProtectFolders(string root, string serviceSid, string userSid)
    {
        byte[] rootSecurity = SafeFs.FromSddl(SnowflakeLayoutRights.RootSddl(serviceSid, userSid));
        byte[] dataSecurity = SafeFs.FromSddl(SnowflakeLayoutRights.DataSddl(serviceSid, userSid));
        SafeFs.EnablePrivileges();
        using SafeNode folder = SafeFs.OpenRoot(root, directory: true, SafeAccess.SetSecurity);
        // The data folder's permissions are its own (protected), so the folder's change below does not reach it or the files in it.
        using (SafeNode data = SafeFs.OpenChild(folder, "data", directory: true, SafeAccess.SetSecurity))
        {
            Protect(data, dataSecurity, SnowflakeLayoutRights.DataFileDacl(serviceSid, userSid));
        }
        Protect(folder, rootSecurity, SnowflakeLayoutRights.RootFileDacl(serviceSid, userSid));

        static void Protect(SafeNode node, byte[] security, string fileRights)
        {
            SafeFs.SetSecurity(node, security);   // first, so a file made from here on starts with the new ones
            foreach (SafeEntry entry in SafeFs.ListChildren(node))
            {
                if (entry.IsDirectory || entry.IsLink) { continue; }   // the data folder has its own; the program makes no other folder or link
                try
                {
                    // Opened for its permissions only, which another program holding the file open cannot prevent.
                    using SafeNode file = SafeFs.OpenChild(node, entry.Name, directory: false, SafeAccess.SetSecurity);
                    if (WithFolderRights(SafeFs.GetSecurity(file), fileRights) is { } changed) { SafeFs.SetSecurity(file, changed); }
                }
                catch (Exception e) when (SafeFs.IsNotThere(e)) { }   // gone since the list (the program writes its totals, and the app its settings, through a temporary file)
            }
        }
    }

    /// <summary>
    /// A file's permissions with those it takes from its folder replaced by <paramref name="fileDacl"/> (owner and group as they were), or null for a file
    /// with permissions of its own, which keeps them.
    /// </summary>
    internal static byte[]? WithFolderRights(byte[] current, string fileDacl)
    {
        RawSecurityDescriptor now = new(current, 0);
        if ((now.ControlFlags & ControlFlags.DiscretionaryAclProtected) != 0) { return null; }
        now.DiscretionaryAcl = new RawSecurityDescriptor(fileDacl).DiscretionaryAcl;
        now.SetFlags(now.ControlFlags | ControlFlags.DiscretionaryAclPresent | ControlFlags.DiscretionaryAclAutoInherited);
        byte[] changed = new byte[now.BinaryLength];
        now.GetBinaryForm(changed, 0);
        return changed;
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
            if (AdminOnly.CheckDescriptor("the marker", SafeFs.GetSecurity(marker)) is not null) { return null; }   // a marker someone else could write never decides what is removed
            return Encoding.ASCII.GetString(SafeFs.ReadAll(marker, SnowflakeLayout.MostMarkerBytes));
        }
        catch (Exception e) when (e is IOException or UnsafePathException)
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
            catch (IOException e) when (attempt < DeleteTries && e is not UnsafePathException)   // a link or an odd node is not going to go away by waiting
            {
                await _delay(TimeSpan.FromSeconds(2), cancel).ConfigureAwait(false);   // the proxy lets go of its files a moment after it stops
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

    private static void RemoveNow(string root)
    {
        try
        {
            using SafeNode folder = SafeFs.OpenRoot(root, directory: true, SafeAccess.Delete);
            SafeFs.DeleteTree(folder, includeSelf: true);
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            // already gone
        }
    }
}

/// <summary>The real PC's ports, and a wait for the proxy's own status page.</summary>
/// <param name="sc">The service manager, to see the service run.</param>
/// <param name="delay">Waits a second between looks (replaceable in tests).</param>
public sealed partial class WindowsProxyRuntime(IServiceManager sc, Func<TimeSpan, CancellationToken, Task>? delay = null) : IProxyRuntime
{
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
            string? state = await control.StateAsync(service, cancel).ConfigureAwait(false);
            int pid = state is "RUNNING" or "PAUSED" ? await control.ProcessIdAsync(service, cancel).ConfigureAwait(false) : 0;
            if (pid == 0)
            {
                why = $"the service is {(state ?? "gone").ToLowerInvariant().Replace('_', ' ')}";
                continue;
            }
            // Only the service's own process, listening on this PC alone, counts: another program on the port could imitate the status page.
            string? problem;
            try { problem = ProxyListeners.Problem(ProxyListeners.Read(), port, pid); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidDataException) { problem = "Windows would not say what listens on its port"; }
            if (problem is not null) { why = problem; continue; }
            if (await SnowflakeProxy.FetchAsync(port, pid, cancel).ConfigureAwait(false) is null) { why = "its status page does not answer"; continue; }
            return string.Empty;
        }
        return why;
    }

    private static string Netsh(string family)
    {
        ProcessStartInfo start = new(Path.Combine(Environment.SystemDirectory, "netsh.exe"))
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

/// <summary>The proxy's program, read once from where it was installed, only when it and every folder above it can be changed by administrators alone.</summary>
/// <param name="path">The full path of the installed program.</param>
public sealed class InstalledExeSource(string path) : ISnowflakeExeSource
{
    private const int MostBytes = 64 * 1024 * 1024;

    /// <inheritdoc />
    public byte[] Read()
    {
        if (AdminOnly.CheckChain(path) is { } reason) { throw new UnsafePathException($"Refusing to use {path} as administrator: {reason}."); }
        using SafeNode file = SafeFs.OpenRoot(path, directory: false, SafeAccess.Read);
        return SafeFs.ReadAll(file, MostBytes);
    }
}

/// <summary>
/// The tor services and Snowflake proxies on the real PC, from the registry (which only administrators can change) and from files
/// opened by handle without following links. A torrc that cannot be read in full is reported as unreadable, never guessed at.
/// </summary>
public sealed class WindowsPcInventory : IPcInventory
{
    private const int MostTextBytes = 1024 * 1024;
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
            found.Add(new TorService(name, torrc, torrc.Length > 0 ? ReadText(torrc) : null, exe));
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
    /// The command line of every service that has one. A services key, list or value that cannot be read (refused, or a read that failed) fails the whole look
    /// with <see cref="UnauthorizedAccessException"/>, never passes over that service: the look exists to find a Tor bridge or another Snowflake proxy, and a key
    /// that is not read could hide either. Every caller already treats an unauthorized read as "could not look" (the app's Tor question, the country-list
    /// check, the next source of lists); in the helper's setup it stops the setup before anything is changed.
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
                });
        }
        finally { root?.Dispose(); }
    }

    /// <summary>The services' command lines from <paramref name="names"/> and <paramref name="imagePathOf"/> (null for a service that is gone or has none); a read that is refused or fails is an <see cref="UnauthorizedAccessException"/> for the whole look.</summary>
    /// <param name="names">The services' names.</param>
    /// <param name="imagePathOf">A service's ImagePath value as the registry gives it.</param>
    internal static List<(string Name, string Image)> ImagePaths(Func<IReadOnlyList<string>> names, Func<string, object?> imagePathOf)
    {
        try
        {
            List<(string, string)> all = [];
            foreach (string name in names())
            {
                string image = imagePathOf(name) switch
                {
                    string one => one,
                    string[] many => string.Join(' ', many),   // a list value reads as one line, as the PowerShell's text cast did
                    _ => string.Empty,
                };
                if (image.Length > 0) { all.Add((name, image)); }
            }
            return all;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException)
        {
            throw new UnauthorizedAccessException("The services on this PC could not all be read.", e);
        }
    }

    /// <summary>A text file's content through its handle, or null when it cannot be read in full: not a full local path, a link, too big, or not plain text (a UTF-16 file reads as unreadable, never as empty).</summary>
    internal static string? ReadText(string path)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path)) { return null; }
            using SafeNode file = SafeFs.OpenRoot(path, directory: false, SafeAccess.Read);
            return Decode(SafeFs.ReadAll(file, MostTextBytes));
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
