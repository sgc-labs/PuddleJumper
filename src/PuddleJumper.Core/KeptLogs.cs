// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Text.Json;
using System.Text.RegularExpressions;
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>
/// Deleting what Puddle Jumper's side keeps for finding out why something went wrong (issue sgc-labs/Chappaai#202): the proxy's log and crash log in its data
/// folder, and the elevated helper's support log. The proxy's totals (<c>data\state.json</c>) and its settings are never among them.
/// </summary>
public interface IKeptLogs
{
    /// <summary>Deletes the proxy's log files (and the temporary files its crash-log cleaning leaves) from the data folder of the proxy at <paramref name="root"/>. Throws <see cref="IOException"/> when one cannot be deleted. Nothing there is not a failure.</summary>
    Task DeleteProxyLogsAsync(string root, CancellationToken cancel);

    /// <summary>Deletes the helper's support log. Throws <see cref="IOException"/> when it cannot be deleted. Not being there is not a failure.</summary>
    void DeleteSupportLog();
}

/// <summary>The real PC's logs, deleted through handles that never follow a link (the proxy's service account may change the data folder).</summary>
/// <param name="helperFolder">The folder the helper runs from (its own, already checked): the support log is in it.</param>
/// <param name="delay">Waits between tries (replaceable in tests).</param>
public sealed partial class KeptLogFiles(string helperFolder, Func<TimeSpan, CancellationToken, Task>? delay = null) : IKeptLogs
{
    private const int Tries = 6;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    /// <summary>The names in the data folder that are the proxy's logs: the log and the one before it, the crash log and the one before it, and a temporary file of the crash log's cleaning.</summary>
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

    private static void DeleteProxyLogsNow(string root)
    {
        try
        {
            using SafeNode folder = SafeFs.OpenRoot(root, directory: true);
            using SafeNode data = SafeFs.OpenChild(folder, "data", directory: true);
            foreach (SafeEntry entry in SafeFs.ListChildren(data))
            {
                // a link is deleted as a link, and what it points to is never touched; a folder of that name is not a log
                if (!entry.IsDirectory && IsProxyLog(entry.Name)) { SafeFs.DeleteChild(data, entry.Name); }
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

/// <summary>What the app tells the helper about the logs: whether this run may write the support log (issue sgc-labs/Chappaai#202).</summary>
public static class SnowflakeLogChoice
{
    /// <summary>
    /// Whether logs are kept: true when there is no settings file (a proxy not set up yet, so no choice has been made, and a first setup keeps the
    /// support log), the setting when the file can be read, and false when the file is there but cannot be read (nothing is written on a guess that
    /// the person did not choose to turn logs off). Reads the file each time, so a choice made in another window is seen.
    /// </summary>
    /// <param name="confPath">The proxy's snowflake.conf.</param>
    public static bool Keeping(string confPath) => Read(confPath) is Choice.NoProxy or Choice.On;

    /// <summary>
    /// For a run with no app in front of it (the removal by the installer, issue sgc-labs/Chappaai#222): true only when the settings file is read through the handle-based
    /// reader (no link followed, as the helper is a system account then) and says logs are kept. No file, an unreadable one and a file that says off are all false.
    /// </summary>
    /// <param name="confPath">The proxy's snowflake.conf.</param>
    public static bool KeepingSafely(string confPath)
    {
        try
        {
            using SafeNode file = SafeFs.OpenRoot(confPath, directory: false, SafeAccess.Read);
            return SnowflakeConf.TryParse(System.Text.Encoding.ASCII.GetString(SafeFs.ReadAll(file, SnowflakeConf.MostBytes)), out SnowflakeSettings? settings, out _) && settings!.KeepLogs;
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
            if (!file.Exists) { return Choice.NoProxy; }
            if (file.Length > SnowflakeConf.MostBytes) { return Choice.Unknown; }
            if (!SnowflakeConf.TryParse(File.ReadAllText(file.FullName), out SnowflakeSettings? settings, out _)) { return Choice.Unknown; }
            return settings!.KeepLogs ? Choice.On : Choice.Off;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Choice.Unknown;
        }
    }

    /// <summary>
    /// Whether a run of the helper with these arguments may write the support log: what the run itself sets (a run that turns logs off, or deletes
    /// them, writes none; one that turns them on may) or, when it says nothing, what is chosen now (<paramref name="keepingNow"/>).
    /// </summary>
    public static bool KeepsSupportLog(IReadOnlyDictionary<string, JsonElement> args, bool keepingNow)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.TryGetValue("keepLogs", out JsonElement keep) && keep.ValueKind is JsonValueKind.True or JsonValueKind.False) { return keep.GetBoolean(); }
        return keepingNow;
    }
}
