// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using System.Text.RegularExpressions;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// The logs for troubleshooting: the proxy's log and crash log, and the helper's support log. The proxy's totals (<c>data\state.json</c>)
/// and settings are never deleted.
/// </summary>
public interface IKeptLogs
{
    /// <summary>
    /// Leftover temporary files of the crash log go too. Throws <see cref="IOException"/> if one cannot be deleted; no files is fine.
    /// </summary>
    Task DeleteProxyLogsAsync(string root, CancellationToken cancel);

    /// <summary>Throws <see cref="IOException"/> when it cannot be deleted; no log is fine.</summary>
    void DeleteSupportLog();
}

/// <summary>By handles that never follow a link: the proxy's service account can change the data folder.</summary>
/// <param name="helperFolder">Already checked. The support log is in it.</param>
/// <param name="delay">The wait between tries.</param>
public sealed partial class KeptLogFiles(string helperFolder, Func<TimeSpan, CancellationToken, Task>? delay = null) : IKeptLogs
{
    private const int Tries = 6;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    /// <summary>The log, the crash log, their previous copies, and the temporary file of the crash log's cleaning.</summary>
    internal static bool IsProxyLog(string name) => ProxyLogName().IsMatch(name);

    public async Task DeleteProxyLogsAsync(string root, CancellationToken cancel)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                DeleteProxyLogsNow(root);
                return;
            }
            // the proxy lets go of a log a moment after it is told, and a file in use is deleted later
            catch (IOException e) when (attempt < Tries && e is not UnsafePathException)
            {
                await _delay(TimeSpan.FromSeconds(1), cancel).ConfigureAwait(false);
            }
        }
    }

    /// <param name="listed">For tests: told each log's name before it is deleted.</param>
    internal static void DeleteProxyLogsNow(string root, Action<string>? listed = null)
    {
        try
        {
            using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
            using SafeNode data = SafeFs.OpenChild(folder, "data", directory: true);
            foreach (SafeEntry entry in SafeFs.ListChildren(data))
            {
                // a link is deleted as a link, and what it points to is never touched; a folder of that name is not a log
                if (entry.IsDirectory || !IsProxyLog(entry.Name)) { continue; }
                listed?.Invoke(entry.Name);
                try { SafeFs.DeleteChild(data, entry.Name); }
                // renamed or deleted since the list was made: the others are still to go
                catch (Exception e) when (SafeFs.IsNotThere(e)) { }
            }
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            // no data folder: nothing was kept
        }
    }

    public void DeleteSupportLog() => SupportLogStore.Delete(helperFolder);

    [GeneratedRegex(@"^(snowflake\.log(\.1)?|crash\.log(\.1)?|\.crash-[^\\/]*\.tmp)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ProxyLogName();
}

public static class SnowflakeLogChoice
{
    /// <summary>
    /// True when there is no settings file: no proxy is set up, so nothing has been chosen. False when the file cannot be read, so nothing
    /// is written on a guess. It is read each time, so a choice made in another window is seen.
    /// </summary>
    public static bool Keeping(string confPath) => Read(confPath) is Choice.NoProxy or Choice.On;

    /// <summary>
    /// For runs with no app, such as a removal by the installer, when the helper is a system account. True only if the settings file is
    /// reached without following a link, only administrators can change it and every folder above it, and it says logs are kept.
    /// </summary>
    public static bool KeepingSafely(string confPath) => KeepingSafely(() => AdminOnly.OpenChecked(confPath, directory: false, SafeAccess.Read));

    /// <param name="open">Opens the settings file.</param>
    internal static bool KeepingSafely(Func<SafeNode> open)
    {
        try
        {
            using SafeNode file = open();
            return SnowflakeConf.TryParse(System.Text.Encoding.ASCII.GetString(SafeFs.ReadAll(file, SnowflakeConf.MaxBytes)), out SnowflakeSettings? settings, out _) && settings!.KeepLogs;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>False for a file that could not be read.</summary>
    public static bool TurnedOff(string confPath) => Read(confPath) == Choice.Off;

    internal enum Choice
    {
        /// <summary>There is no settings file: nothing has been chosen.</summary>
        NoProxy,

        /// <summary>The file says so, or does not say.</summary>
        On,

        Off,

        /// <summary>The file cannot be read, or is not one the app wrote.</summary>
        Unknown,
    }

    internal static Choice Read(string confPath)
    {
        try
        {
            FileInfo file = new(confPath);
            // a folder closed to this account hides the file too
            if (!file.Exists) { return SnowflakeProxy.SettingsRefused(confPath) ? Choice.Unknown : Choice.NoProxy; }
            if (file.Length > SnowflakeConf.MaxBytes) { return Choice.Unknown; }
            if (!SnowflakeConf.TryParse(File.ReadAllText(file.FullName), out SnowflakeSettings? settings, out _)) { return Choice.Unknown; }
            return settings!.KeepLogs ? Choice.On : Choice.Off;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Choice.Unknown;
        }
    }

    /// <summary>
    /// Whether a helper run with these arguments may write the support log. One that turns logs off or deletes them writes none, one that
    /// turns them on may; else <paramref name="keepingNow"/> decides.
    /// </summary>
    public static bool KeepsSupportLog(IReadOnlyDictionary<string, JsonElement> args, bool keepingNow)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.TryGetValue("keepLogs", out JsonElement keep) && keep.ValueKind is JsonValueKind.True or JsonValueKind.False) { return keep.GetBoolean(); }
        return keepingNow;
    }
}
