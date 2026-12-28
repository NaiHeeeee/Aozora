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
        const int ToolCount = 3;
        int ToolSize => Strings.Locale is "zh" or "zh-TW" ? 18 : 20;
        int LibrarySize => ToolSize + 6;
        const float PlateHeight = 54, IconSize = 72;
        static readonly Color ToolInk = new Color32(16,71,101,255);
        readonly float[] toolWidths = new float[ToolCount];
        float libraryWidth;
        string dockLocale;
        Vector2Int dockSize;
        Vector2Int lastSize;
        bool maximized;
        internal float Shift => (1 - Mathf.SmoothStep(0, 1, Age / DockDuration)) * 150;
        internal Rect Identity => new Rect(14, 16 - Shift, 312, 58);
        internal Rect HeartRect => Center(Identity.xMax-37, Identity.center.y, 46);
        internal Rect Reveal
        {
            get
            {
                float age = Time.unscaledTime - restoreStarted;
                float distance = Mathf.Min(age, RestoreDelay + RestoreDuration - age);
                return new Rect(UiWidth - 67, 16 - 82 * (1 - Mathf.SmoothStep(0,1,distance / .22f)), 50, 43);
            }
        }
        internal Rect WindowRect(int index) => new Rect(UiWidth - 22 - 53 * (index switch { 0 => 3, 1 => 2, 2 => 1, _ => 4 }),
            18 - Shift, 51, 44);
        internal Rect PlayRect => new Rect(78, 85-Shift, 51, 45);
        internal Rect MoveRect(int by) => Center(by < 0 ? 46-Shift : UiWidth-46+Shift,UiHeight*.5f,56,80);
        internal Rect SetPaper => new Rect(139, 85-Shift, 156, 45);
        static float DockInset => Mathf.Clamp(Mathf.Round(UiWidth*.025f),20,46);

        void MeasureDock()
        {
            var size = new Vector2Int(Screen.width,Screen.height);
            if (dockLocale == Strings.Locale && dockSize == size) return;
            dockLocale = Strings.Locale;
            dockSize = size;
            float dockWidth = UiWidth;
            float span = Mathf.Clamp(Mathf.Round(dockWidth*.095f),104,112);
            for (int i = 0; i < ToolCount; i++)
            {
                PrepareHeadline(ToolTitle(i),ToolSize);
                // Leave 8 pixels per side and absorb fractional glyph rounding at small UI scales.
                toolWidths[i] = Mathf.Max(span,Mathf.Ceil((roundTitle.CalcSize(labelContent).x+16)/8)*8);
            }
            PrepareHeadline(LibraryTitle,LibrarySize);
            libraryWidth = Mathf.Max(Mathf.Clamp(Mathf.Round(dockWidth*.15f),176,196),Mathf.Ceil(roundTitle.CalcSize(labelContent).x)+40);
        }

        // Input can arrive after a locale or window change and before the next repaint.
        internal Rect BottomBar
        {
            get
            {
                MeasureDock();
                return new Rect(DockInset,UiHeight-19-PlateHeight+Shift,
                    toolWidths[0]+toolWidths[1]+toolWidths[2]+24,PlateHeight);
            }
        }

        internal Rect PlayerStrip
        {
            get
            {
                MeasureDock();
                return new Rect(UiWidth-DockInset-libraryWidth,UiHeight-85+Shift,libraryWidth,60);
            }
        }

        internal Rect FolderTab => new Rect(PlayerStrip.position+new Vector2(14,-54),new Vector2(86,54));

        internal Rect NameRect => new Rect(Identity.x,Identity.y,Identity.width-65,Identity.height);
        internal Rect ReplayRect => new Rect(18,85-Shift,51,45);

        internal Rect BottomTool(int index)
        {
            var bar = BottomBar;
            float x = bar.x+14;
            for (int i = 0; i < index; i++) x += toolWidths[i];
            return new Rect(x,bar.y-38,toolWidths[index]-4,bar.height+38);
        }

        static bool ToolTarget(Rect tool, Vector2 p) => tool.Contains(p) &&
            (p.y >= tool.yMax-PlateHeight || Mathf.Abs(p.x-tool.center.x) <= 34);

        bool LibraryTarget(Vector2 p) => PlayerStrip.Contains(p) || FolderTab.Contains(p);

        internal float DockTop(float left, float right)
        {
            var folder = FolderTab;
            if (left < folder.xMax && right > folder.x) return folder.y;
            var bar = BottomBar;
            if (left < bar.xMax && right > bar.x) return BottomTool(0).y;
            var button = PlayerStrip;
            return left < button.xMax && right > button.x ? button.y : UiHeight;
        }

        bool PlayerHit(Vector2 p)
        {
            if (Popup || Expanded) return true;
            if (!Visible) return Reveal.Contains(p);
            if (Identity.Contains(p) || SetPaper.Contains(p) || ReplayRect.Contains(p) || PlayRect.Contains(p) ||
                BottomBar.Contains(p) || LibraryTarget(p) || MoveRect(-1).Contains(p) || MoveRect(1).Contains(p)) return true;
            for (int i = 0; i < ToolCount; i++) if (ToolTarget(BottomTool(i),p)) return true;
            for (int i = 0; i < 4; i++) if (WindowRect(i).Contains(p)) return true;
            return false;
        }

        void DrawNameplate(SceneInfo scene)
        {
            var box = Identity;
            var name = NameRect;
            Enamel(box, Ocean);
            Paint(new Rect(box.x+15,box.y+8,5,box.height-16),Pool,2.5f);
            Headline(new Rect(box.x+30,box.y+1,name.width-36,34),scene.NameFor(Strings.Locale),22,Color.white);
            Type(new Rect(box.x+31,box.y+31,112,24),scene.Scenario ? StoryTitle : HomeTitle,13,Sky,true);
            Type(new Rect(box.x+145,box.y+31,90,24),scene.Id.ToString(),13,Sky,true,TextAnchor.MiddleRight);
            var heart = HeartRect;
            bool favorite = IsFavorite(scene);
            Paint(Center(heart.x-5,heart.center.y,1,36),BlueGrey);
            int id = GUIUtility.GetControlID(FocusType.Keyboard,heart);
            bool over = Hovered(heart,id);
            if (over) Paint(heart,Slate,10);
            UiArt.Draw(Center(heart.center.x,heart.center.y,over && GUIUtility.hotControl == 0 ? 40 : 37),
                favorite ? UiIcon.Heart : UiIcon.HeartOff,tint:favorite ? null : Color.white);
            if (Press(id,heart,StarLabel(favorite),false,dark:true)) Favorite(scene);
        }

        void DrawTransport(bool paused, ref Action action)
        {
            bool Arrow(int direction, UiIcon icon, string label)
            {
                var r = MoveRect(direction);
                int id = GUIUtility.GetControlID(FocusType.Keyboard,r);
                bool hover = Hovered(r,id);
                float dx = hover && GUIUtility.hotControl == 0 ? direction*2 : 0;
                float x = r.center.x+dx, y = r.center.y;
                Paint(Center(x,y+3,48),Lift,24);
                Paint(Center(x,y+1,46),new Color32(171,205,224,230),23);
                Paint(Center(x,y,44),hover ? Ice : WhiteGlass,22);
                UiArt.Draw(Center(x,y,36),icon);
                return Press(id,r,label,false);
            }
            if (Arrow(-1,UiIcon.Left,ShortcutLabel("上一场景","上一場景","Previous scene","前のシーン"))) action = Action.Back;
            if (Arrow(1,UiIcon.Right,ShortcutLabel("下一场景","下一場景","Next scene","次のシーン"))) action = Action.Next;
            var replay = ReplayRect;
            Enamel(replay,WhiteGlass,2);
            if (ToolButton(replay,UiIcon.Replay,ReplayTitle,size:25)) action = Action.Replay;
            Enamel(PlayRect,paused ? Ice : WhiteGlass,2);
            if (ToolButton(PlayRect,paused ? UiIcon.Play : UiIcon.Pause,paused ?
                ShortcutLabel("继续","繼續","Resume","再開") : ShortcutLabel("暂停","暫停","Pause","一時停止"),size:25)) action = Action.Pause;

            var paper = SetPaper;
            int paperId = GUIUtility.GetControlID(FocusType.Keyboard,paper);
            bool hot = Hovered(paper,paperId);
            bool held = hot && GUIUtility.hotControl == paperId;
            var face = paper;
            face.y += held ? 1 : hot ? -1 : 0;
            Enamel(face,PrimaryFill(hot,held),held ? 0 : 2);
            UiArt.Draw(Center(face.x+29,face.center.y,33),UiIcon.Wallpaper,tint:SunInk);
            Headline(new Rect(face.x+48,face.y,face.width-63,face.height),
                ShortcutLabel("设为壁纸","設為桌布","Wallpaper","壁紙に設定"),18,SunInk,TextAnchor.MiddleCenter);
            if (Press(paperId,paper,ShortcutLabel("返回窗口 · Ctrl+Alt+L","返回視窗 · Ctrl+Alt+L",
                "Return to window · Ctrl+Alt+L","ウィンドウに戻る · Ctrl+Alt+L"),false)) action = Action.Desktop;
        }

        string SceneTitle => ShortcutLabel("场景选项","場景選項","Scene options","シーン設定");
        string ReplayTitle => ShortcutLabel("重播场景和音乐","重播場景與音樂","Replay scene and music","シーンと音楽を再生し直す");
        string ToolTitle(int i) => i switch
        {
            0 => SceneTitle,
            1 => MusicTitle,
            _ => ShortcutLabel("视角","視角","Camera","視点")
        };

        void DrawBottom(Library library, Stage stage, ref Action action)
        {
            var bar = BottomBar;
            Enamel(bar,WhiteGlass);
            for (int i = 0; i < ToolCount; i++)
            {
                var r = BottomTool(i);
                int id = GUIUtility.GetControlID(FocusType.Keyboard,r);
                bool hot = Hovered(r,id) && ToolTarget(r,Event.current.mousePosition);
                float lift = hot ? GUIUtility.hotControl == id ? -1 : 3 : 0;
                if (hot)
                {
                    Cut(new Rect(r.x,bar.y+2,r.width,bar.height-4),Ice);
                    Cut(Center(r.center.x,bar.yMax-2,r.width*.56f,4),CyanEdge);
                }
                UiArt.DrawDock(Center(r.center.x,bar.y-6-lift,IconSize),i);
                // At native scale the two short Chinese labels start one pixel higher.
                float titleY = bar.yMax-34;
                if (ToolSize == 18 && UiScale == 1 && i != 0) titleY++;
                Headline(new Rect(r.x,titleY,r.width,30),ToolTitle(i),ToolSize,
                    hot ? Ocean : ToolInk,TextAnchor.MiddleCenter);
                if (i == 1 && stage.Audio.UseCustomMusic)
                    UiArt.Draw(Center(r.center.x+25,bar.y+9-lift,22),UiIcon.Check);
                string hint = i != 0 ? null : stage.Info.Scenario ?
                    ShortcutLabel("互动、画面和默认场景","互動、畫面和預設場景","Interaction, picture and default scene","ふれあい・画面・既定のシーン") :
                    ShortcutLabel("互动、画面、字幕和配音","互動、畫面、字幕與配音",
                        "Interaction, picture, subtitles and voice","ふれあい・画面・字幕・ボイス");
                if (!Press(id,r,hint,false,hot)) continue;
                if (i == 0) OpenMenu();
                else if (i == 1) Music.Open(library,stage);
                else action = Action.EditView;
            }

            var button = PlayerStrip;
            int libraryId = GUIUtility.GetControlID(FocusType.Keyboard,button);
            bool over = !framePassive && (GUIUtility.hotControl == 0 || GUIUtility.hotControl == libraryId) &&
                LibraryTarget(Event.current.mousePosition);
            float rise = over ? GUIUtility.hotControl == libraryId ? -1 : 3 : 0;
            UiArt.DrawDock(Center(FolderTab.center.x,button.y-5-rise,92),ToolCount);
            Enamel(button,over ? Slate : Ocean);
            Headline(new Rect(button.x+10,button.y-2,button.width-20,button.height),
                LibraryTitle,LibrarySize,Color.white,TextAnchor.MiddleCenter);
            Paint(new Rect(button.xMax-59,button.yMax-7,40,4),Lemon,2);
            if (notifications.Count > 0) UpdateDot(button.xMax-6,button.y+3);
            if (Press(libraryId,button,null,false,over,dark:true)) ShowList(stage.Info);
        }

        string LibraryTitle => ShortcutLabel("场景库", "場景庫", "Library", "ライブラリ");
        string HomeTitle => ShortcutLabel("记忆大厅", "回憶大廳", "Lobby", "メモリアル");
        string StoryTitle => ShortcutLabel("剧情", "劇情", "Story", "ストーリー");
        string MusicTitle => ShortcutLabel("音乐", "音樂", "Music", "音楽");
        string OptionsTitle => ShortcutLabel("设置", "設定", "Settings", "設定");
        string DismissTitle => ShortcutLabel("关闭", "關閉", "Close", "閉じる");
        string FavoritesTitle => ShortcutLabel("收藏", "收藏", "Favorites", "お気に入り");
        string StarLabel(bool on) => on ? ShortcutLabel("取消收藏", "取消收藏", "Remove from favorites", "お気に入り解除") :
            ShortcutLabel("收藏场景", "收藏場景", "Add to favorites", "お気に入りに追加");

        Action DrawPlayer(Library library, Stage stage, bool paused, bool mute)
        {
            if (shown != stage) { shown = stage; started = Time.unscaledTime; }
            BeginSurface();
            if (menu) return DrawSession(library, stage, paused, mute);
            if (Music.Visible)
            {
                var e = Event.current;
                if (MuteShortcut(e) && !Music.Searching && !Music.Closing) { e.Use(); return Action.Mute; }
                Music.Draw(library, stage);
                return Action.None;
            }
            if (!Visible)
            {
                var reveal = Reveal;
                if (reveal.yMax > 0)
                {
                    Surface(reveal, Night, 15);
                    if (ToolButton(reveal, UiIcon.Eye, ShortcutLabel("显示控制条", "顯示控制列", "Show controls", "操作バーを表示"), dark: true))
                        Visible = true;
                }
                if (Event.current.type == EventType.MouseUp && Event.current.button == 0)
                    restoreStarted = Time.unscaledTime;
                return Action.None;
            }
            var action = Action.None;
            var info = stage.Info;
            var audio = stage.Audio;
            if (audio.MusicError)
            {
                audio.MusicError = false;
                noticeStart = Time.unscaledTime;
                noticeTitle = ShortcutLabel("音乐不可用", "音樂無法使用", "Music unavailable", "楽曲を読み込めません");
                noticeDetail = ShortcutLabel("请检查本地曲库", "請檢查本機曲庫", "Check local music files", "ファイルを確認してください");
            }
            DrawNameplate(info);
            var size = new Vector2Int(Screen.width,Screen.height);
            if (size != lastSize) { lastSize = size; maximized = DesktopHost.WindowMaximized; }
            Enamel(new Rect(WindowRect(3).x-10,WindowRect(3).y,228,44),WhiteGlass,2);
            if (ToolButton(WindowRect(3),mute ? UiIcon.Mute : UiIcon.Sound,mute ?
                ShortcutLabel("取消静音 · M","取消靜音 · M","Unmute · M","消音解除 · M") :
                ShortcutLabel("静音 · M","靜音 · M","Mute · M","消音 · M"),mute,size:22)) action = Action.Mute;
            if (ToolButton(WindowRect(0),UiIcon.Settings,OptionsTitle,size:22)) OpenMenu(true);
            if (ToolButton(WindowRect(1),maximized ? UiIcon.Restore : UiIcon.Maximize,maximized ?
                ShortcutLabel("还原窗口","還原視窗","Restore","元に戻す") : ShortcutLabel("最大化","最大化","Maximize","最大化"),size:22))
                action = Action.Maximize;
            if (ToolButton(WindowRect(2),UiIcon.Hide,ShortcutLabel("隐藏界面 · Tab","隱藏介面 · Tab","Hide interface · Tab","画面を隠す · Tab"),size:22))
                Visible = false;
            DrawTransport(paused,ref action);
            DrawBottom(library,stage,ref action);
            FinishSurface();
            return action;
        }
    }
}
