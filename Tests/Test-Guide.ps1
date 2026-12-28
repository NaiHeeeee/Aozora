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
$root = Split-Path $PSScriptRoot
# Unity can update window preferences even when the app itself is in check mode.
. "$PSScriptRoot\NativeFixture.ps1"
$exe = Join-Path $root 'Build\PreferenceCheck\Aozora.exe'
Assert-PreferencePlayer $exe
$library = (Resolve-Path -LiteralPath $Source).Path
$folder = New-Item -ItemType Directory -Path "$root\Build\Checks\$Name"

. "$PSScriptRoot\WindowCheck.ps1"

function Test-GuideWindow([string]$Label, [int]$Width, [int]$Height, [string]$Phase) {
    $dir = New-Item -ItemType Directory -Path "$folder\$Label"
    $log = Join-Path $dir 'player.log'
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $Width -screen-height $Height --scene Home/10088 --check ""$dir"" --window-test yes --guide-test $Phase -logFile ""$log"""
    if ($Phase -in 'flow','interrupt','resume') { $options += " --source ""$library""" }
    if ($Phase -in 'recover','known') {
        $options = $options.Replace('Home/10088','Home/10000') + " --source ""$dir\missing"" --fixture ""$library"""
    }
    $player = [LumaTestWindow]::new($exe, $options)
    try { $player.VerifyExit() } finally { $player.Dispose() }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_GUIDE phase=$Phase size=$($Width)x$Height ")) { throw "Wrong window: $log" }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_COMPLETE failures=0$')) { throw "Guide failed: $log" }
    if (Select-String -LiteralPath $log -Quiet -Pattern '^(PROBE_FAIL|[A-Za-z.]+Exception:)') { throw "Guide exception: $log" }
    if ($Phase -eq 'flow') {
        if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_GUIDE_REPLAY same=True paused=False settings=False$')) {
            throw "Guide did not return to playback: $log"
        }
        if ($Height -eq 480 -and !(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_GUIDE_END page=[23] lang=\S+ scroll=[1-9]')) {
            throw "No scrollable help page on a short window: $log"
        }
        foreach ($extra in 'list','about','tint-0') {
            if (!(Test-Path -LiteralPath "$dir\guide-$extra.png")) { throw "Missing $label $extra" }
        }
        foreach ($locale in 'zh','zh-TW','ja','en') {
            foreach ($page in '1','2','2-end','3','3-end','4','5') {
                if (!(Test-Path -LiteralPath "$dir\guide-$page-$locale.png")) { throw "Missing $label $locale $page" }
            }
        }
    }
    "OK - $log"
}

. "$PSScriptRoot\WindowProfile.ps1"
$keys = @('Screenmanager Resolution Width','Screenmanager Resolution Height','Screenmanager Fullscreen mode',
    'Screenmanager Resolution Use Native','Screenmanager Is Fullscreen','Screenmanager Window Position X',
    'Screenmanager Window Position Y','Screenmanager Monitor Index','GuideComplete','Language','Last','Source',
    'Browser.Location','DefaultCaption','DefaultVoice','CustomIntro','Installation','Home/10088/seconds',
    'Home/10088/voice','Home/10088/language','Home/10088/subtitles')
$savedValues = Save-LumaWindowValues $keys
try {
    if ($Preferences) {
        foreach ($phase in 'interrupt','resume','restart','recover','known') { Test-GuideWindow $phase 1280 720 $phase }
    } else {
        Test-GuideWindow 720 1280 720 flow
        Test-GuideWindow 480 854 480 flow
        Test-GuideWindow 1080 1920 1080 flow
        Test-GuideWindow square 720 720 flow
        Test-GuideWindow wide 1680 720 flow
    }
} finally {
    Restore-LumaWindowValues $savedValues $keys
}
