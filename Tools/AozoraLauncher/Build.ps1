#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

[CmdletBinding(DefaultParameterSetName = 'Launcher')]
param(
    [Parameter(Mandatory, ParameterSetName = 'Launcher')][string]$OutputFile,
    [Parameter(Mandatory, ParameterSetName = 'Stamp')][AllowEmptyString()][string]$PlayerCopyright,
    [string]$IconPath = "$PSScriptRoot\..\IconArt\Aozora.ico",
    [string]$IntermediatePath = "$PSScriptRoot\..\..\Build\AozoraLauncher"
)
$ErrorActionPreference = 'Stop'
$tool = $PSCmdlet.ParameterSetName
if ($tool -eq 'Launcher') {
    if (![IO.Path]::IsPathFullyQualified($OutputFile) -or [IO.Path]::GetFileName($OutputFile) -cne 'Aozora.exe' -or
        (Test-Path -LiteralPath $OutputFile)) { throw 'Specify a new absolute path ending in Aozora.exe.' }
}
if ($PlayerCopyright -match '[\x00-\x1f"\\]') { throw 'Unsupported player copyright text.' }
$icon = (Resolve-Path -LiteralPath $IconPath).ProviderPath
$stage = [IO.Directory]::CreateDirectory((Join-Path $IntermediatePath $tool)).FullName
$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw 'MSVC x64 Build Tools with the Windows SDK are required.' }
$vars = @{}
$command = 'call "' + $vs + '\VC\Auxiliary\Build\vcvars64.bat" >nul && set INCLUDE && set LIB && set VCToolsInstallDir && set WindowsSdkVerBinPath'
foreach ($line in (& "$env:WINDIR\System32\cmd.exe" /d /c $command)) {
    if ($line -match '^(INCLUDE|LIB|VCToolsInstallDir|WindowsSdkVerBinPath)=(.+)$') { $vars[$Matches[1]] = $Matches[2] }
}
if ($LASTEXITCODE -or $vars.Count -ne 4) { throw 'Cannot initialize x64 MSVC and Windows SDK.' }
$includeBefore, $libBefore = $env:INCLUDE, $env:LIB
Push-Location -LiteralPath $stage
try {
    $env:INCLUDE, $env:LIB = $vars.INCLUDE, $vars.LIB
    [IO.File]::Copy($icon, "$stage\Aozora.ico", $true)
    $notice = if ($PlayerCopyright) { '#define PLAYER_NOTICE "' + $PlayerCopyright + '"' } else { '' }
    [IO.File]::WriteAllText("$stage\Notice.h", $notice + [char]10)
    & "$($vars.WindowsSdkVerBinPath)x64\rc.exe" /nologo /i $stage /i $PSScriptRoot /foAozora.res "$PSScriptRoot\Launcher.rc"
    if ($LASTEXITCODE) { throw 'Failed to build Aozora Win32 resources.' }
    $subsystem = if ($tool -eq 'Launcher') { 'WINDOWS' } else { 'CONSOLE' }
    & "$($vars.VCToolsInstallDir)bin\Hostx64\x64\cl.exe" /nologo /std:c++20 /utf-8 /W4 /WX /O1 /MT /EHsc /DUNICODE /D_UNICODE `
        "$PSScriptRoot\$tool.cpp" Aozora.res user32.lib advapi32.lib shell32.lib /link /MANIFEST:NO /Brepro "/SUBSYSTEM:$subsystem" "/OUT:$tool.exe"
    if ($LASTEXITCODE) { throw "Failed to link Aozora $tool." }
} finally {
    $env:INCLUDE, $env:LIB = $includeBefore, $libBefore
    Pop-Location
}
if ($tool -eq 'Launcher') {
    $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($OutputFile))
    [IO.File]::Copy("$stage\Launcher.exe", $OutputFile)
    "Built $OutputFile"
}
