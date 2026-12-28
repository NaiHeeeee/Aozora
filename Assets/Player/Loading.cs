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
        UiStrings loadingLanguage;
        string loadingKey, loadingLabel, loadingPercent;
        int loadingDone, loadingTotal, loadingValue = -1;

        internal void DrawIntroHints(bool muted)
        {
            var matrix = GUI.matrix;
            BeginSurface();
            var box = Center(UiWidth / 2, UiHeight - 54, 352, 44);
            Paint(box, Night, 10);
            void Key(float x, UiIcon icon, string key, string label)
            {
                UiArt.Draw(Center(x + 13, box.center.y, 24), icon, tint:Sky);
                var cap = Center(x + 52, box.center.y, 38, 23);
                Paint(cap, PaperWhite, 5);
                Type(cap, key, 13, Ocean, true, TextAnchor.MiddleCenter);
                Type(new Rect(x + 79, box.y, 77, box.height), label, 14, Color.white, true);
            }
            Key(box.x + 13, UiIcon.Next, "Esc", ShortcutLabel("跳过", "略過", "Skip", "スキップ"));
            Key(box.x + 185, muted ? UiIcon.Sound : UiIcon.Mute, "M",
                muted ? ShortcutLabel("取消静音", "取消靜音", "Unmute", "消音を解除") : ShortcutLabel("静音", "靜音", "Mute", "消音"));
            FinishSurface();
            SetPanelMatrix(matrix);
        }

        void DrawMask(float progress, float time)
        {
            var mask = Art?.Transition;
            if (!mask || !mask.shader || !mask.shader.isSupported)
            {
                GUI.color = new Color(.025f, .035f, .055f, progress);
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
                GUI.color = Color.white;
                return;
            }
            mask.SetFloat("_Progress", progress);
            mask.SetFloat("_UnscaledTime", time);
            bool srgb = GL.sRGBWrite;
            GL.PushMatrix();
            try
            {
                GL.sRGBWrite = true;
                GL.LoadPixelMatrix(0, Screen.width, Screen.height, 0);
                if (!mask.SetPass(0)) return;
                GL.Begin(GL.QUADS);
                GL.Color(Color.white);
                GL.TexCoord2(0, 1); GL.Vertex3(0, 0, 0);
                GL.TexCoord2(0, 0); GL.Vertex3(0, Screen.height, 0);
                GL.TexCoord2(1, 0); GL.Vertex3(Screen.width, Screen.height, 0);
                GL.TexCoord2(1, 1); GL.Vertex3(Screen.width, 0, 0);
                GL.End();
            }
            finally
            {
                GL.sRGBWrite = srgb;
                GL.PopMatrix();
            }
        }

        internal void DrawLoading(string status, float progress, float cover, float alpha, float time, int done = 0, int total = 0)
        {
            if (Event.current.type != EventType.Repaint) return;
            var matrix = GUI.matrix;
            var color = GUI.color;
            GUI.matrix = Matrix4x4.identity;
            DrawMask(cover, time);
            if (alpha > 0)
            {
                BeginSurface();
                GUI.color = Color.white;
                if (loadingLanguage != Strings || loadingKey != status || loadingDone != done || loadingTotal != total)
                {
                    loadingLanguage = Strings;
                    loadingKey = status;
                    loadingDone = done;
                    loadingTotal = total;
                    const string table = "Loading";
                    loadingLabel = Strings.Get(table, status, ShortcutLabel("正在载入…", "正在載入…", "Loading…", "読み込み中…"));
                    if (status == "Verify" && total > 0)
                        loadingLabel = string.Format(Strings.Get(table, status + "Progress", loadingLabel + " [{0}/{1}]"), done, total);
                }
                progress = Mathf.Clamp01(progress);
                int percent = Mathf.FloorToInt(progress * 100);
                if (loadingValue != percent)
                {
                    loadingValue = percent;
                    loadingPercent = percent + "%";
                }

                Color Fade(Color c) => new Color(c.r, c.g, c.b, c.a * alpha);
                var box = Center(UiWidth / 2, UiHeight - 95, 496, 104);
                Paint(Grow(box, 4), Fade(new Color32(6, 18, 36, 30)), 22);
                Paint(box, Fade(PaperWhite), 18);
                UiArt.Draw(Center(box.x + 45, box.y + 41, 50), total > 0 ? UiIcon.Shield : UiIcon.Library, alpha);
                for (int i = -1; i <= 1; i++)
                {
                    float height = 9 + 4 * Mathf.Sin(7 * time + i * 1.45f);
                    Paint(Center(box.x + 178 + 6 * i, box.y + 26, 3, height), Fade(CyanEdge), 2);
                }
                Type(new Rect(box.x + 80, box.y + 15, 84, 21), AppIdentity.ShortName, 13, Fade(Subtle), true);
                Type(new Rect(box.x + 80, box.y + 36, box.width - 176, 30), loadingLabel, 16, Fade(InkBlue), true);
                Type(new Rect(box.xMax - 90, box.y + 19, 66, 44), loadingPercent, 20, Fade(Accent), true, TextAnchor.MiddleRight);
                var track = new Rect(box.x + 24, box.yMax - 26, box.width - 48, 6);
                Paint(track, Fade(Rule), 3);
                track.width *= progress;
                Paint(track, Fade(Accent), 3);
                FinishSurface();
            }
            GUI.color = color;
            SetPanelMatrix(matrix);
        }
    }
}
