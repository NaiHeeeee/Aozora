// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System.Collections;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        internal bool GuideAboutVisible => SettingsVisible && settingsPage == SettingsPage.About;
    }

    public sealed partial class Viewer
    {
        IEnumerator CheckGuide()
        {
            float scale = Deck.UiScale;
            var next = Pixel(Deck.GuideNextBox);
            var back = Pixel(Deck.GuideBackBox);
            var center = Pixel(Deck.GuideReaderBox);
            var language = Pixel(Deck.GuideLocaleBox);
            var codes = new[] { "zh", "zh-TW", "en", "ja" };
            bool flow = guideTest == "flow";
            Expect(AudioListener.volume == 0 && tray == null && !desktop.Active &&
                (!remember || Application.productName == AppIdentity.TestName), "isolated, silent guide window");
            Debug.Log($"PROBE_GUIDE phase={guideTest} size={Screen.width}x{Screen.height} first={deck.GuidePage} locale={deck.Strings.Locale} remember={remember}");
            IEnumerator SelectLocale(int index)
            {
                yield return ClickPanel(language);
                if (flow && index == 0) yield return Capture("guide-list");
                yield return ClickPanel(Pixel(Deck.GuideLocaleItem(index)));
                Expect(deck.Strings.Locale == codes[index], "select " + codes[index]);
            }
            IEnumerator Pages(bool capture)
            {
                string code = deck.Strings.Locale;
                string title = deck.Strings.Get("Guide", "Welcome", "");
                string expected = code switch
                {
                    "zh" => "欢迎使用晴窗", "zh-TW" => "歡迎使用晴窗",
                    "en" => "Welcome to Aozora", _ => "Aozora へようこそ"
                };
                Expect(title == expected, "localized welcome title " + code);
                if (capture)
                {
                    yield return new WaitForSecondsRealtime(.13f);
                    yield return Capture("guide-1-" + code);
                }
                yield return ClickPanel(next);
                for (int page = 2; page <= 3; page++)
                {
                    Expect(deck.GuidePage == page && deck.GuideScroll == 0, "help opens at the top " + page);
                    string text = deck.Strings.Get("Guide", page == 2 ? "LibraryHelp" : "PrivacyHelp", "");
                    Expect(text.Contains(page == 2 ? "library.json" : "Windows"), "local help content " + code);
                    if (capture)
                    {
                        yield return Capture($"guide-{page}-{code}");
                        yield return PanelKey(KeyCode.RightArrow);
                        Expect(deck.GuidePage == page + 1, "continue without scrolling " + page);
                        yield return PanelKey(KeyCode.LeftArrow);
                        Expect(deck.GuidePage == page && deck.GuideScroll == 0, "return to help " + page);
                    }
                    float bottom = deck.GuideScrollLimit;
                    yield return PanelEvent(EventType.ScrollWheel, center, 3);
                    Expect(Mathf.Abs(deck.GuideScroll - Mathf.Min(45, bottom)) < .1f, "wheel respects page height");
                    if (bottom > 0)
                    {
                        yield return PanelKey(KeyCode.Home);
                        yield return PanelEvent(EventType.MouseDown, center);
                        yield return PanelEvent(EventType.MouseDrag, center - Vector2.up * (80 * scale));
                        yield return PanelEvent(EventType.MouseUp, center - Vector2.up * (80 * scale));
                        Expect(deck.GuideScroll >= Mathf.Min(78, bottom), "read by drag");
                        yield return PanelKey(KeyCode.Home);
                        Expect(deck.GuideScroll == 0, "home returns to the top");
                        var area = Deck.GuideReaderBox;
                        var top = Pixel(new Vector2(area.xMax - 12, area.y + 14));
                        var end = Pixel(new Vector2(area.xMax - 12, area.yMax - 10));
                        yield return PanelEvent(EventType.MouseDown, top);
                        yield return PanelEvent(EventType.MouseDrag, end);
                        Expect(Mathf.Abs(deck.GuideScroll - bottom) < .1f, "drag scroll thumb to end");
                        yield return PanelEvent(EventType.MouseUp, end);
                        yield return PanelKey(KeyCode.PageUp);
                        Expect(deck.GuideScroll < bottom, "page up moves the reader");
                        yield return PanelKey(KeyCode.End);
                        Expect(deck.GuideScroll == bottom, "end reaches the bottom");
                    }
                    Debug.Log($"PROBE_GUIDE_END page={page} lang={code} scroll={deck.GuideScroll:F2}");
                    if (capture) yield return Capture($"guide-{page}-end-{code}");
                    yield return ClickPanel(next);
                }
                Expect(deck.GuidePage == 4, "guide tips");
                if (capture)
                {
                    yield return new WaitForSecondsRealtime(.13f);
                    yield return Capture("guide-4-" + code);
                    var image = ReadFrame();
                    // Sample the icon independently of the adjacent text.
                    int ArrowInk(Rect button, bool left)
                    {
                        var point = Pixel(new Vector2(left ? button.x + 22 : button.xMax - 22, button.center.y));
                        int px = Mathf.RoundToInt(point.x), py = image.height - 1 - Mathf.RoundToInt(point.y);
                        int r = Mathf.RoundToInt(12 * scale);
                        var bg = image.GetPixel(px, py + Mathf.RoundToInt(15 * scale));
                        int count = 0, minX = r, maxX = -r, minY = r, maxY = -r;
                        for (int y = -r; y <= r; y++)
                        for (int x = -r; x <= r; x++)
                        {
                            var c = image.GetPixel(px + x, py + y);
                            if (Mathf.Abs(c.r - bg.r) + Mathf.Abs(c.g - bg.g) + Mathf.Abs(c.b - bg.b) < .85f) continue;
                            count++;
                            minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                            minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
                        }
                        Expect(maxX - minX >= 7 * scale && maxY - minY >= 6 * scale, "arrow spans icon area " + code);
                        return count;
                    }
                    int previous = ArrowInk(Deck.GuideBackBox, true), forward = ArrowInk(Deck.GuideNextBox, false);
                    Destroy(image);
                    Debug.Log($"PROBE_GUIDE_ARROWS lang={code} previous={previous} next={forward}");
                    Expect(previous > 12 * scale * scale && forward > 12 * scale * scale, "visible navigation arrows " + code);
                }
                yield return ClickPanel(next);
                Expect(deck.GuidePage == 5 && deck.GuideScroll == 0, "ready page");
                if (capture) yield return Capture("guide-5-" + code);
            }
            if (flow)
            {
                var frames = new System.Collections.Generic.List<Texture2D>();
                double startTime = -1;
                float firstRed = -1, lastRed = -1;
                do
                {
                    yield return new WaitForEndOfFrame();
                    if (startTime < 0) startTime = Time.realtimeSinceStartupAsDouble;
                    var frame = ReadFrame();
                    var sample = Pixel(Deck.GuideBackBox.position + new Vector2(14, 10));
                    int x = Mathf.RoundToInt(sample.x);
                    int y = frame.height - 1 - Mathf.RoundToInt(sample.y);
                    lastRed = frame.GetPixel(x, y).r;
                    if (frames.Count == 0) firstRed = lastRed;
                    Debug.Log($"PROBE_GUIDE_TINT frame={frames.Count} elapsed={Time.realtimeSinceStartupAsDouble - startTime:F5} red={lastRed:F4}");
                    frames.Add(frame);
                } while (Time.realtimeSinceStartupAsDouble - startTime < .14 && frames.Count < 16);
                Expect(firstRed < .56f && lastRed > .68f, "previous fades to disabled on first display");
                for (int i = 0; i < frames.Count; i++)
                {
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(check, $"guide-tint-{i}.png"), frames[i].EncodeToPNG());
                    Destroy(frames[i]);
                }
            }
            yield return new WaitForSecondsRealtime(.4f);
            if (guideTest is "recover" or "known")
            {
                bool first = guideTest == "recover";
                Expect(Application.productName == AppIdentity.TestName && remember && deck.Reporting &&
                    library == null && current == null && !startupChecked, "recover from missing library in isolated product");
                if (failures != 0) yield break;
                string root = Arg("--fixture");
                string path = System.IO.Path.Combine(root, "catalogs", Library.Open(root).RevisionId, "scenes", "home", "10088", "scene.json");
                string[] keys = { GuideKey, "DefaultVoice", "DefaultCaption", "CustomIntro" };
                int[] values = { first ? 0 : 1, 2, 3, 1 };
                var old = System.Array.ConvertAll(keys, k => PlayerPrefs.GetInt(k, -1));
                try
                {
                    for (int i = 0; i < keys.Length; i++) PlayerPrefs.SetInt(keys[i], values[i]);
                    yield return ClickPanel(Pixel(Deck.AssetOpen));
                    yield return EnterText(Pixel(Deck.FolderEntry), path);
                    yield return PanelKey(KeyCode.Return);
                    Expect((deck.GuidePage == 1) == first && startupChecked != first, "guide precedes first load only");
                    if (deck.GuidePage == 1)
                    {
                        Expect(wanted == null && pending == null && current == null, "wait for guide before loading selection");
                        yield return Pages(false);
                        yield return ClickPanel(next);
                    }
                    while (intro != null || wanted != null || pending != null) yield return null;
                    Expect(current?.Info.Key == "Home/10088" && library?.Root == root && !deck.AssetOverlay &&
                        !AudioListener.pause && startupChecked && deck.CustomIntro && PlayerPrefs.GetInt(GuideKey) == 1 &&
                        current.Audio.Voice == VoiceSource.GlWindows && current.Audio.Language == CaptionLanguage.English,
                        "selected scene and dialog defaults on first load");
                    Debug.Log($"PROBE_GUIDE_RECOVERY first={first} scene={current?.Info.Key} voice={current?.Audio.Voice} caption={current?.Audio.Language} startup={startupChecked}");
                }
                finally
                {
                    for (int i = 0; i < keys.Length; i++)
                        if (old[i] < 0) PlayerPrefs.DeleteKey(keys[i]); else PlayerPrefs.SetInt(keys[i], old[i]);
                }
                yield break;
            }
            if (guideTest == "restart")
            {
                Expect(deck.GuidePage == 0 && deck.Strings.Locale == "ja" && PlayerPrefs.GetInt(GuideKey) == 1,
                    "finished guide stays closed");
            }
            else
            {
                Expect(deck.GuidePage == 1 && current == null && pending == null && !skipPrompt,
                    "guide before startup or audio");
                if (deck.GuidePage != 1) yield break;
                yield return ClickPanel(back);
                Expect(deck.GuidePage == 1, "first back disabled");
                if (guideTest == "interrupt")
                {
                    Expect(deck.Strings.Locale == "zh", "initial test language");
                    yield return SelectLocale(3);
                    yield return ClickPanel(next);
                    Expect(PlayerPrefs.GetInt(GuideKey) == 0 && deck.GuidePage == 2, "interrupted guide stays incomplete");
                    yield break;
                }
                if (flow)
                {
                    yield return ClickPanel(language);
                    yield return ClickPanel(next);
                    Expect(deck.GuidePage == 1, "dismissing language list consumes press");
                    string before = deck.Strings.Locale;
                    Expect(!deck.ChangeLanguage(library, "invalid") && deck.Strings.Locale == before &&
                        deck.GuidePage == 1, "invalid locale preserves current guide");
                    yield return ClickPanel(language);
                    yield return PanelKey(KeyCode.DownArrow);
                    yield return PanelKey(KeyCode.Escape);
                    Expect(deck.GuidePage == 1 && deck.Strings.Locale == before, "escape cancels keyboard selection");
                    yield return ClickPanel(language);
                    yield return PanelEvent(EventType.MouseDown, Pixel(Deck.GuideLocaleItem(before == "ja" ? 0 : 3)), button: 1);
                    Expect(deck.Strings.Locale == before, "right click does not select a language");
                    yield return ClickPanel(next);
                    yield return PanelEvent(EventType.MouseDown, center);
                    OnApplicationFocus(false);
                    yield return ClickPanel(back);
                    Expect(deck.GuidePage == 1, "focus loss ends help drag");
                    for (int i = 0; i < codes.Length; i++)
                    {
                        yield return SelectLocale(i);
                        yield return Pages(true);
                        if (deck.GuidePage != 5) yield break;
                        if (i != codes.Length - 1)
                        {
                            for (int j = 0; j < 4; j++) yield return ClickPanel(back);
                            Expect(deck.GuidePage == 1, "navigate back to language");
                        }
                    }
                }
                else
                {
                    Expect(guideTest == "resume" && deck.Strings.Locale == "ja" &&
                        PlayerPrefs.GetInt(GuideKey) == 0, "language persisted without guide completion");
                    yield return Pages(false);
                }
                Expect(current == null && pending == null, "no scene before Start");
                yield return ClickPanel(next);
            }
            if (Arg("--startup-test") is string phase) yield return ObserveIntro(phase);
            while (intro != null || wanted != null || pending != null) yield return null;
            Expect(current?.Info.Key == "Home/10088" && deck.GuidePage == 0 && !skipPrompt, "load requested scene after guide");
            if (current == null || !flow) yield break;
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.4f);
            yield return ClickPanel(PlayControl);
            Expect(paused && AudioListener.pause, "pause before reopening guide");
            var original = current;
            double at = current.Actor.Elapsed;
            yield return ClickPanel(WindowAction(0));
            Expect(deck.SettingsVisible, "open settings from the window");
            if (!deck.SettingsVisible) yield break;
            yield return ClickPanel(Pixel(Deck.PreferencesTab(6)));
            IEnumerator OpenGuide(bool capture)
            {
                Expect(deck.GuideAboutVisible, "guide is opened from About");
                if (!deck.GuideAboutVisible) yield break;
                var area = Deck.PreferencesArea;
                Vector2 Target() => Deck.PreferencesInput(4, 176).center + area.position - Vector2.up * deck.PanelOffset;
                if (!area.Contains(Target()))
                    yield return PanelEvent(EventType.ScrollWheel, Pixel(area), (Target().y - area.center.y) * .03f);
                Expect(area.Contains(Target()), "show again action in the visible settings area");
                if (!area.Contains(Target())) yield break;
                if (capture) yield return Capture("guide-about");
                yield return ClickPanel(Pixel(Target()));
            }
            yield return OpenGuide(true);
            yield return null;
            yield return new WaitForEndOfFrame();
            Expect(deck.GuidePage == 1 && deck.GuideAboutVisible && paused, "replay from About");
            Expect(!lens.targetTexture, "release menu backdrop during guide");
            if (deck.GuidePage != 1) yield break;
            yield return PanelKey(KeyCode.Escape);
            Expect(deck.GuidePage == 0 && deck.GuideAboutVisible && paused && current.Actor.Elapsed == at, "leave optional tour early");
            yield return OpenGuide(false);
            yield return ClickPanel(Pixel(Deck.GuideBackBox));
            Expect(deck.GuidePage == 0 && deck.GuideAboutVisible && paused, "back from optional tour");
            yield return OpenGuide(false);
            yield return Pages(false);
            yield return ClickPanel(next);
            Expect(deck.GuidePage == 0 && deck.GuideAboutVisible && paused && current == original &&
                current.Actor.Elapsed == at && !skipPrompt && !current.Pointer.Dragging, "replay preserves paused settings");
            yield return ClickPanel(Pixel(Deck.PreferencesTransport(0)));
            Expect(!paused && !AudioListener.pause, "resume without leaving About");
            yield return OpenGuide(false);
            float IdleTime() => current.Actor.Lead.AnimationState.GetCurrent(0).TrackTime;
            float frozen = IdleTime();
            yield return new WaitForSecondsRealtime(.12f);
            Expect(deck.GuidePage == 1 && !paused && AudioListener.pause && Time.timeScale == 0 &&
                IdleTime() == frozen, "unpaused replay holds scene and sound");
            if (deck.GuidePage != 1) yield break;
            yield return Pages(false);
            yield return ClickPanel(next);
            yield return new WaitForSecondsRealtime(.15f);
            Expect(deck.GuidePage == 0 && deck.GuideAboutVisible && !AudioListener.pause && Time.timeScale == 1 &&
                current == original && IdleTime() > frozen, "unpaused replay resumes");
            yield return ClickPanel(Pixel(Deck.DismissSettings));
            Expect(!deck.Popup && !deck.SettingsVisible && !paused, "close About and return to playback");
            Debug.Log($"PROBE_GUIDE_REPLAY same={current == original} paused={paused} settings={deck.SettingsVisible}");
        }
    }
}
#endif
