# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Sync-Shared.ps1 - the files this repository keeps a copy of, whose master is the shared library's (the git submodule lib\sgc-shared; docs/repo-split-plan.md).
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\Sync-Shared.ps1            # check: exit 1, naming each copy that is not the library's
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\Sync-Shared.ps1 -Update    # copies the library's over them
# Compared byte for byte once line ends are made alike (Git may check a file out with either). CI runs the check, so a copy that has drifted fails the build.
param([switch]$Update)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$lib = Join-Path $repo 'lib\sgc-shared'
if (-not (Test-Path -LiteralPath (Join-Path $lib 'src\Sgc.Core\Sgc.Core.csproj'))) { Write-Host 'lib\sgc-shared is not checked out: run  git submodule update --init  first.' -ForegroundColor Red; exit 1 }
$files = @(
    '.editorconfig',
    'global.json',
    'LICENSE',
    'tools/Test-PersonalData.ps1',
    '.githooks/pre-commit',
    '.githooks/pre-push',
    'tests/Sgc-CheckGate.ps1',
    'tests/Test-PushGate.ps1',
    'tests/Test-AuditAttestation.ps1',
    '.github/workflows/audit.yml',
    'docs/review-checklist.md',
    '.claude/agents/strict-reviewer.md',
    '.claude/commands/quality-loop.md',
    '.claude/commands/release-gate.md',
    'tests/check.ps1',
    'tests/Sgc-CheckSteps.ps1',
    'tests/fast.ps1',
    'tests/Run-Hidden.ps1',
    'tests/Run-InContainer.ps1',
    'tests/Run-ElevatedTests.ps1',
    'docs/elevated-helper.md'
)
function Get-Normalised([string]$Path) {
    $latin = [Text.Encoding]::GetEncoding(28591)
    $latin.GetBytes($latin.GetString([IO.File]::ReadAllBytes($Path)).Replace("`r`n", "`n"))
}
$bad = 0
foreach ($f in $files) {
    $mine = Join-Path $repo $f; $theirs = Join-Path $lib $f
    if (-not (Test-Path -LiteralPath $theirs)) { Write-Host "The library has no $f." -ForegroundColor Red; $bad++; continue }
    $same = (Test-Path -LiteralPath $mine) -and ([Convert]::ToBase64String((Get-Normalised $mine)) -ceq [Convert]::ToBase64String((Get-Normalised $theirs)))
    if ($same) { continue }
    if ($Update) {
        $dir = Split-Path -Parent $mine; if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
        Copy-Item -LiteralPath $theirs -Destination $mine -Force; Write-Host "Updated $f"
    } else { Write-Host "$f is not the library's copy (run tools\Sync-Shared.ps1 -Update, then commit)." -ForegroundColor Red; $bad++ }
}
if ($bad) { exit 1 }
Write-Host "Shared files: $($files.Count) copies match the library." -ForegroundColor Green
exit 0