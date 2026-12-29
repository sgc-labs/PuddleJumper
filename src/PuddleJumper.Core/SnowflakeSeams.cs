// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using Sgc.Core;

namespace PuddleJumper.Core;

/// <summary>What an Application event log source of a given name is.</summary>
public enum EventSourceKind
{
    /// <summary>There is none.</summary>
    None,

    /// <summary>One a Snowflake setup made: it carries the setup's own mark (SgcKind=snowflake).</summary>
    Own,

    /// <summary>Another program's, or one Windows' own eventcreate.exe made: never touched.</summary>
    Other,
}

/// <summary>The Application event log sources, so the setup can be tested without touching the registry.</summary>
public interface IEventSources
{
    /// <summary>What the source of this name is.</summary>
    EventSourceKind KindOf(string name);

    /// <summary>Makes the source, marked as a Snowflake setup's, before anything else is written to it.</summary>
    void Create(string name);

    /// <summary>Removes the source only when it is <see cref="EventSourceKind.Own"/>; false when it is not there or not ours.</summary>
    bool RemoveOwn(string name);
}

/// <summary>
/// The record, on a service's own registry key, that Puddle Jumper made the service. Chappa'ai makes a service of the same name, so a
/// service whose folder is gone (a set-up cut short before its folder was made) is told apart by this record alone. Windows deletes it with
/// the service (Microsoft Learn, DeleteService). Only administrators and the system can write that key, as they alone can change the
/// service.
/// </summary>
public interface IServiceRecords
{
    /// <summary>Writes the record on a service that exists.</summary>
    /// <exception cref="InvalidOperationException">It could not be written.</exception>
    void Write(string service);

    /// <summary>True only when the service's key carries the record; false when it does not, or cannot be read.</summary>
    bool ProvesPuddleJumper(string service);

    /// <summary>
    /// True when the service's key carries a record that says something else: another app claims the service, whatever its folder says.
    /// </summary>
    bool NamesAnother(string service);
}

/// <summary>The proxy's folder on disk, so the setup can be tested without touching ProgramData.</summary>
public interface IProxyFiles
{
    /// <summary>True when anything exists at this path.</summary>
    bool Exists(string root);

    /// <summary>Why the folder the proxy's folder goes in is not safe (or does not exist), or null.</summary>
    string? ParentProblem(string root);

    /// <summary>
    /// True when the proxy's folder is there but is an empty one that other accounts can change, which <see cref="Create"/> replaces.
    /// </summary>
    bool LeftEmptyByAnother(string root);

    /// <summary>
    /// Creates the proxy folder with its permissions set at creation, plus its data folder and the given files. None of them may already
    /// exist.
    /// </summary>
    /// <param name="userSid">The account that runs setup. Besides the service, administrators and the system, only this account may read
    /// the folders.</param>
    /// <param name="files">File name to content.</param>
    void Create(string root, string serviceSid, string? userSid, IReadOnlyDictionary<string, byte[]> files);

    /// <summary>
    /// Gives an existing proxy folder, its data folder and the files that inherit from them the permissions <see cref="Create"/> sets. A
    /// file with its own permissions (the crash records) keeps them.
    /// </summary>
    /// <param name="changed">Called for each one whose permissions were others.</param>
    void ProtectFolders(string root, string serviceSid, string? userSid, Action? changed = null);

    /// <summary>
    /// The one person's account the folder's own permissions name, or null when they name none or several. Asked only of a folder of ours.
    /// </summary>
    /// <exception cref="IOException">They could not be read: whom they name is not known.</exception>
    /// <exception cref="UnauthorizedAccessException">The same.</exception>
    string? ReaderOf(string root);

    /// <summary>Why this folder is not one that may be acted on (not admin-only, a link anywhere in it), or null.</summary>
    string? FolderProblem(string root);

    /// <summary>The marker's text, or null when there is none (or it is over 4 KB).</summary>
    /// <exception cref="IOException">Another program holds it just now, or Windows refuses to open it (<see cref="KeptSharing.IsHeld"/>):
    /// read as none, what a folder of ours keeps would be lost.</exception>
    string? ReadMarker(string root);

    /// <summary>The marker's text for a step's check, which asks for another try while another program holds it.</summary>
    /// <exception cref="ElevatedRefusal">Another program holds it just now.</exception>
    sealed string? CheckedMarker(string root)
    {
        try { return ReadMarker(root); }
        catch (IOException e) when (KeptSharing.IsHeld(e)) { throw new ElevatedRefusal(ElevatedWhy.FileInUse); }
    }

    /// <summary>
    /// True when the folder is there and holds nothing at all, as a setup cut short before its marker leaves it. False when it is a link or
    /// cannot be read, and by default.
    /// </summary>
    bool IsEmpty(string root) => false;

    /// <summary>
    /// True when the folder's making was cut short (power, a kill) or its program has never run: there is no <c>data</c> folder in it,
    /// which is made last, or nothing there but the person's stop. Asked only of a folder already found safe. There is nothing in it to
    /// lose but the settings.
    /// </summary>
    bool IsUnfinished(string root) => false;

    /// <summary>
    /// Whether the data folder holds something the sharing program does not leave there, where a start or our look at it depends on it.
    /// Only looks; false for what cannot be told just now.
    /// </summary>
    bool BlocksAStart(string root) => false;

    /// <summary>
    /// Deletes the folder and all in it, links as links, retrying a while: the proxy lets go of its files a moment after it stops. A file
    /// that stays does not keep the others, and fails the call. The marker goes last, so a removal cut short leaves either the marker or an
    /// empty folder.
    /// </summary>
    Task RemoveAsync(string root, CancellationToken cancel);

    /// <summary>True when the folder the proxy's folder goes in (<c>ProgramData\SGC Labs</c>) exists now.</summary>
    bool ParentExists(string root);

    /// <summary>
    /// True when that folder is there, others can change it, and every folder above it is as it should be: deleting it is what helps.
    /// </summary>
    bool ParentAloneIsUnsafe(string root);

    /// <summary>
    /// Removes the parent of <paramref name="root"/>, and only when it is empty, so a failed setup or a removal leaves the PC as it was
    /// found. Never a link, or a folder others can change. True when it was removed.
    /// </summary>
    bool RemoveEmptyParent(string root);
}

/// <summary>What a setup asks of the PC beyond services and files.</summary>
public interface IProxyRuntime
{
    /// <summary>Every TCP port something listens on now.</summary>
    IReadOnlyCollection<int> ListeningPorts();

    /// <summary>The port ranges Windows keeps for itself.</summary>
    IReadOnlyList<(int From, int To)> ReservedPorts();

    /// <summary>
    /// Waits until the service's own process answers on its status page; the empty string when it does, otherwise the last problem in a
    /// plain sentence.
    /// </summary>
    Task<string> WaitUpAsync(string service, int port, TimeSpan limit, CancellationToken cancel);

    /// <summary>
    /// Waits until the service's own process reports on its status page that it holds this speed limit, in megabits a second (0 for none).
    /// False when it does not in time: it is not running, holds another, or is a program from before the limit was its own.
    /// </summary>
    Task<bool> ReportsRateAsync(string service, int port, int mbit, TimeSpan limit, CancellationToken cancel);
}

/// <summary>Where the proxy's program comes from.</summary>
public interface ISnowflakeExeSource
{
    /// <summary>The program's bytes, read once from a place only administrators can change; throws when it cannot be used.</summary>
    byte[] Read();
}

/// <summary>A speed limit on one program (<paramref name="ExePath"/>): the most it may send, in bits per second.</summary>
public sealed record SpeedLimit(string ExePath, long BitsPerSecond);

/// <summary>The PC's speed limits (Windows QoS policies made on this PC), by name.</summary>
public interface ISpeedLimits
{
    /// <summary>The limit of this name made on this PC, or null when there is none.</summary>
    SpeedLimit? Find(string name);

    /// <summary>Makes a limit; fails when one of this name exists.</summary>
    void Create(string name, string exePath, long bitsPerSecond);

    /// <summary>Changes the most a limit allows.</summary>
    void SetRate(string name, long bitsPerSecond);

    /// <summary>Removes the limit of this name made on this PC.</summary>
    void Remove(string name);
}

/// <summary>
/// Windows Firewall rules made on this PC, by name, that stop a program sending anything to the home network
/// (<see cref="SnowflakeProxy.HomeNetworkAddresses"/>).
/// </summary>
public interface IHomeNetworkBlocks
{
    /// <summary>The program the rule of this name is for (empty for a rule for every program), or null when there is none.</summary>
    string? Find(string name);

    /// <summary>Makes a rule of this name for this program; fails when one of this name exists.</summary>
    void Create(string name, string exePath);

    /// <summary>Removes every rule of this name.</summary>
    void Remove(string name);
}
