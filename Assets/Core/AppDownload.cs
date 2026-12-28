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
using static LumaDeck.NativeFiles;

namespace LumaDeck
{
    public static class AppDownload
    {
        // No automatic redirects. Only the original HTTPS server or GitHub's release CDN may supply the package.
        internal static bool AllowedRedirect(Uri origin, Uri next) =>
            ReleaseFeed.Https(next.AbsoluteUri, out _) && next.Fragment == "" &&
            (next.Authority == origin.Authority || origin.Host == "github.com" && origin.IsDefaultPort &&
             next.IsDefaultPort && (next.Host == "release-assets.githubusercontent.com" || next.Host == "objects.githubusercontent.com"));

        public static void Fetch(AppRelease release, string destination, string proxy, CancellationToken cancel,
            Action<long> progress)
        {
            using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false };
            if (!string.IsNullOrEmpty(proxy)) handler.Proxy = new WebProxy(new Uri(proxy), false);
            using var client = new HttpClient(handler);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Aozora/1");
            Fetch(client, release, destination, cancel, progress);
        }

        internal static void Fetch(HttpClient client, AppRelease release, string destination, CancellationToken cancel,
            Action<long> progress)
        {
            Require(release?.Sha256 != null && release.Size > 0 && release.Download?.Scheme == "https", "Invalid package.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            var uri = release.Download;
            for (int hop = 0; hop <= 5; hop++)
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(45));
                using var response = client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).GetAwaiter().GetResult();
                int code = (int)response.StatusCode;
                if (code is 301 or 302 or 303 or 307 or 308)
                {
                    var link = response.Headers.Location;
                    if (link == null || !Uri.TryCreate(uri, link, out var next) || !AllowedRedirect(release.Download, next))
                        throw new InvalidDataException("Invalid redirect.");
                    uri = next;
                    continue;
                }
                if (response.StatusCode != HttpStatusCode.OK) throw new HttpRequestException("HTTP " + code);
                long? length = response.Content.Headers.ContentLength;
                Require(length == null || length == release.Size, "Unexpected package size.");
                using var input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                using var stopped = timeout.Token.Register(input.Dispose);
                using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                CopyVerified(input, output, release, timeout.Token, n =>
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(45));
                    progress?.Invoke(n);
                });
                return;
            }
            throw new InvalidDataException("Too many redirects.");
        }

        internal static void CopyVerified(Stream input, Stream output, AppRelease release, CancellationToken cancel,
            Action<long> progress)
        {
            var buffer = new byte[65536];
            long received = 0;
            int n;
            while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                cancel.ThrowIfCancellationRequested();
                received += n;
                Require(received <= release.Size, "Package too large.");
                output.Write(buffer, 0, n);
                progress?.Invoke(received);
            }
            cancel.ThrowIfCancellationRequested();
            Require(received == release.Size, "Incomplete package.");
            output.Position = 0;
            Require(Hash(output, cancel) == release.Sha256, "Package checksum mismatch.");
        }
    }
}
