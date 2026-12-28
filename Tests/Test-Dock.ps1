#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param([Parameter(Mandatory)][string]$Source,
    [ValidatePattern("^[a-zA-Z0-9_-]+$")][string]$Name = (Get-Date -Format yyyyMMdd-HHmmss))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root 'Build\PreferenceCheck\Aozora.exe'
$library = (Resolve-Path -LiteralPath $Source).Path
. "$PSScriptRoot\NativeFixture.ps1"
Assert-PreferencePlayer $exe
$folder = New-Item -ItemType Directory -Path "$root\Build\Checks\$Name"
. "$PSScriptRoot\WindowCheck.ps1"

function Test-DockWindow([string]$Label, [int]$Width, [int]$Height, [string]$Scene = 'Home/10088') {
    $dir = New-Item -ItemType Directory -Path "$folder\$Label"
    $log = Join-Path $dir 'player.log'
    $phase = if ($Label -in 'widths','natural') { $Label } else { 'yes' }
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $Width -screen-height $Height --source ""$library"" --scene $Scene --check ""$dir"" --window-test yes --dock-test $phase -logFile ""$log"""
    $player = [LumaTestWindow]::new($exe, $options)
    try { $player.VerifyExit() } finally { $player.Dispose() }
    if (Select-String -LiteralPath $log -Quiet -Pattern '^(\w+Exception|PROBE_FAIL)') { throw "Player exception in $log" }
    if ($phase -eq 'natural') {
        $frames = @(Select-String -LiteralPath $log -Pattern '^PROBE_NATURAL_FRAME ')
        if ($frames.Count -lt 8 -or $frames.Count -ne @(Get-ChildItem -LiteralPath $dir -File -Filter 'dock-*.png').Count -or
            !(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_NATURAL_DOCK ') -or
            !(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_COMPLETE failures=0$')) { throw "Natural dock failed in $log" }
        "OK - $log"
        return
    }
    if ($phase -eq 'widths') {
        if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_DOCK_WIDTHS captures=11 size=720x720 ') -or
            !(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_COMPLETE failures=0$')) { throw "Dock resize failed in $log" }
        "OK - $log"
        return
    }
    foreach ($key in "DOCK_RESTORE $Scene visible=True captured=0$", 'DOCK_HIT .* arrows=True tools=True settled=True$', 'LEVEL_KEY muted=True .* paused=True settings=True$',
        "PANELS $Scene .* restored=True$", 'COMPLETE failures=0$') {
        if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_$key")) { throw "Missing $key in $log" }
    }
    foreach ($code in 'zh','zh-TW','ja','en') {
        if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_DOCK_SPACING locale=$code size=${Width}x$Height ")) {
            throw "Missing split dock spacing for $code in $log"
        }
        foreach ($panel in 'dock','menu','levels-0','levels-3') {
            $png = "$dir\$panel-$code.png"
            if (!(Test-Path -LiteralPath $png -PathType Leaf)) { throw "Missing $png" }
        }
    }
    "OK - $log"
}

Test-DockWindow natural 1280 720
Test-DockWindow widths 1280 720
Test-DockWindow square 720 720
Test-DockWindow wide 1680 720
Test-DockWindow 480 854 480
Test-DockWindow 720 1280 720
Test-DockWindow 1080 1920 1080
Test-DockWindow story 1280 720 'Scenario/5200001'
Test-DockWindow story480 854 480 'Scenario/5200001'
