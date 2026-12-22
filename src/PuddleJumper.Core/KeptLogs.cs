// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using System.Text.RegularExpressions;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Deletes the logs Puddle Jumper keeps for troubleshooting: the proxy's log and crash log in its data folder, and the helper's support log.
/// The proxy's totals (<c>data\state.json</c>) and settings are never deleted.
/// </summary>
public interface IKeptLogs
{
    /// <summary>Deletes the proxy's log files and leftover crash-log temp files from the data folder under <paramref name="root"/>. Throws <see cref="IOException"/> if one cannot be deleted; no files is fine.</summary>
    Task DeleteProxyLogsAsync(string root, CancellationToken cancel);

    /// <summary>Deletes the helper's support log. Throws <see cref="IOException"/> when it cannot be deleted. Not being there is not a failure.</summary>
    void DeleteSupportLog();
}

/// <summary>Deletes logs through handles that never follow a link, because the proxy's service account can change the data folder.</summary>
/// <param name="helperFolder">The helper's own folder, already checked. The support log is in it.</param>
/// <param name="delay">Wait between tries; tests replace it.</param>
public sealed partial class KeptLogFiles(string helperFolder, Func<TimeSpan, CancellationToken, Task>? delay = null) : IKeptLogs
{
    private const int Tries = 6;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    /// <summary>True for the proxy's log and crash log, their previous copies, and the crash-log cleaning temp file.</summary>
    internal static bool IsProxyLog(string name) => ProxyLogName().IsMatch(name);

    /// <inheritdoc />
    public async Task DeleteProxyLogsAsync(string root, CancellationToken cancel)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                DeleteProxyLogsNow(root);
                return;
            }
            catch (IOException e) when (attempt < Tries && e is not UnsafePathException)   // the proxy lets go of a log a moment after it is told, and a file in use is deleted later
            {
                await _delay(TimeSpan.FromSeconds(1), cancel).ConfigureAwait(false);
            }
        }
    }

    /// <param name="root">The proxy's folder.</param>
    /// <param name="listed">For tests: called with each log's name before it is deleted.</param>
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
                catch (Exception e) when (SafeFs.IsNotThere(e)) { }   // renamed or deleted since the list was made: the others are still to go
            }
        }
        catch (Exception e) when (SafeFs.IsNotThere(e))
        {
            // no data folder: nothing was kept
        }
    }

    /// <inheritdoc />
    public void DeleteSupportLog() => SupportLogStore.Delete(helperFolder);

    [GeneratedRegex(@"^(snowflake\.log(\.1)?|crash\.log(\.1)?|\.crash-[^\\/]*\.tmp)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ProxyLogName();
}

/// <summary>Tells the helper whether this run may write the support log.</summary>
public static class SnowflakeLogChoice
{
    /// <summary>
    /// Whether logs are kept. True when there is no settings file: no proxy is set up, so no choice has been made, and a first setup keeps the support log.
    /// When the file can be read, its setting decides. False when the file exists but cannot be read, so nothing is written on a guess.
    /// The file is read each time, so a choice made in another window is seen.
    /// </summary>
    /// <param name="confPath">The proxy's snowflake.conf.</param>
    public static bool Keeping(string confPath) => Read(confPath) is Choice.NoProxy or Choice.On;

    /// <summary>
    /// For runs with no app, such as removal by the installer. True only if the settings file is read without following links
    /// (the helper is a system account then), only administrators can change it and every folder above it, and it says logs are kept.
    /// A missing or unreadable file, or one others can change, gives false.
    /// </summary>
    public static bool KeepingSafely(string confPath) => KeepingSafely(() => AdminOnly.OpenChecked(confPath, directory: false, SafeAccess.Read));

    /// <summary>For tests: <paramref name="open"/> opens the settings file.</summary>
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

    /// <summary>True only when the settings file can be read and says logs are off: what the person chose, as against a file that could not be read.</summary>
    public static bool TurnedOff(string confPath) => Read(confPath) == Choice.Off;

    /// <summary>What a settings file says about logs.</summary>
    internal enum Choice
    {
        /// <summary>There is no settings file: no proxy is set up, and nothing has been chosen.</summary>
        NoProxy,

        /// <summary>Logs are kept (the file says so, or does not say).</summary>
        On,

        /// <summary>The file says logs are off.</summary>
        Off,

        /// <summary>The file is there but cannot be read or is not one the app wrote.</summary>
        Unknown,
    }

    internal static Choice Read(string confPath)
    {
        try
        {
            FileInfo file = new(confPath);
            if (!file.Exists) { return SnowflakeProxy.SettingsRefused(confPath) ? Choice.Unknown : Choice.NoProxy; }   // a folder closed to this account hides the file too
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
    /// Whether a helper run with these arguments may write the support log. A run that turns logs off or deletes them writes none; one that turns them on may.
    /// When the run says nothing about logs, the current choice (<paramref name="keepingNow"/>) decides.
    /// </summary>
    public static bool KeepsSupportLog(IReadOnlyDictionary<string, JsonElement> args, bool keepingNow)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.TryGetValue("keepLogs", out JsonElement keep) && keep.ValueKind is JsonValueKind.True or JsonValueKind.False) { return keep.GetBoolean(); }
        return keepingNow;
    }
}
