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
    internal sealed partial class Deck
    {
        static readonly SettingsPage[] Pages = { SettingsPage.General, SettingsPage.Audio, SettingsPage.Graphic,
            SettingsPage.Desktop, SettingsPage.Library, SettingsPage.Network, SettingsPage.About };
        static readonly UiIcon[] PageIcons = { UiIcon.Play, UiIcon.Sound, UiIcon.Picture, UiIcon.Wallpaper,
            UiIcon.Folder, UiIcon.Network, UiIcon.Info };
        // At rest, keep the first and last rows fully inside the scrolling page.
        static float LineHeight
        {
            get
            {
                float available = PreferencesArea.height;
                return available / Mathf.Clamp(Mathf.RoundToInt(available / 59),7,12);
            }
        }
        readonly ListMotion pageMotion = new(), choicesMotion = new();
        string[] popupItems;
        int popupRow, popupIndex;
        float popupScroll;
        float? dragOrigin;
        float dragOffset;
        Rect popupBox;
        int? picked;
        GUIStyle editText;
        internal static Rect PreferencesBox => Center(UiWidth/2,UiHeight/2,
            Mathf.Min(UiWidth-48,Mathf.Max(764,UiWidth*.76f)),Mathf.Min(UiHeight-36,Mathf.Max(554,UiHeight*.82f)));
        static float NavigationWidth => Mathf.Clamp(PreferencesBox.width*.211f,198,226);
        internal static Rect PreferencesArea
        {
            get
            {
                var box = PreferencesBox;
                float left = NavigationWidth+28;
                return new Rect(box.x+left,box.y+90,box.width-left-34,box.height-115);
            }
        }
        internal static Rect PreferencesTab(int index)
        {
            var box = PreferencesBox;
            float step = Mathf.Min(68,Mathf.Floor((box.height-159)/Pages.Length));
            return new Rect(box.x+14,box.y+91+index*step,NavigationWidth-28,step-6);
        }
        internal static Rect PreferencesRow(int index) => new Rect(0,index*LineHeight,PreferencesArea.width-20,LineHeight);
        internal static Rect PreferencesInput(int index, float width = 0)
        {
            var r = PreferencesRow(index);
            if (width <= 0) width = Mathf.Clamp(r.width*.36f,224,368);
            return Center(r.xMax-width/2,r.center.y,width,Mathf.Min(50,LineHeight-18));
        }
        internal static Rect PreferencesTransport(int index) =>
            Center(PreferencesBox.x+NavigationWidth/2+(index-1)*54,PreferencesBox.yMax-34,42);
        internal static Rect DismissSettings => Center(PreferencesBox.xMax-39,PreferencesBox.y+44,42);
        internal float PanelOffset => settingsScroll;
        internal Rect PickerBounds => popupBox;

        string GroupTitle(SettingsPage page) => page switch
        {
            SettingsPage.General => ShortcutLabel("播放", "播放", "Playback", "再生"),
            SettingsPage.Audio => ShortcutLabel("声音", "聲音", "Audio", "サウンド"),
            SettingsPage.Graphic => ShortcutLabel("画面", "畫面", "Display", "画面"),
            SettingsPage.Desktop => ShortcutLabel("桌面", "桌面", "Desktop", "デスクトップ"),
            SettingsPage.Library => ShortcutLabel("资源管理", "資源管理", "Resources", "リソース"),
            SettingsPage.Network => ShortcutLabel("网络", "網路", "Network", "ネットワーク"),
            _ => ShortcutLabel("关于", "關於", "About", "アプリ情報")
        };

        // Switching a section must release the current drag and any uncommitted text.
        internal void StopSettingsInput()
        {
            dragOrigin = null;
            pageMotion.Stop();
            CloseChoices();
            ResetSettingsInput();
            proxyText = ProxyAddress;
            feedText = customFeed;
        }

        void RefreshMonitorOptions(DesktopHost.Display[] screens)
        {
            if (!DesktopHost.SameLayout(monitors, screens) && popupRow == 0) CloseChoices();
            RefreshMonitors(screens);
        }

        void SelectPage(SettingsPage page)
        {
            settingsPage = page;
            languageMenu = failedLanguage = LanguageMenu.None;
            ResetSettingsScroll();
            StopSettingsInput();
            nextMonitors = 0;
        }

        void CloseChoices()
        {
            popupItems = null;
            picked = null;
            choicesMotion.Stop();
        }

        Action DrawSession(Library library, Stage stage, bool paused, bool mute)
        {
            var e = Event.current;
            if (closing >= 0 && e.type != EventType.Repaint)
            {
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) e.Use();
                return Action.None;
            }
            var shade = Dim;
            shade.a *= MenuFade;
            Paint(BoundsUI,shade);
            if (ManagementOpen)
            {
                if (e.type == EventType.Repaint)
                {
                    framePassive = true;
                    DrawPreferences(library, stage, paused, mute);
                    framePassive = false;
                }
                DrawManagementNotice();
                return Action.None;
            }
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && string.IsNullOrEmpty(Input.compositionString))
            {
                if (popupItems != null) CloseChoices();
                else if (!settings || !CancelNetworkEdit())
                {
                    GUI.FocusControl(null);
                    ClosePanels();
                }
                e.Use();
                return Action.None;
            }
            if (popupItems == null && MuteShortcut(e) && GUI.GetNameOfFocusedControl() is not (ProxyControl or FeedControl))
            {
                e.Use();
                return Action.Mute;
            }
            var result = settings ? DrawPreferences(library, stage, paused, mute) : DrawSceneOptions(library, stage, paused);
            FinishSurface();
            return result;
        }

        internal static Rect SceneControls
        {
            get
            {
                float width = Mathf.Clamp(UiWidth*.36f, 426, 538);
                float height = Mathf.Min(UiHeight-40, Mathf.Clamp(UiHeight*.84f, 560, 680));
                return Center(UiWidth-Mathf.Clamp(UiWidth*.03f,20,58)-width/2, UiHeight/2, width, height);
            }
        }

        internal static Rect SceneDismiss => Center(SceneControls.xMax-37,SceneControls.y+38,42);
        internal static Rect SceneRow(int row, bool right = false)
        {
            var box = SceneControls;
            float gap = (box.height - 140)/8;
            float y = box.y+69 + gap*(row+.5f);
            if (row < 6) return Center(box.center.x,y,box.width-40,gap-4);
            float width = (box.width-54)/2;
            return Center(box.center.x+(right ? 1 : -1)*(width/2+7),y,width,Mathf.Min(48,gap-8));
        }

        internal static Rect SceneFooter => new Rect(SceneControls.x+20,SceneControls.yMax-61,SceneControls.width-40,42);

        // Reuse the UI font and return it to single-line mode before the next control.
        void PanelText(Rect box, string value, int size, Color color, bool bold = false)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(value)) return;
            words.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            words.alignment = TextAnchor.MiddleLeft;
            words.normal.textColor = color.gamma;
            words.wordWrap = true;
            words.fontSize = size;
            labelContent.text = value;
            while (words.fontSize > 11 && words.CalcHeight(labelContent,box.width) > box.height) words.fontSize--;
            GUI.Label(box,labelContent,words);
            words.wordWrap = false;
        }

        string NotInScene => ShortcutLabel("本场景不支持","此場景不支援","Not in this scene","このシーンでは使用不可");
        string TalkTitle => ShortcutLabel("对话","對話","Talk","会話");
        string ResetViewTitle => ShortcutLabel("重置视角","重設視角","Reset view","視点リセット");

        bool SceneFlag(int row, UiIcon icon, string title, bool on, bool available)
        {
            var r = SceneRow(row);
            Paint(r, available && Over(r) ? Frost : Color.white, 7);
            UiArt.Draw(Center(r.x+28,r.center.y,32),icon,available ? 1f : .55f);
            Type(new Rect(r.x+54,r.y,r.width-(available ? 121 : 198),r.height),title,17,available ? InkBlue : Subtle,true);
            if (available) return Toggle(r,on);
            Type(new Rect(r.xMax-135,r.y,124,r.height),NotInScene,13,Subtle,false,TextAnchor.MiddleRight);
            return false;
        }

        void InactiveSceneButton(Rect r, UiIcon icon, string title, string reason)
        {
            Paint(r,Frost,7);
            UiArt.Draw(Center(r.x+25,r.center.y,29),icon,.55f);
            Type(new Rect(r.x+47,r.y,r.width-55,r.height*.54f),title,14,Subtle,true);
            Type(new Rect(r.x+47,r.y+r.height*.47f,r.width-55,r.height*.5f),reason,12,Subtle);
        }

        Action DrawSceneOptions(Library library, Stage stage, bool paused)
        {
            var box = SceneControls;
            var e = Event.current;
            var info = stage.Info;
            var audio = stage.Audio;
            var result = Action.None;
            if (e.type == EventType.MouseDown && !Over(box))
            {
                e.Use();
                ClosePanels();
                return result;
            }
            Surface(box,PaperWhite,22,65);
            Ribbon(box,SceneTitle,179);
            PanelText(new Rect(box.x+220,box.y+9,box.width-282,51),info.NameFor(Strings.Locale),17,InkBlue,true);
            if (ToolButton(SceneDismiss,UiIcon.Close,DismissTitle,size:20,back:true)) ClosePanels();

            if (SceneFlag(0,UiIcon.Tap,ShortcutLabel("点击互动","點擊互動","Tap interaction","タップ反応"),
                stage.Enabled(Stage.Option.Tap),stage.Pointer.Bodies.Length > 0)) stage.Toggle(Stage.Option.Tap);
            if (SceneFlag(1,UiIcon.Drag,ShortcutLabel("视线与拖动","視線與拖曳","Gaze and drag","視線とドラッグ"),
                stage.Enabled(Stage.Option.Drag),stage.Pointer.Zones.Length > 0)) stage.Toggle(Stage.Option.Drag);
            if (SceneFlag(2,UiIcon.Picture,ShortcutLabel("色彩校正","色彩校正","Color grading","色調補正"),
                stage.Enabled(Stage.Option.Grading),stage.Actor.Grading)) stage.Toggle(Stage.Option.Grading);
            if (SceneFlag(3,UiIcon.Eye,ShortcutLabel("色差效果","色差效果","Chromatic aberration","色収差"),
                stage.Enabled(Stage.Option.Aberration),stage.Actor.Aberration)) stage.Toggle(Stage.Option.Aberration);
            if (SceneFlag(4,UiIcon.Pin,ShortcutLabel("设为默认场景","設為預設場景","Use as default","既定のシーンに設定"),
                DefaultScene == info.Key,true)) SetDefault(info);
            if (SceneFlag(5,UiIcon.Subtitle,ShortcutLabel("显示字幕","顯示字幕","Show subtitles","字幕を表示"),
                audio.Subtitles,!info.Scenario)) result = Action.Subtitles;
            if (info.Scenario || audio.NextVoice == audio.Voice)
                InactiveSceneButton(SceneRow(6),UiIcon.Voice,VoiceTitle,info.Scenario ? NotInScene : VoiceCodes[(int)audio.Voice]);
            else if (Chip(SceneRow(6),VoiceTitle + "   " + VoiceCodes[(int)audio.Voice],UiIcon.Voice))
                result = Action.Voice;
            if (info.Scenario || audio.NextLanguage == audio.Language)
                InactiveSceneButton(SceneRow(6,true),UiIcon.Language,SubtitleTitle,info.Scenario ? NotInScene : CaptionCodes[(int)audio.Language]);
            else if (Chip(SceneRow(6,true),SubtitleTitle + "   " + CaptionCodes[(int)audio.Language],UiIcon.Language))
                result = Action.Language;
            if (!stage.Actor.CanTalk(paused))
                InactiveSceneButton(SceneRow(7),UiIcon.Tap,TalkTitle,paused ?
                    ShortcutLabel("请先继续播放","請先繼續播放","Resume first","再生を再開してください") :
                    ShortcutLabel("暂不可用","暫時無法使用","Unavailable","現在は使用不可"));
            else if (Chip(SceneRow(7),TalkTitle,UiIcon.Tap)) { result = Action.Talk; ClosePanels(); }
            if (Chip(SceneRow(7,true),ResetViewTitle,UiIcon.Reset)) result = Action.Reset;
            Paint(new Rect(box.x+20,box.yMax-70,box.width-40,1),Rule);
            if (Chip(SceneFooter,ShortcutLabel("查看全部收藏","查看全部收藏","All favorites","お気に入り一覧"),UiIcon.Heart))
                ShowList(info,true);
            return result;
        }

        bool Toggle(Rect box, bool on)
        {
            SwitchMark(Center(box.xMax-34,box.center.y,48,26),on);
            return Press(box);
        }

        void RowTitle(int row, string title, string detail = null, float right = 0)
        {
            var box = PreferencesRow(row);
            if (right == 0) right = PreferencesInput(row).width+16;
            Paint(new Rect(box.x,box.yMax-1,box.width,1),Rule);
            UiArt.Draw(Center(box.x+17,box.center.y,29),SectionIcons[row]);
            var label = new Rect(box.x+41,box.y,box.width-right-41,box.height);
            if (detail == null) PanelText(label,title,16,InkBlue,true);
            else
            {
                Type(new Rect(label.x,box.center.y-26,label.width,27),title,16,InkBlue,true);
                PanelText(new Rect(label.x,box.center.y-3,label.width,30),detail,13,Subtle);
            }
        }

        bool Option(int row, string title, bool on, string detail = null)
        {
            var box = PreferencesRow(row);
            if (popupItems == null && !framePassive && Over(box)) Paint(Grow(box,-2),Pearl,8);
            RowTitle(row,title,detail,68);
            return Toggle(box,on);
        }

        void StoreOption(int row, string title, string key, ref bool enabled, string detail = null)
        {
            if (!Option(row, title, enabled, detail)) return;
            enabled = !enabled;
            if (remember) PlayerPrefs.SetInt(key, enabled ? 1 : 0);
        }

        int Pick(int row, string title, int current, string[] items, string fallback = null, bool acceptCurrent = false)
        {
            var box = PreferencesInput(row);
            RowTitle(row, title);
            bool open = popupItems != null && popupRow == row;
            Paint(box, open ? Ice : Over(box) ? Rule : Frost, 11);
            PanelText(new Rect(box.x+14,box.y,box.width-53,box.height),current < 0 ? fallback :
                items[current],15,open ? Accent : InkBlue,true);
            UiArt.Draw(Center(box.xMax-20,box.center.y,25),UiIcon.More);
            if (Press(box))
            {
                GUI.FocusControl(null);
                popupItems = items;
                popupIndex = current;
                popupRow = row;
                pageMotion.Stop();
                popupScroll = Mathf.Max(0, current - 2) * 39;
                popupBox = PickerRect();
            }
            if (picked.HasValue && row == popupRow)
            {
                int result = picked.Value;
                CloseChoices();
                return !acceptCurrent && result == current ? -1 : result;
            }
            return -1;
        }

        Rect PickerRect()
        {
            var input = PreferencesInput(popupRow);
            input.position += PreferencesArea.position - Vector2.up * settingsScroll;
            float width = Mathf.Max(input.width,282);
            float height = Mathf.Min(7,popupItems.Length)*39 + 16;
            float y = input.yMax+4;
            if (y+height > PreferencesBox.yMax-12) y = input.y-height-4;
            return new Rect(input.xMax-width,Mathf.Max(PreferencesBox.y+12,y),width,height);
        }

        void DrawPicker()
        {
            var e = Event.current;
            var anchor = PickerRect();
            if (anchor != popupBox)
            {
                choicesMotion.Stop();
                popupBox = anchor;
            }
            if (e.type == EventType.MouseDown && !Over(Grow(popupBox,-8))) { e.Use(); CloseChoices(); return; }
            Surface(popupBox, Color.white, 13, 0);
            var view = Grow(popupBox, -8);
            var rail = new Rect(view.xMax - 6, view.y, 6, view.height);
            var thumb = choicesMotion.Move(view, rail, popupItems.Length * 39, ref popupScroll, false);
            GUI.BeginGroup(view);
            for (int i = 0; i < popupItems.Length; i++)
            {
                var rect = new Rect(0, i * 39 - popupScroll, view.width-8, 37);
                if (rect.yMax < 0 || rect.y > view.height) continue;
                if (i == popupIndex || Over(rect)) Paint(rect, i == popupIndex ? Ice : Frost, 10);
                PanelText(new Rect(rect.x+9,rect.y,rect.width-42,rect.height),popupItems[i],15,
                    i == popupIndex ? Accent : InkBlue,i == popupIndex);
                if (i == popupIndex) UiArt.Draw(Center(rect.xMax-17,rect.center.y,25),UiIcon.Check);
                rect.position += view.position;
                if (choicesMotion.Clicked(rect)) { picked = i; ButtonPressed?.Invoke(false); }
            }
            GUI.EndGroup();
            DrawScrollbar(rail, thumb);
        }

        Action DrawPreferences(Library library, Stage stage, bool paused, bool mute)
        {
            var box = PreferencesBox;
            var area = PreferencesArea;
            var e = Event.current;
            if (settingsPage == SettingsPage.Desktop && Time.unscaledTimeAsDouble >= nextMonitors)
            {
                RefreshMonitorOptions(DesktopHost.Displays());
            }
            float height = PageRows * LineHeight;
            settingsScroll = Mathf.Clamp(settingsScroll,0,Mathf.Max(0,height-area.height));
            bool locked = popupItems != null;
            if (locked && e.type != EventType.Repaint)
            {
                DrawPicker();
                if (!picked.HasValue) return Action.None;
            }
            if (!locked && !FinishSettingsEdit(e)) return Action.None;
            if (e.type == EventType.MouseDown && !Over(box))
            {
                e.Use();
                ClosePanels();
                return Action.None;
            }
            Surface(box, PaperWhite, 24);
            Paint(new Rect(box.x+1,box.y+81,NavigationWidth-1,box.height-82),Pearl,10);
            Weave(new Rect(box.x+2,box.y+84,NavigationWidth-5,box.height-86),new Color32(105,188,220,14));
            Ribbon(box,OptionsTitle,(int)NavigationWidth-25);
            Headline(new Rect(area.x,box.y+20,area.width-60,48),GroupTitle(settingsPage),23,Ocean);
            for (int i = 0; i < Pages.Length; i++)
            {
                var tab = PreferencesTab(i);
                bool on = Pages[i] == settingsPage;
                if (on || Over(tab)) Enamel(tab,on ? Ocean : Ice,2);
                if (on) Paint(new Rect(tab.xMax-15,tab.y+14,4,tab.height-28),Lemon,2);
                UiArt.Draw(Center(tab.x+26,tab.center.y,30),PageIcons[i],tint:on ? Color.white : null);
                Headline(new Rect(tab.x+48,tab.y,tab.width-65,tab.height),GroupTitle(Pages[i]),17,on ? Color.white : Ocean);
                if (!on && Press(tab))
                {
                    GUI.FocusControl(null);
                    if (Pages[i] == SettingsPage.Library)
                    {
                        ClosePanels();
                        return Action.Assets;
                    }
                    SelectPage(Pages[i]);
                }
            }
            if (ToolButton(DismissSettings,UiIcon.Close,DismissTitle,size:20, back:true))
            {
                GUI.FocusControl(null);
                ClosePanels();
                return Action.None;
            }
            Cut(Center(box.x+NavigationWidth/2,box.yMax-34,NavigationWidth-19,51),Ocean);
            if (ToolButton(PreferencesTransport(0),paused ? UiIcon.Play : UiIcon.Pause,
                paused ? ShortcutLabel("继续","繼續","Resume","再開") : ShortcutLabel("暂停","暫停","Pause","一時停止"),paused,true))
                return Action.Pause;
            if (ToolButton(PreferencesTransport(1),mute ? UiIcon.Mute : UiIcon.Sound,
                mute ? ShortcutLabel("取消静音","取消靜音","Unmute","消音解除") : ShortcutLabel("静音","靜音","Mute","消音"),mute,true))
                return Action.Mute;
            if (ToolButton(PreferencesTransport(2),UiIcon.Replay,ReplayTitle,dark:true))
            {
                ClosePanels();
                return Action.Replay;
            }
            var rail = new Rect(area.xMax-6, area.y, 6, area.height);
            if (e.type == EventType.MouseDown && e.button == 0 && Over(area) && !Over(rail))
            {
                pageMotion.Stop();
                dragOrigin = e.mousePosition.y;
                dragOffset = settingsScroll;
            }
            if (dragOrigin.HasValue && e.type == EventType.MouseDrag && Mathf.Abs(e.mousePosition.y - dragOrigin.Value) > 5)
            {
                GUIUtility.hotControl = 0;
                settingsScroll = Mathf.Clamp(dragOffset + dragOrigin.Value - e.mousePosition.y,0,Mathf.Max(0,height-area.height));
                e.Use();
            }
            if (e.rawType is EventType.MouseUp or EventType.Ignore or EventType.MouseLeaveWindow) dragOrigin = null;
            var track = new Rect(rail.x,rail.y,0,rail.height);
            bool wheel = e.type == EventType.ScrollWheel && Over(area);
            if (wheel) track = area;
            var thumb = pageMotion.Move(track,rail,height,ref settingsScroll,false,!locked);
            DrawScrollbar(rail, thumb);
            Action choice;
            if (e.type == EventType.Repaint)
            {
                GUI.BeginClip(area);
                GUI.BeginClip(new Rect(0,-settingsScroll,area.width,Mathf.Max(area.height, height)));
                choice = DrawSection(library,stage);
                GUI.EndClip();
                GUI.EndClip();
            }
            else
            {
                var p = e.mousePosition;
                e.mousePosition = area.Contains(p) || GUIUtility.hotControl != 0
                    ? p - area.position + Vector2.up * settingsScroll : -Vector2.one;
                choice = DrawSection(library,stage);
                e.mousePosition = p;
            }
            if (popupItems != null && e.type == EventType.Repaint) DrawPicker();
            return choice;
        }
    }
}
