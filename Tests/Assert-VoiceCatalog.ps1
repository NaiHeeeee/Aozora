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
    [Parameter(ParameterSetName='Check')][switch]$Routing,
    [Parameter(Mandatory, ParameterSetName='Test')][switch]$SelfTest
)
$ErrorActionPreference = 'Stop'

function Assert-VoiceCatalog($Rows, [string[]]$Lines, [switch]$Speech) {
    $pending = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
    $scenes = [Collections.Generic.HashSet[string]]::new()
    $culture = [Globalization.CultureInfo]::InvariantCulture
    [long]$id = 0
    $voicePattern = '^(?:Sound/)?[a-z0-9_-]+_memoriallobby_[0-9]{1,3}(?:_[0-9]{1,3})?(?:\.ogg)?$'
    $talkAt = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $eligible = @($Rows | Where-Object { $_.Kind -ceq 'Home' -and $_.HasClipAsset -eq '1' -and
        $_.ActorBindings -eq '1' -and $_.Muted -eq '0' })
    if ($Speech) {
        foreach ($row in $eligible) {
            if ($row.Event -cne 'Talk') { continue }
            $name = $row.UseDefaultString -eq '1' ? $row.DefaultString : $row.String
            if ($name -match $voicePattern) {
                [void]$talkAt.Add("$($row.Id)/$($row.Skeleton)/$($row.Animation)/$($row.Time)")
            }
        }
    }
    foreach ($row in $eligible) {
        if ($row.Event -cne 'Talk' -and !$Speech) { continue }

        $scene = "Home/$($row.Id)"
        if ($row.Id -notmatch '^(0|[1-9][0-9]*)$' -or ![long]::TryParse($row.Id, [ref]$id) -or
            $row.Animation -notmatch '^\S+$' -or $row.Time -notmatch '^[0-9]+(?:\.[0-9]+)?$' -or
            $row.UseDefaultString -notmatch '^[01]$') { throw "Invalid voice baseline row: $scene" }

        # Spine distinguishes an omitted frame string from an explicit empty string.
        $voice = $row.UseDefaultString -eq '1' ? $row.DefaultString : $row.String
        if ($Speech) {
            if ($row.Event -cne 'Talk') {
                if ($talkAt.Contains("$($row.Id)/$($row.Skeleton)/$($row.Animation)/$($row.Time)")) { continue }
                $voice = $row.Event
            }
            if ($voice -notmatch $voicePattern) { continue }
        }
        if ($null -eq $voice -or $voice -match '\s' -or $voice -eq '-') { throw "Invalid voice key: $scene" }
        if (!$voice) { $voice = '-' }
        $token = "$scene animation=$($row.Animation) key=$voice"
        if (!$pending.ContainsKey($token)) { $pending.Add($token, [Collections.Generic.List[decimal]]::new()) }
        $pending[$token].Add([decimal]::Parse($row.Time, $culture))
        [void]$scenes.Add($scene)
    }
    if (!$pending.Count) { throw 'Empty voice baseline.' }

    $prefix = $Speech ? 'SPEECH_CUE' : 'VOICE_CUE'
    $format = '^' + $prefix + ' (Home/[0-9]+) animation=(\S+) at=([0-9]+\.[0-9]{6}) key=(\S+)$'
    foreach ($line in $Lines) {
        if ($line -cnotmatch $format) {
            throw "Malformed voice cue: $line"
        }
        $token = "$($Matches[1]) animation=$($Matches[2]) key=$($Matches[4])"
        if (!$pending.ContainsKey($token)) { throw "Unexpected voice cue: $line" }
        $times = $pending[$token]
        $at = [decimal]::Parse($Matches[3], $culture)
        # Match one occurrence in animation-local time, allowing half the last printed unit.
        for ($i = 0; $i -lt $times.Count; $i++) {
            if ([Math]::Abs($times[$i] - $at) -le 0.0000005d) { break }
        }
        if ($i -eq $times.Count) { throw "Unmatched voice cue: $line. Expected times: $($times -join ', ')" }
        $times.RemoveAt($i)
        if (!$times.Count) { [void]$pending.Remove($token) }
    }
    foreach ($token in $pending.Keys) {
        throw "Missing voice cue: $token at $($pending[$token] -join ', ')"
    }
    "$prefix catalog matched: $($scenes.Count) scenes, $($Lines.Count) cues."
}

if ($SelfTest) {
    $rows = @(
        @{Kind='Home'; Id='10000'; ActorBindings='1'; Muted='0'; HasClipAsset='1'; Event='Talk'; Animation='Start_Idle_01'; Time='4.300000191'; String='Aru_0'; DefaultString=''; UseDefaultString='0'}
        @{Kind='Home'; Id='10124'; ActorBindings='1'; Muted='0'; HasClipAsset='1'; Event='Talk'; Animation='Talk_05_M'; Time='0.666666687'; String=''; DefaultString='CH0291_5'; UseDefaultString='1'}
        @{Kind='Home'; Id='10146'; ActorBindings='1'; Muted='0'; HasClipAsset='1'; Event='Talk'; Animation='Idle_01'; Time='0'; String=''; DefaultString='Ignored'; UseDefaultString='0'}
    )
    foreach ($field in 'ActorBindings','HasClipAsset','Muted','Event') {
        $ignored = $rows[0].Clone()
        $ignored[$field] = switch ($field) { 'Muted' { '1' } 'Event' { 'Sound/Aru_0' } default { '0' } }
        $rows += $ignored
    }
    $intro = 'VOICE_CUE Home/10000 animation=Start_Idle_01 at=4.300000 key=Aru_0'
    $talk = 'VOICE_CUE Home/10124 animation=Talk_05_M at=0.666667 key=CH0291_5'
    $empty = 'VOICE_CUE Home/10146 animation=Idle_01 at=0.000000 key=-'
    function Confirm-Rejection([string[]]$Lines, [string]$Reason) {
        try { Assert-VoiceCatalog $rows $Lines }
        catch {
            if ($_.Exception.Message -notlike "*$Reason*") { throw }
            return
        }
        throw "Expected rejection: $Reason"
    }
    $null = Assert-VoiceCatalog $rows @($empty, $talk, $intro)
    Confirm-Rejection @($talk, $intro) 'Missing voice'
    Confirm-Rejection @($intro, $intro, $empty) 'Unexpected voice'
    Confirm-Rejection @($intro.Replace('10000','10001')) 'Unexpected voice'
    Confirm-Rejection @($intro.Replace('Aru_0','aru_0')) 'Unexpected voice'
    Confirm-Rejection @($intro.Replace('Idle','idle')) 'Unexpected voice'
    Confirm-Rejection @($talk.Replace('666667','666666')) 'Unmatched voice'
    Confirm-Rejection @($talk.Replace('CH0291_5','-')) 'Unexpected voice'
    Confirm-Rejection @($empty.Replace('key=-','key=')) 'Malformed voice'
    Confirm-Rejection @($empty.Replace('0.000000','0.0')) 'Malformed voice'
    $pair = $rows[0].Clone()
    $pair.String = 'A_MemorialLobby_1_2'
    $alias = $pair.Clone()
    $alias.Event = 'Sound/A_MemorialLobby_5'
    $solo = $alias.Clone()
    $solo.Time = '5.100000000'
    $blank = $solo.Clone()
    $blank.Event = 'Talk'
    $blank.String = ''
    $sfx = $pair.Clone()
    $sfx.String = 'A_MemorialLobby_1_SFX'
    $routeRows = @($alias, $blank, $pair, $solo, $sfx)
    $a = 'SPEECH_CUE Home/10000 animation=Start_Idle_01 at=4.300000 key=A_MemorialLobby_1_2'
    $b = 'SPEECH_CUE Home/10000 animation=Start_Idle_01 at=5.100000 key=Sound/A_MemorialLobby_5'
    $null = Assert-VoiceCatalog $routeRows @($b, $a) -Speech
    try { Assert-VoiceCatalog $routeRows @($a, $b, $b.Replace('5.100000','4.300000')) -Speech; throw 'Alias was accepted' }
    catch { if ($_.Exception.Message -notlike 'Unexpected voice*') { throw } }
    'Voice catalog self-test passed.'
    return
}

$rows = @(Import-Csv -LiteralPath $Baseline -Encoding utf8 -Delimiter ([char]9))
$lines = @(Select-String -LiteralPath $Log -Encoding utf8 -CaseSensitive -Pattern '^VOICE_CUE\b' | Select-Object -ExpandProperty Line)
Assert-VoiceCatalog $rows $lines
if ($Routing) {
    $speech = @(Select-String -LiteralPath $Log -Encoding utf8 -CaseSensitive -Pattern '^SPEECH_CUE\b' | Select-Object -ExpandProperty Line)
    Assert-VoiceCatalog $rows $speech -Speech
}
