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
    [Parameter(Mandatory, ParameterSetName='Test')][switch]$SelfTest
)
$ErrorActionPreference = 'Stop'

function Read-MotionNumber([string]$Value) {
    if ($Value -cnotmatch '^-?[0-9]+(?:\.[0-9]+)?$') { throw "Invalid motion number: $Value" }
    [decimal]::Parse($Value, [Globalization.CultureInfo]::InvariantCulture)
}

function Assert-MotionSounds($Players, $Keys, [string[]]$Lines) {
    $scenes = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    [long]$id = 0
    foreach ($row in $Players) {
        $key = "$($row.Kind)/$($row.Id)"
        if ($key -cnotmatch '^(Home|Scenario)/(0|[1-9][0-9]*)$' -or ![long]::TryParse($row.Id, [ref]$id)) {
            throw "Invalid scene: $key"
        }
        if ($scenes.ContainsKey($key)) { throw "Duplicate player baseline: $key" }
        foreach ($field in 'Players','Enabled','PlayOnEnable','AudioSourceDatas','SoundKeys') {
            if ($row.$field -notmatch '^[0-9]+$') { throw "Invalid $field for $key" }
        }
        $scenes.Add($key, @{
            Header = "MOTION_AUDIO $key players=$($row.Players) enabled=$($row.Enabled) auto=$($row.PlayOnEnable) slots=$($row.AudioSourceDatas) keys=$($row.SoundKeys)"
            Seen = $false
            Pending = [Collections.Generic.List[object]]::new()
        })
    }
    if (!$scenes.Count) { throw 'Empty motion baseline.' }
    foreach ($row in $Keys) {
        $key = "$($row.Kind)/$($row.Id)"
        if (!$scenes.ContainsKey($key) -or !$row.Animation -or $row.Track -notmatch '^[0-9]+$' -or
            !$row.Event -or !$row.Name -or !$row.MixerGroup) { throw "Invalid motion key: $key" }
        $scenes[$key].Pending.Add(@{
            Animation = $row.Animation
            Track = [string]$row.Track
            At = Read-MotionNumber $row.Time
            Event = $row.Event
            Clip = $row.Name
            Volume = Read-MotionNumber $row.Volume
            Pitch = Read-MotionNumber $row.Pitch
            Group = $row.MixerGroup
        })
    }
    foreach ($row in $Players) {
        $key = "$($row.Kind)/$($row.Id)"
        if ($scenes[$key].Pending.Count -ne [int]$row.SoundKeys) { throw "Inconsistent key count: $key" }
    }

    $cue = '^MOTION_CUE (\S+) animation=(\S+) track=([0-9]+) at=([0-9]+\.[0-9]{6}) event=(\S+) clip=(\S+) volume=(-?[0-9]+\.[0-9]{4}) pitch=(-?[0-9]+\.[0-9]{4}) group=(\S+)$'
    foreach ($line in $Lines) {
        if ($line -cmatch '^MOTION_AUDIO (\S+) ') {
            $key = $Matches[1]
            if (!$scenes.ContainsKey($key)) { throw "Unknown player: $key" }
            $scene = $scenes[$key]
            if ($scene.Seen) { throw "Duplicate player: $key" }
            if ($scene.Header -cne $line) { throw "Player mismatch: $line" }
            $scene.Seen = $true
            continue
        }
        if ($line -cnotmatch $cue) { throw "Malformed motion cue: $line" }
        $key = $Matches[1]
        if (!$scenes.ContainsKey($key)) { throw "Unknown motion scene: $key" }
        $pending = $scenes[$key].Pending
        $at = Read-MotionNumber $Matches[4]
        $volume = Read-MotionNumber $Matches[7]
        $pitch = Read-MotionNumber $Matches[8]
        # Different events can have exactly the same animation, track and timestamp.
        for ($i = 0; $i -lt $pending.Count; $i++) {
            $c = $pending[$i]
            if ($c.Animation -ceq $Matches[2] -and $c.Track -ceq $Matches[3] -and
                $c.Event -ceq $Matches[5] -and $c.Clip -ceq $Matches[6] -and $c.Group -ceq $Matches[9] -and
                [Math]::Abs($c.At - $at) -le 0.0000005d -and [Math]::Abs($c.Volume - $volume) -le 0.00005d -and
                [Math]::Abs($c.Pitch - $pitch) -le 0.00005d) { break }
        }
        if ($i -eq $pending.Count) { throw "Unmatched motion cue: $line" }
        $pending.RemoveAt($i)
    }
    foreach ($key in $scenes.Keys) {
        if (!$scenes[$key].Seen) { throw "Missing player: $key" }
        if ($scenes[$key].Pending.Count) { throw "Missing motion cue: $key" }
    }
}

if ($SelfTest) {
    $players = @(
        @{Kind='Home'; Id='9000200001'; Players='1'; Enabled='1'; PlayOnEnable='0'; AudioSourceDatas='0'; SoundKeys='2'}
        @{Kind='Scenario'; Id='9000200001'; Players='1'; Enabled='1'; PlayOnEnable='0'; AudioSourceDatas='0'; SoundKeys='0'}
    )
    $first = @{Kind='Home'; Id='9000200001'; Animation='Talk_05_M'; Track='1'; Time='0.100000001'; Event='EventA'; Name='A'; Volume='0.200000003'; Pitch='-2.799999952'; MixerGroup='LobbySpine'}
    $second = $first.Clone()
    $second.Event = 'EventB'
    $second.Name = 'B'
    $keys = @($first, $second)
    $player = 'MOTION_AUDIO Home/9000200001 players=1 enabled=1 auto=0 slots=0 keys=2'
    $silent = 'MOTION_AUDIO Scenario/9000200001 players=1 enabled=1 auto=0 slots=0 keys=0'
    $a = 'MOTION_CUE Home/9000200001 animation=Talk_05_M track=1 at=0.100000 event=EventA clip=A volume=0.2000 pitch=-2.8000 group=LobbySpine'
    $b = $a.Replace('EventA clip=A','EventB clip=B')
    function Confirm-Rejection([string[]]$Lines, [string]$Reason) {
        try { Assert-MotionSounds $players $keys $Lines }
        catch {
            if ($_.Exception.Message -notlike "*$Reason*") { throw }
            return
        }
        throw "Expected rejection: $Reason"
    }

    Assert-MotionSounds $players $keys @($silent, $player, $b, $a)
    Confirm-Rejection @($player, $a, $b) 'Missing player'
    Confirm-Rejection @($player, $silent, $a) 'Missing motion cue'
    Confirm-Rejection @($player, $player) 'Duplicate player'
    Confirm-Rejection @($player.Replace('enabled=1', 'enabled=0')) 'Player mismatch'
    Confirm-Rejection @($a, $a) 'Unmatched'
    Confirm-Rejection @($a.Replace('Home','Scenario')) 'Unmatched'
    Confirm-Rejection @($a.Replace('0.100000','0.100001')) 'Unmatched'
    Confirm-Rejection @($a.Replace('0.2000','0.2001')) 'Unmatched'
    Confirm-Rejection @($a.Replace('-2.8000','2.8000')) 'Unmatched'
    Confirm-Rejection @($a.Replace('EventA','eventa')) 'Unmatched'
    Confirm-Rejection @($a.Replace('clip=A','clip=B')) 'Unmatched'
    Confirm-Rejection @($a.Replace('track=1','track=3')) 'Unmatched'
    Confirm-Rejection @($a.Replace('LobbySpine','Other')) 'Unmatched'
    'Motion sound self-test passed.'
    return
}

$players = @(Import-Csv -LiteralPath (Join-Path $BaselineDirectory 'spine-audio-players.tsv') -Delimiter ([char]9) -Encoding utf8)
$keys = @(Import-Csv -LiteralPath (Join-Path $BaselineDirectory 'spine-sound-keys.tsv') -Delimiter ([char]9) -Encoding utf8)
$lines = @(Select-String -LiteralPath $Log -Encoding utf8 -CaseSensitive -Pattern '^MOTION_(AUDIO|CUE)\b' | Select-Object -ExpandProperty Line)
Assert-MotionSounds $players $keys $lines
"Motion sounds matched: $($players.Count) scenes, $($keys.Count) keys."
