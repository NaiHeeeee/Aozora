#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param(
    [ValidatePattern('^[a-zA-Z0-9_-]+$')][string] $Name = (Get-Date -Format 'yyyyMMdd-HHmmss'),
    [string] $Archive,
    [ValidateSet('Spine','Base')][string] $Edition = 'Spine',
    [string] $Version = '0.2.0'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$test = (New-Item -ItemType Directory -Path "$root\Build\Checks\$Name").FullName
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $compiler /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /warnaserror+ /reference:System.IO.Compression.dll "/out:$test\AozoraUpdate.exe" "$root\Tools\AozoraLauncher\Update.cs"
if ($LASTEXITCODE) { throw 'Updater compilation failed.' }

# This stand-in player never opens the personal Unity profile. Its exit and restart are real processes.
@'
using System;
using System.IO;
using System.Threading;

class Fixture {
    static int Main(string[] args) {
        string runtime = AppDomain.CurrentDomain.BaseDirectory;
        string root = Path.GetFullPath(Path.Combine(runtime, "..", ".."));
        if (args.Length > 0 && args[0] == "--wait") {
            File.WriteAllText(Path.Combine(root, "running"), "");
            for (int i=0; i<1200 && !File.Exists(Path.Combine(root, "exit")); i++) Thread.Sleep(50);
            return 0;
        }
        if (File.Exists(Path.Combine(runtime, "fail-start"))) return 7;
        if (Array.IndexOf(args, "--update-rollback") >= 0) File.WriteAllText(Path.Combine(root, "restored"), "");
        File.WriteAllText(Path.Combine(root, "started"), File.ReadAllText(Path.Combine(runtime, "Aozora.version")));
        return 0;
    }
}
'@ | Set-Content -LiteralPath "$test\Fixture.cs" -Encoding utf8NoBOM
& $compiler /nologo /target:winexe /platform:x64 "/out:$test\Fixture.exe" "$test\Fixture.cs"
if ($LASTEXITCODE) { throw 'Player fixture compilation failed.' }

function New-AppFixture([string]$Dir, [string]$Number) {
    $runtime = "$Dir\Resources\Runtime"
    foreach ($part in "$runtime\Aozora_Data\Managed","$Dir\Resources\Docs","$Dir\Resources\Notices") {
        [void][IO.Directory]::CreateDirectory($part)
    }
    foreach ($file in 'LICENSE','THIRD-PARTY-LICENSES.txt','Resources\Docs\Aozora.md','Resources\Notices\THIRD-PARTY.md') {
        [IO.File]::WriteAllText("$Dir\$file",$Number)
    }
    foreach ($file in 'UnityPlayer.dll','Aozora_Data\Managed\Assembly-CSharp.dll','Aozora_Data\Managed\LumaDeck.Core.dll') {
        [IO.File]::WriteAllText("$runtime\$file",$Number)
    }
    if ($Edition -eq 'Spine') { [IO.File]::WriteAllText("$runtime\Aozora_Data\Managed\Aozora.SpineUnity.dll",$Number) }
    [IO.File]::WriteAllText("$runtime\Aozora_Data\app.info","Aozora Desktop"+[char]10+"晴窗 Aozora")
    [IO.File]::WriteAllText("$runtime\Aozora.version","Aozora Windows-x64 $Edition $Number")
    [IO.File]::WriteAllText("$Dir\Resources\Library.txt",'')
    [IO.File]::Copy("$test\Fixture.exe","$Dir\Aozora.exe")
    [IO.File]::Copy("$test\Fixture.exe","$runtime\Aozora.exe")
    [IO.File]::Copy("$test\AozoraUpdate.exe","$runtime\AozoraUpdate.exe")
}

function Test-AppSwitch([string]$Case) {
    $parent = "$test\$Case"
    $live = "$parent\晴窗 Aozora"
    $stage = Join-Path $live ('.aozora-update-'+[Guid]::NewGuid().ToString('N'))
    $zip = "$stage\package.zip"
    New-AppFixture $live '0.1.0'
    [IO.File]::WriteAllText("$live\Resources\Library.txt",'personal-library')
    [IO.File]::WriteAllText("$live\own-file.txt",'keep')
    [void][IO.Directory]::CreateDirectory($stage)
    [IO.File]::Copy("$test\AozoraUpdate.exe","$stage\AozoraUpdate.exe")
    if ($Archive) {
        [IO.File]::Copy((Resolve-Path -LiteralPath $Archive).ProviderPath, $zip)
    } else {
        $candidate = "$parent\candidate"
        New-AppFixture $candidate $Version
        if ($Case -eq 'failed-start') { [IO.File]::WriteAllText("$candidate\Resources\Runtime\fail-start","test") }
        if ($Case -eq 'wrong-edition') { [IO.File]::WriteAllText("$candidate\Resources\Runtime\Aozora.version","wrong edition") }
        [IO.Compression.ZipFile]::CreateFromDirectory($candidate, $zip)
        if ($Case -eq 'unsafe-path') {
            $file = [IO.Compression.ZipFile]::Open($zip,[IO.Compression.ZipArchiveMode]::Update)
            try { [void]$file.CreateEntry('Resources/Runtime/../../../escape.txt') } finally { $file.Dispose() }
        }
    }
    $sha = (Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant()
    if ($Case -eq 'wrong-hash') { $sha = '0' * 64 }
    $old = Start-Process -FilePath "$live\Resources\Runtime\Aozora.exe" -ArgumentList '--wait' -WorkingDirectory $live -WindowStyle Hidden -PassThru
    $lock = $null
    try {
        $deadline = [datetime]::UtcNow.AddSeconds(30)
        while (!(Test-Path -LiteralPath "$live\running")) {
            if ($old.HasExited -or [datetime]::UtcNow -gt $deadline) { throw 'No player.' }
            Start-Sleep -Milliseconds 50
        }
        $proc = Start-Process -FilePath "$stage\AozoraUpdate.exe" -ArgumentList $old.Id,$sha,$Version,$Edition -WorkingDirectory $stage -WindowStyle Hidden -PassThru
        while (!(Test-Path -LiteralPath "$stage\ready") -and !$proc.HasExited) {
            if ([datetime]::UtcNow -gt $deadline) { throw 'Preparation timed out.' }
            Start-Sleep -Milliseconds 50
        }
        if (Test-Path -LiteralPath "$stage\ready") {
            if ($Case -in 'wrong-hash','wrong-edition','unsafe-path') { throw "$Case accepted" }
            if ($Case -in 'cancel','real-package') { [IO.File]::WriteAllText("$stage\cancel",'') }
            else {
                if ($Case -eq 'locked') { $lock = [IO.File]::Open("$live\THIRD-PARTY-LICENSES.txt",'Open','Read','None') }
                [IO.File]::WriteAllText("$stage\commit",'')
                Start-Sleep -Milliseconds 200
                if ((Test-Path "$stage\previous") -or $proc.HasExited) { throw 'Update ran before player exit.' }
                [IO.File]::WriteAllText("$live\exit",'')
            }
        }
        if (!$proc.WaitForExit(15000)) { throw 'Updater timed out.' }
        $expect = if ($Case -eq 'success') { 0 } elseif ($Case -in 'cancel','real-package') { 2 } else { 1 }
        if ($proc.ExitCode -ne $expect) { throw "Unexpected updater result for $Case. Inspect $stage" }
    } finally {
        if ($lock) { $lock.Dispose() }
        if (!$old.HasExited) { [IO.File]::WriteAllText("$live\exit",'') }
        if (!$old.WaitForExit(5000)) { throw 'Player fixture did not exit.' }
    }
    $number = if ($Case -eq 'success') { $Version } else { '0.1.0' }
    if ([IO.File]::ReadAllText("$live\Resources\Runtime\Aozora.version") -cne "Aozora Windows-x64 $Edition $number" -or
        [IO.File]::ReadAllText("$live\Resources\Library.txt") -cne 'personal-library' -or
        [IO.File]::ReadAllText("$live\own-file.txt") -cne 'keep' -or (Test-Path -LiteralPath "$stage\escape.txt")) { throw "State mismatch $Case" }
    if ($Case -in 'success','locked','failed-start') {
        if ([IO.File]::ReadAllText("$live\started") -cne "Aozora Windows-x64 $Edition $number") { throw "Wrong restart $Case" }
        if ($Case -ne 'success' -and !(Test-Path "$stage\rolled-back")) { throw "Rollback failed $Case" }
        if ((Test-Path "$live\restored") -ne ($Case -ne 'success')) { throw "Rollback notice mismatch $Case" }
        if ($Case -eq 'success' -and !(Test-Path "$stage\previous\Aozora.exe")) { throw 'Previous version missing.' }
    } elseif (Test-Path "$live\started") { throw "Unexpected restart $Case" }
    "PASS $Case $Edition $number"
}

if ($Archive) { Test-AppSwitch 'real-package' }
else {
    foreach ($case in 'success','wrong-hash','wrong-edition','unsafe-path','cancel','locked','failed-start') {
        Test-AppSwitch $case
    }
}
