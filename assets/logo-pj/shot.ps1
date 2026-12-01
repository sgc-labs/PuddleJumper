# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Screenshots an HTML page with headless Edge (device scale 1). Usage: shot.ps1 page.html out.png W H [transparent]
param([string]$Page, [string]$Out, [int]$W = 1200, [int]$H = 900, [switch]$Transparent)
$prof = Join-Path $PSScriptRoot '.edge'
$url = 'file:///' + (((Resolve-Path $Page).Path) -replace '\\', '/')
$bg = if ($Transparent) { '--default-background-color=00000000' } else { '--default-background-color=FF2A2D31' }
$old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
& "C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe" --headless=new --disable-gpu --force-device-scale-factor=1 --hide-scrollbars "--user-data-dir=$prof" $bg "--screenshot=$Out" "--window-size=$W,$H" --virtual-time-budget=3000 $url 2>$null | Out-Null
$ErrorActionPreference = $old
