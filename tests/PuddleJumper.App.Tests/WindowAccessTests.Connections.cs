// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PuddleJumper.Core;
using Sgc.Core;
using Sgc.Shell;
using Sgc.Shell.Design;
using PjConnections = PuddleJumper.App.ConnectionsWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class WindowAccessTests
{
    [Fact]
    public void TheTilesInConnectionsReadFigureFirst() => Sta.Run(() =>
    {
        PjConnections w = ConnectionsScenes.With(ConnectionsScenes.Full);
        Assert.Equal("8 connections today, 1.2 GB data used", Peer(w.AToday).GetName());   // 5 ended and the 3 connected now
        Assert.Matches("^44 connections this month, from [^,]+, 4.6 GB data used$", Peer(w.ASince).GetName());   // a reader is told the day too
        w.Close();
    });

    [Fact]
    public void EnterAndEscBothCloseConnections() => Sta.Run(() =>
    {
        foreach (char key in new[] { Looks.Enter, Looks.Esc })
        {
            Assert.True(Looks.DialogEndedByKey(ConnectionsScenes.With(ConnectionsScenes.Full), key));
        }
    });
}
