# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Makes SHA256SUMS.txt for a release: the SHA-256 of the setup program, then of each of the five programs inside it and of our eight .dll
# files that hold their code, each taken out of the setup program itself, then of any other file given (LICENSE, THIRD-PARTY-NOTICES.md). So anyone whose antivirus holds one program back
# can check that very file against the release.
#   .\tools\Get-ReleaseSums.ps1 -Setup dist\PuddleJumper\releases\PuddleJumperSetup-0.9.0.exe -Also LICENSE,THIRD-PARTY-NOTICES.md -Out SHA256SUMS.txt
#
# How: WiX's own tool (wix burn extract, from the WiX package the build already restored) takes the setup window and the MSI out of the setup program,
# then Windows Installer's administrative extraction (msiexec /a) writes out the files the MSI would install, into a folder made for this run. Nothing is
# installed: no service, no registry value, no Start menu entry, and no administrator rights are asked for. The folder is removed afterwards. It stops with
# an error (a non-zero exit code under powershell -File) when any of the five or of the eight is missing or there are two of one name where it is looked for, and then leaves no SHA256SUMS.txt
# behind, so an old one cannot be uploaded by mistake. The line format is that of Get-FileHash, upper case hash, two spaces, the file name; the file is
# UTF-8 without a byte order mark, with line feeds, as the beta's was.
#
# Before it writes the list, Microsoft Defender checks the setup program and everything taken out of it (tools\Test-Defender.ps1: the
# security intelligence updated, then a custom scan that changes nothing). Its record is written to -ScanOut, by default beside the setup program as
# <setup name>-defender.txt; it is kept for the release's own records and is not published. If Defender finds anything, or the check cannot be made
# (Defender off, another antivirus in charge, cloud protection off, the update or a scan failing), it stops with an error and writes no SHA256SUMS.txt,
# so the release cannot go on. Only -Also's files are not scanned: they are text files of the repository, not something the setup program carries.
param(
    [Parameter(Mandatory)] [string]$Setup,
    [string[]]$Also = @(),
    [string]$Out = 'SHA256SUMS.txt',
    [string]$ScanOut
)
$ErrorActionPreference = 'Stop'

# the five programs the setup program carries, by file name: the app, the elevated launcher, the helper it starts, the sharing program, and the setup window
$Programs = @('PuddleJumper.App.exe', 'PuddleJumper.Elevated.exe', 'PuddleJumper.Elevated.Helper.exe', 'sgc-snowflake.exe', 'PuddleJumper.Setup.exe')

# the code of our programs is in .dll files beside them: ours that the MSI installs beside the app and the helper, listed by file name, and the
# setup window's two, listed as setup-window/<name>, because the setup window's Sgc.Shell.dll (built for .NET Framework 4.8) is not the app's
$Libraries = @('PuddleJumper.App.dll', 'PuddleJumper.Core.dll', 'PuddleJumper.Elevated.dll', 'Sgc.Core.dll', 'Sgc.Shell.dll', 'Sgc.Tray.dll')
$WindowLibraries = @('Sgc.Setup.dll', 'Sgc.Shell.dll')

# WiX's command-line tool, at the version the projects pin (tools\PjPack's WixTool finds it the same way)
$WixVersion = '7.0.1'

function Get-Line([string]$path, [string]$name) {
    $h = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    return "$h  $name"
}

# A path from where this is run, as one plain full path: without the \\?\ and \\.\ forms, which name the same file
function Get-Full([string]$path) {
    $full = [IO.Path]::GetFullPath([IO.Path]::Combine((Get-Location).ProviderPath, $path))
    if ($full -match '^\\\\[?.]\\' -and $full -notmatch '^\\\\[?.]\\UNC\\') { $full = [IO.Path]::GetFullPath($full.Substring(4)) }
    return $full
}

# A file from an earlier run must not survive a failure, a read-only one either: gives what is wrong when one cannot be deleted.
# Only what begins as this script's own file does is ever deleted: a file to list can be named in more ways than can be compared.
# Under "powershell -File", "-Also a,b" comes as one word: its parts are kept safe too
function Remove-Earlier([string]$path, [string]$begins) {
    foreach ($kept in @($Setup) + @($Also | ForEach-Object { $_; $_ -split ',' } | Where-Object { $_ })) {
        try { $full = Get-Full $kept } catch { continue }   # not a path at all, as "a,C:\b" is: its parts are looked at by themselves
        if ($full -eq $path) { return "$path is one of the files to list: give another place to write." }
    }
    if (Test-Path -LiteralPath $path -PathType Container) { return "$path is a folder, not a file to write." }
    if (Test-Path -LiteralPath $path) {
        try { $first = Get-Content -LiteralPath $path -TotalCount 1 -ErrorAction Stop } catch { return "$path is there and could not be read." }
        if ("$first" -cnotmatch $begins) { return "$path is there and is not one of this script's own: give another place to write." }
        Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $path) { return "$path is from an earlier run and could not be deleted." }
}

$setupFull = Get-Full $Setup
if (-not $ScanOut) { $ScanOut = Join-Path (Split-Path -Parent $setupFull) ([IO.Path]::GetFileNameWithoutExtension($setupFull) + '-defender.txt') }
$target = Get-Full $Out
$scanRecord = Get-Full $ScanOut
$problems = @((Remove-Earlier $target '^[0-9A-F]{64}  \S'), (Remove-Earlier $scanRecord '^Microsoft Defender check of the release files ') | Where-Object { $_ })   # both are tried, before anything can stop the run
if ($problems.Count -gt 0) { throw ($problems -join ' ') }
$setupPath = (Resolve-Path -LiteralPath $Setup).ProviderPath
# a trial (PjPack trial) was never scanned and is never released: known by its name and, under another name, by the mark in its copyright line
if ([IO.Path]::GetFileNameWithoutExtension($setupPath) -match '(?i)-trial$' -or "$([Diagnostics.FileVersionInfo]::GetVersionInfo($setupPath).LegalCopyright)" -match '(?i)Trial build, not for release') {
    throw "$([IO.Path]::GetFileName($setupPath)) is a trial build, never for release: no SHA256SUMS.txt is written. Pack a release with tools\PjPack pack."
}
$packages = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path ([Environment]::GetFolderPath('UserProfile')) '.nuget\packages' }
$wix = Join-Path $packages "wixtoolset.sdk\$WixVersion\tools\net472\x64\wix.exe"
if (-not (Test-Path -LiteralPath $wix)) { throw "WiX $WixVersion is not in this PC's NuGet packages ($wix): build installer\PuddleJumper.Package.wixproj once first." }
$work = Join-Path ([IO.Path]::GetTempPath()) ('pj-sums-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$written = $false
try {
    $bundle = Join-Path $work 'setup'
    $ba = Join-Path $bundle 'ba'
    & $wix burn extract $setupPath -o $bundle -oba $ba -acceptEula wix7 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "WiX could not take the files out of the setup program (exit code $LASTEXITCODE)." }
    $msis = @(Get-ChildItem -LiteralPath (Join-Path $bundle 'WixAttachedContainer') -Filter '*.msi' -File -ErrorAction SilentlyContinue)
    if ($msis.Count -ne 1) { throw "The setup program holds $($msis.Count) MSI files, and it must hold exactly one." }
    $files = Join-Path $work 'msi'
    $p = Start-Process -FilePath (Join-Path ([Environment]::SystemDirectory) 'msiexec.exe') -ArgumentList @('/a', ('"' + $msis[0].FullName + '"'), '/qn', ('TARGETDIR="' + $files + '"')) -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "msiexec could not take the files out of the MSI (exit code $($p.ExitCode))." }
    $copy = Join-Path $files $msis[0].Name   # msiexec leaves a copy of the MSI beside what it extracts: not one of the programs
    $found = @(Get-ChildItem -LiteralPath $files, $ba -Recurse -File | Where-Object { $_.FullName -ne $copy })
    $lines = @(Get-Line $setupPath ([IO.Path]::GetFileName($setupPath)))
    foreach ($name in $Programs) {
        $hits = @($found | Where-Object { $_.Name -ceq $name })
        if ($hits.Count -ne 1) { throw "The setup program holds $($hits.Count) files called $name, and it must hold exactly one." }
        $lines += Get-Line $hits[0].FullName $name
    }
    $installed = @(Get-ChildItem -LiteralPath $files -Recurse -File | Where-Object { $_.FullName -ne $copy })
    foreach ($name in $Libraries) {
        $hits = @($installed | Where-Object { $_.Name -ceq $name })
        if ($hits.Count -ne 1) { throw "The setup program's MSI holds $($hits.Count) files called $name, and it must hold exactly one." }
        $lines += Get-Line $hits[0].FullName $name
    }
    $window = @(Get-ChildItem -LiteralPath $ba -Recurse -File)
    foreach ($name in $WindowLibraries) {
        $hits = @($window | Where-Object { $_.Name -ceq $name })
        if ($hits.Count -ne 1) { throw "The setup window holds $($hits.Count) files called $name, and it must hold exactly one." }
        $lines += Get-Line $hits[0].FullName "setup-window/$name"
    }
    foreach ($f in $Also) { $lines += Get-Line (Resolve-Path -LiteralPath $f).Path ([IO.Path]::GetFileName($f)) }
    # Microsoft Defender's check: the setup program, and every file taken out of it (the setup window and the files the MSI installs)
    & (Join-Path $PSScriptRoot 'Test-Defender.ps1') -Path $setupPath, $work -Label ([IO.Path]::GetFileName($setupPath)), 'taken out of the setup program' -Out $scanRecord
    $defender = $LASTEXITCODE
    if ($defender -ne 0) { throw "Microsoft Defender's check did not pass (exit code $defender; record: $scanRecord), so no SHA256SUMS.txt is written and the release stops." }
    [IO.File]::WriteAllText($target, (($lines -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false))
    $written = $true
    $lines | ForEach-Object { Write-Host $_ }
}
finally {
    if (-not $written) { Remove-Item -LiteralPath $target -Force -ErrorAction SilentlyContinue }   # nor half of a new one
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
