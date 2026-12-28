// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        internal bool GraphicsPageVisible => settings && settingsPage == SettingsPage.Graphic;
        internal bool SizeListVisible => GraphicsPageVisible && PickerVisible(2);
        internal bool PickerVisible(int row) => popupItems != null && popupRow == row;
        internal float PickerOffset => popupScroll;
        internal bool CurrentSizeOnlyOnce => SizeListVisible && popupItems.Length == Sizes.Length &&
            popupIndex == System.Array.IndexOf(Sizes,new Vector2Int(Screen.width,Screen.height));
    }

    public sealed partial class Viewer
    {
        Vector2 PickerOption(int item)
        {
            var box = deck.PickerBounds;
            return Pixel(new Vector2(box.center.x, box.y + 26 + item * 39 - deck.PickerOffset));
        }

        IEnumerator CheckGraphics(string phase)
        {
            if (Application.productName != AppIdentity.TestName || check == null ||
                !(phase is "flow" or "write" or "restore" or "invalid") || remember != (phase != "flow"))
            {
                Expect(false, "isolated graphics test product and phase required");
                yield break;
            }

            // Only the isolated persistence run crosses process boundaries.
            const string backup = "GraphicsCheck.Before";
            var keys = new[] { "WindowWidth", "WindowHeight", "Optimize", "PartialCover", "CoverDelay", "CoverRate", "CoverMute", "AntiAliasing" };
            if (phase == "write")
            {
                if (!PlayerPrefs.HasKey(backup))
                    PlayerPrefs.SetString(backup, string.Join("|", System.Array.ConvertAll(keys,
                        k => PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k).ToString() : "")));
            }
            else if (remember && !PlayerPrefs.HasKey(backup))
            {
                Expect(false, "graphics restore requires a preceding write check");
                yield break;
            }
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.4f);
            var camera = lens.GetUniversalAdditionalCameraData();
            bool SmaaActive(float scale) => camera.renderPostProcessing && camera.antialiasing == AntialiasingMode.SubpixelMorphologicalAntiAliasing &&
                camera.antialiasingQuality == AntialiasingQuality.High && UniversalRenderPipeline.asset.renderScale == scale;
            Debug.Log($"PROBE_GRAPHICS phase={phase} size={Screen.width}x{Screen.height} index={deck.SizeIndex} optimize={deck.Optimize} partial={deck.PartialCover} delay={deck.CoverDelay} fps={deck.CoverRate}");
            if (phase == "restore")
            {
                Expect(deck.AntiAliasing == SceneAA.Enhanced && SmaaActive(2), "saved enhanced anti-aliasing restored");
                PlayerPrefs.SetInt("AntiAliasing", -1);
                Expect(deck.SizeIndex == 1 && Screen.width == 1600 && Screen.height == 900 &&
                    !deck.Optimize && deck.PartialCover && deck.CoverDelay == 3 && deck.CoverRate == 10 && deck.CoverMute == 1, "saved graphics restored");
                PlayerPrefs.SetInt("WindowWidth", -1);
                PlayerPrefs.SetInt("CoverDelay", -3);
                PlayerPrefs.SetInt("CoverRate", 11);
                PlayerPrefs.SetInt("Optimize", 9);
                PlayerPrefs.SetInt("PartialCover", 7);
                PlayerPrefs.SetInt("CoverMute", -1);
                yield break;
            }
            if (phase == "invalid")
            {
                Expect(deck.AntiAliasing == SceneAA.Smaa && SmaaActive(1), "invalid anti-aliasing falls back to SMAA");
                Expect(deck.SizeIndex == -1 && deck.Optimize && !deck.PartialCover && deck.CoverDelay == 2 && deck.CoverRate == 5 && deck.CoverMute == 0,
                    "invalid graphics fall back");
                var before = PlayerPrefs.GetString(backup).Split('|');
                if (before.Length != keys.Length || !System.Array.TrueForAll(before, s => s.Length == 0 || int.TryParse(s, out _)))
                {
                    Expect(false, "graphics test backup damaged");
                    yield break;
                }
                for (int i = 0; i < keys.Length; i++)
                    if (before[i].Length == 0) PlayerPrefs.DeleteKey(keys[i]);
                    else PlayerPrefs.SetInt(keys[i], int.Parse(before[i]));
                PlayerPrefs.DeleteKey(backup);
                yield break;
            }

            IEnumerator Choose(int row, int item)
            {
                yield return ClickPanel(SettingControl(row));
                Expect(deck.PickerVisible(row), "open settings picker " + row);
                yield return ClickPanel(PickerOption(item));
                Expect(!deck.PickerVisible(row), "close settings picker " + row);
            }
            IEnumerator Edit(int row, string value, bool enter = true)
            {
                var center = SettingControl(row);
                var half = Pixel(Vector2.right * (Deck.PreferencesInput(row).width / 2 - 4));
                yield return PanelEvent(EventType.MouseDown, center - half);
                yield return PanelEvent(EventType.MouseDrag, center + half);
                yield return PanelEvent(EventType.MouseUp, center + half);
                foreach (var ch in value) yield return PanelKey(KeyCode.None, ch);
                if (enter) yield return PanelKey(KeyCode.Return);
                Debug.Log($"PROBE_GRAPHICS_INPUT y={center.y} input={value} limit={deck.FrameRateLimit} delay={deck.CoverDelay} fps={deck.CoverRate}");
            }
            float EndOfPage(int last) => Mathf.Max(0, Deck.PreferencesRow(last).yMax - Deck.PreferencesArea.height);

            yield return ClickPanel(WindowAction(0));
            yield return new WaitForSecondsRealtime(.4f);
            yield return ClickPanel(Pixel(Deck.PreferencesTab(2)));
            Expect(deck.GraphicsPageVisible, "open graphics settings");
            if (phase == "flow") Expect(deck.AntiAliasing == SceneAA.Smaa && SmaaActive(1), "SMAA default");
            yield return Choose(3, 2);
            Expect(deck.AntiAliasing == SceneAA.Enhanced && SmaaActive(2), "SMAA at double resolution");
            yield return Choose(3, 0);
            Expect(deck.AntiAliasing == SceneAA.Off && camera.antialiasing == AntialiasingMode.None && UniversalRenderPipeline.asset.renderScale == 1 &&
                camera.renderPostProcessing == current.Actor.PostProcessing, "disable SMAA without changing scene effects");
            yield return Choose(3, 1);
            Expect(deck.AntiAliasing == SceneAA.Smaa && SmaaActive(1), "restore native SMAA");
            yield return Choose(3, 2);
            var page = Pixel(Deck.PreferencesArea);
            var size = SettingControl(2);
            if (phase == "flow")
            {
                foreach (var code in new[] { "zh", "zh-TW", "ja", "en" })
                {
                    Expect(deck.ChangeLanguage(library, code), "graphics language " + code);
                    yield return Capture("graphics-top-" + code);
                    foreach (int mode in new[] { 2, 0, 1 })
                    {
                        yield return Choose(0, mode);
                        Expect(deck.FrameRateMode == mode && deck.FrameRateLimit == 60, "frame rate label " + code + " " + mode);
                    }
                    yield return PanelEvent(EventType.ScrollWheel, page, 40);
                    Expect(Mathf.Abs(deck.PanelOffset - EndOfPage(8)) < .1f, "graphic page extent");
                    yield return Capture("graphics-bottom-" + code);
                    yield return PanelEvent(EventType.ScrollWheel, page, -40);
                    Expect(deck.PanelOffset == 0, "return to top of graphics");
                }
                yield return ClickPanel(size);
                Expect(deck.SizeListVisible, "open window sizes");
                yield return Capture("sizes-first");
                var box = deck.PickerBounds;
                yield return ClickPanel(Pixel(new Vector2(box.center.x, box.yMax - 4)));
                Expect(deck.SizeIndex == -1 && !deck.SizeListVisible, "list padding cannot apply a size");
                yield return ClickPanel(size);
                yield return PanelEvent(EventType.ScrollWheel, Pixel(deck.PickerBounds), 10);
                Expect(deck.SizeListVisible && deck.PickerOffset > 0 && deck.PanelOffset == 0, "wheel contained in size list");
                yield return Capture("sizes-last");
                yield return PanelKey(KeyCode.Escape);
                Expect(!deck.SizeListVisible && deck.GraphicsPageVisible, "escape size menu");
                yield return ClickPanel(size);
                yield return ClickPanel(Pixel(Deck.PreferencesTab(1)));
                Expect(!deck.SizeListVisible && deck.GraphicsPageVisible && !deck.AudioSettingsVisible, "outside press stays in graphics");
                yield return Edit(1, "75", false);
                yield return Choose(0, 1);
                Expect(deck.FrameRateLimit == 75 && Application.targetFrameRate == 75, "ordinary rate field");
                yield return Edit(1, "0");
                Expect(deck.FrameRateLimit == 75, "reject zero normal FPS");
            }
            yield return PanelEvent(EventType.ScrollWheel, page, 40);
            yield return Choose(5, 1);
            Expect(deck.PartialCover, "partial mode");
            yield return Edit(6, "3");
            if (phase == "flow")
            {
                yield return Edit(7, "100");
                Expect(deck.CoverRate == 5, "reject oversized rate without truncation");
            }
            yield return Edit(7, "10");
            Expect(deck.CoverDelay == 3 && deck.CoverRate == 10, "delay and locked rate");
            yield return Edit(7, "11");
            yield return Edit(7, "0");
            Expect(deck.CoverRate == 10, "reject out of range rates");
            if (phase == "write" && !deck.Optimize) yield return ClickPanel(SettingControl(4));
            Expect(deck.Optimize, "optimization enabled before disabling");
            yield return ClickPanel(SettingControl(4));
            Expect(!deck.Optimize && !deck.LimitedByCover, "disable optimization");
            yield return PanelEvent(EventType.ScrollWheel, page, -40);
            yield return Choose(2, 1);
            double until = Time.realtimeSinceStartupAsDouble + 3;
            while ((Screen.width != 1600 || Screen.height != 900) && Time.realtimeSinceStartupAsDouble < until)
                yield return null;
            yield return new WaitForEndOfFrame();
            Debug.Log($"PROBE_RESIZED size={Screen.width}x{Screen.height} index={deck.SizeIndex} delay={deck.CoverDelay} fps={deck.CoverRate}");
            Expect(deck.SizeIndex == 1 && Screen.width == 1600 && Screen.height == 900, "chosen window size applied");
            Expect(deck.AntiAliasing == SceneAA.Enhanced && SmaaActive(2), "enhanced anti-aliasing survives resize");
            if (phase == "flow")
            {
                yield return Capture("resized");
                yield return ClickPanel(SettingControl(2));
                Expect(deck.CurrentSizeOnlyOnce, "preset appears once and actual size is selected");
                yield return ClickPanel(PickerOption(1));
                Screen.SetResolution(1440,900,FullScreenMode.Windowed);
                until = Time.realtimeSinceStartupAsDouble + 3;
                while (Screen.width != 1440 && Time.realtimeSinceStartupAsDouble < until) yield return null;
                Expect(Screen.width == 1440 && deck.SizeIndex == 1, "manual preset has not yet been chosen");
                yield return Choose(2,0);
                Expect(deck.SizeIndex == 0 && Screen.width == 1440, "save current preset without resizing again");
                yield return Choose(2,1);
                until = Time.realtimeSinceStartupAsDouble + 3;
                while (Screen.width != 1600 && Time.realtimeSinceStartupAsDouble < until) yield return null;
                Screen.SetResolution(1280,720,FullScreenMode.Windowed);
                until = Time.realtimeSinceStartupAsDouble + 3;
                while (Screen.width != 1280 && Time.realtimeSinceStartupAsDouble < until) yield return null;
                yield return ClickPanel(SettingControl(2));
                Expect(deck.CurrentSizeOnlyOnce && Screen.width == 1280, "manual size clears any stale preset selection");
                yield return ClickPanel(PickerOption(1));
                until = Time.realtimeSinceStartupAsDouble + 3;
                while (Screen.width != 1600 && Time.realtimeSinceStartupAsDouble < until) yield return null;
                Expect(Screen.width == 1600 && Screen.height == 900, "restore same preset after manual resizing");
                Debug.Log($"PROBE_SIZE_RESELECT size={Screen.width}x{Screen.height}");
            }
            yield return ClickPanel(Pixel(Deck.PreferencesTab(1)));
            yield return PanelEvent(EventType.ScrollWheel, Pixel(Deck.PreferencesArea), 40);
            Expect(deck.AudioSettingsVisible && Mathf.Abs(deck.AudioScroll - EndOfPage(6)) < .1f, "audio page extent");
            foreach (int option in new[] { 2, 0, 1 })
            {
                yield return Choose(6, option);
                Expect(deck.CoverMute == option, "coverage mute option " + option);
            }
            if (phase == "flow")
            {
                yield return Capture("cover-audio");
                yield return ClickPanel(Pixel(Deck.DismissSettings));
                Expect(!deck.SettingsVisible, "close after resize");
            }
        }

        bool coverageProbe;

        IEnumerator CheckCoverage()
        {
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.45f);
            if (mute) ToggleSound();
            var levels = deck.Levels;
            levels[0] = .6f;
            levels[2] = .5f;
            double deadline = Time.realtimeSinceStartupAsDouble + 5;
            while (!current.Audio.Music.Current.clip && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            var song = current.Audio.Music.Current;
            Expect(song.clip && !song.mute && song.volume > 0, "music ready in silent test");
            float volume = song.volume;
            Expect(DesktopHost.CheckCoverageGeometry(), "two display bounds, priority and tie");
            SetWallpaperMode(true);
            deck.ShowCoverInfo = deck.CheckAllDisplays = true;
            coverageProbe = true;
            foreach (var phase in new[] { "empty", "half", "overlap", "gap", "full", "hidden", "closed" })
            {
                string file = Path.Combine(check, "coverage-" + phase);
                double end = Time.realtimeSinceStartupAsDouble + 15;
                while (!File.Exists(file + ".ready") && Time.realtimeSinceStartupAsDouble < end) yield return null;
                Expect(File.Exists(file + ".ready"), "external window " + phase);
                yield return new WaitForSecondsRealtime(.35f);
                var state = desktop.MeasureCoverage(true, true);
                Expect((state != DesktopHost.Cover.None) == (desktop.WindowApp.Length > 0 &&
                    desktop.WindowClass.Length > 0 && desktop.WindowHandle.StartsWith("0x")), "indicator details " + phase);
                bool full = state == DesktopHost.Cover.Full;
                bool partial = state != DesktopHost.Cover.None;
                Debug.Log($"PROBE_COVERAGE phase={phase} full={full} partial={partial} limited={deck.LimitedByCover}");
                Expect(full == (phase == "full") && partial == (full || phase == "half" || phase == "overlap" || phase == "gap"),
                    "window geometry " + phase);
                Expect(!deck.LimitedByCover, "delay or window recovery " + phase);
                if (phase == "half")
                {
                    deck.SetOptimization(false, false, 1, 5);
                    deck.SetCoverMute(1);
                    yield return new WaitForSecondsRealtime(.3f);
                    Expect(levels.Covered && !deck.LimitedByCover && !mute && !song.mute && song.volume == 0 &&
                        levels[0] == .6f && buttons.Source.volume == 0, "partial silence without optimization");
                    deck.SetCoverMute(2);
                    yield return new WaitForSecondsRealtime(.3f);
                    Expect(!levels.Covered && Mathf.Approximately(song.volume, volume), "no mute option");
                    deck.SetCoverMute(0);
                    deck.SetOptimization(true, true, 1, 5);
                    yield return new WaitForSecondsRealtime(.5f);
                    Expect(!deck.LimitedByCover, "delay pending");
                    yield return new WaitForSecondsRealtime(.85f);
                    Expect(deck.LimitedByCover && !levels.Covered, "independent partial coverage limit");
                    deck.SetOptimization(true, true, 1, 5);
                    Expect(deck.LimitedByCover, "same optimization leaves the active limit intact");
                    deck.SetOptimization(true, false, 2, 5);
                    Expect(!deck.LimitedByCover && Application.targetFrameRate == 60, "condition change resets delay");
                }
                if (phase == "overlap")
                {
                    Expect(deck.CoverInfoOpen, "automatic coverage indicator");
                    yield return Capture("cover-info");
                    void Tap(int x, int y)
                    {
                        var p = new Vector2(x, Screen.height - y);
                        WallpaperPointer(true, p, false);
                        WallpaperPointer(true, p, true);
                        WallpaperPointer(true, p, false);
                    }
                    Tap(824, 49);
                    yield return new WaitForSecondsRealtime(.45f);
                    Expect(!deck.CoverInfoOpen && !feedback.Active, "manual close stays closed");
                    yield return Capture("cover-tab");
                    Tap(640, 10);
                    yield return new WaitForSecondsRealtime(.45f);
                    Expect(deck.CoverInfoOpen && !feedback.Active, "reopen without actor input");
                    for (int i = 0; i < 3; i++)
                    {
                        Tap(485 + i * 95, 93);
                        var filtered = desktop.MeasureCoverage(true, true);
                        Expect(filtered == (i == 1 ? DesktopHost.Cover.Partial : DesktopHost.Cover.None), "filter " + i);
                        desktop.ClearWindowFilters();
                        Expect(desktop.MeasureCoverage(true, true) == state, "clear filter " + i);
                    }
                    desktop.MeasureCoverage();
                    Expect(desktop.WindowApp == "" && desktop.WindowHandle == "" && desktop.WindowClass == "", "no details when disabled");
                    Debug.Log("PROBE_INDICATOR filters=3");
                    var filterPoint = new Vector2(485, Screen.height - 93);
                    void Pointer(bool held) => WallpaperPointer(true, filterPoint, held);
                    desktop.MeasureCoverage(true,true);
                    string firstHit = desktop.WindowHandle;
                    Pointer(false);
                    Pointer(true);
                    bool changedTarget = desktop.ToggleWindowFilter(1) &&
                        desktop.MeasureCoverage(true,true) == DesktopHost.Cover.Partial &&
                        desktop.WindowHandle != firstHit && desktop.WindowHandle.Length > 0;
                    Pointer(false);
                    bool protectedTarget = changedTarget && desktop.MeasureCoverage(true,true) == DesktopHost.Cover.Partial;
                    desktop.ClearWindowFilters();
                    Expect(protectedTarget, "changing the contributing window cancels filter press");

                    foreach (bool heldBeforeLoss in new[] { true, false })
                    {
                        desktop.MeasureCoverage(true,true);
                        Pointer(false);
                        if (heldBeforeLoss) Pointer(true);
                        OnApplicationFocus(false);
                        OnApplicationFocus(true);
                        Pointer(true);
                        Pointer(false);
                        bool canceled = desktop.MeasureCoverage(true,true) == state;
                        desktop.ClearWindowFilters();
                        desktop.MeasureCoverage(true,true);
                        Tap(485, 93);
                        bool nextClick = desktop.MeasureCoverage(true,true) == DesktopHost.Cover.None;
                        desktop.ClearWindowFilters();
                        desktop.MeasureCoverage(true,true);
                        Debug.Log($"PROBE_FOCUS_OVERLAY beforeLoss={heldBeforeLoss} canceled={canceled} changedWindow={protectedTarget} fresh={nextClick}");
                        Expect(canceled && nextClick, "lost focus cancels filter until fresh click " + heldBeforeLoss);
                    }
                }
                if (phase == "full")
                {
                    int sample = song.timeSamples;
                    yield return new WaitForSecondsRealtime(1.1f);
                    Debug.Log($"PROBE_COVER_AUDIO silence={levels.Covered} samples={sample}->{song.timeSamples} volume={song.volume} master={levels[0]}");
                    Expect(!deck.LimitedByCover && levels.Covered && song.timeSamples != sample && song.volume == 0 &&
                        !mute && current.Audio.VoiceLevel == 0 && levels.Ambient == 0 && levels.Effects == 0, "silence before frame delay");
                    yield return new WaitForSecondsRealtime(1);
                    Expect(deck.LimitedByCover, "full delay met");
                    foreach (int rate in new[] { 5, 1, 10 })
                    {
                        deck.SetOptimization(true, false, 0, rate);
                        yield return new WaitForSecondsRealtime(.35f);
                        int frames = 0;
                        void Rendered(ScriptableRenderContext context, Camera camera) { if (camera == lens) frames++; }
                        double start = Time.realtimeSinceStartupAsDouble;
                        double clock = Time.timeAsDouble;
                        RenderPipelineManager.endCameraRendering += Rendered;
                        try { yield return new WaitForSecondsRealtime(rate == 1 ? 2.5f : 1.5f); }
                        finally { RenderPipelineManager.endCameraRendering -= Rendered; }
                        double elapsed = Time.realtimeSinceStartupAsDouble - start;
                        double game = Time.timeAsDouble - clock;
                        Debug.Log($"PROBE_RENDER_CAP fps={rate} renders={frames} real={elapsed:F3} game={game:F3} update={Application.targetFrameRate} interval={OnDemandRendering.renderFrameInterval}");
                        Expect(frames > 0 && System.Math.Abs(frames - rate * elapsed) <= 1.5, "measured render rate " + rate);
                        Expect(System.Math.Abs(elapsed - game) < .16 && !paused && !mute && !AudioListener.pause && AudioListener.volume == 0,
                            "playback clock continues " + rate);
                    }
                    foreach (int mode in new[] { 0, 2, 1 })
                    {
                        deck.SetFrameRate(mode, 72);
                        deck.SetOptimization(true, false, 0, 5);
                        yield return new WaitForSecondsRealtime(.3f);
                        Expect(deck.LimitedByCover && QualitySettings.vSyncCount == 0, "temporary limit " + mode);
                        deck.SetOptimization(false, false, 0, 5);
                        Expect(OnDemandRendering.renderFrameInterval == 1 && QualitySettings.vSyncCount == (mode == 0 ? 1 : 0)
                            && Application.targetFrameRate == (mode == 1 ? 72 : -1), "restore mode " + mode);
                    }
                    deck.SetOptimization(true, false, 0, 5);
                    yield return new WaitForSecondsRealtime(.3f);
                    Expect(deck.LimitedByCover && levels.Covered, "re-enable while covered");
                    deck.RotateWallpaper = true;
                    deck.RotateMode = 1;
                    deck.RotateMinutes = 1;
                    TickRotation(59.6);
                    Pause();
                    TickRotation(1);
                    Expect(pending == null && current.Info.Key == "Home/10088", "covered pause holds rotation");
                    Pause();
                    TickRotation(.41);
                    Expect(pending?.Info.Key == "Home/10089", "covered rotation starts after resume");
                    while (pending != null) yield return null;
                    song = current.Audio.Music.Current;
                    deadline = Time.realtimeSinceStartupAsDouble + 5;
                    while (!song.clip && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                    int before = song.timeSamples;
                    yield return new WaitForSecondsRealtime(.35f);
                    Expect(current.Info.Key == "Home/10089" && song.clip && song.timeSamples != before &&
                        song.volume == 0 && !song.mute && levels.Covered && deck.LimitedByCover &&
                        current.Audio.VoiceLevel == 0, "new scene keeps silent playback under cover");
                    Debug.Log($"PROBE_COVER_SWITCH scene={current.Info.Key} samples={before}->{song.timeSamples} gain={song.volume} limited={deck.LimitedByCover}");
                    levels[0] = .4f;
                    ToggleSound();
                    Pause();
                }
                if (phase == "hidden")
                {
                    Expect(Application.targetFrameRate == 72 && OnDemandRendering.renderFrameInterval == 1, "resume after hide");
                    Expect(paused && AudioListener.pause && mute && song.mute && !levels.Covered &&
                        Mathf.Approximately(song.volume, Mathf.Clamp01(current.Audio.Track.Gain) * levels.Music) && Mathf.Approximately(current.Audio.VoiceLevel, .2f),
                        "keep pause, manual mute and latest gains");
                    ToggleSound();
                    Pause();
                }
                File.WriteAllText(file + ".ack", "");
            }
            coverageProbe = false;
            SetWallpaperMode(false);
            Expect(!deck.CoverInfoOpen && desktop.WindowHandle == "" && !deck.LimitedByCover, "clean wallpaper exit");
        }
    }
}
#endif
