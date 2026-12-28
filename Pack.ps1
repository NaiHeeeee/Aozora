#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$Source,
    [string]$Archive,
    [switch]$PreferenceTest,
    [switch]$WithSpine
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\Tools\PlaybackBuild.ps1"
Assert-DistributionNotices $PSScriptRoot
$stage = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
if (Test-Path -LiteralPath $stage) { throw "Use a new folder: $stage" }
if ($Archive) {
    if ($Source -or $PreferenceTest) { throw 'Portable archives cannot include private content or test builds.' }
    $zip = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Archive)
    if ((Test-Path -LiteralPath $zip) -or $zip.StartsWith($stage + '\',[StringComparison]::OrdinalIgnoreCase)) {
        throw 'Use a new archive path outside the application folder.'
    }
}
$target = if ($PreferenceTest) { 'PreferenceCheck' } elseif ($WithSpine) { 'PortableSpine' } else { 'Portable' }
$player = "$PSScriptRoot\Build\$target"
Assert-DistributionNotices $player
$product = if ($PreferenceTest) { 'Aozora-PreferenceCheck' } else { '晴窗 Aozora' }
if ([IO.File]::ReadAllText("$player\Aozora_Data\app.info") -cne ("Aozora Desktop" + [char]10 + $product) -or
    (Get-Item -LiteralPath "$player\Aozora.exe").VersionInfo.ProductName -cne '晴窗 Aozora') {
    throw "Build $target first."
}
Assert-PlaybackBuild $player -WithSpine:$WithSpine
$packages = Get-PlaybackPackages "$player\packages-lock.json" -WithSpine:$WithSpine
$library = ''
if ($Source) {
    $library = (Resolve-Path -LiteralPath $Source).ProviderPath
    if (!(Test-Path -LiteralPath "$library\library.json" -PathType Leaf)) { throw 'Provide a native library root.' }
}
$resources = "$stage\Resources"
$runtime = "$resources\Runtime"
foreach ($name in 'Docs','Notices','Runtime') { $null = [IO.Directory]::CreateDirectory("$resources\$name") }
foreach ($name in 'Aozora.exe','Aozora_Data','MonoBleedingEdge','D3D12','UnityPlayer.dll','UnityCrashHandler64.exe') {
    $path = Join-Path $player $name
    if ((Get-Item -LiteralPath $path).LinkType -or
        (Get-ChildItem -LiteralPath $path -Recurse -Force | Where-Object { $_.LinkType -or $_.Name -match 'DoNotShip|\.(pdb|mdb|log)$' })) {
        throw "Unexpected build content: $name"
    }
    Copy-Item -LiteralPath $path -Destination $runtime -Recurse
}
[IO.File]::WriteAllText("$resources\Library.txt", $library)
Copy-Item -LiteralPath "$player\Aozora.version" -Destination $runtime
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /warnaserror+ `
    /reference:System.IO.Compression.dll "/out:$runtime\AozoraUpdate.exe" "$PSScriptRoot\Tools\AozoraLauncher\Update.cs"
if ($LASTEXITCODE) { throw 'Failed to build the Windows update helper.' }
Copy-Item -LiteralPath "$PSScriptRoot\Docs\Aozora.md","$PSScriptRoot\Docs\Release.md","$PSScriptRoot\Docs\PRIVACY.md" -Destination "$resources\Docs"
Copy-Item -LiteralPath "$PSScriptRoot\LICENSE","$PSScriptRoot\THIRD-PARTY-LICENSES.txt" -Destination $stage
$notice = [IO.File]::ReadAllText("$PSScriptRoot\THIRD-PARTY.md").Replace('](Notices/', '](').Replace('](THIRD-PARTY-LICENSES.txt)', '](../../THIRD-PARTY-LICENSES.txt)')
if ($WithSpine) {
    Copy-Item -LiteralPath "$player\Spine-LICENSE.txt" -Destination "$resources\Notices"
    $notice += "`n本版包含可选的 Spine Unity 播放模块。参见 [Spine Runtimes License Agreement](Spine-LICENSE.txt)。`n"
}
[IO.File]::WriteAllText("$resources\Notices\THIRD-PARTY.md", $notice)
Copy-Item -LiteralPath "$PSScriptRoot\Notices\WindowsMono" -Destination "$resources\Notices" -Recurse
foreach ($id in $packages.Keys) {
    if ($id -notlike 'com.unity.*' -or $id -like 'com.unity.modules.*') { continue }
    $folder = "$id@$($packages[$id].version)"
    Copy-Item -LiteralPath "$PSScriptRoot\Notices\$folder" -Destination "$resources\Notices" -Recurse
}
& "$PSScriptRoot\Tools\AozoraLauncher\Build.ps1" -OutputFile "$stage\Aozora.exe"
if ($Archive) { [IO.Compression.ZipFile]::CreateFromDirectory($stage, $zip) }
