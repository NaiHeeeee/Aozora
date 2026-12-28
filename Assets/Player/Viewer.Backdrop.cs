// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using UnityEngine;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        Texture2D vignette;
        bool blockingScene;

        void LateUpdate()
        {
#if !LUMA_PORTABLE
            // Hidden test windows still need explicit camera rendering.
            if (surface) { lens.Render(); return; }
#endif
            if (deck == null) return;
            deck.UpdateMenu();
            bool blocked = !wallpaperMode && deck.GuidePage == 0 && !deck.AssetOverlay &&
                (deck.MenuVisible || deck.Expanded);
            if (blocked && !blockingScene) CancelGesture();
            blockingScene = blocked;
        }

        void DrawBackdrop()
        {
            if (Event.current.type != EventType.Repaint) return;
            float opacity = deck.MenuVisible ? deck.MenuFade : 1;
            var full = new Rect(0, 0, Screen.width, Screen.height);
            if (opacity <= 0) return;
            if (!vignette)
            {
                vignette = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    float r = new Vector2(x - 63.5f, y - 63.5f).magnitude / 128;
                    vignette.SetPixel(x, y, new Color(0, 0, 0, Mathf.SmoothStep(0, .392f, (r - .3f) / .1f)));
                }
                vignette.Apply(false, true);
            }
            GUI.DrawTexture(full, vignette, ScaleMode.StretchToFill, true, 0, new Color(1, 1, 1, opacity), 0, 0);
        }
    }
}
