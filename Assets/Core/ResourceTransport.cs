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
using System.Net.Http.Headers;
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

        const int MaxRetries = 3;
        static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(35);
        readonly Func<HttpMessageHandler> createHandler;
        readonly Action<TimeSpan, CancellationToken> wait;

        internal ResourceTransport(string source, string proxy, Func<HttpMessageHandler> createHandler = null,
            Action<TimeSpan, CancellationToken> wait = null)
        {
            this.createHandler = createHandler ?? CreateHandler;
            this.wait = wait ?? Wait;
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

        HttpMessageHandler CreateHandler()
        {
            var handler = new HttpClientHandler
            {
                AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
                AutomaticDecompression = DecompressionMethods.None
            };
            if (!string.IsNullOrEmpty(proxy)) handler.Proxy = new WebProxy(proxy, false);
            return handler;
        }

        static void Wait(TimeSpan delay, CancellationToken cancel)
        {
            if (cancel.WaitHandle.WaitOne(delay)) cancel.ThrowIfCancellationRequested();
        }

        // Only network failures enter the backoff loop. Never retry disk or validation errors.
        sealed class Interrupted : IOException
        {
            internal readonly TimeSpan? Delay;
            internal Interrupted(string message, Exception cause = null, TimeSpan? delay = null)
                : base(message, cause) => Delay = delay;
        }

        internal void CopyTo(string pack, string version, Stream output, long limit, CancellationToken cancel, Action<long> progress,
            Action<long> lengthKnown = null, Action<int, bool> state = null)
        {
            cancel.ThrowIfCancellationRequested();
            string name = pack == null ? "resources.json" : HashValue(pack, "pack") + ".ldpack";
            if (!Online)
            {
                using var input = File.OpenRead(Under(Local(folder), name));
                lengthKnown?.Invoke(input.Length);
                Transfer(input, output, 0, limit, cancel, progress);
                return;
            }
            Uri uri = index;
            if (pack != null)
            {
                string relative = index.Host == "github.com" && index.AbsolutePath.EndsWith("/releases/latest/download/resources.json", StringComparison.Ordinal)
                    ? "../../download/resources-" + version + "/" + name : name;
                uri = new Uri(index, relative);
            }
            using var client = new HttpClient(createHandler());
            client.DefaultRequestHeaders.UserAgent.ParseAdd("LumaDeck/1");
            bool fallback = false, triedFull = false;
            int retries = 0;
            void BeginBody(long start)
            {
                fallback = false;
                if (output.Length != start)
                {
                    // An ignored Range or a catalog retry must replace, never append.
                    output.SetLength(0);
                    progress?.Invoke(0);
                    state?.Invoke(0, false);
                }
                output.Position = start;
            }

            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                long offset = pack == null || fallback ? 0 : output.Length;
                if (pack != null && offset == limit) return; // caller verifies before promotion
                Require(offset < limit, "分包缓存长度无效。");
                state?.Invoke(0, offset > 0);
                try
                {
                    if (Request(client, uri, name, pack != null, output, offset, limit, cancel, progress, lengthKnown, BeginBody))
                        return;
                    // A 416 permits one fresh GET. Retain the prefix until a valid 200 arrives.
                    Require(!triedFull, "服务器拒绝续传 " + name);
                    triedFull = fallback = true;
                }
                catch (Interrupted error)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (retries >= MaxRetries) throw;
                    var delay = TimeSpan.FromSeconds(1 << retries);
                    if (error.Delay > delay) delay = error.Delay.Value;
                    if (delay > TimeSpan.FromSeconds(30)) throw;
                    state?.Invoke(++retries, false);
                    wait(delay, cancel);
                }
            }
        }

        bool Request(HttpClient client, Uri uri, string name, bool isPack, Stream output, long offset, long limit,
            CancellationToken cancel, Action<long> progress, Action<long> lengthKnown, Action<long> beginBody)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            timeout.CancelAfter(IdleTimeout);
            try
            {
                for (int hop = 0; hop <= 5; hop++)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, uri);
                    request.Headers.AcceptEncoding.ParseAdd("identity");
                    if (offset > 0) request.Headers.Range = new RangeHeaderValue(offset, null);
                    using var response = Network(() => client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                        timeout.Token).GetAwaiter().GetResult());
                    if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                    {
                        var location = response.Headers.Location;
                        Require(location != null, "更新源未提供下载地址。");
                        Require(Uri.TryCreate(uri, location, out var next), "更新源重定向地址无效。");
                        bool github = index.Host == "github.com" && next.IsDefaultPort &&
                            (next.Host == "release-assets.githubusercontent.com" || next.Host == "objects.githubusercontent.com");
                        Require(next.Scheme == "https" && next.UserInfo.Length == 0 && (next.Authority == index.Authority || github),
                            "更新源重定向不受信任。");
                        uri = next;
                        continue;
                    }
                    int code = (int)response.StatusCode;
                    string error = "下载失败 HTTP " + code + " · " + name;
                    if (code == 416 && offset > 0) return false;
                    if (code is 408 or 429 or 500 or 502 or 503 or 504)
                    {
                        var retry = response.Headers.RetryAfter;
                        throw new Interrupted(error, delay: retry?.Delta ?? (retry?.Date - DateTimeOffset.UtcNow));
                    }
                    Require(code == 200 || (code == 206 && offset > 0), error);
                    Require(response.Content != null, "下载响应为空 " + name);
                    var headers = response.Content.Headers;
                    Require(!headers.Contains("Content-Encoding") ||
                        string.Equals(string.Join(",", headers.ContentEncoding), "identity", StringComparison.OrdinalIgnoreCase),
                        "不支持压缩传输。");
                    if (code == 206)
                    {
                        var range = headers.ContentRange;
                        Require(range != null && string.Equals(range.Unit, "bytes", StringComparison.OrdinalIgnoreCase) &&
                            range.From == offset && range.To == limit - 1 && range.Length == limit, "续传范围不符 " + name);
                    }
                    else
                    {
                        Require(!headers.Contains("Content-Range"), "完整响应不应包含分段范围。");
                        offset = 0;
                    }
                    long? length = headers.ContentLength;
                    Require((!headers.Contains("Content-Length") || length.HasValue) &&
                        (!length.HasValue || (isPack ? length == limit - offset : length <= limit)), "下载长度不符 " + name);
                    lengthKnown?.Invoke(length ?? 0);
                    using var input = Network(() => response.Content.ReadAsStreamAsync().GetAwaiter().GetResult());
                    using var stopped = timeout.Token.Register(input.Dispose);
                    timeout.Token.ThrowIfCancellationRequested();
                    beginBody(offset);
                    try
                    {
                        Transfer(input, output, offset, isPack ? limit : length ?? limit, timeout.Token, progress, timeout);
                    }
                    catch (InvalidDataException)
                    {
                        output.SetLength(offset);
                        progress?.Invoke(offset);
                        throw;
                    }
                    if ((isPack || length.HasValue) && output.Length != (isPack ? limit : length.Value))
                        throw new Interrupted("下载提前结束 " + name);
                    return true;
                }
                throw new InvalidDataException("更新源跳转过多。");
            }
            catch (Exception) when (timeout.IsCancellationRequested)
            {
                cancel.ThrowIfCancellationRequested();
                throw new Interrupted("资源请求超时，请重试。");
            }
        }

        static T Network<T>(Func<T> read)
        {
            try { return read(); }
            catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException)
            {
                for (Exception cause = e; cause != null; cause = cause.InnerException)
                    if (cause is System.Security.Authentication.AuthenticationException)
                        throw new InvalidDataException("资源服务器身份验证失败。", e);
                throw new Interrupted("资源连接中断，请重试。", e);
            }
        }

        static void Transfer(Stream input, Stream output, long received, long limit, CancellationToken token,
            Action<long> progress, CancellationTokenSource timer = null)
        {
            var buffer = new byte[64 * 1024];
            Func<int> read = () => input.Read(buffer, 0, buffer.Length);
            while (true)
            {
                token.ThrowIfCancellationRequested();
                int count = timer == null ? read() : Network(read);
                token.ThrowIfCancellationRequested();
                if (count == 0) return;
                timer?.CancelAfter(IdleTimeout);
                received += count;
                Require(received <= limit, "文件超过目录声明的大小。");
                output.Write(buffer, 0, count);
                progress?.Invoke(received);
            }
        }
    }
}
