// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using LumaDeck;
using Newtonsoft.Json.Linq;

internal static class ReleaseFeedTests
{
    sealed class DownloadServer : HttpMessageHandler
    {
        public Uri Redirect;
        public byte[] Body;
        public int Requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Requests++;
            if (request.RequestUri.Host != "github.com")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Body) });
            var response = new HttpResponseMessage(HttpStatusCode.Found);
            response.Headers.Location = Redirect;
            return Task.FromResult(response);
        }
    }

    public static void Run()
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception("Release feed: " + reason);
        }
        static void Invalid(string json, bool beta = false, string local = "0.1.0")
        {
            try { ReleaseFeed.Read(json, beta, local); }
            catch (InvalidDataException) { return; }
            throw new Exception("Accepted invalid release data: " + json);
        }

        foreach (string input in new[] { null, "", " \t " })
            Check(ReleaseFeed.Proxy(input, out string empty) && empty == "", "system proxy");
        Check(ReleaseFeed.Proxy(" HTTP://LocalHost:8080/ ", out var http) && http == "http://localhost:8080", "proxy origin");
        Check(ReleaseFeed.Proxy("https://[::1]:8888", out var v6) && v6 == "https://[::1]:8888", "IPv6 proxy");
        foreach (string input in new[] { "localhost:8888", "socks://localhost", "http://localhost/path/..", "http://localhost/.",
            "https://example.invalid//", "http://localhost?", "http://localhost/#", "http://localhost:0", "http://localhost:65536",
            "http://user:pass@localhost", "https://@host", "http://local host", "http://localhost\\path" })
            Check(!ReleaseFeed.Proxy(input, out _), "invalid proxy " + input);

        const string url = "https://example.invalid/Aozora%20Test?version=1#download";
        Check(ReleaseFeed.Https(url, out var uri) && uri.AbsoluteUri == url, "HTTPS link");
        foreach (string input in new[] { null, "", "http://host", "//host", "file:///C:/app", "https:host", "https:///path",
            "https://@host", "https://user@host/x", "https://user:pass@host", "https://host:", "https://host\n", "https://host\\@bad" })
            Check(!ReleaseFeed.Https(input, out var rejected) && rejected == null, "invalid link " + input);

        const string feed = "{\"stable\":{\"version\":\"9.1.0\",\"published\":\"2026-01-02\",\"url\":\"https://example.invalid/stable\"},"
            + "\"beta\":{\"version\":\"9.1.0-beta.2\",\"published\":\"2026-01-03T09:00:00Z\",\"url\":\"https://example.invalid/beta\"}}";
        var stable = ReleaseFeed.Read(feed, false, "0.1.0");
        var beta = ReleaseFeed.Read(feed, true, "0.1.0");
        Check(stable.Version == "9.1.0" && stable.Published == "2026-01-02" && stable.Download.AbsolutePath == "/stable", "stable");
        Check(beta.Version == "9.1.0-beta.2" && beta.Published == "2026-01-03T09:00:00Z" && beta.Download.AbsolutePath == "/beta", "beta");
        const string same = "{\"stable\":{\"version\":\"0.1.0\"}}";
        Check(ReleaseFeed.Read(same, true, "0.1.0") == default, "no fallback between channels");
        var current = ReleaseFeed.Read(same, false, "0.1.0");
        Check(current.Version == "0.1.0" && current.Download == null, "current without URL");
        Check(ReleaseFeed.Read(same, false, "0.1.1").Download == null, "older without URL");
        Check(ReleaseFeed.Read(feed, true, "9.1.0-beta.10").Download == null, "numeric beta order");
        Check(ReleaseFeed.Read(feed, true, "9.1.0").Download == null, "beta precedes final");
        Check(ReleaseFeed.Read(feed, false, "9.1.0-beta.10").Download != null, "final replaces beta");
        Check(ReleaseFeed.Read(feed, false, "10.0.0").Download == null, "numeric major order");

        foreach (string json in new[] { null, "", "[]", "{", same + "{}", "{\"stable\":null}", "{\"stable\":{\"version\":1}}",
            "{\"stable\":{\"version\":\"0.1.0\",\"version\":\"0.1.0\"}}", "{\"stable\":{\"version\":\"0.1.1\"}}" })
            Invalid(json);
        foreach (string version in new[] { "1.2", "1.2.3.4", "01.2.3", "+1.0.0", "1.2.3-rc.1", "1.2.3-beta",
            "1.2.3-beta.01", "1.2.3-beta.-1", "1.2.3\n", "2147483648.0.0", "<b>1.0.0</b>" })
            Invalid(new JObject { ["beta"] = new JObject { ["version"] = version, ["url"] = url } }.ToString(), true);
        Invalid(same, local: "0.1");
        Invalid(same.Replace("0.1.0", "0.1.0-beta.1"));
        Invalid(feed.Replace("2026-01-02", "2026-02-30"));
        Invalid(feed.Replace("2026-01-02", "<b>now</b>"));
        Invalid(feed.Replace("https://", "http://"));
        Invalid(feed.Replace("https://", "https://user@"), local: "10.0.0");

        var bytes = new byte[] { 3, 8, 5 };
        string hash = NativeFiles.Hash(new MemoryStream(bytes));
        JObject GitHub(string tag, string edition, bool preview = false)
        {
            string file = $"Aozora-Sky-Windows-x64-{edition}.zip";
            return new JObject {
                ["tag_name"] = tag, ["prerelease"] = preview, ["draft"] = false, ["published_at"] = "2026-12-28T14:00:00Z",
                ["assets"] = new JArray(new JObject {
                    ["name"] = file, ["size"] = 3, ["state"] = "uploaded", ["digest"] = "sha256:" + hash,
                    ["browser_download_url"] = $"https://github.com/{ReleaseFeed.Repository}/releases/download/{tag}/{file}"
                })
            };
        }
        var draft = GitHub("v99.0.0", "Spine");
        draft["draft"] = true;
        var items = new JArray(GitHub("v0.3.0-beta.3", "Spine", true), GitHub("v2.0.0", "Base"),
            GitHub("v0.1.9", "Spine"), draft, GitHub("resources-1", "Spine"), GitHub("v0.1.10", "Spine"));
        items[2]["assets"][0]["digest"] = null; // A legacy asset must not block a newer verified release.
        AppRelease Latest(bool preview = false, string edition = "Spine") =>
            ReleaseFeed.Read(items.ToString(), preview, "0.1.0", edition, true);
        var app = Latest();
        Check(app.Version == "0.1.10" && app.Size == 3 && app.Sha256 == hash, "newest stable package for this edition");
        Check(Latest(true).Version == "0.3.0-beta.3" && Latest(false, "Base").Version == "2.0.0", "separate editions and channels");
        Check(ReleaseFeed.Read("[]", true, "0.1.0", "Spine", true) == null, "no application release");
        var standard = new JArray(GitHub("v1.0.1", "Spine")).ToString()
            .Replace("Aozora-Sky-Windows-x64-Spine.zip", "Aozora-Windows-x64.zip");
        Check(ReleaseFeed.Read(standard, false, "1.0.0", "Spine", true)?.Sha256 == hash &&
            ReleaseFeed.Read(standard, false, "1.0.0", "Base", true) == null, "website package is for playback only");
        Check(ReleaseFeed.Read(items.ToString(), false, "0.1.10", "Spine", true).Download == null, "no downgrade");
        var custom = new JObject { ["stable"] = new JObject { ["version"] = "0.2.0",
            ["packages"] = new JObject { ["Spine"] = new JObject { ["url"] = "https://example.invalid/app.zip",
                ["sha256"] = hash, ["size"] = 3 } } } };
        Check(ReleaseFeed.Read(custom.ToString(), false, "0.1.0", "Spine").Sha256 == hash &&
            ReleaseFeed.Read(custom.ToString(), false, "0.1.0", "Base") == null, "custom package selection");
        static void Bad(Action run, string reason)
        {
            try { run(); }
            catch (InvalidDataException) { return; }
            throw new Exception("Invalid update accepted: " + reason);
        }
        items.Last["assets"][0]["digest"] = "sha256:short";
        Bad(() => Latest(), "bad SHA-256");
        items.Last["assets"][0]["browser_download_url"] = "https://example.invalid/download";
        Bad(() => Latest(), "unexpected GitHub package origin");
        Check(AppDownload.AllowedRedirect(app.Download, new Uri("https://release-assets.githubusercontent.com/file")) &&
            !AppDownload.AllowedRedirect(app.Download, new Uri("https://example.invalid/file")) &&
            !AppDownload.AllowedRedirect(app.Download, new Uri("http://github.com/file")), "release redirects");
        void Verify(byte[] content)
        {
            using var input = new MemoryStream(content);
            using var output = new MemoryStream();
            AppDownload.CopyVerified(input, output, app, default, null);
        }
        Verify(bytes);
        Bad(() => Verify(new byte[] {3,8}), "truncated download");
        Bad(() => Verify(new byte[] {3,8,5,9}), "oversize download");
        Bad(() => Verify(new byte[] {3,8,6}), "damaged download");
        using var fixture = new NativeFixture();
        string target = Path.Combine(fixture.Root, "package.zip");
        var server = new DownloadServer { Body = bytes, Redirect = new Uri("https://example.invalid/file") };
        using var client = new HttpClient(server);
        Bad(() => AppDownload.Fetch(client, app, target, default, null), "foreign redirect");
        Check(server.Requests == 1 && !File.Exists(target), "untrusted host not contacted");
        server.Redirect = new Uri("https://github.com/loop");
        Bad(() => AppDownload.Fetch(client, app, target, default, null), "redirect loop");
        Check(server.Requests == 7 && !File.Exists(target), "bounded redirects");
        server.Redirect = new Uri("https://release-assets.githubusercontent.com/file");
        server.Body = new byte[4];
        Bad(() => AppDownload.Fetch(client, app, target, default, null), "Content-Length differs");
        Check(!File.Exists(target), "size mismatch checked before saving");
        server.Body = new byte[200000];
        app.Size = server.Body.Length;
        app.Sha256 = NativeFiles.Hash(new MemoryStream(server.Body));
        long received = 0;
        AppDownload.Fetch(client, app, target, default, count => {
            Check(count > received && count <= app.Size, "monotonic download");
            received = count;
        });
        Check(received == app.Size && File.ReadAllBytes(target).Length == app.Size, "redirected package saved");
        using var stopped = new CancellationTokenSource();
        try
        {
            AppDownload.Fetch(client, app, target + ".partial", stopped.Token, _ => stopped.Cancel());
            throw new Exception("Cancelled download completed");
        }
        catch (OperationCanceledException) when (stopped.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (stopped.IsCancellationRequested) { }
        Check(new FileInfo(target + ".partial").Length < app.Size, "download stopped before completion");
        Console.WriteLine("PASS GitHub and custom application feeds, release selection, package limits, redirects and SHA-256.");
    }
}
