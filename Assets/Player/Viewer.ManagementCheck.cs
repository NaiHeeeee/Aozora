// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using Prompt = LumaDeck.Deck.Prompt;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        internal string SelectedAppFeed => customFeed;
    }

    public sealed partial class Viewer
    {
        IEnumerator CheckManagement(string phase)
        {
            Debug.Log($"PROBE_MANAGEMENT phase={phase} size={Screen.width}x{Screen.height}");
            bool preferences = phase is "write" or "restore" or "recover" or "restart";
            if (check == null || AudioListener.volume != 0 || preferences != remember ||
                (preferences && (Application.productName != AppIdentity.TestName || preferencePhase != "management")) ||
                (!preferences && phase is not ("net" or "flow")))
            {
                Expect(false, "management checks require a silent, isolated player");
                yield break;
            }
            var server = deck.TestServer;
            bool networkFixture = phase == "net" ? server != null && server.Scheme == "http" && server.Host == "127.0.0.1" &&
                deck.Connectivity == new Uri(server, "ping") && deck.UpdateFeed == new Uri(server, "releases.json")
                : server == null && deck.Connectivity == null && deck.UpdateFeed == null;
            if (!networkFixture)
            {
                Expect(false, "only the explicit loopback fixture may provide endpoints");
                yield break;
            }
            var stage = current;
            current.Actor.Skip();
            if (!preferences) Expect(deck.ChangeLanguage(library, "zh"), "management test locale");
            yield return new WaitForSecondsRealtime(.5f);
            yield return ClickPanel(WindowAction(0));
            Expect(deck.SettingsVisible && deck.Popup, "open settings from the scene");
            var network = Pixel(Deck.PreferencesTab(5));
            var about = Pixel(Deck.PreferencesTab(6));
            IEnumerator Row(int index) => ClickPanel(SettingControl(index));
            IEnumerator Escape() => PanelKey(KeyCode.Escape);
            IEnumerator Answer(int side)
            {
                var prompt = deck.ManagementPrompt;
                bool pair = prompt is Prompt.Clear or Prompt.Download or Prompt.Disable;
                Expect(prompt != Prompt.None && pair == (side != 0), "management dialog actions " + prompt);
                yield return ClickPanel(Pixel(side < 0 ? Deck.DeclineButton : Deck.ConfirmButton(pair)));
            }
            IEnumerator Stable()
            {
                yield return Row(1);
                var picker = deck.PickerBounds;
                yield return ClickPanel(Pixel(new Vector2(picker.center.x, picker.y + 26)));
                Expect(!deck.BetaChannel && deck.SettingsVisible, "select stable update channel");
            }
            IEnumerator Proxy(string value, bool cancel = false, bool enter = true, int row = 2)
            {
                var center = SettingControl(row);
                var edge = Pixel(new Vector2(Deck.PreferencesInput(row).width / 2 - 6, 0));
                yield return PanelEvent(EventType.MouseDown, center - edge);
                yield return PanelEvent(EventType.MouseDrag, center + edge);
                yield return PanelEvent(EventType.MouseUp, center + edge);
                bool before = mute;
                foreach (char c in value) yield return PanelKey(c == 'm' ? KeyCode.M : KeyCode.None, c);
                if (enter) yield return PanelKey(cancel ? KeyCode.Escape : KeyCode.Return);
                Expect(before == mute, "network input does not trigger scene shortcuts");
            }
            IEnumerator Locales(string label)
            {
                foreach (string locale in new[] { "zh", "zh-TW", "en", "ja" })
                {
                    Expect(deck.ChangeLanguage(library, locale), "management language " + locale);
                    if (label == "about")
                    {
                        string app = locale is "zh" or "zh-TW" ? "晴窗 Aozora" : "Aozora";
                        string version = deck.Strings.Get("Notice", "Release", "");
                        string offline = deck.Strings.Get("Notice", "Offline", "");
                        Expect(deck.Strings.AppName == app && version.StartsWith(app + " v{0}", StringComparison.Ordinal) &&
                            offline.Contains(app), "localized product name and notices " + locale);
                    }
                    yield return Capture(label + "-" + locale);
                    if (label == "about")
                    {
                        yield return Row(1);
                        string help = deck.Strings.Get("Notice", "Help", "");
                        Expect(deck.ManagementPrompt == Prompt.Info && deck.ManagementMessage == help &&
                            help.Contains("library.json") && help.Contains("Ctrl + E") && deck.OpenedLink == null,
                            "local help without browser " + locale);
                        yield return new WaitForSecondsRealtime(.2f);
                        yield return Capture("help-" + locale);
                        yield return Answer(0);
                    }
                }
                Expect(deck.ChangeLanguage(library, "zh"), "restore locale");
            }
            IEnumerator Result(string label, Prompt prompt, string contains)
            {
                double limit = Time.realtimeSinceStartupAsDouble + 12;
                while (deck.ManagementPrompt == Prompt.Busy && Time.realtimeSinceStartupAsDouble < limit) yield return null;
                Debug.Log($"PROBE_REQUEST {label} state={deck.ManagementPrompt} body={deck.ManagementMessage}");
                Expect(deck.ManagementPrompt == prompt && deck.ManagementMessage?.Contains(contains) == true, "network response " + label);
                yield return new WaitForSecondsRealtime(.18f);
                yield return Capture("result-" + label);
            }

            const string sample = "http://127.0.0.1:8787";
            yield return ClickPanel(network);
            if (phase == "recover")
            {
                Expect(!deck.NetworkEnabled && deck.ProxyAddress == "", "invalid stored proxy disables networking");
                yield return Row(0);
                Expect(deck.NetworkEnabled, "explicitly resume with system proxy");
                PlayerPrefs.Save();
                yield break;
            }
            if (phase == "restart")
            {
                Expect(deck.NetworkEnabled && deck.ProxyAddress == "", "system proxy survives restart");
                foreach (var key in new[] { "NetworkEnabled", "BetaChannel", "ProxyAddress", "TestInstallation" }) PlayerPrefs.DeleteKey(key);
                yield break;
            }
            if (phase == "restore")
            {
                Expect(deck.NetworkEnabled && !deck.BetaChannel && deck.ProxyAddress == sample &&
                    PlayerPrefs.GetString("TestInstallation") == deck.Installation, "management preferences restored");
                PlayerPrefs.SetString("ProxyAddress", "file://bad");
                PlayerPrefs.Save();
                yield break;
            }
            if (phase == "write")
            {
                yield return Row(0);
                yield return Stable();
                yield return Proxy(sample);
                Expect(deck.NetworkEnabled && !deck.BetaChannel && deck.ProxyAddress == sample, "set network preferences");
                PlayerPrefs.SetString("TestInstallation", deck.Installation);
                PlayerPrefs.Save();
                yield break;
            }

            Expect(!deck.NetworkEnabled && deck.BetaChannel && deck.ProxyAddress == "", "network defaults");
            if (phase == "flow")
            {
                yield return Locales("network");
                yield return Row(3);
                yield return Result("offline", Prompt.Info, "关闭");
                yield return Row(0);
                Expect(!deck.NetworkEnabled && deck.ManagementPrompt == Prompt.Info, "modal consumes background input");
                yield return Answer(0);
                yield return Row(0);
                yield return Stable();
                Expect(deck.NetworkEnabled && !deck.BetaChannel, "enable and select stable");
                yield return Proxy("file://bad");
                yield return Result("invalid", Prompt.Info, "HTTP");
                yield return Escape();
                Expect(deck.ProxyAddress == "" && deck.SettingsVisible, "invalid proxy not saved");
                yield return Proxy("file://bad", enter:false);
                yield return Row(0);
                Expect(deck.ManagementPrompt == Prompt.Info && deck.NetworkEnabled && deck.ProxyAddress == "",
                    "invalid proxy suppresses the next command");
                yield return Escape();
                yield return Proxy(sample, enter:false);
                yield return Stable();
                Expect(deck.ProxyAddress == sample, "selecting a channel commits the draft proxy");
                yield return Proxy(" ", enter:false);
                yield return PanelKey(KeyCode.Tab);
                Expect(deck.ProxyAddress == "" && deck.SettingsVisible, "tab commits a proxy draft");
                yield return Proxy(sample);
                yield return Proxy("temp", true);
                Expect(deck.SettingsVisible && deck.ProxyAddress == sample, "escape cancels proxy input");
                yield return Row(0);
                yield return Result("confirm", Prompt.Disable, "更新");
                yield return Answer(-1);
                Expect(deck.NetworkEnabled, "cancel network disable");
                yield return Row(0);
                yield return Answer(1);
                Expect(!deck.NetworkEnabled, "confirm network disable");
                yield return ClickPanel(about);
                yield return Locales("about");
                yield return Row(0);
                yield return Result("offline-update", Prompt.Info, "关闭");
                yield return ClickPanel(Pixel(Deck.NoticeClose));
                Expect(deck.ManagementPrompt == Prompt.None && deck.SettingsVisible, "close notice, keep settings");
                foreach (bool folder in new[] { false, true })
                {
                    var button = Deck.LogButton(folder).center + Deck.PreferencesArea.position - Vector2.up * deck.PanelOffset;
                    yield return ClickPanel(Pixel(button));
                    string target = folder ? check : Path.Combine(check, "player.log");
                    Expect(string.Equals(deck.OpenedLink, Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase) &&
                        deck.ManagementPrompt == Prompt.None, "redirected player log target " + target);
                }
                string scratch = deck.TemporaryFolder;
                string expected = Path.GetFullPath(Path.Combine(check, "Temp Files", "Aozora"));
                if (!string.Equals(Path.GetFullPath(scratch), expected, StringComparison.OrdinalIgnoreCase) ||
                    Directory.Exists(scratch) || File.Exists(scratch))
                {
                    Expect(false, "cleanup fixture needs a new scratch directory inside this run");
                    yield break;
                }
                for (var directory = new DirectoryInfo(scratch); directory != null; directory = directory.Parent)
                    if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        Expect(false, "cleanup fixture must not traverse links");
                        yield break;
                    }
                Directory.CreateDirectory(scratch);
                string file = Path.Combine(scratch, Guid.NewGuid().ToString("N") + ".tmp");
                string other = Path.Combine(scratch, "keep.tmp");
                string nested = Path.Combine(Directory.CreateDirectory(Path.Combine(scratch, "child")).FullName, Path.GetFileName(file));
                foreach (var path in new[] { file, other, nested }) File.WriteAllText(path, "fixture");
                yield return Row(3);
                yield return Answer(-1);
                Expect(File.Exists(file), "cancel cleanup");
                string locked = Path.Combine(scratch, Guid.NewGuid().ToString("N") + ".tmp");
                using (File.Open(locked, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    yield return Row(3);
                    yield return Answer(1);
                    Expect(File.Exists(locked) && !File.Exists(file), "skip locked file and continue cleanup");
                    yield return Result("locked", Prompt.Info, "部分");
                    yield return Answer(0);
                }
                yield return Row(3);
                yield return Answer(1);
                Expect(!File.Exists(locked) && !File.Exists(file) && File.Exists(other) && File.Exists(nested), "only own temporary file removed");
                yield return Result("cleaned", Prompt.Info, "1");
                yield return Answer(0);
                yield return Row(3);
                yield return Answer(1);
                Expect(deck.ManagementPrompt == Prompt.Info && deck.ManagementMessage?.Contains("0") == true, "repeat cleanup");
                yield return Escape();
                yield return PanelEvent(EventType.ScrollWheel, Pixel(Deck.PreferencesArea), 6);
                var last = Deck.PreferencesRow(7);
                float limit = Mathf.Max(0, last.yMax - Deck.PreferencesArea.height);
                Expect(Mathf.Abs(deck.ManagementScroll - limit) < .1f && last.yMin >= deck.ManagementScroll &&
                    last.yMax - deck.ManagementScroll <= Deck.PreferencesArea.height + .1f &&
                    Deck.PreferencesRow(5).yMin >= deck.ManagementScroll && Guid.TryParseExact(deck.Installation, "N", out _),
                    "licenses and local ID fit the end of About");
                yield return Locales("about-end");
                yield return Escape();
                Expect(!deck.SettingsVisible && !deck.MenuVisible && !deck.Popup && current == stage,
                    "escape returns from settings to the same scene");
                Debug.Log($"PROBE_MANAGEMENT_FLOW scroll={deck.ManagementScroll} popup={deck.Popup} scene={current.Info.Key}");
                yield break;
            }

            Expect(phase == "net" && server != null && server.IsLoopback, "loopback only");
            yield return Row(0);
            yield return Row(3);
            yield return Result("ping", Prompt.Info, "毫秒");
            yield return Answer(0);
            yield return Proxy(server.AbsoluteUri, enter:false);
            yield return Stable();
            bool loopbackProxy = deck.ProxyAddress == server.GetLeftPart(UriPartial.Authority);
            Expect(loopbackProxy, "local HTTP proxy");
            if (!loopbackProxy) yield break;
            deck.Connectivity = new Uri("http://proxy.invalid/ping");
            yield return Row(3);
            yield return Result("proxy", Prompt.Info, "毫秒");
            Debug.Log($"PROBE_PROXY_COMMIT local={loopbackProxy} beta={deck.BetaChannel}");
            yield return Answer(0);
            yield return Proxy(" ", enter:false);
            yield return Row(1);
            yield return ClickPanel(PickerOption(1));
            Expect(deck.ProxyAddress == "" && deck.BetaChannel, "restore system proxy and beta channel");
            yield return Proxy("http://fake",row:4);
            yield return Result("invalid-source", Prompt.Info, "HTTPS");
            yield return Answer(0);
            yield return Proxy("https://example.org/app",row:4);
            Expect(deck.SelectedAppFeed == "https://example.org/app", "HTTPS application feed");
            yield return Capture("app-feed");
            yield return Proxy(" ",row:4);
            Expect(deck.SelectedAppFeed == "", "restore the built-in feed");
            deck.Connectivity = new Uri(server, "slow");
            yield return Row(3);
            yield return new WaitForSecondsRealtime(.25f);
            Expect(deck.ManagementPrompt == Prompt.Busy, "request pending");
            yield return Escape();
            Expect(deck.ManagementPrompt == Prompt.None && deck.SettingsVisible, "cancel pending check");
            yield return ClickPanel(about);
            yield return Row(0);
            yield return Result("beta", Prompt.Download, "9.1.0-beta.2");
            yield return Answer(-1);
            Expect(deck.OpenedLink == null, "decline download");
            yield return ClickPanel(network);
            yield return Stable();
            yield return ClickPanel(about);
            yield return Row(0);
            yield return Result("stable", Prompt.Download, "9.1.0");
            yield return Answer(1);
            Expect(deck.OpenedLink == "https://example.invalid/stable", "explicitly confirm download link");
            foreach (string source in new[] { "github", "automatic" })
            {
                deck.UpdateFeed = new Uri(server, source);
                yield return Row(0);
                yield return Result(source, Prompt.Download, "重新启动");
                Expect(deck.ManagementMessage.Contains("1.0.1") && deck.ManagementMessage.Contains("Spine"),
                    "verified update includes version and edition");
                yield return Answer(-1);
                Expect(deck.OpenedLink == "https://example.invalid/stable", "decline verified application update");
            }
            deck.UpdateFeed = new Uri(server, "github-absent");
            yield return Row(0);
            yield return Result("unavailable",Prompt.Info,"公开");
            yield return Escape();
            foreach (var item in new[] { ("same", "最新"), ("empty", "暂无"), ("bad", "无效"), ("fail", "503"), ("redirect", "302") })
            {
                deck.UpdateFeed = new Uri(server, item.Item1);
                yield return Row(0);
                yield return Result(item.Item1, Prompt.Info, item.Item2);
                yield return Escape();
            }
            deck.UpdateFeed = null;
            yield return Row(0);
            yield return Result("no-source", Prompt.Info, "无效");
            yield return new WaitForSecondsRealtime(2.1f);
            Expect(deck.ManagementMessage?.Contains("无效") == true, "cancelled response cannot replace current dialog");
        }
    }
}
#endif
