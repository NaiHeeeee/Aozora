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
    internal sealed class LocalCursor : IDisposable
    {
        const string Preference = "CursorStyle";
        const int Size = CursorImage.Size;
        readonly bool remember;
        internal static readonly Vector2 Hotspot = new(2, 1);
        internal Texture2D Arrow { get; }
        internal bool Enabled { get; private set; }
        internal bool Applied { get; private set; }

        internal LocalCursor(bool remember, string resources)
        {
            this.remember = remember;
            // Old nonzero style IDs all mean the custom pointer was enabled.
            Enabled = !remember || PlayerPrefs.GetInt(Preference, 2) != 0;
            var local = CursorImage.Load(resources);
            Arrow = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                { name = local == null ? "Aozora Arrow" : "Local Arrow", wrapMode = TextureWrapMode.Clamp };
            if (local != null) Arrow.LoadRawTextureData(local);
            else
            {
                var pixels = new Color32[Size * Size];
                for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                    pixels[(Size - 1 - y) * Size + x] = Pixel(x, y);
                Arrow.SetPixels32(pixels);
            }
            Arrow.Apply(false, false);
        }

        // Top-left origin, matching Cursor.SetCursor's hotspot.
        static readonly Vector2[] Outline =
        {
            new(2.7f, 2.35f), new(20.5f, 18.6f), new(11, 20.5f), new(2.7f, 26.65f)
        };

        static Color32 Pixel(int x, int y)
        {
            const int samples = 4;
            Color sum = default;
            for (int sy = 0; sy < samples; sy++)
            for (int sx = 0; sx < samples; sx++)
            {
                var p = new Vector2(x + (sx + .5f) / samples, y + (sy + .5f) / samples);
                var sample = Sample(p);
                sum += new Color(sample.r * sample.a, sample.g * sample.a, sample.b * sample.a, sample.a);
            }
            if (sum.a == 0) return default;
            var color = sum / sum.a;
            color.a = sum.a / (samples * samples);
            return color;
        }

        static float Distance(Vector2 p)
        {
            bool inside = false;
            float edge = float.PositiveInfinity;
            var a = Outline[^1];
            foreach (var b in Outline)
            {
                var ab = b - a;
                var ap = p - a;
                if ((a.y > p.y) != (b.y > p.y) && ap.x < ab.x * ap.y / ab.y) inside = !inside;
                float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / ab.sqrMagnitude);
                edge = Mathf.Min(edge, (ap - t * ab).sqrMagnitude);
                a = b;
            }
            return (inside ? -1 : 1) * Mathf.Sqrt(edge);
        }

        static Color Sample(Vector2 p)
        {
            float d = Distance(p);
            if (d > 1.3f)
            {
                Color ink = new Color32(51, 67, 93, 255);
                if (d > 2.6f) ink.a = .38f * Mathf.Clamp01(3.65f - Distance(p - new Vector2(.3f, 1.4f)));
                return ink;
            }

            float violet = Mathf.SmoothStep(0, 1, (p.x - 7) / 10);
            if (d >= -1.3f)
                return Color.Lerp(Color.Lerp(Color.white, new Color32(224, 246, 255, 255), p.y / 26),
                    new Color32(241, 225, 255, 255), violet);

            float sky = Mathf.SmoothStep(0, 1, (p.y + .72f * p.x - 8.5f) / 15);
            return Color.Lerp(Color.Lerp(new Color32(123, 230, 255, 255), new Color32(215, 240, 255, 255), sky),
                new Color32(213, 174, 255, 255), violet * Mathf.Clamp01((p.y - 11) / 6));
        }

        internal void SetEnabled(bool value)
        {
            Enabled = value;
            if (remember) PlayerPrefs.SetInt(Preference, value ? 2 : 0);
            if (!value) Tick(false);
        }

        internal void Tick(bool window)
        {
            bool show = window && Enabled;
            if (show == Applied) return;
            Cursor.SetCursor(show ? Arrow : null, show ? Hotspot : Vector2.zero, CursorMode.Auto);
            Applied = show;
        }

        public void Dispose()
        {
            Tick(false);
            UnityEngine.Object.Destroy(Arrow);
        }
    }
}
