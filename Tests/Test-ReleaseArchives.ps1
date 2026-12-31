#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
[CmdletBinding(DefaultParameterSetName = 'Source')]
param(
    [Parameter(Mandatory, Position = 0, ParameterSetName = 'Source')][string]$SourceArchive,
    [Parameter(Mandatory, ParameterSetName = 'Player')][switch]$PlayerOnly,
    [Parameter(Mandatory, ParameterSetName = 'Player')]
    [Parameter(Position = 1, ParameterSetName = 'Source')][string]$PlayerArchive,
    [switch]$WithSpine
)
$ErrorActionPreference = 'Stop'

# Start with verified controls. Each rejection mutates a fresh in-memory copy only.
. "$PSScriptRoot\Test-Archives.ps1" @PSBoundParameters -ReviewedIndex

function Test-Rejection([string]$Name, [string]$Expected, [string]$Text = 'sample',
    [switch]$Remove, [switch]$Duplicate, [int]$Attributes, [string]$ReplaceWith) {
    $copy.Position = 0
    $copy.Write($original, 0, $original.Length)
    $copy.SetLength($original.Length)
    $copy.Position = 0
    $archive = [IO.Compression.ZipArchive]::new($copy, $mode::Update, $true)
    try {
        $entry = $archive.GetEntry($Name)
        if ($entry -and !$Duplicate) { $entry.Delete() }
        if (!$Remove) {
            $entry = $archive.CreateEntry($Name)
            $entry.ExternalAttributes = $Attributes
            $stream = $entry.Open()
            try {
                if ($ReplaceWith) {
                    $source = $archive.GetEntry($ReplaceWith).Open()
                    try { $source.CopyTo($stream) } finally { $source.Dispose() }
                } else {
                    $bytes = [Text.Encoding]::UTF8.GetBytes($Text)
                    $stream.Write($bytes, 0, $bytes.Length)
                }
            } finally { $stream.Dispose() }
        }
    } finally { $archive.Dispose() }
    $copy.Position = 0
    try {
        Test-OpenArchive ([IO.Compression.ZipArchive]::new($copy, $mode::Read, $true)) $Name $Player
    } catch {
        if (!$_.Exception.Message.StartsWith($Expected, [StringComparison]::Ordinal)) { throw }
        "REJECT $Name ($Expected)"
        return
    }
    throw "Archive validator accepted the invalid case: $Name ($Expected)"
}

function Invoke-ArchiveRejections([string]$Path, [bool]$Player) {
    $original = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Path).ProviderPath)
    $copy = [IO.MemoryStream]::new($original.Length + 1MB)
    $mode = [IO.Compression.ZipArchiveMode]
    $privatePath = 'C:' + '\Users\Test\Mock\Project'
    $privateKey = '-----BEGIN ' + 'PRIVATE KEY-----'
    $obsoleteLink = 'https://github.com/sample/Aozora-Resources' + '/releases/latest'
    $pdf = 'WindowsMono/Player-Windows-Mono-6000.3.31f1.pdf'
    try {
        Test-Rejection 'LICENSE' 'Missing or empty' -Remove
        Test-Rejection 'LICENSE' 'Altered LICENSE'
        Test-Rejection 'THIRD-PARTY-LICENSES.txt' 'Altered THIRD-PARTY-LICENSES.txt'
        Test-Rejection 'LICENSE' 'Unsafe entry' -Duplicate
        Test-Rejection 'license' 'Unsafe entry'
        Test-Rejection 'Docs/../outside' 'Unsafe entry'
        Test-Rejection 'Docs/file:alternate' 'Unsafe entry'
        Test-Rejection 'Docs/file. ' 'Unsafe entry'
        Test-Rejection 'Docs/link' 'Unsafe entry' -Attributes ([int][IO.FileAttributes]::ReparsePoint)
        Test-Rejection 'Docs/link' 'Unsafe entry' -Attributes 0xa0000000
        Test-Rejection '.local/credentials.txt' 'Private or generated'
        Test-Rejection 'spine-activation.txt' 'Private or generated'
        Test-Rejection 'Assets/Voice.ogg' 'Private or generated'
        Test-Rejection 'Assets/latest.json' 'Private or generated'
        Test-Rejection 'Assets/release-2.json' 'Private or generated'
        Test-Rejection 'Assets/cache.ldpack.partial' 'Private or generated'
        if (!$Player) {
            Test-Rejection 'Release.ps1' 'Missing Release.ps1' -Remove
            Test-Rejection 'Docs/Spine.md' 'Missing Docs/Spine.md' -Remove
            Test-Rejection 'Docs/Release.md' 'Altered Docs/Release.md'
            Test-Rejection 'Docs/Aozora.md' 'Unexpected binary or private data' $privatePath
            Test-Rejection 'README.md' 'Unexpected binary or private data' $privateKey
            Test-Rejection 'README.md' 'Unexpected binary or private data' $obsoleteLink
            Test-Rejection 'Docs/Welcome.png' 'Altered Docs/Welcome.png'
            Test-Rejection "Notices/$pdf" "Altered Notices/$pdf"
            Test-Rejection 'Notices/WindowsMono/dos437.txt' 'Altered Notices/WindowsMono/dos437.txt'
            Test-Rejection 'Notices/WindowsMono/other.pdf' 'Untracked source entry'
            Test-Rejection 'Assets/Spine/Runtime.cs' 'Untracked source entry'
            Test-Rejection 'Tools/Unreviewed.ps1' 'Untracked source entry'
            Test-Rejection '.github/workflows/other.yml' 'Untracked source entry'
            Test-Rejection '.github/workflows/regression.yml' 'Unexpected source license'
            $header = "# SPDX-License-Identifier: MPL-2.0`n"
            Test-Rejection '.github/workflows/regression.yml' 'Unexpected binary or private data' ($header + $privateKey)
            Test-Rejection '.github/workflows/regression.yml' 'Altered .github/workflows/regression.yml' ($header + 'name: changed')
            Test-Rejection 'Assets/Player/Viewer.cs' 'Unexpected source license'
            Test-Rejection 'Assets/Player/Viewer.cs' 'Unexpected source license' ("// SPDX-License-Identifier: MPL-2.0" + [char]10 + 'namespace Spine { }')
            if ($WithSpine) {
                Test-Rejection 'Modules/SpineUnity/Runtime/Performance.cs' 'Missing Modules/SpineUnity/Runtime/Performance.cs' -Remove
                Test-Rejection 'Modules/SpineUnity/Spine-LICENSE.txt' 'Altered Modules/SpineUnity/Spine-LICENSE.txt'
            } else {
                Test-Rejection 'Modules/SpineUnity/package.json' 'Untracked source entry'
            }
            return
        }

        $data = 'Resources/Runtime/Aozora_Data'
        $notices = 'Resources/Notices'
        Test-Rejection 'Resources/Runtime/Aozora.version' 'Invalid update marker' 'Aozora Windows-x64 Spine 0.0.1'
        Test-Rejection 'Resources/Runtime/AozoraUpdate.exe' 'Missing Resources/Runtime/AozoraUpdate.exe' -Remove
        Test-Rejection 'Resources/Runtime/AozoraUpdate.exe' 'Invalid executable' 'broken'
        Test-Rejection 'Resources/Docs/Aozora.md' 'Missing Resources/Docs/Aozora.md' -Remove
        Test-Rejection "$notices/$pdf" "Altered $notices/$pdf"
        Test-Rejection 'Resources/Docs/PRIVACY.md' 'Altered Resources/Docs/PRIVACY.md'
        Test-Rejection "$notices/THIRD-PARTY.md" 'Altered packaged third-party notices'
        Test-Rejection "$notices/WindowsMono/NOTICE.txt" 'Missing or empty' -Remove
        Test-Rejection "$notices/WindowsMono/dos437.txt" 'Altered Resources/Notices/WindowsMono/dos437.txt'
        Test-Rejection 'Resources/Library.txt' 'Archive contains a library path' 'library'
        Test-Rejection 'Resources/Docs/Private.cs' 'Unexpected document'
        Test-Rejection 'Resources/Docs/Aozora-source.zip' 'Private or generated'
        Test-Rejection 'Resources/Runtime/Player.log' 'Private or generated'
        Test-Rejection "$data/Managed/LumaDeck.Core.pdb" 'Private or generated'
        Test-Rejection "$data/Managed/Extra.dll" 'Unexpected runtime inventory' 'MZ'
        Test-Rejection "$data/Managed/Assembly-CSharp.dll" 'Empty assembly' ''
        Test-Rejection "$data/Managed/LumaDeck.Core.dll" 'Wrong assembly' -ReplaceWith "$data/Managed/Aozora.Playback.dll"
        Test-Rejection "$data/ScriptingAssemblies.json" 'Wrong scripting assembly inventory' '{"names":["Other.dll"]}'
        Test-Rejection "$data/resources.assets" 'Nested ZIP' "PK`u{3}`u{4}"
        Test-Rejection "$data/Scene.bundle" 'Private or generated'
        Test-Rejection "$data/library.json" 'Private or generated'
        if ($WithSpine) {
            Test-Rejection "$data/RuntimeInitializeOnLoads.json" 'Unexpected Spine player registration' '{"root":[]}'
            Test-Rejection "$data/RuntimeInitializeOnLoads.json" 'Unexpected Spine player registration' '{"root":[{"assemblyName":"Aozora.SpineUnity","className":"Performance","methodName":"Register","nameSpace":"LumaDeck","loadTypes":0}]}'
            Test-Rejection "$notices/Spine-LICENSE.txt" 'Unexpected Spine Runtimes license'
            Test-Rejection "$data/Managed/spine-unity.dll" 'Missing playback file' -Remove
            Test-Rejection "$data/Managed/Aozora.SpineUnity.dll" 'Wrong assembly' -ReplaceWith "$data/Managed/Aozora.Playback.dll"
            Test-Rejection "$data/Managed/spine-unity.dll" 'Wrong assembly' -ReplaceWith "$data/Managed/spine-csharp.dll"
        } else {
            Test-Rejection "$data/RuntimeInitializeOnLoads.json" 'Unexpected Spine player registration' '{"root":[{"assemblyName":"Aozora.SpineUnity","className":"Performance","methodName":"Register"}]}'
            Test-Rejection "$data/Managed/spine-unity.dll" 'Unexpected playback file' 'MZ'
        }
        Test-Rejection "$data/boot.config" 'Private data' $privatePath
        Test-Rejection "$data/boot.config" 'Private data' $privateKey
        Test-Rejection "$data/boot.config" 'Private data' $obsoleteLink
        Test-Rejection "$data/boot.config" 'Private data' ($obsoleteLink + '/download/resources.json')
        Test-Rejection "$data/boot.config" 'Private data' ('https://github.com/NaiHeeeee/Aozora-Resources' + '/releases/latest/download/resources.json.bad')
    } finally { $copy.Dispose() }
}

if (!$PlayerOnly) { Invoke-ArchiveRejections $SourceArchive $false }
if ($PlayerArchive) { Invoke-ArchiveRejections $PlayerArchive $true }
"PASS release archive rejection checks"
