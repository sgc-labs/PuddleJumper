// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.Core;
using Sgc.Core;

namespace PuddleJumper.App.Tests;

/// <summary>The app's update of itself among the window's other notices: the library's <see cref="UpdateNotice"/> at each of its steps, through <see cref="NoticeRules"/>.</summary>
public sealed class UpdateStepsTests
{
    private static readonly StripNotice Note = NoticeRules.Updated(ReleaseVersion.TryParse("0.9.0", out ReleaseVersion? running) ? running! : throw new InvalidOperationException(), added: true);

    /// <summary>A state with nothing to put right, one with a fix, and one that is a problem.</summary>
    private static readonly SnowflakeSummary Well = SnowflakeSummary.Stopped(null), Blocked = SnowflakeSummary.ProgramBlocked, Problem = SnowflakeSummary.NotStaying;

    [Fact]
    public void EveryStepSaysTheLibrarysWordsAndOnlyAnOfferWaits() => Sta.Run(() =>
    {
        foreach (UpdateStep step in Enum.GetValues<UpdateStep>())
        {
            using UpdateStandIn update = PjUpdates.StandIn();
            update.GoTo(step);
            using UpdateNotice notice = new(update.Update, () => Task.FromResult(true));
            NoticeWords? words = notice.Words;
            StripNotice? strip = NoticeRules.Update(words);
            Assert.Equal(step == UpdateStep.None, strip is null);
            if (words is null || strip is null)
            {
                Assert.Equal(Note, NoticeRules.Pick(Well, strip, Note).Notice);
                continue;
            }
            Assert.Equal((words.Text, words.News, words.Progress, words.CanWait), (strip.Text, strip.News, strip.Progress, strip.CanWait));
            Assert.Equal((words.First?.Label, words.First?.About, words.First?.Help), (strip.First?.Label, strip.First?.About, strip.First?.Help));
            Assert.Equal((words.Second?.Label, words.Second?.About, words.Second?.Help), (strip.Second?.Label, strip.Second?.About, strip.Second?.Help));
            bool offer = step is UpdateStep.Found or UpdateStep.PageOnly;
            Assert.Equal(offer, strip.CanWait);
            Assert.Equal(strip, NoticeRules.Pick(Well, strip, Note).Notice);   // before the note of the last update
            foreach (SnowflakeSummary wrong in new[] { Blocked, Problem })     // one the person started is told all the same; an offer goes to Learn more
            {
                WindowNotices said = NoticeRules.Pick(wrong, strip, Note);
                Assert.Equal((offer ? null : strip, offer ? strip.Text : string.Empty), (said.Notice, said.Waiting));
            }
        }
    });

    /// <summary>A press goes back to the library by the link it stands for, so what it does is decided there.</summary>
    [Fact]
    public void ThePressesAreTheLibrarysLinks() => Sta.Run(() =>
    {
        using UpdateStandIn update = PjUpdates.StandIn();
        update.GoTo(UpdateStep.Found);
        using UpdateNotice notice = new(update.Update, () => Task.FromResult(true));
        PjUpdates.Settle();
        Assert.Equal(NoticeAction.UpdateFirst, NoticeRules.Update(notice.Words)!.First!.Does);
        notice.Press(notice.Words!.First!);
        Assert.True(Sta.Until(() => update.Update.Step == UpdateStep.Downloading));
        PjUpdates.Settle();
        StripNotice down = NoticeRules.Update(notice.Words)!;
        Assert.Equal((null, NoticeAction.UpdateSecond), (down.First, down.Second!.Does));
        notice.Press(notice.Words!.Second!);
        Assert.True(Sta.Until(() => update.Update.Step != UpdateStep.Downloading));
    });
}
