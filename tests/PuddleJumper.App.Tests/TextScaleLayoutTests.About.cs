// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class TextScaleLayoutTests
{
    private static void CheckAbout(string where, double scale, BrandMode theme, double workWidth, double workHeight)
    {
        PjAbout about = new(_ => null, Path.GetTempPath(), () => true);
        CheckNothingClipped(about, where + "About", scale, theme, workWidth, workHeight);
        about.Close();

        foreach (bool answers in (ReadOnlySpan<bool>)[true, false])   // one part is open at a time
        {
            PjAbout openAbout = new(_ => null, Path.GetTempPath(), () => true);
            openAbout.ShowChanges(WhatsNewTests.SampleEntry);
            openAbout.AddAnswers(SafetyAnswers.For(canApprove: true, stopLasts: false));   // the longest answers
            (answers ? openAbout.ASafe : openAbout.ANews).IsChecked = true;
            CheckNothingClipped(openAbout, where + (answers ? "About, the answers open" : "About, What's new open"), scale, theme, workWidth, workHeight);
            openAbout.Close();
        }

        CheckAboutsUpdate("downloading", update => update.GoTo(UpdateStep.Downloading), w => w.ACancel);
        CheckAboutsUpdate("failed", update => update.GoTo(UpdateStep.FailedCheck), w => w.AGetNew);
        CheckAboutsUpdate("not started", update => update.GoTo(UpdateStep.NotStarted), w => w.AGetNew);
        CheckAboutsUpdate("installed meanwhile", update => update.Installed = "0.9.1", w => w.AOpenNew);
        CheckAboutsUpdate("could not check", update => update.Newest = null, w => w.AOpenPage);

        void CheckAboutsUpdate(string what, Action<UpdateStandIn> to, Func<PjAbout, Button> shown)
        {
            using UpdateStandIn update = PjUpdates.StandIn();
            to(update);
            PjAbout w = new(_ => null, Path.GetTempPath(), () => true, new ReleaseNews(update.Update));
            if (update.Update.Step == UpdateStep.None)
            {
                Task check = w.CheckNewAsync();
                Assert.True(Sta.Until(() => check.IsCompleted));
            }
            Assert.Equal((Visibility.Visible, Visibility.Visible), (shown(w).Visibility, w.ANewRow.Visibility));
            CheckNothingClipped(w, where + "About, " + what, scale, theme, workWidth, workHeight);
            w.Close();
        }
    }
}
