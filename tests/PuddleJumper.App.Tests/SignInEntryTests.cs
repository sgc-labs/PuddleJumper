// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
using PuddleJumper.App;

namespace PuddleJumper.App.Tests;

/// <summary>
/// Only the installed copy owns the sign-in entry (#68): a build, a test run or a copy in Downloads neither offers the choice nor points the entry
/// at itself. Pure: no test here reads or writes the real Run key.
/// </summary>
public sealed class SignInEntryTests
{
    private const string ProgramFiles = @"C:\Program Files";

    [Theory]
    [InlineData(@"C:\Program Files\PuddleJumper\current\PuddleJumper.App.exe")]
    [InlineData(@"c:\program files\puddlejumper\CURRENT\puddlejumper.app.exe")]   // Windows' paths ignore capitals
    [InlineData(@"C:\Program Files\PuddleJumper\current\..\current\PuddleJumper.App.exe")]
    public void TheInstalledProgramOwnsIt(string exe) => Assert.True(SignInEntry.Owns(exe, ProgramFiles));

    [Theory]
    [InlineData(@"D:\Downloads\PuddleJumper.App.exe")]   // a copy someone unzipped
    [InlineData(@"C:\src\PuddleJumper\.publish-check\out\PuddleJumper.App.exe")]   // the check's published copy, deleted afterwards
    [InlineData(@"C:\src\PuddleJumper\src\PuddleJumper.App\bin\Release\net11.0-windows\PuddleJumper.App.exe")]   // the check's smoke run (sgc-shared#35)
    [InlineData(@"C:\src\PuddleJumper\src\PuddleJumper.App\bin\Debug\net11.0-windows\PuddleJumper.App.exe")]   // a Debug build
    [InlineData(@"C:\Program Files\dotnet\dotnet.exe")]   // run through dotnet.exe: that is the process's program
    [InlineData(@"C:\Program Files\PuddleJumper\Puddle Jumper.exe")]   // the 0.8.0 beta's starter, not the app
    [InlineData(@"C:\Program Files\PuddleJumper\current\Other.exe")]
    [InlineData(@"C:\Program Files\PuddleJumper\PuddleJumper.App.exe")]   // the install folder, but not current
    [InlineData(@"C:\Program Files\PuddleJumper\current\sub\PuddleJumper.App.exe")]
    [InlineData(@"C:\Program Files (x86)\PuddleJumper\current\PuddleJumper.App.exe")]
    [InlineData(@"D:\Program Files\PuddleJumper\current\PuddleJumper.App.exe")]
    [InlineData(@"PuddleJumper\current\PuddleJumper.App.exe")]   // not a full path
    [InlineData(@"\\server\share\PuddleJumper\current\PuddleJumper.App.exe")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void AnyOtherCopyDoesNot(string? exe) => Assert.False(SignInEntry.Owns(exe, ProgramFiles));

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData(@"Program Files")]   // not a full path
    public void WithNoProgramFilesFolderNoCopyOwnsIt(string? programFiles) =>
        Assert.False(SignInEntry.Owns(@"C:\Program Files\PuddleJumper\current\PuddleJumper.App.exe", programFiles));

    [Fact]
    public void ABadPathIsNotAnErrorButAPlainNo() =>
        Assert.False(SignInEntry.Owns("C:\\Program Files\\Puddle\0Jumper\\current\\PuddleJumper.App.exe", ProgramFiles));
}
