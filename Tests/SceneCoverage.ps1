#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

. "$PSScriptRoot\NativeFixture.ps1"

function Get-SceneSet([string[]]$Rows) {
    if (!$Rows.Count) { throw 'Empty scene baseline.' }
    $set = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    [long]$id = 0
    foreach ($row in $Rows) {
        if ($row -cnotmatch '\A(Home|Scenario)\t([1-9][0-9]*)\z' -or ![long]::TryParse($Matches[2], [ref]$id)) {
            throw "Invalid baseline row: $row"
        }
        if (!$set.Add($row)) { throw "Duplicate baseline row: $row" }
    }
    return ,$set
}

function ConvertFrom-SceneIndex([byte[]]$Bytes, [string]$Digest) {
    if ((Get-FixtureHash $Bytes) -cne $Digest) { throw 'Bad source digest: index.json' }
    $index = ConvertFrom-Json -AsHashtable -InputObject ([Text.UTF8Encoding]::new($false,$true).GetString($Bytes))
    if ($index.files -isnot [Collections.IDictionary] -or $index.scenes -isnot [array]) { throw 'Invalid scene index.' }
    $rows = foreach ($card in $index.scenes) {
        if ($card.id -isnot [string] -or $card.kind -isnot [string] -or $card.kind -cnotin 'home','scenario') {
            throw 'Invalid native scene card.'
        }
        $kind = if ($card.kind -ceq 'home') { 'Home' } else { 'Scenario' }
        "$kind`t$($card.id)"
    }
    $set = Get-SceneSet $rows
    $documents = @($index.files.Keys | Where-Object { $_.EndsWith('/scene.json', [StringComparison]::Ordinal) })
    if ($documents.Count -ne $set.Count) { throw 'Scene document count differs from the index.' }
    foreach ($file in @('assets.json','artwork.json','music.json') + $documents) {
        if ($index.files[$file] -isnot [string] -or $index.files[$file] -cnotmatch '\A[0-9a-f]{64}\z') {
            throw "Missing or invalid document digest: $file"
        }
    }
    foreach ($row in $rows) {
        $key = $row.Replace("`t",'/').ToLowerInvariant()
        if (!$index.files.Contains("scenes/$key/scene.json")) { throw "Missing scene document: $key" }
        $row
    }
}

function Get-LibraryScenes([string]$Source) {
    $root = Get-FixtureRoot $Source
    if ([IO.Path]::GetFileName($root) -ieq 'library.json') { $root = [IO.Path]::GetDirectoryName($root) }
    $header = Get-Content -Raw -LiteralPath (Get-FixturePath $root 'library.json') -Encoding utf8 | ConvertFrom-Json -AsHashtable
    if ($header.Count -ne 3 -or $header.format -isnot [long] -or $header.format -ne 1 -or
        $header.revision -isnot [string] -or $header.revision -cnotmatch '\A[a-z0-9][a-z0-9_-]{0,95}\z' -or
        $header.indexSha256 -isnot [string] -or $header.indexSha256 -cnotmatch '\A[0-9a-f]{64}\z') {
        throw 'Expected a native library header.'
    }
    $path = Get-FixturePath $root "catalogs/$($header.revision)/index.json"
    ConvertFrom-SceneIndex ([IO.File]::ReadAllBytes($path)) $header.indexSha256
}

function Select-SceneCoverage([string[]]$Rows, [string[]]$Playback, [string]$Baseline) {
    $native = Get-SceneSet $Rows
    if ($Baseline) {
        $reference = Get-SceneSet ([IO.File]::ReadAllLines((Get-FixtureRoot $Baseline)))
    }
    if (!$Playback -or ($Playback.Count -eq 1 -and $Playback[0] -ceq 'all')) {
        if ($Baseline -and !$native.SetEquals($reference)) { throw 'External baseline differs from the current library.' }
        return $Rows
    }
    $selected = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($key in $Playback) {
        $row = $key.Replace('/',"`t")
        if ($key -cnotmatch '\A(Home|Scenario)/[1-9][0-9]*\z' -or !$selected.Add($row)) {
            throw "Invalid or duplicate selection: $key"
        }
        if (!$native.Contains($row) -or ($Baseline -and !$reference.Contains($row))) {
            throw "Missing playback selection: $key"
        }
    }
    $Rows | Where-Object { $selected.Contains($_) }
}

function Resolve-CheckScene([string[]]$Rows, [string]$Scene) {
    if (!$Scene) { return $Rows[0].Replace("`t",'/') }
    $keys = if ($Scene -cmatch '\A[1-9][0-9]*\z') { "Home/$Scene", "Scenario/$Scene" } else { $Scene }
    foreach ($key in $keys) {
        if ($key -cmatch '\A(Home|Scenario)/[1-9][0-9]*\z' -and $Rows -ccontains $key.Replace('/',"`t")) {
            return $key
        }
    }
    throw "Scene not found in library: $Scene"
}

function Assert-SceneCoverage([string[]]$Baseline, [string[]]$Samples) {
    $expected = Get-SceneSet $Baseline
    $actual = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($line in $Samples) {
        if ($line -cnotmatch '\AFRAME sample ([1-9][0-9]*) .+ kind=(Home|Scenario)\z') { throw "Invalid sample: $line" }
        $key = "$($Matches[2])`t$($Matches[1])"
        if (!$actual.Add($key)) { throw "Duplicate sample: $key" }
        if (!$expected.Contains($key)) { throw "Unexpected scene: $key" }
    }
    $expected.ExceptWith($actual)
    if ($expected.Count) { throw "Missing scenes: $($expected -join ', ')" }
}
