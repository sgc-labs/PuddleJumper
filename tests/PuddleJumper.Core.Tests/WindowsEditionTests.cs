// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>Which EditionID names Windows Home, where a speed limit is kept but never applied (issue #93).</summary>
public sealed class WindowsEditionTests
{
    [Theory]
    [InlineData("Core", true)]
    [InlineData("CoreN", true)]
    [InlineData("CoreSingleLanguage", true)]
    [InlineData("CoreCountrySpecific", true)]
    [InlineData("Professional", false)]
    [InlineData("ProfessionalN", false)]
    [InlineData("Enterprise", false)]
    [InlineData("EnterpriseS", false)]
    [InlineData("Education", false)]
    [InlineData("ServerStandard", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void HomeIsEveryEditionWhoseNameStartsWithCore(string? editionId, bool home) => Assert.Equal(home, WindowsEdition.IsHome(editionId));
}
