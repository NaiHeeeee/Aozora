// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System.Collections.Generic;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        static readonly string[] CaptionCodes = { "JP", "KR", "EN", "TH", "TC", "SC" };
        static readonly string[] VoiceCodes = { "JP", "KR", "SC" };
        readonly HashSet<string> favorites = new();
        readonly List<string> favoriteOrder = new();
        internal readonly DockArt Art = new();
        readonly GUIContent labelContent = new();
        internal string DefaultScene { get; private set; }
        internal MusicPanel Music { get; private set; }
        bool menu, favoritesOnly, remember;
        Stage shown;
        float started;
        internal bool Popup => menu || Music?.Visible == true || ResourcesOpen;
        static float DockScale => Screen.height / 720f;
        const float RestoreDuration = .4f, RestoreDelay = 3f;
        float restoreStarted = float.NegativeInfinity;
        const float DockDuration = .25f;
        float Age => Time.unscaledTime - started;
        internal void RestartDock() => shown = null;
        static Rect Center(float x, float y, float width, float height = 0)
        {
            if (height == 0) height = width;
            return new Rect(x - width / 2, y - height / 2, width, height);
        }

        internal void SetLibrary(Library library, bool save)
        {
            Music?.Close();
            remember = save;
            LoadBrowser(library);
            LoadStartup();
            if (save)
            {
                LoadWallpaperOptions();
                int policy = PlayerPrefs.GetInt("CoverMute");
                CoverMute = policy >= 0 && policy <= 2 ? policy : 0;
            }
            favorites.Clear();
            favoriteOrder.Clear();
            DefaultScene = null;
            AutoSkip = save && PlayerPrefs.GetInt("AutoSkip") == 1;
            DebugFrames = save && PlayerPrefs.GetInt("DebugFrames") == 1;
            RandomStartup = save && PlayerPrefs.GetInt("RandomStartup") == 1;
            StartupFavorites = save && PlayerPrefs.GetInt("StartupFavorites") == 1;
            ShowLoading = !save || PlayerPrefs.GetInt("ShowLoading", 1) == 1;
            int voice = save ? PlayerPrefs.GetInt("DefaultVoice") : 0;
            int caption = save ? PlayerPrefs.GetInt("DefaultCaption") : 0;
            DefaultVoice = voice >= 0 && voice <= VoiceCodes.Length ? voice : 0;
            DefaultCaption = caption >= 0 && caption <= CaptionCodes.Length ? caption : 0;
            if (save)
            {
                favoriteOrder.AddRange(PlayerPrefs.GetString("FavoriteOrder").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries));
                DefaultScene = library.Find(PlayerPrefs.GetString("DefaultScene"))?.Key;
                foreach (var item in library.Scenes)
                    if (PlayerPrefs.GetInt(item.Key + "/favorite") == 1) favorites.Add(item.Key);
            }
            dialogDetail = null;
            guideText = null;
            Music = new MusicPanel(this);
        }

        internal void ClosePanels()
        {
            CloseManagement();
            menu = settings = false;
            StopSettingsInput();
            Music?.Close();
        }

        // Older favorites have no saved position. Stable sorting keeps those in library order.
        internal int FavoriteOrder(SceneInfo scene) => favoriteOrder.IndexOf(scene.Key);

        internal void Favorite(SceneInfo scene)
        {
            bool add = favorites.Add(scene.Key);
            if (!add) favorites.Remove(scene.Key);
            favoriteOrder.Remove(scene.Key);
            if (add) favoriteOrder.Add(scene.Key);
            if (!remember) return;
            PlayerPrefs.SetInt(scene.Key + "/favorite", add ? 1 : 0);
            PlayerPrefs.SetString("FavoriteOrder", string.Join(",", favoriteOrder));
        }

        internal void SetDefault(SceneInfo scene)
        {
            DefaultScene = DefaultScene == scene.Key ? null : scene.Key;
            if (remember) PlayerPrefs.SetString("DefaultScene", DefaultScene ?? "");
        }

        static bool MuteShortcut(Event e) =>
            e.type == EventType.KeyDown && e.keyCode == KeyCode.M && !e.control && !e.alt && !e.command;

        static float Slide(float age, float duration = DockDuration, float overshoot = 1.5f)
        {
            float t = Mathf.Clamp01(age / duration);
            return (1 - t) * (1 - t) * (1 - (1 + overshoot) * t);
        }
    }
}
