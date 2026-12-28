// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using UnityEngine;

namespace LumaDeck
{
    // Tools/IconArt/Export.py packs the SVG artwork in this order.
    internal enum UiIcon
    {
        Tap, Picture, Subtitle, Voice, Album, Camera, Library, Play, Pause,
        Replay, Wallpaper, Sound, Mute, Settings, Maximize, Restore, Hide, Heart,
        HeartOff, Previous, Next, Close, Back, Search, Filter, Random, Clear,
        Check, Warning, Info, Folder, Refresh, Download, Home, Story, Star,
        Pin, Eye, Drag, Rotate, Reset, Mirror, Language, Display, Power,
        Shield, Network, Clock, More, Save, Lock, MusicNote, Left, Right
    }

    internal static class UiArt
    {
        const int Columns = 9;
        const int Rows = 6;
        const int Tile = 112;
        const int Width = Columns * Tile;
        const int Height = Rows * Tile + 3 * (Tile / 2);
        static Texture2D atlas;
        static Texture2D dock;
        static bool unavailable;

        internal static bool Ready
        {
            get
            {
                if (!atlas && !unavailable)
                {
                    atlas = Resources.Load<Texture2D>("LumaDeckUiAtlas");
                    unavailable = !atlas || atlas.width != Width || atlas.height != Height;
                }
                return !unavailable;
            }
        }

        internal static bool DockReady
        {
            get
            {
                if (!dock) dock = Resources.Load<Texture2D>("LumaDeckDock");
                return dock && dock.width == 512 && dock.height == 128;
            }
        }

        internal static void DrawDock(Rect rect, int slot)
        {
            if (Event.current.type == EventType.Repaint && DockReady)
                GUI.DrawTextureWithTexCoords(rect, dock, new Rect(slot * .25f, 0, .25f, 1));
        }

        static Rect TileUv(UiIcon icon, bool compact)
        {
            int cell = compact ? Tile / 2 : Tile;
            int columns = compact ? Columns * 2 : Columns;
            int x = (int)icon % columns * cell;
            int top = (compact ? Rows * Tile : 0) + (int)icon / columns * cell;
            return new Rect(x / (float)Width, 1f - (top + cell) / (float)Height,
                            cell / (float)Width, cell / (float)Height);
        }

        static Color SymbolColor(UiIcon icon) => icon switch
        {
            UiIcon.Heart => new Color32(241, 92, 125, 255),
            UiIcon.HeartOff => new Color32(53, 116, 151, 255),
            UiIcon.Close or UiIcon.Warning => new Color32(183, 61, 97, 255),
            _ => new Color32(0, 124, 180, 255)
        };

        internal static void Draw(Rect rect, UiIcon icon, float opacity = 1f, Color? tint = null)
        {
            if (Event.current.type != EventType.Repaint || opacity <= 0 || (uint)icon > (uint)UiIcon.Right) return;
            float size = Mathf.Min(rect.width, rect.height);
            float side = Mathf.Round(size * .76f);
            if (side < 1 || !Ready) return;
            rect = new Rect(Mathf.Round(rect.center.x - side * .5f), Mathf.Round(rect.center.y - side * .5f), side, side);
            Color previous = GUI.color;
            try
            {
                Color color = tint ?? SymbolColor(icon);
                color.a *= previous.a * Mathf.Clamp01(opacity);
                GUI.color = color;
                GUI.DrawTextureWithTexCoords(rect, atlas, TileUv(icon, size <= 32), true);
                if (icon == UiIcon.Mute)
                {
                    // The speaker and its cross share the 24-unit drawing grid, with separate tints.
                    Color mark = color.grayscale > .5f ? new Color32(255, 156, 171, 255) : new Color32(208, 49, 81, 255);
                    mark.a = color.a;
                    GUI.color = mark;
                    float unit = side / 24;
                    var cross = new Rect(rect.x + 13 * unit, rect.y + 6 * unit, 12 * unit, 12 * unit);
                    GUI.DrawTextureWithTexCoords(cross, atlas, TileUv(UiIcon.Close, true), true);
                }
            }
            finally { GUI.color = previous; }
        }
    }
}
