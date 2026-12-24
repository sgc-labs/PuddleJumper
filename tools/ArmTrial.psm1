# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# ArmTrial.psm1 - what tools\Test-ArmTrial.ps1 judges by itself, beside the shared library's rules (lib\sgc-shared\tools\SgcLifecycle.psm1) and
# InstallerOnRunner.psm1. Nothing here looks at the PC: each function takes what was read. tests\PuddleJumper.App.Tests\PjArmTrialTests.cs tests them.
# A result is 'pass', 'fail' or 'not tried'. 'not tried' is for what the machine did not let the trial find out, and is never a pass.

# The steps, in order. The verdict is made over this list, so a step that never ran is counted as not tried.
# -Compare: the same on GitHub's x64 machine, where the sharing program is never let out.
function Get-ArmTrialPlan([switch]$Compare) {
    $plan = [ordered]@{
        'machine'      = "The PC is $(if ($Compare) { 'x64' } else { 'Windows 11 on Arm' }), and the setup file is the published one"
        'clean-start'  = 'Nothing of Puddle Jumper is there before'
        'install'      = 'Quiet install'
        'programs'     = 'The installed programs are the x64 ones'
        'no-tray'      = 'Started while Windows refuses tray icons, the app shows its window'
        'window'       = 'Started once, the app shows its window'
        'settings'     = 'A setting is saved through the helper'
        'start'        = 'Start sharing'
        'service'      = 'The service: account, start, program, firewall rule (IPv4 and IPv6)'
        'broker'       = 'The sharing program reaches the Tor Project''s broker'
        'reopen'       = 'Started once while sharing, the app shows its window'
        'stop'         = 'Stop sharing'
        'start-again'  = 'Start sharing again'
        'repair'       = 'Quiet repair, with the app''s program deleted first'
        'remove'       = 'Quiet uninstall, and what is left'
    }
    if ($Compare) { $plan.Remove('broker'); $plan.Remove('no-tray') }
    $plan
}

# A version as a person types it, or why it cannot be tried. $Config: docs\audit\lifecycle.json of the commit that runs.
function Get-ArmVersionProblem([string]$Version, $Config) {
    if ($Version -cnotmatch '^(0|[1-9][0-9]{0,3})\.(0|[1-9][0-9]{0,3})\.(0|[1-9][0-9]{0,3})\z') { return 'the version must be three numbers, such as 0.9.2' }
    if ([Version]$Version -lt [Version]'0.9.2') { return 'this trial knows Puddle Jumper 0.9.2 and later: before that, installing did not set sharing up' }
    foreach ($n in 'started', 'withInstall') {
        if (-not $Config.sharing -or $Config.sharing.PSObject.Properties.Name -notcontains $n) { return "docs\audit\lifecycle.json on this commit has no sharing.$n, so it is for an older Puddle Jumper" }
    }
    return ''
}

# The one SHA-256 a release's SHA256SUMS.txt gives a file: 64 hexadecimal digits, two spaces, the name. None, two or another form: nothing.
function Get-ListedHash([string]$Sums, [string]$Name) {
    $hits = @(($Sums -split '\r?\n') | Where-Object { $_ -match '^([0-9A-Fa-f]{64})  (.+?)\s*$' -and $Matches[2] -ceq $Name } | ForEach-Object { $_.Substring(0, 64).ToUpperInvariant() })
    if ($hits.Count -eq 1) { return $hits[0] }
    return ''
}

# The processor a Windows program is built for, from its first bytes (the PE header's Machine field, Microsoft Learn, "PE Format").
function Get-ProgramMachine([byte[]]$Bytes) {
    if ($null -eq $Bytes -or $Bytes.Length -lt 64 -or $Bytes[0] -ne 0x4D -or $Bytes[1] -ne 0x5A) { return 'unknown' }
    $at = [BitConverter]::ToInt32($Bytes, 0x3C)
    if ($at -lt 0 -or $at -gt $Bytes.Length - 6 -or [BitConverter]::ToUInt32($Bytes, $at) -ne 0x4550) { return 'unknown' }
    switch ([BitConverter]::ToUInt16($Bytes, $at + 4)) { 0x8664 { return 'x64' } 0xAA64 { return 'Arm64' } 0x14C { return 'x86' } default { return 'unknown' } }
}

# What is wrong with the PC for this trial: any other Windows or processor would make its answer an answer about something else.
function Get-ArmMachineProblem($Facts, [switch]$Compare) {
    if ($Compare) { if ([int]$Facts.architecture -ne 9) { "the processor is not x64 (Windows says $($Facts.architecture), not 9)" }; return }
    if ([int]$Facts.architecture -ne 12) { "the processor is not Arm64 (Windows says $($Facts.architecture), not 12)" }
    if ([int]$Facts.productType -ne 1) { 'this is a Windows Server, not Windows 11' }
    if ([int]$Facts.build -lt 22000) { "Windows build $($Facts.build) is older than Windows 11" }
}

# The app started once: $Look has shown, seconds, processes (how many ran without a window) and shownBySecondStart.
function Get-OpenResult($Look) {
    if ($Look.shown -eq $true) { return New-ArmResult 'pass' '' }
    $second = "a second start $(if ($Look.shownBySecondStart -eq $true) { 'showed it' } else { 'did not show it either' })"
    if (-not [int]$Look.processes) { return New-ArmResult 'fail' "the app ended without showing its window; $second" }
    New-ArmResult 'fail' "the app ran and showed no window in $($Look.seconds) s; $second"
}

# The app started while Windows' first sign-in page was open. $Before and $After: whether it was open, and tray icons refused, at the start and at the end.
function Get-NoTrayResult([bool]$Before, [bool]$After, $Look, [string]$Saw) {
    if (-not $Before) { return New-ArmResult 'not tried' "Windows' first sign-in page was not open with tray icons refused ($Saw)" }
    $opened = Get-OpenResult $Look
    if ($opened.result -ceq 'pass' -and -not $After) { return New-ArmResult 'not tried' 'the window opened, but tray icons were no longer refused by then' }
    $opened
}

# The numbers of the sharing program's status page (docs\proxy-host-facts.md). A number the page does not give is $null.
function Read-SharingPage([string]$Text) {
    $number = { param($name) $m = [regex]::Match($Text, "(?m)^$name ([-+0-9.eE]+)\s*$"); if ($m.Success) { [double]::Parse($m.Groups[1].Value, [Globalization.CultureInfo]::InvariantCulture) } else { $null } }
    $label = { param($name, $key) $m = [regex]::Match($Text, "(?m)^$name\{$key=""([a-z_]+)""\} 1\s*$"); if ($m.Success) { $m.Groups[1].Value } else { '' } }
    [pscustomobject]@{
        broker = (& $number 'sgc_snowflake_broker_ok'); brokerLast = (& $number 'sgc_snowflake_broker_last_ok_seconds'); bridge = (& $number 'sgc_snowflake_bridge_ok')
        state = (& $label 'sgc_snowflake_state' 'state'); nat = (& $label 'sgc_snowflake_nat_type' 'type')
    }
}

function New-ArmResult([string]$Result, [string]$Why) { [pscustomobject]@{ result = $Result; why = $Why } }

# Broken, or blocked by the machine's network? $Page: the last reading (or nothing); $Since: when the program was let out (unix seconds); $BrokerOther and
# $RelayOther: whether Windows' own curl.exe, not blocked, reached the same two servers from the same PC in the same minutes.
function Get-BrokerResult($Page, [double]$Since, [bool]$BrokerOther, [bool]$RelayOther) {
    if ($Page -and $Page.broker -eq 1 -and $null -ne $Page.brokerLast -and [double]$Page.brokerLast -ge $Since) { return New-ArmResult 'pass' '' }
    if (-not $Page) { return New-ArmResult 'fail' 'the sharing program''s status page did not answer' }
    if ($Page.broker -eq 1) { return New-ArmResult 'fail' 'the sharing program says it reached the broker, but not after it was let out' }
    $said = "state $($Page.state), broker $($Page.broker), Snowflake server $($Page.bridge)"
    $blocked = @($(if (-not $BrokerOther) { 'the broker' }), $(if (-not $RelayOther) { 'the Snowflake server' })) | Where-Object { $_ }
    if ($blocked) { return New-ArmResult 'not tried' "blocked, not broken: Windows' own curl.exe had no answer from $($blocked -join ' or ') on this machine either ($said)" }
    return New-ArmResult 'fail' "the sharing program did not reach the broker, and Windows' own curl.exe did from the same machine ($said)"
}

# The service as setting up must leave it once sharing is started.
function Get-ArmServiceProblem($Facts, [string]$Program) {
    if (-not $Facts.found) { return 'the service is not there' }
    if ([string]$Facts.account -notmatch '^NT AUTHORITY\\Local ?Service$') { "it runs as $($Facts.account), not Local Service" }
    if ([string]$Facts.state -cne 'Running') { "it is $($Facts.state), not Running" }
    if ([string]$Facts.startMode -cne 'Auto' -or $Facts.delayed -ne $true) { "it does not start with Windows a little later ($($Facts.startMode), delayed: $($Facts.delayed))" }
    if ([string]$Facts.running -ne $Program) { "its process runs '$($Facts.running)', not $Program" }
    if ([string]$Facts.machine -cne 'x64') { "its program is $($Facts.machine), not x64" }
    $rules = @($Facts.rules | Where-Object { $_ })
    if ($rules.Count -ne 1) { return "there are $($rules.Count) firewall rules for the home network, not 1" }
    $r = $rules[0]
    if ($r.enabled -ne $true -or [string]$r.direction -cne 'Outbound' -or [string]$r.action -cne 'Block') { "the home network's firewall rule does not block (enabled: $($r.enabled), $($r.direction), $($r.action))" }
    if ([string]$r.program -ne $Program) { "the home network's firewall rule is for '$($r.program)', not $Program" }
    $to = @($r.addresses | ForEach-Object { [string]$_ })
    foreach ($a in '10.0.0.0', '172.16.0.0', '192.168.0.0', '169.254.0.0') { if (-not @($to | Where-Object { $_.StartsWith($a) }).Count) { "the home network's firewall rule leaves out the IPv4 range at $a" } }
    foreach ($a in 'fc00::', 'fe80::') { if (-not @($to | Where-Object { $_.StartsWith($a, [StringComparison]::OrdinalIgnoreCase) }).Count) { "the home network's firewall rule leaves out the IPv6 range at $a" } }
}

# A setting saved through the helper: the settings file held no monthly limit before and holds one after. $Pressed: what the window driver pressed.
function Get-SettingsResult([string]$Before, [string]$After, [string[]]$Pressed) {
    $cap = { param($t) $m = [regex]::Match($t, '(?m)^CapGB=([0-9]+)\s*$'); if ($m.Success) { [int]$m.Groups[1].Value } else { 0 } }
    if (-not $Before) { return New-ArmResult 'fail' 'there was no settings file after the install' }
    if (-not $After) { return New-ArmResult 'fail' 'there is no settings file any more' }
    if (& $cap $Before) { return New-ArmResult 'not tried' 'there was a monthly limit already, so saving one shows nothing' }
    if (-not @($Pressed | Where-Object { $_ -match '^ASave ' }).Count) { return New-ArmResult 'fail' 'Save was not pressed: Settings, or its monthly limit, did not open' }
    if (-not (& $cap $After)) { return New-ArmResult 'fail' 'Save was pressed, and the settings file has no monthly limit' }
    return New-ArmResult 'pass' ''
}

# Stop sharing, pressed in the app: its word, Windows' word for the service, and the file that keeps the stop. $Run: the window driver's record.
function Get-StopProblem($Run, [string]$Service, [bool]$StopFile) {
    if ($Run.PSObject.Properties.Name -contains 'error' -and [string]$Run.error) { return [string]$Run.error }
    if (-not @($Run.pressed | Where-Object { $_ -match "^AAction 'Stop sharing'" }).Count) { return 'Stop sharing was not there to press' }
    if ([string]$Run.status -notmatch '^Stopped\b') { "after Stop sharing the app says '$($Run.status)'" }
    if ($Service -cne 'Paused') { "after Stop sharing the service is $Service, not Paused" }
    if (-not $StopFile) { 'the stop was not kept (no data\stopped), so sharing would start again with the PC' }
}

# Every step of the plan with its result; one that has none, or an unknown word, was not tried. The verdict:
#   works        every step passed
#   does not     a step failed
#   not known    none failed, and at least one was not tried ('no-tray' does not count here: GitHub's machine decides whether it can be)
function Get-ArmVerdict($Plan, $Results) {
    $steps = @(foreach ($id in $Plan.Keys) {
            $of = @($Results | Where-Object { $_ -and [string]$_.step -ceq $id })
            $r = if ($of.Count -eq 1 -and [string]$of[0].result -cin 'pass', 'fail', 'not tried') { $of[0] } elseif ($of.Count) { [pscustomobject]@{ result = 'fail'; why = 'this step has no single result'; seconds = $null } } else { [pscustomobject]@{ result = 'not tried'; why = 'the trial ended before it'; seconds = $null } }
            [pscustomobject]@{ step = $id; what = $Plan[$id]; result = [string]$r.result; seconds = $r.seconds; why = [string]$r.why }
        })
    $failed = @($steps | Where-Object { $_.result -ceq 'fail' }); $open = @($steps | Where-Object { $_.result -ceq 'not tried' -and $_.step -cne 'no-tray' })
    $verdict = if ($failed.Count) { 'does not' } elseif ($open.Count -or -not $steps.Count) { 'not known' } else { 'works' }
    [pscustomobject]@{ verdict = $verdict; exitCode = @{ 'works' = 0; 'does not' = 1; 'not known' = 3 }[$verdict]; steps = $steps }
}

# The run's summary, as Markdown lines.
function Format-ArmSummary($Verdict, [string]$Version, [string]$Windows, [string[]]$Notes) {
    $count = { param($r) @($Verdict.steps | Where-Object { $_.result -ceq $r }).Count }
    $unproved = [bool]@($Verdict.steps | Where-Object { $_.step -ceq 'no-tray' -and $_.result -ceq 'not tried' }).Count
    $head = switch ($Verdict.verdict) {
        'works' { "Puddle Jumper $Version passed every step$(if ($unproved) { ' but one, which could not be tried,' }) on $Windows" }
        'does not' { "Puddle Jumper $Version does NOT pass on ${Windows}: $(& $count 'fail') failed, $(& $count 'not tried') could not be tried" }
        default { "Not known: nothing failed for Puddle Jumper $Version on $Windows, but $(& $count 'not tried') of $($Verdict.steps.Count) steps could not be tried" }
    }
    "## $head"; ''
    if ($unproved) { '**The tray fix is not proved on Arm:** the app was not seen to open while Windows refuses tray icons.'; '' }
    '| Step | Result | Seconds | Why |'; '|---|---|---|---|'
    foreach ($s in $Verdict.steps) { "| $($s.what) | $(if ($s.result -ceq 'not tried') { 'could not be tried' } else { $s.result }) | $($s.seconds) | $($s.why -replace '\|', '/' -replace '\s+', ' ' -replace '<', '&lt;') |" }
    if ($Notes) { ''; foreach ($n in $Notes) { "- $($n -replace '\s+', ' ' -replace '<', '&lt;')" } }
}

Export-ModuleMember -Function Get-ArmTrialPlan, Get-ArmVersionProblem, Get-ListedHash, Get-ProgramMachine, Get-ArmMachineProblem, Get-OpenResult, Get-NoTrayResult, Read-SharingPage, New-ArmResult, Get-BrokerResult, Get-ArmServiceProblem, Get-SettingsResult, Get-StopProblem, Get-ArmVerdict, Format-ArmSummary
