// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.App;

/// <summary>
/// Opens the pages a window's buttons and links ask for. Windows can take ten seconds to answer (<c>UnelevatedShell.Wait</c>), so it is
/// asked off the window's thread, and a page that is still opening is not asked for again. Used on the window's thread.
/// </summary>
internal sealed class PageOpener
{
    private readonly HashSet<string> _opening = new(StringComparer.Ordinal);

    /// <summary>Runs what asks Windows, off the window's thread.</summary>
    internal Func<Func<bool>, Task<bool>> Away { get; set; } = TestAway ?? OnAnotherThread;

    internal static Func<Func<bool>, Task<bool>>? TestAway { get; set; }

    internal static Task<bool> OnAnotherThread(Func<bool> opens) => Task.Run(opens);

    /// <summary>
    /// Whether it opened, or null for a press while the same page is still opening. By the time this answers, the window may be closed or
    /// may say something else.
    /// </summary>
    /// <param name="page">Its address.</param>
    /// <param name="opens">Asks Windows, and says whether it opened.</param>
    internal async Task<bool?> OpenAsync(string page, Func<bool> opens)
    {
        if (!_opening.Add(page)) { return null; }
        try { return await Away(opens); }
        finally { _ = _opening.Remove(page); }
    }
}
