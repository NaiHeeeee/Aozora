// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Item = LumaDeck.TrayHost.Item;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        TrayHost tray;
        const int TrayEnter = 1, TrayLeave = 2, TrayMute = 3, TraySkip = 4, TrayDefault = 5, TrayQuit = 6;
        const int TrayPause = 7, TrayResume = 8, TrayUnmute = 9;
        const int FirstFavorite = 100;
        readonly List<string> trayFavorites = new();

        bool TrayReady => current != null && pending == null && problem == null && !skipPrompt &&
            !deck.AssetOverlay && !deck.Expanded && !deck.Popup && deck.GuidePage == 0;

        int TrayPlaybackCommand => !TrayReady || wanted != null || LoadingVisible ? 0 : paused ? TrayResume : TrayPause;

        int TraySoundCommand => current == null && intro == null ? 0 : mute ? TrayUnmute : TrayMute;

        Item[] BuildTrayMenu()
        {
            string Text(string key, string fallback) => deck.Strings.Get("Tray", key, fallback);
            bool ready = TrayReady;
            var menu = new List<Item>();
            trayFavorites.Clear();
            if (ready)
            {
                bool story = current.Info.Scenario;
                var items = new List<Item>();
                foreach (var scene in library.Scenes.Where(s => s.Scenario == story && deck.IsFavorite(s))
                             .OrderBy(deck.FavoriteOrder))
                {
                    items.Add(new Item(scene.NameFor(deck.Strings.Locale), FirstFavorite + trayFavorites.Count));
                    trayFavorites.Add(scene.Key);
                }
                if (items.Count != 0)
                {
                    string title = story ? Text("StoryFavorites", "剧情动态背景收藏")
                        : Text("HomeFavorites", "记忆大厅收藏");
                    menu.Add(new Item(title, children: items.ToArray()));
                    menu.Add(new Item(null));
                }
                if (current.Actor.Opening) menu.Add(new Item(Text("SkipIntro", "跳过开场动画"), TraySkip));
            }
            menu.Add(new Item(Text("DefaultScene", "切换至默认角色"),
                ready && library.Find(deck.DefaultScene) != null ? TrayDefault : 0));
            bool entering = !wallpaperMode && (settling != null || pendingAutoWallpaper);
            var (leave, playback, sound, quit) = deck.Strings.Locale switch
            {
                "zh-TW" => (entering ? "取消桌布切換" : "返回視窗", paused ? "繼續" : "暫停",
                    mute ? "取消靜音" : "靜音", "退出 " + AppIdentity.Name),
                "en" => (entering ? "Cancel wallpaper switch" : "Return to window", paused ? "Resume" : "Pause",
                    mute ? "Unmute" : "Mute", "Exit " + AppIdentity.ShortName),
                "ja" => (entering ? "壁紙への切り替えを中止" : "ウィンドウに戻る", paused ? "再開" : "一時停止",
                    mute ? "ミュート解除" : "ミュート", AppIdentity.ShortName + " を終了"),
                _ => (entering ? "取消壁纸切换" : "返回窗口", paused ? "继续" : "暂停",
                    mute ? "取消静音" : "静音", "退出 " + AppIdentity.Name)
            };
            menu.Add(new Item(leave, wallpaperMode || entering ? TrayLeave : 0));
            menu.Add(new Item(playback, TrayPlaybackCommand));
            menu.Add(new Item(sound, TraySoundCommand));
            if (trayFavorites.Count == 0) menu.Add(new Item(null));
            menu.Add(new Item(quit, TrayQuit));
            return menu.ToArray();
        }

        void HandleTray(int command)
        {
            if (command == 0) return;
            if (command == TrayQuit)
            {
                if (check == null) Application.Quit();
                return;
            }
            if (command == TrayLeave || (command == TrayEnter && (wallpaperMode || settling != null)))
            {
                if (!wallpaperMode && settling == null && !pendingAutoWallpaper) return;
                settling = null;
                pendingAutoWallpaper = false;
                desktop.Dispose();
                if (!desktop.Active)
                {
                    if (wallpaperMode) SetWallpaperMode(false);
                    tray?.ReturnFocus();
                }
                return;
            }
            if (command is TrayMute or TrayUnmute)
            {
                if (command == TraySoundCommand) ToggleSound();
                return;
            }
            if (command is TrayPause or TrayResume)
            {
                // A window command may have changed playback while the native menu was open.
                if (command == TrayPlaybackCommand) Pause();
                return;
            }
            if (!TrayReady) return;
            if (command == TrayEnter) { EnterWallpaper(DesktopHost.Displays()); return; }
            if (command == TraySkip)
            {
                if (current.Actor.Opening) current.Actor.Skip();
                return;
            }

            SceneInfo next;
            if (command == TrayDefault) next = library.Find(deck.DefaultScene);
            else
            {
                int slot = command - FirstFavorite;
                if ((uint)slot >= trayFavorites.Count) return;
                next = library.Find(trayFavorites[slot]);
                if (next == null || next.Scenario != current.Info.Scenario || !deck.IsFavorite(next)) return;
            }
            if (next == null || next.Key == current.Info.Key) return;
            if (!wallpaperMode) Request(next);
            else
            {
                rotationElapsed = 0;
                LoadWallpaperScene(next);
            }
        }
    }
}
