# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Soaks the built sharing program, snowflake\midway-snowflake.exe, for hours or days on this PC
# only, recording its memory, handles, threads and goroutines, and says whether anything climbs
# (issue #296). docs\dev\soak.md says what it does, what it proves and what it does not.
#
# - Builds snowflake\host\soak with the Go toolchain and the module cache that snowflake\build.ps1
#   left in .build\snowflake, offline (GOPROXY=off): run build.ps1 once first. Contacts nothing.
# - The program must match snowflake\SHA256SUMS, so the soak runs the bytes that ship.
# - Runs as the signed-in user, never elevated, in a Windows AppContainer with no network
#   capability; the program, the broker, the relay, STUN and the people are all inside it and on
#   127.0.0.1. Writes only the results folder, .build\soak, and the container's registration,
#   which it removes at the end.
#
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\soak.ps1 -Out <new folder> [-People 10] [-Hours 72] [-Profile mixed]
#   powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\soak.ps1 -Check <results folder> [-Settle 1h]
#   powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\soak.ps1 -Forget <results folder>   (after a run that was killed)
#
# Exit codes: 0 nothing climbs, 1 something climbs, 2 too short to say, 3 the run is not valid.

param(
    [string]$Out = '',
    [ValidateRange(1, 200)][int]$People = 10,
    [double]$Hours = 72,
    [ValidateSet('mixed', 'busy', 'quiet', 'silent', 'flapping')][string]$Profile = 'mixed',
    [string]$Cycle = '60m',
    [string]$Every = '1m',
    [string]$Exe = '',
    [string]$Check = '',
    [string]$Settle = '1h',
    [string]$Forget = ''
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3

$here = $PSScriptRoot
$repo = [IO.Path]::GetFullPath((Join-Path $here '..'))
$work = Join-Path $repo '.build\soak'
$go = Join-Path $repo '.build\snowflake\go\go\bin\go.exe'
$modCache = Join-Path $repo '.build\snowflake\run1\gopath\pkg\mod'

$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run the soak as yourself, not as administrator: it needs no rights.'
}
if (-not $Out -and -not $Check -and -not $Forget) { throw 'Give -Out <new folder>, -Check <results folder> or -Forget <results folder>.' }
if (-not (Test-Path -LiteralPath $go) -or -not (Test-Path -LiteralPath $modCache)) {
    throw 'The pinned Go toolchain and module cache are not in .build\snowflake: run snowflake\build.ps1 once first.'
}

# ---- build the harness, offline ----
$soak = Join-Path $work 'soak.exe'
New-Item -ItemType Directory -Force -Path $work | Out-Null
$vars = [ordered]@{
    GOTOOLCHAIN = 'local'; GOFLAGS = '-mod=readonly'; GOENV = 'off'; GOWORK = 'off'; GOPROXY = 'off'; GOSUMDB = 'off'
    CGO_ENABLED = '0'; GOOS = 'windows'; GOARCH = 'amd64'; GOMODCACHE = $modCache
    GOCACHE = (Join-Path $work 'gocache'); GOPATH = (Join-Path $work 'gopath'); APPDATA = (Join-Path $work 'appdata')
}
$saved = @{}
foreach ($k in $vars.Keys) {
    $saved[$k] = [Environment]::GetEnvironmentVariable($k, 'Process')
    [Environment]::SetEnvironmentVariable($k, $vars[$k], 'Process')
}
try {
    Push-Location -LiteralPath (Join-Path $here 'host')
    try {
        & $go build -trimpath -o $soak ./soak | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "Building the soak harness failed (exit $LASTEXITCODE)." }
    } finally { Pop-Location }
} finally {
    foreach ($k in $saved.Keys) { [Environment]::SetEnvironmentVariable($k, $saved[$k], 'Process') }
}

if ($Forget) {
    & $soak forget ([IO.Path]::GetFullPath($Forget))
    exit $LASTEXITCODE
}
if ($Check) {
    & $soak check -settle $Settle ([IO.Path]::GetFullPath($Check))
    exit $LASTEXITCODE
}
if (-not $Exe) { $Exe = Join-Path $here 'midway-snowflake.exe' }
$for = '{0}s' -f [int][Math]::Round($Hours * 3600)
& $soak run -out ([IO.Path]::GetFullPath($Out)) -exe ([IO.Path]::GetFullPath($Exe)) -sums (Join-Path $here 'SHA256SUMS') `
    -geoip (Join-Path $repo 'assets\geoip') -people $People -for $for -profile $Profile -cycle $Cycle -every $Every
exit $LASTEXITCODE
