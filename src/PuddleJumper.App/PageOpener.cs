// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>
/// Opens the pages of a window's buttons and links. Windows can take ten seconds to answer (<c>UnelevatedShell.Wait</c>), so it is asked
/// off the window's thread. Used on the window's thread.
/// </summary>
internal sealed class PageOpener
{
    private readonly HashSet<string> _opening = new(StringComparer.Ordinal);

    internal Func<Func<bool>, Task<bool>> Away { get; set; } = TestAway ?? OnAnotherThread;

    internal static Func<Func<bool>, Task<bool>>? TestAway { get; set; }

    internal static Task<bool> OnAnotherThread(Func<bool> opens) => Task.Run(opens);

    /// <summary>
    /// Null for a press while the same page is still opening. By the time this answers, the window may be closed or say something else.
    /// </summary>
    internal async Task<bool?> OpenAsync(string page, Func<bool> opens)
    {
        if (!_opening.Add(page)) { return null; }
        try { return await Away(opens); }
        finally { _ = _opening.Remove(page); }
    }
}
