# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Get-GoLicences.ps1  -  the licences of everything inside a Go program (issue sgc-labs/Chappaai#96): the Go part of
# THIRD-PARTY-NOTICES.md, or a plain-text notices file to ship beside the program. Read-only: it
# reads the Go program, the module cache, the Go folder and the source folder, changes nothing but
# the -OutFile it is given, and needs no administrator rights and no Go toolchain.
#
# The list of modules is the one the Go linker wrote into the program itself (its build
# information, as "go version -m" shows it), so it names exactly the modules inside the .exe, not
# everything go.mod mentions. Each module's licence file is read from the cache, its licence is
# recognised from its text, and every distinct text is printed in full, once. A licence file in a
# folder below a module's top folder covers that folder's code: it gets a row of its own when its
# text differs and the folder's package is named inside the program, and the rest are listed as
# left out, so nothing is dropped without a word.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\Get-GoLicences.ps1 `
#       -Binary <program.exe> -ModuleCache <GOPATH\pkg\mod> -GoRoot <go> (-MainSource <src> | -OwnMain) `
#       [-Format Markdown | Text] [-NoticesPath THIRD-PARTY-NOTICES.md] [-OutFile <file>]
#
# -MainSource lists the main module from its source folder (a program built from someone else's
# source); -OwnMain says the main module is this project's own code, under this project's licence,
# so it is not a third-party part. One of the two is required, as is -GoRoot: Go's own licence goes
# with every Go program.
#
# Without -OutFile it writes the text to the pipeline. With -NoticesPath (Markdown only) the whole
# notices file comes back with only the part between the go-licences markers replaced. If any
# licence is missing or not recognised it says which, writes nothing, and exits 1.
param(
    [string]$Binary,
    [string]$ModuleCache,
    [string]$GoRoot,
    [string]$MainSource,
    [switch]$OwnMain,
    [ValidateSet('Markdown', 'Text')][string]$Format = 'Markdown',
    [string]$NoticesPath,
    [string]$OutFile
)

$script:GoMarkBegin = '<!-- go-licences:begin (made by tools\Get-GoLicences.ps1; do not edit by hand) -->'
$script:GoMarkEnd = '<!-- go-licences:end -->'
# Folders of the Go folder whose licence applies only when the program was built with a Go
# experiment turned on: crypto/internal/boring's covers BoringSSL, linked only with boringcrypto.
$script:GoRootOnlyWith = @{ 'crypto/internal/boring' = 'boringcrypto' }
# Licence files are named LICENSE, LICENCE, COPYING or UNLICENSE, maybe with a part after a '-' or
# '_' (LICENSE-MIT, LICENSE-APACHE for a module under two licences) and maybe with .txt, .md or
# .rst. Code files such as license.go never match.
$script:LicenceName = '^(UN)?(LICEN[CS]E|COPYING)([-_][A-Za-z0-9-]+)?(\.(txt|md|rst))?$'
$script:NoticeName = '^NOTICE(\.(txt|md))?$'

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
    $settings = @{}
    foreach ($line in ($mod -split "`n")) {
        $f = $line.Split("`t")
        if ($f.Count -ge 3 -and $f[0] -eq 'mod') { $main = [pscustomobject]@{ Path = $f[1]; Version = $f[2]; LocalDir = $null } }
        elseif ($f.Count -ge 3 -and $f[0] -eq 'dep') { $deps.Add([pscustomobject]@{ Path = $f[1]; Version = $f[2]; LocalDir = $null }) }
        elseif ($f.Count -ge 2 -and $f[0] -eq '=>' -and $deps.Count) {
            # a replaced module: its code comes from the replacement, which is either another
            # module (with a version) or a folder on the PC that built it (with none)
            $was = $deps[$deps.Count - 1]
            $ver = if ($f.Count -ge 3) { $f[2] } else { '' }
            if ($ver) { $deps[$deps.Count - 1] = [pscustomobject]@{ Path = $f[1]; Version = $ver; LocalDir = $null } }
            else { $deps[$deps.Count - 1] = [pscustomobject]@{ Path = $was.Path; Version = $was.Version; LocalDir = $f[1] } }
        }
        elseif ($f.Count -ge 2 -and $f[0] -eq 'build' -and $f[1].Contains('=')) {
            $i = $f[1].IndexOf('='); $settings[$f[1].Substring(0, $i)] = $f[1].Substring($i + 1)
        }
    }
    [pscustomobject]@{ GoVersion = $out[0]; Main = $main; Deps = $deps.ToArray(); Settings = $settings }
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

# A folder's licence files, the plain names first.
function Find-LicenceFiles([string]$Dir) {
    if (-not (Test-Path -LiteralPath $Dir -PathType Container)) { return @() }
    @(Get-ChildItem -LiteralPath $Dir -File | Where-Object { $_.Name -match $script:LicenceName } | Sort-Object { $_.BaseName.Length }, Name | ForEach-Object { $_.FullName })
}

function Find-LicenceFile([string]$Dir) {
    $all = @(Find-LicenceFiles $Dir)
    if ($all.Count) { $all[0] } else { $null }
}

function Find-NoticeFile([string]$Dir) {
    if (-not (Test-Path -LiteralPath $Dir -PathType Container)) { return $null }
    $all = @(Get-ChildItem -LiteralPath $Dir -File | Where-Object { $_.Name -match $script:NoticeName } | Sort-Object Name)
    if ($all.Count) { $all[0].FullName } else { $null }
}

# The folders below $Dir that hold a licence or NOTICE file of their own, as paths relative to
# $Dir with '/'. Go builds no package from a folder named testdata or starting with '.' or '_', so
# those are never entered; nor are the folders named in $Skip (relative paths).
function Get-NestedLicenceDirs([string]$Dir, [string[]]$Skip = @()) {
    $found = New-Object 'System.Collections.Generic.List[object]'
    if (-not (Test-Path -LiteralPath $Dir -PathType Container)) { return @() }
    $todo = New-Object 'System.Collections.Generic.Queue[object]'
    $todo.Enqueue(@($Dir, ''))
    while ($todo.Count) {
        $d = $todo.Dequeue()
        $items = @(Get-ChildItem -LiteralPath $d[0])
        if ($d[1] -and @($items | Where-Object { -not $_.PSIsContainer -and ($_.Name -match $script:LicenceName -or $_.Name -match $script:NoticeName) }).Count) { $found.Add([pscustomobject]@{ Rel = $d[1]; Dir = $d[0] }) }
        foreach ($sub in @($items | Where-Object { $_.PSIsContainer } | Sort-Object Name)) {
            if ($sub.Name -match '^[._]' -or $sub.Name -eq 'testdata') { continue }
            $rel = if ($d[1]) { $d[1] + '/' + $sub.Name } else { $sub.Name }
            if ($Skip -contains $rel) { continue }
            $todo.Enqueue(@($sub.FullName, $rel))
        }
    }
    $found.ToArray()
}

function Read-TextFile([string]$Path) {
    $t = [IO.File]::ReadAllText($Path, [Text.Encoding]::UTF8)
    ($t -replace "`r`n", "`n").TrimEnd("`n", ' ', "`t")
}

# The licence, recognised from its text (spacing ignored). The order matters: BSD-3-Clause has
# every BSD-2-Clause sentence plus the "endorse or promote" one, and ISC has every 0BSD sentence
# plus the "appear in all copies" one.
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
    if ($t -match 'This is free and unencumbered software released into the public domain') { return 'Unlicense' }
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

# Whether the program names a package at this import path (or one below it). Go keeps every
# function's full name, path included, even in a stripped program, for its stack traces.
function Test-GoPackageInside([string]$ProgramText, [string]$ImportPath) {
    $ProgramText.Contains($ImportPath + '.') -or $ProgramText.Contains($ImportPath + '/')
}

# The rows: one per module (and Go itself), plus one per folder or extra licence file whose own
# text differs from its module's. Throws when -GoRoot or the main module's handling is not given.
function Get-GoLicenceSection([byte[]]$BinaryBytes, [string]$BinaryName, [string]$Cache, [string]$GoRootDir, [string]$MainDir, [switch]$OwnMain) {
    if (-not $GoRootDir) { throw "give -GoRoot (the Go folder the program was built with): Go's own licence goes with every Go program" }
    $info = Get-GoBuildInfo $BinaryBytes
    if ($info.Main -and $OwnMain -and $MainDir) { throw 'give -MainSource or -OwnMain, not both' }
    if ($info.Main -and -not $OwnMain -and -not $MainDir) { throw "give -MainSource (the main module's source folder, to list its licence) or -OwnMain (the main module, $($info.Main.Path), is this project's own code)" }
    $programText = [Text.Encoding]::GetEncoding(28591).GetString($BinaryBytes)
    $rows = New-Object 'System.Collections.Generic.List[object]'
    $problems = New-Object 'System.Collections.Generic.List[string]'
    $leftOut = New-Object 'System.Collections.Generic.List[string]'
    $newRow = {
        param($name, $isPath, $version, $licFile, $noticeFile, $fallbackText)
        $txt = if ($licFile) { Read-TextFile $licFile } else { $fallbackText }
        $kind = Get-LicenceKind $txt
        if ($kind -match 'read it') { $problems.Add("$name ${version}: licence not recognised ($kind)") }
        $notice = if ($noticeFile) { Read-TextFile $noticeFile } else { $null }
        # an Apache-2.0 licence file names no one: the holders are in its NOTICE
        $cr = @(Get-CopyrightLines $txt)
        if ($notice) { $cr += @(Get-CopyrightLines $notice) }
        $r = [pscustomobject]@{ Name = $name; IsPath = $isPath; Version = $version; Kind = $kind; Copyright = @($cr | Select-Object -Unique); Text = $txt; Notice = $notice }
        $rows.Add($r)
        $r
    }
    $add = {
        param($name, $isPath, $version, $dir, $what, $importBase, [bool]$nested)
        $files = @(Find-LicenceFiles $dir)
        if (-not $files.Count) { $problems.Add("$name ${version}: no licence file found in $what"); $rows.Add([pscustomobject]@{ Name = $name; IsPath = $isPath; Version = $version; Kind = 'missing'; Copyright = @(); Text = $null; Notice = $null }); return }
        $nf = Find-NoticeFile $dir
        $top = & $newRow $name $isPath $version $files[0] $nf $null
        # a second licence file beside the first: a module under two licences
        foreach ($extra in @($files | Select-Object -Skip 1)) {
            if ((Read-TextFile $extra) -ceq $top.Text) { continue }
            [void](& $newRow "$name ($(Split-Path $extra -Leaf))" $isPath $version $extra $null $null)
        }
        # a folder below with a licence or NOTICE of its own covers that folder's code
        foreach ($sub in @(if ($nested) { Get-NestedLicenceDirs $dir })) {
            $slf = Find-LicenceFile $sub.Dir
            $snf = Find-NoticeFile $sub.Dir
            $stxt = if ($slf) { Read-TextFile $slf } else { $top.Text }
            $snotice = if ($snf) { Read-TextFile $snf } else { $null }
            if ($stxt -ceq $top.Text -and ($null -eq $snotice -or $snotice -ceq $top.Notice)) { continue }
            $import = if ($importBase) { $importBase + '/' + $sub.Rel } else { $sub.Rel }
            if (-not (Test-GoPackageInside $programText $import)) { $leftOut.Add($import); continue }
            $subName = if ($isPath) { $name + '/' + $sub.Rel } else { $name + ': ' + $sub.Rel }
            if ($slf) { [void](& $newRow $subName $isPath $version $slf $snf $null) }
            else { [void](& $newRow $subName $isPath $version $null $snf $top.Text) }
        }
    }
    if ($info.Main -and $MainDir) { & $add $info.Main.Path $true $info.Main.Version $MainDir 'the source folder' $info.Main.Path $true }
    # Go's own packages are under src; src\cmd is the toolchain, never linked into a program. A
    # licence that applies only with a Go experiment is skipped unless the program was built with it.
    $experiments = if ($info.Settings.ContainsKey('GOEXPERIMENT')) { $info.Settings['GOEXPERIMENT'] } else { '' }
    $goSkip = @('cmd') + @($script:GoRootOnlyWith.Keys | Where-Object { ($experiments -split ',') -notcontains $script:GoRootOnlyWith[$_] })
    & $add 'Go standard library and runtime' $false $info.GoVersion $GoRootDir 'the Go folder' '' $false
    $goTop = $rows[$rows.Count - 1]
    if ($goTop.Text) {
        # its folders below are checked from src, where the import paths start
        foreach ($sub in @(Get-NestedLicenceDirs (Join-Path $GoRootDir 'src') $goSkip)) {
            $slf = Find-LicenceFile $sub.Dir
            if (-not $slf -or (Read-TextFile $slf) -ceq $goTop.Text) { continue }
            if (-not (Test-GoPackageInside $programText $sub.Rel)) { $leftOut.Add($sub.Rel); continue }
            [void](& $newRow ('Go standard library and runtime: ' + $sub.Rel) $false $info.GoVersion $slf (Find-NoticeFile $sub.Dir) $null)
        }
    }
    # in the program's own order (Go sorts them by path), so the list never depends on the PC's language
    foreach ($d in $info.Deps) {
        if ($d.LocalDir) {
            $problems.Add("$($d.Path) $($d.Version): replaced by the folder $($d.LocalDir) on the PC that built the program, which is not in the module cache; give its licence by hand")
            $rows.Add([pscustomobject]@{ Name = $d.Path; IsPath = $true; Version = "$($d.Version), replaced by a local folder"; Kind = 'missing'; Copyright = @(); Text = $null; Notice = $null })
            continue
        }
        & $add $d.Path $true $d.Version (Get-GoModuleDir $Cache $d.Path $d.Version) 'the module cache' $d.Path $true
    }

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
    $model = [pscustomobject]@{
        BinaryName = $BinaryName; GoVersion = $info.GoVersion; Main = $info.Main; OwnMain = [bool]($OwnMain -and $info.Main)
        DepCount = @($info.Deps).Count; Rows = $rows.ToArray(); Texts = $texts.ToArray(); LeftOut = $leftOut.ToArray()
    }
    [pscustomobject]@{ Markdown = (Format-GoLicenceMarkdown $model); Text = (Format-GoLicenceText $model); Problems = $problems.ToArray(); Rows = $model.Rows; LeftOut = $model.LeftOut }
}

function Get-GoLicenceIntro($Model) {
    $s = "Read from the build information inside $($Model.BinaryName) ($($Model.GoVersion)): $($Model.DepCount) Go modules and Go itself"
    if ($Model.Main -and -not $Model.OwnMain) { $s += ", and the main module" }
    $s += ", in $(@($Model.Rows).Count) rows. Each licence was recognised from its own licence file. A text used by more than one row is printed once."
    if ($Model.OwnMain) { $s += " The main module, $($Model.Main.Path) $($Model.Main.Version), is this project's own code under this project's licence, so it is not listed." }
    $s
}

# A component's name in Markdown: an import path in code style, any words after it as they are.
function Format-GoRowName($Row) {
    $n = $Row.Name
    if ($Row.IsPath) { $i = $n.IndexOf(' ('); if ($i -gt 0) { return ('`' + $n.Substring(0, $i) + '`' + $n.Substring($i)) }; return ('`' + $n + '`') }
    $i = $n.IndexOf(': ')
    if ($i -gt 0) { return ($n.Substring(0, $i + 2) + '`' + $n.Substring($i + 2) + '`') }
    $n
}

function Format-GoLicenceMarkdown($Model) {
    $nl = "`r`n"
    $sb = New-Object System.Text.StringBuilder
    $code = { param($s) '`' + $s + '`' }
    $intro = (Get-GoLicenceIntro $Model).Replace(" $($Model.BinaryName) ", ' ' + (& $code $Model.BinaryName) + ' ')
    if ($Model.OwnMain) { $intro = $intro.Replace(" $($Model.Main.Path) ", ' ' + (& $code $Model.Main.Path) + ' ') }
    [void]$sb.Append($script:GoMarkBegin + $nl + $nl + $intro + $nl + $nl)
    [void]$sb.Append('| Component | Version | Licence | Copyright, as its licence or NOTICE file gives it | Text |' + $nl)
    [void]$sb.Append('|---|---|---|---|---|' + $nl)
    foreach ($r in $Model.Rows) {
        $c = if (@($r.Copyright).Count) { (@($r.Copyright) | ForEach-Object { ConvertTo-CellText $_ }) -join '<br>' } else { 'none named in the licence file' }
        $ref = if ($r.TextNo) { "[G$($r.TextNo)](#g$($r.TextNo))" } else { 'missing' }
        $kind = $r.Kind; if ($r.Notice) { $kind += ', with a NOTICE' }
        [void]$sb.Append("| $(Format-GoRowName $r) | $($r.Version) | $kind | $c | $ref |" + $nl)
    }
    [void]$sb.Append($nl)
    if (@($Model.LeftOut).Count) { [void]$sb.Append('Licence files in folders whose code is not inside this program were left out: ' + ((@($Model.LeftOut) | ForEach-Object { & $code $_ }) -join ', ') + '.' + $nl + $nl) }
    foreach ($r in $Model.Rows) {
        if (-not $r.Notice) { continue }
        [void]$sb.Append("#### NOTICE of $(Format-GoRowName $r) $($r.Version)" + $nl + $nl)
        [void]$sb.Append('<pre>' + $nl + ((ConvertTo-PreText $r.Notice) -replace "`n", $nl) + $nl + '</pre>' + $nl + $nl)
    }
    foreach ($t in $Model.Texts) {
        [void]$sb.Append("#### G$($t.No)" + $nl + $nl + "$($t.Kind), the text used by: " + ((@($t.Users) | ForEach-Object { "``$_``" }) -join ', ') + '.' + $nl + $nl)
        [void]$sb.Append('<pre>' + $nl + ((ConvertTo-PreText $t.Text) -replace "`n", $nl) + $nl + '</pre>' + $nl + $nl)
    }
    [void]$sb.Append($script:GoMarkEnd)
    $sb.ToString()
}

# Plain text, to ship beside the program: every licence and NOTICE exactly as written.
function Format-GoLicenceText($Model) {
    $nl = "`r`n"
    $rule = '-' * 72
    $sb = New-Object System.Text.StringBuilder
    [void]$sb.Append("Third-party notices for $($Model.BinaryName)" + $nl + $nl + (Get-GoLicenceIntro $Model) + $nl + $nl)
    foreach ($r in $Model.Rows) {
        [void]$sb.Append("$($r.Name) $($r.Version)" + $nl)
        $lic = if ($r.TextNo) { "$($r.Kind), text $($r.TextNo) below" } else { "$($r.Kind): no licence file" }
        if ($r.Notice) { $lic += ', with a NOTICE below' }
        [void]$sb.Append("  Licence: $lic" + $nl)
        foreach ($c in @($r.Copyright)) { [void]$sb.Append("  $c" + $nl) }
        [void]$sb.Append($nl)
    }
    if (@($Model.LeftOut).Count) { [void]$sb.Append('Licence files in folders whose code is not inside this program were left out: ' + (@($Model.LeftOut) -join ', ') + '.' + $nl + $nl) }
    foreach ($r in $Model.Rows) {
        if (-not $r.Notice) { continue }
        [void]$sb.Append($rule + $nl + "NOTICE of $($r.Name) $($r.Version)" + $nl + $rule + $nl + $nl + ($r.Notice -replace "`n", $nl) + $nl + $nl)
    }
    foreach ($t in $Model.Texts) {
        [void]$sb.Append($rule + $nl + "Text $($t.No): $($t.Kind), used by " + (@($t.Users) -join ', ') + $nl + $rule + $nl + $nl + ($t.Text -replace "`n", $nl) + $nl + $nl)
    }
    $sb.ToString().TrimEnd() + $nl
}

# The notices file with only the generated part replaced.
function Set-GoSection([string]$Notices, [string]$Section) {
    $a = $Notices.IndexOf($script:GoMarkBegin, [StringComparison]::Ordinal)
    $b = $Notices.IndexOf($script:GoMarkEnd, [StringComparison]::Ordinal)
    if ($a -lt 0 -or $b -lt $a) { throw 'the notices file has no go-licences markers' }
    $Notices.Substring(0, $a) + $Section + $Notices.Substring($b + $script:GoMarkEnd.Length)
}

# The whole run. Paths are resolved against PowerShell's current folder, not the process's. If any
# licence is missing or not recognised, -OutFile is left as it was. Returns the text to show (when
# there is no -OutFile) and the exit code.
function Invoke-GoLicences([string]$Binary, [string]$ModuleCache, [string]$GoRoot, [string]$MainSource, [switch]$OwnMain, [string]$Format = 'Markdown', [string]$NoticesPath, [string]$OutFile) {
    if (-not $Binary) { throw 'give -Binary (the Go program to list)' }
    if (-not $ModuleCache) { throw 'give -ModuleCache (the pkg\mod folder of the GOPATH the program was built with)' }
    if ($Format -notin 'Markdown', 'Text') { throw "-Format is Markdown or Text, not $Format" }
    if ($NoticesPath -and $Format -ne 'Markdown') { throw '-NoticesPath works with -Format Markdown only: the markers are Markdown comments' }
    $full = { param($p) if ($p) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($p) } else { $p } }
    $binPath = & $full $Binary
    $res = Get-GoLicenceSection ([IO.File]::ReadAllBytes($binPath)) (Split-Path $binPath -Leaf) (& $full $ModuleCache) (& $full $GoRoot) (& $full $MainSource) -OwnMain:$OwnMain
    foreach ($p in $res.Problems) { Write-Warning $p }
    $out = if ($Format -eq 'Text') { $res.Text } else { $res.Markdown }
    if ($NoticesPath) { $out = Set-GoSection ([IO.File]::ReadAllText((& $full $NoticesPath), [Text.Encoding]::UTF8)) $res.Markdown }
    if ($res.Problems.Count) {
        if ($OutFile) { Write-Warning "$OutFile was left as it was" }
        return [pscustomobject]@{ Output = $(if ($OutFile) { $null } else { $out }); ExitCode = 1; Problems = $res.Problems }
    }
    $outPath = & $full $OutFile
    if ($outPath) { [IO.File]::WriteAllText($outPath, $out, (New-Object System.Text.UTF8Encoding $false)); $out = $null }
    [pscustomobject]@{ Output = $out; ExitCode = 0; Problems = $res.Problems }
}

if ($MyInvocation.InvocationName -ne '.' -and $Binary) {
    $ErrorActionPreference = 'Stop'
    $run = Invoke-GoLicences -Binary $Binary -ModuleCache $ModuleCache -GoRoot $GoRoot -MainSource $MainSource -OwnMain:$OwnMain -Format $Format -NoticesPath $NoticesPath -OutFile $OutFile
    if ($null -ne $run.Output) { $run.Output }
    exit $run.ExitCode
}
