#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param(
    [Parameter(Mandatory)] [ValidateSet('flow','empty','install','github','audio','upgrade','retry','playback','current','linked','progress')] [string] $Phase,
    [Parameter(Mandatory)] [ValidatePattern('^[a-zA-Z0-9_-]+$')] [string] $Name,
    [string] $Source, [string] $Feed, [int] $ExpectedCount = 29, [string[]] $Scenes,
    [int] $Width = 1280, [int] $Height = 720, [string] $Language = 'zh'
)
$ErrorActionPreference = 'Stop'
$base = Split-Path $PSScriptRoot
$player = Join-Path $base 'Build\PreferenceCheck\Aozora.exe'
. "$PSScriptRoot\NativeFixture.ps1"
Assert-PreferencePlayer $player
if ($Phase -eq 'github') {
    $url = $null
    if (![uri]::TryCreate($Feed, [UriKind]::Absolute, [ref]$url) -or $url.Scheme -ne 'https' -or
        !$url.Host -or $url.UserInfo -or $Feed -match '["\s]') {
        throw 'Pass an explicit HTTPS catalog URL with -Feed.'
    }
}
$folder = (New-Item -Path "$base\Build\Checks\$Name" -ItemType Directory).FullName
$log = Join-Path $folder 'player.log'
$scene = 10088
if ($Phase -in 'playback','current','flow','progress' -and $Scenes) {
    if ($Scenes.Count -ne 1 -or $Scenes[0] -notmatch '^Home/[1-9][0-9]*$') { throw 'Specify one Home scene key.' }
    $scene = $Scenes[0].Split('/')[1]
}
if ($Phase -eq 'audio') {
    if (!$Scenes.Count -or ($Scenes | Where-Object { $_ -notmatch '^Home/[1-9][0-9]*$' })) { throw 'Specify Home scene keys.' }
    $scene = $Scenes[0].Split('/')[1]
} elseif ($Phase -notin 'github','playback','current','progress') {
    $Feed = (Resolve-Path -LiteralPath $Feed).Path
    if (!(Test-Path -LiteralPath "$Feed\resources.json")) { throw 'Missing local catalog.' }
}
if ($Phase -eq 'empty') { $Source = "$folder\missing" }
elseif ($Phase -eq 'upgrade') {
    $origin = (Resolve-Path -LiteralPath $Source).Path
    $Source = Join-Path $folder 'Library'
    if (!(Test-Path -LiteralPath "$origin\library.json") -or
        (Get-Content -LiteralPath "$origin\library.json" -Raw | ConvertFrom-Json).revision -ne 'r0001') { throw 'Requires the initial r0001 fixture.' }
    robocopy $origin $Source /E /XJ /R:0 /W:0 /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw 'Failed to create upgrade fixture.' }
    $scene = 10148
}
elseif ($Phase -in 'install','retry','linked') {
    $Source = "$folder\Library"
    $scene = if ($Phase -eq 'linked') { 10021 } else { 10149 }
    dotnet "$base\Tools\ResourceUpdater\bin\Release\net9.0\ResourceUpdater.dll" install $Source $Feed "Home/$scene"
    if ($LASTEXITCODE -ne 0) { throw 'Failed to create partial library.' }
    if ($Phase -ne 'linked') { $ExpectedCount-- }
    if ($Phase -eq 'retry') {
        $original = $Feed
        $Feed = (New-Item -Path "$folder\feed" -ItemType Directory).FullName
        $catalog = Get-Content -LiteralPath "$original\resources.json" -Raw | ConvertFrom-Json
        $body = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($catalog.content)) | ConvertFrom-Json -AsHashtable
        $item = $body.scenes | Where-Object key -eq 'Home/10150'
        $absent = $body.parts[$item.files['scene.json']].pack
        if ($absent -notmatch '^[a-f0-9]{64}$') { throw 'Missing retry fixture.' }
        Get-ChildItem -LiteralPath $original -File | Where-Object Name -ne "$absent.ldpack" | Copy-Item -Destination $Feed
        Copy-Item -LiteralPath "$original\$absent.ldpack" -Destination "$folder\$absent.ldpack"
    }
}
else { $Source = (Resolve-Path -LiteralPath $Source).Path }
$options = "-force-gfx-direct -force-d3d11 -screen-width $Width -screen-height $Height -screen-fullscreen 0 -logFile ""$log"" --scene $scene --check ""$folder"" --source ""$Source"" --window-test yes --resource-test $Phase --language $Language --expected-count $ExpectedCount"
if ($Phase -eq 'audio') { $options += " --resource-scenes $($Scenes -join ',')" }
elseif ($Phase -eq 'github') { $options += " --resource-feed ""$Feed""" }
elseif ($Phase -notin 'playback','current','progress') { $options += " --offline-feed ""$Feed""" }
. "$PSScriptRoot\WindowCheck.ps1"
$child = [LumaTestWindow]::new($player,$options)
try { $child.VerifyExit($(if ($Phase -eq 'audio') { 240000 + 120000 * $Scenes.Count } else { 240000 })) }
catch { $failure = $_ }
finally { $child.Dispose() }
Select-String -LiteralPath $log -Pattern '^PROBE_RESOURCES|^PROBE_RESOURCE_PLAYBACK|^PROBE_INTEGRITY|^PROBE_FAIL|^PROBE_COMPLETE|^Resource update:|^[\w.]+Exception' |
    Select-Object -First 16 -ExpandProperty Line
if ($Phase -eq 'audio') {
    $keys = @(Select-String -LiteralPath $log -Pattern '^PROBE_RESOURCE_AUDIO ' | ForEach-Object { $_.Line.Split(' ')[1] })
    if (($keys -join ',') -ne ($Scenes -join ',')) { throw "Incomplete speech coverage. See $log" }
}
if ($failure -or !(Select-String -LiteralPath $log -Pattern '^PROBE_COMPLETE failures=0$' -Quiet) -or
    (Select-String -LiteralPath $log -Pattern '^[\w.]+Exception|^PROBE_FAIL' -Quiet)) { throw "Player failed. See $log" }
"OK - $log"
