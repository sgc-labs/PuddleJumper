# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
#Requires -Version 7
<#
.SYNOPSIS
Draws Puddle Jumper's windows again for the independent audit, into docs/audit/screenshots/rendered/ (git-ignored).

.DESCRIPTION
Runs the design tests (PuddleJumper.App.Tests.Design) on the Release build with PJ_DESIGN_OUT set, so every picture they
draw is written as a PNG: the real windows (real-*) and the design sheets the tests draw from stand-in copies of the
windows. Then writes rendered/INDEX.md, saying which is which, and nothing more. lib/sgc-shared/tools/Invoke-AgyAudit.ps1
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
    & $dotnet test (Join-Path $repo 'tests/PuddleJumper.App.Tests') -c Release --filter 'FullyQualifiedName~PuddleJumper.App.Tests.Design.' --nologo -v q
    $code = $LASTEXITCODE
} finally { Remove-Item Env:\PJ_DESIGN_OUT -ErrorAction SilentlyContinue }
$pictures = @(Get-ChildItem -LiteralPath $out -Filter '*.png' -File | Sort-Object Name)
if ($code -ne 0 -or $pictures.Count -eq 0) { Write-Host "The design tests failed (exit $code) or drew nothing ($($pictures.Count) pictures)."; exit 1 }

$real = @($pictures | Where-Object Name -like 'real-*')
$sheets = @($pictures | Where-Object Name -notlike 'real-*')
$index = @(
    '# Rendered pictures', '',
    'Drawn by the design tests (PuddleJumper.App.Tests.Design) at 100% scaling unless the name says another size. The name says the window, the state and the colour set.', '',
    '## The real windows', '',
    ($real | ForEach-Object { "- $($_.Name)" }), '',
    '## Design sheets (drawn from stand-in copies of the windows in the tests, not from the real windows)', '',
    ($sheets | ForEach-Object { "- $($_.Name)" })
)
Set-Content -LiteralPath (Join-Path $out 'INDEX.md') -Value $index -Encoding utf8NoBOM
Write-Host "Drew $($pictures.Count) pictures ($($real.Count) of the real windows) into $out"
exit 0
