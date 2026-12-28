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
. "$PSScriptRoot\NativeFixture.ps1"
$root = Split-Path $PSScriptRoot
$build = Get-FixtureRoot "$root\Build\PreferenceCheck"
$exe = Get-FixturePath $build 'Aozora.exe'
$library = Get-FixtureRoot $Source
if ([IO.Path]::GetFileName($library) -ieq 'library.json') { $library = [IO.Path]::GetDirectoryName($library) }
if (!(Test-Path -LiteralPath (Get-FixturePath $library 'library.json') -PathType Leaf)) { throw 'Source must be a native library root.' }
$folder = Get-FixtureRoot "$root\Build\Checks\$Name"
if ($folder -eq $library -or $folder.StartsWith(($library.TrimEnd('\') + '\'), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Checks must be outside the source library.'
}

Assert-PreferencePlayer $exe -Exclusive
$null = New-Item -ItemType Directory -Path $folder
. "$PSScriptRoot\WindowCheck.ps1"

# Unity may append _h<digits> to a value name. Read only values owned by this check.
. "$PSScriptRoot\WindowProfile.ps1"
$keys = @('Screenmanager Resolution Width','Screenmanager Resolution Height','Screenmanager Fullscreen mode',
    'Screenmanager Resolution Use Native','Screenmanager Is Fullscreen','Screenmanager Window Position X',
    'Screenmanager Window Position Y','Screenmanager Monitor Index','Installation','Last','Source',
    'Browser.Location','Home/10088/seconds','Home/10088/voice','Home/10088/language','Home/10088/subtitles')
if ($Preferences) { $keys += 'LaunchAtLogin','ViaRegistry','CustomIntro' }
else { $keys += 'GuideComplete','Language' } # Combined guide + skip runs with persistence.
function New-SilentWave([string]$Path) {
    # Two seconds of zero-valued PCM, 16 kHz mono, signed 16-bit.
    $data = [byte[]]::new(16000 * 2 * 2)
    $writer = [IO.BinaryWriter]::new([IO.File]::Open($Path, [IO.FileMode]::CreateNew))
    try {
        $writer.Write([Text.Encoding]::ASCII.GetBytes('RIFF'))
        $writer.Write(36 + $data.Length)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt '))
        $writer.Write(16)
        $writer.Write([int16]1)
        $writer.Write([int16]1)
        $writer.Write(16000)
        $writer.Write(32000)
        $writer.Write([int16]2)
        $writer.Write([int16]16)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('data'))
        $writer.Write($data.Length)
        $writer.Write($data)
    } finally { $writer.Dispose() }
}

function New-StartupFixture([string]$Path, [string]$Mode) {
    $fixtureRoot = (New-Item -ItemType Directory -Path $Path).FullName
    $original = "$folder\fixture\media"
    $media = "$fixtureRoot\media"
    if ($Mode -eq 'linked') {
        $null = New-Item -ItemType Junction -Path $media -Target $original
    } else {
        $null = New-Item -ItemType Directory -Path $media
    }
    $movie = '开场 test.mp4'
    $sound = '静音 test.wav'
    $video = "$media\$movie"
    $audio = "$media\$sound"
    $config = @{}
    if ($Mode -ne 'audio') { $config.video = $video }
    if ($Mode -notin 'video','embedded') { $config.audio = $audio }
    $null = New-Item -ItemType File -Path "$fixtureRoot\startup.json" -Value ($config | ConvertTo-Json)

    if ($Mode -eq 'both') {
        $pattern = "color=c=black:s=320x180:r=24:d=2,drawbox=x=32:y=24:w=88:h=52:color=red:t=fill:enable='lt(t,1)',drawbox=x=200:y=104:w=88:h=52:color=blue:t=fill:enable='gte(t,1)'"
        & ffmpeg.exe -nostdin -hide_banner -loglevel error -n -f lavfi -i $pattern -an -c:v libx264 -profile:v baseline -pix_fmt yuv420p -g 24 -bf 0 -movflags +faststart $video
        if ($LASTEXITCODE -ne 0) { throw "Video fixture failed: $video" }
        $probe = & ffprobe.exe -v error -show_entries 'stream=codec_type,codec_name,nb_frames' -of json $video | ConvertFrom-Json
        if ($LASTEXITCODE -ne 0 -or $probe.streams.Count -ne 1 -or $probe.streams[0].codec_type -ne 'video' -or
            $probe.streams[0].codec_name -ne 'h264' -or $probe.streams[0].nb_frames -ne '48') { throw "Expected 48 silent video frames: $video" }
        New-SilentWave $audio
        if ((Get-Item -LiteralPath $audio).Length -ne 64044) { throw "Invalid PCM fixture: $audio" }
    } else {
        if ($Mode -eq 'embedded') {
            & ffmpeg.exe -nostdin -hide_banner -loglevel error -n -i "$original\$movie" -i "$original\$sound" -c:v copy -c:a aac -shortest $video
            if ($LASTEXITCODE) { throw "Embedded audio fixture failed: $video" }
        }
        if ($Mode -eq 'video') { [IO.File]::Copy("$original\$movie", $video) }
        if ($Mode -in 'audio','broken') { [IO.File]::Copy("$original\$sound", $audio) }
        if ($Mode -eq 'broken') { $null = New-Item -ItemType File -Path $video -Value 'invalid mp4' }
    }
}

function Test-StartupWindow([string]$Label, [int]$Width, [int]$Height, [string]$Phase) {
    $dir = New-Item -ItemType Directory -Path "$folder\$Label"
    $log = Join-Path $dir 'player.log'
    $fixture = "$folder\fixture"
    if ($Phase -eq 'silent') { $fixture = "$folder\audio\fixture" }
    if ($Phase -in 'audio','video','embedded','broken','missing','linked') {
        $fixture = "$dir\fixture"
        New-StartupFixture $fixture $Phase
    }
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $Width -screen-height $Height --check ""$dir"" --window-test yes -logFile ""$log"""
    $options += " --source ""$library"" --scene Home/10088 --startup-fixture ""$fixture"" --startup-test $Phase"
    if ($Preferences) { $options += ' --preference-test startup' }
    if ($Label -eq 'guide') { $options += ' --guide-test flow' }
    Assert-PreferencePlayer $exe -Exclusive
    $player = [LumaTestWindow]::new($exe, $options)
    try { $player.VerifyExit() } finally { $player.Abort(); $player.Dispose() }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_STARTUP phase=$Phase size=$($Width)x$Height(?:\s|$)")) { throw "Wrong window: $log" }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_COMPLETE failures=0$')) { throw "Startup failed: $log" }
    if (Select-String -LiteralPath $log -Quiet -Pattern '^(\w+Exception|PROBE_FAIL)') { throw "Player exception: $log" }
    if ($Phase -eq 'video' -and !(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_SILENT_VIDEO samples=0$')) { throw "Unexpected audio in silent video: $log" }
    if ($Phase -in 'flow','write') {
        if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_LOGIN memoryTask=True registered=False$')) { throw "Missing simulated login: $log" }
        $expected = if ($Phase -eq 'write') { 'login=True registry=True intro=True simulated=5' } else { 'login=False registry=True intro=False simulated=4' }
        if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_STARTUP_SETTINGS $expected$")) { throw "Unexpected startup transitions: $log" }
    }
    if ($Phase -eq 'restore' -and !(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_STARTUP_RESTORED login=True registry=True intro=True$')) {
        throw "Missing startup settings on restart: $log"
    }
    if ($Label -eq 'guide' -and !(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_GUIDE_REPLAY same=True paused=False settings=False$')) {
        throw "Incomplete guide replay after startup: $log"
    }
    $images = switch ($Phase) {
        'write' { 'startup-failed.png' }
        'flow' { 'startup-failed.png'; foreach ($locale in 'zh','zh-TW','ja','en') { "startup-$locale.png"; "intro-$locale.png" } }
        'media' { 'startup-red.png'; 'startup-blue.png' }
    }
    foreach ($image in $images) {
        if (!(Test-Path -LiteralPath "$dir\$image" -PathType Leaf) -or (Get-Item -LiteralPath "$dir\$image").Length -eq 0) {
            throw "Missing capture: $dir\$image"
        }
    }
    "OK - $log"
}

New-StartupFixture "$folder\fixture" both
Assert-PreferencePlayer $exe -Exclusive
$savedValues = Save-LumaWindowValues $keys
try {
    if ($Preferences) {
        foreach ($phase in 'write','restore') { Test-StartupWindow $phase 1280 720 $phase }
    } else {
        Test-StartupWindow 720 1280 720 flow
        Test-StartupWindow 480 854 480 flow
        Test-StartupWindow square 720 720 flow
        Test-StartupWindow 1080 1920 1080 flow
        foreach ($phase in 'media','skip','audio','silent','video','embedded','broken','missing','linked','recovery') { Test-StartupWindow $phase 1280 720 $phase }
        Test-StartupWindow guide 1280 720 skip
    }
} finally {
    Restore-LumaWindowValues $savedValues $keys
}
