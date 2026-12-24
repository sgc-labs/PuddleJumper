// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace PuddleJumper.Core;

/// <summary>
/// The numbers every Windows account on the PC may see: the connections that ended and the data passed on, today and this month,
/// and whether the Tor Project's servers answered. The sharing program writes them once an hour, on the hour (<c>snowflake\host\summary.go</c>), to one value of its
/// service's own key; it never writes how many people are connected.
/// </summary>
/// <param name="Written">When they were written: the start of an hour.</param>
/// <param name="DayConnections">Connections that ended today.</param>
/// <param name="DayKB">Data sent and received today, in KB.</param>
/// <param name="MonthStart">The day the running month's count began.</param>
/// <param name="MonthConnections">Connections that ended since then.</param>
/// <param name="MonthKB">Data sent and received since then, in KB.</param>
public sealed partial record SharedNumbers(DateTimeOffset Written, long DayConnections, long DayKB, DateOnly MonthStart, long MonthConnections, long MonthKB)
{
    /// <summary>
    /// Whether the Tor Project's servers answered when the numbers were written; null when that was not said. Only false is used: true can be up to a day old,
    /// so nothing is told from it.
    /// </summary>
    public bool? ServersAnswered { get; init; }

    /// <summary>The key under the service's own, and the value in it.</summary>
    public const string KeyName = "Parameters", ValueName = "Summary";

    /// <summary>The one version of the text this app reads.</summary>
    internal const string Version = "1";

    /// <summary>The text is nine short lines at most: anything much longer is not it.</summary>
    internal const int MaxChars = 4096;

    /// <summary>How old they may be. They are written each hour, so older ones are from sharing that has not run for a while, or a PC that slept.</summary>
    internal static readonly TimeSpan MaxAge = TimeSpan.FromHours(2);

    private const string Servers = "servers";

    private const string DayFormat = "yyyy-MM-dd";

    /// <summary>Reads them, or null when there are none to show.</summary>
    public static SharedNumbers? Read() => Read(Registry.LocalMachine, SnowflakeProxy.ServiceName, DateTimeOffset.Now);

    internal static SharedNumbers? Read(RegistryKey hive, string service, DateTimeOffset now)
    {
        try
        {
            using RegistryKey? key = hive.OpenSubKey(ServiceKeys.PathOf(service) + '\\' + KeyName);
            return key?.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string[] lines ? Parse(lines, now) : null;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    /// <summary>Whether the key they are written to is there; the sharing program never makes it. True when Windows does not say.</summary>
    internal static bool HasAPlace() => HasAPlace(Registry.LocalMachine, SnowflakeProxy.ServiceName);

    internal static bool HasAPlace(RegistryKey hive, string service)
    {
        try
        {
            using RegistryKey? key = hive.OpenSubKey(ServiceKeys.PathOf(service) + '\\' + KeyName);
            return key is not null;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { return true; }
    }

    /// <summary>
    /// The numbers in the text, or null when it is another version's, says something twice, leaves something out, or is not of today. A line it does not know is
    /// skipped, and so is one about the servers that is not clear: it never costs the numbers.
    /// </summary>
    internal static SharedNumbers? Parse(IReadOnlyList<string> lines, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Sum(l => (long)l.Length + 1) > MaxChars) { return null; }
        Dictionary<string, string> said = new(StringComparer.Ordinal);
        foreach (string line in lines)
        {
            int at = line.IndexOf('=', StringComparison.Ordinal);
            if (at <= 0 || said.TryAdd(line[..at], line[(at + 1)..])) { continue; }
            if (line[..at] != Servers) { return null; }
            said[Servers] = string.Empty;
        }
        if (said.GetValueOrDefault("version") != Version || !Count("written", out long seconds) || seconds > 253_402_300_799
            || !Day("day", out DateOnly day) || !Count("day_connections", out long dayConnections) || !Count("day_kb", out long dayKB)
            || !Day("month_start", out DateOnly month) || !Count("month_connections", out long monthConnections) || !Count("month_kb", out long monthKB)) { return null; }
        DateTimeOffset written = DateTimeOffset.FromUnixTimeSeconds(seconds);
        DateOnly today = DateOnly.FromDateTime(now.DateTime);
        return written <= now && now - written <= MaxAge && day == today && month <= today
            ? new SharedNumbers(written, dayConnections, dayKB, month, monthConnections, monthKB) { ServersAnswered = said.GetValueOrDefault(Servers) switch { "1" => true, "0" => false, _ => null } } : null;

        bool Count(string name, out long value) => long.TryParse(said.GetValueOrDefault(name), NumberStyles.None, CultureInfo.InvariantCulture, out value);
        bool Day(string name, out DateOnly value) => DateOnly.TryParseExact(said.GetValueOrDefault(name), DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
    }
}

/// <summary>
/// Why sharing waits for a person, as every Windows account may read it (<c>snowflake\host\waiting.go</c>): a second value beside <see cref="SharedNumbers"/>. It is for
/// the words only. Nothing may be decided by it, and it counts only while Windows says the service is paused, since a crash can leave an old one behind.
/// </summary>
internal static class SharingWaits
{
    internal const string ValueName = "Waiting";

    private const string Version = "version=1", Reset = "reason=settings-reset", Lost = "reason=totals-lost";

    /// <summary>The stop it stands for, or null when it says nothing or something this version does not know.</summary>
    public static StopFound? Read() => Read(Registry.LocalMachine, SnowflakeProxy.ServiceName);

    internal static StopFound? Read(RegistryKey hive, string service)
    {
        try
        {
            using RegistryKey? key = hive.OpenSubKey(ServiceKeys.PathOf(service) + '\\' + SharedNumbers.KeyName);
            return key?.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string[] lines ? Parse(lines) : null;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { return null; }
    }

    internal static StopFound? Parse(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return lines is [Version, Reset] ? new StopFound(true, SettingsReset: true) : lines is [Version, Lost] ? new StopFound(true, TotalsLost: true) : null;
    }
}

/// <summary>Where Windows keeps a service.</summary>
internal static partial class ServiceKeys
{
    /// <summary>The path of the service's own key, under the machine's.</summary>
    public static string PathOf(string service)
    {
        ArgumentNullException.ThrowIfNull(service);
        return PlainName().IsMatch(service) ? @"SYSTEM\CurrentControlSet\Services\" + service : throw new ArgumentException($"Not a plain name: '{service}'.", nameof(service));
    }

    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_-]{0,63}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainName();
}

/// <summary>The key the sharing program writes <see cref="SharedNumbers"/> in.</summary>
public interface ISharedNumbersKey
{
    /// <summary>
    /// Makes the key under a service that exists, or puts the rights of the one that is there right (<see cref="SnowflakeLayoutRights.NumbersKeySddl"/>). False when that did
    /// not work: the other accounts then see no numbers, which is no reason not to share.
    /// </summary>
    bool Make(string service);

    /// <summary>Whether the service has the key. False too when that cannot be told.</summary>
    bool IsThere(string service);
}

/// <summary>The key in the real registry. Needs an elevated process. Windows removes it with the service: DeleteService deletes the service's key and its subkeys.</summary>
public sealed class RegistrySharedNumbersKey : ISharedNumbersKey
{
    private const int OpenLink = 0x8;   // REG_OPTION_OPEN_LINK: a link is opened itself, not what it points to
    private const string LinkValue = "SymbolicLinkValue";
    private const int NotFound = 2;     // ERROR_FILE_NOT_FOUND

    private readonly RegistryKey _hive = Registry.LocalMachine;
    private readonly Func<string, string> _sddl = service => SnowflakeLayoutRights.NumbersKeySddl(ServiceIdentity.Sid(service));

    /// <summary>The real registry.</summary>
    public RegistrySharedNumbersKey()
    {
    }

    /// <summary>For tests: a key of the test's own in place of the machine's, and rights that need no administrator.</summary>
    internal RegistrySharedNumbersKey(RegistryKey hive, Func<string, string> sddl) => (_hive, _sddl) = (hive, sddl);

    /// <inheritdoc />
    public bool Make(string service)
    {
        RegistrySecurity rights = new();
        rights.SetSecurityDescriptorSddlForm(_sddl(service), AccessControlSections.Owner | AccessControlSections.Access);
        try
        {
            using RegistryKey? parent = _hive.OpenSubKey(ServiceKeys.PathOf(service), writable: true);
            if (parent is null) { return false; }
            SafeRegistryHandle? handle = Open(parent);
            if (handle is null)
            {
                // Made with its rights, so it is never there with wider ones.
                parent.CreateSubKey(SharedNumbers.KeyName, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryOptions.None, rights).Dispose();
                handle = Open(parent);
                if (handle is null) { return false; }
            }
            using (handle)
            {
                using RegistryKey key = RegistryKey.FromHandle(handle);
                if (key.GetValueNames().Contains(LinkValue, StringComparer.OrdinalIgnoreCase)) { return false; }   // a link: the rights would be another key's
                key.SetAccessControl(rights);   // each time, whoever made it: only administrators can have
                return true;
            }
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException or Win32Exception or InvalidOperationException) { return false; }
    }

    /// <inheritdoc />
    public bool IsThere(string service)
    {
        try
        {
            using RegistryKey? parent = _hive.OpenSubKey(ServiceKeys.PathOf(service));
            return parent?.GetSubKeyNames().Contains(SharedNumbers.KeyName, StringComparer.OrdinalIgnoreCase) == true;
        }
        catch (Exception e) when (e is SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    /// <summary>The key itself, never what a link points to; null when there is none.</summary>
    private static SafeRegistryHandle? Open(RegistryKey parent)
    {
        int error = NativeMethods.RegOpenKeyExW(parent.Handle, SharedNumbers.KeyName, OpenLink, (int)(RegistryRights.ReadKey | RegistryRights.ChangePermissions | RegistryRights.TakeOwnership), out SafeRegistryHandle handle);
        if (error == 0) { return handle; }
        handle.Dispose();
        return error == NotFound ? null : throw new Win32Exception(error);
    }

    private static class NativeMethods
    {
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        internal static extern int RegOpenKeyExW(SafeRegistryHandle key, string subKey, int options, int access, out SafeRegistryHandle result);
    }
}
