// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
namespace PuddleJumper.Core.Tests;

/// <summary>The fake service's key for the hourly numbers.</summary>
internal sealed partial class FakePc : ISharedNumbersKey
{
    /// <summary>Making the key fails.</summary>
    public bool NumbersKeyFails { get; set; }

    public bool Make(string service)
    {
        Log.Add("numbers key");
        bool made = !NumbersKeyFails && ServiceState is not null;
        HasNumbersKey |= made;
        return made;
    }

    public bool HasNumbersKey { get; set; }

    public bool IsThere(string service) => HasNumbersKey;
}
