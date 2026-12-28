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
foreach ($size in 'actions','translated','cues','854x480','1280x720','720x720','1920x1080','1680x720','segments','localized') {
    $mode = if ($size -in 'actions','translated','cues','segments','localized') { $size } else { 'captions' }
    $width,$height = if ($mode -ne 'captions') { 1280,720 } else { $size -split 'x' }
    $dir = New-Item -ItemType Directory -Path "$folder\$size"
    $log = Join-Path $dir 'player.log'
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $width -screen-height $height --source ""$library"" --scene Home/10088 --check ""$dir"" --window-test yes --dialog-test $mode -logFile ""$log"""
    $player = [LumaTestWindow]::new($exe, $options)
    try { $player.VerifyExit() } finally { $player.Dispose() }
    if (!(Select-String -LiteralPath $log -Pattern '^PROBE_COMPLETE failures=0$' -Quiet)) { throw $log }
    if ($mode -eq 'actions') {
        $points = @(Select-String -LiteralPath $log -Pattern '^PROBE_ACTION_TEXT ')
        if ($points.Count -ne 10) { throw "Missing action text checks in $log" }
        'OK - 10 action text checkpoints'
        continue
    }
    if ($mode -eq 'translated') {
        $points = @(Select-String -LiteralPath $log -Pattern '^PROBE_TRANSLATED ')
        if ($points.Count -ne 7) { throw "Missing translated cue checks in $log" }
        "OK - translated cues, $($points.Count) checkpoints"
        continue
    }
    if ($mode -eq 'cues') {
        foreach ($pattern in 'MUTE_CUE ', 'MUTE_EFFECT starts=1 muted=True listener=0', 'THAI id=10000 script=True', 'THAI id=20044 script=True', 'THAI id=10004 script=True') {
            if (!(Select-String -LiteralPath $log -Pattern "^PROBE_$pattern" -Quiet)) { throw "Missing $pattern in $log" }
        }
        $points = @(Select-String -LiteralPath $log -Pattern '^PROBE_SCRIPT ')
        if ($points.Count -ne 8) { throw "Missing action script checks in $log" }
        'OK - muted cues, Thai text and eight script checkpoints'
        continue
    }
    if ($mode -in 'segments','localized') {
        $points = @(Select-String -LiteralPath $log -Pattern '^PROBE_SEGMENT ')
        $expected = if ($mode -eq 'localized') { 7 } else { 13 }
        if ($points.Count -ne $expected) { throw "Missing segment checks in $log" }
        "OK - $mode, $($points.Count) checkpoints"
        continue
    }
    foreach ($language in 'Japanese','Korean','English','Thai','TraditionalChinese','SimplifiedChinese') {
        if (!(Select-String -LiteralPath $log -Pattern "^PROBE_CAPTION_WINDOW language=$language system=True top=[1-9]\d* bottom=[1-9]\d* paused=True$" -Quiet)) {
            throw "Missing caption check $language in $log"
        }
    }
    "OK - $size, six languages"
}
