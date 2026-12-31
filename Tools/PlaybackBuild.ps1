# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

# Shared by the builder, packager and archive verifier.
function Assert-DistributionNotices([string]$Root) {
    if ((Get-FileHash -LiteralPath "$Root\LICENSE").Hash -cne 'FAB3DD6BDAB226F1C08630B1DD917E11FCB4EC5E1E020E2C16F83A0A13863E85') {
        throw 'Use the unmodified Mozilla Public License 2.0 text.'
    }
    $text = [IO.File]::ReadAllText((Join-Path $Root "THIRD-PARTY-LICENSES.txt"))
    if ($text -cnotmatch '(?m)https://github\.com/NaiHeeeee/Aozora$' -or !$text.Contains('Spine Editor') -or
        $text -cnotmatch '(?s)(Spine Runtimes License Agreement\nLast updated July 28, 2023\..*?)\n\n\[2\].*?(Spine Runtimes License Agreement\nLast updated November 14, 2026\..*)\z') {
        throw 'Incomplete third-party notices.'
    }
    Assert-SpineLicenseHash (Get-NoticeHash $Matches[1])
    if ((Get-NoticeHash $Matches[2]) -cne '5D054DA0E3EC9912E6DF59A7573E5CA24AE31234A1855EB187390BA5FE66CDCA') {
        throw 'Unexpected published Spine Runtimes agreement.'
    }
}

function Get-NoticeHash([string]$Text) {
    $stream = [IO.MemoryStream]::new([Text.Encoding]::UTF8.GetBytes($Text))
    try { (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
}

function Assert-SpineDependencies($Dependencies) {
    $packages = @{
        'spine-csharp' = 'spine-csharp/src'
        'spine-unity' = 'spine-unity/Assets/Spine'
        'timeline' = 'spine-unity/Modules/com.esotericsoftware.spine.timeline'
    }
    if ($Dependencies.Count -ne 4 -or $Dependencies['com.aozora.spine-unity'] -cne 'file:../Modules/SpineUnity') {
        throw 'Invalid Spine module dependencies.'
    }
    $pin = '8a25057510d7bd8dd1ebf30eb8119471dbc3ad22'
    foreach ($key in $packages.Keys) {
        $url = $Dependencies["com.esotericsoftware.spine.$key"]
        $prefix = "https://github.com/EsotericSoftware/spine-runtimes.git?path=$($packages[$key])#"
        if ($url -cne "$prefix$pin") { throw "Unreviewed Spine dependency: $key" }
    }
}

function Get-PlaybackPackages([string]$Path, [switch]$WithSpine) {
    $packages = (Get-Content -Raw -LiteralPath $Path | ConvertFrom-Json -AsHashtable).dependencies
    $modules = @($packages.Keys -match 'spine')
    $expected = 'com.aozora.spine-unity','com.esotericsoftware.spine.spine-csharp',
        'com.esotericsoftware.spine.spine-unity','com.esotericsoftware.spine.timeline'
    if (!$packages.Count -or (!$WithSpine -and $modules.Count) -or
        ($WithSpine -and (Compare-Object $expected $modules -CaseSensitive))) {
        throw 'Package lock does not match the selected playback mode.'
    }
    return $packages
}

function Assert-PlaybackFiles([string[]]$Paths, [switch]$WithSpine, [switch]$Archive) {
    $managed = if ($Archive) { 'Resources/Runtime/Aozora_Data/Managed/' } else { 'Aozora_Data/Managed/' }
    $required = @($managed + 'Aozora.Playback.dll')
    if ($WithSpine) {
        foreach ($name in 'Aozora.SpineUnity','BlueArchive','spine-csharp','spine-unity','spine-timeline') {
            $required += "$managed$name.dll"
        }
        $required += if ($Archive) { 'Resources/Notices/Spine-LICENSE.txt' } else { 'Spine-LICENSE.txt' }
    }
    foreach ($path in $required) {
        if ($Paths -cnotcontains $path) { throw "Missing playback file $path. Rebuild in the requested mode." }
    }
    foreach ($path in $Paths -match '(^|/)(Spine-LICENSE\.txt|(Aozora\.Playback|Aozora\.Spine[^/]*|BlueArchive|spine(-[^/]*)?)\.dll)$') {
        if ($path -cnotin $required) { throw "Unexpected playback file $path. Check the build mode." }
    }
}

# The pinned runtimes ship this exact license, even when the optional source folder is absent locally.
function Assert-SpineLicenseHash([string]$Hash) {
    if ($Hash -ne '24F517153A2B090ABC002972D4EC13F6AEC3AC002C88D764B9067F2DA1457A7E') {
        throw 'Unexpected Spine Runtimes license.'
    }
}

function Assert-PlaybackBuild([string]$Player, [switch]$WithSpine) {
    $paths = foreach ($file in Get-ChildItem -LiteralPath $Player -File -Force -Recurse) {
        if ($file.Extension -ne '.dll' -and $file.Name -ne 'Spine-LICENSE.txt') { continue }
        if (!$file.Length -or $file.LinkType) { throw "Invalid build file $($file.FullName)" }
        [IO.Path]::GetRelativePath($Player, $file.FullName).Replace('\','/')
    }
    Assert-PlaybackFiles $paths -WithSpine:$WithSpine
    if ($WithSpine) { Assert-SpineLicenseHash (Get-FileHash -LiteralPath "$Player\Spine-LICENSE.txt").Hash }
}
