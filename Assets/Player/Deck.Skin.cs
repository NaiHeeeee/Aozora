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
        internal static readonly Color Ocean = new Color32(21,61,92,255);
        static readonly Color Pool = new Color32(66,212,254,255);
        static readonly Color CyanEdge = new Color32(19,166,219,255);
        static readonly Color Lemon = new Color32(255,229,112,255);
        static readonly Color SunHot = new Color32(255,237,150,255);
        static readonly Color SunHeld = new Color32(247,212,84,255);
        static readonly Color SunInk = new Color32(18,49,78,255);
        static readonly Color BlueGrey = new Color32(111,165,199,165);
        static readonly Color Lift = new Color32(17,75,112,32);
        static readonly Color WhiteGlass = new Color32(250,253,255,253);
        static readonly Color Pearl = new Color32(232,246,255,255);
        static readonly Color ScrollThumb = new Color32(106,135,156,255);
        static readonly Texture2D[] facets = new Texture2D[13];
        static Texture2D triangles, halo;
        GUIStyle roundTitle;

        // Small, white alpha masks. Only their aspect ratio varies between buttons.
        static Texture2D Facet(int aspect)
        {
            int w = 64 * aspect;
            var pixels = new Color32[64 * w];
            for (int y = 0; y < 64; y++)
            for (int x = 0; x < w; x++)
            {
                float px = x + .5f - w * .5f - (y - 31.5f) * .105f;
                float a = Mathf.Max(0,Mathf.Abs(px) - w * .5f + 14.5f);
                float b = Mathf.Max(0,Mathf.Abs(y-31.5f) - 21);
                float alpha = Mathf.Clamp01(11.5f - Mathf.Sqrt(a*a + b*b));
                pixels[x+w*y] = new Color32(255,255,255,(byte)(255*alpha));
            }
            var mask = new Texture2D(w,64,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp, name="LumaDeck button" };
            mask.SetPixels32(pixels);
            mask.Apply(false,true);
            return mask;
        }

        static void Cut(Rect r, Color color)
        {
            if (Event.current.type != EventType.Repaint || r.width < 1 || r.height < 1) return;
            int aspect = Mathf.Clamp(Mathf.RoundToInt(r.width / r.height),1,facets.Length-1);
            if (!facets[aspect]) facets[aspect] = Facet(aspect);
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(r,facets[aspect]);
            GUI.color = old;
        }

        static Color PrimaryFill(bool hot, bool down) => down ? SunHeld : hot ? SunHot : Lemon;

        static void Enamel(Rect r, Color color, float lift = 2)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (lift > 0)
            {
                var shadow = Grow(r,2);
                shadow.y += lift + 1;
                Cut(shadow,new Color32(14,62,99,14));
                Cut(Grow(shadow,-1.2f),new Color32(14,62,99,23));
                var depth = r;
                depth.y += lift;
                Cut(depth,Color.Lerp(color,Ocean,.18f));
            }
            Cut(Grow(r,.65f),Color.Lerp(color,Ocean,.12f));
            Cut(r,color);
        }

        static void Weave(Rect r, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!triangles)
            {
                const int side = 96;
                var pixels = new Color32[side*side];
                for (int y = 0; y < side; y++)
                for (int x = 0; x < side; x++)
                {
                    int row = y / 24;
                    int col = (x + row * 12) % 96;
                    float t = y % 24;
                    float s = col % 24;
                    bool a = s > t * .5f && s < 24-t*.5f;
                    float shade = ((col / 24 * 13 + row * 7 + (a ? 5 : 0)) % 11) / 10f;
                    pixels[x+side*y] = new Color32(255,255,255,(byte)(255*shade*shade));
                }
                triangles = new Texture2D(side,side,TextureFormat.RGBA32,false) { wrapMode=TextureWrapMode.Repeat, name="LumaDeck facets" };
                triangles.SetPixels32(pixels);
                triangles.Apply(false,true);
            }
            var old = GUI.color;
            color.a *= .2f;
            GUI.color = color;
            GUI.DrawTextureWithTexCoords(r,triangles, new Rect(0,0,r.width/96,r.height/96),true);
            GUI.color = old;
        }

        static void GlowStrip(Rect r, Color tint, float radius = 0)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!halo)
            {
                var pixels = new Color32[128];
                for (int i=0; i<pixels.Length; i++)
                {
                    float t = 1-i/127f;
                    pixels[i] = new Color32(255,255,255,(byte)(255*t*t));
                }
                halo = new Texture2D(1,128,TextureFormat.RGBA32,false) { wrapMode=TextureWrapMode.Clamp, name="LumaDeck fade" };
                halo.SetPixels32(pixels);
                halo.Apply(false,true);
            }
            GUI.DrawTexture(r,halo,ScaleMode.StretchToFill,true,0,tint,0,radius);
        }

        // Resolve the system font while loading, before the first interactive frame.
        internal void PreparePlayerText(SceneInfo scene)
        {
            if (roundTitle != null || Event.current.type != EventType.Repaint) return;
            PrepareHeadline(scene.NameFor(Strings.Locale),22);
            roundTitle.CalcSize(labelContent);
            MeasureDock();
            labelContent.text = HomeTitle;
            text.CalcSize(labelContent);
        }

        void PrepareHeadline(string title, int size)
        {
            roundTitle ??= new GUIStyle(text) { fontStyle = FontStyle.Bold };
            roundTitle.fontSize = size;
            labelContent.text = title;
        }

        void Headline(Rect box, string title, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(title)) return;
            PrepareHeadline(title,size);
            roundTitle.alignment = align;
            roundTitle.normal.textColor = color.gamma;
            while (roundTitle.fontSize > 12 && roundTitle.CalcSize(labelContent).x > box.width) roundTitle.fontSize--;
            GUI.Label(box,labelContent,roundTitle);
        }

        void Ribbon(Rect box,string title, int width=262)
        {
            var band = new Rect(box.x+9,box.y+14,width,50);
            Cut(band, Ocean);
            Paint(new Rect(band.x+14,band.y+9,4,band.height-18),Pool,2);
            Headline(new Rect(band.x+29,band.y,band.width-41,band.height-1),title,24,Color.white);
            Paint(new Rect(band.xMax-48,band.yMax-6,32,4),Lemon,2);
        }
    }
}
