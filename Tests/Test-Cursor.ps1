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
$standalone = Join-Path $folder 'fixture'
& "$PSScriptRoot\New-AssetFixture.ps1" -Source $library -Destination $standalone -Phase Standalone
foreach ($height in 480,720,1080,1600) {
    $data = if ($height -in 720,1080) { $library } else { $standalone }
    $width = @{480=854;720=1280;1080=1920;1600=2560}[$height]
    $phase = if ($height -eq 720) { 'cursor' } else { 'yes' }
    $dir = New-Item -ItemType Directory -Path "$folder\$height"
    $log = Join-Path $dir 'player.log'
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $width -screen-height $height --source ""$data"" --scene Home/10088 --check ""$dir"" --window-test yes --pointer-test $phase -logFile ""$log"""
    $player = [LumaTestWindow]::new($exe, $options)
    try { $player.VerifyExit() } finally { $player.Dispose() }
    $checks = @("PIXEL size=$($width)x$height ", 'COLOR ', 'RESTART .*same=True', 'TURN .*outerSpike=', 'TAPER ', 'BEND ', 'DIAGONAL ', 'POINTER_PATH ', 'COMPLETE failures=0$')
    $checks += 'POINTER_SHADER ready=True'
    $checks += 'CURSOR_IMAGE local=(True|False) sha256=[0-9A-F]{64}$', 'AOZORA_CURSOR size=32 hotspot=2,1 restored=True', 'BURST triangles=', 'GLOW offset ', 'GLOW edge '
    foreach ($key in $checks) {
        if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_$key")) { throw "Missing $key in $log" }
    }
    Select-String -LiteralPath $log -Pattern '^PROBE_(DIAGONAL|BEND|TURN|RESTART|PIXEL|CURSOR_IMAGE|AOZORA_CURSOR|POINTER_SHADER|BURST|GLOW|COLOR|POINTER_PATH|COMPLETE) ' | Select-Object -ExpandProperty Line
}
