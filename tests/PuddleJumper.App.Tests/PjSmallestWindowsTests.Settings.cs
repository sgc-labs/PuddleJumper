// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PuddleJumper.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using Xunit.Abstractions;

namespace PuddleJumper.App.Tests;

public sealed partial class PjSmallestWindowsTests
{
    [Theory]
    [MemberData(nameof(Sizes))]
    public void SettingsKeepsFourLinesOfChoicesInViewAtItsSmallestWithAnErrorShowing(int percent) => Sta.Run(() =>
    {
        using IDisposable size = TextScale.Force(percent);
        // the smallest screen the family designs for: 1366 by 768 less its taskbar, at 150% scaling, or at 100% for a person who has made the text bigger
        double height = percent > 100 ? 720 : 480;
        using IDisposable screen = ScrollAccess.UseWorkArea(_ => new Rect(-30001, -30001, 1366, height));
        foreach (BrandMode mode in PjLooks.All)
        {
            using IDisposable look = PjLooks.Force(mode);
            foreach ((bool problem, bool said) in Cases)
            {
                SettingsWindow w = new(new SnowflakeSettings(10, 12345, 0, 1, true, true), 0, signIn: null);
                w.UninstallPlan = new AppUninstallPlan(UninstallKind.InstalledAppsPage, null);
                PjLooks.Dress(w, mode);
                Looks.ShowOutOfSight(w);
                if (problem)
                {
                    _ = w.APeople.Focus();
                    w.APeople.Text = "500";
                    _ = w.AClose.Focus();
                }
                if (said) { w.Say(SettingsScenes.ProblemSaid, isProblem: true); }
                w.UpdateLayout();
                Looks.Settle(w);
                double wanted = 4 * BodyLine(w);
                CheckBody(w, w.AScroll, [w.AClose, w.ASave], wanted, $"settings, {percent}%, {mode}, error {problem}, message {said}", atMost: height);
                w.Close();
            }
        }
    });
}
