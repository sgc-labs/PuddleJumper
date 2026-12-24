// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;

namespace PuddleJumper.App;

/// <summary>
/// A choice in Settings that is the person's own: saved without permission, before anything Windows asks about, and put back when that save
/// does not go through.
/// </summary>
internal abstract class OwnChoice(string name)
{
    /// <summary>The choice as a sentence names it: "Windows would not save the theme choice."</summary>
    internal string Name { get; } = name;

    /// <summary>Whether what the window shows differs from what is saved.</summary>
    internal abstract bool Changed { get; }

    /// <summary>Whether this save wrote it and it was not put back.</summary>
    internal abstract bool StaysSaved { get; }

    /// <summary>Writes what the window shows; false when Windows refused.</summary>
    internal abstract bool Save();

    /// <summary>
    /// Writes back what was saved before; the window keeps the unsaved choice, as it does other edits. False when Windows refused, and then
    /// it stays as saved.
    /// </summary>
    internal abstract bool PutBack();

    /// <summary>Said when Windows refuses to write a choice.</summary>
    internal static string Refused(string name) => $"Windows would not save the {name} choice.";

    /// <summary>What to say when a save did not go through and Windows would not put the choices named back; null for none.</summary>
    internal static string? OnlySaved(IReadOnlyList<string> names) => names.Count switch
    {
        0 => null,
        1 => $"Only the {names[0]} choice was saved.",
        _ => $"Only the {string.Join(", ", names.Take(names.Count - 1))} and {names[^1]} choices were saved.",
    };

    /// <summary>Puts each of these back; what to say about any that Windows would not, or null.</summary>
    internal static string? PutBack(IEnumerable<OwnChoice> written) => OnlySaved([.. written.Where(o => !o.PutBack()).Select(o => o.Name)]);
}

/// <summary>An <see cref="OwnChoice"/> with its value.</summary>
/// <param name="name">What a sentence calls it.</param>
/// <param name="saved">The value as saved when the window opened.</param>
/// <param name="shown">The value the window shows now.</param>
/// <param name="write">Saves a value; throws what the registry throws when Windows refuses.</param>
internal sealed class OwnChoice<T>(string name, T saved, Func<T> shown, Action<T> write) : OwnChoice(name) where T : struct
{
    private T _saved = saved;
    private T? _before;

    internal override bool Changed => !EqualityComparer<T>.Default.Equals(shown(), _saved);

    internal override bool StaysSaved => _before is not null;

    internal override bool Save()
    {
        (T was, T now) = (_saved, shown());
        _before = null;
        if (!TryWrite(now)) { return false; }
        (_saved, _before) = (now, was);
        return true;
    }

    internal override bool PutBack()
    {
        if (_before is not { } was) { return true; }
        if (!TryWrite(was)) { return false; }
        (_saved, _before) = (was, null);
        return true;
    }

    private bool TryWrite(T value)
    {
        try { write(value); }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException or ArgumentException or InvalidOperationException) { return false; }
        return true;
    }
}
