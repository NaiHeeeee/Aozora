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
    [switch]$IsolatedFlow)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if ($IsolatedFlow -and $Preferences) { throw 'Run -IsolatedFlow separately from preference tests.' }
# Unity can update window preferences even when the app itself is in check mode.
. "$PSScriptRoot\NativeFixture.ps1"
$exe = Join-Path $root 'Build\PreferenceCheck\Aozora.exe'
Assert-PreferencePlayer $exe
$library = (Resolve-Path -LiteralPath $Source).Path
$folder = New-Item -ItemType Directory -Path "$root\Build\Checks\$Name"

. "$PSScriptRoot\WindowCheck.ps1"

function Test-WallpaperWindow([string]$Label, [int]$Width, [int]$Height, [string]$Phase) {
    $dir = New-Item -ItemType Directory -Path "$folder\$Label"
    $log = Join-Path $dir 'player.log'
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $Width -screen-height $Height --check ""$dir"" --window-test yes --wallpaper-test $Phase -logFile ""$log"""
    $options += " --source ""$library"" --scene Home/10088"
    $persist = $Phase -in 'write','restore'
    if ($Preferences) { $options += " --wallpaper-session $Name" }
    if ($persist) { $options += ' --preference-test wallpaper' }
    $player = [LumaTestWindow]::new($exe, $options)
    try { $player.VerifyExit() } finally { $player.Dispose() }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_WALLPAPER phase=$Phase size=$($Width)x$Height remember=$persist$")) { throw "Wrong window: $log" }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_COMPLETE failures=0$')) { throw "Wallpaper failed: $log" }
    if (Select-String -LiteralPath $log -Quiet -Pattern '^(\w+Exception|PROBE_FAIL)') { throw "Player exception: $log" }
    $proof = switch ($Phase) {
        { $_ -in 'backup','cleanup' } { "^PROBE_WALL_PREFS phase=$Phase keys=18 verified=True$" }
        { $_ -in 'flow','write' } { '^PROBE_WALL_SETTINGS minutes=7 mode=3 info=True displays=True block=False dialogOff=True fx=False offsets=12,-8$' }
        restore { '^PROBE_STARTUP_SCREEN resolved=True realDesktop=False$' }
        monitor { '^PROBE_MONITOR connected=[1-9]\d* automatic=True desktop=False$' }
        tray { '^PROBE_TRAY locales=4 groups=2 ordered=True contextual=True current=.+ installed=False wallpaper=False$' }
        input { '^PROBE_DESKTOP_LIST supported=True$'; '^PROBE_WALL_FX visible='; '^PROBE_WALL_INPUT moved=.+ restored=True taps=True drags=True$' }
        rotation { '^PROBE_ROTATION_CLOCK elapsed=.+ pending=Scenario/'; '^PROBE_ROTATION home=Home/10001 story=Scenario/.+ desktop=False$' }
        default { throw "Unknown phase: $Phase" }
    }
    foreach ($pattern in $proof) {
        if (!(Select-String -LiteralPath $log -Quiet -Pattern $pattern)) { throw "Missing $pattern in $log" }
    }
    if ($Phase -eq 'flow') {
        if (!(Test-Path -LiteralPath "$dir\monitor-list.png" -PathType Leaf)) { throw "Missing $label monitor list" }
        foreach ($locale in 'zh','zh-TW','ja','en') {
            foreach ($group in 'rotation','monitor','cover','pointer') {
                if (!(Test-Path -LiteralPath "$dir\wallpaper-$group-$locale.png")) { throw "Missing $label $locale $group" }
            }
        }
    }
    "OK - $log"
}

if ($Preferences) {
    try {
        foreach ($phase in 'backup','write','restore') { Test-WallpaperWindow $phase 1280 720 $phase }
    } finally {
        Test-WallpaperWindow cleanup 1280 720 cleanup
    }
} else {
    Test-WallpaperWindow monitor 1280 720 monitor
    Test-WallpaperWindow tray 1280 720 tray
    Test-WallpaperWindow input 1280 720 input
    Test-WallpaperWindow rotation 1280 720 rotation
    Test-WallpaperWindow 720 1280 720 flow
    Test-WallpaperWindow square 720 720 flow
    Test-WallpaperWindow 480 854 480 flow
    Test-WallpaperWindow 1080 1920 1080 flow
    Test-WallpaperWindow wide 1680 720 flow
}
