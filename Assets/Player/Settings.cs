// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        enum SettingsPage { General, Graphic, Audio, Network, About, Desktop, Library }
        static readonly string[] UiCodes = { "zh", "zh-TW", "en", "ja" };
        static readonly string[] LanguageNames = { "简体中文", "繁體中文", "English", "日本語" };
        const string RateControl = "settings-fps";
        enum LanguageMenu { None, Interface, Voice, Caption }

        SettingsPage settingsPage;
        LanguageMenu languageMenu;
        LanguageMenu failedLanguage;
        internal int DefaultVoice { get; private set; }
        internal int DefaultCaption { get; private set; }
        string frameText = "60";
        GUIStyle dialogDetail;

        internal bool DebugFrames { get; private set; }

        internal void SetDebugFrames(bool enabled)
        {
            DebugFrames = enabled;
            if (remember) PlayerPrefs.SetInt("DebugFrames", enabled ? 1 : 0);
        }

        internal bool AutoSkip { get; private set; }
        internal bool RandomStartup { get; private set; }
        internal bool StartupFavorites { get; private set; }

        internal void SetRandomStartup(bool enabled, bool favorites)
        {
            RandomStartup = enabled;
            StartupFavorites = favorites;
            if (!remember) return;
            PlayerPrefs.SetInt("RandomStartup", enabled ? 1 : 0);
            PlayerPrefs.SetInt("StartupFavorites", favorites ? 1 : 0);
        }

        internal bool ShowLoading { get; private set; } = true;
        internal float GeneralScroll => settingsPage == SettingsPage.General ? settingsScroll : 0;
        internal int FrameRateMode { get; private set; } = 1;
        internal int FrameRateLimit { get; private set; } = 60;

        internal void SetAutoSkip(bool value)
        {
            AutoSkip = value;
            if (remember) PlayerPrefs.SetInt("AutoSkip", value ? 1 : 0);
        }

        internal void SetLoading(bool value)
        {
            ShowLoading = value;
            if (remember) PlayerPrefs.SetInt("ShowLoading", value ? 1 : 0);
        }

        internal bool ChangeLanguage(Library library, string code)
        {
            int index = Array.FindIndex(UiCodes, x => string.Equals(x, code, StringComparison.OrdinalIgnoreCase));
            if (index < 0) return false;
            if (Strings.Locale == UiCodes[index]) return true;
            var next = UiStrings.Load(UiCodes[index]);
            if (GuidePage != 0 && !HasGuide(next)) return false;
            Music?.Close();
            Music = new MusicPanel(this);
            InvalidateBrowser();
            Strings = next;
            noticeTitle = noticeDetail = null;
            if (remember) PlayerPrefs.SetString("Language", next.Locale);
            return true;
        }

        internal void ApplyFrameRate(bool load)
        {
            int mode = load ? PlayerPrefs.GetInt("FrameRateMode", 1) : 1;
            int limit = load ? PlayerPrefs.GetInt("FrameRateLimit", 60) : 60;
            ApplyRate(mode >= 0 && mode <= 2 ? mode : 1, limit > 0 ? limit : 60);
        }

        internal bool SetFrameRate(int mode, int limit)
        {
            if (mode < 0 || mode > 2 || limit <= 0) return false;
            if (mode == FrameRateMode && limit == FrameRateLimit) return true;
            ApplyRate(mode, limit);
            if (remember)
            {
                PlayerPrefs.SetInt("FrameRateMode", mode);
                PlayerPrefs.SetInt("FrameRateLimit", limit);
            }
            return true;
        }

        void ApplyRate(int mode, int limit)
        {
            FrameRateMode = mode;
            FrameRateLimit = limit;
            frameText = limit.ToString();
            ApplyRenderRate();
        }

        string Setting(string key, string fallback) =>
            Strings.Get("Options", key, fallback);

        string ShortcutLabel(string zh, string traditional, string en, string ja) => Strings.Locale switch
        {
            "zh-TW" => traditional, "en" => en, "ja" => ja, _ => zh
        };

        static void ApplyDialog(Stage stage, int voice, int caption)
        {
            if (stage.Info.Scenario) return;
            var audio = stage.Audio;
            audio.SetDialog(voice == 0 ? audio.Voice : (VoiceSource)(voice - 1),
                caption == 0 ? audio.Language : (CaptionLanguage)(caption - 1), audio.Subtitles);
        }

        internal void ApplyDialogDefaults(Stage stage) => ApplyDialog(stage, DefaultVoice, DefaultCaption);

        internal void SetDialogDefault(Stage stage, bool voice, int index)
        {
            if (index == (voice ? DefaultVoice : DefaultCaption)) return;
            ApplyDialog(stage, voice ? index : 0, voice ? 0 : index);
            if (voice) DefaultVoice = index;
            else DefaultCaption = index;
            if (remember) PlayerPrefs.SetInt(voice ? "DefaultVoice" : "DefaultCaption", index);
        }

        int LanguageIndex(LanguageMenu menu) => menu switch
        {
            LanguageMenu.Voice => DefaultVoice,
            LanguageMenu.Caption => DefaultCaption,
            _ => Mathf.Max(0, Array.FindIndex(UiCodes, x => x == Strings.Locale))
        };
    }
}
