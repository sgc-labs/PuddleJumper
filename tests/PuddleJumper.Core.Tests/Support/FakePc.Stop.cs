// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>
/// The file that keeps the person's stop, in the fake proxy's data folder. The pinned program (<see cref="ExeBytes"/>) reads it as the real one does:
/// started with the file there, it shows as paused. Any other program shares with the file there, as the programs before it did.
/// </summary>
internal sealed partial class FakePc : IProxyStop, IProxyTotals, IProxyKept
{
    /// <summary>The totals in the data folder, by file name; they go with the folder.</summary>
    public Dictionary<string, byte[]> Totals { get; set; } = [];

    /// <summary>A file another program holds just now, so reading it fails: "settings", "totals", "kept" or "stop".</summary>
    public string? HeldFile { get; set; }

    private static IOException Held() => new("Cannot open it (error 32).", new System.ComponentModel.Win32Exception(32));   // as SafeFs says it

    IReadOnlyDictionary<string, byte[]> IProxyTotals.Read(string root) => HeldFile == "totals" ? throw Held() : FolderRoot == root ? new Dictionary<string, byte[]>(Totals) : [];

    void IProxyTotals.Put(string root, IReadOnlyDictionary<string, byte[]> files)
    {
        Log.Add("totals put");
        if (FailTotalsPut) { throw new IOException("disk full"); }
        Totals = new(files);
    }

    public bool FailTotalsPut { get; set; }

    /// <summary>What a run that makes sharing again keeps beside the folder; null when there is nothing.</summary>
    public byte[]? SavedBeside { get; set; }

    public bool FailSave { get; set; }

    /// <summary>The disk fills up once the file was taken away: it cannot be written again.</summary>
    public bool FailSaveOnceForgotten { get; set; }

    public bool FailForget { get; set; }

    void IProxyKept.Save(string root, byte[] content)
    {
        Log.Add("kept save");
        if (FailSave || (FailSaveOnceForgotten && Log.Contains("kept forget"))) { throw new IOException("disk full"); }
        SavedBeside = content;
    }

    byte[]? IProxyKept.Read(string root) => HeldFile == "kept" ? throw Held() : SavedBeside;

    void IProxyKept.Forget(string root)
    {
        Log.Add("kept forget");
        if (FailForget) { throw new IOException("in use"); }
        if (LeftEmpty) { throw new UnsafePathException("the folder above can be changed by Users"); }
        SavedBeside = null;
    }

    /// <summary>The stop file's content; null when there is none.</summary>
    public byte[]? StopContent { get; set; }

    /// <summary>Making the stop file fails (after the name is taken, as a full disk would).</summary>
    public bool FailStopMake { get; set; }

    /// <summary>When above 0, a program started with the stop file there shows as running for this many questions before it shows as paused.</summary>
    public int StopShowsAfterQueries { get; set; }

    /// <summary>A program started with the stop file there never shows as paused (it is not one that reads the file).</summary>
    public bool StopNeverShows { get; set; }

    /// <summary>The folder's making was cut short, or its program never ran (<see cref="IProxyFiles.IsUnfinished"/>); a new folder is whole.</summary>
    public bool Unfinished { get; set; }

    public bool IsUnfinished(string root) => Unfinished;

    /// <summary>
    /// Something in the data folder keeps the program from starting (<see cref="IProxyFiles.BlocksAStart"/>); a new folder has none.
    /// </summary>
    public bool Blocked { get; set; }

    /// <summary>The program puts it right by itself after the first look.</summary>
    public bool BlockedOnce { get; set; }

    public bool BlocksAStart(string root)
    {
        bool now = Blocked;
        if (BlockedOnce) { Blocked = false; }
        return now;
    }

    /// <summary>A folder has the stop's name, so reading it is refused.</summary>
    public bool StopIsAFolder { get; set; }

    private int _pauseQueriesLeft;

    private bool ReadsStop => StopContent is not null && !StopNeverShows && ProgramInUse is { } running && running.AsSpan().SequenceEqual(ExeBytes);

    /// <summary>What a start leaves the service as: paused when the program in use reads the stop file and it is there.</summary>
    private string StateOnStart()
    {
        if (!ReadsStop) { return "RUNNING"; }
        _pauseQueriesLeft = StopShowsAfterQueries;
        return StopShowsAfterQueries > 0 ? "RUNNING" : "PAUSED";
    }

    byte[]? IProxyStop.Read(string root) => HeldFile == "stop" ? throw Held()
        : StopIsAFolder ? throw new IOException("Cannot open it (error 5).", new System.ComponentModel.Win32Exception(5)) : StopContent;

    /// <summary>A stop somebody makes between the look for one and the making: the name is taken, by this.</summary>
    public byte[]? StopMadeMeanwhile { get; set; }

    /// <summary>The stop cannot be cut to nothing.</summary>
    public bool FailEndReset { get; set; }

    void IProxyStop.HoldForReset(string root)
    {
        Log.Add("stop hold");
        if (ServiceState is not (null or "STOPPED")) { throw new InvalidOperationException("The word is written only while the service is stopped."); }
        StopContent = ProxyStop.SettingsReset;
    }

    void IProxyStop.EndReset(string root)
    {
        Log.Add("stop end");
        if (FailEndReset) { throw new IOException("in use"); }
        if (ProxyStop.IsSettingsReset(StopContent)) { StopContent = []; }
    }

    void IProxyStop.Make(string root, byte[] content)
    {
        Log.Add("stop make");
        if (StopMadeMeanwhile is { } theirs) { (StopContent, StopMadeMeanwhile) = (theirs, null); }
        if (StopContent is not null) { throw new IOException("already there"); }
        StopContent = FailStopMake ? [] : content;
        if (FailStopMake) { throw new IOException("disk full"); }
    }

    void IProxyStop.Delete(string root)
    {
        Log.Add("stop delete");
        StopContent = null;
    }
}
