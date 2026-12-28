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
    [Parameter(ParameterSetName='Check')][switch]$Mixers,
    [Parameter(Mandatory, ParameterSetName='Test')][switch]$SelfTest
)
$ErrorActionPreference = 'Stop'

function Read-AudioDecimal([string]$Text) {
    if ($Text -cnotmatch '^-?[0-9]+(?:\.[0-9]+)?$') { throw "Invalid catalog number: $Text" }
    return [decimal]::Parse($Text, [Globalization.CultureInfo]::InvariantCulture)
}

function Assert-AudioCatalog($Scenes, $Ambient, $Clips, [string[]]$Lines) {
    $expected = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
    [long]$id = 0
    foreach ($row in $Scenes) {
        $key = "$($row.Kind)/$($row.Id)"
        if ($key -cnotmatch '^(Home|Scenario)/(0|[1-9][0-9]*)$' -or ![long]::TryParse($row.Id, [ref]$id) -or
            $row.AudioClips -notmatch '^[0-9]+$' -or $row.Ambient -notmatch '^[01]$') { throw "Invalid scene: $key" }
        if ($expected.ContainsKey($key)) { throw "Duplicate scene: $key" }
        $expected.Add($key, @{
            CountExpected = [int]$row.AudioClips
            HasAmbient = $row.Ambient -eq '1'
            Bed = '-'
            Seen = $false
            Pending = [Collections.Generic.List[object]]::new()
        })
    }
    if (!$expected.Count) { throw 'Empty audio scene baseline.' }
    foreach ($row in $Ambient) {
        $key = "$($row.Kind)/$($row.Id)"
        $scene = $expected[$key]
        if (!$scene.HasAmbient -or $scene.Bed -cne '-' -or !$row.Name -or $row.Name -eq '-') {
            throw "Invalid ambient row: $key"
        }
        $scene.Bed = $row.Name
    }
    foreach ($row in $Clips) {
        $key = "$($row.Kind)/$($row.Id)"
        if (!$expected.ContainsKey($key) -or !$row.Name) { throw "Invalid clip: $key" }
        $expected[$key].Pending.Add(@{
            Name = $row.Name
            Voice = [string]$row.VoiceId
            Start = Read-AudioDecimal $row.Start
            Duration = Read-AudioDecimal $row.Duration
            Volume = Read-AudioDecimal $row.Volume
            Pitch = Read-AudioDecimal $row.Pitch
            Delay = Read-AudioDecimal $row.Delay
        })
    }
    foreach ($key in $expected.Keys) {
        $scene = $expected[$key]
        if ($scene.CountExpected -ne $scene.Pending.Count -or $scene.HasAmbient -ne ($scene.Bed -cne '-')) {
            throw "Inconsistent baseline: $key"
        }
    }

    $f6 = '(-?[0-9]+\.[0-9]{6})'
    $f4 = '(-?[0-9]+\.[0-9]{4})'
    $cue = "^AUDIO_CUE (\S+) at=$f6 dur=$f6 vol=$f4 pitch=$f4 delay=$f4 voice=(\S*) clips=(.+)$"
    foreach ($line in $Lines) {
        if ($line -cmatch '^AUDIO_CATALOG (\S+) cues=([0-9]+) ambient=(.+)$') {
            $key = $Matches[1]
            $scene = $expected[$key]
            if (!$scene) { throw "Unexpected scene: $key" }
            if ($scene.Seen) { throw "Duplicate catalog: $key" }
            if ($scene.CountExpected -ne [int]$Matches[2] -or $scene.Bed -cne $Matches[3]) {
                throw "Catalog mismatch: $line"
            }
            $scene.Seen = $true
            continue
        }
        if ($line -cnotmatch $cue) { throw "Malformed audio cue: $line" }
        $key = $Matches[1]
        if (!$expected.ContainsKey($key)) { throw "Unexpected cue: $line" }
        $pending = $expected[$key].Pending
        $at = Read-AudioDecimal $Matches[2]
        $dur = Read-AudioDecimal $Matches[3]
        $vol = Read-AudioDecimal $Matches[4]
        $pitch = Read-AudioDecimal $Matches[5]
        $delay = Read-AudioDecimal $Matches[6]
        # Consume one occurrence. Several tracks can start together, even with identical clips.
        for ($i = 0; $i -lt $pending.Count; $i++) {
            $c = $pending[$i]
            if ($c.Name -ceq $Matches[8] -and $c.Voice -ceq $Matches[7] -and
                [Math]::Abs($c.Start - $at) -le 0.0000005d -and [Math]::Abs($c.Duration - $dur) -le 0.0000005d -and
                [Math]::Abs($c.Volume - $vol) -le 0.00005d -and [Math]::Abs($c.Pitch - $pitch) -le 0.00005d -and
                [Math]::Abs($c.Delay - $delay) -le 0.00005d) { break }
        }
        if ($i -eq $pending.Count) { throw "Unmatched audio cue: $line" }
        $pending.RemoveAt($i)
    }
    foreach ($key in $expected.Keys) {
        $scene = $expected[$key]
        if (!$scene.Seen) { throw "Missing catalog: $key" }
        if ($scene.Pending.Count) { throw "Missing $($scene.Pending.Count) audio cues: $key" }
    }
}

function Assert-MixerCatalog($Scenes, $Snapshots, [string[]]$Lines) {
    $pending = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
    foreach ($scene in $Scenes) {
        $key = "$($scene.Kind)/$($scene.Id)"
        if ($scene.Snapshots -notmatch '^[0-9]+$') { throw "Invalid snapshot count: $key" }
        $pending.Add($key, [Collections.Generic.List[object]]::new())
    }
    foreach ($row in $Snapshots) {
        $key = "$($row.Kind)/$($row.Id)"
        if (!$pending.ContainsKey($key) -or $row.DefaultSnapShot -notmatch '^[01]$') {
            throw "Invalid snapshot: $key"
        }
        # A null target is independent of the default flag. Duration logs TimeToReach.
        $pending[$key].Add(@{
            Start = Read-AudioDecimal $row.Start
            Default = [string]$row.DefaultSnapShot
            Target = $row.Name ? $row.Name : '-'
            Reach = Read-AudioDecimal $row.TimeToReach
        })
    }
    foreach ($scene in $Scenes) {
        $key = "$($scene.Kind)/$($scene.Id)"
        if ($pending[$key].Count -ne [int]$scene.Snapshots) { throw "Inconsistent snapshot baseline: $key" }
    }
    foreach ($line in $Lines) {
        if ($line -cnotmatch '^MIXER_CUE (\S+) at=([0-9]+\.[0-9]{6}) default=([01]) target=(.+) duration=([0-9]+\.[0-9]{4})$') {
            throw "Malformed mixer cue: $line"
        }
        $key = $Matches[1]
        if (!$pending.ContainsKey($key)) { throw "Unexpected mixer scene: $key" }
        $cues = $pending[$key]
        $at = Read-AudioDecimal $Matches[2]
        $reach = Read-AudioDecimal $Matches[5]
        for ($i = 0; $i -lt $cues.Count; $i++) {
            $expected = $cues[$i]
            if ($expected.Default -ceq $Matches[3] -and $expected.Target -ceq $Matches[4] -and
                [Math]::Abs($expected.Start - $at) -le 0.0000005d -and
                [Math]::Abs($expected.Reach - $reach) -le 0.00005d) { break }
        }
        if ($i -eq $cues.Count) { throw "Unmatched mixer cue: $line" }
        $cues.RemoveAt($i)
    }
    foreach ($key in $pending.Keys) {
        if ($pending[$key].Count) { throw "Missing $($pending[$key].Count) mixer cues: $key" }
    }
}

if ($SelfTest) {
    $scenes = @(
        @{Kind='Home'; Id='9000200001'; AudioClips='3'; Ambient='1'; Snapshots='3'}
        @{Kind='Scenario'; Id='9000200001'; AudioClips='0'; Ambient='0'; Snapshots='0'}
    )
    $ambient = @(@{Kind='Home'; Id='9000200001'; Name='Wind'})
    $a = @{Kind='Home'; Id='9000200001'; Name='A|B'; VoiceId=''; Start='0.333333333'; Duration='0.666666667'; Volume='0.499999'; Pitch='-2'; Delay='0'}
    $b = $a.Clone()
    $b.Name = 'C'
    $clips = @($a, $a, $b)
    $catalog = 'AUDIO_CATALOG Home/9000200001 cues=3 ambient=Wind'
    $zero = 'AUDIO_CATALOG Scenario/9000200001 cues=0 ambient=-'
    $one = 'AUDIO_CUE Home/9000200001 at=0.333333 dur=0.666667 vol=0.5000 pitch=-2.0000 delay=0.0000 voice= clips=A|B'
    $two = $one.Replace('A|B', 'C')
    function Confirm-Rejection([string[]]$Lines, [string]$Reason, [switch]$MixerCheck) {
        try {
            if ($MixerCheck) { Assert-MixerCatalog $scenes $snapshots $Lines }
            else { Assert-AudioCatalog $scenes $ambient $clips $Lines }
        }
        catch {
            if ($_.Exception.Message -notlike "*$Reason*") { throw }
            return
        }
        throw "Expected rejection: $Reason"
    }
    Assert-AudioCatalog $scenes $ambient $clips @($zero, $catalog, $two, $one, $one)
    Confirm-Rejection @($catalog, $one, $two, $zero) 'Missing 1 audio'
    Confirm-Rejection @($catalog, $one, $one, $one, $zero) 'Unmatched'
    Confirm-Rejection @($catalog, $catalog) 'Duplicate catalog'
    Confirm-Rejection @($catalog, $one, $one, $two) 'Missing catalog'
    Confirm-Rejection @($catalog.Replace('Wind','wind')) 'Catalog mismatch'
    Confirm-Rejection @($catalog.Replace('9000200001','9223372036854775808')) 'Unexpected scene'
    Confirm-Rejection @($one.Replace('Home','Scenario')) 'Unmatched'
    Confirm-Rejection @($one.Replace('A|B','B|A')) 'Unmatched'
    Confirm-Rejection @($one.Replace('0.333333','0.333334')) 'Unmatched'
    Confirm-Rejection @($one.Replace('0.666667','0.666666')) 'Unmatched'
    Confirm-Rejection @($one.Replace('0.5000','0.4999')) 'Unmatched'
    Confirm-Rejection @($one.Replace('-2.0000','2.0000')) 'Unmatched'
    $snapshots = @(
        @{Kind='Home'; Id='9000200001'; Start='0.333333333'; DefaultSnapShot='0'; Name='LobbySpine'; TimeToReach='0.19999999'}
        @{Kind='Home'; Id='9000200001'; Start='2'; DefaultSnapShot='1'; Name=''; TimeToReach='0'}
        @{Kind='Home'; Id='9000200001'; Start='4'; DefaultSnapShot='0'; Name=''; TimeToReach='0'}
    )
    $named = 'MIXER_CUE Home/9000200001 at=0.333333 default=0 target=LobbySpine duration=0.2000'
    $reset = 'MIXER_CUE Home/9000200001 at=2.000000 default=1 target=- duration=0.0000'
    $empty = 'MIXER_CUE Home/9000200001 at=4.000000 default=0 target=- duration=0.0000'
    Assert-MixerCatalog $scenes $snapshots @($empty, $named, $reset)
    Confirm-Rejection @($named, $reset) 'Missing 1 mixer' -MixerCheck
    Confirm-Rejection @($named, $reset, $reset) 'Unmatched mixer' -MixerCheck
    Confirm-Rejection @($empty.Replace('default=0','default=1')) 'Unmatched mixer' -MixerCheck
    Confirm-Rejection @($reset.Replace('target=-','target=LobbySpine')) 'Unmatched mixer' -MixerCheck
    Confirm-Rejection @($named.Replace('0.333333','0.333334')) 'Unmatched mixer' -MixerCheck
    Confirm-Rejection @($named.Replace('0.2000','0.2001')) 'Unmatched mixer' -MixerCheck
    Confirm-Rejection @($named.Replace('Home','Scenario')) 'Unmatched mixer' -MixerCheck
    Confirm-Rejection @($named.Replace('duration=0.2000','duration=')) 'Malformed mixer' -MixerCheck
    'Audio catalog self-test passed.'
    return
}

$scenes = @(Import-Csv -LiteralPath (Join-Path $BaselineDirectory 'audio-scenes.tsv') -Encoding utf8 -Delimiter ([char]9))
$ambient = @(Import-Csv -LiteralPath (Join-Path $BaselineDirectory 'audio-ambient.tsv') -Encoding utf8 -Delimiter ([char]9))
$clips = @(Import-Csv -LiteralPath (Join-Path $BaselineDirectory 'audio-clips.tsv') -Encoding utf8 -Delimiter ([char]9))
$lines = @(Select-String -LiteralPath $Log -Encoding utf8 -CaseSensitive -Pattern '^AUDIO_(CATALOG|CUE)\b' | Select-Object -ExpandProperty Line)
Assert-AudioCatalog $scenes $ambient $clips $lines
if ($Mixers) {
    $snapshots = @(Import-Csv -LiteralPath (Join-Path $BaselineDirectory 'audio-snapshots.tsv') -Encoding utf8 -Delimiter ([char]9))
    $mixerLines = @(Select-String -LiteralPath $Log -Encoding utf8 -CaseSensitive -Pattern '^MIXER_CUE\b' | Select-Object -ExpandProperty Line)
    Assert-MixerCatalog $scenes $snapshots $mixerLines
    "Mixer catalog matched: $($snapshots.Count) snapshots."
}
"Audio catalog matched: $($scenes.Count) scenes, $($clips.Count) cues, $($ambient.Count) ambient clips."
