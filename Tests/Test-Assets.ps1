#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param([Parameter(Mandatory)][string]$Source,
    [ValidatePattern("^[a-zA-Z0-9_-]+$")][string]$Name = (Get-Date -Format yyyyMMdd-HHmmss),
    [switch]$LibraryOnly)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\NativeFixture.ps1"
$root = Split-Path $PSScriptRoot
$testBuild = Get-FixtureRoot "$root\Build\PreferenceCheck"
$exe = Get-FixturePath $testBuild 'Aozora.exe'
Assert-PreferencePlayer $exe
$library = Get-FixtureRoot $Source
if ([IO.Path]::GetFileName($library) -ieq 'library.json') { $library = [IO.Path]::GetDirectoryName($library) }
$folder = Get-FixtureRoot "$root\Build\Checks\$Name"
if ($folder -eq $library -or $folder.StartsWith(($library.TrimEnd('\') + '\'), [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Test output must be outside the source library.'
}
$null = New-Item -ItemType Directory -Path $folder
$fixture = Join-Path $folder 'fixture'
. "$PSScriptRoot\WindowCheck.ps1"

function Publish-TestRevision([string]$Phase) {
    & "$PSScriptRoot\New-AssetFixture.ps1" -Source $library -Destination $fixture -Phase $Phase
}

function Complete-TestRequest([string]$Dir, [string]$Step, [string]$Revision) {
    $request = Join-Path $Dir "$Step.request"
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while (![IO.File]::Exists($request) -and $timer.Elapsed.TotalSeconds -lt 65) {
        Start-Sleep -Milliseconds 100
    }
    if (![IO.File]::Exists($request)) { throw "No $Step request in $Dir" }
    Publish-TestRevision $Revision
    $null = New-Item -ItemType File -Path "$Dir\$Step.done"
}

function Test-AssetWindow([string]$Label, [string]$Phase, [string]$Language = 'zh',
    [int]$Width = 1280, [int]$Height = 720) {
    $dir = New-Item -ItemType Directory -Path "$folder\$Label"
    $log = Join-Path $dir 'player.log'
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $Width -screen-height $Height --check ""$dir"" --window-test yes --asset-test $Phase --language $Language -logFile ""$log"" --fixture ""$fixture"""
    if ($Phase -eq 'NoLibrary') {
        # Leave the installation hint untouched. An explicit missing path isolates packaged builds with a hint.
        if (Test-Path -LiteralPath (Get-FixturePath $testBuild 'Library.txt')) {
            $options += " --source ""$dir\not-installed"""
        }
    } elseif ($Phase -in 'Full','Update','ColdMain','ColdDependency','ColdRestored') {
        $options += " --source ""$library"" --scene Home/10088"
    } else { $options += " --source ""$fixture""" }
    if ($Phase -in 'Retry','MusicRecovery') { $options += ' --scene Home/10088' }
    if ($Phase -in 'NoManifest','EmptyVoice','DamagedVoice') { $options += ' --scene Home/10000' }
    if ($Phase -eq 'Incomplete') { $options += ' --scene Home/10001' }
    if ($LibraryOnly) {
        $options += ' --library-only yes'
        if ($Phase -eq 'Full') {
            $null = New-Item -ItemType Directory -Path "$dir\EmptyFolder","$dir\UnknownFormat"
            [IO.File]::WriteAllText("$dir\UnknownFormat\library.json", '{"format":999,"revision":"new","indexSha256":"unsupported"}')
        }
    }
    Assert-PreferencePlayer $exe
    $player = [LumaTestWindow]::new($exe, $options)
    try {
        switch ($Phase) {
            'Update' { Complete-TestRequest $dir update Conflict }
            'Retry' { Complete-TestRequest $dir repair Restore }
            'MusicRecovery' {
                Complete-TestRequest $dir restore SongRestore
                Complete-TestRequest $dir replace SongGain
                Complete-TestRequest $dir rename SongRename
                Complete-TestRequest $dir damage SongDamaged
            }
        }
        $player.VerifyExit()
    } finally { $player.Abort(); $player.Dispose() }
    $size = if ($LibraryOnly) { '\d+x\d+' } else { "$($Width)x$Height" }
    $pattern = "^PROBE_ASSETS phase=$Phase size=$size locale=$Language scenes=\d+ product=Aozora-PreferenceCheck libraryOnly=$([bool]$LibraryOnly)$"
    if (!(Select-String -LiteralPath $log -Quiet -Pattern $pattern)) { throw "Wrong asset probe: $log" }
    if ($Phase -eq 'NoLibrary' -and !(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_ASSET_RECOVERY scene=Home/10088 paused=False overlay=False$')) {
        throw "Missing first-launch recovery: $log"
    }
    if (!$LibraryOnly -and $Phase -in 'NoManifest','Incomplete','EmptyVoice') {
        $issue = if ($Phase -eq 'NoManifest') { 'Contents' } else { 'Object' }
        if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_BAD_LIBRARY phase=$Phase issue=$issue file=\S+$")) {
            throw "Missing verification evidence: $log"
        }
    }
    if ($LibraryOnly -and (Get-ChildItem -LiteralPath $dir -File -Filter '*.png')) { throw "Unexpected capture: $dir" }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_COMPLETE failures=0$')) { throw "Asset probe failed: $log" }
    if (Select-String -LiteralPath $log -Quiet -Pattern '^(NullReferenceException|ArgumentException|InvalidOperationException|MissingReferenceException|IndexOutOfRangeException)') { throw "Player exception: $log" }
    "OK - $log"
}

Publish-TestRevision Empty
Test-AssetWindow zh Empty
Test-AssetWindow tw Empty zh-TW
Test-AssetWindow ja Empty ja
Test-AssetWindow en Empty en
if (!$LibraryOnly) {
    Test-AssetWindow wide Empty zh 1680 720
    Test-AssetWindow small Empty zh 854 480
    Test-AssetWindow square Empty zh 720 720
}
foreach ($phase in 'Broken','Recovery','NoManifest','Incomplete') {
    Publish-TestRevision $phase
    Test-AssetWindow $phase $phase
    if (!$LibraryOnly -and $phase -eq 'Recovery') { Test-AssetWindow no-library NoLibrary }
}
if ($LibraryOnly) { Test-AssetWindow full-library Full en }
else { Test-AssetWindow full-square Full en 720 720 }
Test-AssetWindow retry Retry
foreach ($phase in 'ColdMain','ColdDependency','ColdRestored','EmptyVoice','DamagedVoice') {
    Publish-TestRevision $phase
    Test-AssetWindow $phase $phase
}
Publish-TestRevision SongInitial
Test-AssetWindow music-recovery MusicRecovery
Publish-TestRevision Ready
Test-AssetWindow full Update
