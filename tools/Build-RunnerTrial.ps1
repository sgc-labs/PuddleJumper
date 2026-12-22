# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
<#
.SYNOPSIS
Builds the setup program the installer test on GitHub's Windows machine tests (.github\workflows\installer.yml, #310): a trial, never scanned by Microsoft
Defender, which is off there, and never a release (PjPack trial).

.DESCRIPTION
As a release is built (docs\release-puddle-jumper.md, step 2): the two Go programs from their pinned sources, checked against their pinned SHA-256; the app
and the helper, published into an empty folder; then PjPack.

The test updates the last published release (previous in docs\audit\lifecycle.json) to this build, so this build must be newer. While Directory.Build.props
still has the published version, the trial is built as the next one: the version is changed in the file, in the checkout GitHub made for this run. So it runs
only there. Writes the version it built to <Out>\version.txt.
#>
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -cne 'true' -or $env:RUNNER_ENVIRONMENT -cne 'github-hosted') {
    Write-Host 'This runs only on a machine GitHub made for the run: it may change the version in the checkout. Elsewhere, use PjPack trial.' -ForegroundColor Red
    exit 2
}
$root = Split-Path -Parent $PSScriptRoot
Set-Location -LiteralPath $root
function Invoke-Step([string]$What, [scriptblock]$Do) {
    Write-Host "== $What"
    & $Do
    if ($LASTEXITCODE -ne 0) { throw "$What ended with code $LASTEXITCODE" }
}
$ps51 = Join-Path ([Environment]::SystemDirectory) 'WindowsPowerShell\v1.0\powershell.exe'

$config = Get-Content -LiteralPath 'docs\audit\lifecycle.json' -Raw | ConvertFrom-Json
$propsPath = Join-Path $root ([string]$config.version.file)
$props = [IO.File]::ReadAllText($propsPath)
$line = [regex]::Match($props, [string]$config.version.pattern)
if (-not $line.Success) { throw "no version was found in $propsPath" }
$version = [Version]$line.Groups[1].Value
$published = [Version][string]$config.previous.version
if ($version -le $published) {
    $version = [Version]::new($published.Major, $published.Minor, $published.Build + 1)
    [IO.File]::WriteAllText($propsPath, $props.Remove($line.Groups[1].Index, $line.Groups[1].Length).Insert($line.Groups[1].Index, "$version"))
    Write-Host "The sources are still $($line.Groups[1].Value), and $published is published: this trial is built as $version."
}

Invoke-Step 'The sharing program' { & $ps51 -NoProfile -ExecutionPolicy Bypass -File 'snowflake\build.ps1' -Check -NoTest }
Invoke-Step 'The elevated launcher' { & $ps51 -NoProfile -ExecutionPolicy Bypass -File 'lib\sgc-shared\src\Sgc.Launcher\build.ps1' -Check -NoTest }
$work = Join-Path $env:RUNNER_TEMP 'pj-trial'
Invoke-Step 'The app and the helper' {
    & dotnet publish 'src\PuddleJumper.App' -c Release -p:ReleasePublish=true -p:UseArtifactsOutput=true "-p:ArtifactsPath=$work\artifacts" -o "$work\publish" --nologo
}
Invoke-Step 'The setup program, a trial' { & dotnet run -c Release --project 'tools\PjPack' -- trial --version "$version" --publish "$work\publish" --out $Out --work "$work\pack" }
[IO.File]::WriteAllText((Join-Path $Out 'version.txt'), "$version")
exit 0
