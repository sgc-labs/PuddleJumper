// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using Sgc.Core;
using Sgc.Setup;

namespace PuddleJumper.Setup;

/// <summary>The setup program that Burn starts from Puddle Jumper's setup .exe.</summary>
internal static class Program
{
    /// <summary>
    /// Runs the shared setup window with Puddle Jumper's facts. Not <c>[STAThread]</c>: Burn's thread is not STA,
    /// so the window creates its own.
    /// </summary>
    private static void Main() => SetupApplication.Run(SetupWording.FactsFor(ProcessToken.OfThisProcess(), SignedInAccount.IsAnotherThanThisProcess(), WindowsElevation.AdministratorProtectionOn(), SharingService.Read()));
}
