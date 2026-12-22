// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using Microsoft.Win32;
using PuddleJumper.Core;

namespace PuddleJumper.App;

/// <summary>
/// Finds out whether a newer Puddle Jumper is out. The app never downloads or installs it; it only says so
/// and opens the fixed download page (<see cref="RefusalFixes.DownloadPage"/>).
/// </summary>
internal static class ReleaseCheck
{
    /// <summary>
    /// Test replacement for <see cref="NewestAsync"/>; null in the app.
    /// Note that when <see cref="Running"/> is null (not a release build), nothing is ever newer.
    /// </summary>
    internal static Func<CancellationToken, Task<ReleaseVersion?>>? TestNewest { get; set; }

    /// <summary>The version this copy is, as About shows it; null when it is not of a release's shape (a build of its own), and then nothing is ever newer.</summary>
    internal static ReleaseVersion? Running { get; } = ReleaseVersion.TryParse(AboutWindow.VersionOf(typeof(ReleaseCheck).Assembly), out ReleaseVersion? v) ? v : null;

    /// <summary>The newest version published, or null when it could not be found out.</summary>
    internal static Task<ReleaseVersion?> NewestAsync(CancellationToken cancel)
    {
        if (TestNewest is { } fake) { return fake(cancel); }
        RealPc.Counts.Reached(RealPcSeam.ReleaseFeed);
        return ReleaseFeed.NewestAsync(cancel);
    }

    /// <summary><paramref name="newest"/> when it is newer than <paramref name="running"/>; null otherwise, and when either is not known.</summary>
    internal static ReleaseVersion? NewerThan(ReleaseVersion? running, ReleaseVersion? newest) =>
        running is not null && newest is not null && newest > running ? newest : null;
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
        // the choice is saved: an empty key that cannot be taken away does not make it a refusal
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
/// The newer version found while the app runs, shared by the timed check, About, the main window and the tray.
/// Each newer version is announced once; one not newer than this copy, or than one already announced, changes nothing.
/// Use on the window's thread only.
/// </summary>
internal sealed class ReleaseNews
{
    private readonly ReleaseVersion? _running;

    /// <summary>News for the copy that is running.</summary>
    internal ReleaseNews()
        : this(ReleaseCheck.Running)
    {
    }

    /// <summary>News for a copy of the version given (for the tests).</summary>
    internal ReleaseNews(ReleaseVersion? running) => _running = running;

    /// <summary>Whether this copy's own version is known; when it is not, no version found can be called newer or not.</summary>
    internal bool KnowsRunning => _running is not null;

    /// <summary>The newest version found that is newer than this copy; null until one is.</summary>
    internal ReleaseVersion? Newer { get; private set; }

    /// <summary>The version whose note the person put away with Later; its note stays away while the app runs, and a newer one brings it back.</summary>
    internal ReleaseVersion? PutAway { get; private set; }

    /// <summary>Whether the main window's note is wanted: a newer version is known and its note was not put away.</summary>
    internal bool NoteWanted => Newer is { } newer && (PutAway is not { } away || newer > away);

    /// <summary>Whether the person put away, with Later, the main window's note that an update of the sharing program is ready; it stays away in any window opened after, for as long as the app runs.</summary>
    internal bool SharingUpdatePutAway { get; set; }

    /// <summary>Puts the note for the version known now away, for as long as the app runs.</summary>
    internal void PutAwayNote() => PutAway = Newer;

    /// <summary>
    /// What this version added, when this start is the first after an update to it (<see cref="VersionSeen.Decide"/>);
    /// null otherwise. Set once, as the app starts, before any window is made.
    /// </summary>
    internal WhatsNew? Updated { get; set; }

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
        if (RemembersSeen) { VersionSeen.Write(updated.Version); }
        return true;
    }

    /// <summary>False in a copy that could not start again without administrator rights, which writes nothing (<see cref="VersionSeen.AtStart(ReleaseNews, bool)"/>).</summary>
    internal bool RemembersSeen { get; set; } = true;

    private bool _updatedPutAway;
    private bool _updatedSeen;

    /// <summary>Raised when <see cref="Newer"/> changes.</summary>
    internal event EventHandler? Found;

    /// <summary>Takes in what a check found. True when it is news: newer than this copy and than anything found before.</summary>
    internal bool Offer(ReleaseVersion? newest)
    {
        if (ReleaseCheck.NewerThan(_running, newest) is not { } newer || (Newer is { } known && newer <= known)) { return false; }
        Newer = newer;
        Found?.Invoke(this, EventArgs.Empty);
        return true;
    }
}

/// <summary>
/// Checks for a new version at random times, so installed copies do not all ask at once and one PC's checks do not fall at the same hour.
/// The first comes 5 minutes to 6 hours after each start (nothing is kept between runs), then every 20 to 28 hours.
/// Reads the person's choice before each check and sends nothing while it is off.
/// Results go to <see cref="ReleaseNews"/>; a failed check stays silent and is retried at the next one.
/// </summary>
internal sealed class ReleaseWatch : IDisposable
{
    internal static readonly TimeSpan FirstFrom = TimeSpan.FromMinutes(5), FirstTo = TimeSpan.FromHours(6);
    internal static readonly TimeSpan EveryFrom = TimeSpan.FromHours(20), EveryTo = TimeSpan.FromHours(28);

    private readonly ReleaseNews _news;
    private readonly Func<bool> _allowed;
    private readonly Func<CancellationToken, Task<ReleaseVersion?>> _newest;
    private readonly Func<TimeSpan, CancellationToken, Task> _wait;
    private readonly Random _random;
    private readonly CancellationTokenSource _stop = new();

    /// <summary>The check the app runs: the person's choice, the feed, real time and a shared source of chance.</summary>
    internal ReleaseWatch(ReleaseNews news)
        : this(news, ReleaseChoice.Read, ReleaseCheck.NewestAsync, Task.Delay, Random.Shared)
    {
    }

    /// <summary>The check with each part given (for the tests).</summary>
    internal ReleaseWatch(ReleaseNews news, Func<bool> allowed, Func<CancellationToken, Task<ReleaseVersion?>> newest, Func<TimeSpan, CancellationToken, Task> wait, Random random)
    {
        _news = news;
        _allowed = allowed;
        _newest = newest;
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
                await _wait(wait, stop);   // back on the window's thread, where the news is used
                if (_allowed()) { _ = _news.Offer(await _newest(stop)); }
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
