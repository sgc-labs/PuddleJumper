# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Builds sgc-snowflake.exe twice, from the pinned Go and modules, and fails unless both builds give the same bytes and
# they match snowflake\SHA256SUMS. Then vets, tests and scans snowflake\host for known vulnerabilities; -NoTest
# leaves that out.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\build.ps1 [-GoZip <zip>] [-Update | -Check] [-NoTest]
#
# Without a switch, writes SHA256SUMS, LICENSE-snowflake.txt or SOURCES.sha256 only when it is missing. -Update writes all
# three anew. -Check never writes them, and is the default on GitHub.
# sgc-snowflake.exe and its THIRD-PARTY-NOTICES.txt ship together and are not tracked: the notices quote e-mail addresses,
# which the personal-data check refuses.
# Never elevated, except on GitHub's runners. That is to keep a developer's caches their own, not a security boundary.
# Contacts go.dev and dl.google.com (only when the zip is missing), proxy.golang.org, sum.golang.org and vuln.go.dev.
# Keep the repository's path short: 64 characters work, but with about 100 go vet fails with "The directory name is
# invalid".

param(
    [string]$GoZip = '',
    [switch]$Update,
    [switch]$Check,
    [switch]$NoTest
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3

if ($Update -and $Check) {
    throw '-Check only compares with SHA256SUMS, LICENSE-snowflake.txt and SOURCES.sha256, and -Update rewrites them: use one or the other.'
}
if ($env:GITHUB_ACTIONS -eq 'true' -and -not $Update) { $Check = $true }

$GoVersion = '1.27.5'
$GoZipName = "go$GoVersion.windows-amd64.zip"
$GoZipSha256 = 'd32fac0b088b92c35df5c230fd5e8a71f3b68c5196c5c53dd349cbcb989e1847'
$ExeName = 'sgc-snowflake.exe'
$SnowflakeModule = 'gitlab.torproject.org/tpo/anti-censorship/pluggable-transports/snowflake/v2'

$here = $PSScriptRoot
$repo = [IO.Path]::GetFullPath((Join-Path $here '..'))
$hostDir = Join-Path $here 'host'
$verinfoDir = Join-Path $here 'verinfo'
$sysoPath = Join-Path $hostDir 'rsrc_windows_amd64.syso'
$work = Join-Path $repo '.build\snowflake'
$sumsPath = Join-Path $here 'SHA256SUMS'
$noticesPath = Join-Path $here 'THIRD-PARTY-NOTICES.txt'
$licencePath = Join-Path $here 'LICENSE-snowflake.txt'
$sourcesPath = Join-Path $here 'SOURCES.sha256'

$id = [Security.Principal.WindowsIdentity]::GetCurrent()
$elevated = ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if ($elevated -and $env:GITHUB_ACTIONS -ne 'true') {
    throw 'Run this build as yourself, not as administrator: it needs no rights and its caches should belong to you.'
}

if ($Check) {
    foreach ($p in $sumsPath, $licencePath, $sourcesPath) {
        if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
            throw "snowflake\$(Split-Path -Leaf $p) is missing. -Check (the default on GitHub Actions) only compares and never writes it; run with -Update to write it."
        }
    }
}

function Get-Sha256([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Remove-Tree([string]$Path) {
    if (Test-Path -LiteralPath $Path) { Remove-Item -LiteralPath $Path -Recurse -Force }
}

# ---- the toolchain: always the pinned zip, unpacked afresh ----
function Get-GoExe {
    $zip = $GoZip
    if (-not $zip) {
        $dl = Join-Path $work 'dl'
        $zip = Join-Path $dl $GoZipName
        if (-not (Test-Path -LiteralPath $zip)) {
            New-Item -ItemType Directory -Force -Path $dl | Out-Null
            Write-Host "Downloading $GoZipName from go.dev..."
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            # Windows PowerShell's progress bar slows a large download many times over
            $ProgressPreference = 'SilentlyContinue'
            # under another name until its hash is right, so a download that was cut short is never
            # taken for the toolchain by a later run
            $part = Join-Path $dl "$GoZipName.$PID.part"
            try {
                Invoke-WebRequest -UseBasicParsing -Uri "https://go.dev/dl/$GoZipName" -OutFile $part
                $got = Get-Sha256 $part
                if ($got -cne $GoZipSha256) {
                    throw "The download of $GoZipName has SHA-256 $got, not the pinned $GoZipSha256. It was deleted: run this again. If it happens twice, the pin or the download is wrong."
                }
                Move-Item -LiteralPath $part -Destination $zip -Force
            } finally {
                if (Test-Path -LiteralPath $part) { Remove-Item -LiteralPath $part -Force }
            }
        }
    }
    $root = Join-Path $work 'go'
    Remove-Tree $root
    New-Item -ItemType Directory -Force -Path $root | Out-Null
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    # one handle for the hash and the unpacking, sharing read only: the bytes unpacked are
    # the bytes hashed
    $fs = [IO.File]::Open([IO.Path]::GetFullPath($zip), [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
    try {
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $got = -join ($sha.ComputeHash($fs) | ForEach-Object { $_.ToString('x2') }) } finally { $sha.Dispose() }
        if ($got -cne $GoZipSha256) {
            throw "$zip has SHA-256 $got, not the pinned $GoZipSha256. Nothing was unpacked. Delete that file and run this again."
        }
        $fs.Position = 0
        Write-Host "Unpacking $GoZipName (SHA-256 checked) into $root..."
        $za = New-Object IO.Compression.ZipArchive($fs, [IO.Compression.ZipArchiveMode]::Read, $true)
        try { [IO.Compression.ZipFileExtensions]::ExtractToDirectory($za, $root) } finally { $za.Dispose() }
    } finally { $fs.Dispose() }
    $exe = Join-Path $root 'go\bin\go.exe'
    $v = (& $exe version) 2>&1 | Out-String
    if ($v.Trim() -cne "go version go$GoVersion windows/amd64") {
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
        GOCACHE = (Join-Path $Dir 'gocache'); GOTMPDIR = ''; GOROOT = ''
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

function Invoke-Go([string]$Go, [string[]]$GoArgs, [string]$Dir = $hostDir) {
    Push-Location -LiteralPath $Dir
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
    if (Test-Path -LiteralPath $sysoPath) { Remove-Item -LiteralPath $sysoPath -Force }
    Invoke-Go $Go @('run', '.', '-host', $hostDir) $verinfoDir
    # -buildvcs=false: Go would stamp the git commit into the exe, and every commit would change its hash
    Invoke-Go $Go @('build', '-trimpath', '-buildvcs=false', '-ldflags=-s -w -buildid=', '-o', $out, '.')
    $out
}

# ---- the licence notices that go with the exe ----
# Text files as CRLF, one trailing newline; the repository keeps *.txt as CRLF too.
function Read-NoticeText([string]$Path) {
    $t = [IO.File]::ReadAllText($Path) -replace "`r`n", "`n" -replace "`r", "`n"
    ($t.TrimEnd("`n") -split "`n") -join "`r`n"
}

# One SHA-256 over the files that make the exe: host's own .go files other than tests, go.mod
# and go.sum, in ordinal order of name; for each, its name, a line end, its text with CR LF read as
# LF, and a NUL, all as UTF-8. SnowflakeSourcesPinTests works it out the same way, so a change to the
# sources without a rebuild and a new pin fails every local check.
function Get-SourcesSha256([string]$Dir) {
    $names = [string[]]@(Get-ChildItem -LiteralPath $Dir -File -Force | ForEach-Object { $_.Name } |
        Where-Object { ($_.EndsWith('.go', [StringComparison]::Ordinal) -and -not $_.EndsWith('_test.go', [StringComparison]::Ordinal)) -or $_ -ceq 'go.mod' -or $_ -ceq 'go.sum' })
    [Array]::Sort($names, [StringComparer]::Ordinal)
    $sb = New-Object Text.StringBuilder
    foreach ($n in $names) {
        $t = [IO.File]::ReadAllText((Join-Path $Dir $n), [Text.Encoding]::UTF8).Replace("`r`n", "`n")
        [void]$sb.Append($n).Append("`n").Append($t).Append([char]0)
    }
    $sha = [Security.Cryptography.SHA256]::Create()
    try { -join ($sha.ComputeHash((New-Object Text.UTF8Encoding($false)).GetBytes($sb.ToString())) | ForEach-Object { $_.ToString('x2') }) } finally { $sha.Dispose() }
}

# The module cache's folder for a module path or version: capitals become ! and the letter.
function ConvertTo-ModCachePath([string]$s) {
    [regex]::Replace($s, '[A-Z]', { param($m) '!' + $m.Value.ToLowerInvariant() })
}

function Get-LicenceFiles([string]$Dir, [string]$What) {
    $files = @(Get-ChildItem -LiteralPath $Dir -File |
        Where-Object { $_.Name -match '^(LICEN[CS]E|COPYING|NOTICE|PATENTS)(\.(txt|md))?$' } |
        Sort-Object { $_.Name.ToUpperInvariant() })
    if (-not ($files | Where-Object { $_.Name -notmatch '^(NOTICE|PATENTS)' })) {
        throw "No licence file for $What in $Dir. Nothing was written."
    }
    $files
}

function Get-Notices([string]$Go, [string]$Exe, [string]$ModCache, [string]$GoRoot) {
    $mods = @()
    foreach ($line in (& $Go version -m $Exe)) {
        $f = $line.Trim() -split "`t"
        if ($f[0] -eq 'dep') { $mods += , @($f[1], $f[2]) }
        if ($f[0] -eq '=>') { throw "A replaced module ($line): its licence cannot be found this way." }
    }
    if ($LASTEXITCODE -ne 0 -or $mods.Count -eq 0) { throw "go version -m $Exe listed no modules." }
    $nl = "`r`n"
    $sb = New-Object Text.StringBuilder
    [void]$sb.Append("Third-party notices for $ExeName$nl$nl")
    [void]$sb.Append("$ExeName is SGC Labs' Snowflake host (GPL-3.0-or-later). It contains the Go runtime and$nl")
    [void]$sb.Append("standard library (go$GoVersion) and the $($mods.Count) Go modules below, each under its own licence, whose$nl")
    [void]$sb.Append("text follows. snowflake\build.ps1 writes this file from ``go version -m`` and the licence and$nl")
    [void]$sb.Append("notice files each module ships.$nl")
    $parts = @(, @("Go (runtime and standard library) go$GoVersion", $GoRoot))
    foreach ($m in $mods) {
        $dir = Join-Path $ModCache ((ConvertTo-ModCachePath $m[0]) + '@' + (ConvertTo-ModCachePath $m[1]))
        $parts += , @("$($m[0]) $($m[1])", $dir)
    }
    foreach ($p in $parts) {
        [void]$sb.Append("$nl$('=' * 78)$nl$($p[0])$nl$('=' * 78)$nl")
        foreach ($file in (Get-LicenceFiles $p[1] $p[0])) {
            [void]$sb.Append("$nl--- $($file.Name) ---$nl$nl")
            [void]$sb.Append((Read-NoticeText $file.FullName) + $nl)
        }
    }
    $snow = @($mods | Where-Object { $_[0] -eq $SnowflakeModule })
    if ($snow.Count -ne 1) { throw "$SnowflakeModule is not in the exe." }
    $snowDir = Join-Path $ModCache ((ConvertTo-ModCachePath $SnowflakeModule) + '@' + $snow[0][1])
    @{ Notices = $sb.ToString(); Licence = (Read-NoticeText (Join-Path $snowDir 'LICENSE')) + $nl }
}

# Writes Text to Path with -Update, or when it is missing and -Check is off; otherwise it
# must match.
function Set-PinnedText([string]$Path, [string]$Text, [string]$What) {
    if ((Test-Path -LiteralPath $Path) -and -not $Update) {
        if ([IO.File]::ReadAllText($Path) -cne $Text) {
            throw "$What differs from snowflake\$(Split-Path -Leaf $Path). Run with -Update if the change is intended."
        }
        Write-Host "Matches $(Split-Path -Leaf $Path)."
    } elseif ($Check) {
        throw "snowflake\$(Split-Path -Leaf $Path) is missing, and -Check never writes it."
    } else {
        [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
        Write-Host "Wrote $(Split-Path -Leaf $Path)."
    }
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
    if ($ha -cne $hb -or $la -ne $lb) { throw 'The two builds differ: the build is not reproducible. Nothing was written.' }
    $vi = [Diagnostics.FileVersionInfo]::GetVersionInfo($a)
    if ($vi.FileDescription -cne 'Tor Snowflake, run by Puddle Jumper' -or $vi.CompanyName -cne 'SGC Labs' -or $vi.OriginalFilename -cne $ExeName -or $vi.FileVersion -notmatch '^\d+\.\d+\.\d+\.\d+$') {
        throw "The exe's version information is missing or wrong ('$($vi.FileDescription)', '$($vi.CompanyName)', '$($vi.FileVersion)'). Nothing was written."
    }
    Write-Host "Version information: $($vi.FileDescription), $($vi.FileVersion)"

    if (-not $NoTest) {
        Set-BuildEnv (Join-Path $work 'run1')
        # ./... also takes in internal\testnet (the test network) and soak (the soak harness),
        # which are not part of the exe
        Write-Host 'go vet and the unit tests...'
        Invoke-Go $go @('vet', './...')
        Invoke-Go $go @('test', '-count=1', './...')
        # known security holes in what ships: Go's own scanner, with the toolchain that built it
        Invoke-Go $go @('run', 'golang.org/x/vuln/cmd/govulncheck@v1.11.0', './...')
        Invoke-Go $go @('vet', '.') $verinfoDir
        Invoke-Go $go @('test', '-count=1', '.') $verinfoDir
    }

    Set-BuildEnv (Join-Path $work 'run1')
    $n = Get-Notices $go $a (Join-Path $work 'run1\gopath\pkg\mod') (Split-Path -Parent (Split-Path -Parent $go))
    $noticesBytes = (New-Object Text.UTF8Encoding($false)).GetBytes($n.Notices)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $hn = -join ($sha.ComputeHash($noticesBytes) | ForEach-Object { $_.ToString('x2') }) } finally { $sha.Dispose() }
    Write-Host "Notices: $hn ($($noticesBytes.Length) bytes)"
    Set-PinnedText $sumsPath "$ha  $ExeName`n$hn  THIRD-PARTY-NOTICES.txt`n" "The build's SHA-256s ($ha, $hn)"
    Set-PinnedText $licencePath $n.Licence "The proxy library's licence"
    Set-PinnedText $sourcesPath "$(Get-SourcesSha256 $hostDir)  host`n$(Get-SourcesSha256 $verinfoDir)  verinfo`n" "The hashes of the sources in snowflake\host and snowflake\verinfo"
    [IO.File]::WriteAllBytes($noticesPath, $noticesBytes)
    Copy-Item -LiteralPath $a -Destination (Join-Path $here $ExeName) -Force
    Write-Host "Wrote snowflake\$ExeName ($la bytes) and snowflake\THIRD-PARTY-NOTICES.txt."
} finally {
    if (Test-Path -LiteralPath $sysoPath) { Remove-Item -LiteralPath $sysoPath -Force }
    Restore-Env
}
