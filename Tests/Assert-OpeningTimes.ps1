#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

[CmdletBinding()]
param(
    [Parameter(Mandatory, ParameterSetName='Check')][string]$Baseline,
    [Parameter(Mandatory, ParameterSetName='Check')][string]$Log,
    [Parameter(Mandatory, ParameterSetName='Test')][switch]$SelfTest
)
$ErrorActionPreference = 'Stop'
$header = "Kind`tId`tStartEnd`tIdleStart`tIcons`tDuration"

function Assert-OpeningTimes([string[]]$Rows, [string[]]$Samples) {
    if ($Rows.Count -lt 2 -or $Rows[0] -cne $header) { throw 'Empty or invalid opening baseline.' }
    $expected = @{}
    $markers = @{}
    $seen = [Collections.Generic.HashSet[string]]::new()
    $differences = [Collections.Generic.List[string]]::new()
    [long]$id = 0
    $culture = [Globalization.CultureInfo]::InvariantCulture
    foreach ($row in $Rows[1..($Rows.Count - 1)]) {
        if ($row -cnotmatch '^(Home|Scenario)\t(0|[1-9][0-9]*)\t([0-9]+(?:\.[0-9]+)?)?\t[^\t]*\t([0-9]+(?:\.[0-9]+)?)?\t[^\t]*$' -or
            ![long]::TryParse($Matches[2], [ref]$id)) { throw "Invalid baseline row: $row" }
        $key = "$($Matches[1])/$id"
        if ($expected.ContainsKey($key)) { throw "Duplicate baseline: $key" }
        $markers[$key] = if ($Matches[4]) { [decimal]::Parse($Matches[4], $culture) } else { $null }
        $expected[$key] = if ($Matches[3]) { [decimal]::Parse($Matches[3], $culture) } else { 0d }
    }
    foreach ($line in $Samples) {
        if ($line -cnotmatch '^FRAME sample (0|[1-9][0-9]*) (?:(?!kind=|icons=|openEnd=)\S* )*icons=(-|[0-9]+\.[0-9]{6}) openEnd=([0-9]+\.[0-9]{6}) kind=(Home|Scenario)$' -or
            ![long]::TryParse($Matches[1], [ref]$id)) { throw "Invalid sample: $line" }
        $key = "$($Matches[4])/$id"
        if (!$seen.Add($key)) { throw "Duplicate sample: $key" }
        if (!$expected.ContainsKey($key)) { throw "Unexpected scene: $key" }
        $value = [decimal]::Parse($Matches[3], $culture)
        if ($Matches[2] -eq '-') {
            if ($null -ne $markers[$key]) { $differences.Add("$key missing icon marker") }
        } elseif ($null -eq $markers[$key] -or
            [Math]::Abs([decimal]::Parse($Matches[2], $culture) - $markers[$key]) -gt 0.0000005d) {
            $differences.Add("$key unexpected icon marker $($Matches[2])")
        }
        # Each Unity F6 timestamp can differ by half of the final printed unit.
        if ([Math]::Abs($value - $expected[$key]) -gt 0.0000005d) {
            $differences.Add("$key expected $($expected[$key]), got $value")
        }
    }
    foreach ($key in $expected.Keys) {
        if (!$seen.Contains($key)) { $differences.Add("Missing scene: $key") }
    }
    if ($differences.Count) { throw ($differences -join [Environment]::NewLine) }
}

if ($SelfTest) {
    $rows = @($header, "Home`t9000200001`t15.333333333`t15`t14`t16", "Scenario`t9000200001`t`t0`t`t20")
    $lobby = 'FRAME sample 9000200001 Idle@0.1 icons=14.000000 openEnd=15.333333 kind=Home'
    $story = 'FRAME sample 9000200001 Idle@0.2 icons=- openEnd=0.000000 kind=Scenario'
    function Confirm-Rejection([string[]]$InputRows, [string[]]$Frames, [string]$Reason) {
        try { Assert-OpeningTimes $InputRows $Frames }
        catch {
            if ($_.Exception.Message -notlike "*$Reason*") { throw }
            return
        }
        throw "Expected rejection: $Reason"
    }
    Assert-OpeningTimes $rows @($story, $lobby)
    Confirm-Rejection ($rows + $rows[1]) @($lobby, $story) 'Duplicate baseline'
    Confirm-Rejection $rows @($lobby, $lobby) 'Duplicate sample'
    Confirm-Rejection $rows @($story) 'Missing scene'
    Confirm-Rejection $rows @($lobby, $story.Replace('9000200001','9000200002')) 'Unexpected scene'
    Confirm-Rejection $rows @($lobby.Replace('333333','333334'), $story) 'expected'
    Confirm-Rejection $rows @($lobby, $story.Replace('0.000000','0.000001')) 'expected'
    Confirm-Rejection $rows @($lobby.Replace('9000200001','9223372036854775808')) 'Invalid sample'
    Confirm-Rejection $rows @($lobby.Replace('icons=14.000000', 'icons=-'), $story) 'missing icon marker'
    Confirm-Rejection $rows @($lobby, $story.Replace('icons=-', 'icons=0.000000')) 'unexpected icon marker'
    Confirm-Rejection $rows @($lobby.Replace('icons=14.000000', 'icons=14.000001'), $story) 'unexpected icon marker'
    'Opening time self-test passed.'
    return
}

$rows = @(Get-Content -LiteralPath $Baseline -Encoding utf8)
$samples = @(Select-String -LiteralPath $Log -Encoding utf8 -CaseSensitive -Pattern '^FRAME sample\b' | Select-Object -ExpandProperty Line)
Assert-OpeningTimes $rows $samples
"Opening times and icon markers matched for $($samples.Count) scenes."
