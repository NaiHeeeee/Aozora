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
    internal sealed partial class Deck
    {
        internal void PreviewCover()
        {
            ShowCoverInfo = true;
            ShowInfo(true);
        }

        internal void PreviewUpdate(string key) => notifications.Add(key);
    }

    public sealed partial class Viewer
    {
        Vector2 Control(int slot) => slot switch
        {
            -1 => LibraryControl,
            0 => WindowAction(3),
            1 or 2 => Pixel(deck.BottomTool(slot)),
            3 => Pixel(deck.ReplayRect),
            4 => Pixel(deck.BottomTool(0)),
            _ => throw new System.ArgumentOutOfRangeException(nameof(slot))
        };
        Vector2 WindowAction(int slot) => Pixel(deck.WindowRect(slot));
        Vector2 PlayControl => Pixel(deck.PlayRect);
        Vector2 LibraryControl => Pixel(deck.PlayerStrip);
        Vector2 TileControl(int index, bool favorite = false)
        {
            Rect rect = deck.BrowserTile(index,deck.BrowserScroll);
            return Pixel((favorite ? Deck.TileFavorite(rect) : rect).center + Deck.BrowserList.position);
        }
        Vector2 SettingControl(int index) => Pixel(Deck.PreferencesInput(index).center + Deck.PreferencesArea.position - Vector2.up * deck.PanelOffset);

        IEnumerator CheckClarity()
        {
            Pause();
            var track = current.Actor.Lead.AnimationState.GetCurrent(0);
            float time = track.TrackTime;
            deck.Visible = false;
            yield return new WaitForSecondsRealtime(.33f);
            yield return Capture("hidden");
            deck.Visible = true;
            yield return new WaitForSecondsRealtime(.35f);
            yield return Capture("clear");
            deck.OpenMenu();
            yield return new WaitForSecondsRealtime(.055f);
            yield return Capture("enter");
            Debug.Log($"PROBE_CLARITY enter={deck.MenuFade:F3} target={lens.targetTexture != null}");
            yield return new WaitForSecondsRealtime(.36f);
            Expect(deck.MenuVisible && deck.Blocks(Vector2.zero), "options block actor input");
            yield return Capture("options");
            deck.ReturnFromMenu();
            yield return new WaitForSecondsRealtime(.098f);
            yield return Capture("leave");
            Debug.Log($"PROBE_CLARITY leave={deck.MenuFade:F3} target={lens.targetTexture != null}");
            yield return new WaitForSecondsRealtime(.42f);
            Expect(!deck.MenuVisible && !lens.targetTexture, "camera restored");
            yield return Capture("returned");
            deck.OpenMenu(true);
            yield return new WaitForSecondsRealtime(.42f);
            yield return Capture("settings");
            deck.ClosePanels();
            deck.ShowList(current.Info);
            yield return new WaitForSecondsRealtime(.5f);
            yield return Capture("library");
            yield return PanelKey(KeyCode.Escape);
            Expect(!deck.Expanded, "library dismissed");
            skipPrompt = true;
            promptStarted = Time.unscaledTime;
            ApplyPause();
            yield return new WaitForSecondsRealtime(.36f);
            yield return Capture("prompt");
            ResolveSkip(false);
            Expect(paused && !skipPrompt, "cancel leaves manual pause");
            SetWallpaperMode(true);
            deck.PreviewCover();
            yield return new WaitForSecondsRealtime(.5f);
            yield return Capture("cover");
            SetWallpaperMode(false);
            deck.Visible = false;
            yield return new WaitForSecondsRealtime(.32f);
            yield return Capture("after");
            Expect(!lens.targetTexture && !deck.Popup && paused && !wallpaperMode && track.TrackTime == time,
                "return from wallpaper keeps camera and pose");
            Debug.Log($"PROBE_CLARITY pose={time:F6}/{track.TrackTime:F6} paused={paused} restored={!lens.targetTexture}");
        }

        IEnumerator CheckControls()
        {
            var first = current.Actor.Lead.AnimationState.GetCurrent(0);
            bool tap = current.Enabled(Stage.Option.Tap), drag = current.Enabled(Stage.Option.Drag);
            var voice = current.Audio.Voice;
            var lang = current.Audio.Language;
            yield return ClickPanel(Control(4));
            yield return new WaitForSecondsRealtime(.28f);
            Expect(deck.MenuVisible && !deck.SettingsVisible && Captured(SceneOption(0)), "scene options from toolbar");
            yield return Capture("tap");
            yield return PanelEvent(EventType.MouseDown,SceneOption(0));
            yield return PanelEvent(EventType.MouseDrag,SceneOption(1));
            yield return PanelEvent(EventType.MouseUp,SceneOption(1));
            yield return PanelEvent(EventType.MouseDown,SceneOption(6));
            yield return PanelEvent(EventType.MouseUp,SceneOption(6,true));
            yield return PanelEvent(EventType.MouseDown,SceneOption(0));
            yield return PanelEvent(EventType.MouseUp,Pixel(deck.NameRect));
            Expect(deck.MenuVisible && current.Enabled(Stage.Option.Tap) == tap && current.Enabled(Stage.Option.Drag) == drag &&
                current.Audio.Voice == voice && current.Audio.Language == lang,"release in different control or outside cancels press");
            yield return ClickPanel(SceneOption(0));
            Expect(current.Enabled(Stage.Option.Tap) != tap,"tap button after canceled presses");
            yield return ClickPanel(SceneOption(0));
            yield return ClickPanel(Control(4));
            Expect(!deck.Popup && current.Enabled(Stage.Option.Tap) == tap &&
                current.Actor.Lead.AnimationState.GetCurrent(0) == first, "dismiss outside only");
            yield return ClickPanel(Control(4));
            yield return new WaitForSecondsRealtime(.28f);
            yield return Capture("voice");
            Expect(deck.MenuVisible && current.Audio.Voice == voice && current.Audio.Language == lang,"reopen without selection");
            yield return ClickPanel(Pixel(Deck.SceneDismiss));
            Expect(!deck.Popup && !paused,"close via icon");
            Debug.Log("PROBE_UI_CONTROLS crossed=3 outside=True toggles=2 reopened=True");
        }

        IEnumerator CheckLobbyButtons()
        {
            yield return Capture("player");
            var item = current.Info;
            var audio = current.Audio;
            bool taps = current.Enabled(Stage.Option.Tap), drag = current.Enabled(Stage.Option.Drag);
            bool grade = current.Enabled(Stage.Option.Grading), fringe = current.Enabled(Stage.Option.Aberration);
            bool captions = audio.Subtitles, saved = deck.IsFavorite(item);
            var voice = audio.Voice;
            var lang = audio.Language;
            var hits = new[] { Control(-1), Control(0), Control(1), Control(2), Control(3), Control(4), PlayControl,
                Pixel(deck.HeartRect), Pixel(deck.SetPaper), Pixel(deck.MoveRect(-1)), Pixel(deck.MoveRect(1)),
                WindowAction(0), WindowAction(1), WindowAction(2), Pixel(deck.NameRect) };
            Expect(hits.All(Captured) && hits.Distinct().Count() == hits.Length, "all hit positions independent");
            Expect(deck.SetPaper.xMax < deck.WindowRect(3).x && deck.NameRect.xMax <= deck.HeartRect.x &&
                   deck.BottomTool(0).xMax < deck.BottomTool(1).x && deck.BottomTool(1).xMax < deck.BottomTool(2).x &&
                   deck.BottomTool(2).xMax < deck.PlayerStrip.x && deck.PlayerStrip.xMax <= Deck.UiWidth, "toolbar separation");
            var tool = deck.BottomTool(0);
            var icon = Pixel(new Vector2(tool.center.x,tool.y+18));
            var clear = Pixel(new Vector2(tool.x+4,tool.y+18));
            Expect(Captured(icon) && !Captured(clear), "only icons capture the scene above the bar");
            yield return ClickPanel(clear);
            Expect(!deck.Popup, "empty space above the bar cannot open a menu");
            var gap = Pixel(new Vector2((deck.BottomBar.xMax + deck.PlayerStrip.x)*.5f,deck.BottomBar.center.y));
            var lower = Pixel(new Vector2(tool.center.x,Deck.UiHeight-5));
            Expect(!Captured(gap) && !Captured(lower) && !Captured(Pixel(new Vector2(deck.PlayerStrip.center.x,Deck.UiHeight-5))),
                "gap and lower margin pass through to the scene");
            foreach (var release in new[] { gap, lower })
            {
                var point = new Vector2(icon.x,Screen.height-icon.y);
                HandlePress(point,PointerFree(point),true,false);
                yield return PanelEvent(EventType.MouseDown,icon);
                yield return PanelEvent(EventType.MouseDrag,release);
                yield return PanelEvent(EventType.MouseUp,release);
                point = new Vector2(release.x,Screen.height-release.y);
                Expect(!HandlePress(point,PointerFree(point),false,true) && !current.Pointer.Target &&
                    !current.Actor.DialogueActive && !deck.Popup && GUIUtility.hotControl == 0, "dock drag to scene cancels");
            }
            var paper = Pixel(deck.SetPaper);
            testHover = paper;
            yield return Capture("paper-hover");
            yield return PanelEvent(EventType.MouseDown,paper);
            int paperFocus = GUIUtility.hotControl;
            yield return Capture("paper-pressed");
            testHover = gap;
            yield return PanelEvent(EventType.MouseDrag,gap);
            yield return PanelEvent(EventType.MouseUp,gap);
            testHover = null;
            Expect(paperFocus != 0 && GUIUtility.hotControl == 0 && !wallpaperMode, "cancel wallpaper press in gap");
            yield return Capture("paper-release");
            deck.PanelFocus = paperFocus;
            yield return Capture("paper-focus");
            deck.PanelFocus = null;
            var folder = Pixel(new Vector2(deck.PlayerStrip.x+52,deck.PlayerStrip.y-25));
            Expect(Captured(folder) && !Captured(Pixel(new Vector2(deck.PlayerStrip.xMax-20,deck.PlayerStrip.y-25))),
                "only the raised folder captures above the library");
            testHover = folder;
            yield return Capture("library-hover");
            yield return PanelEvent(EventType.MouseDown,folder);
            yield return Capture("library-pressed");
            testHover = null;
            yield return PanelEvent(EventType.MouseUp,LibraryControl);
            Expect(deck.Expanded, "folder opens library");
            if (deck.Expanded) yield return PanelKey(KeyCode.Escape);
            testHover = icon;
            yield return Capture("tool-hover");
            yield return PanelEvent(EventType.MouseDown,icon);
            yield return Capture("tool-pressed");
            testHover = null;
            yield return PanelEvent(EventType.MouseUp,icon);
            Expect(deck.MenuVisible, "protruding scene icon opens scene options");
            if (deck.MenuVisible) yield return PanelKey(KeyCode.Escape);
            yield return ClickPanel(Pixel(new Vector2(tool.center.x,deck.BottomBar.yMax-15)));
            Expect(deck.MenuVisible, "scene label opens scene options");
            if (deck.MenuVisible) yield return PanelKey(KeyCode.Escape);
            yield return PanelEvent(EventType.MouseDown,folder);
            int libraryFocus = GUIUtility.hotControl;
            yield return PanelEvent(EventType.MouseUp,gap);
            Expect(libraryFocus != 0 && !deck.Expanded, "cancel folder press in gap");
            deck.PanelFocus = libraryFocus;
            yield return Capture("library-focus");
            yield return PanelKey(KeyCode.Return);
            Expect(deck.Expanded, "keyboard activates focused library");
            deck.PanelFocus = null;
            if (deck.Expanded) yield return PanelKey(KeyCode.Escape);
            Debug.Log($"PROBE_DOCK_SPLIT gap={gap} lower={lower} folder={folder}");
            for (int i = 0; i < hits.Length; i++)
            {
                Vector2 point = new Vector2(hits[i].x,Screen.height-hits[i].y);
                bool free = PointerFree(point);
                HandlePress(point,free,true,false);
                yield return PanelEvent(EventType.MouseDown,hits[i]);
                var other = hits[(i+1)%hits.Length];
                yield return PanelEvent(EventType.MouseUp,other);
                point = new Vector2(other.x,Screen.height-other.y);
                Expect(!free && !HandlePress(point,PointerFree(point),false,true) &&
                    !current.Pointer.Target && !current.Actor.DialogueActive, "cross control cancels pointer " + i);
            }
            Expect(!deck.Popup && !editing && !paused && !wallpaperMode && deck.Visible && !deck.Expanded &&
                current.Info == item && pending == null && deck.IsFavorite(item) == saved && GUIUtility.hotControl == 0, "no command on cross release");
            yield return ClickPanel(Pixel(deck.HeartRect));
            Expect(deck.IsFavorite(item) != saved && !deck.Popup && pending == null, "independent favorite");
            yield return Capture("heart");
            yield return ClickPanel(Pixel(deck.HeartRect));
            Expect(deck.IsFavorite(item) == saved && !deck.Popup, "restore favorite");

            yield return ClickPanel(Pixel(deck.NameRect));
            Expect(!deck.Popup && !deck.Expanded && deck.IsFavorite(item) == saved, "nameplate is informational");
            yield return ClickPanel(Control(4));
            Expect(deck.MenuVisible && !deck.SettingsVisible && !deck.Music.Visible, "single scene entry");
            yield return new WaitForSecondsRealtime(.31f);
            yield return Capture("options");
            if (item.Scenario)
            {
                yield return ClickPanel(SceneOption(5));
                yield return ClickPanel(SceneOption(6));
                yield return ClickPanel(SceneOption(6,true));
                Expect(deck.MenuVisible && !deck.SettingsVisible, "story ignores unavailable controls");
            }
            yield return ClickPanel(Pixel(new Vector2(Deck.SceneControls.x-20,Deck.UiHeight/2)));
            Expect(!deck.Popup && !current.Actor.DialogueActive && taps == current.Enabled(Stage.Option.Tap) &&
                drag == current.Enabled(Stage.Option.Drag) && grade == current.Enabled(Stage.Option.Grading) &&
                fringe == current.Enabled(Stage.Option.Aberration) && lang == audio.Language && voice == audio.Voice &&
                captions == audio.Subtitles, "open and dismiss do not change scene settings");
            yield return ClickPanel(Pixel(new Vector2(deck.BottomTool(1).center.x,deck.BottomBar.yMax-15)));
            Expect(deck.Music.Visible && !deck.MenuVisible && !editing, "music only");
            deck.ClosePanels();
            yield return ClickPanel(Pixel(new Vector2(deck.BottomTool(2).center.x,deck.BottomTool(2).y+15)));
            Expect(editing && !deck.Popup, "camera only");
            yield return Capture("camera");
            ViewShortcut(KeyCode.E);
            yield return new WaitForSecondsRealtime(.35f);
            ToggleControls();
            Expect(!deck.Visible && !hits.Any(Captured) && !Captured(folder) && !Captured(icon), "Tab releases all old controls");
            yield return Capture("hidden");
            ToggleControls();
            yield return new WaitForSecondsRealtime(.38f);
            yield return ClickPanel(Control(0));
            bool firstMute = mute;
            yield return ClickPanel(Control(0));
            Expect(firstMute != mute,"sound isolated");
            int place = library.Scenes.ToList().IndexOf(item);
            foreach (int direction in new[] { 1, -1 })
            {
                yield return ClickPanel(Pixel(deck.MoveRect(direction)));
                while (pending != null || wanted != null) yield return null;
                current.Actor.Skip();
                yield return new WaitForSecondsRealtime(.6f);
                place = (place + direction + library.Scenes.Count) % library.Scenes.Count;
                Expect(current.Info == library.Scenes[place] && !deck.Popup && !editing, "step " + direction);
            }
            if (item.Key == "Home/10021" && current.Info == item)
            {
                var player = current.Audio;
                player.Preview(library.MusicById(player.Track?.Id == 1 ? 2 : 1));
                double until = Time.realtimeSinceStartupAsDouble+8;
                while (player.ChoosingSong && Time.realtimeSinceStartupAsDouble < until) yield return null;
                deck.PreviewUpdate(item.Key);
                Expect(player.AssignCurrent() && player.UseCustomMusic && deck.ResourceNotices > 0, "dock status indicators");
                yield return Capture("dock-badges");
            }
            Debug.Log($"PROBE_LOBBY scene={item.Key} hits={hits.Length} arrows=True favorite=True returned={current.Info == item}");
        }

        IEnumerator CheckLobbyTouches()
        {
            Expect(current.Info.Key == "Home/10148" && current.Pointer.Zones.Length == 4, "four Iroha zones");
            if (failures != 0) yield break;
            yield return Capture("visible");
            yield return CheckAllZones(true);
            ToggleControls();
            yield return null;
            var pointer = current.Pointer;
            var touch = pointer.Zones.Single(b => b.name == "Touch_IK");
            Vector3 Target() => lens.WorldToScreenPoint(touch.transform.TransformPoint(touch.center));
            var point = Target();
            Expect(current.Actor.DialogueActive && PointerFree(point), "last body tap starts dialogue, hidden controls release pointer");
            HandlePress(point,PointerFree(point),true,false);
            yield return new WaitForSecondsRealtime(.19f);
            HandlePress(point,PointerFree(point),false,true);
            Expect(!pointer.Target && !pointer.Dragging && current.Actor.DialogueActive,"dialogue lock independent of toolbar");
            double start = Time.timeAsDouble;
            while (current.Actor.DialogueActive && Time.timeAsDouble - start < 35) yield return null;
            Expect(!current.Actor.DialogueActive,"previous line finishes naturally");
            Debug.Log($"PROBE_LOBBY_DIALOG locked=True waited={Time.timeAsDouble-start:F3}");
            yield return Capture("hidden");
            var tool = Control(4);
            point = new Vector3(tool.x,Screen.height - tool.y,0);
            var view = current.View;
            var move = (Vector2)(point - Target()) * (2 * SceneView.HalfHeight(lens) / lens.pixelHeight);
            view.Set(view.Position+move,view.Scale,view.Angle,view.Flipped);
            view.Apply(lens);
            yield return null;
            HandlePress(point,PointerFree(point),true,false);
            yield return null;
            HandlePress(point,PointerFree(point),false,false);
            Expect(pointer.Dragging && pointer.Target == touch.GetComponent<SpineDragIK>(), "actor at hidden scene options button");
            Debug.Log($"PROBE_LOBBY_FREED point={point} captured={deck.Blocks(point)} dragging={pointer.Dragging}");
            HandlePress(point,PointerFree(point),false,true);
            while (pointer.Target && Time.timeAsDouble-start < 42)
            {
                yield return null;
                HandlePress(point,PointerFree(point),false,false);
            }
            ToggleControls();
            yield return new WaitForSecondsRealtime(.35f);
            var gap = Pixel(new Vector2((deck.BottomBar.xMax+deck.PlayerStrip.x)*.5f,deck.BottomBar.center.y));
            point = new Vector3(gap.x,Screen.height-gap.y,0);
            move = (Vector2)(point-Target()) * (2*SceneView.HalfHeight(lens)/lens.pixelHeight);
            view.Set(view.Position+move,view.Scale,view.Angle,view.Flipped);
            view.Apply(lens);
            yield return null;
            HandlePress(point,PointerFree(point),true,false);
            yield return null;
            HandlePress(point,PointerFree(point),false,false);
            Expect(deck.Visible && pointer.Dragging && pointer.Target == touch.GetComponent<SpineDragIK>(),
                "visible dock leaves the middle open for character interaction");
            Debug.Log($"PROBE_LOBBY_GAP point={point} captured={deck.Blocks(point)} dragging={pointer.Dragging}");
            HandlePress(point,PointerFree(point),false,true);
            yield return new WaitForSecondsRealtime(.35f);
            ToggleControls();
            view.Reset();
            view.Apply(lens);
            yield return null;
            yield return CheckAllZones(true);
            ToggleControls();
        }

        IEnumerator CheckSurface(string test)
        {
            if (int.TryParse(Arg("-screen-width"),out int width) && int.TryParse(Arg("-screen-height"),out int height))
            {
                if (Screen.width != width || Screen.height != height)
                {
                    Debug.Log($"PROBE_UI_RESIZE requested={width}x{height} initial={Screen.width}x{Screen.height}");
                    Expect(DesktopHost.SizeTestWindow(width,height),"isolated window resize");
                    double until = Time.unscaledTimeAsDouble+3;
                    while ((Screen.width != width || Screen.height != height) && Time.unscaledTimeAsDouble < until) yield return null;
                }
                Expect(Screen.width == width && Screen.height == height,$"required {width}x{height}, got {Screen.width}x{Screen.height}");
                if (failures != 0) yield break;
            }
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.55f);
            Expect(!HideControls && deck.Visible && !deck.Expanded && !deck.Popup, "initial controls");
            var midpoint = new Vector2(Deck.UiWidth,Deck.UiHeight)*.5f;
            Expect(Vector2.Distance(Deck.PreferencesBox.center,midpoint)<.01f && Vector2.Distance(Deck.BrowserBox.center,midpoint)<.01f &&
                Deck.PreferencesBox.x > 0 && Deck.PreferencesBox.y > 0 && Deck.BrowserBox.x > 0 && Deck.BrowserBox.y > 0,
                "centered browser and settings, background margins");
            Debug.Log($"PROBE_UI_LAYOUT center={midpoint} preferences={Deck.PreferencesBox} browser={Deck.BrowserBox} edit={Deck.EditPanel} bar={deck.BottomBar}");
            Debug.Log($"PROBE_SURFACE start={test} size={Screen.width}x{Screen.height} locale={deck.Strings.Locale} scale={Deck.UiScale} card={deck.BrowserColumns}");
            Expect(UiArt.Ready && UiArt.DockReady, "shipped illustration atlases");
            Debug.Log($"PROBE_UI_ATLAS ready={UiArt.Ready} count={System.Enum.GetNames(typeof(UiIcon)).Length}");
            if (test == "lobby") { yield return CheckLobbyButtons(); yield break; }
            if (test == "iroha") { yield return CheckLobbyTouches(); yield break; }
            if (test == "controls") { yield return CheckControls(); yield break; }
            if (test == "clarity") { yield return CheckClarity(); yield break; }
            if (test == "window") { yield return ResizeSurface(); yield break; }
            if (test == "resources") { yield return LibrarySurface(); yield break; }
            if (test == "browser") { yield return BrowseSurface(); yield break; }
            if (test == "audio") { yield return AudioSurface(); yield break; }
            Expect(test is "preview" or "portable", "known surface");
            if (test == "portable")
                Expect(deck.Strings.Count > 0 && deck.GuideAvailable && deck.CaptionFont && buttons?.Source,
                    "self-contained controls, localization, tour and button audio");
            yield return Capture("player");
            yield return ClickPanel(PlayControl);
            Expect(paused && AudioListener.pause && Time.timeScale == 0, "pause from bar");
            var actor = current.Actor;
            var idle = actor.Lead.AnimationState.GetCurrent(0);
            double at = idle.TrackTime;
            yield return ClickPanel(LibraryControl);
            Expect(deck.Expanded && deck.BrowserCount == library.Scenes.Count, "unified scene browser");
            yield return new WaitForSecondsRealtime(.55f);
            yield return Capture("library");
            yield return ClickPanel(Pixel(Deck.ScopeTab(1)));
            yield return new WaitForSecondsRealtime(.18f);
            yield return Capture("lobbies");
            yield return ClickPanel(Pixel(Deck.ScopeTab(2)));
            yield return new WaitForSecondsRealtime(.45f);
            var tile = deck.BrowserTile(0,0);
            Expect(SameScenes(deck.Listed,library.Scenes.Where(s => s.Scenario)) && Mathf.Abs(tile.width - (tile.height - 47) * 16 / 9) < .1f,
                "wide story thumbnails without cropping or letterboxing");
            yield return Capture("stories");
            yield return PanelKey(KeyCode.Escape);
            Expect(!deck.Expanded && !deck.SelectorLoaded, "close library");
            yield return ClickPanel(WindowAction(0));
            Expect(deck.SettingsVisible, "window settings");
            yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("playback");
            yield return ClickPanel(Pixel(Deck.PreferencesTab(1)));
            Expect(deck.AudioSettingsVisible,"settings sound");
            yield return Capture("sound");
            yield return ClickPanel(Pixel(Deck.DismissSettings));
            Expect(!deck.Popup && paused,"return paused");
            yield return ClickPanel(Control(4));
            yield return new WaitForSecondsRealtime(.3f);
            yield return Capture("options");
            yield return PanelKey(KeyCode.Escape);
            yield return ClickPanel(Control(1));
            yield return new WaitForSecondsRealtime(.35f);
            Expect(deck.Music.Visible && deck.Music.Expanded && deck.Music.Count > 0,"open music from toolbar");
            yield return Capture("music");
            yield return PanelKey(KeyCode.Escape);
            yield return PanelKey(KeyCode.Escape);
            yield return new WaitForSecondsRealtime(.42f);
            Expect(paused && idle.TrackTime == at && !deck.Popup, "all overlays keep the same pose");
            yield return ClickPanel(WindowAction(2));
            Expect(!deck.Visible,"hide controls");
            yield return Capture("hidden");
            yield return ClickPanel(new Vector2(Screen.width * .46f, Screen.height * .62f));
            yield return new WaitForSecondsRealtime(.26f);
            Expect(deck.Reveal.yMin >= 0 && Captured(Pixel(deck.Reveal)), "reveal visible on screen");
            yield return ClickPanel(Pixel(deck.Reveal));
            yield return new WaitForSecondsRealtime(.3f);
            Expect(deck.Visible,"restore controls");
            yield return ClickPanel(PlayControl);
            yield return new WaitForSecondsRealtime(.22f);
            Expect(!paused && idle.TrackTime > at && !AudioListener.pause,"resume from bar");
            Debug.Log($"PROBE_SURFACE preview pausedAt={at:F6} resumed={idle.TrackTime:F6}");
        }

        IEnumerator ResizeSurface()
        {
            var scene = current;
            var before = new Vector2Int(Screen.width, Screen.height);
            var normal = DesktopHost.TestBounds(false);
            Expect(normal.width >= before.x && normal.height >= before.y && !desktop.Active, "isolated player window");
            if (failures != 0) yield break;
            yield return ClickPanel(PlayControl);
            yield return ClickPanel(WindowAction(1));
            yield return new WaitForSecondsRealtime(.6f);
            var full = DesktopHost.TestBounds(true);
            Expect(full.width > 0 && full.height > 0 && paused && scene == current && !deck.Popup, "maximize own window while paused");
            yield return Capture("maximized");
            yield return ClickPanel(LibraryControl);
            yield return PanelKey(KeyCode.Home);
            yield return ClickPanel(TileControl(1,true));
            var key = deck.BrowserFocus;
            Expect(deck.BrowserCount == library.Scenes.Count && key == library.Scenes[1].Key,
                "maximized favorite hit");
            yield return PanelKey(KeyCode.Escape);
            yield return ClickPanel(WindowAction(1));
            yield return new WaitForSecondsRealtime(.6f);
            var actual = DesktopHost.TestBounds(false);
            Expect(actual.Equals(normal) && Screen.width == before.x && Screen.height == before.y && current == scene &&
                paused && !desktop.Active && !deck.Popup, "restore original position and scene");
            yield return Capture("restored");
            yield return ClickPanel(LibraryControl);
            Expect(deck.BrowserFocus == key && deck.IsFavorite(library.Scenes[1]), "focus and favorite survive resize");
            yield return ClickPanel(TileControl(1,true));
            yield return PanelKey(KeyCode.Escape);
            yield return ClickPanel(PlayControl);
            Expect(!paused && !deck.IsFavorite(library.Scenes[1]), "resume after restore");
            Debug.Log($"PROBE_SURFACE window original={normal} maximized={full} restored={actual} focus={key} scene={scene.Info.Key}");
        }

        IEnumerator EnterText(Vector2 point, string input)
        {
            yield return ClickPanel(point);
            foreach (char c in input) yield return PanelKey(KeyCode.None,c);
        }

        IEnumerator BrowseSurface()
        {
            yield return ClickPanel(LibraryControl);
            yield return new WaitForSecondsRealtime(.22f);
            var list = Deck.BrowserList;
            var all = library.Scenes;
            int count = all.Count;
            int columns = deck.BrowserColumns;
            Expect(deck.BrowserCount == count,"all scenes");
            yield return PanelKey(KeyCode.Home);
            yield return PanelEvent(EventType.ScrollWheel,Pixel(list),7);
            float start = deck.BrowserScroll;
            Expect(start > 0,"browser wheel");
            float pitch = deck.BrowserTile(columns,0).y - deck.BrowserTile(0,0).y;
            int target = Mathf.CeilToInt(start/pitch)*columns + 1;
            var visibleHeart = TileControl(target,true);
            Expect(list.Contains(visibleHeart/Deck.UiScale), "favorite inside scrolled viewport");
            yield return ClickPanel(visibleHeart);
            var scene = all[target];
            Expect(deck.BrowserFocus == scene.Key && deck.IsFavorite(scene) && deck.Expanded,"favorite after scrolling");
            yield return PanelKey(KeyCode.Escape);
            yield return ClickPanel(LibraryControl);
            Expect(deck.BrowserFocus == scene.Key && deck.BrowserScroll == start && deck.BrowserCount == count,"restore anchor, focus and scroll");
            yield return ClickPanel(TileControl(target,true));
            Expect(!deck.IsFavorite(scene),"remove favorite");
            var origin = current;
            var p = TileControl(target);
            yield return PanelEvent(EventType.MouseDown,p);
            yield return PanelEvent(EventType.MouseDrag,p-Vector2.up*90);
            yield return PanelEvent(EventType.MouseUp,p-Vector2.up*90);
            Expect(deck.Expanded && current == origin && pending == null && deck.BrowserScroll > start,"scroll without accidental switch");
            yield return PanelKey(KeyCode.Home);
            yield return EnterText(Pixel(Deck.QueryBox),"9000200001");
            Expect(deck.BrowserQuery == "9000200001" && deck.BrowserCount == 1 && deck.BrowserFocus == "Scenario/9000200001","story by long ID");
            yield return Capture("search");
            yield return PanelKey(KeyCode.None,'9');
            Expect(deck.BrowserCount == 0,"empty result");
            yield return Capture("empty");
            yield return ClickPanel(Pixel(list.center+Vector2.up*49));
            Expect(deck.BrowserQuery == "" && deck.BrowserCount == count,"reset empty results");
            yield return EnterText(Pixel(Deck.QueryBox),"10000");
            Expect(deck.BrowserCount == library.Scenes.Count(s => s.Matches("10000")) && deck.BrowserFocus == "Home/10000","find lobby");
            yield return ClickPanel(TileControl(0,true));
            yield return ClickPanel(Pixel(Deck.BrowserSaved));
            Expect(deck.BrowserFavorites && deck.BrowserCount == 1,"filter saved");
            yield return ClickPanel(TileControl(0));
            while (wanted != null || pending != null) yield return null;
            Expect(current.Info.Key == "Home/10000" && deck.IsFavorite(current.Info) && !deck.Expanded && !deck.SelectorLoaded,"open favorite");
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.38f);
            yield return ClickPanel(LibraryControl);
            Expect(deck.Expanded && deck.BrowserFocus == "Home/10000" && deck.BrowserFavorites &&
                deck.BrowserQuery == "10000" && deck.BrowserCount == 1,"restore after switch");
            yield return Capture("favorites");
            yield return PanelKey(KeyCode.Escape);
            Debug.Log($"PROBE_SURFACE browser count={count} scroll={start:F2} selected={current.Info.Key} filter={deck.BrowserQuery} focus={deck.BrowserFocus}");
        }


        IEnumerator LibrarySurface()
        {
            var stage = current;
            yield return ClickPanel(PlayControl);
            yield return ClickPanel(WindowAction(0));
            foreach (int i in new[] { 2, 3, 5, 6 })
            {
                yield return ClickPanel(Pixel(Deck.PreferencesTab(i)));
                yield return Capture("group-"+i);
            }
            yield return ClickPanel(Pixel(Deck.PreferencesTab(4)));
            Expect(deck.Reporting && deck.AssetOverlay && !deck.MenuVisible && paused,"open resources from settings");
            yield return Capture("status");
            yield return ClickPanel(Pixel(Deck.AssetVerify));
            Expect(deck.CheckingLibrary,"start native verification");
            yield return PanelKey(KeyCode.Escape);
            yield return null;
            Expect(deck.Reporting && !deck.CheckingLibrary && deck.LastLibraryCheck == null,"cancel keeps status open");
            yield return ClickPanel(Pixel(Deck.AssetVerify));
            yield return Capture("verifying");
            double end = Time.realtimeSinceStartupAsDouble + 75;
            while (deck.CheckingLibrary && Time.realtimeSinceStartupAsDouble < end) yield return null;
            var result = deck.LastLibraryCheck;
            Expect(result?.Passed == true && result.Revision == library.RevisionId &&
                result.SceneCount == library.Scenes.Count && result.ObjectCount > 0, "verify current native library " + result?.Detail);
            yield return Capture("verified");
            yield return ClickPanel(Pixel(Deck.AssetOpen));
            Expect(deck.Folder != null,"open native folder field");
            yield return Capture("folder");
            yield return ClickPanel(Pixel(Deck.FolderCancel));
            Expect(deck.Reporting && deck.Folder == null && paused,"folder cancel returns to status");
            yield return ClickPanel(Pixel(Deck.AssetDismiss));
            Expect(!deck.AssetOverlay && paused && AudioListener.pause && stage == current,"close leaves the same paused scene");
            Debug.Log($"PROBE_SURFACE integrity revision={result?.Revision} scenes={result?.SceneCount} objects={result?.ObjectCount} passed={result?.Passed}");
        }

        IEnumerator AudioSurface()
        {
            var stage = current;
            var audio = stage.Audio;
            if (mute) yield return ClickPanel(Control(0));
            yield return new WaitForSecondsRealtime(.34f);
            yield return ClickPanel(PlayControl);
            yield return new WaitForSecondsRealtime(.14f);
            Expect(paused && AudioListener.pause && !mute,"pause and enable audible channel");
            var main = audio.Music.Current;
            var song = audio.Track;
            int held = main.timeSamples;
            var idle = stage.Actor.Lead.AnimationState.GetCurrent(0);
            double pose = idle.TrackTime;
            bool Frozen() => stage == current && paused && AudioListener.pause && Time.timeScale == 0 &&
                idle.TrackTime == pose && main == audio.Music.Current && held == main.timeSamples && song == audio.Track;
            yield return ClickPanel(WindowAction(0));
            var areaBox = Deck.PreferencesArea;
            var down = Pixel(areaBox.position + new Vector2(areaBox.width * .53f, Deck.PreferencesRow(4).center.y));
            var up = down - Vector2.up * (18 * Deck.UiScale);
            bool loading = deck.ShowLoading;
            yield return PanelEvent(EventType.MouseDown, down);
            yield return PanelEvent(EventType.MouseDrag, up);
            yield return PanelEvent(EventType.MouseUp, up);
            Expect(deck.ShowLoading == loading && deck.PanelOffset > 15 && Frozen(), "drag across switch scrolls without toggling");
            yield return PanelEvent(EventType.ScrollWheel,Pixel(areaBox),-3);
            Expect(deck.PanelOffset == 0, "return to playback settings top");
            IEnumerator Choose(int row, int item)
            {
                yield return ClickPanel(SettingControl(row));
                var box = deck.PickerBounds;
                yield return ClickPanel(Pixel(new Vector2(box.center.x,box.y + 26 + item * 39)));
            }
            string before = deck.Strings.Locale;
            yield return Choose(0,before == "en" ? 0 : 2);
            Expect(deck.Strings.Locale == (before == "en" ? "zh" : "en") && Frozen(),"language changed in place");
            yield return Choose(1,2);
            yield return Choose(2,3);
            Expect(deck.DefaultVoice == 2 && deck.DefaultCaption == 3 && (int)audio.Voice == 1 && (int)audio.Language == 2 && Frozen(),
                "voice and subtitle choices");
            yield return Capture("localized");
            yield return ClickPanel(Pixel(Deck.PreferencesTab(1)));
            var area = Deck.PreferencesArea;
            var track = Deck.SoundTrack(1);
            yield return ClickPanel(Pixel(area.position+new Vector2(track.x + track.width * .37f,track.center.y)));
            Expect(Mathf.Abs(deck.Levels[1] - .37f) < .01f && Frozen(),"change volume while paused");
            yield return PanelKey(KeyCode.Escape);
            Expect(!deck.Popup && Frozen(), "audio settings dismiss to the paused player");
            yield return ClickPanel(Control(1));
            yield return new WaitForSecondsRealtime(.35f);
            Expect(deck.Music.Visible && deck.Music.Expanded && Frozen(),"music sheet while paused");
            float width = Deck.UiWidth < 1024 ? 402 : Deck.UiWidth < 1360 ? 432 : 456;
            float height = Mathf.Min(804, Deck.UiHeight - (Deck.UiHeight < 620 ? 28 : 44));
            var panel = new Rect(Deck.UiWidth - width - 24,(Deck.UiHeight - height)/2,width,height);
            IEnumerator ClipAt(int index)
            {
                yield return ClickPanel(Pixel(new Vector2(panel.center.x,panel.y+359+50*index)));
                double end = Time.realtimeSinceStartupAsDouble + 5;
                while (audio.ChoosingSong && Time.realtimeSinceStartupAsDouble < end) yield return null;
                yield return new WaitForSecondsRealtime(.21f);
            }
            int active = library.Playlist().ToList().FindIndex(t => string.Equals(t.File,song?.File,System.StringComparison.OrdinalIgnoreCase));
            float visible = height - 404;
            Expect(active < 0 || active*50 >= deck.Music.Scroll && (active+1)*50 <= deck.Music.Scroll + visible + 1,
                "current track is visible on entry");
            yield return PanelEvent(EventType.ScrollWheel,Pixel(new Vector2(panel.center.x,panel.y+359)),-999);
            yield return ClipAt(1);
            var preview = audio.AuditionSource;
            if (!preview) { Expect(false,"music item starts paused preview"); yield break; }
            int start = preview.timeSamples;
            yield return new WaitForSecondsRealtime(.2f);
            int finish = preview.timeSamples;
            Expect(finish > start && !preview.mute && Frozen(),"only audition progresses");
            yield return Capture("preview");
            yield return ClickPanel(Pixel(new Vector2(panel.xMax - 73,panel.y + 229)));
            yield return null;
            Expect(!audio.AuditionSource && Frozen(),"end preview returns the original position");
            Debug.Log($"PROBE_SURFACE audio samples={start}/{finish} held={held}/{main.timeSamples} locale={deck.Strings.Locale} voice={audio.Voice} caption={audio.Language} volume={deck.Levels[1]:F2}");
            yield return ClipAt(0);
            var chosen = audio.AuditionTrack;
            yield return ClickPanel(Pixel(new Vector2(panel.xMax-94,panel.yMax-35)));
            yield return new WaitForSecondsRealtime(.15f);
            Expect(chosen != null && audio.SavedTrack == chosen && audio.Track == chosen && !audio.AuditionSource &&
                audio.Music.Current.timeSamples == 0 && paused && idle.TrackTime == pose,"save and stay paused");
            yield return ClickPanel(Pixel(new Vector2(panel.xMax-34,panel.y+29)));
            yield return new WaitForSecondsRealtime(.38f);
            Expect(!deck.Music.Visible && paused,"dismiss music");
            yield return ClickPanel(PlayControl);
            yield return new WaitForSecondsRealtime(.31f);
            Expect(!paused && audio.Music.Current.timeSamples > 0 && audio.Track == chosen && idle.TrackTime > pose,"resume chosen music");
            Debug.Log($"PROBE_SURFACE saved={chosen?.Id} resumed={audio.Music.Current.timeSamples} paused={paused}");
        }
    }
}
#endif
