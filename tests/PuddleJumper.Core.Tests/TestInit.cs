// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using System.Runtime.CompilerServices;
using Sgc.Core;

namespace PuddleJumper.Core.Tests;

/// <summary>Before any test: the library's sentences name the app they are in, and its speed limit, as the program's Main sets them.</summary>
internal static class TestInit
{
    [ModuleInitializer]
    internal static void Init() => LibraryNames.Give();
}
