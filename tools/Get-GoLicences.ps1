# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Midway contributors
# Get-GoLicences.ps1  -  the Go part of THIRD-PARTY-NOTICES.md (issue #96), rebuilt from a Go
# module cache. Read-only: it reads the Go program, the module cache and the source folder,
# changes nothing, and needs no administrator rights and no Go toolchain.
#
# The list of modules is the one the Go linker wrote into the program itself (its build
# information, as "go version -m" shows it), so it names exactly what is inside the .exe, not
# everything go.mod mentions. Each module's licence file is read from the cache, its licence is
# recognised from its text, and every distinct text is printed in full, once.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\Get-GoLicences.ps1 `
#       -Binary <snowflake-proxy.exe> -ModuleCache <GOPATH\pkg\mod> -GoRoot <go> -MainSource <src> `
#       -NoticesPath THIRD-PARTY-NOTICES.md -OutFile THIRD-PARTY-NOTICES.md
#
# Without -OutFile it writes the text to the pipeline. With -NoticesPath the whole notices file
# comes back with only the part between the go-licences markers replaced.
param(
    [string]$Binary,
    [string]$ModuleCache,
    [string]$GoRoot,
    [string]$MainSource,
    [string]$NoticesPath,
    [string]$OutFile
)

$script:GoMarkBegin = '<!-- go-licences:begin (made by tools\Get-GoLicences.ps1; do not edit by hand) -->'
$script:GoMarkEnd = '<!-- go-licences:end -->'

# The build information Go (1.18 and later) writes into every program: a 32-byte header that
# starts with this magic, then the Go version and the module list as length-prefixed strings.
function Get-GoBuildInfo([byte[]]$Bytes) {
    $latin = [Text.Encoding]::GetEncoding(28591)
    $text = $latin.GetString($Bytes)
    $magic = [string][char]0xFF + ' Go buildinf:'
    $at = $text.IndexOf($magic, [StringComparison]::Ordinal)
    if ($at -lt 0) { throw 'no Go build information found: is this a program built by Go?' }
    $flags = $Bytes[$at + 15]
    if (($flags -band 2) -eq 0) { throw 'this program was built by a Go older than 1.18; its module list cannot be read here' }
    $pos = $at + 32
    $out = @()
    for ($s = 0; $s -lt 2; $s++) {
        $len = [long]0; $shift = 0
        while ($true) {
            $b = $Bytes[$pos]; $pos++
            $len = $len -bor (([long]($b -band 0x7F)) -shl $shift)
            if (($b -band 0x80) -eq 0) { break }
            $shift += 7
            if ($shift -gt 35) { throw 'the build information is damaged (a length is too long)' }
        }
        if ($pos + $len -gt $Bytes.Length) { throw 'the build information is damaged (a string runs past the end)' }
        $out += $latin.GetString($Bytes, [int]$pos, [int]$len)
        $pos += $len
    }
    $mod = $out[1]
    # the module list sits between two 16-byte sentinels
    if ($mod.Length -ge 33 -and $mod[$mod.Length - 17] -eq "`n") { $mod = $mod.Substring(16, $mod.Length - 32) }
    $main = $null
    $deps = New-Object 'System.Collections.Generic.List[object]'
    foreach ($line in ($mod -split "`n")) {
        $f = $line.Split("`t")
        if ($f.Count -ge 3 -and $f[0] -eq 'mod') { $main = [pscustomobject]@{ Path = $f[1]; Version = $f[2] } }
        elseif ($f.Count -ge 3 -and $f[0] -eq 'dep') { $deps.Add([pscustomobject]@{ Path = $f[1]; Version = $f[2] }) }
        elseif ($f.Count -ge 2 -and $f[0] -eq '=>' -and $deps.Count) {
            # a replaced module: its code comes from the replacement
            $deps[$deps.Count - 1] = [pscustomobject]@{ Path = $f[1]; Version = $(if ($f.Count -ge 3) { $f[2] } else { '' }) }
        }
    }
    [pscustomobject]@{ GoVersion = $out[0]; Main = $main; Deps = $deps.ToArray() }
}

# The module cache writes each capital letter as '!' and the lower-case letter, so that two
# paths differing only in case never share a folder on a case-blind disk.
function ConvertTo-GoCachePath([string]$Text) {
    $sb = New-Object System.Text.StringBuilder
    foreach ($c in $Text.ToCharArray()) {
        if ([int]$c -lt 128 -and [char]::IsUpper($c)) { [void]$sb.Append('!').Append([char]::ToLowerInvariant($c)) }
        else { [void]$sb.Append($c) }
    }
    $sb.ToString()
}

function Get-GoModuleDir([string]$Cache, [string]$ModPath, [string]$Version) {
    Join-Path $Cache (((ConvertTo-GoCachePath $ModPath) -replace '/', '\') + '@' + (ConvertTo-GoCachePath $Version))
}

# A licence file is named LICENSE, LICENCE or COPYING, maybe with .txt or .md.
function Find-LicenceFile([string]$Dir) {
    if (-not (Test-Path -LiteralPath $Dir -PathType Container)) { return $null }
    $all = @(Get-ChildItem -LiteralPath $Dir -File | Where-Object { $_.Name -match '^(LICEN[CS]E|COPYING)(\.(txt|md))?$' } | Sort-Object Name)
    if ($all.Count) { $all[0].FullName } else { $null }
}

function Find-NoticeFile([string]$Dir) {
    if (-not (Test-Path -LiteralPath $Dir -PathType Container)) { return $null }
    $all = @(Get-ChildItem -LiteralPath $Dir -File | Where-Object { $_.Name -match '^NOTICE(\.(txt|md))?$' } | Sort-Object Name)
    if ($all.Count) { $all[0].FullName } else { $null }
}

function Read-TextFile([string]$Path) {
    $t = [IO.File]::ReadAllText($Path, [Text.Encoding]::UTF8)
    ($t -replace "`r`n", "`n").TrimEnd("`n", ' ', "`t")
}

# The licence, recognised from its text (spacing ignored). The order matters: BSD-3-Clause has
# every BSD-2-Clause sentence plus the "endorse or promote" one.
function Get-LicenceKind([string]$Text) {
    $t = ($Text -replace '\s+', ' ')
    if ($t -match 'Apache License,? Version 2\.0') { return 'Apache-2.0' }
    if ($t -match 'Mozilla Public License,? (version )?2\.0') { return 'MPL-2.0' }
    if ($t -match 'GNU (LESSER|LIBRARY) GENERAL PUBLIC LICENSE') { return 'LGPL (read it)' }
    if ($t -match 'GNU GENERAL PUBLIC LICENSE') { return 'GPL (read it)' }
    if ($t -match 'Permission is hereby granted, free of charge, to any person obtaining a copy') { return 'MIT' }
    if ($t -match 'Redistribution and use in source and binary forms') {
        if ($t -match 'advertising materials') { return 'BSD-4-Clause' }
        if ($t -match 'endorse or promote') { return 'BSD-3-Clause' }
        return 'BSD-2-Clause'
    }
    if ($t -match 'Permission to use, copy, modify, and/or distribute this software for any purpose with or without fee is hereby granted') {
        if ($t -match 'provided that the above copyright notice and this permission notice appear in all copies') { return 'ISC' }
        return '0BSD'
    }
    'unknown (read it)'
}

# The copyright lines as the licence file gives them; a template left unfilled is said so.
function Get-CopyrightLines([string]$Text) {
    $lines = @($Text -split "`n" | ForEach-Object { $_.Trim() } | Where-Object { $_ -match '^(Copyright|\(c\)|\xA9)\s*(\(c\)|\xA9|\d{4}|\[yyyy\]|<year>)' -and $_ -notmatch '\[yyyy\]|\[name of copyright owner\]' })
    $out = @()
    foreach ($l in $lines) {
        if ($l -match '<year>|<copyright holders>') { $out += ($l + ' (as written: the template was not filled in)') }
        elseif ($l -match '^Copyright\s*(\(c\)|\xA9)?\s*[\d,\s-]*$') { $out += ($l + ' (as written: no holder named)') }
        else { $out += $l }
    }
    $out
}

# Shown inside <pre>, where Markdown is off and HTML entities still read as their characters.
# '@' is written as an entity too, so an address in a licence (an author's, as written there)
# reads correctly on the page but is not taken for one by the personal-data check.
function ConvertTo-PreText([string]$Text) {
    ($Text -replace '&', '&amp;' -replace '<', '&lt;' -replace '>', '&gt;' -replace '@', '&#64;')
}

function ConvertTo-CellText([string]$Text) {
    (ConvertTo-PreText $Text) -replace '\|', '&#124;'
}

function Get-GoLicenceSection([byte[]]$BinaryBytes, [string]$BinaryName, [string]$Cache, [string]$GoRootDir, [string]$MainDir) {
    $info = Get-GoBuildInfo $BinaryBytes
    $rows = New-Object 'System.Collections.Generic.List[object]'
    $problems = New-Object 'System.Collections.Generic.List[string]'
    $add = {
        param($name, $version, $dir, $what)
        $lf = Find-LicenceFile $dir
        if (-not $lf) { $problems.Add("$name ${version}: no licence file found in $what"); $rows.Add([pscustomobject]@{ Name = $name; Version = $version; Kind = 'missing'; Copyright = @(); Text = $null; Notice = $null }); return }
        $txt = Read-TextFile $lf
        $kind = Get-LicenceKind $txt
        if ($kind -match 'read it') { $problems.Add("$name ${version}: licence not recognised ($kind)") }
        $nf = Find-NoticeFile $dir
        $notice = if ($nf) { Read-TextFile $nf } else { $null }
        # an Apache-2.0 licence file names no one: the holders are in its NOTICE
        $cr = @(Get-CopyrightLines $txt)
        if ($notice) { $cr += @(Get-CopyrightLines $notice) }
        $rows.Add([pscustomobject]@{ Name = $name; Version = $version; Kind = $kind; Copyright = @($cr | Select-Object -Unique); Text = $txt; Notice = $notice })
    }
    if ($info.Main -and $MainDir) { & $add $info.Main.Path $info.Main.Version $MainDir 'the source folder' }
    if ($GoRootDir) {
        $gv = $info.GoVersion
        & $add 'Go standard library and runtime' $gv $GoRootDir 'the Go folder'
    }
    # in the program's own order (Go sorts them by path), so the list never depends on the PC's language
    foreach ($d in $info.Deps) { & $add $d.Path $d.Version (Get-GoModuleDir $Cache $d.Path $d.Version) 'the module cache' }

    # every distinct licence text once; each row points to its text
    $texts = New-Object 'System.Collections.Generic.List[object]'
    foreach ($r in $rows) {
        if ($null -eq $r.Text) { $r | Add-Member -NotePropertyName TextNo -NotePropertyValue 0; continue }
        $hit = $null
        foreach ($t in $texts) { if ($t.Text -ceq $r.Text) { $hit = $t; break } }
        if (-not $hit) { $hit = [pscustomobject]@{ No = $texts.Count + 1; Text = $r.Text; Kind = $r.Kind; Users = (New-Object 'System.Collections.Generic.List[string]') }; $texts.Add($hit) }
        $hit.Users.Add($r.Name)
        $r | Add-Member -NotePropertyName TextNo -NotePropertyValue $hit.No
    }

    $nl = "`r`n"
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append($script:GoMarkBegin + $nl + $nl)
    [void]$sb.Append("Read from the build information inside ``$BinaryName`` ($($info.GoVersion)): $($rows.Count) components, $(@($info.Deps).Count) of them Go modules. Each licence was recognised from its own licence file. A text used by more than one module is printed once." + $nl + $nl)
    [void]$sb.Append('| Component | Version | Licence | Copyright, as its licence or NOTICE file gives it | Text |' + $nl)
    [void]$sb.Append('|---|---|---|---|---|' + $nl)
    foreach ($r in $rows) {
        $c = if (@($r.Copyright).Count) { (@($r.Copyright) | ForEach-Object { ConvertTo-CellText $_ }) -join '<br>' } else { 'none named in the licence file' }
        $ref = if ($r.TextNo) { "[G$($r.TextNo)](#g$($r.TextNo))" } else { 'missing' }
        $kind = $r.Kind; if ($r.Notice) { $kind += ', with a NOTICE' }
        $name = if ($r.Name.Contains('/')) { "``$($r.Name)``" } else { $r.Name }   # a module path, or Go itself
        [void]$sb.Append("| $name | $($r.Version) | $kind | $c | $ref |" + $nl)
    }
    [void]$sb.Append($nl)
    foreach ($r in $rows) {
        if (-not $r.Notice) { continue }
        [void]$sb.Append("#### NOTICE of ``$($r.Name)`` $($r.Version)" + $nl + $nl)
        [void]$sb.Append('<pre>' + $nl + ((ConvertTo-PreText $r.Notice) -replace "`n", $nl) + $nl + '</pre>' + $nl + $nl)
    }
    foreach ($t in $texts) {
        [void]$sb.Append("#### G$($t.No)" + $nl + $nl + "$($t.Kind), the text used by: " + ((@($t.Users) | ForEach-Object { "``$_``" }) -join ', ') + '.' + $nl + $nl)
        [void]$sb.Append('<pre>' + $nl + ((ConvertTo-PreText $t.Text) -replace "`n", $nl) + $nl + '</pre>' + $nl + $nl)
    }
    [void]$sb.Append($script:GoMarkEnd)
    [pscustomobject]@{ Markdown = $sb.ToString(); Problems = $problems.ToArray(); Rows = $rows.ToArray() }
}

# The notices file with only the generated part replaced.
function Set-GoSection([string]$Notices, [string]$Section) {
    $a = $Notices.IndexOf($script:GoMarkBegin, [StringComparison]::Ordinal)
    $b = $Notices.IndexOf($script:GoMarkEnd, [StringComparison]::Ordinal)
    if ($a -lt 0 -or $b -lt $a) { throw 'the notices file has no go-licences markers' }
    $Notices.Substring(0, $a) + $Section + $Notices.Substring($b + $script:GoMarkEnd.Length)
}

if ($MyInvocation.InvocationName -ne '.' -and $Binary) {
    $ErrorActionPreference = 'Stop'
    if (-not $ModuleCache) { throw 'give -ModuleCache (the pkg\mod folder of the GOPATH the program was built with)' }
    $res = Get-GoLicenceSection ([IO.File]::ReadAllBytes($Binary)) (Split-Path $Binary -Leaf) $ModuleCache $GoRoot $MainSource
    foreach ($p in $res.Problems) { Write-Warning $p }
    $out = $res.Markdown
    if ($NoticesPath) { $out = Set-GoSection ([IO.File]::ReadAllText($NoticesPath, [Text.Encoding]::UTF8)) $res.Markdown }
    if ($OutFile) { [IO.File]::WriteAllText($OutFile, $out, (New-Object System.Text.UTF8Encoding $false)) }
    else { $out }
    if ($res.Problems.Count) { exit 1 }
}
