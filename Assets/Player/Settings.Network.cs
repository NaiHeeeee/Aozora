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
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        const string ProxyControl = "settings-http-proxy";
        const string FeedControl = "settings-app-feed";
        string proxyText, feedText, customFeed;
        bool feedArgument;
        CancellationTokenSource request;
        internal bool NetworkEnabled { get; private set; }
        internal bool BetaChannel { get; private set; }
        internal string ProxyAddress { get; private set; }
#if !LUMA_PORTABLE
        internal Uri TestServer { get; private set; }
#endif
        internal Uri UpdateFeed, Connectivity;

        void InitNetwork(bool save, string feed, string local)
        {
            NetworkEnabled = save && PlayerPrefs.GetInt(nameof(NetworkEnabled)) == 1;
            BetaChannel = !save || PlayerPrefs.GetInt(nameof(BetaChannel), 1) == 1;
            bool valid = ReleaseFeed.Proxy(save ? PlayerPrefs.GetString(nameof(ProxyAddress)) : "", out string proxy);
            ProxyAddress = proxyText = proxy;
            if (!valid) NetworkEnabled = false;
            feedArgument = !isolated && !string.IsNullOrWhiteSpace(feed);
            var address = feedArgument ? feed : save ? PlayerPrefs.GetString("ApplicationUpdateSource", "") : "";
            customFeed = feedText = address;
            if (!isolated)
            {
                SelectFeed(address);
            }
#if !LUMA_PORTABLE
            else if (Uri.TryCreate(local, UriKind.Absolute, out var root) && root.Scheme == "http" &&
                root.Host == "127.0.0.1" && root.UserInfo.Length == 0 && root.AbsolutePath == "/")
            {
                TestServer = root;
                Connectivity = new Uri(root, "ping");
                UpdateFeed = new Uri(root, "releases.json");
            }
#endif
        }

        bool SelectFeed(string input)
        {
            string value = input.Trim();
            Uri uri = ReleaseFeed.Official;
            if (value.Length != 0 && (!ReleaseFeed.Https(value, out uri) || uri.Fragment != "")) return false;
            customFeed = feedText = value;
            if (!isolated)
            {
                UpdateFeed = uri;
                Connectivity = uri == ReleaseFeed.Official ? new Uri(uri, "/") : uri;
            }
            return true;
        }

        void EnableNetwork(bool enabled)
        {
            NetworkEnabled = enabled;
            if (!enabled)
            {
                notifications.Clear();
                if (resourceJob?.Online == true || plan?.Online == true) ForgetResources();
            }
            if (!remember) return;
            PlayerPrefs.SetInt(nameof(NetworkEnabled), enabled ? 1 : 0);
            if (enabled) PlayerPrefs.SetString(nameof(ProxyAddress), ProxyAddress);
        }

        bool CancelNetworkEdit()
        {
            if (settingsPage != SettingsPage.Network ||
                GUI.GetNameOfFocusedControl() is not (ProxyControl or FeedControl)) return false;
            proxyText = ProxyAddress;
            feedText = customFeed;
            GUI.FocusControl(null);
            return true;
        }

        async void CheckNetwork(bool update)
        {
            if (request != null) return;
            if (!NetworkEnabled)
            {
                Inform(Message("Offline", "联网功能已关闭"));
                return;
            }
            var uri = update ? UpdateFeed : Connectivity;
            if (uri == null)
            {
                Inform(ShortcutLabel("程序更新源无效，请在网络设置中填写 HTTPS 地址或留空。", "程式更新來源無效，請在網路設定中填寫 HTTPS 位址或留空。",
                    "Invalid app feed. Enter an HTTPS URL in Network or leave it blank.", "更新元が無効です。ネットワークで HTTPS の URL を入力するか空欄にしてください。"));
                return;
            }

            bool github = uri == ReleaseFeed.Official;
#if !LUMA_PORTABLE
            if (isolated && TestServer != null && uri.AbsolutePath.StartsWith("/github", StringComparison.Ordinal)) github = true;
#endif
            Inform(ShortcutLabel("正在检测…", "檢查中…", "Checking…", "確認中…"), Prompt.Busy);
            using var pending = request = new CancellationTokenSource();
            string error = null;
            try
            {
#if LUMA_PORTABLE
                if (isolated)
#else
                // Probes may use only their loopback server, including when it acts as a proxy.
                if (isolated && (TestServer == null ||
                    (ProxyAddress.Length > 0 && new Uri(ProxyAddress) != TestServer) ||
                    (uri.GetLeftPart(UriPartial.Authority) != TestServer.GetLeftPart(UriPartial.Authority)
                        && !(uri.AbsoluteUri == "http://proxy.invalid/ping" && ProxyAddress.Length > 0))))
#endif
                    throw new InvalidOperationException();
                using var handler = new HttpClientHandler
                {
                    AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false,
                    UseProxy = !isolated || ProxyAddress.Length != 0
                };
                if (ProxyAddress.Length != 0) handler.Proxy = new WebProxy(new Uri(ProxyAddress), false);
                using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20),
                    MaxResponseContentBufferSize = github ? 4 * 1024 * 1024 : 65536 };
                if (!isolated) client.DefaultRequestHeaders.UserAgent.ParseAdd("Aozora/1");
                var timer = System.Diagnostics.Stopwatch.StartNew();
                using var response = await client.GetAsync(uri, update ? HttpCompletionOption.ResponseContentRead :
                    HttpCompletionOption.ResponseHeadersRead, pending.Token);
                if (request != pending) return;
                if (github && response.StatusCode == HttpStatusCode.NotFound)
                    Inform(ShortcutLabel("暂时无法访问公开的程序发布仓库。\n可在「网络」中设置自定义 HTTPS 更新源。",
                        "暫時無法存取公開的程式發行倉庫。\n可在「網路」中設定自訂 HTTPS 更新來源。",
                        "The public app repository is unavailable.\nYou can set a custom HTTPS feed in Network.",
                        "公開リポジトリにアクセスできません。\nネットワーク設定で HTTPS の更新元を指定できます。"));
                else if (!response.IsSuccessStatusCode) error = "HTTP " + (int)response.StatusCode;
                else if (!update)
                    Inform(string.Format(Message("Connected", "连接成功，耗时 {0} 毫秒"), timer.ElapsedMilliseconds));
                else
                {
                    string body = await response.Content.ReadAsStringAsync();
                    if (request == pending) ShowRelease(body, github);
                }
            }
            catch (OperationCanceledException) { error = ShortcutLabel("超时", "逾時", "Timeout", "タイムアウト"); }
            catch (InvalidDataException) { error = ShortcutLabel("版本信息无效", "版本資訊無效", "Invalid release data", "更新情報が無効です"); }
            catch (Exception) { error = ShortcutLabel("请检查地址和代理设置", "請檢查網址與代理設定", "Check the address and proxy.", "接続先とプロキシを確認してください"); }
            finally
            {
                if (request == pending)
                {
                    request = null;
                    if (error != null) Inform(string.Format(update
                        ? Message("UpdateError", "更新检测失败\n{0}")
                        : Message("ConnectionError", "无法连接服务器\n{0}"), error));
                }
            }
        }

        string Edition => ScenePlayback.Available ? "Spine" : "Base";

        void ShowRelease(string json, bool github)
        {
            string channel = BetaChannel ? Setting("Beta", "测试版") : Setting("Stable", "正式版");
            string local = Application.version;
            var release = ReleaseFeed.Read(json, BetaChannel, local, Edition, github);
            if (release == null)
                Inform(string.Format(Message("NoRelease", "{0} 暂无发布记录"), channel));
            else if (release.Download == null)
                Inform(string.Format(Message("CurrentVersion", "已是最新版本 {0}"), local));
            else
            {
                download = release;
                string detail = $"{Strings.AppName}  {local} → {release.Version}  ·  {Edition}\n";
                if (release.Sha256 != null)
                    detail += $"{SizeText(release.Size)}  ·  {release.Download.Authority}\n" +
                        ShortcutLabel("校验通过后将退出、安装并重新启动。", "驗證通過後將結束、安裝並重新啟動。",
                            "After verification the app will exit, install and restart.", "検証後に終了し、インストールして再起動します。");
                else
                    detail += release.Download.Authority + "\n" + ShortcutLabel("此更新源仅提供手动下载。", "此更新來源僅提供手動下載。",
                        "This feed only provides a manual download.", "この更新元では手動ダウンロードのみ可能です。");
                Inform(detail, Prompt.Download);
            }
        }
    }
}
