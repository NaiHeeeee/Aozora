#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param([Parameter(Mandatory)][string]$Source,
    [ValidatePattern("^[a-zA-Z0-9_-]+$")][string]$Name = (Get-Date -Format yyyyMMdd-HHmmss),
    [switch]$Preferences,
    [switch]$Monitor)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if ($Monitor -and $Preferences) { throw 'Monitor and Preferences are separate checks.' }
# Unity can update window preferences even when the app itself is in check mode.
. "$PSScriptRoot\NativeFixture.ps1"
$exe = Join-Path $root 'Build\PreferenceCheck\Aozora.exe'
Assert-PreferencePlayer $exe
$library = (Resolve-Path -LiteralPath $Source).Path
$folder = New-Item -ItemType Directory -Path "$root\Build\Checks\$Name"

. "$PSScriptRoot\WindowCheck.ps1"

function Test-GraphicsWindow([string]$Label, [int]$Width, [int]$Height, [string]$Phase) {
    $dir = New-Item -ItemType Directory -Path "$folder\$Label"
    $log = Join-Path $dir 'player.log'
    $test = if ($Monitor) { '--wallpaper-test monitor' } else { "--graphics-test $Phase" }
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $Width -screen-height $Height --check ""$dir"" --window-test yes $test -logFile ""$log"""
    $options += " --source ""$library"" --scene Home/10088"
    if ($Preferences) { $options += ' --preference-test graphics' }
    $player = [LumaTestWindow]::new($exe, $options)
    try { $player.VerifyExit() } finally { $player.Dispose() }
    if ($Phase -eq 'restore') { $Width = 1600; $Height = 900 }
    $probe = if ($Monitor) { 'WALLPAPER' } else { 'GRAPHICS' }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_$probe phase=$Phase size=$($Width)x$Height ")) { throw "Wrong window: $log" }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_COMPLETE failures=0$')) { throw "Graphics failed: $log" }
    if (Select-String -LiteralPath $log -Quiet -Pattern '^(\w+Exception|PROBE_FAIL)') { throw "Player exception: $log" }
    if ($Monitor) {
        if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_MONITOR connected=[1-9]\d* automatic=True desktop=False$')) {
            throw "Monitor recovery failed: $log"
        }
        $attach = @(Select-String -LiteralPath $log -Pattern '^PROBE_ATTACH_WINDOW ' | ForEach-Object Line)
        $layouts = @(Select-String -LiteralPath $log -Pattern '^PROBE_LAYOUT_DELTA ' | ForEach-Object Line)
        if ($attach.Count -ne 12 -or $layouts.Count -ne 4) { throw "Incomplete window and layout checks: $log" }
        foreach ($lost in $false,$true) {
            foreach ($reattach in $false,$true) {
                $retained = !$lost -and !$reattach
                if ($layouts -cnotcontains "PROBE_LAYOUT_DELTA lost=$lost reattach=$reattach retained=$retained request=$reattach valid=True") {
                    throw "Missing layout recovery lost=$lost reattach=$reattach in $log"
                }
            }
        }
        foreach ($maximized in $false,$true) {
            foreach ($minimized in $false,$true) {
                foreach ($failure in $false,$true) {
                    $prefix = "PROBE_ATTACH_WINDOW maximized=$maximized failure=$failure attached=$(!$failure) minimized=$minimized "
                    $prefix += 'valid=True restored=True position=True normalRect=True '
                    # The four layout cases use a normal window and a successful attachment.
                    $expected = if ($maximized -or $minimized -or $failure) { 1 } else { 5 }
                    if (@($attach -clike "$prefix*").Count -ne $expected) { throw "Missing $prefix in $log" }
                }
            }
        }
        foreach ($shot in 'monitors','monitor-missing','monitors-scroll') {
            if (!(Test-Path -LiteralPath "$dir\$shot.png" -PathType Leaf)) { throw "Missing $shot in $dir" }
        }
    }
    if ($Phase -eq 'flow') {
        foreach ($locale in 'zh','zh-TW','ja','en') {
            foreach ($group in 'top','bottom') {
                if (!(Test-Path -LiteralPath "$dir\graphics-$group-$locale.png")) { throw "Missing $label $locale $group" }
            }
        }
    }
    "OK - $log"
}

if ($Monitor) {
    Test-GraphicsWindow monitor 1280 720 monitor
} elseif ($Preferences) {
    try {
        foreach ($phase in 'write','restore') { Test-GraphicsWindow $phase 1280 720 $phase }
    } finally {
        # The final isolated process also restores the graphics preferences.
        Test-GraphicsWindow invalid 1280 720 invalid
    }
} else {
    Test-GraphicsWindow 720 1280 720 flow
    Test-GraphicsWindow square 720 720 flow
    Test-GraphicsWindow narrow 960 720 flow
    Test-GraphicsWindow 480 854 480 flow
    Test-GraphicsWindow 1080 1920 1080 flow
    Test-GraphicsWindow wide 1680 720 flow
}
