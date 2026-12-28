#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param([ValidatePattern("^[a-zA-Z0-9_-]+$")][string]$Name = (Get-Date -Format yyyyMMdd-HHmmss), [string]$Source,
    [switch]$CheckResourceFeed)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\NativeFixture.ps1"
. "$PSScriptRoot\WindowCheck.ps1"
$root = Split-Path $PSScriptRoot
$build = Get-FixtureRoot "$root\Build\PreferenceCheck"
$exe = Get-FixturePath $build 'Aozora.exe'
Assert-PreferencePlayer $exe -Exclusive
if ($Source) {
    $Source = Get-FixtureRoot $Source
    if (Test-Path -LiteralPath "$build\Aozora_Data\Managed\Aozora.SpineUnity.dll") {
        throw 'Use -Source only with the library-only test build.'
    }
}
$hint = Join-Path $build 'Library.txt'
if ((Test-Path -LiteralPath $hint) -and [IO.File]::ReadAllText($hint).Trim()) {
    throw 'Build with -PreferenceTest and no -Source to test first launch.'
}
$folder = New-Item -ItemType Directory -Path "$root\Build\Checks\$Name"
foreach ($size in '1280x720','854x480','880x960') {
    $width, $height = $size.Split('x')
    $dir = New-Item -ItemType Directory -Path "$folder\$size"
    $log = Join-Path $dir 'player.log'
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $width -screen-height $height --check ""$dir"" --window-test yes --asset-test NoLibrary --language zh -logFile ""$log"""
    $online = $CheckResourceFeed -and $size -eq '854x480'
    if ($online) { $options += ' --catalog-check yes' }
    $session = [LumaTestWindow]::new($exe, $options)
    try { $session.VerifyExit() } finally { $session.Dispose() }
    $lines = Get-Content -LiteralPath $log
    if ($lines -cnotcontains 'PROBE_WELCOME languages=4 requests=0' -or
        $lines -cnotcontains 'PROBE_COMPLETE failures=0' -or
        $lines -match '(^ERROR:|^Shader error|^PROBE_FAIL|^GUI Error|^Assertion failed|Exception:)') {
        throw "First launch failed at $size. Check $log"
    }
    if (!($lines -match '^PROBE_CUES press=[1-9][0-9]+ back=[1-9][0-9]+ local=(True|False),(True|False)$')) {
        throw "Missing button sound checks. See $log"
    }
    foreach ($page in 'zh','zh-TW','en','ja','path') {
        if (!(Test-Path -LiteralPath "$dir\welcome-$page.png" -PathType Leaf)) { throw "Missing $page capture at $size." }
        if ($page -ne 'path' -and !(Test-Path -LiteralPath "$dir\license-$page.png" -PathType Leaf)) {
            throw "Missing $page license capture at $size."
        }
    }
    if ($online) {
        if (!($lines -match '^PROBE_CATALOG offered=[1-9][0-9]* bytes=[1-9][0-9]* checks=1$') -or
            !(Test-Path -LiteralPath "$dir\online-catalog.png")) { throw "Catalog check failed. See $log" }
        $lines -match '^PROBE_CATALOG '
    }
    "PASS $size • 4 languages, no requests before consent, no library"
}

if ($Source) {
    $dir = New-Item -ItemType Directory -Path "$folder\library"
    $log = Join-Path $dir 'player.log'
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width 854 -screen-height 480 --check ""$dir"" --window-test yes --asset-test NoPlayer --language zh --source ""$Source"" -logFile ""$log"""
    $session = [LumaTestWindow]::new($exe, $options)
    try { $session.VerifyExit() } finally { $session.Dispose() }
    $lines = Get-Content -LiteralPath $log
    if (!($lines -match '^PROBE_LIBRARY_ONLY scenes=[1-9][0-9]* bundles=0 requests=0$') -or
        $lines -cnotcontains 'PROBE_COMPLETE failures=0' -or
        $lines -match '^(STAGE |ERROR:|Shader error|PROBE_FAIL|GUI Error|Assertion failed|LOAD_FAILED)|Exception:' -or
        !(Test-Path -LiteralPath "$dir\library-only.png")) { throw "Library-only check failed. See $log" }
    $lines -match '^PROBE_LIBRARY_ONLY '
}
