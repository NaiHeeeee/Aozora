// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Linq;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        internal bool RotateWallpaper, ShowCoverInfo, CheckAllDisplays, SuppressDialog;
        internal bool BlockCovered = true, WallpaperFx = true;
        internal int RotateMinutes = 5, RotateMode, OffsetX, OffsetY;
        internal DesktopHost.Cover CoverState;
        internal bool AutoWallpaper, ReattachWallpaper;
        internal string MonitorId { get; private set; } = "";
        string monitorName;
        DesktopHost.Display[] monitors = Array.Empty<DesktopHost.Display>();
        double nextMonitors;
        internal string MissingMonitor => ShortcutLabel(
            "找不到所选显示器。请在设置中重新选择显示器。", "找不到所選的顯示器。請在設定中重新選擇顯示器。",
            "Display unavailable. Select a display in Settings.", "指定のディスプレイが見つかりません。設定で選び直してください。");

        int MonitorIndex
        {
            get
            {
                if (MonitorId == "") return 0;
                for (int i = 0; i < monitors.Length; i++)
                    if (string.Equals(monitors[i].Id, MonitorId, StringComparison.OrdinalIgnoreCase) && MatchesModel(monitors[i])) return i + 1;
                return -1;
            }
        }

        string MonitorLabel(int i) => i < 0 ? ShortcutLabel("未连接", "未連線", "Disconnected", "未接続") :
            i == 0 ? "Auto" : $"Monitor {i}";

        bool MatchesModel(DesktopHost.Display screen) => MonitorId == "" || string.IsNullOrEmpty(monitorName) || monitorName == screen.Name;

        internal bool ResolveMonitor(DesktopHost.Display[] screens, out DesktopHost.Display selected) =>
            DesktopHost.TryDisplay(screens, MonitorId, out selected) && MatchesModel(selected);

        void SelectMonitor(int index)
        {
            MonitorId = index == 0 ? "" : monitors[index - 1].Id;
            monitorName = index == 0 ? "" : monitors[index - 1].Name;
            if (!remember) return;
            PlayerPrefs.SetString(nameof(MonitorId), MonitorId);
            PlayerPrefs.SetString("MonitorName", monitorName);
        }

        void RefreshMonitors(DesktopHost.Display[] screens)
        {
            if (!DesktopHost.SameLayout(monitors, screens))
            {
                monitors = screens;
            }
            nextMonitors = Time.unscaledTimeAsDouble + 1;
        }

        const string MinutesField = "wall-minutes", XField = "wall-x", YField = "wall-y";
        string minutesText, offsetXText, offsetYText;

        void LoadWallpaperOptions()
        {
            AutoWallpaper = PlayerPrefs.GetInt(nameof(AutoWallpaper)) == 1;
            ReattachWallpaper = PlayerPrefs.GetInt(nameof(ReattachWallpaper)) == 1;
            MonitorId = PlayerPrefs.GetString(nameof(MonitorId), "");
            monitorName = PlayerPrefs.GetString("MonitorName", "");
            RotateWallpaper = PlayerPrefs.GetInt(nameof(RotateWallpaper)) == 1;
            RotateMinutes = PlayerPrefs.GetInt(nameof(RotateMinutes), 5);
            if (RotateMinutes <= 0) RotateMinutes = 5;
            RotateMode = PlayerPrefs.GetInt(nameof(RotateMode));
            if (RotateMode < 0 || RotateMode > 3) RotateMode = 0;
            ShowCoverInfo = PlayerPrefs.GetInt(nameof(ShowCoverInfo)) == 1;
            CheckAllDisplays = PlayerPrefs.GetInt(nameof(CheckAllDisplays)) == 1;
            BlockCovered = PlayerPrefs.GetInt(nameof(BlockCovered), 1) != 0;
            SuppressDialog = PlayerPrefs.GetInt(nameof(SuppressDialog)) == 1;
            WallpaperFx = PlayerPrefs.GetInt(nameof(WallpaperFx), 1) != 0;
            OffsetX = PlayerPrefs.GetInt(nameof(OffsetX));
            OffsetY = PlayerPrefs.GetInt(nameof(OffsetY));
        }

        internal SceneInfo RotationChoice(Library library, bool scenario, SceneInfo current, long after)
        {
            var options = library.Scenes.Where(s => s.Scenario == scenario && s.Key != current.Key &&
                (RotateMode < 2 || IsFavorite(s))).ToArray();
            if (options.Length == 0) return null;
            if (RotateMode == 0 || RotateMode == 2) return options[picker.Next(options.Length)];
            return options.FirstOrDefault(s => s.Id > after) ?? options[0];
        }
    }
}
