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
    // Call on a worker thread. Both transports write into the same bounded verifier.
    internal sealed class ResourceTransport
    {
        readonly Uri index;
        readonly string folder, proxy;
        internal bool Online => index != null;

        internal ResourceTransport(string source, string proxy)
        {
            if (ReleaseFeed.Https(source, out index))
            {
                Require(ReleaseFeed.Proxy(proxy, out this.proxy), "无效的代理地址。");
                Require(string.IsNullOrEmpty(index.Fragment) && string.IsNullOrEmpty(index.Query), "目录地址不能含查询参数。");
            }
            else
            {
                Require(Path.IsPathFullyQualified(source), "请选择本地目录或 HTTPS 更新地址。");
                string path = Local(source);
                if (!Directory.Exists(path))
                {
                    Require(Path.GetFileName(path) == "resources.json", "请选择 resources.json 或其所在目录。");
                    path = Path.GetDirectoryName(path);
                }
                folder = path;
            }
        }

        internal void CopyTo(string pack, string version, Stream output, long limit, CancellationToken cancel, Action<long> progress,
            Action<long> lengthKnown = null)
        {
            string name = pack == null ? "resources.json" : HashValue(pack, "pack") + ".ldpack";
            if (!Online)
            {
                using var input = File.OpenRead(Under(Local(folder), name));
                lengthKnown?.Invoke(input.Length);
                Transfer(input, output, limit, cancel, progress);
                return;
            }
            Uri uri = index;
            if (pack != null)
            {
                string relative = index.Host == "github.com" && index.AbsolutePath.EndsWith("/releases/latest/download/resources.json", StringComparison.Ordinal)
                    ? "../../download/resources-" + version + "/" + name : name;
                uri = new Uri(index, relative);
            }
            using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false };
            if (!string.IsNullOrEmpty(proxy)) handler.Proxy = new WebProxy(proxy, false);
            using var client = new HttpClient(handler);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("LumaDeck/1");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(TimeSpan.FromSeconds(35));
            try
            {
                for (int hop = 0; hop <= 5; hop++)
                {
                    using var response = client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).GetAwaiter().GetResult();
                    if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                    {
                        var location = response.Headers.Location;
                        Require(location != null, "更新源未提供下载地址。");
                        var next = new Uri(uri, location);
                        bool github = index.Host == "github.com" && next.IsDefaultPort &&
                            (next.Host == "release-assets.githubusercontent.com" || next.Host == "objects.githubusercontent.com");
                        Require(next.Scheme == "https" && next.UserInfo.Length == 0 && (next.Authority == index.Authority || github),
                            "更新源重定向不受信任。");
                        uri = next;
                        continue;
                    }
                    Require(response.StatusCode == HttpStatusCode.OK, "下载失败 HTTP " + (int)response.StatusCode + " · " + name);
                    var length = response.Content.Headers.ContentLength;
                    Require(!length.HasValue || (length <= limit && (pack == null || length == limit)), "下载长度不符 " + name);
                    lengthKnown?.Invoke(length ?? 0);
                    using var input = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
                    using var stopped = timeout.Token.Register(input.Dispose);
                    Transfer(input, output, limit, timeout.Token, progress, timeout);
                    return;
                }
                throw new InvalidDataException("更新源跳转过多。");
            }
            catch (Exception) when (timeout.IsCancellationRequested)
            {
                cancel.ThrowIfCancellationRequested();
                throw new IOException("资源请求超时，请重试。");
            }
        }

        static void Transfer(Stream input, Stream output, long limit, CancellationToken token, Action<long> progress,
            CancellationTokenSource timer = null)
        {
            var buffer = new byte[64 * 1024];
            long received = 0;
            int count;
            while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                token.ThrowIfCancellationRequested();
                timer?.CancelAfter(TimeSpan.FromSeconds(35));
                received += count;
                Require(received <= limit, "文件超过目录声明的大小。");
                output.Write(buffer, 0, count);
                progress?.Invoke(received);
            }
            token.ThrowIfCancellationRequested();
        }
    }
}
