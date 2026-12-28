#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param([Parameter(Mandatory)][string]$Source,
    [ValidatePattern("^[a-zA-Z0-9_-]+$")][string]$Name = (Get-Date -Format yyyyMMdd-HHmmss),
    [switch]$Preferences)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\NativeFixture.ps1"
$root = Split-Path $PSScriptRoot
$build = Get-FixtureRoot "$root\Build\PreferenceCheck"
$exe = Get-FixturePath $build 'Aozora.exe'
$library = Get-FixtureRoot $Source
if ([IO.Path]::GetFileName($library) -ieq 'library.json') { $library = [IO.Path]::GetDirectoryName($library) }
$folder = Get-FixtureRoot "$root\Build\Checks\$Name"
if ($folder -eq $library -or $folder.StartsWith(($library.TrimEnd('\') + '\'), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Checks must be outside the source library.'
}

Assert-PreferencePlayer $exe -Exclusive
$null = New-Item -ItemType Directory -Path $folder
. "$PSScriptRoot\WindowCheck.ps1"

# Unity may append _h<digits> to a value name. Read only values owned by this check.
. "$PSScriptRoot\WindowProfile.ps1"
$keys = @('Screenmanager Resolution Width','Screenmanager Resolution Height','Screenmanager Fullscreen mode',
    'Screenmanager Resolution Use Native','Screenmanager Is Fullscreen','Screenmanager Window Position X',
    'Screenmanager Window Position Y','Screenmanager Monitor Index')
if ($Preferences) {
    $keys += 'Browser.Location','DefaultScene','FavoriteOrder','Last','Source','RandomStartup','StartupFavorites','Installation'
    foreach ($scene in 'Home/10088','Scenario/9000200001') {
        foreach ($field in 'favorite','seconds','voice','language','subtitles') { $keys += "$scene/$field" }
    }
}
function Test-SelectorWindow([string]$Label, [int]$Width, [int]$Height, [string]$Phase) {
    $dir = New-Item -ItemType Directory -Path "$folder\$Label"
    $log = Join-Path $dir 'player.log'
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $Width -screen-height $Height --check ""$dir"" --window-test yes --selector-test $Phase -logFile ""$log"""
    if ($Phase -in 'flow','write') { $options += " --source ""$library"" --scene Home/10088" }
    if ($Preferences) { $options += ' --preference-test selector' }
    Assert-PreferencePlayer $exe -Exclusive
    $player = [LumaTestWindow]::new($exe, $options)
    try { $player.VerifyExit() } finally { $player.Abort(); $player.Dispose() }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_SELECTOR phase=$Phase size=$($Width)x$Height ")) { throw "Wrong window: $log" }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_COMPLETE failures=0$')) { throw "Selector failed: $log" }
    if (Select-String -LiteralPath $log -Quiet -Pattern '^(NullReferenceException|ArgumentException|InvalidOperationException|MissingReferenceException|IndexOutOfRangeException)') {
        throw "Player exception: $log"
    }
    if ($Phase -eq 'flow') {
        if (@(Select-String -LiteralPath $log -Pattern '^PROBE_SORT ').Count -ne 8) { throw "Sort coverage: $log" }
        foreach ($locale in 'zh','zh-TW','ja','en') {
            foreach ($tip in 'Refresh','Import','Duration','Close') {
                if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_LIST_TIP locale=$locale key=$tip length=[1-9]")) {
                    throw "Missing $Label $locale $tip tooltip"
                }
            }
            foreach ($group in 'home','story','sorted-home','sorted-story') {
                if (!(Test-Path -LiteralPath "$dir\list-$group-$locale.png")) { throw "Missing $Label $locale $group" }
            }
        }
    }
    "OK - $log"
}

function Get-SelectorLocation([string]$Phase) {
    $log = Join-Path $folder "$Phase\player.log"
    $location = @(Select-String -LiteralPath $log -Pattern "^PROBE_BROWSER_LOCATION phase=$Phase (query=1 focus=Home/\d+ active=\d+ anchor=Home/\d+ first=[1-9]\d* offset=[1-9]\d* scroll=[1-9]\d*)$")
    if ($location.Count -ne 1) { throw "Missing browser location: $log" }
    return $location[0].Matches[0].Groups[1].Value
}

$savedValues = Save-LumaWindowValues $keys
try {
    if ($Preferences) {
        foreach ($phase in 'write','restore','last') { Test-SelectorWindow $phase 1280 720 $phase }
        $view = Get-SelectorLocation write
        if ($view -cne (Get-SelectorLocation restore)) { throw 'The browser location changed on restart.' }
        "Restored Browser.Location $view"
    } else {
        Test-SelectorWindow 720 1280 720 flow
        Test-SelectorWindow square 720 720 flow
        Test-SelectorWindow narrow 960 720 flow
        Test-SelectorWindow 480 854 480 flow
        Test-SelectorWindow 1080 1920 1080 flow
        Test-SelectorWindow wide 1680 720 flow
    }
} finally {
    Restore-LumaWindowValues $savedValues $keys
}
