# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 SGC Labs contributors
# InstallerOnRunner.psm1 - what tools\Test-InstallerOnRunner.ps1 judges by itself, beside the shared library's rules (lib\sgc-shared\tools\SgcLifecycle.psm1):
# what an install leaves of sharing, and that the sharing program contacted nobody. Each takes what was read and gives what is wrong, one sentence each, or
# nothing. tests\PuddleJumper.App.Tests\PjInstallerOnRunnerTests.cs tests them; nothing here looks at the PC.

# The steps, in order, as the library's judge takes them (Get-LifecycleStepResult). Damage: the app's program is deleted first, so the repair must put it back.
function Get-RunnerPlan {
    $n = 0
    foreach ($s in @(
            @('clean-start', 'install', 'state', 'clean', $false),
            @('install-quiet', 'install', 'quiet-install', 'installed', $false),
            @('repair-quiet', 'repair', 'quiet-repair', 'installed', $true),
            @('remove-quiet', 'uninstall', 'quiet-remove', 'clean', $false),
            @('previous-install', 'upgrade', 'previous-install', 'previous', $false),
            @('upgrade-quiet', 'upgrade', 'quiet-install', 'upgraded', $false),
            @('remove-after-upgrade', 'uninstall', 'quiet-remove', 'clean', $false))) {
        $n++
        [pscustomobject]@{ Id = ('{0:00}-{1}' -f $n, $s[0]); Phase = 'R'; Name = $s[0]; Category = $s[1]; Action = $s[2]; Rules = ''; Expect = $s[3]; Open = $false; OpenedBy = ''; Damage = $s[4] }
    }
}

# What an install or an update must leave of sharing. $Expect is sharingAfterInstall in docs\audit\installer-on-runner.json:
#   none   installing sets nothing up: no service, no folder, no rule
#   ready  installing gets sharing ready and leaves it stopped by nobody: the service is there, starts with Windows a little later, and is paused; the stop file
#          is there and empty (nobody pressed Stop, so it holds no time); the home network's block is there; no speed limit
function Get-SharingLeftProblem([string]$Expect, $Facts) {
    if ($Expect -cnotin @('none', 'ready')) { return "docs\audit\installer-on-runner.json: sharingAfterInstall is '$Expect', not none or ready" }
    if ($Expect -ceq 'none') {
        if ($Facts.service) { "the service $($Facts.serviceName) is there, and installing should set nothing up" }
        if ($Facts.folder) { "$($Facts.folderPath) is there, and installing should set nothing up" }
        if ($Facts.homeRule) { 'the firewall rule for the home network is there, and installing should set nothing up' }
        return
    }
    if (-not $Facts.service) { return "there is no service $($Facts.serviceName): installing did not get sharing ready$(if ($Facts.supportLogEnd) { " (the helper's log ends: $($Facts.supportLogEnd))" })" }
    if ([int]$Facts.running -lt 1) { "the service does not run from $($Facts.program), the one program that is blocked and watched" }
    if ([string]$Facts.status -cne 'Paused') { "the service is $($Facts.status), not Paused" }
    if ([string]$Facts.startType -cne 'Automatic' -or $Facts.delayed -ne $true) { "the service does not start with Windows a little later (it is $($Facts.startType), delayed: $($Facts.delayed))" }
    if ($Facts.stopFile -ne $true) { 'there is no data\stopped, so sharing would start by itself' }
    elseif ([long]$Facts.stopFileLength -ne 0) { "data\stopped holds $($Facts.stopFileLength) bytes, as if a person had pressed Stop" }
    if (-not $Facts.homeRule) { 'the firewall rule that keeps sharing off the home network is missing' }
    if ($Facts.speedLimit) { 'there is a speed limit nobody asked for' }
}

# The helper's log after a step that leaves sharing ready. $Before and $After: what was read just before the step and after it. settings: whether
# snowflake.conf was there; supportLogHash: the log's content, empty where there is no log.
#   a repair                   does not run the helper: the log is as it was, absent or with the same content
#   no settings before         a first install, or an update from an app whose sharing was never set up: the helper keeps no log
#   settings before            the newest run of getting sharing ready ended well
function Get-HelperLogProblem([string]$Category, $Before, $After) {
    if ($Category -cnotin @('install', 'upgrade', 'repair')) { return "'$Category' is not a step whose helper's log can be judged" }
    if (-not $Before -or $Before.settings -isnot [bool] -or $Before.supportLogHash -isnot [string] -or $After.supportLogHash -isnot [string]) { return "the helper's log was not read before and after the step" }
    if ($Category -ceq 'repair') {
        if ($Before.supportLogHash -cne $After.supportLogHash) { "the repair touched the helper's log: it $(if (-not $Before.supportLogHash) { 'was not there and is now' } elseif (-not $After.supportLogHash) { 'was there and is gone' } else { 'does not hold what it held' })" }
        return
    }
    if (-not $Before.settings) {
        if ($After.supportLogHash) { "there is a helper's log, and there were no settings of sharing before the step$(if ($After.supportLogEnd) { " (it ends: $($After.supportLogEnd))" })" }
        return
    }
    if ([string]$After.supportLogEnd -notmatch '^end Worked exit=0\b') { "the helper's log does not end well: $(if ($After.supportLogEnd) { $After.supportLogEnd } else { 'it has no run of getting sharing ready' })" }
}

# A repair is files only: a service that was there is the same one, still running, not one made or started again.
function Get-RepairProblem($Before, $After) {
    if (-not $Before.service) { return }
    if ([int]$Before.processId -le 0 -or [int]$Before.processId -ne [int]$After.processId) { "the repair touched sharing: its process was $($Before.processId) and is $($After.processId)" }
    if ([string]$Before.stopFileWritten -cne [string]$After.stopFileWritten) { 'the repair wrote data\stopped again' }
}

# Windows' own record of connections (events 5156 allowed and 5157 blocked, each with program and address) and of names looked up. $Canary and
# $NameCanary: whether a program blocked the same way, and a name looked up on purpose, were seen in those records. Without them an empty record proves nothing.
function Get-ContactProblem([bool]$Canary, [bool]$NameCanary, $Connections, $Names) {
    if (-not $Canary) { 'Windows did not record a blocked program that was made to try, so it is not known whether the sharing program contacted anyone' }
    if (-not $NameCanary) { 'Windows did not record a name that was looked up on purpose, so it is not known which names were' }
    foreach ($c in @($Connections | Where-Object { $_ -and [string]$_.address -notmatch '^(127\.|::1$|0\.0\.0\.0$|::$)' } | Select-Object -First 5)) { "the sharing program tried to reach $($c.address) port $($c.port) ($(if ([int]$c.id -eq 5157) { 'blocked' } else { 'ALLOWED' }))" }
    foreach ($n in @($Names | Where-Object { $_ } | Select-Object -Unique -First 5)) { "the name $n was looked up" }
}

Export-ModuleMember -Function Get-RunnerPlan, Get-SharingLeftProblem, Get-HelperLogProblem, Get-RepairProblem, Get-ContactProblem
