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
    [Parameter(ParameterSetName='Check')][ValidateNotNullOrEmpty()][string]$Timeline,
    [Parameter(Mandatory, ParameterSetName='Test')][switch]$SelfTest
)
$ErrorActionPreference = 'Stop'

function Assert-IdleLayers($Rows, [string[]]$Samples, $TimelineRows = $null) {
    $expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $scenes = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $idle = $sync = $nulls = 0
    [long]$id = 0
    $direct = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    if ($null -ne $TimelineRows -and !$TimelineRows.Count) { throw 'Empty idle timeline.' }
    foreach ($clip in $TimelineRows) {
        # In scenes without an opening, the sweep samples the running director before it ends.
        if ($clip.Handoff -cne '0' -or $clip.Start -cne '0' -or $clip.AtHandoff -cne '1' -or
            $clip.Muted -cne '0' -or $clip.PoolMatchAtHandoff -cne '1' -or $clip.MatchedRoles -cne 'Idle') { continue }
        $slot = "$($clip.Kind)/$($clip.Id) rig=$($clip.Rig) track=$($clip.Track)"
        if (!$direct.TryAdd($slot, $clip)) { throw "Duplicate timeline layer: $slot" }
    }
    foreach ($row in $Rows) {
        $scene = "$($row.Kind)/$($row.Id)"
        if ($scene -cnotmatch '^(Home|Scenario)/(0|[1-9][0-9]*)$' -or ![long]::TryParse($row.Id, [ref]$id) -or
            $row.Role -cnotin 'Idle','Sync') { throw "Invalid baseline row: $scene" }
        # Only a serialized null reference can be ignored. An unresolved clip must fail.
        if ($row.Role -ceq 'Sync' -and $row.Direct -ceq 'Null' -and !$row.Clip -and !$row.Rig -and
            !$row.Animation -and !$row.Track -and !$row.Loop) {
            $nulls++
            continue
        }
        $slot = "$scene rig=$($row.Rig) track=$($row.Track)"
        if ([string]::IsNullOrWhiteSpace($row.Rig) -or [string]::IsNullOrWhiteSpace($row.Animation) -or
            $row.Track -notmatch '^(0|[1-9][0-9]*)$' -or $row.Loop -notmatch '^[01]$' -or $row.Direct -ceq 'Null') {
            throw "Invalid baseline layer: $slot"
        }
        $loop = $row.Loop
        if ($null -ne $TimelineRows -and $row.Role -ceq 'Idle' -and $row.Handoff -ceq '0' -and $row.Direct -ceq 'SameClip') {
            $clip = $direct[$slot]
            if (!$clip -or !$row.Clip -or $clip.Clip -cne $row.Clip -or $clip.Animation -cne $row.Animation -or
                $clip.ClipTrack -cne $row.Track -or $clip.BindingDataMatches -cne '1' -or
                !$row.ClipData -or $clip.ClipData -cne $row.ClipData -or $clip.RigId -cne $row.RigId -or
                $clip.BindingId -cne $row.RigId -or ![long]::TryParse($row.RigId, [ref]$id) -or $id -eq 0 -or
                ![long]::TryParse($clip.DirectorId, [ref]$id) -or $id -eq 0 -or $clip.Loop -notmatch '^[01]$' -or
                $clip.End -notmatch '^[0-9]+(?:\.[0-9]+)?$' -or [double]$clip.End -le 0) {
                throw "Missing or inconsistent timeline layer: $slot"
            }
            $loop = $clip.Loop
            [void]$direct.Remove($slot)
        }
        if (!$expected.TryAdd($slot, "animation=$($row.Animation) loop=$loop")) {
            throw "Duplicate baseline layer: $slot"
        }
        [void]$scenes.Add($scene)
        if ($row.Role -ceq 'Idle') { $idle++ } else { $sync++ }
    }
    if (!$idle) { throw 'Empty idle baseline.' }
    if ($direct.Count) { throw "Unexpected timeline layer: $($direct.Keys -join ', ')" }

    $pattern = '^IDLE_TRACK ((?:Home|Scenario)/(0|[1-9][0-9]*) rig=.+? track=(?:0|[1-9][0-9]*)) (animation=.+ loop=[01])$'
    foreach ($line in $Samples) {
        if ($line -cnotmatch $pattern -or ![long]::TryParse($Matches[2], [ref]$id)) { throw "Invalid sample: $line" }
        $slot = $Matches[1]
        # The director can also animate separate background rigs and other tracks.
        if (!$expected.ContainsKey($slot)) { continue }
        if (!$seen.Add($slot)) { throw "Duplicate sample: $slot" }
        if ($expected[$slot] -cne $Matches[3]) {
            throw "Idle mismatch: $slot expected $($expected[$slot]), got $($Matches[3])"
        }
    }
    $missing = @($expected.Keys | Where-Object { !$seen.Contains($_) })
    if ($missing.Count) { throw "Missing idle layers ($($missing.Count)): $($missing -join ', ')" }
    "Idle layers matched: scenes=$($scenes.Count) idle=$idle sync=$sync null=$nulls extra=$($Samples.Count - $seen.Count)"
}

if ($SelfTest) {
    $rows = @'
Kind,Id,Role,Direct,Rig,Track,Animation,Loop
Home,10005,Idle,SameClip,Hoshino_home,0,Idle_01,1
Home,10005,Idle,Unused,Hoshino_home_background,0,Idle_01,1
Home,10005,Sync,Unused,Hoshino_home_background,1,Start_WhaleMove_01_R,0
Home,10110,Idle,SameClip,CH0070_home,0,Idle_01,1
Home,10110,Sync,Unused,CH0070_home,3,Butterfly_01_R,1
Home,10110,Sync,Null,,,,
Scenario,9000200001,Idle,SameClip,SC90002000_01,0,Idle_01,1
'@ | ConvertFrom-Csv
    $main = 'IDLE_TRACK Home/10005 rig=Hoshino_home track=0 animation=Idle_01 loop=1'
    $background = $main.Replace('Hoshino_home', 'Hoshino_home_background')
    $whale = 'IDLE_TRACK Home/10005 rig=Hoshino_home_background track=1 animation=Start_WhaleMove_01_R loop=0'
    $rest = @(
        'IDLE_TRACK Home/10110 rig=CH0070_home track=0 animation=Idle_01 loop=1'
        'IDLE_TRACK Home/10110 rig=CH0070_home track=3 animation=Butterfly_01_R loop=1'
        'IDLE_TRACK Scenario/9000200001 rig=SC90002000_01 track=0 animation=Idle_01 loop=1'
        'IDLE_TRACK Home/10110 rig=CH0070_home track=7 animation=Variation_01 loop=0'
        'IDLE_TRACK Home/10005 rig=Other_background track=0 animation=Idle_01 loop=1'
    )
    function Confirm-Rejection($InputRows, [string[]]$Frames, [string]$Reason, $InputTimeline = $null) {
        try { $null = Assert-IdleLayers $InputRows $Frames $InputTimeline }
        catch {
            if ($_.Exception.Message -notlike "*$Reason*") { throw }
            return
        }
        throw "Expected rejection: $Reason"
    }
    $partial = $rest + @($main, $background)
    $all = $partial + $whale
    $result = Assert-IdleLayers $rows $all
    if ($result -notlike '*scenes=3 idle=4 sync=2 null=1 extra=2') { throw "Wrong totals: $result" }
    Confirm-Rejection @() $all 'Empty'
    Confirm-Rejection ($rows + $rows[0]) $all 'Duplicate baseline'
    Confirm-Rejection $rows ($rest + @($main, $whale)) 'Missing idle'
    Confirm-Rejection $rows $partial 'Missing idle'
    Confirm-Rejection $rows ($partial + $whale.Replace('track=1', 'track=2')) 'Missing idle'
    Confirm-Rejection $rows ($partial + $whale.Replace('Start_', '')) 'Idle mismatch'
    Confirm-Rejection $rows ($partial + $whale.Replace('loop=0', 'loop=1')) 'Idle mismatch'
    Confirm-Rejection $rows ($all + $whale) 'Duplicate sample'
    Confirm-Rejection $rows ($all + 'IDLE_TRACK Home/10110') 'Invalid sample'
    $rows[5].Direct = 'UnresolvedRig'
    Confirm-Rejection $rows $all 'Invalid baseline layer'

    $layers = @'
Kind,Id,Role,Direct,Rig,Track,Animation,Loop,Handoff,RigId,Clip,ClipData
Scenario,6100001,Idle,SameClip,SC61000_01,0,Idle_01,1,0,123,clip01,data01
Home,10124,Sync,Unused,CH0291_home,4,Idle_Light_01_R,1,19,456,light,data02
'@ | ConvertFrom-Csv
    $tracks = @'
Kind,Id,DirectorId,Muted,BindingId,RigId,Rig,Track,Start,End,Animation,Clip,ClipData,ClipTrack,Loop,BindingDataMatches,AtHandoff,Handoff,MatchedRoles,PoolMatchAtHandoff
Scenario,6100001,100,0,123,123,SC61000_01,0,0,20.000001907,Idle_01,clip01,data01,0,0,1,1,0,Idle,1
'@ | ConvertFrom-Csv
    $story = 'IDLE_TRACK Scenario/6100001 rig=SC61000_01 track=0 animation=Idle_01 loop=0'
    $light = 'IDLE_TRACK Home/10124 rig=CH0291_home track=4 animation=Idle_Light_01_R loop=1'
    $null = Assert-IdleLayers $layers @($story, $light) $tracks
    Confirm-Rejection $layers @($story, $light) 'Idle mismatch'
    Confirm-Rejection $layers @($story.Replace('loop=0','loop=1'), $light) 'Idle mismatch' $tracks
    Confirm-Rejection $layers @($story, $light.Replace('loop=1','loop=0')) 'Idle mismatch' $tracks
    Confirm-Rejection $layers @($story, $light) 'Duplicate timeline' @($tracks, $tracks)
    foreach ($property in 'Id','Rig','RigId','BindingId','Track','Clip','Animation','Start','Muted','Handoff') {
        $bad = $tracks.PSObject.Copy()
        $bad.$property = '999'
        Confirm-Rejection $layers @($story, $light) 'inconsistent timeline' $bad
    }
    $layers[0].Handoff = $tracks.Handoff = $tracks.Start = '5'
    $null = Assert-IdleLayers $layers @($story.Replace('loop=0','loop=1'), $light) $tracks
    Confirm-Rejection $layers @($story, $light) 'Idle mismatch' $tracks
    $layers[0].Handoff = $tracks.Handoff = $tracks.Start = '0'
    $layers[0].Direct = 'Unused'
    $tracks.AtHandoff = $tracks.PoolMatchAtHandoff = '0'
    $tracks.BindingId = $tracks.RigId = $tracks.Rig = ''
    $null = Assert-IdleLayers $layers @($story.Replace('loop=0','loop=1'), $light) $tracks
    Confirm-Rejection $layers @($story, $light) 'Idle mismatch' $tracks
    'Idle layer self-test passed.'
    return
}

$rows = Import-Csv -LiteralPath $Baseline -Delimiter "`t" -Encoding utf8
$samples = @(Select-String -LiteralPath $Log -Encoding utf8 -CaseSensitive -Pattern '^IDLE_TRACK\b' | Select-Object -ExpandProperty Line)
$timelineRows = $null
if ($Timeline) { $timelineRows = @(Import-Csv -LiteralPath $Timeline -Delimiter "`t" -Encoding utf8) }
Assert-IdleLayers $rows $samples $timelineRows
