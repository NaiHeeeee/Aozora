#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param([Parameter(Mandatory)][string]$Renderer, [string]$Output = "$PSScriptRoot\..\..\Build\Brand")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$null = [IO.Directory]::CreateDirectory($Output)
$frames = [ordered]@{}
foreach ($size in 16,20,24,32,40,48,64,128,256,512,1024) {
    $name = if ($size -le 32) { 'Aozora-small.svg' } else { 'Aozora.svg' }
    $side = [Math]::Min(2048, $size * 6)
    $svg = ([regex]'width="\d+" height="\d+"').Replace((Get-Content "$PSScriptRoot\$name" -Raw), "width=""$side"" height=""$side""", 1)
    $proc = [Diagnostics.Process]::new()
    $proc.StartInfo = [Diagnostics.ProcessStartInfo]::new((Resolve-Path -LiteralPath $Renderer).Path, "$side $side")
    $proc.StartInfo.UseShellExecute = $false
    $proc.StartInfo.CreateNoWindow = $true
    $proc.StartInfo.RedirectStandardInput = $proc.StartInfo.RedirectStandardOutput = $true
    $proc.StartInfo.StandardInputEncoding = [Text.UTF8Encoding]::new($false)
    $null = $proc.Start()
    $proc.StandardInput.Write($svg)
    $proc.StandardInput.Close()
    $raw = [IO.MemoryStream]::new()
    $proc.StandardOutput.BaseStream.CopyTo($raw)
    $proc.WaitForExit()
    if ($proc.ExitCode -or $raw.Length -ne $side * $side * 4) { throw "Raster failed at $size" }
    $proc.Dispose()

    $format = [Drawing.Imaging.PixelFormat]::Format32bppPArgb
    $src = [Drawing.Bitmap]::new($side, $side, $format)
    $data = $src.LockBits([Drawing.Rectangle]::new(0,0,$side,$side), [Drawing.Imaging.ImageLockMode]::WriteOnly, $format)
    [Runtime.InteropServices.Marshal]::Copy($raw.GetBuffer(), 0, $data.Scan0, [int]$raw.Length)
    $src.UnlockBits($data)
    $raw.Dispose()
    $bitmap = [Drawing.Bitmap]::new($size, $size)
    $g = [Drawing.Graphics]::FromImage($bitmap)
    $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [Drawing.Drawing2D.PixelOffsetMode]::Half
    $g.DrawImage($src, 0, 0, $size, $size)
    $g.Dispose()
    $src.Dispose()
    if ($bitmap.GetPixel(0,0).A -or $bitmap.GetPixel($size/2,$size/2).A -ne 255) { throw "Bad alpha at $size" }
    $png = "$Output\Aozora-$size.png"
    $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    if ($size -le 256) { $frames.Add($size, [IO.File]::ReadAllBytes($png)) }
}

# ICO entries with full alpha. A zero size denotes 256 pixels.
$file = [IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\Aozora.ico"))
try {
    $file.Write([uint16]0)
    $file.Write([uint16]1)
    $file.Write([uint16]$frames.Count)
    $offset = 6 + 16 * $frames.Count
    foreach ($frame in $frames.GetEnumerator()) {
        $file.Write([byte]($frame.Key % 256))
        $file.Write([byte]($frame.Key % 256))
        $file.Write([uint16]0)
        $file.Write([uint16]1)
        $file.Write([uint16]32)
        $file.Write([int]$frame.Value.Length)
        $file.Write([int]$offset)
        $offset += $frame.Value.Length
    }
    foreach ($bytes in $frames.Values) { $file.Write($bytes) }
} finally { $file.Dispose() }
Copy-Item "$Output\Aozora-1024.png" "$PSScriptRoot\..\..\Assets\Resources\Aozora.png" -Force
Copy-Item "$PSScriptRoot\Aozora.ico","$PSScriptRoot\Aozora*.svg" $Output -Force
