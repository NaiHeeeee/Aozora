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
        bool settings;
        float opened, closing = -1;
        internal bool MenuVisible => menu;
        internal bool SettingsVisible => settings;
        float EntranceTime => (closing < 0 ? Time.unscaledTime : closing) - opened;
        internal float MenuFade => Mathf.Clamp01(EntranceTime / .2f)
            * (closing < 0 ? 1 : 1 - Mathf.Clamp01((Time.unscaledTime - closing) / .3f));

        internal void OpenMenu(bool showSettings = false)
        {
            if (menu && closing < 0 && settings == showSettings) return;
            ClosePanels();
            menu = true;
            settings = showSettings;
            if (settings) SelectPage(SettingsPage.General);
            opened = Time.unscaledTime;
            closing = -1;
        }

        internal void ReturnFromMenu()
        {
            if (settings)
            {
                CloseManagement();
                settings = false;
            }
            else if (closing < 0) closing = Time.unscaledTime;
        }

        internal void UpdateMenu()
        {
            if (menu && closing >= 0 && Time.unscaledTime - closing >= .4f)
                ClosePanels();
        }
    }
}
