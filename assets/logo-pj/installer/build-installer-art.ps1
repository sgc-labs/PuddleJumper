# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Renders dialog.svg and banner.svg to the 24-bit BMPs the MSI's pages use (dialog.bmp 493 x 312, banner.bmp 493 x 58), with headless Edge at scale 1.
# Run from anywhere: powershell -NoProfile -ExecutionPolicy Bypass -File assets\logo-pj\installer\build-installer-art.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$edge = 'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
$profileDir = Join-Path $PSScriptRoot '.edge'
function Convert-SvgToBmp([string]$name, [int]$width, [int]$height) {
    $svg = Join-Path $PSScriptRoot "$name.svg"
    $png = Join-Path ([IO.Path]::GetTempPath()) ("pj-art-" + [guid]::NewGuid().ToString('N') + '.png')
    $page = [IO.Path]::ChangeExtension($png, '.html')
    $svgUrl = 'file:///' + ($svg -replace '\\', '/')
    # a page with no margin, so the screenshot is the picture pixel for pixel
    Set-Content -Path $page -Encoding UTF8 -Value "<!DOCTYPE html><html><head><style>html,body{margin:0;padding:0;overflow:hidden}img{display:block}</style></head><body><img src=`"$svgUrl`" width=`"$width`" height=`"$height`"></body></html>"
    try {
        $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
        & $edge --headless=new --disable-gpu --force-device-scale-factor=1 --hide-scrollbars "--user-data-dir=$profileDir" --default-background-color=FFFFFFFF "--screenshot=$png" "--window-size=$width,$height" --virtual-time-budget=3000 --allow-file-access-from-files ('file:///' + ($page -replace '\\', '/')) 2>$null | Out-Null
        $ErrorActionPreference = $old
        if (-not (Test-Path $png)) { throw "Edge made no picture of $name.svg" }
        $source = [System.Drawing.Image]::FromFile($png)
        try {
            if ($source.Width -ne $width -or $source.Height -ne $height) { throw "$name.svg rendered at $($source.Width) x $($source.Height), not $width x $height" }
            $bmp = New-Object System.Drawing.Bitmap $width, $height, ([System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
            $g = [System.Drawing.Graphics]::FromImage($bmp); $g.DrawImage($source, 0, 0, $width, $height); $g.Dispose()
            $bmp.Save((Join-Path $PSScriptRoot "$name.bmp"), [System.Drawing.Imaging.ImageFormat]::Bmp); $bmp.Dispose()
        } finally { $source.Dispose() }
        "$name.bmp $width x $height, 24-bit"
    } finally { Remove-Item $png, $page -ErrorAction SilentlyContinue }
}
try {
    Convert-SvgToBmp 'dialog' 493 312
    Convert-SvgToBmp 'banner' 493 58
} finally { Remove-Item $profileDir -Recurse -Force -ErrorAction SilentlyContinue }
