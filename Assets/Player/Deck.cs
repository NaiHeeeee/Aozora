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
    // All measurements below use the same logical pixels for drawing and hit testing.
    internal sealed partial class Deck
    {
        readonly GUIStyle text, field, subtitle;
        string filter = "";
        SceneInfo[] results;
        float scroll;
        public UiStrings Strings { get; set; } = new();
        internal LocalCursor Cursor;
        bool visible = true;
        public bool Visible
        {
            get => visible;
            set
            {
                if (visible == value) return;
                visible = value;
                restoreStarted = float.NegativeInfinity;
                if (visible) RestartDock();
            }
        }
        public bool Expanded { get; private set; }
        public bool Typing { get; private set; }
        public enum Action { None, Next, Back, Pause, Replay, Talk, Desktop, Mute, Reset, CloseError, Voice, Language, Subtitles, Maximize, Guide, Assets, LoadFirst, OpenFolder, CloseStatus, EditView }

#if !LUMA_PORTABLE
        internal Vector2? PanelInput;
        internal int? PanelFocus;

#endif
        void SetPanelMatrix(Matrix4x4 matrix)
        {
            GUI.matrix = matrix;
#if !LUMA_PORTABLE
            // Unity reprojects the native pointer on a matrix change. Do the same for local test events.
            if (PanelInput.HasValue) Event.current.mousePosition = matrix.inverse.MultiplyPoint3x4(PanelInput.Value);
            if (PanelFocus.HasValue) GUIUtility.keyboardControl = PanelFocus.Value;
#endif
        }

        internal SoundLevels Levels { get; }
        internal Action<bool> ButtonPressed;

        public Deck(bool remember)
        {
            this.remember = remember;
            Levels = new SoundLevels(remember);
            text = new GUIStyle { font = Art.Face, clipping = TextClipping.Clip, richText = false };
            subtitle = new GUIStyle(text) { wordWrap = true, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft };
            field = new GUIStyle(text) { fontSize = 16, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(12, 12, 0, 0) };
            field.normal.textColor = field.focused.textColor = InkBlue.gamma;
        }

        public void ShowList(SceneInfo item, bool onlyFavorites = false)
        {
            ClosePanels();
            Expanded = !Expanded;
            if (Expanded) OpenBrowser(item, onlyFavorites);
            else ReleaseSelector();
            Typing = false;
        }

        public bool Blocks(Vector2 point)
        {
            point.y = Screen.height - point.y;
            return PlayerHit(point / UiScale);
        }

        void Label(Rect rect, string value, int size, Color color, TextAnchor align = TextAnchor.MiddleLeft, bool bold = false)
        {
            text.fontSize = size;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.normal.textColor = color.gamma;
            text.alignment = align;
            GUI.Label(rect, value, text);
        }

        internal Font CaptionFont => subtitle.font;

        // Script positions are relative to the center of a 3840 x 2160 canvas.
#if !LUMA_PORTABLE
        internal float CaptionBottom { get; private set; }
#endif
        public void DrawCaption(LocalAudio audio, bool editing, bool unobstructed)
        {
            if (Event.current.type != EventType.Repaint || Expanded || string.IsNullOrEmpty(audio.Caption)) return;
            var oldMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.identity;
            float scale = Mathf.Min(Screen.width / 3840f, Screen.height / 2160f);
            subtitle.fontSize = Mathf.Max(1, Mathf.RoundToInt(60 * scale));
            float width = 2400 * scale;
            var first = audio.Page?.First;
            var second = audio.Page?.Second;
            string top = first?.Text ?? audio.FullCaption;
            float origin = Screen.height * .5f - subtitle.lineHeight * .5f;
            float y = origin - (first?.Y ?? -530) * scale;
            float x = Screen.width * .5f + (first?.X ?? -1200) * scale;
            float otherX = Screen.width * .5f + (second?.X ?? -1200) * scale;
            // Reserve the complete cue before the first glyph appears, including the second line.
            bool dock = !editing && !unobstructed && Visible;
            float bottom = editing ? EditPanel.y * UiScale : Screen.height;
            float LineHeight(string value, float start)
            {
                labelContent.text = value;
                float lineHeight = subtitle.CalcHeight(labelContent,width);
                if (dock)
                {
                    float right = start + Mathf.Min(width,subtitle.CalcSize(labelContent).x);
                    float limit = DockTop(start / UiScale - 3,right / UiScale + 3);
                    if (limit < UiHeight) bottom = Mathf.Min(bottom,(limit-6)*UiScale);
                }
                return lineHeight;
            }
            float height = LineHeight(top,x);
            float end = y + height;
            float next = 0;
            if (second != null)
            {
                next = Mathf.Max(end, origin - second.Y * scale);
                end = next + LineHeight(second.Text,otherX);
            }
            float offset = Mathf.Max(0, end + 8 - bottom);
#if !LUMA_PORTABLE
            CaptionBottom = end - offset;
#endif
            DrawLine(audio.Caption, new Rect(x, y - offset, width, height), scale);
            if (second != null && audio.Continuation != null)
                DrawLine(audio.Continuation, new Rect(otherX, next - offset, width, end - next), scale);
            GUI.matrix = oldMatrix;
        }

        void DrawLine(string caption, Rect box, float scale)
        {
            var content = new GUIContent(caption);
            float edge = Mathf.Max(1, Mathf.Round(2 * scale));
            subtitle.normal.textColor = Color.black;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                var outline = box;
                outline.position += new Vector2(dx, dy) * edge;
                subtitle.Draw(outline, content, false, false, false, false);
            }
            subtitle.normal.textColor = Color.white;
            subtitle.Draw(box, content, false, false, false, false);
        }

        Texture2D skipArt;

        public bool? SkipNotice(float age, bool paused)
        {
            var e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                GUIUtility.hotControl = GUIUtility.keyboardControl = 0;
                e.Use();
                return false;
            }

            var oldMatrix = GUI.matrix;
            BeginSurface();
            var box = NoticeBox;
            if (e.type == EventType.Repaint)
            {
                float t = Mathf.SmoothStep(0, 1, age / .18f);
                Paint(BoundsUI,new Color(.035f,.105f,.18f,.44f * Mathf.Clamp01(age / .12f)));
                Surface(box,Pearl,header:0);
                Weave(new Rect(box.x+8,box.yMax-106,box.width-16,104),new Color32(62,163,215,20));
                var card = new Rect(box.x+2,box.y+2,box.width-4,194);
                Paint(card,new Color32(237,250,255,255),10);
                GlowStrip(card,Color.white,10);
                Paint(new Rect(card.x+8,card.yMax,card.width-16,2),Rule);

                if (!skipArt) skipArt = Resources.Load<Texture2D>("LumaDeckSkip");
                var art = Center(box.x+106,box.y+98 + (1-t)*7,144+10*t);
                if (skipArt) GUI.DrawTexture(art,skipArt);
                else UiArt.Draw(art,UiIcon.Next);

                float x = box.x+204;
                Headline(new Rect(x,box.y+47,302,48),
                    ShortcutLabel("跳过开场动画？","略過開場動畫？","Skip the intro?","オープニングをスキップ？"),32,Ocean);
                Cut(new Rect(x+1,box.y+99,76*t,6),Lemon);
                Cut(new Rect(x+80,box.y+99,13*t,6),Pool);
                string detail = paused
                    ? ShortcutLabel("跳过后仍会保持暂停。","略過後仍會保持暫停。","Playback will stay paused.","スキップ後も一時停止のままです。")
                    : ShortcutLabel("之后可点「重播」再看一次。","之後可點「重播」再看一次。","Use Replay to watch it again.","「リプレイ」で見直せます。");
                PanelText(new Rect(x+2,box.y+112,336,50),detail,19,Slate);
            }

            bool cancel = ToolButton(NoticeClose,UiIcon.Close,DismissTitle,size:20,back:true);
            cancel |= SkipChoice(DeclineButton,ShortcutLabel("取消","取消","Cancel","キャンセル"),false);
            bool confirm = SkipChoice(ConfirmButton(true),ShortcutLabel("跳过","略過","Skip","スキップ"),true);
            FinishSurface();
            SetPanelMatrix(oldMatrix);
            return confirm || cancel ? confirm : (bool?)null;
        }

        bool SkipChoice(Rect rect, string label, bool primary)
        {
            int id = GUIUtility.GetControlID(FocusType.Keyboard,rect);
            bool hot = Hovered(rect,id);
            bool down = hot && GUIUtility.hotControl == id;
            var face = new Rect(rect.x-3,rect.y+(down ? 2 : hot ? -1 : 0),rect.width+6,rect.height);
            Enamel(face,primary ? PrimaryFill(hot,down) : hot ? Ice : Pearl,down ? 0 : 2);
            Headline(face,label,20,primary ? SunInk : InkBlue,TextAnchor.MiddleCenter);
            return Press(id,rect,null,!primary);
        }

        internal static Rect NoticeBox => Center(UiWidth / 2,UiHeight / 2,572,298);
        internal static Rect ConfirmButton(bool pair) => Center(NoticeBox.center.x + (pair ? 103 : 0),NoticeBox.yMax-52,174,48);
        internal static Rect DeclineButton => Center(NoticeBox.center.x-103,NoticeBox.yMax-52,174,48);
        internal static Rect NoticeClose => Center(NoticeBox.xMax-36,NoticeBox.y+38,40);

        bool? DrawNoticeDialog(float age, string detail, string title = null, string confirmText = null, bool twoButtons = true)
        {
            var oldMatrix = GUI.matrix;
            BeginSurface();
            var box = NoticeBox;
            Paint(ManagementOpen ? PreferencesBox : BoundsUI,new Color(0.035f,.105f,.18f,.39f * Mathf.Clamp01(age / .12f)));
            Surface(box,PaperWhite,16);
            string Local(string key,string fallback) => Strings.Get("Notice",key,fallback);
            Ribbon(box,title ?? Local("Title","通知"),304);
            bool cancel = ToolButton(NoticeClose,UiIcon.Close,DismissTitle,size:20,back:true);
            var symbol = ManagementPrompt switch
            {
                Prompt.Download => UiIcon.Download,
                Prompt.Busy => UiIcon.Refresh,
                Prompt.Clear or Prompt.Disable => UiIcon.Warning,
                Prompt.Info => UiIcon.Info,
                _ => twoButtons ? UiIcon.Next : UiIcon.Warning
            };
            if (Event.current.type == EventType.Repaint)
            {
                UiArt.Draw(Center(box.x+68,box.y+143,64),symbol);
                var body = new Rect(box.x+118,box.y+85,box.width-151,119);
                dialogDetail ??= new GUIStyle(text) { wordWrap = true, alignment = TextAnchor.MiddleLeft };
                dialogDetail.normal.textColor = Ocean.gamma;
                dialogDetail.fontSize = 18;
                labelContent.text = detail;
                while (dialogDetail.fontSize > 12 && dialogDetail.CalcHeight(labelContent,body.width) > body.height)
                    dialogDetail.fontSize--;
                GUI.Label(body,labelContent,dialogDetail);
            }
            if (twoButtons) cancel |= Chip(DeclineButton,Local("Cancel","取消"),UiIcon.Back);
            bool confirm = Chip(ConfirmButton(twoButtons),confirmText ?? Local("Confirm","确认"),
                ManagementPrompt == Prompt.Busy ? UiIcon.Back : UiIcon.Check,primary:true);
            FinishSurface();
            SetPanelMatrix(oldMatrix);
            return confirm || cancel ? confirm : (bool?)null;
        }

        public Action Draw(Library library, Stage current, bool paused, bool mute, string error, Action<SceneInfo> select)
        {
            var action = Action.None;
            var e = Event.current;
            if (Expanded && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Escape || e.keyCode == KeyCode.Tab)
                && string.IsNullOrEmpty(Input.compositionString))
            {
                if (dropdown != 0) { optionMotion.Stop(); dropdown = 0; }
                else if (!Typing)
                {
                    ShowList(current?.Info);
                    if (e.keyCode == KeyCode.Tab) Visible = false;
                }
                GUI.FocusControl(null);
                Typing = false;
                e.Use();
            }
            if (error != null)
                return DrawNoticeDialog(.3f, error, twoButtons: false).HasValue ? Action.CloseError : Action.None;
            if (Expanded) DrawBrowser(library, current, select);
            else if (current != null) action = DrawPlayer(library, current, paused, mute);
            DrawListNotice();
            return action;
        }
    }
}
