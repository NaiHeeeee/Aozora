#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param([string]$Source, [string]$Baseline)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\SceneCoverage.ps1"

function Confirm-Rejection([scriptblock]$Operation, [string]$Reason) {
    try { $null = & $Operation }
    catch {
        if ($_.Exception.Message -notlike "*$Reason*") { throw }
        return
    }
    throw "Expected rejection: $Reason"
}

$rows = @("Home`t101", "Scenario`t7100000091")
$lobby = 'FRAME sample 101 range=230 magenta=0/100 Idle@0.1 kind=Home'
$story = 'FRAME sample 7100000091 range=211 magenta=0/100 Idle@0.1 kind=Scenario'
Assert-SceneCoverage $rows @($story, $lobby)
Confirm-Rejection { Assert-SceneCoverage $rows @($lobby) } 'Missing'
Confirm-Rejection { Assert-SceneCoverage $rows @($lobby, $lobby) } 'Duplicate'
Confirm-Rejection { Assert-SceneCoverage $rows @($lobby, $story.Replace('Scenario','Home')) } 'Unexpected'
Confirm-Rejection { Assert-SceneCoverage $rows @($lobby, $story, $story.Replace('7100000091','7100000092')) } 'Unexpected'
Confirm-Rejection { Assert-SceneCoverage $rows @($lobby, 'FRAME sample 7100000091') } 'Invalid sample'
Confirm-Rejection { Assert-SceneCoverage @($rows[0],$rows[0]) @($lobby) } 'Duplicate baseline'
foreach ($id in '0','01','-1','9223372036854775808') {
    Confirm-Rejection { Get-SceneSet @("Home`t$id") } 'Invalid baseline'
}
Confirm-Rejection { Assert-SceneCoverage @() @() } 'Empty'

$files = @{}
foreach ($name in 'assets.json','artwork.json','music.json','scenes/home/101/scene.json','scenes/scenario/7100000091/scene.json') {
    $files[$name] = Get-FixtureHash ([Text.Encoding]::UTF8.GetBytes($name))
}
$index = @{
    files = $files
    scenes = @(@{kind='home';id='101'}, @{kind='scenario';id='7100000091'})
}
function Read-SampleIndex {
    $bytes = ConvertTo-FixtureBytes $index
    ConvertFrom-SceneIndex $bytes (Get-FixtureHash $bytes)
}
$catalog = @(Read-SampleIndex)
if (Compare-Object $rows $catalog -CaseSensitive) { throw 'Index keys did not match.' }
Assert-SceneCoverage @(Select-SceneCoverage $catalog @('all')) @($lobby, $story)
Assert-SceneCoverage @(Select-SceneCoverage $catalog @('Scenario/7100000091')) @($story)
if ((Resolve-CheckScene $catalog) -cne 'Home/101' -or
    (Resolve-CheckScene $catalog '7100000091') -cne 'Scenario/7100000091' -or
    (Resolve-CheckScene @("Scenario`t101","Home`t101") '101') -cne 'Home/101' -or
    (Resolve-CheckScene @("Scenario`t101","Home`t101") 'Scenario/101') -cne 'Scenario/101') {
    throw 'Scene choice does not match the native lookup rules.'
}
Confirm-Rejection { Resolve-CheckScene $catalog 'Home/7100000091' } 'Scene not found'
Confirm-Rejection { Select-SceneCoverage $catalog @('home/101') } 'Invalid'
Confirm-Rejection { Select-SceneCoverage $catalog @('Home/101','Home/101') } 'duplicate'
Confirm-Rejection { Select-SceneCoverage $catalog @('Scenario/101') } 'Missing playback'
Confirm-Rejection { ConvertFrom-SceneIndex (ConvertTo-FixtureBytes $index) ('0' * 64) } 'Bad source digest'
$index.scenes[1].kind = 'home'
Confirm-Rejection { Read-SampleIndex } 'Missing scene document'
$index.scenes[1].kind = 'scenario'
$files['music.json'] = 'invalid'
Confirm-Rejection { Read-SampleIndex } 'document digest'
$files.Remove('scenes/home/101/scene.json')
Confirm-Rejection { Read-SampleIndex } 'document count'
'Scene coverage checks passed.'

if ($Source) {
    $installed = @(Get-LibraryScenes $Source)
    $selected = @(Select-SceneCoverage $installed @('all') $Baseline)
    "Verified native scene list, scenes=$($selected.Count)"
} elseif ($Baseline) { throw 'Use -Baseline with -Source.' }
