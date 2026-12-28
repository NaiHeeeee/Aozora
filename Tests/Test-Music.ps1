#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param([Parameter(Mandatory)][string]$Source,
    [ValidatePattern("^[a-zA-Z0-9_-]+$")][string]$Name = (Get-Date -Format yyyyMMdd-HHmmss),
    [switch]$Preferences, [switch]$Audition, [switch]$IsolatedFlow)
$ErrorActionPreference = 'Stop'
if ($Audition -and !$Preferences) { throw 'Use -Audition only with -Preferences and the isolated player.' }
if ($IsolatedFlow -and $Preferences) { throw 'Run -IsolatedFlow separately from preference tests.' }
$root = Split-Path $PSScriptRoot
. "$PSScriptRoot\NativeFixture.ps1"
$exe = Join-Path $root 'Build\PreferenceCheck\Aozora.exe'
$library = (Resolve-Path -LiteralPath $Source).Path
Assert-PreferencePlayer $exe
$folder = New-Item -ItemType Directory -Path "$root\Build\Checks\$Name"
. "$PSScriptRoot\WindowCheck.ps1"

function Test-MusicWindow([string]$Label, [int]$Width, [int]$Height, [string]$Phase) {
    $dir = New-Item -ItemType Directory -Path "$folder\$Label"
    $log = Join-Path $dir 'player.log'
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $Width -screen-height $Height --check ""$dir"" --window-test yes --music-test $Phase -logFile ""$log"""
    $options += " --source ""$library"" --scene Home/10088"
    if ($Preferences) { $options += ' --preference-test music' }
    if ($Audition) { $options += ' --audition yes' }
    $player = [LumaTestWindow]::new($exe, $options)
    try { $player.VerifyExit(180000) } finally { $player.Dispose() }
    $patterns = if ($Phase -eq 'replay') {
        @('REPLAY_ORIGINAL .* muted=True$', 'REPLAY_CUSTOM id=2 .* paused=0 ', 'REPLAY_INDEPENDENT resumed=[1-9]', 'REPLAY_PENDING id=2 pending=False ', 'COMPLETE failures=0$')
    } else { @("PLAYER phase=$Phase size=$($Width)x$Height ", 'COMPLETE failures=0$') }
    if ($Phase -eq 'write') { $patterns += 'PLAYER_SAVE preview=3 save=2 nextPreview=2$' }
    if ($Phase -eq 'restore') { $patterns += 'PLAYER .*initial=2 custom=True$' }
    if ($Audition) { $patterns += "AUDITION_PREF phase=$Phase saved=2 ready=True$" }
    if ($Phase -eq 'flow') {
        $patterns += 'PLAYER_RETRY original=10023 recovered=1 error=False$', 'PLAYER_EXIT frozen=True audition=0 saved=2$'
        $patterns += "PLAYER_FLOW saved=2 track=3 count=$recordings listener=0", 'PLAYER_ARROW expanded=False ', 'PLAYER_ARROW expanded=True '
        foreach ($state in 'False','True') { $patterns += "PLAYER_SLIDE returning=$state " }
        if ($Label -eq '720') {
            $patterns += 'MUSIC_CLOCK .*repeats=2 .*finished=True'
            foreach ($id in 10027,10028,257,1502) { $patterns += "SONG_END id=$id .*stopped=True wrapped=False$" }
            $patterns += 'SONG_END id=10009 .*stopped=False wrapped=True$'
            $patterns += 'REPLAY_REGION count=1 ', 'REPLAY_END id=10027 wrapped=False ', 'REPLAY_END id=10009 wrapped=True '
        }
        foreach ($locale in 'zh','zh-TW','ja','en') {
            foreach ($group in 'player','queue') {
                if (!(Test-Path -LiteralPath "$dir\$group-$locale.png" -PathType Leaf)) { throw "Missing $group-$locale" }
            }
        }
    }
    foreach ($pattern in $patterns) {
        if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_$pattern")) { throw "Missing $pattern in $log" }
    }
    if (Select-String -LiteralPath $log -Quiet -Pattern '^(\w+Exception|PROBE_FAIL)') { throw "Player exception: $log" }
    "OK - $log"
}

if ($Preferences) {
    foreach ($phase in 'write','restore') { Test-MusicWindow $phase 1280 720 $phase }
} else {
    $base = if (Test-Path -LiteralPath $library -PathType Leaf) { Split-Path -LiteralPath $library } else { $library }
    $header = Get-Content -LiteralPath (Get-FixturePath $base 'library.json') -Raw | ConvertFrom-Json -AsHashtable
    if ($header.revision -cnotmatch '\A[a-z0-9][a-z0-9_-]{0,95}\z') { throw 'Expected a native library.' }
    $catalog = Get-FixturePath $base "catalogs/$($header.revision)"
    $index = [Text.Encoding]::UTF8.GetString((Read-FixtureBytes $catalog 'index.json' $header.indexSha256)) | ConvertFrom-Json -AsHashtable
    $assets = [Text.Encoding]::UTF8.GetString((Read-FixtureBytes $catalog 'assets.json' $index.files['assets.json'])) | ConvertFrom-Json -AsHashtable
    $music = [Text.Encoding]::UTF8.GetString((Read-FixtureBytes $catalog 'music.json' $index.files['music.json'])) | ConvertFrom-Json -AsHashtable
    $recordings = @($music.tracks | ForEach-Object { $assets[$_.asset].sha256 } | Sort-Object -Unique).Count
    if ($IsolatedFlow) { Test-MusicWindow replay 1280 720 replay }
    Test-MusicWindow 720 1280 720 flow
    Test-MusicWindow 480 854 480 flow
    Test-MusicWindow 1080 1920 1080 flow
    Test-MusicWindow square 720 720 flow
}
