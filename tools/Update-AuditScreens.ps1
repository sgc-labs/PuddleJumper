# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
#Requires -Version 7
<#
.SYNOPSIS
Draws Puddle Jumper's windows again for the independent audit, into docs/audit/screenshots/rendered/ (git-ignored).

.DESCRIPTION
Runs the design tests (PuddleJumper.App.Tests.Design) and the main window's smallest-size pictures on the Release build with
PJ_DESIGN_OUT set, so every picture they draw is written as a PNG: the real windows and the real tray menu in light, dark and
high contrast, each at 100% and again at 150% scaling (-150), some at 225% text (-225), and the controls (components-*).
No picture is drawn from a stand-in copy of a window (#121). Then writes rendered/INDEX.md, saying which is which, and nothing more. lib/sgc-shared/tools/Invoke-AgyAudit.ps1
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
    & $dotnet test (Join-Path $repo 'tests/PuddleJumper.App.Tests') -c Release --filter 'FullyQualifiedName~PuddleJumper.App.Tests.Design.|FullyQualifiedName~MainWindowSmallestSizeTests.ThePicturesAtItsSmallest' --nologo -v q
    $code = $LASTEXITCODE
} finally { Remove-Item Env:\PJ_DESIGN_OUT -ErrorAction SilentlyContinue }
$pictures = @(Get-ChildItem -LiteralPath $out -Filter '*.png' -File | Sort-Object Name)
if ($code -ne 0 -or $pictures.Count -eq 0) { Write-Host "The design tests failed (exit $code) or drew nothing ($($pictures.Count) pictures)."; exit 1 }

$controls = @($pictures | Where-Object { $_.Name -like 'components-*' })
$windows = @($pictures | Where-Object { $_.Name -notlike 'components-*' })
$index = @(
    '# Rendered pictures', '',
    'Drawn by the design tests (PuddleJumper.App.Tests.Design and the main window''s smallest-size test) from the real windows and the real tray menu. The name says the window, the state and the colour set. A name ending in -150 is drawn at 150% scaling, any other at 100%. A name with -225 is at 225% text size.', '',
    '## The real windows and tray menu', '',
    ($windows | ForEach-Object { "- $($_.Name)" }), '',
    '## The controls', '',
    ($controls | ForEach-Object { "- $($_.Name)" })
)
Set-Content -LiteralPath (Join-Path $out 'INDEX.md') -Value $index -Encoding utf8NoBOM
Write-Host "Drew $($pictures.Count) pictures ($($controls.Count) of the controls, the rest of the real windows) into $out"
exit 0
