#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

[CmdletBinding(DefaultParameterSetName = 'Source')]
param(
    [Parameter(Mandatory, Position = 0, ParameterSetName = 'Source')][string]$SourceArchive,
    [Parameter(Mandatory, ParameterSetName = 'Player')][switch]$PlayerOnly,
    [Parameter(Mandatory, ParameterSetName = 'Player')]
    [Parameter(Position = 1, ParameterSetName = 'Source')][string]$PlayerArchive,
    [switch]$WithSpine,
    [switch]$ReviewedIndex
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
if ($PSCmdlet.ParameterSetName -eq 'Player' -and !$PlayerOnly) { throw 'Use -PlayerOnly for a binary-only check.' }
. "$root\Tools\PlaybackBuild.ps1"
Assert-DistributionNotices $root
if ((Get-FileHash -LiteralPath "$root\Docs\PRIVACY.md").Hash -cne '509B3D4E29E92039F6AB735138B92E49F65977F18E00F6691BCA6876CA8EED09') {
    throw 'Review the changed 1.0.0 privacy notice before packaging.'
}

# These upstream files are a PDF and an original non-UTF-8 notice. Never normalize them.
$binaryNotices = @{
    'Notices/WindowsMono/Player-Windows-Mono-6000.3.31f1.pdf' = '446D01A9A193F6615F8BD7E4E4CB34F9A53AE48BA963DDF1202EE50507B1EBCD'
    'Notices/WindowsMono/dos437.txt' = '2965098E9A46569D6B7E51E5C72F94D3FCC9DFF202965AA8F2791684EC7425B9'
}
foreach ($name in $binaryNotices.Keys) {
    if ((Get-FileHash -LiteralPath "$root/$name").Hash -cne $binaryNotices[$name]) { throw "Unreviewed notice $name" }
}
$privateData = '-----BEGIN [A-Z ]*PRIVATE KEY-----|<D>[A-Za-z0-9+/=]{16,}</D>|(?<![a-z])[a-z]:[\\/]+(Users|dev|Github|Workspace)[\\/]|github_pat_[A-Za-z0-9_]{18,}|ghp_[A-Za-z0-9]{30}|(?<!https://github\.com/NaiHeeeee/)Aozora-Resources[/]releases/|Aozora-Resources[/]releases/(?!latest/download/resources\.json(?:$|[^a-z0-9._/?#&=%-]))'

function Get-SourceInventory {
    $git = '--no-optional-locks','-C',$root,'-c','core.quotepath=false'
    $changes = git @git ls-files --modified --deleted --others --exclude-standard
    if ($LASTEXITCODE -or $changes) { throw 'Review unstaged and untracked files before verifying source.' }
    $index = git @git ls-files --stage
    if ($LASTEXITCODE -or !$index) { throw 'The source check requires the reviewed Git index.' }
    $paths = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($line in $index) {
        if ($line -cnotmatch '^100(?:644|755) ([0-9a-f]+) 0\t(.+)$') { throw 'Unsupported Git index entry.' }
        $path = $Matches[2]
        $blob = $Matches[1]
        if (!$WithSpine -and $path.StartsWith('Modules/SpineUnity/', [StringComparison]::Ordinal)) { continue }
        $paths.Add($path, $blob)
    }
    return ,$paths
}

function Get-PackagedNotice([string]$Root, [switch]$WithSpine) {
    $notice = [IO.File]::ReadAllText("$Root\THIRD-PARTY.md").Replace('](Notices/', '](').Replace('](THIRD-PARTY-LICENSES.txt)', '](../../THIRD-PARTY-LICENSES.txt)')
    if ($WithSpine) {
        $notice += "`n本版包含可选的 Spine Unity 播放模块。参见 [Spine Runtimes License Agreement](Spine-LICENSE.txt)。`n"
    }
    return $notice
}

function Read-ArchiveText($Entry) {
    $reader = [IO.StreamReader]::new($Entry.Open(), [Text.UTF8Encoding]::new($false, $true))
    try { $reader.ReadToEnd() } finally { $reader.Dispose() }
}

function Assert-PlaybackIsolation($Zip) {
    $data = 'Resources/Runtime/Aozora_Data'
    $startup = Read-ArchiveText $Zip.GetEntry("$data/RuntimeInitializeOnLoads.json") | ConvertFrom-Json
    $registration = @($startup.root | Where-Object {
        $_.assemblyName -ceq 'Aozora.SpineUnity' -and $_.className -ceq 'Performance' -and $_.methodName -ceq 'Register'
    })
    if ($registration.Count -ne [int]$WithSpine.IsPresent -or
        ($WithSpine -and ($registration[0].nameSpace -cne 'LumaDeck' -or $registration[0].loadTypes -ne 1))) {
        throw 'Unexpected Spine player registration.'
    }
    $listed = (Read-ArchiveText $Zip.GetEntry("$data/ScriptingAssemblies.json") | ConvertFrom-Json).names
    $actual = $Zip.Entries.FullName -cmatch "^$data/Managed/" -creplace "^$data/Managed/",''
    $actual = $actual -cnotmatch '^(System\.|Mono\.Security\.dll$|mscorlib\.dll$|netstandard\.dll$)'
    if (!$listed.Count -or (Compare-Object $actual $listed -CaseSensitive)) { throw 'Wrong scripting assembly inventory.' }
    $core = 'Assembly-CSharp','Aozora.Playback','LumaDeck.Core'
    $assemblies = $core
    if ($WithSpine) { $assemblies += 'Aozora.SpineUnity','BlueArchive','spine-csharp','spine-unity','spine-timeline' }
    foreach ($name in $assemblies) {
        $stream = $Zip.GetEntry("$data/Managed/$name.dll").Open()
        $buffer = [IO.MemoryStream]::new()
        try {
            $stream.CopyTo($buffer)
            $buffer.Position = 0
            $pe = [System.Reflection.PortableExecutable.PEReader]::new($buffer)
            try {
                $reader = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
                if ($reader.GetString($reader.GetAssemblyDefinition().Name) -cne $name) { throw "Wrong assembly in $name.dll" }
                if ($name -cnotin $core) { continue }
                foreach ($handle in $reader.AssemblyReferences) {
                    $reference = $reader.GetString($reader.GetAssemblyReference($handle).Name)
                    if ($reference -match '^(Aozora\.SpineUnity|BlueArchive|spine(-.*)?)$') {
                        throw "Direct playback dependency in $name.dll on $reference"
                    }
                }
            } finally { $pe.Dispose() }
        } finally { $stream.Dispose(); $buffer.Dispose() }
    }
}

function Assert-ArchiveCopy($Zip, [string]$Name, [string]$Original) {
    $entry = $Zip.GetEntry($Name)
    if (!$entry -or !$entry.Length) { throw "Missing or empty $Name" }
    $stream = $entry.Open()
    try { $hash = (Get-FileHash -InputStream $stream).Hash } finally { $stream.Dispose() }
    if ($hash -cne (Get-FileHash -LiteralPath $Original).Hash) { throw "Altered $Name" }
}

function Assert-PlayerLayout($Zip) {
    # The 166 Unity 6000.3.31f1 Mono paths plus the version file and updater.
    # Review the path diff when upgrading Unity. Assert-PlaybackFiles checks the five optional DLLs.
    [string[]]$runtime = $Zip.Entries.FullName -cmatch '^Resources/Runtime/' -cnotmatch '^Resources/Runtime/Aozora_Data/Managed/(Aozora\.SpineUnity|BlueArchive|spine-(csharp|unity|timeline))\.dll$'
    [array]::Sort($runtime, [StringComparer]::Ordinal)
    if ((Get-NoticeHash ($runtime -join [char]10)) -cne 'A3B85FC9524E8E352BA2823FE9CFB56705DBADB4ACD2F5396F4635D5C1704365') {
        throw 'Unexpected runtime inventory. Review the Unity player file list.'
    }

    $edition = if ($WithSpine) { 'Spine' } else { 'Base' }
    $marker = Read-ArchiveText $Zip.GetEntry('Resources/Runtime/Aozora.version')
    $version = (Select-String -LiteralPath "$root\ProjectSettings\ProjectSettings.asset" -Pattern '^  bundleVersion: (\S+)$').Matches.Groups[1].Value
    if (!$version -or $marker -cne "Aozora Windows-x64 $edition $version") { throw 'Invalid update marker.' }
    $files = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($file in 'Aozora.md','Release.md','PRIVACY.md') {
        $name = "Resources/Docs/$file"
        $null = $files.Add($name)
        Assert-ArchiveCopy $Zip $name "$root\Docs\$file"
    }
    foreach ($file in Get-ChildItem -LiteralPath "$root\Notices" -File -Recurse) {
        $path = [IO.Path]::GetRelativePath("$root\Notices", $file.FullName).Replace('\','/')
        if ($path -cnotin 'WindowsMono/NOTICE.txt','WindowsMono/Unity-Companion-License-v1.4.txt' -and
            "Notices/$path" -cnotin $binaryNotices.Keys -and
            $path -notmatch '^com\.unity\.[a-z0-9.-]+@[\d.]+/(LICENSE|Third Party Notices)\.md$') {
            throw "Unreviewed notice $path"
        }
        $name = "Resources/Notices/$path"
        $null = $files.Add($name)
        Assert-ArchiveCopy $Zip $name $file.FullName
    }
    foreach ($file in 'NOTICE.txt','dos437.txt','Player-Windows-Mono-6000.3.31f1.pdf','Unity-Companion-License-v1.4.txt') {
        if (!$files.Contains("Resources/Notices/WindowsMono/$file")) { throw "Missing Windows Mono notice $file" }
    }
    $null = $files.Add('Resources/Notices/THIRD-PARTY.md')
    if ($WithSpine) { $null = $files.Add('Resources/Notices/Spine-LICENSE.txt') }
    foreach ($name in $Zip.Entries.FullName -cmatch '^Resources/(Docs|Notices)/') {
        if (!$files.Contains($name)) { throw "Unexpected document $name" }
    }
}

function Assert-PlayerEntry($Entry) {
    $name = $Entry.FullName
    if ($name -eq 'Resources/Library.txt') { return }
    if (!$Entry.Length) { throw "Empty file $name" }
    $stream = $Entry.Open()
    try {
        $a = $stream.ReadByte()
        $b = $stream.ReadByte()
        if ($a -eq 0x50 -and $b -eq 0x4b -and $stream.ReadByte() -in 3,5,7) { throw "Nested ZIP in $name" }
        if ($name -match '\.(dll|exe)$' -and ($a -ne 0x4d -or $b -ne 0x5a)) { throw "Invalid executable $name" }
    } finally { $stream.Dispose() }
    # Scan ASCII and UTF-16 markers without transcoding the original Windows-encoded notice.
    if ($name -match '/Managed/(Aozora\.[^/]+|LumaDeck\.Core|Assembly-CSharp|BlueArchive)\.dll$|/WindowsMono/dos437\.txt$') {
        $reader = [IO.StreamReader]::new($Entry.Open(), [Text.Encoding]::Latin1, $false)
        try { $text = $reader.ReadToEnd().Replace([string][char]0,'') } finally { $reader.Dispose() }
    } elseif ($name -match '\.(md|txt|config|info|json)$') {
        $text = Read-ArchiveText $Entry
    } else { return }
    if ($text -match $privateData) {
        throw "Private data or obsolete download link in $name"
    }
}

function Test-AozoraArchive([string]$Path, [bool]$Player) {
    $file = (Resolve-Path -LiteralPath $Path).ProviderPath
    Test-OpenArchive ([IO.Compression.ZipFile]::OpenRead($file)) $file $Player
}

function Test-OpenArchive($Zip, [string]$File, [bool]$Player) {
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    if (!$Player -and !$ReviewedIndex) {
        $sourcePaths = @($Zip.Entries | Where-Object Name | Select-Object -ExpandProperty FullName)
    }
    $artwork = 'Assets/Resources/Aozora.png','Assets/Resources/LumaDeckSkip.png',
        'Assets/Resources/LumaDeckUiAtlas.png','Assets/Resources/LumaDeckDock.png',
        'Tools/IconArt/Aozora.ico','Docs/Welcome.png'
    try {
        foreach ($entry in $zip.Entries) {
            $name = $entry.FullName
            if (!$names.Add($name) -or $name -match '\\|:|^/|//|(^|/)\.{1,2}(/|$)|[. ](/|$)|[\x00-\x1f]' -or
                ($entry.ExternalAttributes -band [int][IO.FileAttributes]::ReparsePoint) -or
                (($entry.ExternalAttributes -shr 16) -band 0xf000) -eq 0xa000) { throw "Unsafe entry $name" }
            if ($name -match '(^|/)(\.git|\.local|Logs|UserSettings|StreamingAssets|Sounds|objects|catalogs|\.updates|\.env[^/]*)(/|$)' -or
                $name -match '(^|/)(library|resources|latest|startup|release-[0-9]+)\.json$|(^|/)spine-(activation|license-page)[^/]*\.txt$|\.(bundle|ldpack|ldpack\.partial|skel|atlas|bytes|wem|acb|awb|wav|mp3|ogg|flac|mp4|webm|ttf|otf|pfx|p12|pem|key|log|pdb|zip)$') {
                throw "Private or generated file $name"
            }
            if ($Player) {
                if ($name -match '\.dll$' -and !$entry.Length) { throw "Empty assembly $name" }
                if ($name -cnotin 'Aozora.exe','LICENSE','THIRD-PARTY-LICENSES.txt' -and $name -cnotmatch '^Resources/(Library\.txt$|Docs/|Notices/|Runtime/)') {
                    throw "Unexpected player entry $name"
                }
                Assert-PlayerEntry $entry
            } else {
                if (!$entry.Name) {
                    if ($entry.Length -or !($sourcePaths -cmatch ('^' + [regex]::Escape($name)))) { throw "Unexpected source directory $name" }
                    continue
                }
                if (!$sourcePaths.Contains($name)) { throw "Untracked source entry $name" }
                if ($name -cin $artwork -or $name -cin $binaryNotices.Keys) { continue }
                $isWorkflow = $name -ceq '.github/workflows/regression.yml'
                if ((!$isWorkflow -and $name -cnotin '.gitattributes','.gitignore','Build.ps1','Check.ps1','Pack.ps1','Release.ps1','README.md','LICENSE','THIRD-PARTY-LICENSES.txt','THIRD-PARTY.md','Packages/versions.json' -and
                     $name -cnotmatch '^(Assets|Tools|Tests|Notices|ProjectSettings|Modules/SpineUnity)/|^Docs/(Aozora|Release|PRIVACY|Spine)\.md$') -or
                    $name -match '^Assets/Spine(/|\.meta$)|(^|/)(spine-runtimes(-[0-9a-f]+)?|spine-csharp|spine-unity|spine-timeline)(/|$)' -or
                    $name -match '(^|/)(Build|Library|Temp|bin|obj)(/|$)' -or
                    (!$isWorkflow -and $name -cne 'LICENSE' -and $name -notmatch '\.(gitignore|gitattributes|cs|meta|asset|unity|mixer|shader|json|asmdef|svg|py|ps1|csproj|cpp|rc|manifest|md|txt)$')) {
                    throw "Unexpected source entry $name"
                }
                $content = Read-ArchiveText $entry
                if (($isWorkflow -or $name -match '\.(cs|cpp|ps1|py|rc|shader)$') -and
                    ($content -cnotmatch '(?m)^(//|#) SPDX-License-Identifier: MPL-2\.0\r?$' -or
                     $content -match '(?m)^\s*namespace Spine(\.|\s|$)|^\s*(//|#) SPDX-License-Identifier: (A?GPL|LGPL)-')) {
                    throw "Unexpected source license or runtime implementation in $name"
                }
                if ($content.Contains([char]0) -or $content -match $privateData) {
                    throw "Unexpected binary or private data in $name"
                }
            }
        }
        $required = if ($Player) {
            'Aozora.exe','Resources/Library.txt','Resources/Docs/Aozora.md','Resources/Docs/Release.md','Resources/Notices/THIRD-PARTY.md',
            'Resources/Runtime/Aozora.exe','Resources/Runtime/UnityPlayer.dll','Resources/Runtime/AozoraUpdate.exe','Resources/Runtime/Aozora.version',
            'Resources/Runtime/Aozora_Data/app.info','Resources/Runtime/Aozora_Data/Managed/Assembly-CSharp.dll',
            'Resources/Runtime/Aozora_Data/RuntimeInitializeOnLoads.json'
        } else {
            'README.md','Docs/Release.md','Docs/Aozora.md','Docs/Spine.md','Docs/PRIVACY.md','.gitignore','.gitattributes',
            'Build.ps1','Check.ps1','Pack.ps1','Release.ps1','Packages/versions.json','ProjectSettings/ProjectVersion.txt',
            'Assets/Resources/AozoraPointer.shader','Assets/Resources/AozoraSky.shader','Assets/Player/Viewer.cs',
            'Assets/Resources/LumaDeckDock.png.meta',
            'THIRD-PARTY.md','Tests/Test-Archives.ps1','Tests/Test-ReleaseArchives.ps1','Tests/Test-Standalone.ps1','Tools/PlaybackBuild.ps1',
            'Tools/AozoraLauncher/Update.cs','Tests/Test-AppUpdate.ps1','Assets/Core/AppDownload.cs','Assets/Player/Settings.AppUpdate.cs',
            'Assets/Playback/Aozora.Playback.asmdef','Assets/Playback/ScenePlayback.cs'
            if ($WithSpine) {
                'Modules/SpineUnity/README.md','Modules/SpineUnity/package.json','Modules/SpineUnity/versions.json',
                'Modules/SpineUnity/Spine-LICENSE.txt','Modules/SpineUnity/Editor/SpineSettings.asset',
                'Modules/SpineUnity/Runtime/Aozora.SpineUnity.asmdef','Modules/SpineUnity/Runtime/Bindings/BlueArchive.asmdef',
                'Modules/SpineUnity/Runtime/Performance.cs','Modules/SpineUnity/Runtime/Pointer.cs',
                'Modules/SpineUnity/Runtime/SceneEffects.cs','Modules/SpineUnity/Runtime/Resources/TimelineEffects.mixer'
            }
            $binaryNotices.Keys
            $artwork
        }
        foreach ($name in $required) { if (!$zip.GetEntry($name)) { throw "Missing $name" } }
        foreach ($name in 'LICENSE','THIRD-PARTY-LICENSES.txt') {
            Assert-ArchiveCopy $zip $name "$root\$name"
        }
        if ($Player) {
            Assert-PlayerLayout $zip
        } else {
            foreach ($name in $sourcePaths) { Assert-ArchiveCopy $zip $name "$root/$name" }
        }
        $documents = if ($Player) {
            'Resources/Docs/Aozora.md','Resources/Docs/Release.md'
        } else {
            'Docs/Aozora.md','Docs/Release.md'; $names -match '(^|/)README\.md$'
        }
        foreach ($name in $documents) {
            $text = Read-ArchiveText $zip.GetEntry($name)
            if ($name -match '(^|/)Docs/(Aozora|Release)\.md$|^README\.md$|^Tools/ResourceUpdater/README\.md$' -and
                !$text.Contains('](https://github.com/NaiHeeeee/Aozora-Resources)')) {
                throw "Missing resource repository in $name"
            }
            foreach ($term in 'MPL-2.0','](https://github.com/NaiHeeeee/Aozora)','Aozora-source.zip','spine-unity','Spine Editor','专有') {
                if (!$text.Contains($term)) { throw "Missing $term in $name" }
            }
        }
        if ($Player) {
            Assert-PlaybackFiles @($names) -WithSpine:$WithSpine -Archive
            Assert-PlaybackIsolation $zip
            $notices = Read-ArchiveText $zip.GetEntry('Resources/Notices/THIRD-PARTY.md')
            if ($notices -cne (Get-PackagedNotice -Root $root -WithSpine:$WithSpine)) {
                throw 'Altered packaged third-party notices.'
            }
            if ($WithSpine -and !$notices.Contains('](Spine-LICENSE.txt)')) { throw 'Missing Spine license link.' }
            if (!$WithSpine -and $notices -match 'Spine-LICENSE\.txt') { throw 'Unexpected Spine license link.' }
            if ($zip.GetEntry('Resources/Library.txt').Length -ne 0) { throw 'Archive contains a library path.' }
            $identity = Read-ArchiveText $zip.GetEntry('Resources/Runtime/Aozora_Data/app.info')
            if ($identity -cne ('Aozora Desktop' + [char]10 + '晴窗 Aozora')) { throw 'Unexpected player identity.' }
        } else {
            if ($names.Contains('Spine-LICENSE.txt') -or $names.Contains('Assets/Bindings/BlueArchive.asmdef') -or
                $names.Contains('Assets/Editor/SpineSettings.asset')) { throw 'Keep Spine files inside the optional module.' }
            foreach ($name in 'Packages/versions.json','Packages/manifest.json','Packages/packages-lock.json') {
                if ($zip.GetEntry($name) -and (Read-ArchiveText $zip.GetEntry($name)) -match 'spine|file:') {
                    throw "Unexpected default dependency in $name"
                }
            }
            if ($WithSpine) {
                $package = Read-ArchiveText $zip.GetEntry('Modules/SpineUnity/package.json') | ConvertFrom-Json
                if ($package.name -cne 'com.aozora.spine-unity') { throw 'Unexpected module name.' }
                $pins = Read-ArchiveText $zip.GetEntry('Modules/SpineUnity/versions.json') | ConvertFrom-Json -AsHashtable
                Assert-SpineDependencies $pins.dependencies
            }
        }
        $spineNotice = if ($Player) { 'Resources/Notices/Spine-LICENSE.txt' } else { 'Modules/SpineUnity/Spine-LICENSE.txt' }
        if ($zip.GetEntry($spineNotice)) {
            $stream = $zip.GetEntry($spineNotice).Open()
            try { Assert-SpineLicenseHash (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
        }
        "PASS $file ($($names.Count) entries)"
    } finally { $zip.Dispose() }
}
if (!$PlayerOnly -and !$ReviewedIndex) { Test-AozoraArchive $SourceArchive $false }
if (!$PlayerOnly -and $ReviewedIndex) {
    $sourceIndex = Get-SourceInventory
    $sourcePaths = $sourceIndex.Keys
    $sourceResult = Test-AozoraArchive $SourceArchive $false
    # Check raw bytes too. Git's clean filters and assume-unchanged can mask local differences.
    $blobs = $sourcePaths | git --no-optional-locks -C $root hash-object --no-filters --stdin-paths
    if ($LASTEXITCODE -or ($blobs -join ',') -cne ($sourceIndex.Values -join ',')) {
        throw 'Source bytes differ from the Git index. Review unstaged changes and line endings.'
    }
    $sourceResult
}
if ($PlayerArchive) { Test-AozoraArchive $PlayerArchive $true }
