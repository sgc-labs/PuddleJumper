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

        // and with its small print open
        PjAbout openAbout = new(_ => null, Path.GetTempPath(), () => true);
        openAbout.ASmallPrint.IsExpanded = true;
        CheckNothingClipped(openAbout, where + "About, small print open", scale, theme, workWidth, workHeight);
        openAbout.Close();
    }
}
