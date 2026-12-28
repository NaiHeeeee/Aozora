#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0

param(
    [Parameter(Mandatory)][string]$PlayerArchive,
    [Parameter(Mandatory)][string]$Destination,
    [switch]$WithSpine
)
$ErrorActionPreference = 'Stop'
$out = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
$player = (Resolve-Path -LiteralPath $PlayerArchive).ProviderPath
if (Test-Path -LiteralPath $out) { throw "Use a new folder: $out" }
if (!(Test-Path -LiteralPath "$PSScriptRoot\.git")) { throw 'Select the reviewed Git workspace.' }
$changes = git --no-optional-locks -C $PSScriptRoot ls-files --modified --deleted --others --exclude-standard
if ($LASTEXITCODE -or $changes) { throw 'Review unstaged and untracked files before packaging.' }
$tree = git -C $PSScriptRoot write-tree
if ($LASTEXITCODE -or $tree -cnotmatch '^[a-f0-9]{40,64}$') { throw 'Cannot read the source index.' }
$pending = "$out.$([guid]::NewGuid().ToString('N')).pending"
[void][IO.Directory]::CreateDirectory($pending)
$name = if ($WithSpine) { 'Aozora-Windows-x64.zip' } else { 'Aozora-Sky-Windows-x64-Base.zip' }
$client = Join-Path $pending $name
$source = Join-Path $pending 'Aozora-source.zip'
[IO.File]::Copy($player, $client, $false)
$paths = if ($WithSpine) { '.' } else { '.', ':(exclude)Modules/SpineUnity' }
git -C $PSScriptRoot archive --format=zip --output=$source $tree -- $paths
if ($LASTEXITCODE) { throw 'Source archive failed.' }
& "$PSScriptRoot\Tests\Test-ReleaseArchives.ps1" -SourceArchive $source -PlayerArchive $client -WithSpine:$WithSpine
[string[]]$sums = foreach ($file in $client,$source) {
    (Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($file)
}
[IO.File]::WriteAllLines("$pending\SHA256SUMS.txt", $sums)
[IO.Directory]::Move($pending, $out)
$sums
