// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using PjConnections = PuddleJumper.App.ConnectionsWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class AccessibleNamesTests
{
    private static IEnumerable<(string Name, Func<Window> Make)> ConnectionsWindows()
    {
        yield return ("connections, nothing to show", () => ConnectionsScenes.With(null));
        yield return ("connections, today and this month", () => ConnectionsScenes.With(Reading(ProxyState.Running, people: 3)));
        yield return ("connections, everything", () =>
        {
            PjConnections w = ConnectionsScenes.With(ConnectionsScenes.Full);
            w.APast.IsExpanded = true;
            w.APastCopy.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));   // and what it says when it has copied
            return w;
        });
    }
}
