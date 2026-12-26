// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>
/// Whether this copy may write the person's own choices. One left with administrator rights may not: it could be led to write somewhere
/// else.
/// </summary>
internal static class PersonalWrites
{
    /// <summary>What the person is told instead (<see cref="UnelevatedStart.NoteFor"/>), set once at start; null where it may.</summary>
    internal static string? WhyNot { get; set; }

    internal static bool Allowed => WhyNot is null;
}
