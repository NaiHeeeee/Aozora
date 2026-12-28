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
        string VoiceTitle => ShortcutLabel("配音", "配音", "Voice", "ボイス");
        string SubtitleTitle => ShortcutLabel("字幕语言", "字幕語言", "Subtitles", "字幕言語");
        string SameCategory => ShortcutLabel("同类场景", "同類場景", "Same category", "同じ種類のシーン");
        string FullyCovered => ShortcutLabel("完全遮挡", "完全遮蔽", "Fully covered", "全体が隠れたとき");
        string PartlyCovered => ShortcutLabel("部分遮挡", "部分遮蔽", "Partially covered", "一部が隠れたとき");
        string SceneDefault => ShortcutLabel("沿用场景设置", "沿用場景設定", "Per scene", "シーンごと");
        string CheckUpdates => ShortcutLabel("检查更新", "檢查更新", "Check for updates", "更新を確認");

        static readonly UiIcon[] PlaybackIcons = { UiIcon.Language, UiIcon.Voice, UiIcon.Subtitle, UiIcon.Pin,
            UiIcon.Picture, UiIcon.Next, UiIcon.Random, UiIcon.Library, UiIcon.Play, UiIcon.Power, UiIcon.Settings, UiIcon.Tap };
        static readonly UiIcon[] AudioIcons = { UiIcon.Sound, UiIcon.MusicNote, UiIcon.Voice, UiIcon.Sound, UiIcon.Picture,
            UiIcon.Tap, UiIcon.Mute };
        static readonly UiIcon[] DisplayIcons = { UiIcon.Display, UiIcon.Clock, UiIcon.Maximize, UiIcon.Picture, UiIcon.Wallpaper,
            UiIcon.Eye, UiIcon.Clock, UiIcon.Display, UiIcon.Tap };
        static readonly UiIcon[] DesktopIcons = { UiIcon.Display, UiIcon.Wallpaper, UiIcon.Refresh, UiIcon.Replay, UiIcon.Clock,
            UiIcon.Library, UiIcon.Info, UiIcon.Display, UiIcon.Lock, UiIcon.Voice, UiIcon.Tap, UiIcon.Drag, UiIcon.Drag };
        static readonly UiIcon[] NetworkIcons = { UiIcon.Network, UiIcon.Download, UiIcon.Settings, UiIcon.Check, UiIcon.Refresh };
        static readonly UiIcon[] AboutIcons = { UiIcon.Info, UiIcon.Network, UiIcon.Folder, UiIcon.Clear, UiIcon.Library, UiIcon.Shield, UiIcon.Network, UiIcon.Info };

        UiIcon[] SectionIcons => settingsPage switch
        {
            SettingsPage.General => PlaybackIcons, SettingsPage.Audio => AudioIcons, SettingsPage.Graphic => DisplayIcons,
            SettingsPage.Desktop => DesktopIcons,
            SettingsPage.Network => NetworkIcons, _ => AboutIcons
        };
        int PageRows => SectionIcons.Length;

        Action DrawSection(Library library, Stage stage)
        {
            switch (settingsPage)
            {
                case SettingsPage.General: PlaybackSection(library, stage); break;
                case SettingsPage.Audio: AudioSection(); break;
                case SettingsPage.Graphic: GraphicsSection(); break;
                case SettingsPage.Desktop: DesktopSection(); break;
                case SettingsPage.Network: NetworkSection(); break;
                case SettingsPage.About: return AboutSection();
            }
            return Action.None;
        }

        void PlaybackSection(Library library, Stage stage)
        {
            int locale = Pick(0, ShortcutLabel("界面语言","介面語言","Interface language","表示言語"),
                LanguageIndex(LanguageMenu.Interface),LanguageNames);
            if (locale >= 0 && !ChangeLanguage(library, UiCodes[locale]))
                Inform(ShortcutLabel("无法切换语言。","無法切換語言。","Unable to switch language.","言語を切り替えられません。"));
            string chinese = ShortcutLabel("简体中文","簡體中文","Simplified Chinese","中国語（簡体字）");
            int voice = Pick(1,ShortcutLabel("默认配音","預設配音","Default voice","既定のボイス"),DefaultVoice, new[] { SceneDefault, "日本語","한국어", chinese });
            int caption = Pick(2,ShortcutLabel("默认字幕语言","預設字幕語言","Default subtitle language","既定の字幕言語"),DefaultCaption,
                new[] { SceneDefault, "日本語","한국어","English","ไทย","繁體中文",chinese });
            if (voice >= 0 || caption >= 0)
            {
                try { SetDialogDefault(stage, voice >= 0, voice >= 0 ? voice : caption); }
                catch (Exception error) { Inform(LoadError(error)); }
            }
            var start = library.Find(DefaultScene);
            RowTitle(3,ShortcutLabel("默认场景","預設場景","Default scene","既定のシーン"),
                start?.NameFor(Strings.Locale) ?? ShortcutLabel("未设置，优先继续上次播放","未設定，優先繼續上次播放",
                    "None selected · Resume the last scene","未設定の場合は前回のシーンを優先"),4);
            if (Option(4,ShortcutLabel("显示加载动画","顯示載入動畫","Show loading screen","読み込み画面を表示"),ShowLoading)) SetLoading(!ShowLoading);
            if (Option(5,ShortcutLabel("自动跳过开场","自動跳過開場","Skip scene intros","導入をスキップ"),AutoSkip)) SetAutoSkip(!AutoSkip);
            if (Option(6,ShortcutLabel("启动时随机播放","啟動時隨機播放","Shuffle on startup","起動時にシャッフル"),RandomStartup,
                ShortcutLabel("从默认场景同类中选择","從預設場景同類中選擇","Uses the default scene category","既定のシーンと同じ種類から選択")))
                SetRandomStartup(!RandomStartup, StartupFavorites);
            int pool = Pick(7, ShortcutLabel("随机范围","隨機範圍","Shuffle pool","対象"), StartupFavorites ? 1 : 0, new[]{ SameCategory, FavoritesTitle });
            if (pool >= 0) SetRandomStartup(RandomStartup, pool == 1);
            StoreOption(8, ShortcutLabel("播放自定义启动视频","播放自訂啟動影片","Custom startup video","起動時の動画"),nameof(CustomIntro),ref CustomIntro);
            string loginTitle = ShortcutLabel("登录 Windows 时启动","登入 Windows 時啟動","Start at Windows sign-in","Windows ログイン時に起動");
            string methodTitle = ShortcutLabel("启动方式","啟動方式","Startup method","起動方法");
            var methods = new[] { ShortcutLabel("任务计划程序","工作排程器","Task Scheduler","タスク スケジューラ"),
                ShortcutLabel("注册表","登錄檔","Registry","レジストリ") };
            if (LoginPending)
            {
                RowTitle(9,loginTitle,ShortcutLabel("正在应用…","正在套用…","Applying…","適用中…"),4);
                RowTitle(10,methodTitle,methods[ViaRegistry ? 1 : 0],4);
            }
            else
            {
                if (Option(9,loginTitle,LaunchAtLogin,LoginFailed ?
                    ShortcutLabel("应用失败，请重试","套用失敗，請重試","Startup change failed. Try again.","変更できませんでした。もう一度お試しください。") : null))
                    ChangeLogin(!LaunchAtLogin, ViaRegistry);
                int login = Pick(10,methodTitle,ViaRegistry ? 1 : 0,methods);
                if (login >= 0) ChangeLogin(LaunchAtLogin,login == 1);
            }
            if (Option(11,ShortcutLabel("使用内置指针","使用內建游標","Built-in pointer","専用カーソル"),Cursor.Enabled))
                Cursor.SetEnabled(!Cursor.Enabled);
        }

        internal static Rect SoundTrack(int index)
        {
            var box = PreferencesRow(index);
            return new Rect(box.width*.36f,box.center.y-20,box.width*.64f-72,40);
        }

        void AudioSection()
        {
            for (int i = 0; i < 6; i++)
            {
                var row = PreferencesRow(i);
                var track = SoundTrack(i);
                int id = GUIUtility.GetControlID(FocusType.Keyboard,track);
                var e = Event.current;
                switch (e.GetTypeForControl(id))
                {
                    case EventType.MouseDown when e.button == 0 && Over(track):
                        dragOrigin = null;
                        GUIUtility.hotControl = GUIUtility.keyboardControl = id;
                        Levels[i] = (e.mousePosition.x - track.x) / track.width;
                        e.Use();
                        break;
                    case EventType.MouseDrag when GUIUtility.hotControl == id:
                    case EventType.MouseUp when GUIUtility.hotControl == id:
                        Levels[i] = (e.mousePosition.x - track.x) / track.width;
                        if (e.type == EventType.MouseUp) GUIUtility.hotControl = 0;
                        e.Use();
                        break;
                    case EventType.KeyDown when GUIUtility.keyboardControl == id &&
                        (e.keyCode == KeyCode.LeftArrow || e.keyCode == KeyCode.RightArrow):
                        Levels[i] += e.keyCode == KeyCode.LeftArrow ? -.01f : .01f;
                        e.Use();
                        break;
                    case EventType.Ignore:
                        if (GUIUtility.hotControl == id) GUIUtility.hotControl = 0;
                        break;
                }
                if (e.type != EventType.Repaint) continue;
                float level = Levels[i];
                var line = new Rect(track.x, track.center.y-3,track.width,6);
                var sound = SoundRows[i];
                RowTitle(i, Setting(sound.Key, sound.Title), right:row.width - track.x + 20);
                Paint(line, Rule, 3);
                line.width *= level;
                Paint(line, CyanEdge, 3);
                var knob = Center(line.xMax, line.center.y,20);
                if (id == GUIUtility.keyboardControl || Over(track)) Paint(Grow(knob,4),Ice,14);
                Paint(knob,Accent,10);
                Paint(Grow(knob,-5), Color.white, 5);
                Type(new Rect(track.xMax+12,row.y,60,row.height),Mathf.RoundToInt(level*100)+"%",15,Accent,true,TextAnchor.MiddleRight);
            }
            int mute = Pick(6,ShortcutLabel("壁纸遮挡时静音","桌布遮蔽時靜音","Mute wallpaper when","壁紙の消音条件"),CoverMute,
                new[]{FullyCovered,PartlyCovered,ShortcutLabel("从不静音","永不靜音","Never","なし")});
            if (mute >= 0) SetCoverMute(mute);
        }

        // Commit before a tab, picker or command can consume the click and clear keyboard focus.
        bool FinishSettingsEdit(Event e)
        {
            bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            bool tab = e.type == EventType.KeyDown && e.keyCode == KeyCode.Tab;
            if (e.type != EventType.MouseDown && ((!enter && !tab) || !string.IsNullOrEmpty(Input.compositionString))) return true;
            string control = GUI.GetNameOfFocusedControl();
            int row = control switch
            {
                RateControl => 1, DelayControl => 6, LockControl => 7, MinutesField => 4,
                XField => 11, YField => 12, ProxyControl => 2, FeedControl => 4, _ => -1
            };
            if (row < 0) return true;
            var area = PreferencesArea;
            if (e.type == EventType.MouseDown && Over(area) && PreferencesInput(row).Contains(e.mousePosition-area.position+Vector2.up*settingsScroll))
                return true;
            if (!tab) GUI.FocusControl(null);
            if (enter) e.Use();
            switch (control)
            {
                case FeedControl:
                    if (!SelectFeed(feedText))
                    {
                        feedText = customFeed;
                        GUI.FocusControl(null);
                        if (!enter) e.Use();
                        Inform(ShortcutLabel("请输入完整的 HTTPS 更新地址，留空恢复官方源。", "請輸入完整的 HTTPS 更新位址，留空還原官方來源。",
                            "Enter a complete HTTPS URL or leave blank to use GitHub.", "HTTPS の URL を指定するか、空欄で公式に戻します。"));
                        return false;
                    }
                    if (remember) PlayerPrefs.SetString("ApplicationUpdateSource", customFeed);
                    break;
                case ProxyControl:
                    if (!ReleaseFeed.Proxy(proxyText,out string proxy))
                    {
                        proxyText = ProxyAddress;
                        if (tab) GUI.FocusControl(null);
                        if (!enter) e.Use();
                        Inform(Message("InvalidProxy","请输入完整的 HTTP 或 HTTPS 代理地址"));
                        return false;
                    }
                    proxyText = proxy;
                    if (proxy == ProxyAddress) break;
                    ProxyAddress = proxy;
                    if (remember) PlayerPrefs.SetString(nameof(ProxyAddress),proxy);
                    break;
                case RateControl:
                    if (int.TryParse(frameText,out int limit) && limit > 0) SetFrameRate(1,limit);
                    break;
                case DelayControl:
                    if (int.TryParse(delayText,out int delay) && delay >= 0) SetOptimization(Optimize,PartialCover,delay,CoverRate);
                    break;
                case LockControl:
                    if (int.TryParse(lockText,out int rate) && rate >= 1 && rate <= 10) SetOptimization(Optimize,PartialCover,CoverDelay,rate);
                    break;
                case MinutesField: StoreNumber(nameof(RotateMinutes),minutesText,ref RotateMinutes,true); break;
                case XField: StoreNumber(nameof(OffsetX),offsetXText,ref OffsetX); break;
                case YField: StoreNumber(nameof(OffsetY),offsetYText,ref OffsetY); break;
            }
            ResetSettingsInput();
            return true;
        }

        void StoreNumber(string key, string value, ref int target, bool positive = false)
        {
            if (!int.TryParse(value,out int n) || n == target || (positive && n <= 0)) return;
            target = n;
            if (remember) PlayerPrefs.SetInt(key,n);
        }

        void Entry(int row, string title, string control, ref string input, string detail = null, bool enabled = true)
        {
            RowTitle(row, title, detail);
            var box = PreferencesInput(row);
            var e = Event.current;
            bool typing = GUI.GetNameOfFocusedControl() == control;
            if (typing && enabled) Paint(Grow(box,1),Accent,11);
            Paint(box,typing ? Ice : enabled && Over(box) ? Rule : Frost,10);
            if (!enabled)
            {
                Type(Grow(box,-9), input,14,Subtle);
                return;
            }
            editText ??= new GUIStyle(field) { fontSize = 15 };
            editText.normal.textColor = editText.focused.textColor = InkBlue.gamma;
            if (e.type == EventType.MouseDown && Over(box)) dragOrigin = null;
            GUI.SetNextControlName(control);
            input = GUI.TextField(box,input,control is ProxyControl or FeedControl ? 2048 : 11,editText);
        }

        void GraphicsSection()
        {
            int frame = Pick(0,ShortcutLabel("帧率策略","幀率策略","Frame timing","フレーム設定"),FrameRateMode,
                new[] { ShortcutLabel("垂直同步","垂直同步","VSync","垂直同期"),
                ShortcutLabel("限制帧率","限制幀率","Frame limit","上限あり"),ShortcutLabel("无限制","無限制","Unlimited","制限なし") });
            if (frame >= 0) SetFrameRate(frame, FrameRateLimit);
            Entry(1,ShortcutLabel("帧率上限","幀率上限","Maximum FPS","フレーム上限"),RateControl,ref frameText,enabled:FrameRateMode == 1);
            var actual = new Vector2Int(Screen.width,Screen.height);
            int size = Pick(2,ShortcutLabel("窗口大小","視窗大小","Window size","ウィンドウサイズ"),
                Array.IndexOf(Sizes,actual),SizeLabels,SizeLabel(actual),acceptCurrent:true);
            if (size >= 0) SelectSize(size);
            int aa = Pick(3,ShortcutLabel("抗锯齿","反鋸齒","Anti-aliasing","アンチエイリアス"),(int)AntiAliasing,
                new[] { ShortcutLabel("关闭","關閉","Off","オフ"), "SMAA",
                    ShortcutLabel("增强","增強","Enhanced","高品質") + " (4× SSAA)" });
            if (aa >= 0)
            {
                AntiAliasing = (SceneAA)aa;
                if (remember) PlayerPrefs.SetInt(nameof(AntiAliasing),aa);
            }
            if (Option(4,ShortcutLabel("壁纸被遮挡时降低帧率","桌布被遮蔽時降低幀率","Reduce FPS when covered","壁紙が隠れたらフレーム数を下げる"),Optimize))
                SetOptimization(!Optimize,PartialCover,CoverDelay,CoverRate);
            int cover = Pick(5,ShortcutLabel("触发条件","觸發條件","Trigger","条件"),PartialCover ? 1 : 0,new[] { FullyCovered,PartlyCovered });
            if (cover >= 0) SetOptimization(Optimize,cover == 1,CoverDelay,CoverRate);
            Entry(6,ShortcutLabel("等待秒数","等候秒數","Delay in seconds","待機時間（秒）"),DelayControl,ref delayText);
            Entry(7,ShortcutLabel("遮挡帧率","遮蔽幀率","Covered FPS","非表示時の FPS"),LockControl,ref lockText,"1 – 10 FPS");
            if (Option(8,ShortcutLabel("显示互动区域","顯示互動區域","Show interaction bounds","タッチ範囲を表示"),DebugFrames)) SetDebugFrames(!DebugFrames);
        }

        void DesktopSection()
        {
            string[] displays = new string[monitors.Length + 1];
            displays[0] = ShortcutLabel("自动选择","自動選擇","Automatic","自動");
            for (int i = 0; i < monitors.Length; i++) displays[i+1] = $"{i+1}   {monitors[i].Name}";
            int display = Pick(0,ShortcutLabel("显示器","顯示器","Monitor","ディスプレイ"),MonitorIndex,displays,MonitorLabel(-1));
            if (display >= 0) SelectMonitor(display);
            StoreOption(1, ShortcutLabel("启动后自动设为壁纸","啟動後自動設為桌布","Start in wallpaper mode","起動時に壁紙に設定"),nameof(AutoWallpaper),ref AutoWallpaper);
            StoreOption(2, ShortcutLabel("显示器恢复后重新挂接","顯示器恢復後重新掛接","Reattach after display changes","画面変更後に再接続"),nameof(ReattachWallpaper),ref ReattachWallpaper);
            StoreOption(3, ShortcutLabel("定时切换场景","定時切換場景","Rotate scenes","自動切り替え"),nameof(RotateWallpaper),ref RotateWallpaper);
            Entry(4,ShortcutLabel("切换间隔（分钟）","切換間隔（分鐘）","Interval in minutes","切替間隔（分）"),MinutesField,ref minutesText);
            int mode = Pick(5,ShortcutLabel("切换顺序","切換順序","Rotation order","切り替え順"),RotateMode,new[] {
                ShortcutLabel("全部随机","全部隨機","Shuffle all","すべてランダム"),
                ShortcutLabel("全部顺序","全部依序","All in order","すべて順番に"),
                ShortcutLabel("收藏随机","收藏隨機","Shuffle favorites","お気に入りをランダムに"),
                ShortcutLabel("收藏顺序","收藏依序","Favorites in order","お気に入りを順番に")});
            if (mode >= 0)
            {
                RotateMode = mode;
                if (remember) PlayerPrefs.SetInt(nameof(RotateMode), mode);
            }
            StoreOption(6, ShortcutLabel("显示遮挡状态","顯示遮蔽狀態","Show coverage status","遮蔽状態を表示"),nameof(ShowCoverInfo),ref ShowCoverInfo);
            StoreOption(7, ShortcutLabel("检测其他显示器的遮挡","偵測其他顯示器的遮蔽","Check all displays","全ディスプレイを確認"),nameof(CheckAllDisplays),ref CheckAllDisplays);
            StoreOption(8, ShortcutLabel("遮挡时停止互动","遮蔽時停止互動","Block interaction when covered","隠れている間は操作しない"),nameof(BlockCovered),ref BlockCovered);
            StoreOption(9, ShortcutLabel("禁用桌面点击对话","停用桌面點擊對話","Disable desktop dialogue","壁紙のタップ会話を無効化"),nameof(SuppressDialog),ref SuppressDialog);
            StoreOption(10, ShortcutLabel("桌面指针特效","桌面游標特效","Desktop pointer effects","壁紙のカーソル演出"),nameof(WallpaperFx),ref WallpaperFx);
            Entry(11,ShortcutLabel("指针水平偏移","游標水平偏移","Horizontal pointer offset","ポインターの水平補正"),XField,ref offsetXText);
            Entry(12,ShortcutLabel("指针垂直偏移","游標垂直偏移","Vertical pointer offset","ポインターの垂直補正"),YField,ref offsetYText);
        }

        bool CommandRow(int index, string title, string label, string detail = null)
        {
            float width = Mathf.Clamp(PreferencesInput(index).width,192,240);
            RowTitle(index,title,detail,width+16);
            return Chip(PreferencesInput(index,width),label);
        }

        void NetworkSection()
        {
            if (Option(0,ShortcutLabel("联网功能","網路功能","Network access","ネットワーク機能"),NetworkEnabled))
            {
                if (NetworkEnabled) Inform(Message("DisableNetwork", "关闭后将无法检测更新"), Prompt.Disable);
                else EnableNetwork(true);
            }
            int channel = Pick(1,ShortcutLabel("更新通道","更新通道","Release channel","更新チャンネル"),BetaChannel ? 1 : 0,
                new[] {ShortcutLabel("正式版","正式版","Stable","安定版"),ShortcutLabel("测试版","測試版","Beta","ベータ版")});
            if (channel >= 0)
            {
                BetaChannel = channel == 1;
                if (remember) PlayerPrefs.SetInt(nameof(BetaChannel),channel);
            }
            Entry(2,ShortcutLabel("HTTP 代理","HTTP 代理","HTTP proxy","HTTP プロキシ"),ProxyControl,ref proxyText,
                ShortcutLabel("留空使用系统设置","留空使用系統設定","Leave blank for system settings","空欄でシステム設定を使用"));
            if (CommandRow(3,ShortcutLabel("连接状态","連線狀態","Connectivity","接続状態"),
                ShortcutLabel("测试连接","測試連線","Test connection","接続をテスト"))) CheckNetwork(false);
            Entry(4,ShortcutLabel("程序更新源","程式更新來源","App update feed","アプリ更新元"),FeedControl,ref feedText,
                feedArgument ? ShortcutLabel("由启动参数指定","由啟動參數指定","Set at launch","起動引数で指定")
                    : ShortcutLabel("留空使用官方 GitHub","留空使用官方 GitHub","Blank uses GitHub","空欄で公式 GitHub を使用"),!feedArgument);
        }

        string SourceTitle => ShortcutLabel("自有源码 · MPL-2.0", "自有原始碼 · MPL-2.0",
            "Aozora source · MPL-2.0", "独自コード · MPL-2.0");
        string SpineTitle => ShortcutLabel("spine-unity · 专有许可", "spine-unity · 專有授權",
            "spine-unity · Proprietary", "spine-unity · 独自ライセンス");
        string SpineReminder => ShortcutLabel("二次开发须自备有效的 Spine Editor 许可证",
            "二次開發須自備有效的 Spine Editor 授權", "Developers need their own valid Spine Editor license.",
            "二次開発には各自で有効な Spine Editor ライセンスが必要です。");

        internal static Rect LogButton(bool folder)
        {
            var button = PreferencesInput(2,112);
            if (!folder) button.x -= 128;
            return button;
        }

        Action AboutSection()
        {
            if (CommandRow(0,Strings.AppName,CheckUpdates,Application.version)) CheckNetwork(true);
            if (CommandRow(1, ShortcutLabel("本地帮助", "本機說明", "Local help", "使い方"),
                ShortcutLabel("查看", "檢視", "View", "表示"))) ShowLocalHelp();
            RowTitle(2,ShortcutLabel("运行日志","執行記錄","Player log","実行ログ"),"Player.log",256);
            if (Chip(LogButton(false),ShortcutLabel("打开日志","開啟記錄","Open log","ログを開く"))) OpenPlayerLog(false);
            if (Chip(LogButton(true),ShortcutLabel("打开目录","開啟目錄","Open folder","フォルダー"))) OpenPlayerLog(true);
            if (CommandRow(3,ShortcutLabel("临时文件","暫存檔","Temporary files","一時ファイル"),
                ShortcutLabel("清理","清理","Clear","削除")))
                Inform(ShortcutLabel("清理晴窗 Aozora 的临时文件？", "清理晴窗 Aozora 的暫存檔？",
                    "Remove Aozora temporary files?", "Aozora の一時ファイルを削除しますか？"), Prompt.Clear);
            if (GuideAvailable && CommandRow(4,ShortcutLabel("欢迎引导","歡迎導覽","Welcome tour","ガイド"),
                ShortcutLabel("重新查看","重新查看","Show again","もう一度見る"))) return Action.Guide;
            RowTitle(5,ShortcutLabel("安装标识","安裝識別碼","Installation ID","インストール ID"),Installation,15);
            RowTitle(6, SourceTitle, AppIdentity.SourceRepository, 4);
            RowTitle(7, SpineTitle, SpineReminder, 4);
            return Action.None;
        }
    }
}
