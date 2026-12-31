// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using LumaDeck;
using LumaDeck.Tools;
using static LumaDeck.NativeFiles;
using static NativeFixture;

// Exercise the production request, stream, verification and install paths without a network listener.
internal static class ResumeChecks
{
    const string Feed = "https://github.com/example/packs/releases/latest/download/resources.json";
    const int Cut = 17321;

    sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Check(request.Method == HttpMethod.Get && request.RequestUri.Scheme == "https" &&
                request.Headers.AcceptEncoding.ToString() == "identity", "HTTPS identity GET");
            return Task.FromResult(reply(request));
        }
    }

    sealed class Broken(byte[] prefix) : MemoryStream(prefix)
    {
        public override int Read(byte[] buffer, int offset, int count) =>
            Position == Length ? throw new IOException("simulated disconnect") : base.Read(buffer, offset, count);
    }

    static HttpResponseMessage Reply(int code, byte[] bytes = null) =>
        new((HttpStatusCode)code) { Content = new ByteArrayContent(bytes ?? []) };

    static HttpResponseMessage Redirect(string address) =>
        new(HttpStatusCode.Found) { Headers = { Location = new Uri(address) } };

    static HttpResponseMessage Drop(byte[] bytes, int cut, bool exception)
    {
        var response = Reply(200, bytes[..cut]);
        if (exception) response.Content = new StreamContent(new Broken(bytes[..cut]));
        response.Content.Headers.ContentLength = bytes.Length;
        return response;
    }

    static HttpResponseMessage Tail(byte[] bytes, int start = Cut)
    {
        var response = Reply(206, bytes[start..]);
        response.Content.Headers.ContentRange = new ContentRangeHeaderValue(start, bytes.Length - 1, bytes.Length);
        return response;
    }

    static void Cancelled(Action action)
    {
        try { action(); }
        catch (OperationCanceledException) { return; }
        throw new Exception("ignored cancellation");
    }

    internal static void Run(RSA signer)
    {
        using var source = new NativeFixture();
        using var scratch = new NativeFixture();
        source.Asset("main", "bundle", new string('X', 205007));
        source.Scene("home");
        source.Publish();
        string folder = Under(scratch.Root, "channel");
        PackBuilder.Build(Library.Open(source.Root), folder, 7, signer);
        var catalog = File.ReadAllBytes(Under(folder, "resources.json"));
        string modulus = Signing.Modulus(signer);
        string pack = Directory.GetFiles(folder, "*.ldpack").Single();
        string name = Path.GetFileName(pack);
        var data = File.ReadAllBytes(pack);
        var prefix = data[..Cut];
        string root = null, part = null, complete = null;
        var requests = new List<string>();
        var delays = new List<double>();
        var progress = new List<long>();
        LibraryCheck.Progress current = null;
        Action onWait = null;
        Func<HttpRequestMessage, HttpResponseMessage> reply = null;
        int serial = 0;

        void Reset(bool seed = true)
        {
            root = Under(scratch.Root, "target-" + ++serial);
            complete = Under(root, ".updates/" + name);
            part = complete + ".part";
            requests.Clear();
            delays.Clear();
            progress.Clear();
            current = null;
            onWait = null;
            if (!seed) return;
            Store.Create(root, ".updates/initializing", Utf8.GetBytes("LumaDeck\n"));
            File.WriteAllBytes(part, prefix);
        }

        ResourceUpdate Open()
        {
            var transport = new ResourceTransport(Feed, "", () => new Handler(request =>
            {
                if (request.RequestUri.AbsoluteUri == Feed)
                {
                    Check(request.Headers.Range == null, "catalog must not use Range");
                    return Reply(200, catalog);
                }
                if (request.RequestUri.Host == "github.com")
                    Check(request.RequestUri.AbsolutePath == "/example/packs/releases/download/resources-7/" + name,
                        "pinned release URL");
                requests.Add(request.Headers.Range?.ToString() ?? "-");
                return reply(request);
            }), (delay, token) =>
            {
                Check(current?.Retry == delays.Count + 1, "retry indicator");
                delays.Add(delay.TotalSeconds);
                onWait?.Invoke();
                token.ThrowIfCancellationRequested();
            });
            return ResourceUpdate.Read(root, transport, modulus, default);
        }

        ResourceResult Apply(ResourceUpdate plan, CancellationTokenSource stop = null) =>
            plan.Apply(plan.Items, stop?.Token ?? default, (done, total, stage) =>
            {
                if (stage != "transfer") return;
                Check(total == data.Length && done >= 0 && done <= total && current.Bytes == done, "absolute progress");
                progress.Add(done);
                if (done > 0) stop?.Cancel();
            }, sample =>
            {
                if (sample.Phase == ReadPhase.Transfer) current = sample;
            });

        void Installed(ResourceUpdate plan)
        {
            Check(Apply(plan).Installed.Single() == "Home/101" && LibraryCheck.Run(root, default).Passed,
                "verified installed library");
            Check(!File.Exists(part) && !File.Exists(complete) && progress.Last() == data.Length, "promotion and cleanup");
        }

        void Failed(ResourceUpdate plan)
        {
            var result = Apply(plan);
            Check(result.FailedPacks["Home/101"].Single() == name && result.Revision == null &&
                !File.Exists(Under(root, "library.json")) && !File.Exists(complete), "failed package published");
        }

        Reset(false);
        reply = _ => Reply(200, data);
        var initial = Open();
        long space = initial.RequiredSpace(initial.Items);
        Check(!Directory.Exists(root), "online check wrote files");
        using (var stop = new CancellationTokenSource()) Cancelled(() => Apply(initial, stop));
        int saved = (int)new FileInfo(part).Length;
        Check(saved > 0 && saved < data.Length && File.ReadAllBytes(part).SequenceEqual(data[..saved]) &&
            !File.Exists(Under(root, "library.json")) && delays.Count == 0, "durable cancellation");
        var resumed = Open(); // new transport and signed catalog, no in-memory state
        Check(resumed.Bytes(resumed.Items) == data.Length - saved &&
            resumed.RequiredSpace(resumed.Items) == space - saved, "recovered bytes and space");
        progress.Clear();
        reply = request =>
        {
            Check(current.Resuming && current.Bytes == saved, "resumed progress before first read");
            return request.RequestUri.Host == "github.com"
                ? Redirect("https://release-assets.githubusercontent.com/example?token=ephemeral") : Tail(data, saved);
        };
        Installed(resumed);
        Check(requests.SequenceEqual(["-", $"bytes={saved}-", $"bytes={saved}-"]) &&
            progress.First() == saved && progress.SequenceEqual(progress.Order()), "range retained across GitHub redirect");
        Console.WriteLine("PASS signed restart, cancellation, remaining bytes, redirect and 206 installation.");

        string range = $"bytes={Cut}-";
        foreach (bool disconnect in new[] { false, true })
        {
            Reset(false);
            reply = _ => requests.Count == 1 ? Drop(data, Cut, disconnect) : Tail(data);
            Installed(Open());
            Check(requests.SequenceEqual(["-", range]) && delays.SequenceEqual([1d]) &&
                progress.SequenceEqual(progress.Order()), "retry after EOF or read error");
        }
        Reset();
        reply = _ => requests.Count switch
        {
            1 => throw new HttpRequestException("simulated disconnect"),
            2 => new HttpResponseMessage((HttpStatusCode)429) { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(5)) } },
            3 => Reply(503),
            _ => Tail(data)
        };
        Installed(Open());
        Check(delays.SequenceEqual([1d, 5d, 4d]) && requests.Count == 4 && requests.All(x => x == range), "bounded Retry-After");
        Reset();
        reply = _ => Reply(408);
        Failed(Open());
        Check(requests.Count == 4 && delays.SequenceEqual([1d, 2d, 4d]) && File.ReadAllBytes(part).SequenceEqual(prefix),
            "preserve data on exhaustion");
        using (var stop = new CancellationTokenSource())
        {
            Reset(false);
            onWait = stop.Cancel;
            Cancelled(() => Apply(Open(), stop));
            Check(requests.Count == 1 && !File.Exists(part), "cancel backoff and remove empty file");
        }
        Reset();
        reply = _ => new HttpResponseMessage((HttpStatusCode)429)
            { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(2)) } };
        Failed(Open());
        Check(requests.Count == 1 && delays.Count == 0, "long Retry-After must not retry early");
        Reset(false);
        reply = _ => Reply(200, data);
        var localError = Open();
        var failed = localError.Apply(localError.Items, default, (n, _, _) =>
        {
            if (n > 0) throw new IOException("local failure");
        });
        Check(failed.Failed.Count == 1 && requests.Count == 1 && delays.Count == 0, "local I/O was retried");
        Console.WriteLine("PASS interrupted reads, short bodies, 408/429/503, retry budget and cancellation.");

        foreach (bool rejected in new[] { false, true })
        {
            Reset();
            reply = _ => rejected && requests.Count == 1 ? Reply(416) : Reply(200, data);
            Installed(Open());
            Check(requests.SequenceEqual(rejected ? [range, "-"] : [range]) &&
                progress[0] == Cut && progress[1] == 0, "full response reset");
        }
        Reset();
        reply = _ => Reply(416);
        Failed(Open());
        Check(requests.SequenceEqual([range, "-"]) && File.ReadAllBytes(part).SequenceEqual(prefix), "416 loop");
        Reset();
        File.WriteAllBytes(part, data);
        reply = _ => throw new Exception("should verify without GET");
        Installed(Open());
        Reset();
        File.WriteAllBytes(part, new byte[data.Length + 1]);
        reply = _ => Reply(200, data);
        Installed(Open());
        Check(requests.Single() == "-", "oversized cache");
        Reset();
        File.WriteAllBytes(part, new byte[Cut]);
        reply = _ => requests.Count == 1 ? Tail(data) : Reply(200, data);
        Installed(Open());
        Check(requests.SequenceEqual([range, "-"]), "one clean retry for damaged prefix");
        Reset();
        reply = _ => requests.Count == 1 ? Tail(new byte[data.Length]) : Reply(200, new byte[data.Length]);
        Failed(Open());
        Check(requests.SequenceEqual([range, "-"]) && !File.Exists(part), "bad SHA-256 cleanup");
        Console.WriteLine("PASS 200/416 fallback, complete or oversized partials, SHA-256 recovery and cleanup.");

        foreach (var bad in new Action<HttpContentHeaders>[]
        {
            h => h.ContentRange = null,
            h => h.ContentRange = new(Cut - 1, data.Length - 1, data.Length),
            h => h.ContentRange = new(Cut, data.Length - 2, data.Length),
            h => h.ContentRange = new(Cut, data.Length - 1, data.Length + 1),
            h => h.ContentRange.Unit = "items",
            h => h.ContentLength = data.Length,
            h => h.ContentEncoding.Add("gzip")
        })
        {
            Reset();
            reply = _ => { var response = Tail(data); bad(response.Content.Headers); return response; };
            Failed(Open());
            Check(requests.Count == 1 && File.ReadAllBytes(part).SequenceEqual(prefix), "invalid range modified cache");
        }
        foreach (var bad in new Func<HttpResponseMessage>[]
        {
            () => Reply(404), () => Reply(403), () => Redirect("http://github.com/path"),
            () => Redirect("https://example.org/path"), () => Redirect("https://user@github.com/path"),
            () => Redirect("https://objects.githubusercontent.com:8443/path")
        })
        {
            Reset();
            reply = _ => bad();
            Failed(Open());
            Check(requests.Count == 1 && File.ReadAllBytes(part).SequenceEqual(prefix), "permanent error was retried");
        }
        Reset(false);
        reply = _ => Tail(data, 0);
        Failed(Open());
        Check(requests.Count == 1 && !File.Exists(part), "unsolicited partial");
        Reset();
        reply = _ => throw new Exception("locked file triggered network");
        using (File.Open(part, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Failed(Open());
        Check(File.ReadAllBytes(part).SequenceEqual(prefix), "locked partial changed");
        Reset();
        var offline = ResourceUpdate.Read(root, folder, "", modulus, default);
        Check(offline.Bytes(offline.Items) == data.Length && offline.Apply(offline.Items, default).Installed.Count == 1 &&
            !Directory.GetFiles(Path.GetDirectoryName(part), ".incoming-*").Any(), "offline isolation");
        Console.WriteLine("PASS invalid ranges, encoding, status, untrusted redirects, locked cache and offline import.");

        Reset(false);
        int reads = 0, waits = 0;
        var feed = new ResourceTransport(Feed, "", () => new Handler(request =>
        {
            Check(request.Headers.Range == null, "catalog retry used range");
            return ++reads == 1 ? Drop(catalog, 101, true) : Reply(200, catalog);
        }), (_, _) => waits++);
        var samples = new List<LibraryCheck.Progress>();
        var retry = ResourceUpdate.Read(root, feed, modulus, default, report: samples.Add);
        Check(reads == 2 && waits == 1 && retry.Items.Count == 1 &&
            samples.Last(x => x.Phase == ReadPhase.Feed).Bytes == catalog.Length &&
            samples.Count(x => x.Phase == ReadPhase.Signature) == 1 && !Directory.Exists(root), "fresh catalog retry");
        Reject(() => ResourceUpdate.Read(root, feed, ResourceUpdate.PublicKey, default), "unsigned catalog");
        Check(reads == 3 && waits == 1 && !Directory.Exists(root), "signature failure retried");
        Reset();
        reply = _ => requests.Count switch
        {
            1 => Reply(416),
            2 => Drop(data, Cut + 1, true),
            _ => Tail(data, Cut + 1)
        };
        Installed(Open());
        Check(requests.SequenceEqual([range, "-", $"bytes={Cut + 1}-"]), "resume after fallback interruption");
        Reset();
        reply = _ =>
        {
            var response = Tail(data);
            response.Content = new ByteArrayContent([.. data[Cut..], 42]);
            response.Content.Headers.ContentLength = null;
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(Cut, data.Length - 1, data.Length);
            return response;
        };
        Failed(Open());
        Check(requests.Count == 1 && File.ReadAllBytes(part).SequenceEqual(prefix), "overrun rollback");
        Reset();
        File.WriteAllBytes(part, new byte[data.Length]);
        var damaged = Open();
        Check(damaged.Bytes(damaged.Items) == data.Length, "unverified complete data credited");
        reply = _ => Reply(200, data);
        Installed(damaged);
        Check(requests.Single() == "-", "complete corrupt partial recovery");
        Reset();
        File.WriteAllBytes(complete, new byte[data.Length]);
        var corrupt = Open();
        Check(File.Exists(complete), "check deleted corrupt cache");
        reply = _ => Reply(404);
        Failed(corrupt);
        Check(File.ReadAllBytes(part).SequenceEqual(prefix), "valid prefix lost during invalid cache cleanup");
        Console.WriteLine("PASS catalog retry and signature gate, fallback interruption, overflow and corrupt cache.");
    }

    // The original fixture has two scenes that share one of three packages.
    internal static void Shared(string channel, string root, string modulus)
    {
        var offline = ResourceUpdate.Read(root, channel, "", modulus, default);
        var pair = offline.Items.Where(i => i.Key is "Home/1" or "Home/2");
        var packs = offline.Needed(pair).Select(hash => hash + ".ldpack").ToArray();
        Check(packs.Length == 3, "shared fixture");
        var blobs = packs.ToDictionary(name => name, name => File.ReadAllBytes(Under(channel, name)));
        Store.Create(root, ".updates/initializing", Utf8.GetBytes("LumaDeck\n"));
        Store.Create(root, ".updates/" + packs[0], blobs[packs[0]]);
        var partials = packs.Skip(1).ToDictionary(name => name, name => blobs[name].Length / 2);
        foreach (var (name, offset) in partials)
            Store.Create(root, ".updates/" + name + ".part", blobs[name][..offset]);
        var calls = new HashSet<string>();
        var transport = new ResourceTransport(Feed, "", () => new Handler(request =>
        {
            string name = request.RequestUri.Segments.Last();
            if (name == "resources.json") return Reply(200, File.ReadAllBytes(Under(channel, name)));
            Check(calls.Add(name) && partials.ContainsKey(name) &&
                request.Headers.Range.ToString() == $"bytes={partials[name]}-", "duplicate or wrong range");
            return Tail(blobs[name], partials[name]);
        }));
        var plan = ResourceUpdate.Read(root, transport, modulus, default);
        var selected = plan.Items.Where(i => i.Key is "Home/1" or "Home/2");
        long total = partials.Keys.Sum(name => blobs[name].Length);
        long saved = partials.Values.Sum();
        Check(plan.Bytes(selected) == total - saved, "shared selection estimate");
        var counts = new List<long>();
        var result = plan.Apply(selected, default, (n, length, stage) =>
        {
            Check(length == total, "completed cache counted twice");
            if (stage == "transfer") counts.Add(n);
        });
        Check(calls.Count == 2 && counts.First() == saved && counts.Last() == total &&
            counts.SequenceEqual(counts.Order()) && result.Installed.Count == 2 &&
            !Directory.EnumerateFiles(Under(root, ".updates"), "*.ldpack*").Any(), "aggregate progress");
        Console.WriteLine("PASS shared package deduplication, two saved offsets, complete cache and aggregate progress.");
    }
}
