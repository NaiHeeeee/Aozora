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
    [Parameter(ParameterSetName='Check')][string]$AudioBaseline,
    [Parameter(ParameterSetName='Check')][string]$LateEffectsBaseline,
    [Parameter(Mandatory, ParameterSetName='Check')][string[]]$Log,
    [Parameter(ParameterSetName='Check')][ValidateNotNullOrEmpty()][string[]]$Scenes,
    [Parameter(Mandatory, ParameterSetName='Test')][switch]$SelfTest
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0
$culture = [Globalization.CultureInfo]::InvariantCulture
$fields = 'start','controls','input','idle','end','duration','opening','real'
$times = ($fields | ForEach-Object { " $_=(?<$_>[0-9]+\.[0-9]{6})" }) -join ''
$pattern = [regex]::new("^PROBE_PLAYBACK (?<key>\S+)$times frames=(?<frames>[1-9][0-9]*) cues=(?<cues>[0-9]+/[0-9]+)$")

function Assert-Playback($Opening, $Audio, $Batches, [string[]]$Selection) {
    $expected = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    [long]$number = 0
    foreach ($row in $Opening) {
        $key = "$($row.Kind)/$($row.Id)"
        if ($key -cnotmatch '^(Home|Scenario)/(0|[1-9][0-9]*)$' -or ![long]::TryParse($row.Id, [ref]$number) -or
            $row.StartEnd -cnotmatch '^([0-9]+(\.[0-9]+)?)?$' -or $row.Duration -cnotmatch '^[0-9]+(\.[0-9]+)?$') {
            throw "Invalid opening baseline: $key"
        }
        $openingTime = if ($row.StartEnd) { [decimal]::Parse($row.StartEnd, $culture) } else { 0d }
        $duration = [decimal]::Parse($row.Duration, $culture)
        if ($duration -le 0 -or $openingTime -gt $duration) { throw "Invalid baseline timing: $key" }
        if ($expected.ContainsKey($key)) { throw "Duplicate opening baseline: $key" }
        $expected.Add($key, @{ Opening = $openingTime; Duration = $duration; Cues = $null })
    }
    if (!$expected.Count) { throw 'Empty opening baseline.' }
    foreach ($row in $Audio) {
        $key = "$($row.Kind)/$($row.Id)"
        if (!$expected.ContainsKey($key) -or $row.AudioClips -cnotmatch '^(0|[1-9][0-9]*)$') {
            throw "Invalid audio baseline: $key"
        }
        if ($null -ne $expected[$key].Cues) { throw "Duplicate audio baseline: $key" }
        $expected[$key].Cues = [int]$row.AudioClips
    }
    $remaining = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    if (!$Selection) { $Selection = @($expected.Keys) }
    foreach ($key in $Selection) {
        if (!$expected.ContainsKey($key)) { throw "Unknown selection: $key" }
        if (!$remaining.Add($key)) { throw "Duplicate selection: $key" }
        if ($null -eq $expected[$key].Cues) { throw "Missing audio baseline: $key" }
    }

    $rounding = 0.0000005d
    # TimeManager.asset caps a game-time step at 0.33333334 seconds. Wall time can run longer.
    $step = 0.33333334d + 2 * $rounding
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($batch in $Batches) {
        $complete = $false
        $before = $seen.Count
        foreach ($line in $batch.Lines) {
            if ($line -match '\bPROBE_FAIL\b') { throw "Failed probe in $($batch.Name): $line" }
            if ($line -match '\bPROBE_COMPLETE\b') {
                if ($complete -or $line -cne 'PROBE_COMPLETE failures=0') { throw "Invalid completion: $($batch.Name)" }
                $complete = $true
                continue
            }
            if ($line -notmatch '\bPROBE_PLAYBACK\b') { continue }
            if ($complete) { throw "Playback after completion: $($batch.Name)" }
            $record = $pattern.Match($line)
            if (!$record.Success -or ![long]::TryParse($record.Groups['frames'].Value, [ref]$number)) {
                throw "Malformed playback: $line"
            }
            $key = $record.Groups['key'].Value
            if (!$seen.Add($key)) { throw "Duplicate playback: $key" }
            if (!$remaining.Remove($key)) { throw "Unexpected playback: $key" }
            $ref = $expected[$key]
            $t = @{}
            foreach ($field in $fields) { $t[$field] = [decimal]::Parse($record.Groups[$field].Value, $culture) }
            if ([Math]::Abs($t.duration - $ref.Duration) -gt $rounding -or
                [Math]::Abs($t.opening - $ref.Opening) -gt $rounding) { throw "Baseline mismatch: $line" }
            if ($t.start -gt $step -or $t.idle -lt $t.start -or $t.controls -lt $t.idle -or
                $t.input -lt $t.controls -or $t.input -gt $t.end) { throw "Invalid playback order: $line" }
            if ($t.idle -lt $t.opening -or $t.controls -gt $t.opening + $step) { throw "Invalid handoff: $line" }
            # PlayThrough waits until duration - 0.0001, then samples two frames later.
            if ($t.end -lt $t.duration - 0.0001d - 2 * $rounding -or $t.end -gt $t.duration + $step) {
                throw "Incomplete playback: $line"
            }
            if ($t.real -le 0 -or $t.real + $step -lt $t.end - $t.start) { throw "Invalid real time: $line" }
            if ($record.Groups['cues'].Value -cne "$($ref.Cues)/$($ref.Cues)") { throw "Cue mismatch: $line" }
            [pscustomobject]@{ Key = $key; Drift = $t.real - $t.duration; Frames = $number; Cues = $ref.Cues }
        }
        if (!$complete) { throw "Missing completion: $($batch.Name)" }
        if ($before -eq $seen.Count) { throw "No playback records: $($batch.Name)" }
    }
    if ($remaining.Count) { throw "Missing playback: $($remaining -join ', ')" }
}

function Assert-LateEffects($Opening, $Clips, $Batches, [string[]]$Selection) {
    $end = @{}
    $pending = [Collections.Generic.List[string]]::new()
    foreach ($row in $Opening) {
        $key = "$($row.Kind)/$($row.Id)"
        if ($Selection -and $key -cnotin $Selection) { continue }
        $end[$key] = if ($row.StartEnd) { [decimal]::Parse($row.StartEnd, $culture) } else { 0d }
    }
    foreach ($clip in $Clips) {
        $key = "$($clip.Kind)/$($clip.Id)"
        if (!$end.ContainsKey($key)) { continue }
        $at = [decimal]::Parse($clip.Start, $culture)
        if ($at -gt $end[$key]) { $pending.Add("$key $($at.ToString('F6',$culture))") }
    }
    $total = $pending.Count
    foreach ($batch in $Batches) {
        foreach ($line in $batch.Lines) {
            if ($line -notmatch '\bPROBE_LATE_FX\b') { continue }
            if ($line -cnotmatch '^PROBE_LATE_FX (\S+) scheduled=([0-9]+\.[0-9]{6}) observed=([0-9]+\.[0-9]{6}) opening=([0-9]+\.[0-9]{6})$') {
                throw "Malformed late effect: $line"
            }
            $key = $Matches[1]
            if (!$pending.Remove("$key $($Matches[2])")) { throw "Unexpected late effect: $line" }
            if ([decimal]::Parse($Matches[3], $culture) -lt [decimal]::Parse($Matches[2], $culture) -or
                [Math]::Abs([decimal]::Parse($Matches[4], $culture) - $end[$key]) -gt 0.0000005d) {
                throw "Invalid late effect timing: $line"
            }
        }
    }
    if ($pending.Count) { throw "Missing late effect: $($pending[0])" }
    "Late effects matched: $total."
}

if ($SelfTest) {
    $open = @(
        @{ Kind='Home'; Id='9000200001'; StartEnd='15.333333333'; Duration='23.333333333' }
        @{ Kind='Scenario'; Id='9000200001'; StartEnd=''; Duration='16' }
    )
    $audio = @(
        @{ Kind='Home'; Id='9000200001'; AudioClips='8' }
        @{ Kind='Scenario'; Id='9000200001'; AudioClips='0' }
    )
    $a = 'PROBE_PLAYBACK Home/9000200001 start=0.333333 controls=15.348000 input=15.348000 idle=15.348000 end=23.333333 duration=23.333333 opening=15.333333 real=23.371000 frames=1381 cues=8/8'
    $b = 'PROBE_PLAYBACK Scenario/9000200001 start=0.000000 controls=0.000000 input=0.000000 idle=0.000000 end=16.000000 duration=16.000000 opening=0.000000 real=18.100000 frames=810 cues=0/0'
    $ok = 'PROBE_COMPLETE failures=0'
    $one = @{ Name='a'; Lines=@($a,$ok) }
    $two = @{ Name='b'; Lines=@($b,$ok) }
    function Confirm-Rejection([string[]]$Lines, [string]$Reason, $Selection, $Sounds=$audio, $Rows=$open) {
        try { $null = Assert-Playback $Rows $Sounds @($two, @{ Name='test'; Lines=$Lines }) $Selection }
        catch {
            if ($_.Exception.Message -notlike "*$Reason*") { throw }
            return
        }
        throw "Expected rejection: $Reason"
    }
    $combined = @(Assert-Playback $open $audio @($two,$one))
    if ($combined.Count -ne 2 -or $combined[1].Drift -ne 0.037667d) { throw 'Incorrect merged report.' }
    $null = Assert-Playback $open $audio @(@{ Name='all'; Lines=@($a,$b,$ok) })
    $null = Assert-Playback $open $audio @($one) 'Home/9000200001'
    try { $null = Assert-Playback $open $audio @($two); throw 'Missing scene accepted.' }
    catch { if ($_.Exception.Message -notlike 'Missing playback:*') { throw } }
    Confirm-Rejection @($b,$ok) 'Duplicate playback'
    Confirm-Rejection @($a,$ok) 'Unexpected playback' 'Scenario/9000200001'
    Confirm-Rejection @($a,$ok) 'Unknown selection' 'Home/9223372036854775808'
    Confirm-Rejection @($a,$ok) 'Duplicate selection' @('Home/9000200001','Home/9000200001')
    Confirm-Rejection @($a,$ok) 'Duplicate audio baseline' $null ($audio + $audio[1])
    Confirm-Rejection @($a,$ok) 'Missing audio baseline' $null @($audio[1])
    Confirm-Rejection @($a,$ok) 'Duplicate opening baseline' $null $audio ($open + $open[0])
    Confirm-Rejection @($a,$ok) 'Invalid opening baseline' $null $audio @(@{Kind='Home';Id='9223372036854775808';StartEnd='';Duration='3'})
    Confirm-Rejection @($a) 'Missing completion'
    Confirm-Rejection @($a,'PROBE_COMPLETE failures=1') 'Invalid completion'
    Confirm-Rejection @($a,$ok,$ok) 'Invalid completion'
    Confirm-Rejection @($ok,$a) 'Playback after completion'
    Confirm-Rejection @($a,$ok,'PROBE_FAIL test') 'Failed probe'
    Confirm-Rejection @($a.Replace('frames=1381','frames=0'),$ok) 'Malformed playback'
    Confirm-Rejection @($a.Replace('23.371000','NaN'),$ok) 'Malformed playback'
    Confirm-Rejection @($a.Replace('15.333333','15.333334'),$ok) 'Baseline mismatch'
    Confirm-Rejection @($a.Replace('duration=23.333333','duration=23.333334'),$ok) 'Baseline mismatch'
    Confirm-Rejection @($a.Replace('input=15.348000','input=15.340000'),$ok) 'Invalid playback order'
    Confirm-Rejection @($a.Replace('15.348000','15.000000'),$ok) 'Invalid handoff'
    Confirm-Rejection @($a.Replace('15.348000','17.000000'),$ok) 'Invalid handoff'
    Confirm-Rejection @($a.Replace('end=23.333333','end=23.332333'),$ok) 'Incomplete playback'
    Confirm-Rejection @($a.Replace('start=0.333333','start=1.000000'),$ok) 'Invalid playback order'
    Confirm-Rejection @($a.Replace('23.371000','3.000000'),$ok) 'Invalid real time'
    Confirm-Rejection @($a.Replace('8/8','7/8'),$ok) 'Cue mismatch'
    Confirm-Rejection @($a.Replace('8/8','7/7'),$ok) 'Cue mismatch'
    $late = 'PROBE_LATE_FX Home/9000200001 scheduled=17.000000 observed=17.020000 opening=15.333333'
    $clips = @(@{Kind='Home'; Id='9000200001'; Start='17'},@{Kind='Home'; Id='9000200001'; Start='15'})
    $null = Assert-LateEffects $open $clips @(@{ Lines=@($late) })
    foreach ($bad in @(@{ Lines=@() }, @{ Lines=@($late,$late) }, @{ Lines=@($late.Replace('17.020000','16.9')) },
        @{ Lines=@($late.Replace('17.020000','16.000000')) }, @{ Lines=@($late.Replace('15.333333','15.400000')) })) {
        try { $null = Assert-LateEffects $open $clips @($bad); throw 'Invalid late cue accepted.' }
        catch { if ($_.Exception.Message -notmatch 'late effect') { throw } }
    }
    'Playback self-test passed.'
    return
}

if (!$AudioBaseline) { $AudioBaseline = Join-Path (Split-Path -Parent (Resolve-Path -LiteralPath $Baseline).Path) 'audio-scenes.tsv' }
$open = @(Import-Csv -LiteralPath $Baseline -Delimiter ([char]9) -Encoding utf8)
$audio = @(Import-Csv -LiteralPath $AudioBaseline -Delimiter ([char]9) -Encoding utf8)
$batches = foreach ($path in $Log) {
    $lines = @(Select-String -LiteralPath $path -Encoding utf8 -Pattern '\bPROBE_(PLAYBACK|COMPLETE|FAIL|LATE_FX)\b' | Select-Object -ExpandProperty Line)
    @{ Name=$path; Lines=$lines }
}
$results = @(Assert-Playback $open $audio $batches $Scenes | Sort-Object Drift)
if ($LateEffectsBaseline) {
    $clips = @(Import-Csv -LiteralPath $LateEffectsBaseline -Delimiter ([char]9) -Encoding utf8)
    Assert-LateEffects $open $clips $batches $Scenes
}
$min = $results[0]
$max = $results[-1]
"Playback matched: $($results.Count) scenes, $($Log.Count) logs, $(($results | Measure-Object Cues -Sum).Sum) cues."
"Wall time minus duration (s): min $($min.Drift) ($($min.Key)), max $($max.Drift) ($($max.Key))."
