#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param([Parameter(Mandatory)][string]$Source, [switch]$Motion,
    [ValidatePattern("^[a-zA-Z0-9_-]+$")][string]$Name = (Get-Date -Format yyyyMMdd-HHmmss))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root 'Build\PreferenceCheck\Aozora.exe'
$library = (Resolve-Path -LiteralPath $Source).Path
. "$PSScriptRoot\NativeFixture.ps1"
Assert-PreferencePlayer $exe
$folder = New-Item -ItemType Directory -Path "$root\Build\Checks\$Name"
$log = Join-Path $folder 'player.log'
. "$PSScriptRoot\WindowCheck.ps1"
$mode = if ($Motion) { "motion" } else { "story" }
$scene = if ($Motion) { "Home/10001" } else { "Scenario/1100001" }
$options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width 1280 -screen-height 720 --check ""$folder"" --window-test yes --dialog-test $mode -logFile ""$log"""
$options += " --source ""$library"" --scene $scene"
$player = [LumaTestWindow]::new($exe, $options)
try { $player.VerifyExit(1500000) } finally { $player.Dispose() }

$trace = Get-Content -LiteralPath $log
if ($trace -notcontains 'PROBE_COMPLETE failures=0' -or $trace -match '^(PROBE_FAIL|[\w.]+Exception)') { throw "Playback failed. See $log" }
if ($Motion) {
    $rows = @($trace -match '^PROBE_DIALOGUE_FX ')
    $unique = @($rows | ForEach-Object { $_.Split(' ')[1] } | Sort-Object -Unique)
    if ($rows.Count -ne 62 -or $unique.Count -ne 15 -or $rows -notmatch ' speech=[1-9]\d* timeline=0 routed=0 peak=0$') {
        throw "Dialogue sound coverage failed. See $log"
    }
    "OK - $log"
    return
}
$scenes = @($trace -match '^PROBE_STORY_SCENE ')
$lines = @($trace -match '^PROBE_STORY_LINE ')
$events = @($trace -match '^PROBE_STORY_EVENT ')
if ($scenes.Count -ne 17 -or $lines.Count -ne 43 -or $events.Count -ne 68 -or
    $scenes -notmatch ' speech=0 effects=0 routed=0 timeline=0 text=False$') { throw "Story totals or unexpected sound/text. See $log" }

# The second motion in 5200001 is a continuation.
$counts = @{ '1200002'=1; '5100002'=13; '5200001'=2; '6300001'=4; '120000101'=4;
    '120000102'=4; '9000200001'=6; '9000200002'=4; '9000200003'=5 }
$ids = @('1100001','5100001','5200002','6100001','6200001','20000401','20000402','9000200004') + @($counts.Keys)
if (Compare-Object $ids @($scenes | ForEach-Object { $_.Split(' ')[1].Split('/')[1] })) { throw "Story inventory. See $log" }
foreach ($id in $counts.Keys) {
    $order = if ($id -eq '5200001') { 1,3 } else { 1..$counts[$id] }
    $motions = @($lines -match "^PROBE_STORY_LINE Scenario/$id ")
    $expected = @($order | ForEach-Object { 'Talk_{0:D2}_M' -f $_ })
    $actual = @($motions | ForEach-Object { $_.Split(' ')[2] })
    if (($actual -join ',') -cne ($expected -join ',')) { throw "Dialogue order in $id. See $log" }
}
if (!($lines -match ' Scenario/5200001 Talk_01_M next=Talk_02_M ')) { throw "Missing continuation. See $log" }
$keys = for ($i = 0; $i -lt $events.Count; $i += 2) {
    $sound = $events[$i].Split(' ')
    $talk = $events[$i + 1].Split(' ')
    $key = $talk[4].Substring(5)
    if ($sound[1] -ne $talk[1] -or $sound[2] -ne $talk[2] -or $sound[5] -ne $talk[5] -or
        $talk[3] -cne 'Talk' -or $sound[3].Split('/')[-1] -cne $key) { throw "Unpaired event $i. See $log" }
    "$($talk[1]) $key"
}
$twice = @($events -match ' Talk text=Main_51000_005 ')
if ($twice.Count -ne 2 -or $twice[0] -notmatch ' Talk_02_M .* time=0\.0+ ' -or
    $twice[1] -notmatch ' Talk_02_M .* time=20\.0000') { throw "Missing start or end event. See $log" }
$expectedKeys = @{
    '5100002' = @('51000', (3,4,5,5 + (6..16)))
    '6300001' = @('63000', (1..4))
    '9000200001' = @('90002000', (1..6))
    '9000200002' = @('90002000', (7..10))
    '9000200003' = @('90002000', (11..15))
}
foreach ($id in $expectedKeys.Keys) {
    $group, $numbers = $expectedKeys[$id]
    $expected = $numbers | ForEach-Object { 'Scenario/{0} Main_{1}_{2:D3}' -f $id,$group,$_ }
    if (($expected -join ',') -cne (($keys -like "Scenario/$id *") -join ',')) { throw "Event order in $id. See $log" }
}
"Story scenes = $($scenes.Count), manual lines = $($lines.Count), pairs = $($keys.Count), unique keys = $(($keys | Sort-Object -Unique).Count)"
