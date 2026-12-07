# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Makes SHA256SUMS.txt for a release (issue #74): the SHA-256 of the installer, then of each of the six programs inside it, each taken out of
# the installer's own cabinet, then of any other file given (LICENSE, THIRD-PARTY-NOTICES.md). So anyone whose antivirus holds one program back
# can check that very file against the release.
#   .\tools\Get-ReleaseSums.ps1 -Msi dist\PuddleJumper\releases\PuddleJumper-0.9.0-win.msi -Also LICENSE,THIRD-PARTY-NOTICES.md -Out SHA256SUMS.txt
#
# How: Windows Installer's own administrative extraction (msiexec /a) writes out the files the installer would install, into a folder made for this
# run, and installs nothing: no service, no registry value, no Start menu entry, and no administrator rights are asked for. The folder is removed
# afterwards. It stops with an error (a non-zero exit code under powershell -File) when any of the six is missing or there are two of one name, and then leaves no SHA256SUMS.txt behind, so an old one cannot be uploaded by mistake. The line format is that of Get-FileHash, upper case
# hash, two spaces, the file name; the file is UTF-8 without a byte order mark, with line feeds, as the beta's was.
param(
    [Parameter(Mandatory)] [string]$Msi,
    [string[]]$Also = @(),
    [string]$Out = 'SHA256SUMS.txt'
)
$ErrorActionPreference = 'Stop'

# the six programs the installer puts in, by file name: the app, the elevated launcher, the helper it starts, the sharing program, and Velopack's two
$Programs = @('PuddleJumper.App.exe', 'PuddleJumper.Elevated.exe', 'PuddleJumper.Elevated.Helper.exe', 'sgc-snowflake.exe', 'Puddle Jumper.exe', 'Update.exe')

function Get-Line([string]$path, [string]$name) {
    $h = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    return "$h  $name"
}

$target = if ([IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path (Get-Location).Path $Out }
Remove-Item -LiteralPath $target -ErrorAction SilentlyContinue   # a file from an earlier run must not survive a failure
$msiPath = (Resolve-Path -LiteralPath $Msi).Path
$work = Join-Path ([IO.Path]::GetTempPath()) ('pj-sums-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
try {
    $p = Start-Process -FilePath (Join-Path ([Environment]::SystemDirectory) 'msiexec.exe') -ArgumentList @('/a', ('"' + $msiPath + '"'), '/qn', ('TARGETDIR="' + $work + '"')) -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "msiexec could not take the files out of the installer (exit code $($p.ExitCode))." }
    $copy = Join-Path $work ([IO.Path]::GetFileName($msiPath))   # msiexec leaves a copy of the installer beside what it extracts: not one of the programs
    $found = @(Get-ChildItem -LiteralPath $work -Recurse -File | Where-Object { $_.FullName -ne $copy })
    $lines = @(Get-Line $msiPath ([IO.Path]::GetFileName($msiPath)))
    foreach ($name in $Programs) {
        $hits = @($found | Where-Object { $_.Name -ceq $name })
        if ($hits.Count -ne 1) { throw "The installer holds $($hits.Count) files called $name, and it must hold exactly one." }
        $lines += Get-Line $hits[0].FullName $name
    }
    foreach ($f in $Also) { $lines += Get-Line (Resolve-Path -LiteralPath $f).Path ([IO.Path]::GetFileName($f)) }
    [IO.File]::WriteAllText($target, (($lines -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false))
    $lines | ForEach-Object { Write-Host $_ }
}
finally {
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
