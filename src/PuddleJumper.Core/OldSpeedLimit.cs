// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core;

/// <summary>
/// The Windows speed limit (a QoS policy) that earlier versions made for the sharing program, which now holds its limit itself
/// (<see cref="SnowflakeSettings.RateMbit"/>). One still there is moved over in a run Windows has approved: the number is written in the
/// settings, the program must report that very limit, and only then is this one taken away. Until then both apply and the lower wins. A
/// limit of the name for another program is never ours: it is not counted, changed or removed.
/// </summary>
/// <param name="limits">Null where there are none.</param>
/// <param name="home">Whether this is Windows Home, which keeps such a limit and never applies it; by default Windows is asked.</param>
internal sealed class OldSpeedLimit(ISpeedLimits? limits, string service, string root, Func<bool>? home = null)
{
    /// <summary>For the program to report a limit it has just been given.</summary>
    public static readonly TimeSpan ReportLimit = TimeSpan.FromSeconds(15);

    private readonly string _name = SnowflakeProxy.SpeedLimitName(service), _exe = Path.Join(root, SnowflakeLayout.ExeName);

    /// <remarks>Throws what <see cref="WindowsSpeedLimits.IsLookupFailure"/> knows when Windows does not say.</remarks>
    public SpeedLimit? Find() => limits?.Find(_name) is { } limit && string.Equals(limit.ExePath, _exe, StringComparison.OrdinalIgnoreCase) ? limit : null;

    /// <summary>False when Windows does not say whether there is one.</summary>
    public bool TryFind(out SpeedLimit? ours)
    {
        try { ours = Find(); return true; }
        catch (Exception e) when (WindowsSpeedLimits.IsLookupFailure(e)) { ours = null; return false; }
    }

    /// <summary>0, none, on Windows Home, where it never did anything.</summary>
    public int Counts(SpeedLimit? ours) => ours is null || (home ?? WindowsEdition.ThisPcIsHome)() ? 0 : Mbit(ours.BitsPerSecond);

    /// <summary>Rounded up, so the least there is is 1 and never 0, which means none.</summary>
    public static int Mbit(long bitsPerSecond) => bitsPerSecond <= 0 ? 0 : (int)Math.Min(SnowflakeProxy.MaxMbit, ((bitsPerSecond - 1) / 1_000_000) + 1);

    /// <summary>0 is none.</summary>
    public static int Lower(int one, int other) => one == 0 ? other : other == 0 ? one : Math.Min(one, other);

    /// <summary>Nothing is done when there is none.</summary>
    public void Remove()
    {
        if (Find() is not null) { limits!.Remove(_name); }
    }

    /// <summary>It must be there.</summary>
    public void Set(int mbit) => limits!.SetRate(_name, mbit * 1_000_000L);

    /// <summary>Makes ours again, or gives it its old number back. Another program's of the name is left alone.</summary>
    public void PutBack(SpeedLimit was)
    {
        if (limits!.Find(_name) is null) { limits.Create(_name, _exe, was.BitsPerSecond); }
        else if (Find() is { } now && now.BitsPerSecond != was.BitsPerSecond) { limits.SetRate(_name, was.BitsPerSecond); }
    }
}
