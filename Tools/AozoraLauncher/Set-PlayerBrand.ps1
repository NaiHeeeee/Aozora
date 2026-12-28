#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param(
    [Parameter(Mandatory)][string]$PlayerFile,
    [string]$IconPath = "$PSScriptRoot\..\IconArt\Aozora.ico",
    [string]$IntermediatePath = "$PSScriptRoot\..\..\Build\AozoraLauncher"
)
$ErrorActionPreference = 'Stop'
$player = Get-Item -LiteralPath $PlayerFile
$folder = $player.DirectoryName
if ($player.Name -cne 'Aozora.exe' -or $player.LinkType -or !(Test-Path -LiteralPath "$folder\UnityPlayer.dll" -PathType Leaf)) {
    throw 'Only a locally built standalone Aozora.exe is supported.'
}
$identity = @(Get-Content -LiteralPath "$folder\Aozora_Data\app.info" -Encoding utf8)
if ($identity.Count -ne 2 -or $identity[0] -cne 'Aozora Desktop' -or $identity[1] -cnotin '晴窗 Aozora','Aozora-PreferenceCheck') {
    throw 'Unexpected Aozora player identity.'
}
if ((Get-AuthenticodeSignature -LiteralPath $player.FullName).Status -ne 'NotSigned') {
    throw 'The player must be unsigned. Apply branding before signing.'
}

function Read-Image([byte[]]$bytes) {
    $pe = [Reflection.PortableExecutable.PEReader]::new([IO.MemoryStream]::new($bytes))
    $hash = [Security.Cryptography.SHA256]::Create()
    try {
        $headers = $pe.PEHeaders
        if ($headers.CoffHeader.Machine -ne 'Amd64' -or $headers.PEHeader.CertificateTableDirectory.Size) {
            throw 'Expected an unsigned Win64 application.'
        }
        $end = 0
        $code = foreach ($s in $headers.SectionHeaders) {
            $end = [Math]::Max($end, $s.PointerToRawData + $s.SizeOfRawData)
            if ($s.SectionCharacteristics.HasFlag([Reflection.PortableExecutable.SectionCharacteristics]::MemExecute)) {
                [Convert]::ToBase64String($hash.ComputeHash($bytes, $s.PointerToRawData, $s.SizeOfRawData))
            }
        }
        if (!$code -or $end -gt $bytes.Length) { throw 'Invalid player image.' }
        [pscustomobject]@{ End = $end; Code = $code -join ',' }
    } finally {
        $pe.Dispose()
        $hash.Dispose()
    }
}

$sourceHash = (Get-FileHash -LiteralPath $player.FullName).Hash
$original = [IO.File]::ReadAllBytes($player.FullName)
$before = Read-Image $original
$notice = $player.VersionInfo.LegalCopyright
& "$PSScriptRoot\Build.ps1" -PlayerCopyright $notice -IconPath $IconPath -IntermediatePath $IntermediatePath
$tool = (Resolve-Path -LiteralPath "$IntermediatePath\Stamp\Stamp.exe").ProviderPath
$candidate = Join-Path (Split-Path -Parent $tool) ('player-' + [Guid]::NewGuid().ToString('N') + '.exe')
# UpdateResource can discard trailing data. Only pass it the PE image.
$out = [IO.File]::Open($candidate, 'CreateNew', 'Write')
try { $out.Write($original, 0, $before.End) } finally { $out.Dispose() }
& $tool $candidate
if ($LASTEXITCODE) { throw "Updating player icon and version failed ($LASTEXITCODE)." }
$updated = [IO.File]::ReadAllBytes($candidate)
$after = Read-Image $updated
$info = [Diagnostics.FileVersionInfo]::GetVersionInfo($candidate)
if ($before.Code -cne $after.Code -or $after.End -ne $updated.Length -or $info.LegalCopyright -cne $notice -or
    $info.ProductName -cne '晴窗 Aozora' -or $info.CompanyName -cne 'Aozora') { throw 'Player validation failed.' }
$out = [IO.File]::Open($candidate, 'Append', 'Write')
try { $out.Write($original, $before.End, $original.Length - $before.End) } finally { $out.Dispose() }
if ((Get-FileHash -LiteralPath $player.FullName).Hash -cne $sourceHash) {
    throw 'Player changed during build.'
}
[IO.File]::Move($candidate, $player.FullName, $true)
"Branded $($player.FullName). Preserved $($original.Length - $before.End) trailing bytes."
