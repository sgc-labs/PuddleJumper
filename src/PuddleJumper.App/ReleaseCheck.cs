// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Microsoft.Win32;
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// Puddle Jumper's part of the one-step update (<see cref="AppUpdate"/>): where its releases are, which version this copy is,
/// and whether this copy may update itself. A copy that may not says a newer version is out and opens the download page
/// (<see cref="RefusalFixes.DownloadPage"/>).
/// </summary>
internal static class ReleaseCheck
{
    /// <summary>Where Puddle Jumper's releases are, how they are named, and the folder an update is kept in.</summary>
    internal static ReleaseSource Source { get; } = new("sgc-labs", "PuddleJumper", "puddle-jumper-v", "PuddleJumperSetup-", "PuddleJumper", "Puddle Jumper");

    /// <summary>The version this copy is, as About shows it; null when it is not of a release's shape (a build of its own), and then nothing is ever newer.</summary>
    internal static ReleaseVersion? Running { get; } = ReleaseVersion.TryParse(AboutWindow.VersionOf(typeof(ReleaseCheck).Assembly), out ReleaseVersion? v) ? v : null;

    /// <summary>Test replacement for <see cref="NewUpdate"/>; null in the app.</summary>
    internal static Func<AppUpdate>? TestUpdate { get; set; }

    /// <summary>The update of the copy that is running. Making it asks nothing yet.</summary>
    internal static AppUpdate NewUpdate()
    {
        if (TestUpdate is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.ReleaseFeed);
        return new AppUpdate(Source, Running, IsInstalledCopy);
    }

    /// <summary>Whether this is the copy the setup installed for the whole PC: only that one is replaced by the setup.</summary>
    internal static bool IsInstalledCopy() =>
        SignInEntry.Owns(Environment.ProcessPath, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
}

/// <summary>
/// Settings' "Check for new versions": on unless the person turns it off. Off is stored as
/// HKEY_CURRENT_USER\Software\SGC Labs\Puddle Jumper, CheckForNewVersions = 0, which needs no permission; on deletes the value.
/// </summary>
internal static class ReleaseChoice
{
    /// <summary>The person's key the choice is kept in.</summary>
    internal const string KeyPath = SnowflakeOperations.PersonalKeyPath;

    /// <summary>The value that, at 0, turns the check off.</summary>
    internal const string ValueName = SnowflakeOperations.CheckForNewVersionsName;

    private const string FamilyPath = @"Software\SGC Labs";

    /// <summary>
    /// Arguments that make the program save the choice and exit without showing anything. A setup running with other rights
    /// starts it as the person, because the setup never writes to the person's registry itself (sgc-shared's <c>SetupChoice</c>).
    /// </summary>
    internal const string OnArgument = "--check-for-new-versions=on", OffArgument = "--check-for-new-versions=off";

    /// <summary>The choice <paramref name="args"/> ask to be saved (<see cref="OnArgument"/>, <see cref="OffArgument"/>), or null when they ask for none.</summary>
    internal static bool? Asked(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Contains(OffArgument, StringComparer.Ordinal)) { return false; }
        return args.Contains(OnArgument, StringComparer.Ordinal) ? true : null;
    }

    /// <summary>Test replacement for <see cref="Read"/>; null in the app.</summary>
    internal static Func<bool>? TestRead { get; set; }

    /// <summary>
    /// Test replacement for <see cref="Write"/>; null in the app.
    /// <see cref="Read"/> is true unless the person turned checks off, and false (nothing is asked) when the choice cannot be read.
    /// </summary>
    internal static Action<bool>? TestWrite { get; set; }

    /// <summary>Whether the app may check for new versions: true unless the person turned it off. When the choice cannot be read, false: nothing is asked.</summary>
    internal static bool Read()
    {
        if (TestRead is { } fake) { return fake(); }
        RealPc.Counts.Reached(RealPcSeam.ReleaseChoice);
        return Read(Registry.CurrentUser);
    }

    /// <summary>The rule of <see cref="Read()"/>, on the key given (for the tests).</summary>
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

    /// <summary>Turns the check on or off. Throws what the registry throws when Windows refuses.</summary>
    internal static void Write(bool on)
    {
        if (TestWrite is { } fake) { fake(on); return; }
        RealPc.Counts.Reached(RealPcSeam.ReleaseChoice);
        Write(Registry.CurrentUser, on);
    }

    /// <summary>The rule of <see cref="Write(bool)"/>, on the key given (for the tests). On leaves nothing behind: the value goes, and the two keys when they are empty and Windows lets them go.</summary>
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

    /// <summary>Takes the person's key away once nothing is kept in it. The choice is saved by then: an empty key that cannot be taken away does not make it a refusal.</summary>
    internal static void TidyUp(RegistryKey user)
    {
        try
        {
            DeleteIfEmpty(user, KeyPath);
            DeleteIfEmpty(user, FamilyPath);   // shared with the family's other apps: taken away only when none of them keeps anything there
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException or InvalidOperationException) { }   // InvalidOperation: another app put something in it just now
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

/// <summary>
/// What the windows and the tray say about versions, shared by all of them: the update this copy could take (<see cref="Update"/>),
/// and that this copy was itself just updated. Use on the window's thread only.
/// </summary>
internal sealed class ReleaseNews : IDisposable
{
    private ReleaseVersion? _announced;
    private bool _waits;
    private bool _updatedPutAway;
    private bool _updatedSeen;

    /// <summary>News for the copy that is running.</summary>
    internal ReleaseNews()
        : this(ReleaseCheck.NewUpdate())
    {
    }

    /// <summary>News about the update given (for the tests).</summary>
    internal ReleaseNews(AppUpdate update)
    {
        Update = update;
        Update.Changed += OnUpdateChanged;
    }

    /// <summary>The one update of this run: checked for, downloaded and installed here, and shown by the main window's line.</summary>
    internal AppUpdate Update { get; }

    /// <summary>Raised once for each newer version found, and when a downloaded one waits for the person's Install, for the tray's message.</summary>
    internal event EventHandler? Found;

    /// <summary>
    /// This copy's version, when this start is the first after an update to it (<see cref="VersionSeen.Decide"/>);
    /// null otherwise. Set once, as the app starts, before any window is made.
    /// </summary>
    internal ReleaseVersion? Updated { get; set; }

    /// <summary>What the version updated to added; null when it added nothing to tell.</summary>
    internal WhatsNew? Added { get; set; }

    /// <summary>Whether the main window's note that Puddle Jumper was updated is wanted: there is one, and it was not put away.</summary>
    internal bool UpdatedNoteWanted => Updated is not null && !_updatedPutAway;

    /// <summary>Puts the note that Puddle Jumper was updated away, for as long as the app runs.</summary>
    internal void PutAwayUpdatedNote() => _updatedPutAway = true;

    /// <summary>
    /// The note that Puddle Jumper was updated was on screen: this version is remembered as seen, once, so the next start does not show the note again.
    /// The note itself stays until it is put away.
    /// </summary>
    /// <returns>True the first time, when the note is to be said to a screen reader.</returns>
    internal bool UpdatedNoteSeen()
    {
        if (Updated is not { } updated || _updatedSeen) { return false; }
        _updatedSeen = true;
        if (RemembersSeen) { VersionSeen.Write(updated); }
        return true;
    }

    /// <summary>False in a copy that could not start again without administrator rights, which writes nothing (<see cref="VersionSeen.AtStart(ReleaseNews, bool)"/>).</summary>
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

    /// <summary>Ends the update: a download under way stops and what it left is deleted.</summary>
    public void Dispose()
    {
        Update.Changed -= OnUpdateChanged;
        Update.Dispose();
    }
}

/// <summary>
/// At each start of the installed copy, removes what an update left in the person's folder (<see cref="UpdateFolder"/>), on a worker thread.
/// The setup that installed this copy may still be running then, and holds its file: it is tried again every ten minutes, for an hour.
/// </summary>
internal static class UpdateLeftovers
{
    internal static readonly TimeSpan Every = TimeSpan.FromMinutes(10);

    /// <summary>How often it is tried in one run; what is still there after that goes at the next start.</summary>
    internal const int Tries = 7;

    /// <summary>Starts the removal, only for the copy installed in Program Files.</summary>
    /// <param name="installedCopy">Whether this is that copy.</param>
    /// <param name="remove">Removes what it can; true when nothing is left.</param>
    /// <param name="wait">Waits between two tries.</param>
    /// <param name="log">The app's own log; nothing is shown to the person.</param>
    /// <param name="ending">Cancelled as the app ends.</param>
    /// <returns>The running task, or null when nothing started. The task never fails: errors are caught and logged.</returns>
    internal static Task? Start(bool installedCopy, Func<bool> remove, Func<TimeSpan, CancellationToken, Task> wait, Action<string> log, CancellationToken ending) =>
        installedCopy ? Task.Run(() => RunAsync(remove, wait, log, ending), CancellationToken.None) : null;

    private static async Task RunAsync(Func<bool> remove, Func<TimeSpan, CancellationToken, Task> wait, Action<string> log, CancellationToken ending)
    {
        try
        {
            for (int i = 1; !remove() && i < Tries; i++) { await wait(Every, ending).ConfigureAwait(false); }
        }
        catch (OperationCanceledException) when (ending.IsCancellationRequested) { }   // the app is ending: the next start tries again
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            log("update: what it left was not removed (" + e.GetType().Name + ": " + e.Message + ")");
        }
    }
}

/// <summary>
/// Checks for a new version at random times, so installed copies do not all ask at once and one PC's checks do not fall at the same hour.
/// The first comes 5 minutes to 6 hours after each start (nothing is kept between runs), then every 20 to 28 hours.
/// Reads the person's choice before each check and sends nothing while it is off.
/// A failed check stays silent and is retried at the next one.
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

    /// <summary>The check the app runs: the person's choice, the update's own check, real time and a shared source of chance.</summary>
    internal ReleaseWatch(AppUpdate update)
        : this(ReleaseChoice.Read, update.CheckAsync, Task.Delay, Random.Shared)
    {
    }

    /// <summary>The check with each part given (for the tests).</summary>
    internal ReleaseWatch(Func<bool> allowed, Func<CancellationToken, Task> check, Func<TimeSpan, CancellationToken, Task> wait, Random random)
    {
        _allowed = allowed;
        _check = check;
        _wait = wait;
        _random = random;
    }

    /// <summary>Runs until <see cref="Dispose"/>; the task ends then.</summary>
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
                // a check that went wrong in a way nobody expected (or ran out of time) is not said anywhere either: the next one is tried as usual
            }
            wait = Between(EveryFrom, EveryTo);
        }
    }

    /// <summary>Picks a random time from <paramref name="from"/> up to <paramref name="to"/>.</summary>
    internal TimeSpan Between(TimeSpan from, TimeSpan to) => from + TimeSpan.FromSeconds(_random.NextDouble() * (to - from).TotalSeconds);

    /// <summary>Stops the check; one under way is cut short.</summary>
    public void Dispose()
    {
        if (!_stop.IsCancellationRequested) { _stop.Cancel(); }
        _stop.Dispose();
    }
}
