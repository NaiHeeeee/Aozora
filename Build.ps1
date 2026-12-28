#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param(
    [string]$Editor = "$PSScriptRoot\.local\Unity6\Editor\Unity.exe",
    [string]$Source,
    [switch]$Compile,
    [switch]$PreferenceTest,
    [switch]$Portable,
    [switch]$WithSpine
)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\Tools\PlaybackBuild.ps1"
Assert-DistributionNotices $PSScriptRoot
if (Test-Path -LiteralPath "$PSScriptRoot\Assets\Spine") {
    throw 'Do not vendor Spine in Assets. Install the optional module separately.'
}
if ($Portable -and ($PreferenceTest -or $Compile)) { throw '-Portable is a standalone player build.' }
if (!(Test-Path -LiteralPath $Editor -PathType Leaf) -or
    (Get-Item -LiteralPath $Editor).VersionInfo.ProductVersion -cne '6000.3.31f1_52445af23368') {
    throw 'Specify -Editor pointing to Unity 6000.3.31f1 Unity.exe'
}
if ($Portable) {
    # Ignoring a file in Git does not prevent Unity from embedding it.
    $roots = @("$PSScriptRoot\Assets")
    if ($WithSpine) { $roots += "$PSScriptRoot\Modules\SpineUnity" }
    $media = Get-ChildItem -LiteralPath $roots -Force -Recurse | Where-Object {
        $_.LinkType -or $_.Name -eq 'StreamingAssets' -or
        $_.Extension -in '.bytes','.bundle','.ldpack','.skel','.atlas','.ttf','.otf','.ttc','.wav','.mp3','.ogg','.flac','.mp4','.webm','.zip'
    } | Select-Object -First 1
    if ($media) { throw "Check for private content before packaging $($media.FullName)" }
}
$out = (New-Item -ItemType Directory -Force -Path "$PSScriptRoot\Build").FullName
$target = if ($Portable -and $WithSpine) { 'PortableSpine' } elseif ($Portable) { 'Portable' } elseif ($PreferenceTest) { 'PreferenceCheck' } else { 'Windows' }
$manifest = "$PSScriptRoot\Packages\manifest.json"
$lock = "$PSScriptRoot\Packages\packages-lock.json"
$base = [IO.File]::ReadAllText("$PSScriptRoot\Packages\versions.json")
if ($base -match 'spine') { throw 'Keep optional dependencies out of Packages/versions.json.' }
$selected = $base
if ($WithSpine) {
    $module = "$PSScriptRoot\Modules\SpineUnity"
    if (!(Test-Path -LiteralPath "$module\Spine-LICENSE.txt" -PathType Leaf) -or
        (Get-Content -Raw -LiteralPath "$module\package.json" | ConvertFrom-Json).name -cne 'com.aozora.spine-unity') {
        throw 'Install the complete Modules/SpineUnity package to build with -WithSpine.'
    }
    Assert-SpineLicenseHash (Get-FileHash -LiteralPath "$module\Spine-LICENSE.txt").Hash
    $packages = (Get-Content -Raw -LiteralPath "$module\versions.json" | ConvertFrom-Json -AsHashtable).dependencies
    Assert-SpineDependencies $packages
    $dependencies = $base | ConvertFrom-Json -AsHashtable
    foreach ($name in $packages.Keys) {
        $spec = $packages[$name]
        if ($spec -match 'spine-runtimes\.git\?path=(.+)#([0-9a-f]{40})$') {
            $cache = ".local/spine-runtimes-$($Matches[2])"
            $cached = "$cache/$($Matches[1])"
            if (Test-Path -LiteralPath "$PSScriptRoot/$cached/package.json") {
                Assert-SpineLicenseHash (Get-FileHash -LiteralPath "$PSScriptRoot/$cache/LICENSE").Hash
                $spec = "file:../$cached"
            }
        }
        $dependencies.dependencies.Add($name, $spec)
    }
    $selected = ConvertTo-Json -InputObject $dependencies -Depth 4
}

# Preserve unexpected local changes and stale files outside Unity's import paths.
function Save-PreviousFile([string]$Path) {
    $saved = Join-Path $out ("saved-" + [guid]::NewGuid().ToString('N') + '-' + [IO.Path]::GetFileName($Path))
    [IO.File]::Move($Path, $saved)
    Write-Warning "Preserved previous file at $saved"
}
function Set-ProjectManifest([string]$Text, [string]$Expected) {
    if ([IO.File]::Exists($manifest)) {
        $current = [IO.File]::ReadAllText($manifest)
        if ($current -ceq $Text) { return }
        if ($current -cne $Expected) { Save-PreviousFile $manifest }
    }
    [IO.File]::WriteAllText($manifest, $Text)
}

$log = Join-Path $out $(if ($Portable) { 'portable-editor.log' } elseif ($PreferenceTest) { 'preferences-editor.log' } else { 'editor.log' })
$options = "-batchmode -nographics -quit -projectPath ""$PSScriptRoot"" -buildTarget Win64 -logFile ""$log"""
if (!$Compile) { $options += ' -executeMethod ExportPlayer.Windows' }
if ($PreferenceTest) { $options += ' -lumaPreferenceTest' }
if ($Portable) { $options += ' -lumaPortable' }
if ($WithSpine) { $options += ' -aozoraWithSpine' }
$priorLock = $null
if ([IO.File]::Exists($lock)) {
    if ([IO.File]::ReadAllText($lock) -match 'spine|file:') { Save-PreviousFile $lock }
    elseif ($WithSpine) { $priorLock = [IO.File]::ReadAllBytes($lock) }
}
try {
    Set-ProjectManifest $selected $base
    $unity = Start-Process -FilePath $Editor -ArgumentList $options -PassThru -WindowStyle Hidden
    $unity.WaitForExit()
    if ($unity.ExitCode -eq 0) { $null = Get-PlaybackPackages $lock -WithSpine:$WithSpine }
    if ($unity.ExitCode -eq 0 -and (!$Compile -or $WithSpine)) {
        $snapshot = if ($Compile) { "$out\spine-compile-lock.json" } else { "$out\$target\packages-lock.json" }
        if ($WithSpine) { [IO.File]::Move($lock, $snapshot, $true) }
        else { Copy-Item -LiteralPath $lock -Destination $snapshot -Force }
    }
} finally {
    if ($WithSpine) {
        Set-ProjectManifest $base $selected
        if ([IO.File]::Exists($lock)) { Save-PreviousFile $lock }
        if ($null -ne $priorLock) { [IO.File]::WriteAllBytes($lock, $priorLock) }
    }
}
if (Test-Path -LiteralPath $log) {
    $shaderError = Select-String -LiteralPath $log -Pattern '^Shader error\b' | Select-Object -First 1
    if ($shaderError) { throw "$($shaderError.Line) See $log" }
}
if ($unity.ExitCode -ne 0 -or (!$Compile -and !(Select-String -LiteralPath $log -Pattern 'LUMA_BUILD_SUCCESS' -Quiet))) {
    Get-Content $log -Tail 35
    throw "Build failed. See $log"
}
if (!$Compile) {
    & "$PSScriptRoot\Tools\AozoraLauncher\Set-PlayerBrand.ps1" -PlayerFile "$out\$target\Aozora.exe"
    Copy-Item -LiteralPath "$PSScriptRoot\LICENSE","$PSScriptRoot\THIRD-PARTY-LICENSES.txt" -Destination "$out\$target" -Force
    $notice = "$out\$target\Spine-LICENSE.txt"
    if ($WithSpine) { Copy-Item -LiteralPath "$module\Spine-LICENSE.txt" -Destination $notice -Force }
    elseif ([IO.File]::Exists($notice)) { Save-PreviousFile $notice }
    $library = if ($Source) { (Resolve-Path -LiteralPath $Source).ProviderPath } else { '' }
    [IO.File]::WriteAllText("$out\$target\Library.txt", $library)
    Assert-PlaybackBuild "$out\$target" -WithSpine:$WithSpine
}
"OK - $log"
