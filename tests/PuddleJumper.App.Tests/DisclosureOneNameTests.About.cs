// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using PuddleJumper.Core;
using Sgc.Shell;
using PjAbout = PuddleJumper.App.AboutWindow;

namespace PuddleJumper.App.Tests;

public sealed partial class DisclosureOneNameTests
{
    [Fact]
    public void LicenceAndLegalInAboutIsOneButton() => Sta.Run(() =>
    {
        PjAbout w = new(_ => null, Path.GetTempPath(), () => true);
        ShowAndOpenAndClose(w, w.ASmallPrint, "Licence and legal", w.ALicence, w.ASource, w.ANotices);
    });
}
