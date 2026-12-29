// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App;

/// <summary>
/// The one notice the main window's strip shows: the first of <see cref="NoticeRules.Pick"/> that is true now. It follows the update by
/// itself and is told each state the window shows.
/// </summary>
internal sealed class MainNotice : INotice, IDisposable
{
    private readonly ReleaseNews _news;
    private readonly UpdateNotice _update;
    private readonly Action<NoticeAction> _does;
    private SnowflakeSummary _summary = SnowflakeSummary.Looking;
    private StripNotice? _shown;
    private bool _earlierProgram, _updatingSharing;

    /// <summary>Starts following the app's update.</summary>
    /// <param name="news">The app's news: the update, and whether this is the first start after one.</param>
    /// <param name="openPage">Opens the download page. False when it did not open.</param>
    /// <param name="does">Does what a link asks for that is not the update's own.</param>
    internal MainNotice(ReleaseNews news, Func<Task<bool>> openPage, Action<NoticeAction> does)
    {
        ArgumentNullException.ThrowIfNull(news);
        ArgumentNullException.ThrowIfNull(does);
        (_news, _does) = (news, does);
        _update = new UpdateNotice(news.Update, openPage);
        _update.Changed += OnUpdateChanged;
        Look();   // one found before the window was made is on show from the start
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <inheritdoc />
    public NoticeWords? Words { get; private set; }

    /// <summary>What there is to say of a new version while the strip does not say it, for Learn more; empty otherwise.</summary>
    internal string Waiting { get; private set; } = string.Empty;

    /// <summary>Whether the note after an update is the one on show.</summary>
    internal bool IsUpdatedNote => _shown?.Second?.Does == NoticeAction.Hide;

    /// <summary>Whether a link on show does this.</summary>
    internal bool Offers(NoticeAction action) => _shown?.First?.Does == action || _shown?.Second?.Does == action;

    /// <summary>The state the window shows now, and whether sharing runs with an earlier version's program.</summary>
    internal void Follow(SnowflakeSummary summary, bool earlierProgram)
    {
        (_summary, _earlierProgram) = (summary, earlierProgram);
        Look();
    }

    /// <summary>While the run that replaces that program goes, nothing is said of it.</summary>
    internal void WhileUpdatingSharing(bool updating)
    {
        _updatingSharing = updating;
        Look();
    }

    /// <summary>Looks again at what there is to say.</summary>
    internal void Look()
    {
        StripNotice? updated = _news.UpdatedNoteWanted && _news.Updated is { } now ? NoticeRules.Updated(now, added: _news.Added is not null) : null;
        WindowNotices all = NoticeRules.Pick(_summary, NoticeRules.Update(_update.Words), updated, _earlierProgram && !_updatingSharing);
        (_shown, Waiting) = (all.Notice, all.Waiting);
        NoticeWords? words = _shown is null ? null : new(_shown.Text, Link(_shown.First), Link(_shown.Second))
        {
            News = _shown.News,
            Again = _shown.Again,
            Progress = _shown.Progress,
            CanWait = _shown.CanWait,
        };
        if (words == Words) { return; }
        Words = words;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Press(NoticeLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        NoticeButton? pressed = link == Words?.First ? _shown?.First : link == Words?.Second ? _shown?.Second : null;
        switch (pressed?.Does)
        {
            case null or NoticeAction.None: return;   // no longer offered
            case NoticeAction.UpdateFirst when _update.Words?.First is { } first: _update.Press(first); return;
            case NoticeAction.UpdateSecond when _update.Words?.Second is { } second: _update.Press(second); return;
            case { } other: _does(other); return;
        }
    }

    /// <summary>Stops following; a download goes on without it.</summary>
    public void Dispose()
    {
        _update.Changed -= OnUpdateChanged;
        _update.Dispose();
    }

    private static NoticeLink? Link(NoticeButton? button) => button is null ? null : new(button.Label, button.About, button.Help) { Outside = button.Outside };

    private void OnUpdateChanged(object? sender, EventArgs e) => Look();
}
