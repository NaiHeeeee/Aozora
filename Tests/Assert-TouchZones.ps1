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
    [Parameter(ParameterSetName='Check')][string[]]$GestureLog,
    [Parameter(Mandatory, ParameterSetName='Test')][switch]$SelfTest
)
$ErrorActionPreference = 'Stop'

function Format-ZoneValue([string]$Value, [string]$Format) {
    $culture = [Globalization.CultureInfo]::InvariantCulture
    if ($Value -notmatch '^[0-9]+(?:\.[0-9]+)?(?:e[+-]?[0-9]+)?$') { throw "Invalid zone number: $Value" }
    $number = [single]::Parse($Value, $culture)
    if (![single]::IsFinite($number)) { throw "Invalid zone number: $Value" }
    return $number.ToString($Format, $culture)
}

function Assert-TouchZones($Rows, [string[]]$Samples) {
    $expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $drag = $body = 0
    [long]$id = 0
    foreach ($row in $Rows) {
        if ($row.Usable -ceq '0') { continue }
        $scene = "$($row.Kind)/$($row.Id)"
        if ($row.Usable -cne '1' -or $scene -cnotmatch '^(Home|Scenario)/(0|[1-9][0-9]*)$' -or
            ![long]::TryParse($row.Id, [ref]$id) -or $row.Type -cnotin 'SpineDragIK','SpineCharacterBodyTouch' -or
            [string]::IsNullOrWhiteSpace($row.Name) -or [string]::IsNullOrWhiteSpace($row.Actor)) {
            throw "Invalid touch baseline: $scene"
        }
        $key = "$scene type=$($row.Type) name=$($row.Name) actor=$($row.Actor)"
        $size = $row.BoxSize -split ','
        if ($size.Count -ne 3) { throw "Invalid box size: $key" }
        $values = "width=$(Format-ZoneValue $size[0] F3) height=$(Format-ZoneValue $size[1] F3)"
        if ($row.Type -ceq 'SpineDragIK') {
            if (!$row.IngClip -or !$row.EndClip) { throw "Missing baseline clip: $key" }
            $values += " delay=$(Format-ZoneValue $row.TriggerDelay F4) drag=$(Format-ZoneValue $row.FollowDragSpeed01 F4)"
            $values += " release=$(Format-ZoneValue $row.FollowReleaseSpeed01 F4) start=$($row.IngClip) end=$($row.EndClip)"
            $drag++
        } else { $body++ }
        if (!$expected.TryAdd($key, $values)) { throw "Duplicate touch baseline: $key" }
    }
    if (!$expected.Count) { throw 'Empty touch baseline.' }

    foreach ($line in $Samples) {
        # Preserve spaces in both object names. Only split before the numeric fields.
        if ($line -cnotmatch '^TOUCH_ZONE (.+? type=.+? name=.+? actor=.+?) (width=.+)$') {
            throw "Invalid touch sample: $line"
        }
        $key = $Matches[1]
        if (!$expected.ContainsKey($key)) { throw "Unexpected touch zone: $key" }
        if (!$seen.Add($key)) { throw "Duplicate touch sample: $key" }
        if ($expected[$key] -cne $Matches[2]) {
            throw "Touch mismatch: $key expected $($expected[$key]), got $($Matches[2])"
        }
    }
    $missing = @($expected.Keys | Where-Object { !$seen.Contains($_) })
    if ($missing.Count) { throw "Missing touch zones ($($missing.Count)): $($missing -join ', ')" }
    "Touch zones matched: drag=$drag body=$body total=$($seen.Count)"
}

function Assert-GestureResults($Rows, [string[]]$Lines) {
    $pending = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($row in $Rows) {
        if ($row.Usable -cne '1') { continue }
        $key = "$($row.Kind)/$($row.Id) type=$($row.Type) name=$($row.Name)"
        if (!$pending.TryAdd($key, $row)) { throw "Ambiguous gesture zone: $key" }
    }
    $drag = $tap = 0
    $culture = [Globalization.CultureInfo]::InvariantCulture
    foreach ($line in $Lines) {
        if ($line -cnotmatch '^PROBE_GESTURE ((?:Home|Scenario)/[0-9]+ type=\S+ name=.+?) visible=True (.+)$') {
            throw "Invalid gesture: $line"
        }
        $key = $Matches[1]
        $details = $Matches[2]
        if (!$pending.ContainsKey($key)) { throw "Unexpected gesture: $key" }
        $row = $pending[$key]
        [void]$pending.Remove($key)
        if ($row.Type -ceq 'SpineCharacterBodyTouch') {
            if ($details -cne 'tap=True') { throw "Body tap failed: $key" }
            $tap++
            continue
        }
        if ($details -cnotmatch '^delay=([0-9]+\.[0-9]{5}) start=(\S+) end=(\S+) moved=([0-9]+\.[0-9]{7}) remaining=([0-9]+\.[0-9]{7}) restored=True$') {
            throw "Invalid drag: $line"
        }
        $delay = [decimal]::Parse($Matches[1],$culture)
        if ($Matches[2] -cne $row.IngClip -or $Matches[3] -cne $row.EndClip -or
            $delay + 0.000005d -lt [decimal]::Parse($row.TriggerDelay,$culture) -or
            [decimal]::Parse($Matches[4],$culture) -le 0 -or
            [decimal]::Parse($Matches[5],$culture) -ge 0.001d) { throw "Drag mismatch: $line" }
        $drag++
    }
    if ($pending.Count) { throw "Missing gestures ($($pending.Count)): $($pending.Keys | Select-Object -First 1)" }
    "Gestures matched: drag=$drag body=$tap total=$($Lines.Count)"
}

if ($SelfTest) {
    $rows = @'
Kind,Id,Type,Name,Actor,Usable,BoxSize,TriggerDelay,FollowDragSpeed01,FollowReleaseSpeed01,IngClip,EndClip
Home,10088,SpineDragIK,HairPatIK,CH0239LobbySpine,1,"420,300,0",0.100000001,0.209999993,0.150000006,Pat_01_M,PatEnd_01_M
Home,10088,SpineCharacterBodyTouch,BodyTouch,CH0239LobbySpine,1,"700,1000,0",,,,,
Scenario,9000200001,SpineDragIK,Touch IK,Actor One,1,"150,150,0",0,0.0799999982,0.1,Touch_01_M,Touch_End_01_M
Home,10116,SpineDragIK,EyeIK,CH0259LobbySpine,0,"3500,2400,0",0.1,0.16,0.07,,LookEnd_01_M
'@ | ConvertFrom-Csv
    $hair = 'TOUCH_ZONE Home/10088 type=SpineDragIK name=HairPatIK actor=CH0239LobbySpine width=420.000 height=300.000 delay=0.1000 drag=0.2100 release=0.1500 start=Pat_01_M end=PatEnd_01_M'
    $body = 'TOUCH_ZONE Home/10088 type=SpineCharacterBodyTouch name=BodyTouch actor=CH0239LobbySpine width=700.000 height=1000.000'
    $touch = 'TOUCH_ZONE Scenario/9000200001 type=SpineDragIK name=Touch IK actor=Actor One width=150.000 height=150.000 delay=0.0000 drag=0.0800 release=0.1000 start=Touch_01_M end=Touch_End_01_M'
    $all = @($touch, $body, $hair)
    function Confirm-Rejection($InputRows, [string[]]$Frames, [string]$Reason) {
        try { $null = Assert-TouchZones $InputRows $Frames }
        catch {
            if ($_.Exception.Message -notlike "*$Reason*") { throw }
            return
        }
        throw "Expected rejection: $Reason"
    }
    $result = Assert-TouchZones $rows $all
    if ($result -cne 'Touch zones matched: drag=2 body=1 total=3') { throw "Wrong totals: $result" }
    Confirm-Rejection @() $all 'Empty'
    Confirm-Rejection ($rows + $rows[0]) $all 'Duplicate touch baseline'
    Confirm-Rejection $rows ($all + $hair) 'Duplicate touch sample'
    Confirm-Rejection $rows @($hair, $body) 'Missing touch zones'
    Confirm-Rejection $rows ($all + 'TOUCH_ZONE Home/10088') 'Invalid touch sample'
    Confirm-Rejection $rows @($touch.Replace('Touch IK','TouchIK'), $body, $hair) 'Unexpected touch zone'
    Confirm-Rejection $rows @($touch.Replace('Actor One','Actor  One'), $body, $hair) 'Unexpected touch zone'
    Confirm-Rejection $rows @($touch.Replace('delay=0.0000','delay=0.1000'), $body, $hair) 'Touch mismatch'
    Confirm-Rejection $rows @($touch, $body.Replace('700.000','700.001'), $hair) 'Touch mismatch'
    Confirm-Rejection $rows @($touch, $body, $hair.Replace('PatEnd','Patend')) 'Touch mismatch'
    $hold = 'PROBE_GESTURE Home/10088 type=SpineDragIK name=HairPatIK visible=True delay=0.10000 start=Pat_01_M end=PatEnd_01_M moved=0.0620000 remaining=0.0000000 restored=True'
    $tap = 'PROBE_GESTURE Home/10088 type=SpineCharacterBodyTouch name=BodyTouch visible=True tap=True'
    $sample = $rows[0..1]
    $null = Assert-GestureResults $sample @($hold,$tap)
    foreach ($bad in @($hold.Replace('0.10000','0.09990'),$hold.Replace('PatEnd','Wrong'),$hold.Replace('visible=True','visible=False'),
        $hold.Replace('moved=0.0620000','moved=0.0000000'),$hold.Replace('remaining=0.0000000','remaining=0.0010000'),$hold.Replace('restored=True','restored=False'),$tap)) {
        try { $null = Assert-GestureResults $sample @($bad,$tap); throw 'Invalid result accepted.' }
        catch { if ($_.Exception.Message -notmatch 'drag|gesture') { throw } }
    }
    try { $null = Assert-GestureResults $sample @($hold); throw 'Incomplete sample accepted.' }
    catch { if ($_.Exception.Message -notlike 'Missing gestures*') { throw } }
    $rows[3].Usable = '1'
    Confirm-Rejection $rows $all 'Missing baseline clip'
    'Touch zone self-test passed.'
    return
}

$rows = Import-Csv -LiteralPath $Baseline -Delimiter "`t" -Encoding utf8
$samples = @(Select-String -LiteralPath $Log -Encoding utf8 -CaseSensitive -Pattern '^TOUCH_ZONE\b' | Select-Object -ExpandProperty Line)
Assert-TouchZones $rows $samples
if ($GestureLog) {
    $observed = foreach ($file in $GestureLog) {
        $result = @(Select-String -LiteralPath $file -CaseSensitive -Pattern '^PROBE_(FAIL|COMPLETE)\b' | Select-Object -ExpandProperty Line)
        if ($result.Count -ne 1 -or $result[0] -cne 'PROBE_COMPLETE failures=0') { throw "Failed or unfinished check: $file" }
        Select-String -LiteralPath $file -CaseSensitive -Pattern '^PROBE_GESTURE\b' | Select-Object -ExpandProperty Line
    }
    Assert-GestureResults $rows $observed
}
