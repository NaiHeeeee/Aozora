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
        IEnumerator CheckTray()
        {
            Expect(tray == null && !desktop.Active, "tray probe cannot install an icon or attach");
            Expect(TrayHost.CheckLifecycle(), "embedded executable icon, tooltip, native callbacks and shutdown");
            var home = current.Info;
            var other = library.Find("Home/10005");
            var story = library.Find("Scenario/9000200001");
            var menu = BuildTrayMenu();
            Expect(menu.Select(i => i.Id).SequenceEqual(new[] { 0, 0, TrayPause, mute ? TrayUnmute : TrayMute, 0, TrayQuit }) &&
                menu[0].Text != null && menu[1].Text != null && menu[4].Text == null && TrayHost.CheckMenu(menu), "empty tray without opening");
            deck.Favorite(home);
            deck.Favorite(story);
            deck.Favorite(other);
            deck.SetDefault(home);
            var captions = new System.Collections.Generic.HashSet<string>();
            foreach (var (code, pauseText, resumeText, muteText, unmuteText, backText, cancelText, quitText) in new[]
            {
                ("zh", "暂停", "继续", "静音", "取消静音", "返回窗口", "取消壁纸切换", "退出 晴窗 Aozora"),
                ("zh-TW", "暫停", "繼續", "靜音", "取消靜音", "返回視窗", "取消桌布切換", "退出 晴窗 Aozora"),
                ("ja", "一時停止", "再開", "ミュート", "ミュート解除", "ウィンドウに戻る", "壁紙への切り替えを中止", "Aozora を終了"),
                ("en", "Pause", "Resume", "Mute", "Unmute", "Return to window", "Cancel wallpaper switch", "Exit Aozora")
            })
            {
                Expect(deck.ChangeLanguage(library, code), "tray language " + code);
                menu = BuildTrayMenu();
                captions.Add(menu.Single(i => i.Id == TrayQuit).Text);
                Expect(menu.Select(i => i.Id).SequenceEqual(new[] { 0, 0, TrayDefault, 0, TrayPause, mute ? TrayUnmute : TrayMute, TrayQuit }) &&
                    menu[3].Text == backText && menu[4].Text == pauseText &&
                    menu[5].Text == (mute ? unmuteText : muteText) && menu[6].Text == quitText &&
                    menu[0].Children?.Length == 2 && menu[1].Text == null &&
                    menu[0].Children[0].Text == home.NameFor(code) && menu[0].Children[1].Text == other.NameFor(code) &&
                    TrayHost.CheckMenu(menu), "native localized home tray order " + code);
                pendingAutoWallpaper = true;
                var starting = BuildTrayMenu();
                Expect(starting.Any(i => i.Id == TrayLeave && i.Text == cancelText) && TrayHost.CheckMenu(starting),
                    "cancel pending wallpaper switch " + code);
                HandleTray(TrayLeave);
                Expect(!pendingAutoWallpaper && !wallpaperMode && !desktop.Active, "pending wallpaper canceled " + code);
                HandleTray(TrayPause);
                var stopped = BuildTrayMenu();
                HandleTray(TrayPause);
                Expect(paused && AudioListener.pause && stopped.Any(i => i.Id == TrayResume && i.Text == resumeText)
                    && TrayHost.CheckMenu(stopped), "localized resume and stale pause " + code);
                bool initialMute = mute;
                SetWallpaperMode(true);
                HandleTray(menu[5].Id);
                HandleTray(menu[5].Id);
                var wallpaper = BuildTrayMenu();
                Expect(wallpaper.Any(i => i.Id == TrayLeave && i.Text == backText) &&
                    wallpaper.Any(i => i.Id == (initialMute ? TrayMute : TrayUnmute) && i.Text == (initialMute ? muteText : unmuteText)) &&
                    TrayHost.CheckMenu(wallpaper), "wallpaper return and mute action " + code);
                HandleTray(TrayLeave);
                Expect(!wallpaperMode && !desktop.Active && paused && AudioListener.pause && initialMute != mute,
                    "return retains pause and mute " + code);
                HandleTray(wallpaper[5].Id);
                HandleTray(wallpaper[5].Id);
                Expect(mute == initialMute && paused, "restore mute state while paused " + code);
                Debug.Log($"PROBE_TRAY_ACTIONS locale={code} windowBack={menu[3].Id} pending={starting[3].Id} wallpaperBack={wallpaper[3].Id} muteAction={wallpaper[5].Text}");
                HandleTray(TrayResume);
                HandleTray(TrayResume);
                Expect(!paused && !AudioListener.pause, "stale resume ignored " + code);
            }
            Expect(captions.Count == 3, "two Chinese locales share the same Exit text");
            if (menu[0].Children?.Length != 2) yield break;
            var sceneItem = menu[0].Children[1];
            deck.Favorite(other);
            HandleTray(sceneItem.Id);
            Expect(pending == null && current.Info == home, "removed favorite cannot be launched");
            deck.Favorite(other);
            deck.Favorite(home);
            deck.Favorite(home);
            Replay();
            menu = BuildTrayMenu();
            Expect(menu.Select(i => i.Id).SequenceEqual(new[] { 0, 0, TraySkip, TrayDefault, 0, TrayPause, mute ? TrayUnmute : TrayMute, TrayQuit })
                && menu[0].Children[0].Text == other.NameFor(deck.Strings.Locale) && TrayHost.CheckMenu(menu),
                "skip offered during opening, re-added favorite last");
            Talk();
            menu = BuildTrayMenu();
            HandleTray(TrayPause);
            Expect(skipPrompt && !paused && AudioListener.pause && menu.Any(i => i.Id == 0 && i.Text == "Pause")
                && TrayHost.CheckMenu(menu), "skip prompt blocks a pending tray pause");
            ResolveSkip(false);
            bool wasMuted = mute;
            if (mute) HandleTray(TrayUnmute);
            SetWallpaperMode(true);
            yield return new WaitForSecondsRealtime(.12f);
            HandleTray(TrayPause);
            yield return new WaitForEndOfFrame();
            double frozen = current.Actor.Elapsed;
            HandleTray(TrayMute);
            Expect(wallpaperMode && paused && mute && TrayHost.CheckMenu(BuildTrayMenu()), "tray mute preserves pause");
            HandleTray(TrayLeave);
            yield return new WaitForSecondsRealtime(.15f);
            Expect(!wallpaperMode && !desktop.Active && paused && mute && AudioListener.pause && Time.timeScale == 0 &&
                current.Actor.Elapsed == frozen, "return to window holds mute and playback");
            Pause();
            yield return new WaitForSecondsRealtime(.15f);
            Expect(!paused && mute && !AudioListener.pause && Time.timeScale == 1 && current.Actor.Elapsed > frozen,
                "window resumes tray pause without changing mute");
            if (mute != wasMuted) HandleTray(TraySoundCommand);
            Debug.Log($"PROBE_TRAY_PLAYBACK frozen={frozen:F6} resumed={current.Actor.Elapsed:F6} muted={mute} restored={mute == wasMuted}");
            HandleTray(TraySkip);
            Expect(!current.Actor.Opening && !skipPrompt && !BuildTrayMenu().Any(i => i.Id == TraySkip), "skip removed after intro");
            yield return null;
            SetWallpaperMode(true);
            menu = BuildTrayMenu();
            HandleTray(menu[0].Children[0].Id);
            HandleTray(TrayPause);
            Expect(pending != null && !paused && TrayPlaybackCommand == 0,
                "scene loading blocks a pending tray pause");
            while (pending != null) yield return null;
            Expect(current.Info == other && wallpaperMode && mute == wasMuted && !skipPrompt, "wallpaper favorite switch");
            HandleTray(TrayDefault);
            while (pending != null) yield return null;
            Expect(current.Info == home && problem == null && wallpaperMode, "tray default");
            deck.SetDefault(story);
            HandleTray(TrayDefault);
            while (pending != null) yield return null;
            HandleTray(menu[0].Children[0].Id);
            Expect(pending == null && current.Info == story, "stale home menu cannot replace a story");
            menu = BuildTrayMenu();
            Expect(menu[0].Children?.Length == 1 && menu[0].Children[0].Text == story.NameFor(deck.Strings.Locale)
                && TrayHost.CheckMenu(menu), "only story favorites in story tray");
            deck.SetDefault(home);
            HandleTray(TrayDefault);
            while (pending != null) yield return null;
            HandleTray(TrayLeave);
            Expect(!wallpaperMode && !desktop.Active && !paused && !feedback.Active, "tray exit restores window state");
            Debug.Log($"PROBE_TRAY locales=4 groups=2 ordered=True contextual=True current={current.Info.Key} installed={tray != null} wallpaper={wallpaperMode}");
        }
    }
}
#endif
