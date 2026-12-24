// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// Where Puddle Jumper's releases are, which version this copy is, and whether it may update itself (<see cref="AppUpdate"/>). A copy that
/// may not says a newer version is out and opens the download page (<see cref="RefusalFixes.DownloadPage"/>).
/// </summary>
internal static class ReleaseCheck
{
    internal static ReleaseSource Source { get; } = new("sgc-labs", "PuddleJumper", "puddle-jumper-v", "PuddleJumperSetup-", "PuddleJumper", "Puddle Jumper");

    /// <summary>Null for a build of its own, whose version is not of a release's shape: nothing is ever newer then.</summary>
    internal static ReleaseVersion? Running { get; } = ReleaseVersion.TryParse(AboutWindow.VersionOf(typeof(ReleaseCheck).Assembly), out ReleaseVersion? v) ? v : null;

    internal static Func<AppUpdate>? TestUpdate { get; set; }

    /// <summary>Making it asks nothing yet.</summary>
    internal static AppUpdate NewUpdate()
    {
        if (TestUpdate is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.ReleaseFeed);
        return new AppUpdate(Source, Running, IsInstalledCopy);
    }

    /// <summary>Only the copy installed for the whole PC is replaced by the setup.</summary>
    internal static bool IsInstalledCopy() =>
        SignInEntry.Owns(Environment.ProcessPath, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
}

/// <summary>
/// Settings' "Check for new versions", on unless the person turns it off. Off is stored as
/// HKEY_CURRENT_USER\Software\SGC Labs\Puddle Jumper, CheckForNewVersions = 0, which needs no permission; on deletes the value.
/// </summary>
internal static class ReleaseChoice
{
    internal const string KeyPath = SnowflakeOperations.PersonalKeyPath;

    internal const string ValueName = SnowflakeOperations.CheckForNewVersionsName;

    private const string FamilyPath = @"Software\SGC Labs";

    /// <summary>
    /// Save the choice and exit without showing anything. A setup running with other rights starts the program with these as the person,
    /// because it never writes to the person's registry itself (sgc-shared's <c>SetupChoice</c>).
    /// </summary>
    internal const string OnArgument = "--check-for-new-versions=on", OffArgument = "--check-for-new-versions=off";

    /// <summary>The choice <paramref name="args"/> ask to be saved, or null.</summary>
    internal static bool? Asked(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Contains(OffArgument, StringComparer.Ordinal)) { return false; }
        return args.Contains(OnArgument, StringComparer.Ordinal) ? true : null;
    }

    internal static Func<bool>? TestRead { get; set; }

    internal static Action<bool>? TestWrite { get; set; }

    /// <summary>True unless the person turned it off. False when the choice cannot be read: nothing is asked then.</summary>
    internal static bool Read()
    {
        if (TestRead is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.ReleaseChoice);
        return Read(Registry.CurrentUser);
    }

    internal static bool Read(RegistryKey user)
    {
        ArgumentNullException.ThrowIfNull(user);
        try
        {
            using RegistryKey? key = user.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) is not int value || value != 0;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>Throws what the registry throws when Windows refuses.</summary>
    internal static void Write(bool on)
    {
        if (TestWrite is { } fake) { fake(on); return; }
        RealPc.Counts.Reached(RealPcSeam.ReleaseChoice);
        Write(Registry.CurrentUser, on);
    }

    /// <summary>On leaves nothing behind: the value goes, and the two keys when they are empty and Windows lets them go.</summary>
    internal static void Write(RegistryKey user, bool on)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!on)
        {
            using RegistryKey key = user.CreateSubKey(KeyPath, writable: true);
            key.SetValue(ValueName, 0, RegistryValueKind.DWord);
            return;
        }
        using (RegistryKey? key = user.OpenSubKey(KeyPath, writable: true))
        {
            if (key is null) { return; }
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        TidyUp(user);
    }

    /// <summary>The choice is saved by then, so an empty key that cannot be taken away is no refusal.</summary>
    internal static void TidyUp(RegistryKey user)
    {
        try
        {
            DeleteIfEmpty(user, KeyPath);
            DeleteIfEmpty(user, FamilyPath);   // shared with the family's other apps
        }
        // InvalidOperation: another app put something in it just now
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException or InvalidOperationException) { }
    }

    private static void DeleteIfEmpty(RegistryKey user, string path)
    {
        using (RegistryKey? key = user.OpenSubKey(path))
        {
            if (key is null || key.SubKeyCount > 0 || key.ValueCount > 0) { return; }
        }
        user.DeleteSubKey(path, throwOnMissingSubKey: false);
    }
}

/// <summary>What the windows and the tray say about versions, shared by all of them. Use on the window's thread only.</summary>
internal sealed class ReleaseNews : IDisposable
{
    private ReleaseVersion? _announced;
    private bool _waits;
    private bool _updatedPutAway;
    private bool _updatedSeen;

    internal ReleaseNews()
        : this(ReleaseCheck.NewUpdate())
    {
    }

    internal ReleaseNews(AppUpdate update)
    {
        Update = update;
        Update.Changed += OnUpdateChanged;
    }

    /// <summary>The one update of this run.</summary>
    internal AppUpdate Update { get; }

    /// <summary>Raised once for each newer version found, and when a downloaded one waits for the person's Install.</summary>
    internal event EventHandler? Found;

    /// <summary>
    /// This copy's version when this start is the first after an update to it (<see cref="VersionSeen.Decide"/>), else null. Set once,
    /// before any window is made.
    /// </summary>
    internal ReleaseVersion? Updated { get; set; }

    /// <summary>What the version updated to added; null when it added nothing to tell.</summary>
    internal WhatsNew? Added { get; set; }

    internal bool UpdatedNoteWanted => Updated is not null && !_updatedPutAway;

    /// <summary>For as long as the app runs.</summary>
    internal void PutAwayUpdatedNote() => _updatedPutAway = true;

    /// <summary>
    /// The note was on screen: this version is remembered, so the next start does not show it again. It stays until it is put away.
    /// </summary>
    internal bool UpdatedNoteSeen()
    {
        if (Updated is not { } updated || _updatedSeen) { return false; }
        _updatedSeen = true;
        if (RemembersSeen) { VersionSeen.Write(updated); }
        return true;
    }

    /// <summary>
    /// False in a copy that could not start again without administrator rights (<see cref="VersionSeen.AtStart(ReleaseNews, bool)"/>).
    /// </summary>
    internal bool RemembersSeen { get; set; } = true;

    private void OnUpdateChanged(object? sender, EventArgs e)
    {
        bool waited = _waits;
        _waits = Update.Step == UpdateStep.Ready;
        if (_waits)
        {
            if (!waited) { Found?.Invoke(this, EventArgs.Empty); }
            return;
        }
        if (Update.Step is not (UpdateStep.Found or UpdateStep.PageOnly) || Update.Version is not { } newer) { return; }
        if (_announced is { } last && newer <= last) { return; }
        _announced = newer;
        Found?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A download under way stops, and what it left is deleted.</summary>
    public void Dispose()
    {
        Update.Changed -= OnUpdateChanged;
        Update.Dispose();
    }
}

/// <summary>
/// Removes what an update left in the person's folder (<see cref="UpdateFolder"/>) at each start of the installed copy. The setup that
/// installed this copy may still hold its file then, so it is tried again every ten minutes, for an hour.
/// </summary>
internal static class UpdateLeftovers
{
    internal static readonly TimeSpan Every = TimeSpan.FromMinutes(10);

    /// <summary>What is still there after the last try goes at the next start.</summary>
    internal const int Tries = 7;

    /// <param name="installedCopy">Whether this is the copy in Program Files; for any other nothing starts.</param>
    /// <param name="remove">Removes what it can; true when nothing is left.</param>
    /// <param name="log">The app's own log; nothing is shown to the person.</param>
    /// <returns>Null when nothing started. The task never fails: errors are caught and logged.</returns>
    internal static Task? Start(bool installedCopy, Func<bool> remove, Func<TimeSpan, CancellationToken, Task> wait, Action<string> log, CancellationToken ending) =>
        installedCopy ? Task.Run(() => RunAsync(remove, wait, log, ending), CancellationToken.None) : null;

    private static async Task RunAsync(Func<bool> remove, Func<TimeSpan, CancellationToken, Task> wait, Action<string> log, CancellationToken ending)
    {
        try
        {
            for (int i = 1; !remove() && i < Tries; i++) { await wait(Every, ending).ConfigureAwait(false); }
        }
        catch (OperationCanceledException) when (ending.IsCancellationRequested) { }   // the next start tries again
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            log("update: what it left was not removed (" + e.GetType().Name + ": " + e.Message + ")");
        }
    }
}

/// <summary>
/// Checks for a new version at random times, so installed copies do not all ask at once and one PC's checks do not fall at the same hour:
/// first 5 minutes to 6 hours after each start, then every 20 to 28 hours. The person's choice is read before each check. A failed check is
/// silent.
/// </summary>
internal sealed class ReleaseWatch : IDisposable
{
    internal static readonly TimeSpan FirstFrom = TimeSpan.FromMinutes(5), FirstTo = TimeSpan.FromHours(6);
    internal static readonly TimeSpan EveryFrom = TimeSpan.FromHours(20), EveryTo = TimeSpan.FromHours(28);

    private readonly Func<bool> _allowed;
    private readonly Func<CancellationToken, Task> _check;
    private readonly Func<TimeSpan, CancellationToken, Task> _wait;
    private readonly Random _random;
    private readonly CancellationTokenSource _stop = new();

    internal ReleaseWatch(AppUpdate update)
        : this(ReleaseChoice.Read, update.CheckAsync, Task.Delay, Random.Shared)
    {
    }

    internal ReleaseWatch(Func<bool> allowed, Func<CancellationToken, Task> check, Func<TimeSpan, CancellationToken, Task> wait, Random random)
    {
        _allowed = allowed;
        _check = check;
        _wait = wait;
        _random = random;
    }

    internal Task RunAsync() => RunAsync(_stop.Token);

    private async Task RunAsync(CancellationToken stop)
    {
        TimeSpan wait = Between(FirstFrom, FirstTo);
        while (true)
        {
            try
            {
                await _wait(wait, stop);   // back on the window's thread, where the update is used
                if (_allowed()) { await _check(stop); }
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // not said anywhere either: the next check is tried as usual
            }
            wait = Between(EveryFrom, EveryTo);
        }
    }

    internal TimeSpan Between(TimeSpan from, TimeSpan to) => from + TimeSpan.FromSeconds(_random.NextDouble() * (to - from).TotalSeconds);

    public void Dispose()
    {
        if (!_stop.IsCancellationRequested) { _stop.Cancel(); }
        _stop.Dispose();
    }
}
