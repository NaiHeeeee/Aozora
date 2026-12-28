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
foreach ($case in '10088-854x480','10088-1280x720','5200001-1280x720') {
    $id,$size = $case -split '-'
    $width,$height = $size -split 'x'
    $scene = if ($id -eq '10088') { 'Home/10088' } else { 'Scenario/5200001' }
    $dir = New-Item -ItemType Directory -Path "$folder\$case"
    $log = Join-Path $dir 'player.log'
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $width -screen-height $height --source ""$library"" --scene $scene --check ""$dir"" --window-test yes --loading-test yes -logFile ""$log"""
    $player = [LumaTestWindow]::new($exe, $options)
    try { $player.VerifyExit() } finally { $player.Dispose() }
    $checks = @("LOADING start=$scene .*restored=$scene ", 'COMPLETE failures=0$')
    if ($id -eq '10088') {
        $checks += 'CANCEL scene=Home/10088 .*retained=True .*paused=True$'
        $checks += 'REVERSE latest=Home/10000 released=True$'
    }
    foreach ($line in $checks) {
        if (!(Select-String -LiteralPath $log -Pattern "^PROBE_$line" -Quiet)) { throw "Missing $line in $log" }
    }
    "OK - $case"
}
