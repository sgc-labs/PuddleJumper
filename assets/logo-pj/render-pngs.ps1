# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Renders each .ico entry PNG into png\ at its exact pixel size with headless Edge (device scale 1, transparent page), then crops.
# 16-24 come from the tiled mark-N-tile.svg (never the no-tile tray marks), 32 from mark-32.svg, 48 from mark-48.svg,
# and 40, 64, 128 and 256 from mark.svg.
param([string]$Dir = $PSScriptRoot)
Add-Type -AssemblyName System.Drawing
$list = @(@(16,'mark-16-tile.svg'),@(20,'mark-20-tile.svg'),@(24,'mark-24-tile.svg'),@(32,'mark-32.svg'),@(40,'mark.svg'),@(48,'mark-48.svg'),@(64,'mark.svg'),@(128,'mark.svg'),@(256,'mark.svg'))
$out = Join-Path $Dir 'png'; New-Item -ItemType Directory -Force $out | Out-Null
$x = 0; $pos = @(); $imgs = ''
foreach ($e in $list) { $imgs += "<img src='$($e[1])' style='position:absolute;left:${x}px;top:0;width:$($e[0])px;height:$($e[0])px'>"; $pos += ,@($e[0], $x); $x += $e[0] + 8 }
$page = Join-Path $Dir '_render.html'; $shot = Join-Path $Dir '_render.png'; $prof = Join-Path $Dir '.edge'
"<!doctype html><html><head><style>html,body{margin:0;background:transparent}</style></head><body>$imgs</body></html>" | Set-Content $page
$url = 'file:///' + ($page -replace '\\','/')
$old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
& "C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe" --headless=new --disable-gpu --force-device-scale-factor=1 --hide-scrollbars "--user-data-dir=$prof" --default-background-color=00000000 "--screenshot=$shot" "--window-size=$($x + 20),300" $url 2>$null | Out-Null
$ErrorActionPreference = $old
$src = [System.Drawing.Bitmap]::new($shot)
foreach ($p in $pos) {
    $n = $p[0]; $c = $src.Clone([System.Drawing.Rectangle]::new($p[1], 0, $n, $n), [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $c.Save((Join-Path $out "icon-$n.png"), [System.Drawing.Imaging.ImageFormat]::Png); $c.Dispose()
}
$src.Dispose(); Remove-Item $page, $shot
