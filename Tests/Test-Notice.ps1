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

function Test-NoticeWindow([string]$Label, [int]$Width, [int]$Height, [string]$Scene = 'Home/10088', [switch]$Motion) {
    $dir = New-Item -ItemType Directory -Path "$folder\$Label"
    $log = Join-Path $dir 'player.log'
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $Width -screen-height $Height --source ""$library"" --scene $Scene --check ""$dir"" --window-test yes --notice-test yes -logFile ""$log"""
    if ($Motion) { $options += " --notice-motion yes" }
    $player = [LumaTestWindow]::new($exe, $options)
    try { $player.VerifyExit() } finally { $player.Dispose() }
    foreach ($key in 'SKIP ', 'PAUSED_PRESS prompt=True paused=True frozen=True$', 'PAUSED_DOCK ', 'MODAL_ESCAPE paused=True frozen=True capture=0$', 'ENTER target=300 ', 'COMPLETE failures=0$') {
        if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_$key")) { throw "Missing $key in $log" }
    }
    if ($Scene -in 'Home/10088','Scenario/9000200001' -and
        !(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_NOTICE_EDIT $Scene$")) { throw "Missing dialog edit test in $log" }
    if (!$Motion -and $Scene -eq 'Home/10088' -and
        !(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_NOTICE_CONFIRM paused=True frozen=True$')) { throw "Missing paused skip test in $log" }
    if ($Motion) {
        foreach ($second in 4..9) {
            if (!(Test-Path -LiteralPath "$dir\$second.png" -PathType Leaf) -or
                !(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_INTERVAL at=$second .* frozen=True$")) { throw "Missing held frame $second in $log" }
        }
    }
    if ($Motion -or $Scene -ne 'Home/10088') {
        foreach ($shot in 'dust-start','dust-end') {
            if (!(Test-Path -LiteralPath "$dir\$shot.png" -PathType Leaf)) { throw "Missing $shot" }
        }
        if ($Scene -in 'Scenario/9000200002','Scenario/9000200003') {
            if ((Select-String -LiteralPath $log -Pattern '^PROBE_SHADER sample=material step=[1-5] ').Count -ne 5 -or
                !(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_SHADER sample=hold step=1 changed=0$') -or
                !(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_GLOW_RANGE hdr=False blue=\d+ changed=\d+$')) {
                throw "Material clock check failed in $log"
            }
        }
        $moving = switch ($Scene) {
            'Home/10101' { 20 }
            'Scenario/9000200001' { 16 }
            'Scenario/9000200002' { 3 }
            'Scenario/9000200003' { 9 }
            'Scenario/9000200004' { 5 }
            default { '[1-9]\d*' }
        }
        if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_NOTICE_DUST active=\d+ moving=$moving poseFrozen=True ")) { throw "Notice motion failed in $log" }
    }
    if (Select-String -LiteralPath $log -Quiet -Pattern '^(\w+Exception|PROBE_FAIL)') { throw "Player exception in $log" }
    foreach ($shot in 'skip-notice','skip-paused','skip-hover','skip-pressed','skip-drag-out','notice-zh','notice-zh-TW','notice-en','notice-ja','enter-before','enter-0','enter-50','enter-100','enter-200','enter-300') {
        if (!(Test-Path -LiteralPath "$dir\$shot.png" -PathType Leaf)) { throw "Missing $shot" }
    }
    "OK - $log"
}

Test-NoticeWindow square 720 720
Test-NoticeWindow wide 1680 720
Test-NoticeWindow 480 854 480
Test-NoticeWindow 720 1280 720
Test-NoticeWindow 1080 1920 1080
Test-NoticeWindow story 1280 720 'Scenario/9000200001'
Test-NoticeWindow sea 1280 720 'Home/10101' -Motion
foreach ($id in 10088,10122,10134,20007) { Test-NoticeWindow "home-$id" 1280 720 "Home/$id" -Motion }
Test-NoticeWindow stars 1280 720 'Scenario/9000200002'
Test-NoticeWindow dust 1280 720 'Scenario/9000200003'
Test-NoticeWindow layers 1280 720 'Scenario/9000200004' -Motion
