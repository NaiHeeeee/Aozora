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
        // Keep the layout, pointer hit areas and test input in the same logical coordinate space.
        internal static float UiScale => Mathf.Min(Mathf.Clamp(Screen.height / 870f, 1, 1.85f),
            Mathf.Min(Screen.width / 820f, Screen.height / 546f));
        internal static float UiWidth => Screen.width / UiScale;
        internal static float UiHeight => Screen.height / UiScale;
        static Rect BoundsUI => new Rect(0, 0, UiWidth, UiHeight);
        static readonly Color Night = new Color32(21,61,92,252);
        static readonly Color Slate = new Color32(36,88,126,255);
        static readonly Color Frost = new Color32(228,243,253,255);
        static readonly Color PaperWhite = new Color32(247,251,255,255);
        static readonly Color InkBlue = new Color32(16,63,94,255);
        static readonly Color Subtle = new Color32(66,97,121,255);
        static readonly Color Accent = new Color32(0,112,164,255);
        static readonly Color Ice = new Color32(216,244,255,255);
        static readonly Color Sky = new Color32(168,236,255,255);
        static readonly Color Dim = new Color32(8,33,57,100);
        static readonly Color Rule = new Color32(206,228,241,255);
        static readonly Color Rose = new Color32(204,59,96,255);
        GUIStyle words;
        string hint;
        Rect hintRect;
        int hintControl;
        float hintAt;
        bool framePassive;

        void BeginSurface()
        {
            SetPanelMatrix(Matrix4x4.Scale(new Vector3(UiScale, UiScale, 1)));
            hint = null;
            if (words != null) return;
            words = new GUIStyle(text) { wordWrap = false, clipping = TextClipping.Clip, richText = false };
        }

        static Rect Grow(Rect b, float margin) => new Rect(b.x - margin, b.y - margin, b.width + margin * 2, b.height + margin * 2);
        static bool Over(Rect b) => b.Contains(Event.current.mousePosition);
        static void Paint(Rect r, Color color, float radius = 0)
        {
            if (Event.current.type != EventType.Repaint || color.a <= 0 || r.width <= 0 || r.height <= 0) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, radius);
        }

        static void PanelShadow(Rect r, float radius)
        {
            if (Event.current.type != EventType.Repaint) return;
            for (int i = 4; i > 0; i--)
            {
                var shadow = Grow(r, i * 3);
                shadow.y += 5;
                Paint(shadow, new Color32(12,53,87,(byte)(i > 2 ? 8 : 14)), radius + i * 3);
            }
            Paint(new Rect(r.x, r.y+2, r.width, r.height), new Color32(166,201,224,243), radius);
        }

        static void Surface(Rect r, Color color, float radius = 17, float header = 80)
        {
            if (Event.current.type != EventType.Repaint) return;
            radius = Mathf.Min(radius, 17);
            PanelShadow(r, radius);
            Paint(Grow(r,1), new Color32(215,235,249,255), radius+1);
            Paint(r, color, radius);
            if (header > 0 && r.width > 310 && r.height > 180)
            {
                Paint(new Rect(r.x+1,r.y+1,r.width-2,header-1),Color.white,radius-1);
                Paint(new Rect(r.x+1,r.y+header-18,r.width-2,18),Color.white);
                Paint(new Rect(r.x+1,r.y+header,r.width-2,1),Rule);
            }
        }

        void Type(Rect r, string value, int size, Color color, bool strong = false,
                  TextAnchor align = TextAnchor.MiddleLeft, int minimum = 11)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(value)) return;
            words.fontSize = size;
            words.fontStyle = strong ? FontStyle.Bold : FontStyle.Normal;
            words.alignment = align;
            // Unity 6 linearizes IMGUI text before compositing. Keep glyphs in the same palette as the textures.
            words.normal.textColor = color.gamma;
            labelContent.text = value;
            while (words.fontSize > minimum && words.CalcSize(labelContent).x > r.width) words.fontSize--;
            GUI.Label(r, labelContent, words);
        }

        void Hint(int id, Rect box, string description)
        {
            hintRect = box;
            hint = description;
            if (hintControl != id) { hintControl = id; hintAt = Time.unscaledTime; }
        }

        bool Press(Rect box, string description = null, bool back = false)
            => Press(GUIUtility.GetControlID(FocusType.Keyboard, box),box,description,back);

        bool Press(int id, Rect box, string description, bool back, bool? hit = null, bool dark = false)
        {
            if (framePassive || !GUI.enabled) return false;
            var e = Event.current;
            bool hovered = hit ?? Over(box);
            bool focused = GUIUtility.keyboardControl == id;
            if (description != null && (hovered || (focused && hint == null))) Hint(id,box,description);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && hovered:
                    GUIUtility.hotControl = id;
                    GUIUtility.keyboardControl = 0;
                    e.Use();
                    break;
                case EventType.MouseUp when e.button == 0 && GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    if (hovered) { ButtonPressed?.Invoke(back); return true; }
                    break;
                case EventType.KeyDown when focused && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.Space):
                    e.Use();
                    ButtonPressed?.Invoke(back);
                    return true;
                case EventType.Ignore:
                    if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                    break;
                case EventType.Repaint when focused:
                    GUI.DrawTexture(Grow(box, 2), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, dark ? Pool : Accent, 2, 10);
                    break;
            }
            return false;
        }

        static void DrawScrollbar(Rect rail, Rect thumb, bool dragging = false)
        {
            if (thumb.height >= rail.height) return;
            Paint(rail, Frost, 4);
            Paint(thumb, dragging || Over(rail) ? Accent : ScrollThumb, 4);
        }

        void SwitchMark(Rect rect, bool value)
        {
            float r = rect.height * .5f;
            Paint(rect, value ? new Color32(0,124,180,255) : new Color32(101,126,148,255), r);
            Paint(new Rect(rect.x,rect.y + 2,rect.width,rect.height - 2),
                value ? new Color32(0,147,203,255) : new Color32(116,142,164,255), r - 1);
            var handle = Center(value ? rect.xMax-r : rect.x+r,rect.center.y,rect.height-6);
            Paint(new Rect(handle.x,handle.y+1,handle.width,handle.height),Lift,r);
            Paint(handle,Color.white,r);
        }

        bool Hovered(Rect r, int id) => !framePassive && GUI.enabled && Over(r) &&
            (GUIUtility.hotControl == 0 || GUIUtility.hotControl == id);

        bool ToolButton(Rect r, UiIcon icon, string title, bool active = false, bool dark = false, int size = 19, bool back = false)
        {
            int id = GUIUtility.GetControlID(FocusType.Keyboard,r);
            bool hot = Hovered(r,id);
            bool down = hot && GUIUtility.hotControl == id;
            if (hot || active) Paint(Grow(r,-3), dark ? Slate : active ? Ice : Frost, 10);
            if (active && dark) Paint(Center(r.center.x,r.yMax-3,16,3),Lemon,1.5f);
            float side = Mathf.Min(Mathf.Min(r.width,r.height) - 4,size+10);
            UiArt.Draw(Center(r.center.x,r.center.y + (down ? 1 : hot ? -1 : 0),side),
                icon,GUI.enabled ? 1 : .55f,dark ? Color.white : null);
            return Press(id,r,title,back,dark:dark);
        }

        bool Chip(Rect r, string title, UiIcon? icon = null, bool selected = false, bool primary = false, bool dark = false, bool back = false)
        {
            int id = GUIUtility.GetControlID(FocusType.Keyboard,r);
            bool hot = Hovered(r,id);
            bool down = hot && GUIUtility.hotControl == id;
            Color color = primary ? SunInk : selected || dark ? Color.white : InkBlue;
            Color backdrop = primary ? PrimaryFill(hot,down) : selected ? Ocean :
                dark ? hot ? Slate : Night : hot ? Ice : Pearl;
            var face = new Rect(r.x-3,r.y+(down ? 2 : hot ? -1 : 0),r.width+6,r.height);
            Enamel(face,backdrop,down ? 0 : 2);
            if (selected) Paint(new Rect(face.center.x-13,face.yMax-5,26,3),Lemon,1.5f);
            var label = new Rect(r.x,face.y,r.width,r.height);
            if (icon.HasValue)
            {
                float side = Mathf.Min(30,Mathf.Min(r.height-5,r.width*.25f));
                var image = Center(r.x + 9 + side*.5f,face.center.y,side);
                UiArt.Draw(image,icon.Value,GUI.enabled ? 1 : .55f,primary || selected || dark ? color : null);
                label.xMin = image.xMax + 6;
                label.xMax -= 9;
                Headline(label,title,r.height >= 39 ? 16 : 15,color);
            }
            else Headline(Grow(label,-4),title,15,color,TextAnchor.MiddleCenter);
            return Press(id,r,null,back,dark:selected || dark);
        }

        void FinishSurface()
        {
            if (hint == null) { hintControl = 0; return; }
            if (Event.current.type != EventType.Repaint || Time.unscaledTime - hintAt < .38f || GUIUtility.hotControl != 0) return;
            words.fontSize = 13;
            words.fontStyle = FontStyle.Normal;
            labelContent.text = hint;
            float w = Mathf.Clamp(words.CalcSize(labelContent).x + 24, 60, UiWidth - 24);
            var bubble = new Rect(Mathf.Clamp(hintRect.center.x - w / 2, 12, UiWidth - w - 12),
                hintRect.yMin < 54 ? hintRect.yMax + 9 : hintRect.yMin - 40, w, 32);
            Paint(bubble, InkBlue, 9);
            Type(bubble, hint, 13, Color.white, align: TextAnchor.MiddleCenter);
        }
    }
}
