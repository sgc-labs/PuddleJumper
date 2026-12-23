// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class AccessibleNamesTests
{
    private static IEnumerable<(string Name, Func<Window> Make)> AboutWindows()
    {
        yield return ("about", () => new PjAbout(_ => null, Path.GetTempPath(), () => true));
        yield return ("about, with a problem", () =>
        {
            PjAbout w = new(_ => throw new System.ComponentModel.Win32Exception("no"), Path.GetTempPath(), () => true);
            w.OnSource(w, new RoutedEventArgs());
            return w;
        });
    }
}
