# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Builds sgc-snowflake.exe reproducibly, twice, and fails unless both builds give the same
# bytes and those bytes match snowflake\SHA256SUMS.
#
# - Toolchain: Go 1.27.5 windows-amd64, the zip's SHA-256 pinned below. The zip comes from
#   -GoZip, or .build\snowflake\dl, or is downloaded from go.dev when neither has it. Every
#   run hashes the zip and unpacks it from the same open, write-locked file into a fresh
#   .build\snowflake\go, so the compiler, its tools and the standard library sources are
#   always the pinned zip's, whatever was left in .build before.
# - Modules: pinned by snowflake\host\go.mod and go.sum (-mod=readonly), fetched through Go's
#   module proxy and checked against Go's checksum database. Each build starts with empty
#   module and build caches of its own under .build\snowflake (the repository ignores it).
# - Builds the package in snowflake\host only; its subfolders (internal\testnet, soak) are test
#   tools that the exe does not contain, so they cannot change its hash. They are vetted and tested.
# - Flags: CGO_ENABLED=0, -trimpath, -buildvcs=false (otherwise the git commit is stamped into
#   the exe and every commit changes its hash), -ldflags "-s -w -buildid=". The upstream
#   commit is a constant in host.go, not an -X flag, so the source alone says what is built.
# - Version information: before each build, the generator in snowflake\verinfo (its
#   own module, pinned the same way) writes host\rsrc_windows_amd64.syso, which go build links
#   in; the script deletes it afterwards. The version is the program's own: the Snowflake
#   version in host\go.mod, then hostVersion from host.go. The exe must then say
#   "Tor Snowflake, run by Puddle Jumper".
# - Writes snowflake\sgc-snowflake.exe and snowflake\THIRD-PARTY-NOTICES.txt (the licence
#   and notice files of Go and of every module in the exe, as `go version -m` lists them),
#   which ship together and are not tracked: the notices quote the modules' copyright lines
#   word for word, e-mail addresses included, which the repository's personal-data check
#   refuses. SHA256SUMS pins both files' hashes instead. With -Update, or when one is
#   missing, it writes snowflake\SHA256SUMS, snowflake\LICENSE-snowflake.txt (the Tor
#   Project's licence for the proxy library) and snowflake\SOURCES.sha256 (hashes of the
#   sources the exe is built from, one for host and one for verinfo, which a unit test
#   compares with the sources in the repository); otherwise all three must match what is there.
#   -Check never writes them: a missing one fails the run before anything is downloaded or
#   built. -Check is the default when GITHUB_ACTIONS=true and -Update is not given, and it
#   cannot be used with -Update. Unless -NoTest, runs go vet, the unit tests and Go's
#   vulnerability scanner (govulncheck v1.11.0) on snowflake\host.
# - Runs as the signed-in user, never elevated. The one exception is GitHub-hosted runners,
#   detected by GITHUB_ACTIONS=true (.github\workflows\snowflake.yml), which run every job
#   as administrator. That test only keeps a developer's caches their own; it is not a
#   security boundary, since anyone can set the variable.
# - Contacts only go.dev and dl.google.com (only when the zip is missing: go.dev sends the
#   download on to dl.google.com), proxy.golang.org and sum.golang.org, and, unless -NoTest
#   (with or without -Check), vuln.go.dev, the Go vulnerability database the scan looks
#   up (govulncheck's default).
# - Keep the repository's folder path short: go vet starts its tools in folders deep inside
#   the module cache (the deepest is about 150 characters below the repository's folder),
#   and Windows refuses a working folder whose path is too long. A 64-character repository
#   path works; one of about 100 characters failed with "The directory name is invalid".
#
# Usage:  powershell -NoProfile -ExecutionPolicy Bypass -File snowflake\build.ps1 [-GoZip <zip>] [-Update | -Check] [-NoTest]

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
