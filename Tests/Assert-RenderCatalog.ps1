#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

[CmdletBinding()]
param(
    [Parameter(Mandatory, ParameterSetName='Check')][string]$BaselineDirectory,
    [Parameter(Mandatory, ParameterSetName='Check')][string]$Log,
    [Parameter(ParameterSetName='Check')][switch]$Instances,
    [Parameter(Mandatory, ParameterSetName='Test')][switch]$SelfTest
)
$ErrorActionPreference = 'Stop'

function Assert-RenderCatalog($Configs, $Volumes, $Effects, [string[]]$Lines) {
    $expected = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
    $profiles = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
    [long]$id = 0
    $panini = 0
    foreach ($row in $Configs) {
        $key = "$($row.Kind)/$($row.Id)"
        if ($key -cnotmatch '^(Home|Scenario)/(0|[1-9][0-9]*)$' -or ![long]::TryParse($row.Id, [ref]$id) -or
            $row.Loaders -notmatch '^[01]$' -or $row.Volumes -notmatch '^[0-9]+$') { throw "Invalid render baseline: $key" }
        if ($expected.ContainsKey($key)) { throw "Duplicate render baseline: $key" }
        if ($row.Camera -and ($row.Loaders -ne '1' -or $row.Enabled -notmatch '^[01]$' -or
            $row.SetPostProcess -notmatch '^[01]$' -or $row.EnablePostProcess -notmatch '^[01]$')) {
            throw "Invalid camera baseline: $key"
        }
        $set = [int]($row.Camera -and $row.SetPostProcess -eq '1')
        # The viewer defaults to post-processing when there is no enabled override.
        $post = ($set -and $row.Enabled -eq '1') ? $row.EnablePostProcess : '1'
        $expected.Add($key, @{
            Loaders = $row.Loaders
            Camera = $row.Camera ? $row.Camera : '-'
            SetPP = $set
            Post = $post
            VolumeCount = [int]$row.Volumes
            Volumes = 0
            Effects = 0
            Panini = 0
            Seen = $false
        })
    }
    if (!$expected.Count) { throw 'Empty render baseline.' }

    foreach ($v in $Volumes) {
        $key = "$($v.Kind)/$($v.Id)"
        $slot = "$key/$($v.Object)"
        if (!$expected.ContainsKey($key) -or !$v.Object -or !$profiles.TryAdd($slot, [string]$v.Profile)) {
            throw "Invalid volume baseline: $slot"
        }
        $expected[$key].Volumes++
    }
    foreach ($e in $Effects) {
        $key = "$($e.Kind)/$($e.Id)"
        $slot = "$key/$($e.Object)"
        if (!$e.Profile -or $profiles[$slot] -cne $e.Profile -or !$e.Component -or $e.Active -notmatch '^[01]$') {
            throw "Invalid effect baseline: $slot"
        }
        # ReportRendering counts every component, including inactive ones, on the shared profile.
        $expected[$key].Effects++
        if ($e.Component -ceq 'PaniniProjection' -and $e.Active -eq '1') {
            $overrides = ConvertFrom-Json -InputObject $e.Overrides -AsHashtable
            if ($overrides.ContainsKey('distance') -and $overrides['distance'] -gt 0) {
                $expected[$key].Panini++
                $panini++
            }
        }
    }
    foreach ($line in $Lines) {
        if ($line -cnotmatch '^RENDER_CONFIG ((?:Home|Scenario)/[0-9]+) loaders=[0-9]+ camera=\S+ setPP=[01] post=[01] volumes=[0-9]+ effects=[0-9]+ panini=[0-9]+$') {
            throw "Malformed render config: $line"
        }
        $key = $Matches[1]
        $scene = $expected[$key]
        if (!$scene) { throw "Unexpected render config: $key" }
        if ($scene.Seen) { throw "Duplicate render config: $key" }
        $scene.Seen = $true
        $want = "RENDER_CONFIG $key loaders=$($scene.Loaders) camera=$($scene.Camera) setPP=$($scene.SetPP) post=$($scene.Post) volumes=$($scene.Volumes) effects=$($scene.Effects) panini=$($scene.Panini)"
        if ($line -cne $want) { throw "Render mismatch. Expected '$want', got '$line'." }
    }
    foreach ($key in $expected.Keys) {
        $scene = $expected[$key]
        if ($scene.Volumes -ne $scene.VolumeCount) { throw "Inconsistent volume count: $key" }
        if (!$scene.Seen) { throw "Missing render config: $key" }
    }
    "Render catalog matched: $($expected.Count) scenes, $($Volumes.Count) volumes, $($Effects.Count) effects, $panini Panini overrides."
}

function Assert-InstanceLayers($Configs, $Effects, [string[]]$Lines) {
    $expected = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($row in $Configs) { $expected.Add("$($row.Kind)/$($row.Id)", @{Color=0; Depth=0; Lens=0}) }
    $color = $depth = $lens = 0
    foreach ($e in $Effects) {
        if ($e.Active -ne '1') { continue }
        $entry = $expected["$($e.Kind)/$($e.Id)"]
        if ($e.Object -ceq 'PPV_C' -and $e.Component -ceq 'ColorAdjustments') {
            $entry.Color++
            $color++
        }
        if ($e.Object -ceq 'PPV_D' -and $e.Component -ceq 'DepthOfField') {
            $entry.Depth++
            $depth++
        }
        if ($e.Object -ceq 'PPV_L' -and $e.Component -ceq 'LensDistortion') {
            $entry.Lens++
            $lens++
        }
    }
    foreach ($line in $Lines) {
        if ($line -cnotmatch '^RENDER_COLOR ((?:Home|Scenario)/[0-9]+) suppressed=(0|[1-9][0-9]*) depth=(0|[1-9][0-9]*)(?: lens=(0|[1-9][0-9]*))?$' -or
            !$expected.ContainsKey($Matches[1]) -or $expected[$Matches[1]].Color -ne [int]$Matches[2] -or
            $expected[$Matches[1]].Depth -ne [int]$Matches[3] -or
            $expected[$Matches[1]].Lens -ne [int]$Matches[4]) {
            throw "Unexpected instance layer: $line"
        }
        [void]$expected.Remove($Matches[1])
    }
    if ($expected.Count) { throw "Missing instance layer checks: $($expected.Keys -join ', ')" }
    "Instance layers matched: $($Lines.Count) scenes, $color color, $depth depth and $lens lens overrides suppressed."
}

if ($SelfTest) {
    $configs = @(
        @{Kind='Home'; Id='10000'; Loaders='1'; Volumes='4'; Camera='Lobby'; Enabled='1'; SetPostProcess='1'; EnablePostProcess='0'}
        @{Kind='Scenario'; Id='10000'; Loaders='0'; Volumes='1'; Camera=''}
    )
    $volumes = @(
        @{Kind='Home'; Id='10000'; Object='A'; Profile='Base'}
        @{Kind='Home'; Id='10000'; Object='B'; Profile='Off'}
        @{Kind='Home'; Id='10000'; Object='C'; Profile='Zero'}
        @{Kind='Home'; Id='10000'; Object='D'; Profile='Default'}
        @{Kind='Scenario'; Id='10000'; Object='A'; Profile=''}
    )
    $effects = @(
        @{Kind='Home'; Id='10000'; Object='A'; Profile='Base'; Component='PaniniProjection'; Active='1'; Overrides='{"distance":1.0}'}
        @{Kind='Home'; Id='10000'; Object='A'; Profile='Base'; Component='DepthOfField'; Active='0'}
        @{Kind='Home'; Id='10000'; Object='B'; Profile='Off'; Component='PaniniProjection'; Active='0'; Overrides='{"distance":1.0}'}
        @{Kind='Home'; Id='10000'; Object='C'; Profile='Zero'; Component='PaniniProjection'; Active='1'; Overrides='{"distance":0.0}'}
        @{Kind='Home'; Id='10000'; Object='D'; Profile='Default'; Component='PaniniProjection'; Active='1'; Overrides='{}'}
    )
    $lobby = 'RENDER_CONFIG Home/10000 loaders=1 camera=Lobby setPP=1 post=0 volumes=4 effects=5 panini=1'
    $story = 'RENDER_CONFIG Scenario/10000 loaders=0 camera=- setPP=0 post=1 volumes=1 effects=0 panini=0'
    function Confirm-Rejection([string[]]$Lines, [string]$Reason) {
        try { Assert-RenderCatalog $configs $volumes $effects $Lines }
        catch {
            if ($_.Exception.Message -notlike "*$Reason*") { throw }
            return
        }
        throw "Expected rejection: $Reason"
    }
    $null = Assert-RenderCatalog $configs $volumes $effects @($story, $lobby)
    Confirm-Rejection @($lobby) 'Missing render'
    Confirm-Rejection @($story, $story, $lobby) 'Duplicate render'
    Confirm-Rejection @($lobby.Replace('10000','10001')) 'Unexpected render'
    Confirm-Rejection @($lobby.Replace('post=0','post=-')) 'Malformed render'
    foreach ($part in 'loaders=1','camera=Lobby','setPP=1','volumes=4','effects=5','panini=1') {
        Confirm-Rejection @($lobby.Replace($part, $part.Split('=')[0] + '=0')) 'Render mismatch'
    }
    Confirm-Rejection @($story.Replace('post=1','post=0')) 'Render mismatch'
    $configs[0].Volumes = '5'
    Confirm-Rejection @($lobby, $story) 'Inconsistent volume'
    $color = @{Kind='Home'; Id='10000'; Object='PPV_C'; Component='ColorAdjustments'; Active='1'}
    $depth = @{Kind='Home'; Id='10000'; Object='PPV_D'; Component='DepthOfField'; Active='1'}
    $lens = @{Kind='Home'; Id='10000'; Object='PPV_L'; Component='LensDistortion'; Active='1'}
    $effects += $color, $depth, $lens
    $base = 'RENDER_COLOR Home/10000 suppressed=1 depth=1 lens=1'
    $other = 'RENDER_COLOR Scenario/10000 suppressed=0 depth=0'
    $null = Assert-InstanceLayers $configs $effects @($other, $base)
    foreach ($bad in @($base, $base), @($base), @($other, $base.Replace('lens=1','lens=0')), @($other, $base.Replace('depth=1','depth=0')), @($other, $base.Replace('suppressed=1','suppressed=0'))) {
        try { $null = Assert-InstanceLayers $configs $effects $bad }
        catch {
            if ($_.Exception.Message -notmatch '^(Unexpected|Missing) instance layer') { throw }
            continue
        }
        throw 'Invalid instance layer test accepted.'
    }
    'Render catalog self-test passed.'
    return
}

$configs = @(Import-Csv -LiteralPath (Join-Path $BaselineDirectory 'render-configs.tsv') -Delimiter ([char]9) -Encoding utf8)
$volumes = @(Import-Csv -LiteralPath (Join-Path $BaselineDirectory 'render-volumes.tsv') -Delimiter ([char]9) -Encoding utf8)
$effects = @(Import-Csv -LiteralPath (Join-Path $BaselineDirectory 'render-effects.tsv') -Delimiter ([char]9) -Encoding utf8)
$lines = @(Select-String -LiteralPath $Log -Encoding utf8 -CaseSensitive -Pattern '^RENDER_CONFIG\b' | Select-Object -ExpandProperty Line)
Assert-RenderCatalog $configs $volumes $effects $lines
if ($Instances) {
    $colors = @(Select-String -LiteralPath $Log -Encoding utf8 -CaseSensitive -Pattern '^RENDER_COLOR\b' | Select-Object -ExpandProperty Line)
    if (!(Select-String -LiteralPath $Log -CaseSensitive -Pattern '^PROBE_COMPLETE failures=0$' -Quiet) -or
        (Select-String -LiteralPath $Log -CaseSensitive -Pattern '^PROBE_FAIL' -Quiet)) { throw 'Incomplete instance check.' }
    Assert-InstanceLayers $configs $effects $colors
}
