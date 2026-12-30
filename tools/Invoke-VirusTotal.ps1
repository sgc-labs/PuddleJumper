# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# Invoke-VirusTotal.ps1 - the release's antivirus check on VirusTotal (issue #3): each file is looked up by its SHA-256, uploaded only if VirusTotal has
# no finished scan of it, waited for until its analysis is "completed", and every engine that flags it is listed. With -Comment, each file's page gets one comment
# saying what the file is and where it comes from (not again if it already has that comment). With -Rescan, a file VirusTotal already has is scanned again
# (its Reanalyse), so the verdicts are today's: use it for a release, and after an antivirus company has answered a false-positive report. The free
# API's rescans can wait in VirusTotal's queue for hours: one still waiting after -WaitMinutes shows the file's last scan, and the Scanned column says when.
# A last scan from the past two days may not have ended, and VirusTotal does not say: the file is scanned again unasked, and only that new scan counts.
# Nothing is called clean without a finished scan: a file with none, or with answers from fewer than 40 engines, ends the script with "Not finished" and exit
# code 1. A detection seen anywhere counts, also in a new scan that has not ended, on the file's page, or in the last scan of an engine that gives no answer now.
# "0 of 60" counts the engines that finished checking the file, not those that failed, ran out of time or cannot read such a file.
# A folder may hold only files: one with folders in it, or with nothing in it, is refused rather than partly checked.
# Only release files: an upload is shared with the security companies, so test builds stay off VirusTotal.
# VirusTotal does not remove detections: each company is asked itself (contacts: https://docs.virustotal.com/docs/contributors).
# The API key is read from the user environment variable VT_API_KEY and is never printed, written anywhere or put on a program's command line (curl.exe
# gets it through its standard input). Set it once, in PowerShell 7:
#   [Environment]::SetEnvironmentVariable('VT_API_KEY', (Read-Host 'VirusTotal API key' -MaskInput), 'User')
# The free Public API allows 4 requests a minute and 500 a day, so every request waits until 15.5 s after the last one; uploads go through curl.exe
# (in Windows since Windows 10 1803), and files over 32 MB through the upload URL VirusTotal gives for them. An upload is shared with the security companies.
# Usage: .\tools\Invoke-VirusTotal.ps1 -Path <files and folders> [-Version 0.9.0] [-Comment] [-Rescan] [-Out report.md] [-WaitMinutes 40]
# Exit code: 0 nothing is flagged, 2 at least one engine flags a file, 1 it could not finish.
param(
    [Parameter(Mandatory)][string[]]$Path,
    [string]$Version,
    [switch]$Comment,
    [switch]$Rescan,
    [string]$Out,
    [int]$WaitMinutes = 40
)
$ErrorActionPreference = 'Stop'
$api = 'https://www.virustotal.com/api/v3'
$repoUrl = 'https://github.com/sgc-labs/PuddleJumper'
$key = [Environment]::GetEnvironmentVariable('VT_API_KEY', 'User')

# what each program is, for the comment
$roles = @{
    'PuddleJumper.App.exe'             = 'the app'
    'PuddleJumper.Elevated.exe'        = 'the launcher that starts its administrator helper'
    'PuddleJumper.Elevated.Helper.exe' = 'its administrator helper'
    'sgc-snowflake.exe'                = "its proxy program, built on the Tor Project's Snowflake code"
    'PuddleJumper.Setup.exe'           = 'its setup window'
}

$script:last = [DateTime]::MinValue
function Wait-Turn {
    $wait = 15.5 - ([DateTime]::UtcNow - $script:last).TotalSeconds
    if ($wait -gt 0) { Start-Sleep -Milliseconds ([int]($wait * 1000)) }
    $script:last = [DateTime]::UtcNow
}

# An answer with a field whose name is empty comes back from Invoke-RestMethod as text, not parsed: the field gets a name, and it is parsed here.
# In JSON only a name can be "" right after { or a comma with a colon behind it: a quote inside a text has a backslash.
function Read-Answer($Answer, [string]$From) {
    if ($Answer -is [string]) {
        try { $Answer = [regex]::Replace($Answer, '(?<=[{,]\s*)""(?=\s*:)', '"(no name)"') | ConvertFrom-Json } catch { $Answer = $null }
    }
    if ($Answer -isnot [Management.Automation.PSCustomObject]) { throw "VirusTotal's answer to $From could not be read." }
    return $Answer
}

# One request. Returns the parsed answer, or, only where the caller says it may be missing, $null for 404 (VirusTotal does not have it).
# Anything else stops the script, naming the status, never the key.
function Invoke-Vt([string]$Method, [string]$Uri, [string]$Body, [switch]$MayBeMissing) {
    Wait-Turn
    $from = "$Method $(($Uri -split '\?')[0])"
    try {
        $answer = if ($Body) { Invoke-RestMethod -Method $Method -Uri $Uri -Headers @{ 'x-apikey' = $key } -ContentType 'application/json' -Body $Body -TimeoutSec 120 }
        else { Invoke-RestMethod -Method $Method -Uri $Uri -Headers @{ 'x-apikey' = $key } -TimeoutSec 120 }
    } catch {
        $code = 0
        if ($_.Exception.Response) { $code = [int]$_.Exception.Response.StatusCode }
        if ($code -eq 404 -and $MayBeMissing) { return $null }
        throw "VirusTotal answered $code to $from"
    }
    return Read-Answer $answer $from
}

function Send-File([IO.FileInfo]$File) {
    $url = "$api/files"
    if ($File.Length -gt 32MB) { $url = (Invoke-Vt GET "$api/files/upload_url").data }
    Wait-Turn
    # The key goes to curl through its standard input (-H @- reads the header from there), never on its command line, which any program on this PC can read (#227).
    # No quotes inside file=@...: Windows PowerShell 5.1 drops them, and curl takes the spaces as they are.
    # From a UTF-8 console Windows PowerShell puts a byte order mark before the key, which VirusTotal refuses: not while curl reads it.
    $was = [Console]::InputEncoding
    try {
        [Console]::InputEncoding = New-Object Text.UTF8Encoding $false
        $answer = "x-apikey: $key" | & curl.exe -sS --max-time 3600 -H '@-' -F "file=@$($File.FullName)" $url 2>&1 | Out-String
    } finally { [Console]::InputEncoding = $was }
    try { $parsed = $answer | ConvertFrom-Json } catch { $parsed = $null }
    if (-not $parsed -or -not $parsed.data.id) { throw "VirusTotal did not take $($File.Name): $($answer.Substring(0, [Math]::Min(200, $answer.Length)))" }
    return $parsed.data.id
}

# VirusTotal can answer 404 for an analysis it has only just made, so it is asked a few times (Wait-Turn is between them)
function Get-Analysis([string]$Id) {
    foreach ($try in 1..5) {
        $answer = Invoke-Vt GET "$api/analyses/$Id" -MayBeMissing
        if ($answer) { return $answer }
    }
    throw 'VirusTotal answered 404, five times, for an analysis it had just made.'
}

# The fewest engines whose answers make a scan: VirusTotal has about 70, and a file's page does not say whether the scan on it has ended
$fewest = 40

# The engines that finished checking the file: every other category means that the engine did not (docs.virustotal.com, "Analyses")
function Get-Answers($Results) {
    if (-not $Results) { return @() }
    @($Results.PSObject.Properties | Where-Object { @('malicious', 'suspicious', 'harmless', 'undetected') -contains $_.Value.category })
}

# A finished scan as this script reports it, or $null when there is none: no date, or too few answers
function Get-Scan($Results, $Date) {
    if (-not $Date -or [long]$Date -le 0 -or @(Get-Answers $Results).Count -lt $fewest) { return $null }
    return [pscustomobject]@{ Results = $Results; Date = [long]$Date }
}

function Get-Flagged($Results) {
    @(Get-Answers $Results | Where-Object { $_.Value.category -eq 'malicious' -or $_.Value.category -eq 'suspicious' })
}

# Takes a new scan that has ended as the file's own: its answers, not the file's page, which may still show an earlier one
function Complete-Scan($Work, $Analysis) {
    $Work.Scan = Get-Scan $Analysis.data.attributes.results $Analysis.data.attributes.date
    if ($Work.Scan) { Write-Host "$($Work.File.Name): analysed"; return }
    Add-Flags $Work (Get-Flagged $Analysis.data.attributes.results) ''
    $Work.Why = "The scan of $($Work.File.Name) ended with no date, or with answers from fewer than $fewest engines."
}

# Puts what these results flag on the file's list, one entry an engine; the note says where it was seen when that is not the scan reported
function Add-Flags($Work, $Flagged, [string]$Note) {
    foreach ($e in @($Flagged)) { if ($e -and -not $Work.Flags.Contains($e.Name)) { $Work.Flags[$e.Name] = "$($e.Name): $($e.Value.result)$Note" } }
}

try {
    if ($Out) {
        # No report of an earlier run is left by one that does not finish, so it goes first. Only a report of this script is ever deleted: a file to check can be named
        # in more than one way.
        $Out = [IO.Path]::GetFullPath([IO.Path]::Combine((Get-Location).ProviderPath, $Out))
        if (Test-Path -LiteralPath $Out -PathType Container) { throw "$Out is a folder, not a file to write." }
        foreach ($p in $Path) {
            $item = Get-Item -LiteralPath $p -ErrorAction SilentlyContinue   # one that is not there is refused below, once no earlier report is left
            if (-not $item) { continue }
            $toCheck = $item.FullName.TrimEnd('\')
            if ($Out -eq $toCheck -or $Out.StartsWith("$toCheck\", [StringComparison]::OrdinalIgnoreCase)) { throw "$Out is among the files to check: give another place to write." }
        }
        if (Test-Path -LiteralPath $Out) {
            if ("$(Get-Content -LiteralPath $Out -TotalCount 1)" -notmatch '^VirusTotal, [0-9]') { throw "$Out is there and is not a report of this script: give another place to write." }
            Remove-Item -LiteralPath $Out -Force
        }
    }
    if (-not $key) { throw 'VT_API_KEY is not set for this Windows user: see the top of this script.' }
    if ($Comment -and -not $Version) { throw '-Comment needs -Version, which the comment names.' }
    $files = @(foreach ($p in $Path) {
        $item = Get-Item -LiteralPath $p
        if ($item.PSIsContainer) {
            $inside = @(Get-ChildItem -LiteralPath $item.FullName -Force)
            if ($inside.Count -eq 0) { throw "$($item.FullName) is empty." }
            if (@($inside | Where-Object PSIsContainer).Count -gt 0) { throw "$($item.FullName) holds folders, whose files would not be checked: give the files one by one." }
            $inside
        } else { $item }
    })
    if ($files.Count -eq 0) { throw 'No files given.' }
    Write-Host "$($files.Count) file(s); about $([Math]::Ceiling($files.Count * 4 * 15.5 / 60)) minutes at the free API's 4 requests a minute, plus the analyses."

    $work = foreach ($f in $files) {
        $sha = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        $known = Invoke-Vt GET "$api/files/$sha" -MayBeMissing
        $analysis = $null
        $before = $null   # the scan on the file's page, read before a new one is asked for: during one, the page may hold part of it
        if ($known) { $before = Get-Scan $known.data.attributes.last_analysis_results $known.data.attributes.last_analysis_date }
        # The page does not say whether the scan on it has ended, so one from the last two days is never taken as finished: the file is scanned again and
        # waited for. Two days, not an hour: this PC's clock may be out by a wrong time zone, and a date still to come counts as recent too.
        $young = $before -and [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() - $before.Date -lt 172800
        if ($before) {
            if ($Rescan -or $young) {
                $analysis = (Invoke-Vt POST "$api/files/$sha/analyse" -MayBeMissing).data.id
                if (-not $analysis) { throw "VirusTotal did not take $($f.Name) for a new scan." }
                Write-Host "$($f.Name): VirusTotal has it; scanning again"
            }
            else { Write-Host "$($f.Name): VirusTotal has it" }
        }
        else { $analysis = Send-File $f; Write-Host "$($f.Name): uploaded ($([Math]::Round($f.Length / 1MB, 1)) MB)" }
        [pscustomobject]@{ File = $f; Sha = $sha; Analysis = $analysis; Before = $before; Scan = $(if (-not $young) { $before }); Flags = [ordered]@{}; Why = '' }
    }

    # An upload must finish: there is no earlier scan to show. A rescan may not (the free API's reanalyses can wait in the queue for hours):
    # then the file's last scan is shown, with its date, if it is over two days old; a newer one may not have ended, and the file is "not finished".
    $deadline = (Get-Date).AddMinutes($WaitMinutes)
    $late = @()
    foreach ($w in @($work | Where-Object Analysis)) {
        do {
            $a = Get-Analysis $w.Analysis
            $status = $a.data.attributes.status
        } while ($status -ne 'completed' -and (Get-Date) -le $deadline)
        if ($status -eq 'completed') { Complete-Scan $w $a } else { $late += $w }
    }
    foreach ($w in $late) {
        $a = Get-Analysis $w.Analysis   # once more: it may have ended while the others were waited for
        $status = $a.data.attributes.status
        if ($status -eq 'completed') { Complete-Scan $w $a; continue }
        if ($w.Scan) { Add-Flags $w (Get-Flagged $w.Scan.Results) '' }
        Add-Flags $w (Get-Flagged $a.data.attributes.results) ' (new scan, not finished)'
        if ($w.Scan) { Write-Host "$($w.File.Name): the new scan is still '$status'; its last scan is shown" -ForegroundColor Yellow }
        else { $w.Why = "The analysis of $($w.File.Name) was still '$status' after $WaitMinutes minutes." }
    }

    $rows = foreach ($w in $work) {
        $scan = $w.Scan
        if (-not $scan -and -not $w.Why) { $w.Why = "$($w.File.Name) has no finished scan." }
        $answered = @()
        if ($scan) {
            Add-Flags $w (Get-Flagged $scan.Results) ''
            $answered = @(Get-Answers $scan.Results | ForEach-Object { $_.Name })
        }
        if ($w.Before) { Add-Flags $w @(Get-Flagged $w.Before.Results | Where-Object { $answered -notcontains $_.Name }) ' (its last scan, no answer in this one)' }
        Add-Flags $w (Get-Flagged (Invoke-Vt GET "$api/files/$($w.Sha)" -MayBeMissing:(-not $w.Before)).data.attributes.last_analysis_results) ' (on its page)'   # as it is now: it may have changed while other files were waited for; a new file's page can come later than its scan
        $by = @($w.Flags.Values) -join '; '
        $link = "[report](https://www.virustotal.com/gui/file/$($w.Sha))"
        if ($w.Why) { "| ``$($w.File.Name)`` | not finished | $by | | $link |"; continue }
        $scanned = [DateTimeOffset]::FromUnixTimeSeconds($scan.Date).UtcDateTime.ToString('d MMM yyyy HH:mm') + ' UTC'
        "| ``$($w.File.Name)`` | $($w.Flags.Count) of $(@(Get-Answers $scan.Results).Count) | $by | $scanned | $link |"
    }
    $report = @("VirusTotal, $((Get-Date).ToString('d MMM yyyy'))", '', '| File | Flagged | By | Scanned | |', '|---|---|---|---|---|') + $rows
    $report | ForEach-Object { Write-Host $_ }
    $not = @($work | Where-Object Why | ForEach-Object { $_.Why })
    if ($not.Count -gt 0) { throw ($not -join ' ') }
    if ($Out) { [IO.File]::WriteAllText($Out, (($report -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false)) }
    if ($Comment) {
        foreach ($w in $work) {
            $part = 'The installer of'
            if ($w.File.Name -notlike 'PuddleJumperSetup-*.exe') { $role = $roles[$w.File.Name]; if (-not $role) { $role = 'a program' }; $part = "$($w.File.Name): $role, part of" }
            $text = "$part Puddle Jumper $Version, a free, open-source Windows app from SGC Labs that runs a Tor Snowflake proxy to help people get past internet censorship. Source code and releases: $repoUrl . Each release lists the SHA-256 of every file in SHA256SUMS.txt."
            if ($text.Contains('#')) { throw 'A comment may not hold #: VirusTotal makes each #word a tag.' }
            $had = Invoke-Vt GET "$api/files/$($w.Sha)/comments?limit=40"
            if (@($had.data | Where-Object { $_.attributes.text -eq $text }).Count -gt 0) { Write-Host "$($w.File.Name): already has the comment" }
            else {
                $body = @{ data = @{ type = 'comment'; attributes = @{ text = $text } } } | ConvertTo-Json -Depth 4
                $null = Invoke-Vt POST "$api/files/$($w.Sha)/comments" $body
                Write-Host "$($w.File.Name): comment posted"
            }
        }
    }
    if (@($work | Where-Object { $_.Flags.Count -gt 0 }).Count -gt 0) { exit 2 }
    exit 0
} catch {
    Write-Host "Not finished: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
