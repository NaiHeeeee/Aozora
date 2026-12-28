// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        static readonly (string Key, string Title)[] SoundRows =
        {
            ("Master", "主音量"),
            ("Music", "背景音乐音量"),
            ("Voice", "语音音量"),
            ("Effects", "音效音量"),
            ("Ambient", "环境音音量"),
            ("Interface", "UI 音效音量")
        };

        float settingsScroll;

        internal float AudioScroll => settingsPage == SettingsPage.Audio ? settingsScroll : 0;
        internal bool AudioSettingsVisible => settings && settingsPage == SettingsPage.Audio;

        void ResetSettingsScroll()
        {
            settingsScroll = 0;
        }

        internal int CoverMute { get; private set; }

        internal void SetCoverMute(int mode)
        {
            if (mode == CoverMute) return;
            CoverMute = mode;
            nextCoverage = 0;
            if (remember) PlayerPrefs.SetInt("CoverMute", mode);
        }
    }
}
