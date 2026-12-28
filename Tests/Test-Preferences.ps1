#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param([Parameter(Mandatory)][string]$Source, [ValidatePattern("^[a-zA-Z0-9_-]+$")][string]$Name = (Get-Date -Format yyyyMMdd-HHmmss))
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
. "$PSScriptRoot\NativeFixture.ps1"
$exe = Join-Path $root 'Build\PreferenceCheck\Aozora.exe'
Assert-PreferencePlayer $exe
$sourcePath = (Resolve-Path -LiteralPath $Source).Path
$folder = New-Item -ItemType Directory -Path "$root\Build\Checks\$Name"
$fixture = Join-Path $folder 'Fixture'
& "$PSScriptRoot\New-PreferenceFixture.ps1" -Source $sourcePath -Destination $fixture
. "$PSScriptRoot\WindowCheck.ps1"
$failed = @()
foreach ($phase in 'write','default','last','random','empty','explicit','invalid','broken','reset') {
    $log = Join-Path $folder "$phase.log"
    $options = "-force-gfx-direct -screen-width 1280 -screen-height 720 -screen-fullscreen 0 -logFile ""$log"" --check ""$folder"" --preference-test $phase"
    if ($phase -eq 'write') { $options += " --source ""$sourcePath"" --scene Home/10088" }
    if ($phase -eq 'explicit') { $options += " --scene Home/10088" }
    if ($phase -eq 'broken') { $options += " --source ""$fixture""" }
    if ($phase -eq 'reset') { $options += ' --window-test yes' }
    $player = [LumaTestWindow]::new($exe, $options)
    try { $player.VerifyExit() } finally { $player.Dispose() }
    Select-String -LiteralPath $log -Pattern '^PROBE_PREFS|^PROBE_FAIL|^PROBE_COMPLETE|^LOAD_FAILED' | Select-Object -ExpandProperty Line
    if (!(Select-String -LiteralPath $log -Pattern "^PROBE_PREFS phase=$phase product=Aozora-PreferenceCheck " -Quiet)) { throw "Wrong test product or missing stage: $log" }
    if (!(Select-String -LiteralPath $log -Pattern '^PROBE_COMPLETE failures=0$' -Quiet)) { $failed += $phase }
}
if ($failed.Count) { throw "Failed preference checks: $failed" }
"OK - $folder"
