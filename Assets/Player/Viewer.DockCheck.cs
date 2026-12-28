// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System.Collections;
using System.Linq;
using UnityEngine;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        bool Captured(Vector2 p) => deck.Blocks(new Vector2(p.x,Screen.height-p.y));

        Vector2 SceneOption(int row, bool right = false) => Pixel(Deck.SceneRow(row,right));

        void CheckDockSpacing()
        {
            var bar = deck.BottomBar;
            var library = deck.PlayerStrip;
            float gap = library.x-bar.xMax;
            var middle = new Vector2((library.x+bar.xMax)*.5f,bar.center.y);
            if (Screen.width == 1280 && Screen.height == 720 && deck.Strings.Locale == "zh")
                Expect(bar == new Rect(32,647,360,54) && library == new Rect(1056,635,192,60) &&
                    gap == 664, "720p split dock reference geometry");
            Expect(gap >= 96 && bar.x >= 20 && library.xMax <= Deck.UiWidth-19 &&
                bar.yMax <= Deck.UiHeight-16 && library.yMax < bar.yMax, "split dock spacing");
            Expect(!Captured(Pixel(middle)) && !Captured(Pixel(new Vector2(bar.center.x,Deck.UiHeight-5))) &&
                Captured(Pixel(deck.FolderTab)) && Captured(LibraryControl), "split dock targets");
            for (int i = 0; i < 3; i++)
            {
                var r = deck.BottomTool(i);
                Expect(r.x > (i == 0 ? bar.x : deck.BottomTool(i-1).xMax) && r.xMax < bar.xMax &&
                    Captured(Pixel(new Vector2(r.center.x,r.y+15))) && Captured(Pixel(new Vector2(r.center.x,r.yMax-15))) &&
                    !Captured(Pixel(new Vector2(r.x+3,r.y+15))), "protruding icon and label " + i);
            }
            Debug.Log($"PROBE_DOCK_SPACING locale={deck.Strings.Locale} size={Screen.width}x{Screen.height} rail={bar} library={library} gap={gap}");
        }

        IEnumerator CheckDockWidths()
        {
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.55f);
            Pause();
            var scene = current.Info;
            var voice = current.Audio.Voice;
            bool taps = current.Enabled(Stage.Option.Tap);
            int index = 0;
            IEnumerator Resize(int width)
            {
                Screen.SetResolution(width,720,FullScreenMode.Windowed);
                double end = Time.unscaledTimeAsDouble + 2;
                do { yield return null; } while (Screen.width != width && Time.unscaledTimeAsDouble < end);
                Expect(Screen.width == width && Screen.height == 720, "dock resize " + width);
                yield return new WaitForSecondsRealtime(.12f);
            }
            foreach (int width in new[] {1280,1152,1080,960,800,720,1360,1440,1600,1680,1280})
            {
                yield return Resize(width);
                CheckDockSpacing();
                Expect(Captured(Control(2)) && Captured(PlayControl) && Captured(Pixel(deck.SetPaper)) &&
                    !Captured(Pixel(new Vector2(deck.SetPaper.xMax + 14,deck.PlayRect.center.y))),
                    "separate control groups " + width);
                yield return Capture($"{++index}-{width}");
            }
            Expect(!deck.Blocks(new Vector2(Screen.width / 2,Screen.height / 2)) && Captured(WindowAction(0)) && Captured(LibraryControl),
                "empty center and controls");
            yield return ClickPanel(LibraryControl);
            Expect(deck.Expanded && SameScenes(deck.Listed, library.Scenes) && current.Enabled(Stage.Option.Tap) == taps,
                "unified library leaves scene interaction unchanged");
            yield return PanelKey(KeyCode.Escape);

            IEnumerator Default()
            {
                yield return ClickPanel(Control(4));
                yield return ClickPanel(SceneOption(4));
                Expect(deck.DefaultScene == current.Info.Key && !deck.Music.Visible, "default independent of music");
                yield return ClickPanel(SceneOption(4));
                yield return PanelKey(KeyCode.Escape);
            }
            yield return Resize(960);
            yield return Default();
            yield return Resize(720);
            yield return ClickPanel(Control(4));
            yield return ClickPanel(SceneOption(0));
            Expect(current.Enabled(Stage.Option.Tap) != taps, "tap option in square window");
            yield return ClickPanel(SceneOption(0));
            yield return ClickPanel(SceneOption(6));
            Expect(!deck.Expanded && current.Audio.Voice != voice, "square voice and library separated");
            yield return ClickPanel(Pixel(Deck.SceneFooter));
            Expect(deck.Expanded && deck.BrowserFavorites && deck.Listed.Length == 0, "open empty favorites");
            yield return PanelKey(KeyCode.Escape);
            Expect(current.Enabled(Stage.Option.Tap) == taps && paused && AudioListener.pause && current.Info == scene, "preserve pause");
            Debug.Log($"PROBE_DOCK_WIDTHS captures={index} size={Screen.width}x{Screen.height} voice={voice}->{current.Audio.Voice}");

            var story = library.Find("Scenario/5200001");
            Request(story);
            while (pending != null || wanted != null) yield return null;
            Expect(current.Info == story, "load story in square window");
            if (current.Info != story) yield break;
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.55f);
            yield return Capture("story-square");
            yield return Default();
            yield return ClickPanel(LibraryControl);
            Expect(deck.BrowserFavorites, "favorite filter restored");
            yield return ClickPanel(Pixel(Deck.BrowserSaved));
            yield return ClickPanel(Pixel(Deck.ScopeTab(2)));
            Expect(deck.Expanded && deck.Listed.Length == 17, "story tab beside lobby");
            yield return PanelKey(KeyCode.Escape);
            Expect(!deck.Expanded && current.Info == story, "return to story");
        }

        IEnumerator CheckDock()
        {
            if (surface) yield break;
            var font = deck.Art.Face;
            Expect(font && font.dynamic && font.HasCharacter('晴'), "system font");
            Debug.Log($"PROBE_DOCK_FONT name={font?.name} dynamic={font?.dynamic}");
            var center = new Vector2(Screen.width/2,Screen.height*.55f);
            if (Arg("--dock-test") == "yes")
            {
                deck.RestartDock();
                yield return new WaitForEndOfFrame();
                float peak = 0;
                bool arrows = true, tools = true;
                double end = Time.unscaledTimeAsDouble + .35;
                while (Time.unscaledTimeAsDouble < end)
                {
                    peak = Mathf.Max(peak,deck.Shift);
                    if (PlayControl.y < Screen.height)
                        arrows &= Captured(Pixel(deck.MoveRect(1))) && Captured(Pixel(deck.MoveRect(-1)));
                    if (LibraryControl.y < Screen.height) tools &= Captured(LibraryControl);
                    yield return new WaitForEndOfFrame();
                }
                Expect(peak > 5 && deck.Shift == 0, "sample moving and settled controls");
                Expect(arrows && tools, "moving controls block gesture input");
                bool settled = !Captured(new Vector2(8,Screen.height/2)) && !Captured(new Vector2(Screen.width-8,Screen.height/2)) &&
                    Captured(Pixel(deck.MoveRect(-1))) && Captured(Pixel(deck.MoveRect(1)));
                Expect(settled, "release side margins");
                Debug.Log($"PROBE_DOCK_HIT peak={peak:F3} arrows={arrows} tools={tools} settled={settled}");
                testHover = center;
                yield return ClickPanel(WindowAction(2));
                Expect(!deck.Visible && !Captured(LibraryControl) && !Captured(WindowAction(2)), "hide releases controls");
                yield return Capture("dock-hidden");
                yield return ClickPanel(center);
                bool moving = false;
                end = Time.unscaledTimeAsDouble + .42;
                while (Time.unscaledTimeAsDouble < end)
                {
                    var hit = deck.Reveal;
                    if (hit.y < 13 && hit.yMax > 0)
                        moving |= Captured(Pixel(new Vector2(hit.center.x, hit.yMax - 1))) &&
                            !Captured(Pixel(new Vector2(hit.center.x,hit.yMax+3)));
                    yield return new WaitForEndOfFrame();
                }
                var restore = Pixel(deck.Reveal);
                Expect(moving && Captured(restore) && !Captured(center), "only reveal button captures input during and after slide");
                yield return Capture("restore-shown");
                testHover = restore;
                yield return new WaitForSecondsRealtime(3.1f);
                Expect(!deck.Visible && !Captured(restore), "restore expires even when hovered");
                yield return Capture("restore-expired");
                yield return ClickPanel(restore);
                Expect(!deck.Visible, "click on expired button only reveals it");
                yield return new WaitForSecondsRealtime(.32f);
                yield return ClickPanel(restore);
                testHover = null;
                Expect(deck.Visible && GUIUtility.hotControl == 0, "restore releases pointer");
                Debug.Log($"PROBE_DOCK_RESTORE {current.Info.Key} visible={deck.Visible} captured={GUIUtility.hotControl}");
                yield return new WaitForSecondsRealtime(.35f);
            }
            Expect(Captured(LibraryControl) && Captured(Control(4)) && Captured(PlayControl) && Captured(WindowAction(2))
                && Captured(Pixel(deck.SetPaper)) && !Captured(center), "input separation");
            var saved = deck.Strings;
            var musicPoint = Control(1);
            foreach (string code in new[] { "zh", "zh-TW", "ja", "en" })
            {
                deck.Strings = UiStrings.Load(code);
                var beforeRepaint = Control(1);
                yield return new WaitForEndOfFrame();
                Expect(beforeRepaint == Control(1), "locale updates hit areas before repaint " + code);
                CheckDockSpacing();
                yield return Capture("dock-"+code);
            }
            deck.Strings = saved;
            Expect(musicPoint == Control(1), $"immediate return to original music position {musicPoint} -> {Control(1)}");
            yield return ClickPanel(Control(1));
            Expect(deck.Popup && Captured(center), "music traps scene input");
            yield return new WaitForSecondsRealtime(.35f);
            yield return Capture("dock-music");
            deck.ClosePanels();
            var scene = current.Info;
            deck.SetDefault(scene);
            Expect(deck.DefaultScene == scene.Key, "default scene key");
            deck.Favorite(scene);
            deck.ShowList(scene,true);
            yield return Capture("dock-favorites");
            deck.ShowList(scene);
            deck.Favorite(scene);
            deck.SetDefault(scene);
            Expect(deck.DefaultScene == null && !deck.Popup && !deck.Expanded, "dock reset");
            Debug.Log($"PROBE_DOCK {scene.Key} size={Screen.width}x{Screen.height}");
        }

        IEnumerator CheckPanels()
        {
            var scene = current.Info;
            var original = deck.Strings.Locale;
            var loaded = LoadedBundles();
            bool wasPaused = paused;
            bool wasMuted = mute;
            if (wasMuted) ToggleSound();
            if (current.Audio.Track != null)
            {
                double deadline = Time.realtimeSinceStartupAsDouble + 5;
                while (!current.Audio.Music.Current.clip && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                Expect(current.Audio.Music.Current.clip, "load music for levels");
            }
            if (!wasPaused) Pause();
            yield return null;
            double frozen = deck.SceneSeconds(scene);
            Expect(!deck.ChangeLanguage(library, "invalid") && deck.Strings.Locale == original, "reject invalid locale");
            var homeButton = Control(4);
            var languages = new[] { "zh", "zh-TW", "ja", "en" };
            testHover = homeButton;
            yield return new WaitForSecondsRealtime(.5f);
            yield return Capture("dock-tip");
            testHover = null;
            yield return ClickPanel(homeButton);
            Expect(deck.MenuVisible && !deck.SettingsVisible,"toolbar opens scene options");
            yield return Capture("menu-enter");
            yield return new WaitForSecondsRealtime(.1f);
            yield return Capture("menu-mid");
            yield return new WaitForSecondsRealtime(.22f);
            Expect(deck.Blocks(Vector2.zero) && !lens.targetTexture, "menu blocks input without redirecting the camera");
            yield return ClickPanel(SceneOption(7));
            Expect(paused && deck.MenuVisible && !current.Actor.DialogueActive, "no talk during pause");
            Debug.Log($"PROBE_TALK_SHORTCUT paused={paused} settings={deck.SettingsVisible}");
            foreach (var code in languages)
            {
                Expect(deck.ChangeLanguage(library,code), "scene controls locale " + code);
                yield return Capture("menu-"+code);
            }
            var press = Pixel(Deck.SceneDismiss);
            var fx = new Vector2(press.x,Screen.height-press.y);
            feedback.Tick(fx,true,true,Time.unscaledTime);
            feedback.Tick(fx, false, true, Time.unscaledTimeAsDouble + .08);
            yield return Capture("menu-press");
            feedback.Clear();
            testHover = press;
            yield return new WaitForSecondsRealtime(.2f);
            yield return Capture("menu-hover");
            testHover = null;
            yield return ClickPanel(press);
            Expect(!deck.Popup && !deck.SettingsVisible, "scene dismiss returns to playback");
            yield return ClickPanel(WindowAction(0));
            Expect(deck.SettingsVisible, "settings from window gear");
            foreach (var code in languages)
            {
                Expect(deck.ChangeLanguage(library,code),"settings language "+code);
                yield return Capture("settings-"+code);
            }
            Expect(deck.ChangeLanguage(library,original),"restore language");

            var area = Deck.PreferencesArea;
            IEnumerator Wheel(float steps) => PanelEvent(EventType.ScrollWheel,Pixel(area),steps);
            IEnumerator Choose(int row, int item, string title = null)
            {
                yield return ClickPanel(SettingControl(row));
                var box = deck.PickerBounds;
                if (title != null) yield return Capture(title);
                yield return ClickPanel(Pixel(new Vector2(box.center.x,box.y + 26 + 39*item)));
            }
            yield return Wheel(24);
            Expect(Mathf.Abs(deck.GeneralScroll - (Deck.PreferencesRow(11).yMax-area.height)) < .15f, "general to bottom");
            yield return ClickPanel(SettingControl(11));
            Expect(!cursor.Enabled, "system cursor click");
            yield return ClickPanel(SettingControl(11));
            Expect(cursor.Enabled, "re-enable bundled pointer");
            yield return Capture("settings-pointer");
            yield return Wheel(-24);
            yield return Choose(0,2,"settings-languages");
            Expect(deck.Strings.Locale == "en", "English selected");
            var musicPanel = deck.Music;
            yield return Choose(0,2);
            Expect(!deck.PickerVisible(0) && deck.Music == musicPanel && deck.ChangeLanguage(library,"en") &&
                deck.Music == musicPanel, "selecting the active locale keeps the music panel");
            yield return Wheel(.45f);
            Expect(Mathf.Abs(deck.GeneralScroll-15)<.1f,"wheel scroll");
            deck.OpenMenu(true);
            yield return ClickPanel(Pixel(Deck.PreferencesTab(0)));
            Expect(Mathf.Abs(deck.GeneralScroll-15)<.1f && deck.MenuFade == 1, "active settings retain scroll and animation");
            yield return Choose(0,3,"settings-scrolled-languages");
            Expect(deck.Strings.Locale == "ja", "language after scroll");
            Expect(deck.ChangeLanguage(library,original),"restore locale after dropdown");
            yield return Wheel(-24);
            var voice = current.Audio.Voice;
            var caption = current.Audio.Language;
            bool subtitles = current.Audio.Subtitles;
            musicPanel = deck.Music;
            yield return Choose(1,2,"settings-voice");
            Expect(deck.DefaultVoice == 2 && current.Audio.Voice == (scene.Scenario ? voice : VoiceSource.GlWindows),
                "voice changes apply to lobbies");
            yield return Choose(2,3,"settings-caption");
            Expect(deck.DefaultCaption == 3 && current.Audio.Language == (scene.Scenario ? caption : CaptionLanguage.English)
                && current.Audio.Subtitles == subtitles, "caption language keeps visibility");
            current.Audio.SetDialog(voice,caption,subtitles);
            yield return Choose(1,2);
            yield return Choose(2,3);
            yield return ClickPanel(SettingControl(3));
            Expect(current.Audio.Voice == voice && current.Audio.Language == caption && current.Audio.Subtitles == subtitles &&
                deck.DefaultVoice == 2 && deck.DefaultCaption == 3, "unchanged defaults preserve the current scene override");
            Debug.Log($"PROBE_IDEMPOTENT scene={scene.Key} voice={current.Audio.Voice} caption={current.Audio.Language} retained={deck.Music == musicPanel}");
            var start = Pixel(area.position + new Vector2(45,188));
            var end = start - Vector2.up * (70*Deck.UiScale);
            yield return PanelEvent(EventType.MouseDown,start);
            yield return PanelEvent(EventType.MouseDrag,end);
            yield return PanelEvent(EventType.MouseUp,end);
            Expect(Mathf.Abs(deck.GeneralScroll-70)<.2f && deck.Levels[0] == 1 && current.Audio.Subtitles == subtitles,
                "drag playback independently without toggling");
            yield return Wheel(-1.2f);
            yield return Choose(1,3);
            yield return Choose(2,6,"settings-caption-scrolled");
            Expect(deck.DefaultVoice == 3 && deck.DefaultCaption == 6 && current.Audio.Subtitles == subtitles
                && current.Audio.Voice == (scene.Scenario ? voice : VoiceSource.CnAndroid)
                && current.Audio.Language == (scene.Scenario ? caption : CaptionLanguage.SimplifiedChinese), "dialog choices after scroll");
            yield return Choose(1,0);
            yield return Choose(2,0);
            Expect(deck.DefaultVoice == 0 && deck.DefaultCaption == 0 &&
                current.Audio.Voice == (scene.Scenario ? voice : VoiceSource.CnAndroid), "default preserves independent language");
            current.Audio.SetDialog(voice,caption,subtitles);
            yield return ClickPanel(SettingControl(5));
            Expect(deck.AutoSkip, "auto skip enabled");
            yield return ClickPanel(SettingControl(5));
            Expect(!deck.AutoSkip, "auto skip disabled");
            yield return ClickPanel(SettingControl(4));
            Expect(!deck.ShowLoading, "disable loading overlay");
            yield return ClickPanel(SettingControl(4));
            Expect(deck.ShowLoading, "enable loading overlay");
            Debug.Log($"PROBE_DIALOG_SETTINGS scene={scene.Key} scroll={deck.GeneralScroll:F2} restored={current.Audio.Voice}/{current.Audio.Language}/{current.Audio.Subtitles}");
            yield return Capture("settings-loading");
            yield return Wheel(3);
            float offset = deck.GeneralScroll;
            yield return ClickPanel(SettingControl(6));
            yield return Choose(7,1);
            Expect(deck.RandomStartup && deck.StartupFavorites && deck.GeneralScroll == offset, "random from favorites enabled");
            foreach (var code in languages)
            {
                Expect(deck.ChangeLanguage(library,code),"startup language "+code);
                yield return Capture("settings-random-"+code);
            }
            Expect(deck.ChangeLanguage(library,original),"restore startup locale");
            yield return Choose(7,0);
            yield return ClickPanel(SettingControl(6));
            Expect(!deck.RandomStartup && !deck.StartupFavorites, "restore startup options");
            yield return ClickPanel(Pixel(Deck.PreferencesTab(2)));
            yield return Wheel(24);
            yield return ClickPanel(SettingControl(8));
            Expect(deck.DebugFrames,"interaction debug on");
            yield return Capture("settings-debug");
            yield return ClickPanel(SettingControl(8));
            Expect(!deck.DebugFrames,"interaction debug off");
            yield return Wheel(-24);
            yield return Capture("settings-graphics");
            yield return CheckAudioPanel();
            yield return ClickPanel(Pixel(Deck.PreferencesTab(6)));
            yield return Capture("settings-about");
            Expect(deck.SetFrameRate(1,144) && Application.targetFrameRate==144 &&
                !deck.SetFrameRate(1,0) && deck.FrameRateLimit==144, "limit frame rate");
            Expect(deck.SetFrameRate(0,60) && QualitySettings.vSyncCount==1 &&
                deck.SetFrameRate(2,60) && QualitySettings.vSyncCount==0 && Application.targetFrameRate==-1, "frame rate modes");
            deck.ApplyFrameRate(false);
            int back = buttons?.BackCount ?? 0;
            yield return ClickPanel(Pixel(Deck.DismissSettings));
            Expect(buttons?.BackCount == back + 1,"close plays back once during pause");
            yield return Capture("menu-return");
            yield return new WaitForSecondsRealtime(.42f);
            Expect(!deck.MenuVisible && !deck.SettingsVisible && !lens.targetTexture &&
                Application.targetFrameRate == 60,"exit settings and menu");

            foreach (int ms in new[] { 40, 170, 330 })
            {
                deck.OpenMenu();
                yield return new WaitForSecondsRealtime(ms / 1000f);
                float alpha = deck.MenuFade;
                deck.ReturnFromMenu();
                Expect(deck.MenuFade == alpha && deck.Blocks(Vector2.zero), "reverse from current menu opacity");
                Debug.Log($"PROBE_MENU_REVERSE delay={ms} alpha={alpha:F4} closing={deck.MenuFade:F4}");
                yield return Capture("menu-reverse-" + ms);
                testClick = new Event { type = EventType.KeyDown, keyCode = KeyCode.Escape };
                yield return null;
                yield return new WaitForEndOfFrame();
                Expect(testClick == null && deck.MenuFade <= alpha, "repeat escape while closing");
                yield return new WaitForSecondsRealtime(.45f);
                Expect(!deck.MenuVisible && !lens.targetTexture, "release backdrop after interruption");
            }

            var home = deck.SelectorResults(library, false, "", false);
            var story = deck.SelectorResults(library, true, "", false);
            Expect(SameScenes(home,library.Scenes.Where(s => !s.Scenario)) &&
                SameScenes(story,library.Scenes.Where(s => s.Scenario)), "selector coverage");
            var student = home.First(s => s.School > 0 && s.Club > 0);
            var group = deck.SelectorResults(library, false, "", false, student.School, student.Club);
            Expect(group.Contains(student) && group.All(s => s.School == student.School && s.Club == student.Club), "school and club filters");
            Expect(deck.SelectorResults(library, false, student.Id.ToString(), false).Contains(student)
                && deck.SelectorResults(library, false, "no-such-item", false).Length == 0, "search and empty results");
            deck.Favorite(scene);
            Expect(deck.SelectorResults(library, scene.Scenario, "", true).Single() == scene, "only current favorite");
            deck.Favorite(scene);
            foreach (bool scenario in new[] {false,true})
            {
                yield return ClickPanel(LibraryControl);
                if (deck.BrowserFavorites) yield return ClickPanel(Pixel(Deck.BrowserSaved));
                yield return ClickPanel(Pixel(Deck.ScopeTab(scenario ? 2 : 1)));
                string groupName = scenario ? "story" : "home";
                yield return Capture("selector-"+groupName);
                Expect(deck.Expanded && !deck.MenuVisible && deck.SelectorLoaded && deck.Blocks(Vector2.zero)
                    && SameScenes(deck.Listed, scenario ? story : home), "selector input "+groupName);
                yield return PanelKey(KeyCode.Escape);
                yield return null;
                yield return new WaitForEndOfFrame();
                Expect(!deck.SelectorLoaded && !lens.targetTexture && loaded.SetEquals(LoadedBundles()), "release selector assets "+groupName);
            }
            Expect(frozen == deck.SceneSeconds(scene) && !deck.IsFavorite(scene), "paused scene time and favorite reset");
            if (!wasPaused) Pause();
            if (wasMuted) ToggleSound();
            yield return ClickPanel(Control(4));
            yield return new WaitForSecondsRealtime(.3f);
            yield return ClickPanel(SceneOption(7));
            Expect(!paused && current.Actor.DialogueActive && !deck.MenuVisible && !deck.SettingsVisible,
                "resumed talk shortcut starts a line and closes scene options");
            Debug.Log($"PROBE_TALK_RESUMED scene={scene.Key} dialogue={current.Actor.DialogueActive} paused={paused}");
            Debug.Log($"PROBE_PANELS {scene.Key} home={home.Length} story={story.Length} locale={deck.Strings.Locale} restored={loaded.SetEquals(LoadedBundles())}");
        }
    }
}
#endif
