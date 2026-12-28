#requires -Version 7.0
# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

param([Parameter(Mandatory)][string]$Source,
    [ValidatePattern("^[a-zA-Z0-9_-]+$")][string]$Name = (Get-Date -Format yyyyMMdd-HHmmss),
    [switch]$Preferences, [switch]$IsolatedFlow)
$ErrorActionPreference = 'Stop'
if ($IsolatedFlow -and $Preferences) { throw 'Run -IsolatedFlow separately from preference tests.' }
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root 'Build\PreferenceCheck\Aozora.exe'
$library = (Resolve-Path -LiteralPath $Source).Path
. "$PSScriptRoot\NativeFixture.ps1"
Assert-PreferencePlayer $exe
$folder = New-Item -ItemType Directory -Path "$root\Build\Checks\$Name"

. "$PSScriptRoot\WindowCheck.ps1"

function New-ManagementServer {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

public sealed class LumaManagementServer : IDisposable {
    const string ProxyTarget = "http://proxy.invalid/ping";
    static readonly Dictionary<string, string> Bodies = new Dictionary<string, string> {
        { "/ping", "ok" }, { ProxyTarget, "ok" },
        { "/github", @"[{""tag_name"":""v1.0.1"",""draft"":false,""prerelease"":false,""assets"":[{""name"":""Aozora-Windows-x64.zip"",""state"":""uploaded"",""size"":38800662,""digest"":""sha256:2222222222222222222222222222222222222222222222222222222222222222"",""browser_download_url"":""https://github.com/NaiHeeeee/Aozora/releases/download/v1.0.1/Aozora-Windows-x64.zip""}]}]" },
        { "/automatic", @"{""stable"":{""version"":""1.0.1"",""url"":""https://example.invalid/spine.zip"",""size"":38800662,""sha256"":""1111111111111111111111111111111111111111111111111111111111111111""}}" },
        { "/github-absent", "{}" },
        { "/releases.json", @"{""stable"":{""version"":""9.1.0"",""published"":""2026-01-02"",""url"":""https://example.invalid/stable""},""beta"":{""version"":""9.1.0-beta.2"",""published"":""2026-01-03"",""url"":""https://example.invalid/beta""}}" },
        { "/same", @"{""stable"":{""version"":""1.0.0""}}" },
        { "/bad", "invalid json" }, { "/empty", "{}" }, { "/fail", "unavailable" },
        { "/slow", "ok" }, { "/redirect", "" }
    };
    static readonly Regex AllowedHeader = new Regex(
        @"\A(?:(?:Proxy-)?Connection: *(?:close|keep-alive)|Content-Length: *0|" +
        @"Accept: *(?:\*/\*|application/json|text/plain)|Accept-Encoding: *(?:gzip|deflate|br)(?:, *(?:gzip|deflate|br))*)\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    readonly HashSet<string> missing = new HashSet<string>(Bodies.Keys);
    readonly TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
    readonly Task loop;
    volatile bool closing;
    public string Url { get; }

    public LumaManagementServer() {
        listener.Start();
        Url = "http://" + listener.LocalEndpoint + "/";
        loop = Task.Run(Accept);
    }

    void Accept() {
        var requests = new List<Task>();
        try {
            while (!closing) {
                var client = listener.AcceptTcpClient();
                requests.Add(Task.Run(() => Reply(client)));
            }
        }
        catch (Exception ex) when (closing && (ex is SocketException || ex is ObjectDisposedException || ex is InvalidOperationException)) { }
        finally { Task.WaitAll(requests.ToArray()); }
    }

    // Never log or echo incoming request data. Only known targets are retained.
    string Request(NetworkStream stream) {
        var buffer = new byte[8192];
        int count = 0;
        while (count < buffer.Length) {
            int n = stream.Read(buffer, count, buffer.Length - count);
            if (n == 0) break;
            count += n;
            string text = Encoding.ASCII.GetString(buffer, 0, count);
            int end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (end < 0) continue;
            if (end + 4 != count) break;
            var lines = text.Substring(0, end).Split(new[] { "\r\n" }, StringSplitOptions.None);
            var first = lines[0].Split(' ');
            if (first.Length != 3 || first[0] != "GET" || first[2] != "HTTP/1.1" || !Bodies.ContainsKey(first[1]))
                throw new InvalidDataException("Unexpected method, target or redirect follow.");
            string host = first[1] == ProxyTarget ? "proxy.invalid" : new Uri(Url).Authority;
            bool foundHost = false;
            for (int i = 1; i < lines.Length; i++) {
                if (!foundHost && lines[i].Equals("Host: " + host, StringComparison.OrdinalIgnoreCase)) foundHost = true;
                else if (!AllowedHeader.IsMatch(lines[i])) throw new InvalidDataException("Disallowed request header or host.");
            }
            if (foundHost) return first[1];
            break;
        }
        throw new InvalidDataException("Expected a bounded, bodyless HTTP request with Host.");
    }

    void Reply(TcpClient client) {
        using (client) {
            client.ReceiveTimeout = client.SendTimeout = 3000;
            var stream = client.GetStream();
            string path = Request(stream);
            lock (missing) missing.Remove(path);
            string status = path == "/fail" ? "503 Service Unavailable" : path == "/redirect" ? "302 Found" :
                path == "/github-absent" ? "404 Not Found" : "200 OK";
            string location = path == "/redirect" ? "Location: " + Url + "forbidden\r\n" : "";
            string body = Bodies[path];
            string type = path == "/releases.json" || path == "/same" || path == "/empty" ? "application/json" : "text/plain";
            var response = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\n" + location +
                "Content-Type: " + type + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n" + body);
            if (path == "/slow") Thread.Sleep(2000);
            try { stream.Write(response, 0, response.Length); }
            catch (IOException) when (path == "/slow") { } // The cancellation probe may already have closed its socket.
        }
    }

    public void Dispose() {
        closing = true;
        listener.Stop();
        loop.GetAwaiter().GetResult();
    }

    public void Verify() {
        if (missing.Count != 0) throw new Exception("Missing test requests: " + string.Join(", ", missing));
    }
}
'@
    [LumaManagementServer]::new()
}

function Test-ManagementWindow([string]$Label, [int]$Width, [int]$Height, [string]$Phase) {
    $dir = New-Item -ItemType Directory -Path "$folder\$Label"
    $log = Join-Path $dir 'player.log'
    $options = "-force-gfx-direct -force-d3d11 -screen-fullscreen 0 -screen-width $Width -screen-height $Height --check ""$dir"" --window-test yes --management-test $Phase -logFile ""$log"""
    $options += " --source ""$library"" --scene Home/10088"
    if ($Preferences) { $options += ' --preference-test management' }
    $server = $null
    try {
        if ($Phase -eq 'net') {
            $server = New-ManagementServer
            $options += " --management-url $($server.Url)"
        }
        $player = [LumaTestWindow]::new($exe, $options)
        try { $player.VerifyExit() } finally { $player.Dispose() }
    } finally { if ($server) { $server.Dispose() } }
    if ($server) { $server.Verify() }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern "^PROBE_MANAGEMENT phase=$Phase size=$($Width)x$Height(?:\s|$)")) { throw "Wrong window: $log" }
    if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_COMPLETE failures=0$')) { throw "Management failed: $log" }
    if (Select-String -LiteralPath $log -Quiet -Pattern '^(\w+Exception|PROBE_FAIL)') { throw "Player exception: $log" }
    if ($Phase -eq 'flow') {
        if (!(Select-String -LiteralPath $log -Quiet -Pattern '^PROBE_MANAGEMENT_FLOW scroll=\S+ popup=False scene=Home/10088$')) {
            throw "Management did not return to the original scene: $log"
        }
        foreach ($locale in 'zh','zh-TW','ja','en') {
            foreach ($group in 'network','about','help','about-end') {
                $image = "$dir\$group-$locale.png"
                if (!(Test-Path -LiteralPath $image -PathType Leaf) -or (Get-Item -LiteralPath $image).Length -eq 0) {
                    throw "Missing capture: $image"
                }
            }
        }
    }
    "OK - $log"
}

if ($Preferences) {
    foreach ($phase in 'write','restore','recover','restart') { Test-ManagementWindow $phase 1280 720 $phase }
} else {
    Test-ManagementWindow net 1280 720 net
    Test-ManagementWindow 720 1280 720 flow
    Test-ManagementWindow 480 854 480 flow
    Test-ManagementWindow 1080 1920 1080 flow
    Test-ManagementWindow square 720 720 flow
}
