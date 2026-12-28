#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

# Only test catalogs use these helpers. Production libraries are published by LibraryTool.

function Get-FixtureRoot([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path) -or $Path -match '^[\\/]{2}') { throw 'A local path is required.' }
    $full = [IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path))
    if ($full -notmatch '^[A-Za-z]:[\\/]' -or $full.Substring(2).Contains(':') -or
        [IO.DriveInfo]::new($full).DriveType -eq [IO.DriveType]::Network) { throw "Expected local directory: $Path" }
    $item = [IO.Path]::GetPathRoot($full)
    foreach ($part in $full.Substring($item.Length).Split('\')) {
        if (!$part) { continue }
        if ($part.EndsWith('.') -or $part.EndsWith(' ')) { throw "Invalid path: $full" }
        $item = [IO.Path]::Combine($item, $part)
        try { $attributes = [IO.File]::GetAttributes($item) }
        catch [IO.FileNotFoundException], [IO.DirectoryNotFoundException] { break }
        if ($attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Refusing link: $item" }
    }
    return [IO.Path]::TrimEndingDirectorySeparator($full)
}

function Get-FixturePath([string]$Root, [string]$Relative) {
    if ($Relative -cnotmatch '\A[A-Za-z0-9_.-]+(?:/[A-Za-z0-9_.-]+)*\z' -or $Relative.Split('/') -contains '..') {
        throw "Invalid fixture path: $Relative"
    }
    return Get-FixtureRoot ([IO.Path]::Combine($Root, $Relative))
}

function Assert-PreferencePlayer([string]$Executable, [switch]$Exclusive) {
    $path = Get-FixtureRoot $Executable
    $info = Get-FixturePath ([IO.Path]::GetDirectoryName($path)) 'Aozora_Data/app.info'
    # app.info is UTF-8 "Aozora Desktop\nAozora-PreferenceCheck" with a single LF and no BOM.
    if ([IO.Path]::GetFileName($path) -cne 'Aozora.exe' -or !(Test-Path -LiteralPath $path -PathType Leaf) -or
        !(Test-Path -LiteralPath $info -PathType Leaf) -or
        [IO.File]::ReadAllText($info) -cne ("Aozora Desktop" + [char]10 + "Aozora-PreferenceCheck")) {
        throw 'Run Build.ps1 -PreferenceTest first. Only the isolated Aozora-PreferenceCheck product is accepted.'
    }
    if ($Exclusive -and (Get-Process -Name Aozora -ErrorAction SilentlyContinue | Where-Object { $_.Path -like '*\PreferenceCheck\Aozora.exe' })) {
        throw 'Another PreferenceCheck player is active.'
    }
}

function Get-FixtureHash([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Read-FixtureBytes([string]$Root, [string]$Name, [string]$Hash) {
    $bytes = [IO.File]::ReadAllBytes((Get-FixturePath $Root $Name))
    if ((Get-FixtureHash $bytes) -cne $Hash) { throw "Bad source digest: $Name" }
    return ,$bytes
}

function ConvertTo-FixtureBytes($Data) {
    return ,([Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $Data -Compress -Depth 100 -WarningAction Stop)))
}

function Write-FixtureBytes([string]$Root, [string]$Name, [byte[]]$Bytes) {
    $path = Get-FixturePath $Root $Name
    $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
    $stream = [IO.File]::Open($path, 'CreateNew', 'Write', 'None')
    try { $stream.Write($Bytes, 0, $Bytes.Length) } finally { $stream.Dispose() }
}

function Get-FixtureObject($Asset) {
    $hash = $Asset.sha256
    if ($hash -cnotmatch '\A[0-9a-f]{64}\z' -or $Asset.bytes -lt 1) { throw 'Invalid native object.' }
    $prefix = $hash.Substring(0, 2)
    switch -CaseSensitive ($Asset.kind) {
        'bundle' { return "objects/bundles/$prefix/$hash.bundle" }
        'image'  { return "objects/images/$prefix/$hash.png" }
        'audio'  { return "objects/audio/$prefix/$hash.ogg" }
        default  { throw "Unsupported object type: $($Asset.kind)" }
    }
}

function Copy-FixtureObject([string]$Root, [string]$Target, $Asset, [string]$Suffix = '') {
    $name = Get-FixtureObject $Asset
    $dest = Get-FixturePath $Target ($name + $Suffix)
    if (![IO.File]::Exists($dest)) {
        $from = Get-FixturePath $Root $name
        $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest))
        [IO.File]::Copy($from, $dest, $false)
    }
    if ([IO.FileInfo]::new($dest).Length -ne $Asset.bytes -or
        (Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash -ne $Asset.sha256) { throw "Copy mismatch: $name" }
}

function New-MissingLibrary([string]$Source, [string]$Target) {
    New-NativeFixture -Source $Source -Target $Target -Phase Missing
}

function New-NativeFixture([string]$Source, [string]$Target, [string]$Phase, [switch]$HoldShared) {
    $ErrorActionPreference = 'Stop'
    $root = Get-FixtureRoot $Source
    if ([IO.Path]::GetFileName($root) -ieq 'library.json') { $root = [IO.Path]::GetDirectoryName($root) }
    $target = Get-FixtureRoot $Target
    if ($root -eq $target -or $target.StartsWith(($root.TrimEnd('\') + '\'), [StringComparison]::OrdinalIgnoreCase) -or
        $root.StartsWith(($target.TrimEnd('\') + '\'), [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Destination must be outside the source library.'
    }
    $header = Get-Content -Raw -LiteralPath (Get-FixturePath $root 'library.json') -Encoding utf8 | ConvertFrom-Json -AsHashtable
    if ($header.format -ne 1 -or $header.revision -cnotmatch '\A[a-z0-9][a-z0-9_-]{0,95}\z') { throw 'Expected a native library.' }
    $catalog = Get-FixturePath $root "catalogs/$($header.revision)"
    $index = ConvertFrom-Json -AsHashtable -InputObject ([Text.Encoding]::UTF8.GetString(
        (Read-FixtureBytes $catalog 'index.json' $header.indexSha256)))
    function Read-FixtureDocument([string]$Name) {
        $b = Read-FixtureBytes $catalog $Name $index.files[$Name]
        return ConvertFrom-Json -AsHashtable -InputObject ([Text.Encoding]::UTF8.GetString($b))
    }

    $series = 'Empty','Broken','Recovery','NoManifest','Incomplete','Restore','ColdMain','ColdDependency','ColdRestored',
              'EmptyVoice','DamagedVoice','SongInitial','SongRestore','SongGain','SongRename','SongDamaged','Ready','Conflict'
    $step = [Array]::IndexOf($series, $Phase)
    if ($step -lt 0 -and $Phase -cnotin 'Standalone','Missing','Preference','Truncated') { throw "Unknown phase: $Phase" }
    $revision = $Phase.ToLowerInvariant()
    $identity = "native fixture 1|$root|$target|$($header.indexSha256)"
    $entry = Get-FixturePath $target 'library.json'
    if ($step -gt 0) {
        $prior = $series[$step-1].ToLowerInvariant()
        $receipt = Get-FixturePath $target ".fixture-$prior"
        $priorHash = (Get-FileHash -LiteralPath $entry).Hash
        if ([IO.File]::ReadAllText($receipt) -cne "$identity|$priorHash") { throw "Expected own fixture $prior" }
    } elseif (Test-Path -LiteralPath $target) { throw "Choose a new destination: $target" }
    $output = Get-FixturePath $target "catalogs/$revision"
    if (Test-Path -LiteralPath $output) { throw "Revision already exists: $output" }

    $keys = switch ($Phase) {
        'Empty' { break }
        'Missing' { $first = $index.scenes[0]; "$($first.kind)/$($first.id)"; break }
        { $_ -in 'Standalone','Ready','Conflict' } { 'home/10088'; break }
        { $_ -in 'Broken','Truncated' } { 'home/10000'; break }
        { $_ -in 'Recovery','NoManifest','Preference','EmptyVoice','DamagedVoice' } { 'home/10000','home/10088'; break }
        'Incomplete' { 'home/10000','home/10001','home/10088'; break }
        default { 'home/10001','home/10088' }
    }
    $objects = Read-FixtureDocument 'assets.json'
    $music = Read-FixtureDocument 'music.json'
    $wanted = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $songs = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    if ($Phase -eq 'Preference') { foreach ($id in '1','2','3') { $null = $songs.Add($id) } }
    $documents = [ordered]@{}
    $cards = @()
    $skip = $held = $truncate = $alter = $badAudio = $null

    foreach ($key in $keys) {
        if ($key -cnotmatch '\A(home|scenario)/[1-9][0-9]*\z') { throw "Missing scene: $key" }
        $prefix = "scenes/$key/"
        $scene = Read-FixtureDocument ($prefix + 'scene.json')
        if ("$($scene.card.kind)/$($scene.card.id)" -cne $key) { throw "Bad scene key: $key" }
        if ($key -eq 'home/10000') {
            if ($Phase -in 'Broken','Recovery') { $skip = $scene.main }
            if ($Phase -eq 'Truncated') {
                $truncate = $scene.main
                if ($HoldShared) {
                    $other = Read-FixtureDocument 'scenes/home/10088/scene.json'
                    $held = $scene.dependencies | Where-Object { $_ -cin $other.dependencies } | Select-Object -First 1
                    if (!$held) { throw 'Expected a dependency shared with Home/10088.' }
                }
            }
        }
        if ($key -eq 'home/10088') {
            if ($Phase -eq 'SongInitial') { $scene.music = $null }
            if ($Phase -eq 'SongRename') { $scene.card.names.zh = 'Renamed' }
            if ($Phase -eq 'Preference') {
                # The unavailable default should fail on its main package without adding another song.
                $skip = $scene.main
                $scene.music = $null
                $scene.dependencies = $scene.additional = @()
            }
        }
        $cards += $scene.card
        $documents[$prefix + 'scene.json'] = ConvertTo-FixtureBytes $scene
        foreach ($label in @($scene.dependencies) + @($scene.additional) + @($scene.main, $scene.thumbnail)) {
            if ($label) { $null = $wanted.Add($label) }
        }
        if ($scene.music) { $null = $songs.Add($scene.music) }
        if ($Phase -eq 'Preference' -and $key -eq 'home/10088') { continue }
        foreach ($name in $index.files.Keys) {
            if (!$name.StartsWith($prefix, [StringComparison]::Ordinal) -or $name -ceq ($prefix + 'scene.json')) { continue }
            if ($name.Substring($prefix.Length) -cnotmatch '\A(dialogue|voices/(jp|gl|cn)|subtitles/(ja|ko|en|th|zh-Hant|zh-Hans))\.json\z') {
                throw "Invalid scene document: $name"
            }
            $documents[$name] = Read-FixtureBytes $catalog $name $index.files[$name]
            if ($name -clike '*/voices/*') {
                $voice = ConvertFrom-Json -AsHashtable -InputObject ([Text.Encoding]::UTF8.GetString($documents[$name]))
                foreach ($clip in $voice.clips) { if ($clip.asset) { $null = $wanted.Add($clip.asset) } }
            }
        }
    }
    $tracks = @()
    foreach ($track in $music.tracks) {
        if (!$songs.Contains($track.id)) { continue }
        if ($track.id -ceq '10023' -and $Phase -in 'SongGain','SongRename','SongDamaged') { $track.gain = 0.4 }
        $tracks += $track
        $null = $wanted.Add($track.asset)
    }
    if ($tracks.Count -ne $songs.Count) { throw 'Missing music row.' }
    switch ($Phase) {
        'Incomplete'     { $skip = 'voice-10001-cn-eimi_memoriallobby_1_1' }
        'ColdMain'       { $alter = 'bundle-e4397752f506483e99ce1924f058fb8b' }
        'ColdDependency' { $alter = 'bundle-2e61f2162d6eb09cf995ae686b5a91c2' }
        'Conflict'       { $alter = 'bundle-00e8b911db660e5eb4a8b2c45fa57a90' }
        'Preference'     { $badAudio = 'music-1' }
        'EmptyVoice'     { $badAudio = 'voice-10000-jp-aru_memoriallobby_1_1' }
        'DamagedVoice'   { $badAudio = 'voice-10000-jp-aru_memoriallobby_1_1' }
        'SongDamaged'    { $badAudio = 'music-10023' }
    }
    foreach ($id in $skip, $held, $truncate, $alter, $badAudio) {
        if ($id -and !$wanted.Contains($id)) { throw "Missing test object: $id" }
    }
    $assets = [ordered]@{}
    foreach ($id in ($wanted | Sort-Object -CaseSensitive)) {
        $obj = $assets[$id] = $objects[$id]
        $name = Get-FixtureObject $obj
        if ($Phase -eq 'Missing') { continue }
        if ($id -ceq $skip -or ($Phase -eq 'Preference' -and $id -ceq 'music-3')) {
            if (Test-Path -LiteralPath (Get-FixturePath $target $name)) { throw "Cannot omit existing object: $id" }
        } elseif ($id -ceq $held) {
            Copy-FixtureObject $root $target $obj '.held'
        } elseif ($id -ceq $truncate) {
            Copy-FixtureObject $root $target $obj '.healthy'
            $stream = [IO.File]::OpenRead((Get-FixturePath $target ($name + '.healthy')))
            try {
                $prefixBytes = [byte[]]::new(32)
                if ($stream.Length -le 32 -or $stream.Read($prefixBytes, 0, 32) -ne 32) { throw 'Short main bundle.' }
            } finally { $stream.Dispose() }
            Write-FixtureBytes $target $name $prefixBytes
        } elseif ($id -ceq $alter) {
            # Never edit an existing object. Cold cases put unchanged bytes at a one-bit variant's digest.
            # Conflict instead publishes matching bytes and digest under the already mounted internal CAB.
            $bytes = Read-FixtureBytes $root $name $obj.sha256
            $bytes[60] = $bytes[60] -bxor 1
            $obj.sha256 = Get-FixtureHash $bytes
            if ($Phase -ne 'Conflict') { $bytes[60] = $bytes[60] -bxor 1 }
            Write-FixtureBytes $target (Get-FixtureObject $obj) $bytes
        } elseif ($id -ceq $badAudio) {
            # Only the decoder test has a complete but deliberately invalid recording.
            $bytes = [Text.Encoding]::ASCII.GetBytes("Invalid audio fixture $Phase")
            $obj.sha256 = Get-FixtureHash $bytes
            $obj.bytes = $bytes.Length
            if ($Phase -eq 'EmptyVoice') { $bytes = [byte[]]::new(0) }
            if ($Phase -ne 'SongDamaged') { Write-FixtureBytes $target (Get-FixtureObject $obj) $bytes }
        } else { Copy-FixtureObject $root $target $obj }
    }

    $documents['assets.json'] = ConvertTo-FixtureBytes $assets
    $documents['music.json'] = ConvertTo-FixtureBytes ([ordered]@{ tracks = $tracks })
    $documents['artwork.json'] = ConvertTo-FixtureBytes ([ordered]@{ portraits = @(); covers = @(); schools = @() })
    $hashes = [ordered]@{}
    foreach ($name in $documents.Keys) {
        $hashes[$name] = Get-FixtureHash $documents[$name]
        if ($Phase -eq 'NoManifest' -and $name -ceq 'scenes/home/10000/scene.json') { continue }
        Write-FixtureBytes $output $name $documents[$name]
    }
    $indexBytes = ConvertTo-FixtureBytes ([ordered]@{ files = $hashes; scenes = $cards })
    Write-FixtureBytes $output 'index.json' $indexBytes
    $pointer = ConvertTo-FixtureBytes ([ordered]@{ format = 1; revision = $revision; indexSha256 = (Get-FixtureHash $indexBytes) })
    if ($step -gt 0) {
        # Atomically switch only our own test entry and keep its previous bytes for inspection.
        $next = ".next-$revision"
        Write-FixtureBytes $target $next $pointer
        $backup = Get-FixturePath $target ".previous-$prior"
        if ([IO.File]::Exists($backup) -or (Get-FileHash -LiteralPath $entry).Hash -cne $priorHash) { throw 'Fixture changed.' }
        [IO.File]::Replace((Get-FixturePath $target $next), $entry, $backup)
    } else { Write-FixtureBytes $target 'library.json' $pointer }
    $hash = (Get-FileHash -LiteralPath $entry).Hash
    Write-FixtureBytes $target ".fixture-$revision" ([Text.Encoding]::UTF8.GetBytes("$identity|$hash"))
    "Native fixture $revision scenes=$($cards.Count) objects=$($wanted.Count) at $target"
}
