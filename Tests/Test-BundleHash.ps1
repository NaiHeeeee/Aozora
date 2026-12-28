#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

# Use one fresh PowerShell process per player. This loads the compiled runtime method, not an editor stub.
param([Parameter(Mandatory)][string]$Player,
      [ValidatePattern('^[a-zA-Z0-9_-]+$')][string]$Name=('bundle-'+[Guid]::NewGuid().ToString('N')))
$ErrorActionPreference='Stop'
$path=(Resolve-Path -LiteralPath (Join-Path $Player 'Aozora_Data\Managed\Assembly-CSharp.dll')).ProviderPath
$assembly=[Reflection.Assembly]::LoadFrom($path)
if($assembly.Location -ne $path){throw 'Open a fresh PowerShell process for this player.'}
$mount=$assembly.GetType('LumaDeck.BundleMount',$true)
$verify=$mount.GetMethod('Verify').CreateDelegate([Func[string,ValueTuple[string,string],byte[],Threading.CancellationToken,IO.FileStream]])
$corePath=Join-Path (Split-Path $path) 'LumaDeck.Core.dll'
$core=[Reflection.Assembly]::LoadFrom($corePath)
if($core.Location -ne $corePath){throw 'Unexpected core assembly'}
$hashType=$core.GetType('LumaDeck.ContentHash',$true)
$handle=$hashType.GetNestedType('Sha256Handle','NonPublic')
$native=$handle.GetMethod('Open').Invoke($null,$null)
try {
    if(!$native -or $native.IsInvalid){ throw 'Windows SHA-256 provider unavailable' }
    "Windows SHA256 active=True"
} finally { if($native){ $native.Dispose() } }
$fromBytes=$hashType.GetMethod('Compute', [Reflection.BindingFlags]'NonPublic,Static').CreateDelegate([Func[byte[],byte[]]])
$fromStream=$hashType.GetMethod('Compute', [Reflection.BindingFlags]'Public,Static').CreateDelegate([Func[IO.Stream,byte[],Threading.CancellationToken,byte[]]])
$dir=(New-Item -ItemType Directory -Path (Join-Path (Split-Path $PSScriptRoot) "Build\Checks\$Name")).FullName
$file=Join-Path $dir 'fixture.bin'
$buffer=[byte[]]::new(128*1024)
$token=[Threading.CancellationToken]::None
function Test-ExclusiveOpen {
    try {
        $stream=[IO.File]::Open($file,'Open','ReadWrite','None')
        $stream.Dispose()
        return $true
    } catch [IO.IOException] { return $false }
}
function Assert-Rejected([Type]$expect) {
    $caught=$null
    try {
        $stream=$verify.Invoke($file,$identity,$buffer,$token)
        $stream.Dispose()
    } catch { $caught=$_.Exception.GetBaseException() }
    if($caught -isnot $expect -or !(Test-ExclusiveOpen)){ throw "Expected $expect with no residual lock, got $caught" }
}
"Assembly SHA256=$((Get-FileHash -LiteralPath $path).Hash)"
$random=[Random]::new(10088)
foreach($size in 0,1,55,56,64,127,1024,131071,131072,131073,393217,1048576){
    $bytes=[byte[]]::new($size)
    $random.NextBytes($bytes)
    [IO.File]::WriteAllBytes($file,$bytes)
    $hash=(Get-FileHash -LiteralPath $file).Hash.ToLowerInvariant()
    $stream=[IO.MemoryStream]::new($bytes)
    try {
        $dataHash=[Convert]::ToHexString($fromBytes.Invoke($bytes))
        $streamHash=[Convert]::ToHexString($fromStream.Invoke($stream,$buffer,$token))
        if($hash -ine $dataHash -or $hash -ine $streamHash){ throw "Unexpected SHA-256 for $size bytes" }
    } finally { $stream.Dispose() }
    $identity=[ValueTuple[string,string]]::new('fixture',$hash)
    if(!$size){ Assert-Rejected ([IO.FileLoadException]); "empty rejected"; continue }
    $stream=$verify.Invoke($file,$identity,$buffer,$token)
    try {
        if($stream.Position -ne $size -or (Test-ExclusiveOpen)){ throw "Unprotected stream $size" }
    } finally { $stream.Dispose() }
    if(!(Test-ExclusiveOpen)){ throw "Lock retained $size" }
    $bytes[-1]=$bytes[-1] -bxor 1
    [IO.File]::WriteAllBytes($file,$bytes)
    Assert-Rejected ([IO.FileLoadException])
    "bytes=$size digest=ok held=ok equalLengthCorruption=rejected released=ok"
}
# Only the first byte is 0. A nonzero one-byte buffer proves the abort happened after reading began.
$bytes=[byte[]]::new(4194304)
[Array]::Fill[byte]($bytes,165)
$bytes[0]=0
[IO.File]::WriteAllBytes($file,$bytes)
$identity=[ValueTuple[string,string]]::new('cancel',(Get-FileHash -LiteralPath $file).Hash)
$buffer=[byte[]]::new(1)
$stop=[Threading.CancellationTokenSource]::new()
try {
    $token=$stop.Token
    $stop.CancelAfter(50)
    Assert-Rejected ([OperationCanceledException])
    if($buffer[0] -ne 165){ throw 'No evidence of a second read' }
} finally { $stop.Dispose() }
"mid-read cancellation=ok released=ok"
