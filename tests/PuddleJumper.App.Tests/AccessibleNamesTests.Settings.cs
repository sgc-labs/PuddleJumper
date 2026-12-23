// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using PjSettings = PuddleJumper.App.SettingsWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class AccessibleNamesTests
{
    private static PjSettings Settings(Action<PjSettings>? more = null)
    {
        PjSettings w = new(Now, 0);
        more?.Invoke(w);
        return w;
    }

    private static IEnumerable<(string Name, Func<Window> Make)> SettingsWindows()
    {
        yield return ("settings", () => Settings());
        yield return ("settings, with the app removal", () => Settings(w => w.UninstallPlan = new AppUninstallPlan(UninstallKind.Package, null)));
        yield return ("settings, the app replaced while open", () => Settings(w =>
        {
            w.UninstallPlan = new AppUninstallPlan(UninstallKind.Package, null);
            _ = SettingsScenes.Answer(w, replaced: true);
        }));
        yield return ("settings, every note open", () => Settings(w =>
        {
            foreach (System.Windows.Controls.Primitives.ToggleButton glyph in Looks.Walk(w).OfType<System.Windows.Controls.Primitives.ToggleButton>()) { glyph.IsChecked = true; }
        }));
        yield return ("settings, metered connection not known", () => Settings(w => w.ShowCost(ConnectionCost.Unknown)));
        yield return ("settings, with a problem", () => Settings(w => w.Say(SettingsScenes.ProblemSaid, isProblem: true)));
        yield return ("settings, with a note", () => Settings(w => w.Say(PjSettings.PermissionNotGiven, isProblem: false)));
    }
}
