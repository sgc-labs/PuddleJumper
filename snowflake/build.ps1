# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Builds midway-snowflake.exe reproducibly, twice, and fails unless both builds give the same
# bytes and those bytes match snowflake\SHA256SUMS (issue #125).
#
# - Toolchain: Go 1.27.4 windows-amd64, the zip's SHA-256 pinned below. -GoRoot reuses a
#   toolchain already unpacked from that zip (its "go version" must say go1.27.4
#   windows/amd64); otherwise the zip is taken from -GoZip, or from .build\snowflake\dl, or
#   downloaded from go.dev, and its hash checked before it is unpacked.
# - Modules: pinned by snowflake\host\go.mod and go.sum (-mod=readonly), fetched through Go's
#   module proxy and checked against Go's checksum database. Each build starts with empty
#   module and build caches of its own under .build\snowflake (the repository ignores it).
# - Flags: CGO_ENABLED=0, -trimpath, -buildvcs=false (otherwise the git commit is stamped into
#   the exe and every commit changes its hash), -ldflags "-s -w -buildid=".
# - Writes snowflake\midway-snowflake.exe (not tracked) and, when it is missing or with
#   -Update, snowflake\SHA256SUMS. Runs go vet and the unit tests unless -NoTest.
# - Runs as the signed-in user, never elevated. Nothing here contacts anything but go.dev
#   (only when the toolchain is missing), proxy.golang.org and sum.golang.org.
#
# Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\build.ps1 [-GoRoot <dir>] [-Update] [-NoTest]

param(
    [string]$GoRoot = '',
    [string]$GoZip = '',
    [switch]$Update,
    [switch]$NoTest
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3

$GoVersion = '1.27.4'
$GoZipName = "go$GoVersion.windows-amd64.zip"
$GoZipSha256 = '178ab98950ac69ab25069307dc6ade79f3816e414cce95b4da166a115cde1e7e'
$ExeName = 'midway-snowflake.exe'

$here = $PSScriptRoot
$repo = [IO.Path]::GetFullPath((Join-Path $here '..'))
$hostDir = Join-Path $here 'host'
$work = Join-Path $repo '.build\snowflake'
$sumsPath = Join-Path $here 'SHA256SUMS'

$id = [Security.Principal.WindowsIdentity]::GetCurrent()
if (([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this build as yourself, not as administrator: it needs no rights and its caches should belong to you.'
}

function Get-Sha256([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Remove-Tree([string]$Path) {
    if (Test-Path -LiteralPath $Path) { Remove-Item -LiteralPath $Path -Recurse -Force }
}

# ---- the toolchain ----
function Get-GoExe {
    if ($GoRoot) {
        $exe = Join-Path $GoRoot 'bin\go.exe'
        if (-not (Test-Path -LiteralPath $exe)) { throw "No go.exe in $GoRoot\bin." }
    } else {
        $root = Join-Path $work 'go'
        $exe = Join-Path $root 'go\bin\go.exe'
        $marker = Join-Path $root 'verified-sha256.txt'
        $ok = (Test-Path -LiteralPath $exe) -and (Test-Path -LiteralPath $marker) -and
              ((Get-Content -LiteralPath $marker -Raw).Trim() -eq $GoZipSha256)
        if (-not $ok) {
            $zip = $GoZip
            if (-not $zip) {
                $dl = Join-Path $work 'dl'
                $zip = Join-Path $dl $GoZipName
                if (-not (Test-Path -LiteralPath $zip)) {
                    New-Item -ItemType Directory -Force -Path $dl | Out-Null
                    Write-Host "Downloading $GoZipName from go.dev..."
                    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
                    Invoke-WebRequest -UseBasicParsing -Uri "https://go.dev/dl/$GoZipName" -OutFile $zip
                }
            }
            $got = Get-Sha256 $zip
            if ($got -ne $GoZipSha256) {
                throw "$zip has SHA-256 $got, not the pinned $GoZipSha256. Nothing was unpacked."
            }
            Remove-Tree $root
            New-Item -ItemType Directory -Force -Path $root | Out-Null
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            [IO.Compression.ZipFile]::ExtractToDirectory($zip, $root)
            Set-Content -LiteralPath $marker -Value $GoZipSha256 -Encoding Ascii
        }
    }
    $v = (& $exe version) 2>&1 | Out-String
    if ($v.Trim() -ne "go version go$GoVersion windows/amd64") {
        throw "$exe says '$($v.Trim())', not go$GoVersion windows/amd64."
    }
    $exe
}

# ---- one build, with empty caches of its own ----
$saved = @{}
function Set-BuildEnv([string]$Dir) {
    $vars = [ordered]@{
        GOTOOLCHAIN = 'local'; GOFLAGS = '-mod=readonly -modcacherw'; GOENV = 'off'; GOWORK = 'off'
        GOPROXY = 'https://proxy.golang.org'; GOSUMDB = 'sum.golang.org'
        GONOSUMDB = ''; GONOPROXY = ''; GOPRIVATE = ''; GOINSECURE = ''; GOEXPERIMENT = ''
        CGO_ENABLED = '0'; GOOS = 'windows'; GOARCH = 'amd64'; GOAMD64 = 'v1'
        GOPATH = (Join-Path $Dir 'gopath'); GOMODCACHE = (Join-Path $Dir 'gopath\pkg\mod')
        GOCACHE = (Join-Path $Dir 'gocache'); GOTMPDIR = ''
        # a fresh user configuration folder: Go's telemetry starts in its default local
        # mode there and never uploads
        APPDATA = (Join-Path $Dir 'appdata')
    }
    foreach ($k in $vars.Keys) {
        if (-not $saved.ContainsKey($k)) { $saved[$k] = [Environment]::GetEnvironmentVariable($k, 'Process') }
        $val = $vars[$k]
        if ($val -eq '') { $val = $null }
        [Environment]::SetEnvironmentVariable($k, $val, 'Process')
    }
    New-Item -ItemType Directory -Force -Path (Join-Path $Dir 'appdata') | Out-Null
}

function Restore-Env {
    foreach ($k in @($saved.Keys)) { [Environment]::SetEnvironmentVariable($k, $saved[$k], 'Process') }
}

function Invoke-Go([string]$Go, [string[]]$GoArgs) {
    Push-Location -LiteralPath $hostDir
    try {
        & $Go @GoArgs | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "go $($GoArgs -join ' ') failed (exit $LASTEXITCODE)." }
    } finally { Pop-Location }
}

function Invoke-Build([string]$Go, [int]$N) {
    $dir = Join-Path $work "run$N"
    Remove-Tree $dir
    New-Item -ItemType Directory -Force -Path $dir | Out-Null
    Set-BuildEnv $dir
    $out = Join-Path $dir $ExeName
    Write-Host "Build $N (empty caches in $dir)..."
    Invoke-Go $Go @('build', '-trimpath', '-buildvcs=false', '-ldflags=-s -w -buildid=', '-o', $out, '.')
    $out
}

try {
    $go = Get-GoExe
    Write-Host "Toolchain: $go"
    $a = Invoke-Build $go 1
    $b = Invoke-Build $go 2
    $ha = Get-Sha256 $a
    $hb = Get-Sha256 $b
    $la = (Get-Item -LiteralPath $a).Length
    $lb = (Get-Item -LiteralPath $b).Length
    Write-Host "Build 1: $ha ($la bytes)"
    Write-Host "Build 2: $hb ($lb bytes)"
    if ($ha -ne $hb -or $la -ne $lb) { throw 'The two builds differ: the build is not reproducible. Nothing was written.' }

    if (-not $NoTest) {
        Set-BuildEnv (Join-Path $work 'run1')
        Write-Host 'go vet and the unit tests...'
        Invoke-Go $go @('vet', '.')
        Invoke-Go $go @('test', '-count=1', '.')
    }

    $line = "$ha  $ExeName"
    if ((Test-Path -LiteralPath $sumsPath) -and -not $Update) {
        $pinned = (Get-Content -LiteralPath $sumsPath -Raw).Trim()
        if ($pinned -ne $line) {
            throw "The build gives $ha, but SHA256SUMS says '$pinned'. Run with -Update if the change is intended."
        }
        Write-Host 'Matches SHA256SUMS.'
    } else {
        [IO.File]::WriteAllText($sumsPath, "$line`n", [Text.Encoding]::ASCII)
        Write-Host "Wrote SHA256SUMS: $line"
    }
    Copy-Item -LiteralPath $a -Destination (Join-Path $here $ExeName) -Force
    Write-Host "Wrote snowflake\$ExeName ($((Get-Item -LiteralPath $a).Length) bytes)."
} finally {
    Restore-Env
}
