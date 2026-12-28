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
        internal int GuidePage { get; private set; }
        internal bool GuideAvailable => HasGuide(Strings);

        static bool HasGuide(UiStrings strings) =>
            strings.Get("Guide", "Welcome", null) != null && strings.Get("Guide", "LibraryHelp", null) != null &&
            strings.Get("Guide", "PrivacyHelp", null) != null;

        internal float GuideScrollLimit { get; private set; }
        internal float GuideScroll { get; private set; }
        GUIStyle guideText, guideTipText;
        int guideChoice;
        float guideWidth, guideHeight;
        GUIContent guideBody;
        float guideGrab, guideVelocity;
        bool guideDrag, guideThumb;

        string Guide(string key) => Strings.Get("Guide", key, null);

        struct GuideFade
        {
            float from, target;
            double changed;

            public float Disabled(bool enabled)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                float current = Mathf.Lerp(from, target, (float)((now - changed) / .1));
                float next = enabled ? 0 : 1;
                if (target != next && Event.current.type == EventType.Repaint)
                {
                    changed = now;
                    from = current;
                    target = next;
                }
                return current;
            }
        }

        GuideFade previousFade;

        internal void BeginGuide()
        {
            previousFade = default;
            ShowGuidePage(1);
        }

        void ShowGuidePage(int page)
        {
            GuidePage = page;
            GuideScroll = guideVelocity = 0;
            guideDrag = guideThumb = false;
            languageMenu = failedLanguage = LanguageMenu.None;
            guideBody = null;
            GuideScrollLimit = 0;
        }

        internal static Rect GuideBox =>
            Center(UiWidth / 2, UiHeight / 2, Mathf.Min(UiWidth - 48, 1000), Mathf.Min(UiHeight - 40, 720));
        internal static Rect GuideBackBox => new Rect(GuideBox.x + 28, GuideBox.yMax - 66, 140, 44);
        internal static Rect GuideNextBox => new Rect(GuideBox.xMax - 168, GuideBox.yMax - 66, 140, 44);
        internal static Rect GuideReaderBox =>
            new Rect(GuideBox.x + 28, GuideBox.y + 152, GuideBox.width - 56, GuideBox.height - 262);
        internal static Rect GuideLocaleBox
        {
            get
            {
                var box = GuideBox;
                float left = box.x + 64 + (box.width - 56) * .4f;
                return new Rect(left, Mathf.Min(box.center.y - 3, box.yMax - 304), box.xMax - 52 - left, 46);
            }
        }
        internal static Rect GuideLocaleItem(int index)
        {
            var list = GuideLocaleBox;
            return new Rect(list.x + 6, list.yMax + 12 + index * 36, list.width - 12, 36);
        }

        internal bool DrawGuide(Library library)
        {
            var matrix = GUI.matrix;
            BeginSurface();
            var box = GuideBox;
            Paint(BoundsUI, Dim);
            Surface(box, PaperWhite, 14);
            Ribbon(box, Strings.AppName, 202);
            var step = GuidePage switch
            {
                1 => UiIcon.Language, 2 => UiIcon.Library, 3 => UiIcon.Shield,
                4 => UiIcon.Camera, _ => UiIcon.Check
            };
            UiArt.Draw(Center(box.xMax - 278, box.y + 40, 36), step);
            for (int i = 0; i < 5; i++)
                Cut(new Rect(box.xMax - 248 + 34 * i, box.y + 36, 30, 8), i < GuidePage ? CyanEdge : Rule);
            Type(new Rect(box.xMax - 82, box.y + 21, 54, 38), $"{GuidePage} / 5", 15, Ocean, true, TextAnchor.MiddleRight);
            Paint(new Rect(box.x + 28, box.yMax - 86, box.width - 56, 1), Rule);

            bool last = GuidePage == 5;
            if (GuidePage == 1 || last) GuideWelcome(library, box, last);
            else if (GuidePage == 4) GuideTips(box);
            else GuideReader(box);

            bool prev = GuideArrow(GuideBackBox, true, GuidePage > 1 || settings);
            bool next = GuideArrow(GuideNextBox, false, true);
            var e = Event.current;
            if (languageMenu == LanguageMenu.None && e.type == EventType.KeyDown)
            {
                bool enter = (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && GUIUtility.keyboardControl == 0;
                if ((GuidePage > 1 || settings) && (e.keyCode == KeyCode.Escape || e.keyCode == KeyCode.LeftArrow)) prev = true;
                if (e.keyCode == KeyCode.RightArrow || enter) next = true;
                if (prev || next) { ButtonPressed?.Invoke(prev); e.Use(); }
            }
            if (prev || next)
            {
                GUIUtility.keyboardControl = 0;
                ShowGuidePage(prev ? GuidePage - 1 : last ? 0 : GuidePage + 1);
            }
            FinishSurface();
            SetPanelMatrix(matrix);
            return GuidePage == 0;
        }

        bool GuideArrow(Rect button, bool back, bool enabled)
        {
            string title = back && GuidePage == 1 && settings ? ShortcutLabel("返回设置","返回設定","Settings","設定に戻る") :
                back ? ShortcutLabel("上一步", "上一步", "Back", "戻る") :
                GuidePage == 5 ? Guide(settings ? "Done" : "Start") : ShortcutLabel("下一步", "下一步", "Next", "次へ");
            float fade = back ? previousFade.Disabled(enabled) : 0;
            int id = GUIUtility.GetControlID(FocusType.Keyboard,button);
            bool hover = enabled && Hovered(button,id);
            bool down = hover && GUIUtility.hotControl == id;
            Color bg = back ? (hover ? Slate : Ocean) : PrimaryFill(hover,down);
            Color ink = Color.Lerp(back ? Color.white : SunInk, Subtle, fade);
            var face = button;
            face.y += down ? 2 : hover ? -1 : 0;
            Enamel(face, Color.Lerp(bg, Frost, fade), down ? 0 : 2);
            var arrow = Center(back ? face.x + 22 : face.xMax - 22, face.center.y, 23);
            UiArt.Draw(arrow, back ? UiIcon.Previous : GuidePage == 5 ? UiIcon.Play : UiIcon.Next, tint:ink);
            Headline(new Rect(face.x + (back ? 37 : 9), face.y, face.width - 46, face.height), title,
                15, ink, TextAnchor.MiddleCenter);
            return enabled && Press(id,button,null,back,dark:back);
        }

        void GuideWelcome(Library library, Rect box, bool last)
        {
            var panel = new Rect(box.x + 28, box.y + 96, (box.width - 56) * .4f, box.height - 203);
            Paint(panel, Ocean, 12);
            Weave(Grow(panel, -8), new Color32(107, 222, 255, 28));
            float x = panel.center.x, y = panel.center.y;
            float w = Mathf.Min(218, panel.width - 64);
            Cut(Center(x - 11, y - 13, w, w * .68f), CyanEdge);
            Enamel(Center(x, y, w, w * .68f), PaperWhite);
            UiArt.Draw(Center(x, y, 112), last ? UiIcon.Check : UiIcon.Library);
            var area = GuideLocaleBox;
            if (!last)
            {
                Headline(new Rect(area.x, area.y - 92, area.width, 48), Guide("Welcome"), 31, Ocean);
                Type(new Rect(area.x, area.y - 36, area.width, 28), Guide("Language"), 16, Subtle);
                GuideLanguage(library, area);
                return;
            }
            Headline(new Rect(area.x, y - 99, area.width, 52), Guide("Ready"), 32, Ocean);
            for (int i = 0; i < 2; i++)
            {
                float cy = y + 2 + i * 52;
                UiArt.Draw(Center(area.x + 15, cy, 30), i == 0 ? UiIcon.Eye : UiIcon.Sound);
                Headline(new Rect(area.x + 41, cy - 19, area.width - 41, 38),
                    Guide(i == 0 ? "Controls" : "Sound"), 17, InkBlue);
            }
        }

        void GuideLanguage(Library library, Rect box)
        {
            var e = Event.current;
            int selected = LanguageIndex(LanguageMenu.Interface);
            if (languageMenu == LanguageMenu.Interface)
            {
                int pick = -1;
                if (e.type == EventType.MouseDown)
                {
                    if (e.button == 0)
                        for (int i = 0; i < UiCodes.Length; i++)
                            if (Over(GuideLocaleItem(i))) pick = i;
                    languageMenu = LanguageMenu.None;
                    e.Use();
                }
                else if (e.type == EventType.KeyDown)
                {
                    if (e.keyCode == KeyCode.UpArrow) guideChoice = Mathf.Max(0, guideChoice - 1);
                    if (e.keyCode == KeyCode.DownArrow) guideChoice = Mathf.Min(UiCodes.Length - 1, guideChoice + 1);
                    if (e.keyCode == KeyCode.Escape) languageMenu = LanguageMenu.None;
                    if (e.keyCode is KeyCode.Return or KeyCode.KeypadEnter or KeyCode.Space) pick = guideChoice;
                    e.Use();
                }
                if (pick >= 0)
                {
                    languageMenu = LanguageMenu.None;
                    failedLanguage = pick == selected || ChangeLanguage(library, UiCodes[pick]) ? LanguageMenu.None : LanguageMenu.Interface;
                    selected = LanguageIndex(LanguageMenu.Interface);
                }
            }
            bool open = languageMenu == LanguageMenu.Interface;
            Paint(Grow(box, 1), open ? CyanEdge : Rule, 10);
            Paint(box, open || Over(box) ? Ice : Color.white, 9);
            UiArt.Draw(Center(box.x + 25, box.center.y, 26), UiIcon.Language);
            Type(new Rect(box.x + 50, box.y, box.width - 94, box.height), LanguageNames[selected], 16, InkBlue, true);
            UiArt.Draw(Center(box.xMax - 24, box.center.y, 26), open ? UiIcon.Close : UiIcon.More);
            if (Press(box) || e.type == EventType.KeyDown && e.keyCode == KeyCode.DownArrow)
            {
                guideChoice = selected;
                languageMenu = LanguageMenu.Interface;
                if (e.type == EventType.KeyDown) e.Use();
            }
            if (languageMenu == LanguageMenu.None)
            {
                if (failedLanguage == LanguageMenu.Interface)
                {
                    UiArt.Draw(Center(box.x + 12, box.yMax + 20, 23), UiIcon.Warning);
                    Type(new Rect(box.x + 30, box.yMax + 6, box.width - 30, 28),
                        ShortcutLabel("无法载入语言", "無法載入語言", "Language unavailable", "言語を読み込めません"), 14, Rose);
                }
                return;
            }
            Surface(new Rect(box.x, box.yMax + 6, box.width, 12 + UiCodes.Length * 36), Color.white, 13);
            for (int i = 0; i < UiCodes.Length; i++)
            {
                var row = GuideLocaleItem(i);
                if (i == guideChoice || Over(row)) Paint(row, i == guideChoice ? Ice : Frost, 8);
                Type(new Rect(row.x + 13, row.y, row.width - 54, row.height), LanguageNames[i], 15, InkBlue, i == selected);
                if (i == selected) UiArt.Draw(Center(row.xMax - 21, row.center.y, 24), UiIcon.Check);
            }
        }

        void GuideReader(Rect box)
        {
            bool basics = GuidePage == 2;
            var viewport = GuideReaderBox;
            Headline(new Rect(viewport.x, box.y + 85, viewport.width, 36), Guide(basics ? "Basics" : "Privacy"), 24, Ocean);
            Type(new Rect(viewport.x, box.y + 120, viewport.width, 24),
                Guide(basics ? "BasicsHint" : "PrivacyHint"), 14, Subtle);
            Paint(viewport, Color.white, 12);
            guideText ??= new GUIStyle(text) { richText = true, wordWrap = true, alignment = TextAnchor.UpperLeft,
                fontStyle = FontStyle.Normal, fontSize = 17 };
            guideText.normal.textColor = InkBlue.gamma;
            float width = viewport.width - 50;
            if (guideBody == null || guideWidth != width)
            {
                guideBody ??= new GUIContent(Guide(basics ? "LibraryHelp" : "PrivacyHelp"));
                guideWidth = width;
                guideHeight = guideText.CalcHeight(guideBody, width) + 32;
            }
            float limit = GuideScrollLimit = Mathf.Max(0, guideHeight - viewport.height);
            var rail = new Rect(viewport.xMax - 15, viewport.y + 9, 7, viewport.height - 18);
            float grip = Mathf.Clamp(rail.height * viewport.height / guideHeight, 32, rail.height);
            MoveGuideScroll(viewport, rail, grip, limit);
            if (Event.current.type == EventType.Repaint)
            {
                GUI.BeginGroup(viewport);
                GUI.Label(new Rect(18, 16 - GuideScroll, width, guideHeight), guideBody, guideText);
                GUI.EndGroup();
            }
            if (limit <= 0) return;
            DrawScrollbar(rail, new Rect(rail.x, rail.y + (rail.height - grip) * GuideScroll / limit, rail.width, grip),
                guideThumb && guideDrag);
            if (GuideScroll < limit)
                Type(Center(box.center.x, GuideNextBox.center.y, box.width - 380, 34),
                    ShortcutLabel("滚动查看更多", "捲動以閱讀更多", "Scroll for more", "スクロールして続きを表示"),
                    14, Subtle, align: TextAnchor.MiddleCenter);
        }

        internal void StopGuideDrag()
        {
            guideDrag = guideThumb = false;
            guideVelocity = 0;
        }

        void MoveGuideScroll(Rect area, Rect rail, float grip, float limit)
        {
            var e = Event.current;
            var p = e.mousePosition;
            if (e.type == EventType.Ignore || e.type == EventType.MouseLeaveWindow) StopGuideDrag();
            if (e.type == EventType.KeyDown && !guideDrag)
            {
                float page = area.height - 38;
                float target = e.keyCode switch
                {
                    KeyCode.UpArrow => GuideScroll - 45,
                    KeyCode.DownArrow => GuideScroll + 45,
                    KeyCode.PageUp => GuideScroll - page,
                    KeyCode.PageDown => GuideScroll + page,
                    KeyCode.Home => 0,
                    KeyCode.End => limit,
                    _ => float.NaN
                };
                if (!float.IsNaN(target))
                {
                    guideVelocity = 0;
                    GuideScroll = target;
                    e.Use();
                }
            }
            if (e.type == EventType.ScrollWheel && area.Contains(p))
            {
                guideVelocity = 0;
                GuideScroll += e.delta.y * 15;
                e.Use();
            }
            else if (e.type == EventType.MouseDown && e.button == 0 && area.Contains(p))
            {
                guideDrag = true;
                guideVelocity = 0;
                guideThumb = p.x >= rail.x - 6 && limit > 0;
                guideGrab = p.y + GuideScroll;
                if (guideThumb)
                {
                    float offset = p.y - rail.y - (rail.height - grip) * GuideScroll / limit;
                    guideGrab = offset >= 0 && offset <= grip ? offset : grip / 2;
                }
            }
            else if (e.type == EventType.MouseUp && e.button == 0 && guideDrag)
            {
                guideDrag = false;
                e.Use();
            }
            else if (e.type == EventType.Repaint && !guideDrag)
            {
                GuideScroll += guideVelocity * Time.unscaledDeltaTime;
                guideVelocity *= Mathf.Pow(.135f, Time.unscaledDeltaTime);
            }
            if (guideDrag && e.button == 0 && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
            {
                float target = guideThumb && limit > 0 && rail.height > grip ? limit * (p.y - rail.y - guideGrab) / (rail.height - grip) : guideGrab - p.y;
                if (!guideThumb) guideVelocity = (target - GuideScroll) / Mathf.Max(Time.unscaledDeltaTime, .001f);
                GuideScroll = target;
                e.Use();
            }
            GuideScroll = Mathf.Clamp(GuideScroll, 0, limit);
            if (GuideScroll <= 0 || GuideScroll >= limit) guideVelocity = 0;
        }

        void GuideTips(Rect box)
        {
            float x = box.x + 28, width = box.width - 56;
            Headline(new Rect(x, box.y + 84, width, 41), Guide("Tips"), 24, Ocean);
            float row = (box.height - 226) / 7;
            guideTipText ??= new GUIStyle(text) { wordWrap = true, alignment = TextAnchor.MiddleLeft, fontStyle = FontStyle.Normal };
            guideTipText.normal.textColor = InkBlue.gamma;
            for (int i = 1; i <= 7; i++)
            {
                float y = box.y + 130 + (i - .5f) * row;
                var key = Center(x + 72, y, 144, Mathf.Min(row - 7, 36));
                Cut(key, Ice);
                string input = i switch
                {
                    1 => "Ctrl  +  E",
                    2 => "Ctrl  +  R",
                    3 => "Shift",
                    4 => ShortcutLabel("鼠标左键", "滑鼠左鍵", "Left click", "左クリック"),
                    5 => ShortcutLabel("鼠标右键", "滑鼠右鍵", "Right click", "右クリック"),
                    6 => ShortcutLabel("滚轮", "滾輪", "Scroll wheel", "ホイール"),
                    _ => "Ctrl  +  M"
                };
                Type(key, input, 14, Accent, true, TextAnchor.MiddleCenter);
                if (Event.current.type != EventType.Repaint) continue;
                var region = new Rect(x + 167, y - row / 2, width - 167, row);
                labelContent.text = Guide("Tip" + i);
                guideTipText.fontSize = 16;
                while (guideTipText.fontSize > 11 && guideTipText.CalcHeight(labelContent, region.width) > row)
                    guideTipText.fontSize--;
                GUI.Label(region, labelContent, guideTipText);
            }
        }
    }
}
