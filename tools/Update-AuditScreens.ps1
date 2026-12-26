# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
#Requires -Version 7
<#
.SYNOPSIS
Draws Puddle Jumper's windows again for the independent audit, into docs/audit/screenshots/rendered/ (git-ignored).

.DESCRIPTION
Runs the design tests (PuddleJumper.App.Tests.Design), the main window's text sizes and Settings at its smallest on the Release build with
PJ_DESIGN_OUT set, so every picture they draw is written as a PNG: the real windows and the real tray menu in light, dark and
high contrast, each at 100% and again at 150% scaling (-150), some at 225% text (-225), and the controls (components-*).
The setup window's Options, Remove, installed and updated screens (setup-options-*, setup-remove-*, setup-installed-*, setup-updated-*) come from
these tests too. Then draws its other screens (setup-*) from its .NET Framework 4.8 build with Puddle Jumper's words, by the shared library's
Sgc.Setup.Net48Run. A window with the family's title bar is drawn with it, as the app shows it.
A window is drawn no taller than the usable height of a 1366x768 laptop screen (720 pixels at 100%; the -150 picture is the same window drawn larger), as Windows would hold it there, with every scroll area at its top;
a window that scrolls there is drawn again scrolled to its end (-bottom). No picture is drawn from a stand-in copy of a window. Then writes rendered/INDEX.md, saying which is which, and nothing more, and moves the confirmations' wording the design tests wrote (confirm.md) beside the pictures, in docs/audit/screenshots/, where the audit's chosen set (docs/audit/layouts.json) takes it. lib/sgc-shared/tools/Invoke-AgyAudit.ps1
-Release runs this first, so a release audit never sees old pictures. Pictures made by hand or in a virtual machine (the
installer) stay in docs/audit/screenshots/ itself and are not touched. Exit code: 0 done, 1 the tests failed or drew nothing.
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$out = Join-Path $repo 'docs/audit/screenshots/rendered'
$dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft/dotnet/dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }

if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }
New-Item -ItemType Directory -Force -Path $out | Out-Null
$env:PJ_DESIGN_OUT = $out
try {
    & $dotnet test (Join-Path $repo 'tests/PuddleJumper.App.Tests') -c Release --filter 'FullyQualifiedName~PuddleJumper.App.Tests.Design.|FullyQualifiedName~MainWindowTextSizeTests.TheWindowDrawnAt225And100InThreeThemes|FullyQualifiedName~SettingsWindowSmallestSizeTests.ThePicturesAtItsSmallestAt225PercentAreDrawn' --nologo -v q
    $code = $LASTEXITCODE
} finally { Remove-Item Env:\PJ_DESIGN_OUT -ErrorAction SilentlyContinue }
if ($code -eq 0) {
    # the setup window, from its .NET Framework 4.8 build (the one the setup program ships) with Puddle Jumper's words, by the library's Sgc.Setup.Net48Run
    $runner = Join-Path $repo 'lib/sgc-shared/tests/Sgc.Setup.Net48Run'
    & $dotnet build (Join-Path $runner 'Sgc.Setup.Net48Run.csproj') -c Release --nologo -v q
    if ($LASTEXITCODE -eq 0) { & $dotnet build (Join-Path $repo 'src/PuddleJumper.Setup/PuddleJumper.Setup.csproj') -c Release -f net48 --nologo -v q }
    if ($LASTEXITCODE -eq 0) {
        & (Join-Path $runner 'bin/Release/net48/Sgc.Setup.Net48Run.exe') --app (Join-Path $repo 'src/PuddleJumper.Setup/bin/Release/net48/win-x64/PuddleJumper.Setup.exe') `
            'PuddleJumper.Setup.SetupWording' --out $out
    }
    $code = $LASTEXITCODE
}
$pictures = @(Get-ChildItem -LiteralPath $out -Filter '*.png' -File | Sort-Object Name)
if ($code -ne 0 -or $pictures.Count -eq 0) { Write-Host "The design tests or the setup window's 4.8 run failed (exit $code) or drew nothing ($($pictures.Count) pictures)."; exit 1 }

$controls = @($pictures | Where-Object { $_.Name -like 'components-*' })
$windows = @($pictures | Where-Object { $_.Name -notlike 'components-*' })
$index = @(
    '# Rendered pictures', '',
    'Drawn by the design tests (PuddleJumper.App.Tests.Design, the main window''s text sizes and Settings at its smallest) from the real windows and the real tray menu. The setup window''s Options, Remove, installed and updated screens (setup-options-*, setup-remove-*, setup-installed-*, setup-updated-*) are drawn by these tests, its other screens (setup-*) from its .NET Framework 4.8 build, the one the setup program ships. A window with the family''s title bar is drawn with it. The name says the window, the state and the colour set. A name ending in -150 is drawn at 150% scaling, any other at 100%. A name with -225 is at 225% text size. Every window is drawn no taller than the usable height of a 1366x768 laptop screen (720 pixels at 100%) with its scroll areas at the top, as Windows holds it there; a sheet of several windows holds each one so. A name with -bottom is a window that scrolls there, drawn scrolled to its end. A name with -open has Learn more open. High contrast is drawn with a stand-in for Windows'' "High contrast black" theme.', '',
    '## The real windows and tray menu', '',
    ($windows | ForEach-Object { "- $($_.Name)" }), '',
    '## The controls', '',
    ($controls | ForEach-Object { "- $($_.Name)" })
)
Set-Content -LiteralPath (Join-Path $out 'INDEX.md') -Value $index -Encoding utf8NoBOM
# the confirmations' wording, beside the pictures: the audit's chosen set shows most confirmations by their words (sgc-shared#214)
Move-Item -LiteralPath (Join-Path $out 'confirm.md') -Destination (Join-Path $repo 'docs/audit/screenshots/confirm.md') -Force
Write-Host "Drew $($pictures.Count) pictures ($($controls.Count) of the controls, the rest of the real windows) into $out"
exit 0
