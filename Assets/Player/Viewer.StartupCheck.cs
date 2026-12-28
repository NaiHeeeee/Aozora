// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        IEnumerator ObserveIntro(string phase)
        {
            if (check == null || Application.productName != AppIdentity.TestName || deck.ApplyLogin != null ||
                Arg("--startup-fixture") == null || AudioListener.volume != 0)
            {
                Expect(false, "isolated silent startup fixture required");
                yield break;
            }
            Debug.Log($"PROBE_STARTUP phase={phase} size={Screen.width}x{Screen.height} remember={remember}");
            if (phase == "recovery")
            {
                Expect(deck.Reporting && !startupChecked && current == null, "recovery precedes startup media");
                deck.Folder = Path.Combine(library.Root, "catalogs", library.RevisionId, "scenes", "home", "10088", "scene.json");
                HandleAssets(Deck.Action.OpenFolder);
            }
            bool video = phase is "media" or "skip" or "restore" or "embedded" or "video" or "recovery";
            bool audio = phase is "media" or "skip" or "restore" or "audio" or "broken" or "recovery";
            Expect((intro != null) == (audio || video), "startup media selection");
            if (intro == null) yield break;

            int samples = 0;
            long last = -1;
            bool red = false, blue = false, embedded = false;
            var output = intro.Sound;
            if (phase == "media")
            {
                HandleTray(TrayMute);
                Expect(mute && intro.Muted, "tray mute before first character");
                ToggleSound();
                Expect(!mute && !intro.Muted && output.mute, "keyboard unmute, test still silent");
            }
            while (intro != null)
            {
                Expect(current == null && pending == null && output.mute && !AudioListener.pause && !pendingAutoWallpaper,
                    "startup precedes character load and automatic wallpaper");
                if (output.clip && output.isPlaying) samples = Math.Max(samples, output.timeSamples);
                if (phase == "video") Expect(!output.clip, "silent video stays silent");
                if (phase == "embedded" && intro.Movie && intro.Movie.frame > 0)
                    embedded = intro.Movie.audioTrackCount == 1 && !output.clip;
                if (intro.Movie) last = Math.Max(last, intro.Movie.frame);
                if (phase == "skip" && last >= 5 && samples > 0) intro.Skip = true;
                if (phase == "media" && ((!red && last >= 6) || (!blue && last >= 30)))
                {
                    yield return new WaitForEndOfFrame();
                    var screen = ReadFrame();
                    Expect(output.clip && output.clip.frequency == 16000 && output.clip.samples == 32000, "specified sound takes precedence");
                    bool first = !red;
                    var pixel = screen.GetPixel(first ? 304 : 976, first ? 520 : 200);
                    string tag = first ? "red" : "blue";
                    File.WriteAllBytes(Path.Combine(check, "startup-" + tag + ".png"), screen.EncodeToPNG());
                    Debug.Log($"PROBE_STARTUP_PIXEL {tag} frame={last} color={(Color32)pixel}");
                    Expect(first ? pixel.r > .7f && pixel.b < .2f : pixel.b > .7f && pixel.r < .2f, "video frame " + tag);
                    Destroy(screen);
                    if (first) red = true;
                    else blue = true;
                }
                yield return null;
            }
            yield return null;
            Debug.Log($"PROBE_STARTUP_MEDIA frame={last} samples={samples} released={!output}");
            if (phase == "embedded") Expect(embedded, "keep the embedded soundtrack");
            if (phase == "video") Debug.Log($"PROBE_SILENT_VIDEO samples={samples}");
            Expect(!output && (audio ? samples > (phase == "skip" ? 0 : 22000) : samples == 0), "sound progress and release");
            Expect(video ? (phase == "skip" ? last >= 5 && last < 36 : last >= 36) : last < 0, "movie progress");
            Expect(phase != "media" || (red && blue), "both video frames visible");
        }

        IEnumerator CheckStartup(string phase)
        {
            if (check == null || Application.productName != AppIdentity.TestName || deck.ApplyLogin != null ||
                (phase is "write" or "restore" ? preferencePhase != "startup" : remember))
            {
                Expect(false, "isolated startup test profile required");
                yield break;
            }
            Expect(current.Info.Key == "Home/10088" && startupChecked && BeginIntro(library) == null && !deck.AssetOverlay, "exactly one startup sequence");
            if (phase == "restore")
            {
                Expect(deck.LaunchAtLogin && deck.ViaRegistry && deck.CustomIntro, "three startup preferences restored");
                Expect(PlayerPrefs.GetInt("LaunchAtLogin") == 1 && PlayerPrefs.GetInt("ViaRegistry") == 1 &&
                    PlayerPrefs.GetInt("CustomIntro") == 1, "read persisted startup settings");
                Debug.Log($"PROBE_STARTUP_RESTORED login={deck.LaunchAtLogin} registry={deck.ViaRegistry} intro={deck.CustomIntro}");
                yield break;
            }
            if (phase != "flow" && phase != "write") yield break;

            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.45f);
            yield return ClickPanel(WindowAction(0));
            yield return new WaitForSecondsRealtime(.3f);
            Expect(deck.SettingsVisible, "open playback settings");
            if (!deck.SettingsVisible) yield break;
            const int video = 8, login = 9, strategy = 10;
            yield return PanelEvent(EventType.ScrollWheel, Pixel(Deck.PreferencesArea), 24);
            for (int row = video; row <= strategy; row++)
                Expect(Deck.PreferencesArea.Contains(SettingControl(row) / Deck.UiScale), "visible startup row " + row);
            if (failures != 0) yield break;

            IEnumerator Method(bool registry)
            {
                yield return ClickPanel(SettingControl(strategy));
                Expect(deck.PickerVisible(strategy), "startup method list");
                if (!deck.PickerVisible(strategy)) yield break;
                yield return ClickPanel(PickerOption(registry ? 1 : 0));
                Expect(!deck.PickerVisible(strategy) && deck.SettingsVisible, "close startup method list");
            }

            IEnumerator Languages(string group)
            {
                if (phase != "flow") yield break;
                foreach (string locale in new[] { "zh", "zh-TW", "ja", "en" })
                {
                    Expect(deck.ChangeLanguage(library, locale), "startup language " + locale);
                    Expect(deck.Strings.Locale == locale, "selected language " + locale);
                    yield return Capture(group + "-" + locale);
                    if (group == "startup")
                    {
                        yield return Method(true);
                        Expect(deck.ViaRegistry, "registry label " + locale);
                        yield return Method(false);
                        Expect(!deck.ViaRegistry && !deck.LaunchAtLogin, "scheduler label " + locale);
                    }
                }
            }
            var changes = new List<(LoginMode, LoginMode)>();
            bool reject = false;
            var delayed = new TaskCompletionSource<bool>();
            deck.ApplyLogin = (previous, next) =>
            {
                changes.Add((previous, next));
                if (previous == LoginMode.Off && next == LoginMode.Task) return delayed.Task;
                return reject ? Task.FromException(new IOException("probe only")) : Task.CompletedTask;
            };
            bool model = LoginStart.SelfTestInMemory();
            Expect(model, "current-user login model");
            Debug.Log($"PROBE_LOGIN memoryTask={model} registered=False");
            if (phase == "write")
            {
                if (deck.LaunchAtLogin) yield return ClickPanel(SettingControl(login));
                if (deck.ViaRegistry) yield return Method(false);
                changes.Clear();
            }
            Expect(!deck.LaunchAtLogin && !deck.ViaRegistry && !deck.CustomIntro, "safe startup defaults");
            yield return Languages("startup");
            yield return Method(true);
            Expect(deck.ViaRegistry && changes.Count == 0, "disabled strategy does not register");
            yield return Method(false);
            yield return ClickPanel(SettingControl(login));
            Expect(deck.LoginPending && !deck.LaunchAtLogin, "do not confirm registration before completion");
            yield return ClickPanel(SettingControl(login));
            yield return ClickPanel(SettingControl(strategy));
            Expect(!deck.PickerVisible(strategy) && changes.Count == 1 && !deck.ViaRegistry, "refuse overlapping login changes");
            Expect(!FinishLogin() && FinishLogin() && !quitAfterLogin, "repeat quit can override pending login change");
            delayed.SetResult(true);
            yield return null;
            Expect(deck.LaunchAtLogin && !deck.ViaRegistry && changes.Count == 1 &&
                changes[0] == (LoginMode.Off, LoginMode.Task), "explicit enable");
            reject = true;
            yield return Method(true);
            Expect(deck.LoginFailed && deck.LaunchAtLogin && !deck.ViaRegistry &&
                changes.Count == 2 && changes[1] == (LoginMode.Task, LoginMode.Registry), "reject failed migration");
            yield return Capture("startup-failed");
            reject = false;
            yield return Method(true);
            Expect(!deck.LoginFailed && deck.ViaRegistry && changes.Count == 3 &&
                changes[2] == (LoginMode.Task, LoginMode.Registry), "switch login without disabling");
            yield return ClickPanel(SettingControl(login));
            Expect(!deck.LaunchAtLogin && deck.ViaRegistry && changes.Count == 4 &&
                changes[3] == (LoginMode.Registry, LoginMode.Off), "remove selected entry");
            if (phase == "write") yield return ClickPanel(SettingControl(login));
            yield return ClickPanel(SettingControl(video));
            Expect(deck.CustomIntro && intro == null && current != null, "intro applies on next start");
            yield return Languages("intro");
            if (phase == "flow")
            {
                yield return ClickPanel(SettingControl(video));
                Expect(!deck.CustomIntro, "intro off");
            }
            else
            {
                Expect(changes.Count == 5 && changes[4] == (LoginMode.Off, LoginMode.Registry), "explicit registry enable");
                Expect(PlayerPrefs.GetInt("LaunchAtLogin") == 1 && PlayerPrefs.GetInt("ViaRegistry") == 1 &&
                    PlayerPrefs.GetInt("CustomIntro") == 1, "write startup settings");
            }
            Debug.Log($"PROBE_STARTUP_SETTINGS login={deck.LaunchAtLogin} registry={deck.ViaRegistry} intro={deck.CustomIntro} simulated={changes.Count}");
            yield return ClickPanel(Pixel(Deck.DismissSettings));
            Expect(!deck.SettingsVisible && !deck.Popup && !deck.LoginPending, "close startup settings");
            deck.ApplyLogin = null;
        }
    }
}
#endif
