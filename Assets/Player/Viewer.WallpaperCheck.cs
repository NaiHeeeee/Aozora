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
        [System.Serializable]
        sealed class WallpaperSnapshot
        {
            public string run;
            public bool[] present;
            public int[] values;
            public string[] texts;
            public float seconds;
        }

        // Backup and cleanup run with remember=false, before startup writes or after the final time flush.
        bool WallpaperPreferences(string phase)
        {
            const string marker = "WallpaperCheck.Before", clock = "Home/10088/seconds";
            var run = Arg("--wallpaper-session");
            if (string.IsNullOrEmpty(run) || current.Info.Key != "Home/10088") return false;
            string[] numbers = { "AutoWallpaper", "ReattachWallpaper", "RotateWallpaper", "RotateMinutes", "RotateMode",
                "ShowCoverInfo", "CheckAllDisplays", "BlockCovered", "SuppressDialog", "WallpaperFx", "OffsetX", "OffsetY" };
            string[] texts = { "MonitorId", "MonitorName", "Last", "Source", "Installation" };
            var keys = numbers.Concat(texts).Append(clock).ToArray();
            string Snapshot() => JsonUtility.ToJson(new WallpaperSnapshot
            {
                run = run, present = keys.Select(PlayerPrefs.HasKey).ToArray(),
                values = numbers.Select(k => PlayerPrefs.GetInt(k)).ToArray(),
                texts = texts.Select(k => PlayerPrefs.GetString(k)).ToArray(),
                seconds = PlayerPrefs.GetFloat(clock)
            });
            if (phase == "backup")
            {
                if (PlayerPrefs.HasKey(marker)) return false;
                string before = Snapshot();
                PlayerPrefs.SetString(marker, before);
                PlayerPrefs.Save();
                if (PlayerPrefs.GetString(marker) != before) return false;
                // Start from default desktop controls even if the test product had saved settings.
                foreach (var key in numbers) PlayerPrefs.DeleteKey(key);
                PlayerPrefs.DeleteKey("MonitorId");
                PlayerPrefs.DeleteKey("MonitorName");
                PlayerPrefs.Save();
            }
            else
            {
                if (!PlayerPrefs.HasKey(marker)) return false;
                string before = PlayerPrefs.GetString(marker);
                var saved = JsonUtility.FromJson<WallpaperSnapshot>(before);
                if (saved == null || saved.run != run || saved.present?.Length != keys.Length ||
                    saved.values?.Length != numbers.Length || saved.texts?.Length != texts.Length) return false;
                if (phase != "cleanup") return true;
                for (int i = 0; i < keys.Length; i++)
                {
                    if (!saved.present[i]) PlayerPrefs.DeleteKey(keys[i]);
                    else if (i < numbers.Length) PlayerPrefs.SetInt(keys[i], saved.values[i]);
                    else if (keys[i] == clock) PlayerPrefs.SetFloat(clock, saved.seconds);
                    else PlayerPrefs.SetString(keys[i], saved.texts[i - numbers.Length]);
                }
                PlayerPrefs.Save();
                if (Snapshot() != before) return false;
                PlayerPrefs.DeleteKey(marker);
                PlayerPrefs.Save();
            }
            Debug.Log($"PROBE_WALL_PREFS phase={phase} keys={keys.Length} verified=True");
            return true;
        }

        IEnumerator CheckWallpaper(string phase)
        {
            if (Application.productName != AppIdentity.TestName || check == null || desktop.Active ||
                remember != (phase is "write" or "restore"))
            {
                Expect(false, "isolated wallpaper test product required");
                yield break;
            }
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.4f);
            Debug.Log($"PROBE_WALLPAPER phase={phase} size={Screen.width}x{Screen.height} remember={remember}");
            if (phase == "tray") { yield return CheckTray(); yield break; }
            if (phase == "monitor") { yield return CheckMonitor(); yield break; }
            if (phase == "input") { yield return CheckWallpaperInput(); yield break; }
            if (phase == "rotation") { yield return CheckRotation(); yield break; }
            if (phase is "backup" or "write" or "restore" or "cleanup")
            {
                bool ok = WallpaperPreferences(phase);
                Expect(ok, "wallpaper preference snapshot ownership and verification " + phase);
                if (!ok || phase is "backup" or "cleanup") yield break;
            }
            else if (phase != "flow")
            {
                Expect(false, "known wallpaper phase");
                yield break;
            }
            var available = DesktopHost.Displays();
            Expect(available.Length > 0 && available[0].Primary, "Windows has a primary display");
            if (available.Length == 0) yield break;
            bool Saved() => deck.AutoWallpaper && deck.ReattachWallpaper && deck.MonitorId == available[0].Id &&
                deck.ResolveMonitor(available, out var selected) && selected.Id == available[0].Id &&
                deck.RotateWallpaper && deck.RotateMinutes == 7 && deck.RotateMode == 3 &&
                deck.ShowCoverInfo && deck.CheckAllDisplays && !deck.BlockCovered && deck.SuppressDialog &&
                !deck.WallpaperFx && deck.OffsetX == 12 && deck.OffsetY == -8;
            if (phase == "restore")
            {
                Expect(Saved(), "wallpaper options survive restart");
                Expect(!desktop.Active && !wallpaperMode && pendingAutoWallpaper, "startup intent isolated from real desktop");
                AdvanceWallpaperEntry(false, Time.realtimeSinceStartupAsDouble);
                Expect(!pendingAutoWallpaper && problem == null && !desktop.Active, "startup display resolved once");
                Debug.Log($"PROBE_STARTUP_SCREEN resolved={problem == null} realDesktop={desktop.Active}");
                yield break;
            }

            IEnumerator Edit(int row, string value)
            {
                var center = SettingControl(row);
                var half = Pixel(Vector2.right * (Deck.PreferencesInput(row).width / 2 - 4));
                yield return PanelEvent(EventType.MouseDown, center - half);
                yield return PanelEvent(EventType.MouseDrag, center + half);
                yield return PanelEvent(EventType.MouseUp, center + half);
                foreach (var c in value) yield return PanelKey(KeyCode.None, c);
                yield return PanelKey(KeyCode.Return, '\n');
            }
            IEnumerator Page(string name, int first)
            {
                var area = Deck.PreferencesArea;
                float end = Mathf.Max(0, Deck.PreferencesRow(12).yMax - area.height);
                float offset = Mathf.Min(Deck.PreferencesRow(first).y, end);
                yield return PanelEvent(EventType.ScrollWheel, Pixel(area), (offset - deck.PanelOffset) * .03f);
                Expect(Mathf.Abs(deck.PanelOffset - offset) < .1f, "scroll " + name);
                if (phase != "flow") yield break;
                foreach (var code in new[] { "zh", "zh-TW", "ja", "en" })
                {
                    Expect(deck.ChangeLanguage(library, code), "wallpaper language " + code);
                    yield return Capture("wallpaper-" + name + "-" + code);
                }
            }
            yield return ClickPanel(WindowAction(0));
            yield return new WaitForSecondsRealtime(.4f);
            yield return ClickPanel(Pixel(Deck.PreferencesTab(3)));
            yield return Page("rotation", 2);
            yield return ClickPanel(SettingControl(3));
            yield return Edit(4, "7");
            yield return Edit(4, "0");
            Expect(deck.RotateWallpaper && deck.RotateMinutes == 7, "rotate on and reject zero interval");
            for (int mode = 0; mode < 4; mode++)
            {
                yield return ClickPanel(SettingControl(5));
                Expect(deck.PickerVisible(5), "open rotation choices");
                yield return ClickPanel(PickerOption(mode));
                Expect(!deck.PickerVisible(5) && deck.RotateMode == mode, "choose rotation " + mode);
            }
            yield return Page("monitor", 0);
            yield return ClickPanel(SettingControl(1));
            yield return ClickPanel(SettingControl(2));
            yield return ClickPanel(SettingControl(0));
            Expect(deck.MonitorListVisible, "open display menu");
            if (phase == "flow") yield return Capture("monitor-list");
            yield return ClickPanel(PickerOption(1));
            Expect(!deck.MonitorListVisible && deck.MonitorId == available[0].Id, "choose first display");
            Expect(deck.AutoWallpaper && deck.ReattachWallpaper && !pendingAutoWallpaper, "settings apply on next launch only");
            yield return Page("cover", 5);
            yield return ClickPanel(SettingControl(6));
            yield return ClickPanel(SettingControl(7));
            yield return ClickPanel(SettingControl(8));
            yield return Page("pointer", 9);
            yield return ClickPanel(SettingControl(9));
            yield return ClickPanel(SettingControl(10));
            yield return Edit(11, "12");
            yield return Edit(12, "-8");
            Debug.Log($"PROBE_WALL_SETTINGS minutes={deck.RotateMinutes} mode={deck.RotateMode} info={deck.ShowCoverInfo} displays={deck.CheckAllDisplays} block={deck.BlockCovered} dialogOff={deck.SuppressDialog} fx={deck.WallpaperFx} offsets={deck.OffsetX},{deck.OffsetY}");
            Expect(Saved(), "all thirteen wallpaper settings");
            yield return ClickPanel(Pixel(Deck.DismissSettings));
            Expect(!deck.SettingsVisible && !desktop.Active, "editing options does not attach");
        }

        IEnumerator CheckWallpaperInput()
        {
            bool list = DesktopHost.CheckDesktopList();
            Debug.Log($"PROBE_DESKTOP_LIST supported={list}");
            Expect(list, "native list item, label, boundary and empty space");
            var pointer = current.Pointer;
            Vector2 Project(BoxCollider box) => lens.WorldToScreenPoint(box.transform.TransformPoint(box.center));
            Vector2 body = Project(pointer.Bodies[0]);
            var hair = pointer.Zones.Single(box => box.name == "HairPatIK");
            var ik = hair.GetComponent<SpineDragIK>();
            var pat = Project(hair);
            Expect(new Rect(0, 0, Screen.width, Screen.height).Contains(body) &&
                new Rect(0, 0, Screen.width, Screen.height).Contains(pat), "wallpaper touch points visible");
            void Sample(Vector2 p, bool down, bool free = true) => WallpaperPointer(free, p, down);
            void Tap()
            {
                Sample(body, false);
                Sample(body, true);
                Sample(body, false);
            }
            SetWallpaperMode(true);
            int last = lastUserTalkFrame;
            Sample(body, true);
            Sample(body, false);
            Expect(lastUserTalkFrame == last && !feedback.Active, "ignore press already held on entry");
            Sample(body, true, false);
            Sample(body, true);
            Sample(body, false);
            Expect(lastUserTalkFrame == last && !feedback.Active, "ignore drag from foreground");
            Sample(body, false);
            Sample(body, true);
            bool started = wallHeld && feedback.Active;
            OnApplicationFocus(false);
            bool canceled = !wallArmed && !wallHeld && !feedback.Active;
            OnApplicationFocus(true);
            Sample(body, true);
            Sample(body, false);
            bool ignored = lastUserTalkFrame == last && !feedback.Active && !wallHeld;
            Debug.Log($"PROBE_FOCUS_WALL started={started} canceled={canceled} ignored={ignored}");
            Expect(started && canceled && ignored, "focus loss cancels wallpaper input until release");
            deck.SuppressDialog = true;
            feedbackBackdrop = Color.black;
            deck.OffsetX = -12;
            deck.OffsetY = 8;
            Sample(new Vector2(300, 400), false);
            Sample(new Vector2(300, 400), true);
            Sample(new Vector2(700, 400), true);
            yield return Capture("wall-fx", validate: false);
            float Signal()
            {
                var frame = ReadFrame();
                float blue = frame.GetPixel(575, 392).b;
                Expect(frame.GetPixel(575, 400).b < .6f, "no trail core at uncorrected position");
                Destroy(frame);
                return blue;
            }
            float visible = Signal();
            deck.WallpaperFx = false;
            Sample(new Vector2(710, 400), true);
            yield return Capture("wall-fx-off", validate: false);
            float hidden = Signal();
            deck.WallpaperFx = true;
            Sample(new Vector2(720, 400), true);
            Expect(!feedback.Active && visible > .7f && hidden < .01f, "offset trail visible, cleared and no false restart");
            Debug.Log($"PROBE_WALL_FX visible={visible:F3} hidden={hidden:F3}");
            Sample(new Vector2(720, 400), false);
            deck.OffsetX = deck.OffsetY = 0;
            feedbackBackdrop = null;
            Tap();
            Expect(feedback.Active && lastUserTalkFrame == last && pointer.TapsEnabled, "disable dialog only for wallpaper");
            yield return Capture("wall-tap");
            Sample(pat, true);
            yield return new WaitForSeconds(ik.TriggerDelay + .08f);
            Sample(pat, true);
            Expect(pointer.Dragging && pointer.Target == ik, "wallpaper long press with suppressed dialogue");
            for (int i = 1; i <= 8; i++)
            {
                yield return null;
                Sample(pat + new Vector2(i * 14, -i * 8), true);
            }
            var moved = Vector3.Distance(ik.Bone.localPosition, ik.OrigLocalPos);
            Expect(moved > .001f, "drag moved bone");
            yield return Capture("wall-drag");
            Sample(pat, true, false);
            Expect(!pointer.Dragging && lastUserTalkFrame == last && !feedback.Active, "leaving blank desktop cancels");
            double end = Time.realtimeSinceStartupAsDouble + 4;
            while (pointer.Target && Time.realtimeSinceStartupAsDouble < end)
            {
                yield return null;
                Sample(pat, false, false);
            }
            Expect(!pointer.Target && Vector3.Distance(ik.Bone.localPosition, ik.OrigLocalPos) < .001f, "return to rest while blocked");
            deck.SuppressDialog = false;
            deck.OffsetX = 12;
            deck.OffsetY = -8;
            Sample(body, false);
            Sample(body, true);
            Expect(Vector2.Distance(mouseDown, body + new Vector2(12, 8)) < .01f, "top left coordinate correction");
            Sample(body, false, false);
            deck.OffsetX = deck.OffsetY = 0;
            deck.WallpaperFx = false;
            deck.CoverState = DesktopHost.Cover.Partial;
            Tap();
            Expect(lastUserTalkFrame == last, "block covered input");
            deck.BlockCovered = false;
            Tap();
            Expect(lastUserTalkFrame == Time.frameCount && !feedback.Active, "allow exposed area, FX disabled");
            deck.CoverState = DesktopHost.Cover.None;
            last = lastUserTalkFrame;
            yield return null;
            current.Toggle(Stage.Option.Tap);
            Tap();
            Expect(lastUserTalkFrame == last, "respect per-character setting");
            current.Toggle(Stage.Option.Tap);
            Replay();
            Tap();
            Expect(!skipPrompt && current.Actor.Opening && !paused, "no inaccessible skip dialog");
            SetWallpaperMode(false);
            Debug.Log($"PROBE_WALL_INPUT moved={moved:F5} restored={!pointer.Target} taps={pointer.TapsEnabled} drags={pointer.DragsEnabled}");
            Expect(!desktop.Active && !feedback.Active && pointer.TapsEnabled && pointer.DragsEnabled, "wallpaper exit");
        }

        IEnumerator CheckRotation()
        {
            var home = current.Info;
            var one = library.Find("Home/10000");
            var two = library.Find("Home/10001");
            var story = library.Find("Scenario/9000200001");
            deck.RotateWallpaper = true;
            deck.RotateMinutes = 1;
            deck.RotateMode = 1;
            Expect(deck.RotationChoice(library, false, home, home.Id) == library.Scenes.First(s => !s.Scenario && s.Id > home.Id),
                "next home");
            var tail = library.Scenes.Last(s => !s.Scenario);
            Expect(deck.RotationChoice(library, false, tail, tail.Id) == one, "sequential wrap");
            deck.RotateMode = 0;
            for (int i = 0; i < 40; i++)
            {
                var item = deck.RotationChoice(library, true, story, story.Id);
                Expect(item.Scenario && item != story, "random stays in category");
            }
            deck.Favorite(story);
            deck.Favorite(home);
            deck.RotateMode = 2;
            Expect(deck.RotationChoice(library, false, home, home.Id) == null, "no other home favorite");
            deck.Favorite(one);
            Expect(deck.RotationChoice(library, false, home, home.Id) == one, "random favorites");
            deck.Favorite(two);
            deck.RotateMode = 3;
            SetWallpaperMode(true);
            TickRotation(59.9);
            Pause();
            TickRotation(100);
            Expect(pending == null && current.Info == home, "pause holds rotation timer");
            Pause();
            TickRotation(.11);
            Expect(pending?.Info == one, "first rotation at deadline");
            SetWallpaperMode(false);
            while (pending != null) yield return null;
            Expect(current.Info == home && problem == null, "exit cancels pending rotation");
            SetWallpaperMode(true);
            TickRotation(60);
            Expect(pending?.Info == one, "entry resets interval");
            if (pending != null) pending.BeforePrefabForCheck = () => throw new System.IO.InvalidDataException("rotation fixture");
            while (pending != null) yield return null;
            Expect(current.Info == home && problem == null, "failed automatic load retains current scene");
            TickRotation(180);
            Expect(pending?.Info == two, "advance past failed scene once");
            while (pending != null) yield return null;
            Expect(current.Info == two && problem == null && !paused, "commit next available favorite");
            SetWallpaperMode(false);
            yield return Capture("wall-next");
            Request(story);
            while (pending != null) yield return null;
            var other = library.Scenes.First(s => s.Scenario && s != story);
            deck.Favorite(other);
            SetWallpaperMode(true);
            double started = Time.unscaledTimeAsDouble;
            double elapsed = 0;
            while (pending == null && current.Info == story && elapsed < 63)
            {
                yield return null;
                TickRotation(Time.unscaledDeltaTime);
                elapsed = Time.unscaledTimeAsDouble - started;
            }
            Debug.Log($"PROBE_ROTATION_CLOCK elapsed={elapsed:F3} pending={pending?.Info.Key}");
            Expect(elapsed >= 59.99 && elapsed < 63 && pending?.Info == other, "one minute unscaled timer");
            while (pending != null) yield return null;
            Expect(current.Info == other && current.Info.Scenario && problem == null, "scenario category on re-entry");
            SetWallpaperMode(false);
            Debug.Log($"PROBE_ROTATION home={two.Key} story={current.Info.Key} desktop={desktop.Active}");
        }
    }
}
#endif
