#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

# Supply a native library directory or library.json. Scene accepts a numeric ID or a Home/ID or Scenario/ID key.
# Sweep and Playback use the active index. An optional UTF-8 TSV baseline contains kind, tab, ID per line.
param(
    [string]$Scene, [string]$Source,
    [ValidatePattern('\A[a-zA-Z0-9_-]+\z')][string]$Name = (Get-Date -Format yyyyMMdd-HHmmss),
    [switch]$Sweep, [switch]$Mirror, [switch]$Recovery, [switch]$Audio, [switch]$Dialog, [switch]$Touch,
    [switch]$Gestures, [switch]$Variations, [switch]$Transitions, [long[]]$Natural, [string[]]$Playback,
    [double[]]$Shots, [switch]$CompareExposure, [switch]$CompareGrading, [string]$Baseline,
    [ValidateRange(0,1000000)][int]$ExpectedTalk, [ValidateRange(0,1000000)][int]$ExpectedDrag,
    [ValidateRange(0,1000000)][int]$ExpectedVariations, [ValidateRange(0,1000000)][int]$ExpectedVariationScenes
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\Tests\SceneCoverage.ps1"
$player = "$PSScriptRoot\Build\PreferenceCheck\Aozora.exe"
if (!$Source) { throw 'Specify -Source with a native library directory or library.json.' }
if ($Recovery -and $Sweep) { throw 'Use -Recovery without -Sweep.' }
if ($Baseline -and !$Sweep -and !$Playback) { throw 'Use -Baseline with -Sweep or -Playback.' }
if (($PSBoundParameters.ContainsKey('ExpectedTalk') -or $PSBoundParameters.ContainsKey('ExpectedDrag')) -and
    !($Transitions -and $Sweep)) { throw 'Transition counts require -Sweep -Transitions.' }
if (($PSBoundParameters.ContainsKey('ExpectedVariations') -or $PSBoundParameters.ContainsKey('ExpectedVariationScenes')) -and
    !$Variations) { throw 'Variation counts require -Sweep -Variations.' }
if (($CompareExposure -or $CompareGrading) -and !$Shots.Count) { throw 'Render comparisons require -Shots and -Playback.' }
if ($Shots.Count -and (!$Playback -or @($Shots | Where-Object { ![double]::IsFinite($_) -or $_ -lt 0 }).Count)) {
    throw 'Shots requires -Playback and non-negative finite seconds.'
}
if ($Playback -and ($Sweep -or $Recovery -or $Audio -or $Dialog -or $Touch -or $Natural)) {
    throw 'Use -Playback by itself for full timelines.'
}
$Source = Get-FixtureRoot $Source
if ([IO.Path]::GetFileName($Source) -ieq 'library.json') { $Source = [IO.Path]::GetDirectoryName($Source) }
$libraryRows = @(Get-LibraryScenes $Source)
if ($Sweep -or $Playback) {
    $expectedScenes = @(Select-SceneCoverage $libraryRows $Playback $Baseline)
    if (!$Scene) { $Scene = Resolve-CheckScene $expectedScenes }
}
# These probes exercise specific audio and shared-bundle fixtures in the player.
if (!$Scene -and ($Recovery -or $Audio -or $Dialog -or $Touch)) { $Scene = 'Home/10088' }
$Scene = Resolve-CheckScene $libraryRows $Scene
if (($Recovery -or $Audio -or $Dialog) -and $Scene -cne 'Home/10088') {
    throw 'Recovery, audio and dialog probes require Home/10088.'
}
if ($Recovery -and $libraryRows -cnotcontains "Home`t10000") {
    throw 'Recovery requires both Home/10088 and Home/10000 with a shared dependency.'
}
$folder = Get-FixtureRoot "$PSScriptRoot\Build\Checks\$Name"
if (($folder + '\').StartsWith(($Source.TrimEnd('\') + '\'), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'The check output must be outside the source library.'
}
if (Test-Path -LiteralPath $folder) { throw "Choose a new check name: $Name" }
$log = Join-Path $folder 'player.log'
$argsForPlayer = "-force-gfx-direct -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -logFile ""$log"" --scene $Scene --check ""$folder"" --source ""$Source"""
if ($Mirror -and !$Sweep -and !$Playback) { throw 'Mirror requires -Sweep or -Playback.' }
if ($Mirror) { $argsForPlayer += ' --mirror yes' }
if ($Gestures -and ($Touch -or $Dialog -or $Audio -or $Recovery -or $Playback)) { throw 'Use -Gestures alone or with -Sweep.' }
if ($Gestures) { $argsForPlayer += ' --gestures yes' }
if ($Transitions) {
    if ($Variations -or $Gestures -or $Touch -or $Dialog -or $Audio -or $Recovery -or $Playback) { throw 'Use -Transitions alone or with -Sweep.' }
    $argsForPlayer += ' --transitions yes'
}
if ($Variations) {
    if (!$Sweep -or $Gestures -or $Touch -or $Audio -or $Dialog) { throw 'Use -Variations with -Sweep, separately from input and audio tests.' }
    $argsForPlayer += ' --variations yes'
}
if ($Natural.Count -and (!$Sweep -or @($Natural | Where-Object { $_ -lt 1 -or $libraryRows -cnotcontains "Home`t$_" }).Count)) {
    throw 'Natural requires -Sweep and installed positive Home IDs.'
}
if ($Sweep -or $Playback) {
    if ($Playback) {
        if ($CompareExposure) { $argsForPlayer += ' --compare-exposure yes' }
        if ($CompareGrading) { $argsForPlayer += ' --compare-grading yes' }
        $argsForPlayer += ' --playback ' + ($Playback -join ',')
        if ($Shots.Count) { $argsForPlayer += ' --shots ' + (($Shots | Sort-Object -Unique | ForEach-Object { $_.ToString([cultureinfo]::InvariantCulture) }) -join ',') }
    }
    else { $argsForPlayer += " --sweep all" }
    if ($Natural) { $argsForPlayer += " --natural " + (($Natural | Sort-Object -Unique) -join ',') }
}
if ($Touch) {
    if ($Dialog -or $Sweep -or $Audio -or $Recovery) { throw 'Touch is a separate check mode.' }
    $argsForPlayer += ' --touch-test yes'
}
if ($Dialog) {
    if ($Sweep -or $Audio -or $Recovery) { throw 'Dialog is a separate check mode.' }
    $argsForPlayer += ' --dialog-test yes'
}
if ($Audio) {
    if ($Sweep) { throw 'Use -Audio without -Sweep.' }
    $argsForPlayer += ' --audio-test yes'
}
Assert-PreferencePlayer $player -Exclusive
if (!(Test-Path -LiteralPath "$PSScriptRoot\Build\PreferenceCheck\Aozora_Data\Managed\Aozora.SpineUnity.dll" -PathType Leaf)) {
    throw 'Scene checks require the optional playback module. Run Build.ps1 -PreferenceTest -WithSpine first.'
}
. "$PSScriptRoot\Tests\WindowCheck.ps1"
$null = New-Item -ItemType Directory -Path $folder
if (!($Sweep -or $Playback -or $Dialog -or $Touch -or $Gestures -or $Transitions)) {
    New-MissingLibrary -Source $Source -Target "$folder\Missing"
}
if ($Recovery) {
    $copy = Join-Path $folder 'Recovery'
    & "$PSScriptRoot\Tests\New-RecoveryFixture.ps1" -Source $Source -Destination $copy -HoldShared
    $held = @(Get-ChildItem -LiteralPath "$copy\objects\bundles" -Recurse -File -Filter '*.held')
    if ($held.Count -ne 1) { throw 'Missing shared dependency fixture.' }
    $dependency = Join-Path $held[0].DirectoryName $held[0].BaseName
    $resume = Join-Path $folder 'dependency.request'
    $restored = Join-Path $folder 'dependency.done'
    [IO.File]::WriteAllText((Join-Path $folder 'dependency.name'), $held[0].BaseName)
    $healthy = @(Get-ChildItem -LiteralPath "$copy\objects\bundles" -Recurse -File -Filter '*.healthy')
    if ($healthy.Count -ne 1) { throw 'Missing recovery bundle.' }
    $main = Join-Path $healthy[0].DirectoryName $healthy[0].BaseName
    $request = Join-Path $folder 'repair.request'
    $argsForPlayer += ' --recovery yes'
}
$timeout = if ($Playback) { 90000 + 180000 * $expectedScenes.Count } elseif ($Sweep) { 900000 + 90000 * $Natural.Count + 1200000 * [int]$Gestures.IsPresent } elseif ($Dialog) { 270000 } elseif ($Audio) { 180000 } else { 120000 }
Assert-PreferencePlayer $player -Exclusive
$child = [LumaTestWindow]::new($player, $argsForPlayer)
try {
    if ($Recovery) {
        $clock = [Diagnostics.Stopwatch]::StartNew()
        while (!$child.WaitForExit(100) -and $clock.ElapsedMilliseconds -lt $timeout) {
            if (!(Test-Path -LiteralPath $restored) -and (Test-Path -LiteralPath $resume)) {
                [IO.File]::Copy($held[0].FullName, $dependency, $false)
                [IO.File]::WriteAllText($restored, $held[0].BaseName)
            }
            if (!(Test-Path -LiteralPath $request)) { continue }
            if ([IO.File]::ReadAllText($request) -ne [IO.Path]::GetFileName($main)) { continue }
            [IO.File]::Replace($healthy[0].FullName, $main, "$main.truncated")
            break
        }
        $timeout = [Math]::Max(0, $timeout - [int]$clock.ElapsedMilliseconds)
    }
    $child.VerifyExit($timeout)
} catch [TimeoutException] {
    throw "Timed out. See $log"
} finally {
    $child.Abort()
    $child.Dispose()
}
Select-String -LiteralPath $log -Pattern '^STAGE |^FRAME |^AUDIO |^PROBE_|Exception|^ERROR:' | Select-Object -First 25 -ExpandProperty Line
if (!(Select-String -LiteralPath $log -Pattern '^PROBE_COMPLETE failures=0$' -Quiet) -or
    (Select-String -LiteralPath $log -Pattern '^[A-Za-z.]+Exception|^PROBE_FAIL' -Quiet)) { throw "Player failed. See $log" }
if ($Sweep -or $Playback) {
    if ($Playback) {
        $played = @(Select-String -LiteralPath $log -Pattern '^PROBE_PLAYBACK (Home|Scenario)/([0-9]+) ' |
            ForEach-Object { $_.Matches[0].Groups[1].Value + "`t" + $_.Matches[0].Groups[2].Value })
        if ($played.Count -ne $expectedScenes.Count -or (Compare-Object $expectedScenes $played -CaseSensitive)) { throw 'Incomplete playback log.' }
    }
    $samples = @(Select-String -LiteralPath $log -Pattern '^FRAME sample ' | Select-Object -ExpandProperty Line)
    Assert-SceneCoverage $expectedScenes $samples
    "Rendered scenes = $($samples.Count) (exact baseline match)"
}
if ($Mirror -and $Sweep) {
    $pairs = @(Select-String -LiteralPath $log -Pattern '^PROBE_MIRROR (Home|Scenario)/(\d+) mae=' | ForEach-Object { $_.Matches[0].Groups[1].Value + "`t" + $_.Matches[0].Groups[2].Value })
    if ($pairs.Count -ne $expectedScenes.Count -or (Compare-Object $expectedScenes $pairs -CaseSensitive)) { throw 'Incomplete mirror comparison.' }
    "Mirror comparisons = $($pairs.Count)"
}
if ($Transitions -and $Sweep) {
    $samples = @(Select-String -LiteralPath $log -Pattern '^PROBE_TALK_MIX ' | Select-Object -ExpandProperty Line)
    $keys = @($samples | ForEach-Object { ($_ -split ' from=')[0] } | Sort-Object -Unique)
    if ($samples.Count -ne $keys.Count) { throw 'Duplicate dialogue transition.' }
    if ($PSBoundParameters.ContainsKey('ExpectedTalk') -and $keys.Count -ne $ExpectedTalk) {
        throw "Expected $ExpectedTalk dialogue transitions, found $($keys.Count)."
    }
    "Dialogue transitions = $($keys.Count)"
    $drags = @(Select-String -LiteralPath $log -Pattern '^PROBE_DRAG_MIX ' | Select-Object -ExpandProperty Line)
    $pairs = @($drags | ForEach-Object { ($_ -split ' incoming=')[0] } | Sort-Object -Unique)
    if ($drags.Count -ne $pairs.Count) { throw 'Duplicate dialogue and drag combination.' }
    if ($PSBoundParameters.ContainsKey('ExpectedDrag') -and $pairs.Count -ne $ExpectedDrag) {
        throw "Expected $ExpectedDrag dialogue and drag combinations, found $($pairs.Count)."
    }
    "Dialogue and drag combinations = $($pairs.Count)"
}
if ($Variations) {
    $samples = @(Select-String -LiteralPath $log -Pattern '^PROBE_VARIATION ' | Select-Object -ExpandProperty Line)
    $keys = @($samples | ForEach-Object { ($_ -split ' loops=')[0] } | Sort-Object -Unique)
    $scenes = @($samples | ForEach-Object { ($_ -split ' ')[1] } | Sort-Object -Unique)
    if ($samples.Count -ne $keys.Count) { throw 'Duplicate variation sample.' }
    if ($PSBoundParameters.ContainsKey('ExpectedVariations') -and $keys.Count -ne $ExpectedVariations) {
        throw "Expected $ExpectedVariations idle clips, found $($keys.Count)."
    }
    if ($PSBoundParameters.ContainsKey('ExpectedVariationScenes') -and $scenes.Count -ne $ExpectedVariationScenes) {
        throw "Expected $ExpectedVariationScenes idle scenes, found $($scenes.Count)."
    }
    "Random idle clips = $($keys.Count), scenes = $($scenes.Count)"
}
if ($Gestures) {
    $zones = @(Select-String -LiteralPath $log -Pattern '^TOUCH_ZONE ')
    $checks = @(Select-String -LiteralPath $log -Pattern '^PROBE_GESTURE ')
    $misses = @(Select-String -LiteralPath $log -Pattern '^PROBE_NO_BODY (\S+) .*enabled=True tap=False$' | ForEach-Object { $_.Matches[0].Groups[1].Value })
    $bodies = @($zones | Where-Object Line -Match ' type=SpineCharacterBodyTouch ' | ForEach-Object { ($_.Line -split ' ')[1] })
    $covered = @(($bodies + $misses) | Sort-Object -Unique)
    $required = if ($Sweep) { $expectedScenes.Count } else { 1 }
    if ($checks.Count -ne $zones.Count -or $covered.Count -ne $required) { throw 'Incomplete gesture sweep.' }
    "Gesture samples = $($checks.Count), no-body taps = $($misses.Count)"
}
if ($Touch -and !(Select-String -LiteralPath $log -Pattern '^PROBE_TOUCH_CASES count=12$' -Quiet)) {
    throw 'Missing touch cases.'
}
if ($Touch -and !(Select-String -LiteralPath $log -Pattern '^PROBE_PRESS_ROUTING complete$' -Quiet)) {
    throw 'Missing gesture interruption checks.'
}
if ($Dialog -and !(Select-String -LiteralPath $log -Pattern '^PROBE_DIALOG_CASES count=16$' -Quiet)) {
    throw 'Missing dialog cases.'
}
if ($Audio -and !(Select-String -LiteralPath $log -Pattern '^PROBE_MUSIC_LOOP count=1 ' -Quiet)) {
    throw 'Missing music loop evidence.'
}
if ($Recovery -and !(Select-String -LiteralPath $log -Pattern '^PROBE_REPAIR .* returned=Home/10088$' -Quiet)) {
    throw 'Missing recovery evidence.'
}
"OK - $log"
