// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        internal string AssetMessage, Folder;
        internal bool AssetOverlay => Reporting || Folder != null;
        internal bool Reporting { get; private set; }
        internal Library.AssetStatus Counts { get; private set; }

        bool hasCounts, focusFolder;
        string previousMessage;
        GUIStyle assetField, assetDetail, assetHint;
        Vector2 detailScroll;

        internal static Rect AssetBox => Center(UiWidth / 2, UiHeight / 2, Mathf.Min(UiWidth - 48, 920), Mathf.Min(UiHeight - 36, 556));
        internal static Rect AssetDismiss => Center(AssetBox.xMax - 42, AssetBox.y + 42, 38);
        internal static Rect AssetRefresh => new Rect(AssetBox.x + 24, AssetBox.yMax - 63, 142, 40);
        internal static Rect AssetOpen => new Rect(AssetBox.xMax - 196, AssetBox.yMax - 63, 172, 40);
        internal static Rect AssetFirst => new Rect(AssetBox.xMax - 397, AssetBox.yMax - 63, 190, 40);
        static Rect FolderBox => Center(UiWidth / 2, UiHeight / 2, 726, 328);
        internal static Rect FolderEntry => new Rect(FolderBox.x + 28, FolderBox.y + 116, FolderBox.width - 56, 48);
        internal static Rect FolderCancel => new Rect(FolderBox.xMax - 338, FolderBox.yMax - 68, 124, 42);
        internal static Rect FolderSubmit => new Rect(FolderBox.xMax - 202, FolderBox.yMax - 68, 174, 42);


        internal static Rect Welcome => Center(UiWidth / 2, UiHeight / 2 - 10, 510, 350);
        internal static Rect WelcomeInfo => Center(Welcome.xMax - 40, Welcome.y + 40, 38);
        internal bool ShowingLicense { get; private set; }
        internal static Rect WelcomeOpen => new(Welcome.x + 40, Welcome.y + 184, 430, 53);
        internal static Rect WelcomeOnline => new(Welcome.x + 40, Welcome.y + 250, 206, 48);
        internal static Rect WelcomeImport => new(Welcome.x + 264, Welcome.y + 250, 206, 48);
        internal static Rect WelcomeLocale(int i) => Center(UiWidth / 2 + (i - 1.5f) * 112, Welcome.yMax + 36, 104, 34);
        internal bool WelcomeVisible => Reporting && !ShowingLicense && !hasCounts && string.IsNullOrEmpty(AssetMessage) && Folder == null;
        Texture2D brand;

        internal string PlaybackHint => ShortcutLabel(
            "基础版可导入和校验资源库。播放场景请使用带 Spine 模块的版本。",
            "基礎版可匯入和驗證資源庫。播放場景請使用含 Spine 模組的版本。",
            "Import and verify libraries here. To play scenes, use the build with the Spine module.",
            "基本版ではライブラリの読み込みと検証ができます。再生には Spine モジュール付きの版が必要です。");

        void DrawWelcome()
        {
            var box = Welcome;
            PanelShadow(box,22);
            Paint(Grow(box,1),Color.white,23);
            Paint(box,WhiteGlass,22);
            if (ToolButton(WelcomeInfo, UiIcon.Info, GroupTitle(SettingsPage.About))) ShowingLicense = true;
            if (!brand) brand = Resources.Load<Texture2D>("Aozora");
            if (brand) GUI.DrawTexture(new Rect(box.x + 36, box.y + 28, 76, 76), brand);
            Headline(new Rect(box.x + 126, box.y + 36, 336, 45), Strings.AppName, 34, InkBlue);
            Type(new Rect(box.x + 128, box.y + 79, 335, 19),
                ShortcutLabel("桌面动态壁纸", "桌面動態桌布", "Live wallpapers for Windows", "デスクトップ用ライブ壁紙"), 15, Accent, true);
            AssetHint(new Rect(box.x + 40, box.y + 115, 430, 54),
                !ScenePlayback.Available ? PlaybackHint : ShortcutLabel("打开本机的资源库，选择喜欢的场景作为壁纸。资源库目录中应包含 library.json。",
                    "開啟本機資源庫，選擇喜歡的場景作為桌布。資源庫資料夾中應包含 library.json。",
                    "Choose a scene from your local library to use as wallpaper. The library folder contains library.json.",
                    "お好きなシーンを壁紙に設定できます。library.json を含むフォルダーを開いてください。"), 16);
            if (Chip(WelcomeOpen, ShortcutLabel("打开资源库", "開啟資源庫", "Open library", "ライブラリを開く"),
                UiIcon.Folder, primary: true)) OpenFolderField();
            if (Chip(WelcomeOnline, ShortcutLabel("在线获取资源", "線上取得資源", "Get resources", "オンラインで取得"),
                UiIcon.Network)) OpenResources();
            if (Chip(WelcomeImport, ShortcutLabel("导入离线包", "匯入離線包", "Import offline pack", "オフライン取込"),
                UiIcon.Download)) OpenResources(local: true);
            Type(new Rect(box.x + 30, box.y + 311, box.width - 60, 21),
                ShortcutLabel("应用不附带场景，请使用有权使用的本地资源。", "應用程式未附場景，請使用有權使用的本機資源。",
                    "Scenes are supplied separately. Use authorized local files.", "シーンは別途ご用意ください。利用権のある素材をお使いください。"),
                13, Subtle, false, TextAnchor.MiddleCenter);
            for (int i = 0; i < UiCodes.Length; i++)
                if (Chip(WelcomeLocale(i), LanguageNames[i], selected: Strings.Locale == UiCodes[i]))
                    ChangeLanguage(null, UiCodes[i]);
        }

        void DrawLicense(bool escape)
        {
            var box = Welcome;
            Surface(box, PaperWhite, 23);
            Rect Line(float y, float height = 26) => new Rect(box.x + 36, box.y + y, box.width - 72, height);
            Headline(Line(25, 36), Strings.AppName + "  " + Application.version, 24, InkBlue);
            Type(Line(86), SourceTitle, 19, Ocean, true);
            Type(Line(117), AppIdentity.SourceRepository, 16, InkBlue);
            Type(Line(146), "Aozora-source.zip   ·   LICENSE", 15, Subtle);
            Type(Line(201), SpineTitle, 19, Ocean, true);
            AssetHint(Line(231, 45), SpineReminder, 16);
            Type(Line(284), "THIRD-PARTY-LICENSES.txt", 15, Subtle);
            if (ToolButton(WelcomeInfo, UiIcon.Close, DismissTitle, back: true) || escape) ShowingLicense = false;
        }

        internal void OpenFolderField()
        {
            if (Folder != null) return;
            StopIntegrity();
            previousMessage = Reporting ? AssetMessage : null;
            Folder = "";
            AssetMessage = null;
            focusFolder = true;
        }

        internal void CloseAssets()
        {
            StopIntegrity();
            if (Reporting && refreshStatus) CancelRefresh();
            Reporting = ShowingLicense = false;
            Folder = AssetMessage = previousMessage = null;
            LastLibraryCheck = null;
        }

        internal void BeginStatus(Library library, bool manual, string error = null)
        {
            CloseAssets();
            Reporting = true;
            AssetMessage = error;
            ReadStatus(library);
        }

        void ReadStatus(Library library)
        {
            LastLibraryCheck = null;
            Counts = default;
            hasCounts = false;
            if (library == null) return;
            try
            {
                Counts = library.GetAssetStatus();
                hasCounts = true;
            }
            catch (Exception ex) { AssetMessage = LoadError(ex); }
        }

        internal Action DrawAssets(Library library, bool manual)
        {
            var matrix = GUI.matrix;
            bool firstRun = !manual && library == null;
            if (firstRun && Event.current.type == EventType.Repaint) DrawMask(1, Time.unscaledTime);
            BeginSurface();
            try
            {
                if (!firstRun) Paint(BoundsUI, manual ? Dim : Frost);
                var e = Event.current;
                bool escape = e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && string.IsNullOrEmpty(Input.compositionString);
                if (escape) e.Use();
                if (ShowingLicense) { DrawLicense(escape); return Action.None; }
                if (Folder != null) return DrawFolder(escape);
                if (firstRun && WelcomeVisible) { DrawWelcome(); return Action.None; }
                PollIntegrity(library);
                var box = AssetBox;
                Surface(box, PaperWhite, 23);
                var badge = new Rect(box.x + 24, box.y + 20, 48, 48);
                bool managing = manual || !ScenePlayback.Available;
                Paint(badge, managing ? Ice : new Color32(255, 238, 212, 255), 14);
                UiArt.Draw(Center(badge.center.x, badge.center.y, 40), managing ? UiIcon.Folder : UiIcon.Warning);
                string title = managing ? ShortcutLabel("资源管理", "資源管理", "Library resources", "リソース管理")
                    : ShortcutLabel("恢复场景播放", "恢復場景播放", "Restore playback", "再生を復旧");
                Headline(new Rect(box.x + 88, box.y + 14, box.width - 164, 36), title, 24, Ocean);
                Type(new Rect(box.x + 88, box.y + 48, box.width - 164, 22), library == null
                    ? ShortcutLabel("请打开一个可用的本地资源库", "請開啟可用的本機資源庫", "Open a local library to continue.", "ローカルライブラリを開いてください。")
                    : library.RevisionId + "    " + library.Root, 14, Subtle);
                if (manual && ToolButton(AssetDismiss, UiIcon.Close, DismissTitle, size: 24)) return Action.CloseStatus;
                if (escape)
                {
                    if (CheckingLibrary) CancelIntegrity();
                    else if (Refreshing) CancelStatusRefresh();
                    else if (manual) return Action.CloseStatus;
                }
                if (!ScenePlayback.Available && library != null && !Refreshing && !CheckingLibrary &&
                    Chip(AssetFirst, GroupTitle(SettingsPage.About), UiIcon.Info)) ShowingLicense = true;
                DrawCounts(box);
                DrawIntegrity(library);
                if (!Refreshing && !CheckingLibrary)
                {
                    if (Chip(RecoveryUpdates, ShortCheck, UiIcon.Download, primary: library == null)) OpenResources();
                    if (Chip(RecoveryOffline, OfflineTitle, UiIcon.Folder)) OpenResources(local:true);
                    if (library == null && Chip(RecoveryNetwork, NetworkEnabled ? NetworkOn : NetworkOff, UiIcon.Network))
                        EnableNetwork(!NetworkEnabled);
                }
                if (library != null && !CheckingLibrary && Chip(AssetRefresh,
                    Refreshing ? ShortcutLabel("取消刷新", "取消重新整理", "Cancel refresh", "更新を中止")
                        : ShortcutLabel("刷新", "重新整理", "Refresh", "更新"), Refreshing ? UiIcon.Close : UiIcon.Refresh))
                {
                    LastLibraryCheck = null;
                    if (Refreshing) CancelStatusRefresh();
                    else RefreshIndex(library, !manual, true);
                }
                if (!Refreshing && Chip(AssetOpen, ShortcutLabel("打开资源库", "開啟資源庫", "Open library", "ライブラリを開く"),
                    UiIcon.Folder, primary: !ScenePlayback.Available || library == null || library.Scenes.Count == 0))
                    OpenFolderField();
                if (ScenePlayback.Available && library != null && !Refreshing && !CheckingLibrary && Chip(AssetFirst,
                    ShortcutLabel("加载可用场景", "載入可用場景", "Load first available", "再生可能なシーンを開く"),
                    UiIcon.Play, primary: library.Scenes.Count > 0))
                {
                    if (library.Scenes.Count > 0) return Action.LoadFirst;
                    LastLibraryCheck = null;
                    AssetMessage = ShortcutLabel("未找到可用场景", "找不到可用場景", "No scenes found", "シーンが見つかりません");
                }
                return Action.None;
            }
            finally { FinishSurface(); SetPanelMatrix(matrix); }
        }

        void CancelStatusRefresh()
        {
            CancelRefresh();
            AssetMessage = ShortcutLabel("已取消刷新。", "已取消重新整理。", "Refresh cancelled.", "更新を中止しました。");
        }

        void DrawCounts(Rect box)
        {
            if (Event.current.type != EventType.Repaint) return;
            float width = (box.width - 72) / 3;
            float top = box.y + 86;
            float x = box.x + 24;
            void Group(UiIcon icon, string label, int count)
            {
                Paint(new Rect(x, top, width, 136), Frost, 12);
                UiArt.Draw(Center(x + 26, top + 24, 26), icon);
                Type(new Rect(x + 45, top + 8, width - 113, 32), label, 16, InkBlue, true);
                Type(new Rect(x + width - 68, top + 8, 52, 32), hasCounts ? count.ToString() : "—", 20, Accent, true, TextAnchor.MiddleRight);
                Paint(new Rect(x + 16, top + 45, width - 32, 1), Rule);
            }
            void Row(int i, string label, int value, bool flag = false)
            {
                float y = top + 50 + i * 26;
                Type(new Rect(x + 16, y, width - 92, 25), label, 14, Subtle);
                string state = value > 0 ? ShortcutLabel("有", "有", "Yes", "あり") : ShortcutLabel("无", "無", "No", "なし");
                Type(new Rect(x + width - 76, y, 60, 25), !hasCounts ? "—" : flag ? state : value.ToString(), 14,
                    value > 0 ? InkBlue : Subtle, true, TextAnchor.MiddleRight);
            }
            Group(UiIcon.Library, ShortcutLabel("场景总数", "場景總數", "Scenes", "シーン"), Counts.Home + Counts.Scenario);
            Row(0, HomeTitle, Counts.Home);
            Row(1, StoryTitle, Counts.Scenario);
            x += width + 12;
            Group(UiIcon.Settings, ShortcutLabel("已检测配置", "已偵測設定", "Available tables", "検出した設定"), Counts.ConfigCount);
            Row(0, ShortcutLabel("角色清单", "角色清單", "Character data", "キャラクター一覧"), Counts.CharacterInfo ? 1 : 0, true);
            Row(1, ShortcutLabel("曲目数据", "曲目資料", "Music tracks", "楽曲データ"), Counts.BgmPlay ? 1 : 0, true);
            Row(2, ShortcutLabel("音乐清单", "音樂清單", "Music index", "楽曲一覧"), Counts.BgmInfo ? 1 : 0, true);
            x += width + 12;
            Group(UiIcon.Picture, ShortcutLabel("资源包类别", "資源包類別", "Bundle groups", "素材の種類"), Counts.BundleGroups);
            Row(0, ShortcutLabel("角色头像", "角色頭像", "Portraits", "アイコン"), Counts.CharacterCollect);
            Row(1, ShortcutLabel("大厅缩略图", "大廳縮圖", "Lobby previews", "ロビーのサムネイル"), Counts.LobbyIllust);
            Row(2, ShortcutLabel("学校图标", "學校圖示", "School icons", "学園アイコン"), Counts.SchoolIcon);
        }

        void AssetHint(Rect area, string message, int size = 15)
        {
            if (Event.current.type != EventType.Repaint) return;
            assetHint ??= new GUIStyle(text) { wordWrap = true, alignment = TextAnchor.MiddleLeft,
                fontStyle = FontStyle.Normal, clipping = TextClipping.Clip, richText = false };
            assetHint.normal.textColor = Subtle.gamma;
            assetHint.fontSize = size;
            labelContent.text = message;
            while (assetHint.fontSize > 11 && assetHint.CalcHeight(labelContent, area.width) > area.height)
                assetHint.fontSize--;
            GUI.Label(area, labelContent, assetHint);
        }

        Action DrawFolder(bool escape)
        {
            var box = FolderBox;
            Surface(box, PaperWhite, 23, 103);
            Ribbon(box, ShortcutLabel("打开本地资源库", "開啟本機資源庫", "Open a local library", "ローカルライブラリを開く"), 342);
            AssetHint(new Rect(box.x + 28, box.y + 66, box.width - 56, 36),
                ShortcutLabel("粘贴资源库目录、library.json 或当前修订的 scene.json 路径。通过检查后再切换。",
                    "貼上資源庫目錄、library.json 或目前修訂的 scene.json 路徑。檢查通過後再切換。",
                    "Paste the library folder, library.json or an active scene.json. We’ll check it before switching.",
                    "フォルダー、library.json または現行版の scene.json のパスを入力してください。確認後に切り替えます。"));
            const string name = "resources-path";
            bool focused = GUI.GetNameOfFocusedControl() == name;
            var e = Event.current;
            bool submit = focused && e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                && string.IsNullOrEmpty(Input.compositionString);
            if (submit) e.Use();
            var entry = FolderEntry;
            entry.width -= 119;
            Paint(Grow(entry, 1), focused ? Accent : Rule, 11);
            Paint(entry, Color.white, 10);
            if (assetField == null)
            {
                assetField = new GUIStyle(field);
                assetField.normal.textColor = assetField.focused.textColor = InkBlue.gamma;
            }
            GUI.SetNextControlName(name);
            string path = GUI.TextField(entry, Folder, assetField);
            if (path != Folder) { Folder = path; AssetMessage = null; }
            if (Chip(new Rect(entry.xMax + 13, entry.y, 103, entry.height),
                ShortcutLabel("浏览", "瀏覽", "Browse", "参照"), UiIcon.Folder))
            {
                try
                {
                    string picked = ResourceFilePicker.Pick(Strings.AppName, library: true);
                    if (picked != null) { Folder = picked; AssetMessage = null; GUI.FocusControl(null); }
                }
                catch (IOException error) { AssetMessage = error.Message; }
            }
            if (focusFolder && e.type == EventType.Repaint) { GUI.FocusControl(name); focusFolder = false; }
            Details(new Rect(entry.x, entry.yMax + 12, entry.width, 70), AssetMessage, Rose);
            if (Chip(FolderCancel, ShortcutLabel("取消", "取消", "Cancel", "キャンセル"), UiIcon.Back, back: true) || escape)
            {
                GUI.FocusControl(null);
                Folder = null;
                AssetMessage = previousMessage;
                return Reporting ? Action.None : Action.CloseStatus;
            }
            if (Chip(FolderSubmit, ShortcutLabel("检查并打开", "檢查並開啟", "Check and open", "確認して開く"), UiIcon.Folder, primary: true) || submit)
            {
                if (!string.IsNullOrWhiteSpace(Folder)) return Action.OpenFolder;
                AssetMessage = ShortcutLabel("请先输入本地资源库路径。", "請先輸入本機資源庫路徑。",
                    "Enter a local library path.", "ローカルライブラリのパスを入力してください。");
                focusFolder = true;
            }
            return Action.None;
        }

        string lastDetail;

        void Details(Rect rect, string value, Color color)
        {
            if (string.IsNullOrEmpty(value)) return;
            if (lastDetail != value) { lastDetail = value; detailScroll = Vector2.zero; }
            if (ToolButton(new Rect(rect.xMax - 34, rect.y, 34, 34), UiIcon.Restore,
                ShortcutLabel("复制详情", "複製詳細資料", "Copy details", "詳細をコピー"), size:16))
                GUIUtility.systemCopyBuffer = value;
            rect.width -= 42;
            assetDetail ??= new GUIStyle(text) { fontSize = 14, wordWrap = true, alignment = TextAnchor.UpperLeft };
            assetDetail.normal.textColor = color.gamma;
            labelContent.text = value;
            float w = rect.width - 20;
            float h = assetDetail.CalcHeight(labelContent, w);
            var content = new Rect(0, 0, w, h);
            if (h <= rect.height) { GUI.Label(rect, labelContent, assetDetail); return; }
            detailScroll = GUI.BeginScrollView(rect, detailScroll, content);
            GUI.Label(content, labelContent, assetDetail);
            GUI.EndScrollView();
        }

        internal string LoadError(Exception error) => error switch
        {
            DirectoryNotFoundException => ShortcutLabel("找不到资源目录，请检查路径或磁盘连接。", "找不到資源目錄，請檢查路徑或磁碟連線。",
                "Asset folder not found. Check the path or drive.", "素材フォルダーが見つかりません。パスやドライブの接続を確認してください。"),
            UnauthorizedAccessException => ShortcutLabel("没有读取权限，请检查资源目录权限。", "沒有讀取權限，請檢查資源目錄權限。",
                "Check read access to the asset folder.", "素材フォルダーの読み取り権限を確認してください。"),
            FileNotFoundException missing when !string.IsNullOrEmpty(missing.FileName) => MissingFile(Path.GetFileName(missing.FileName)),
            FileLoadException file when !string.IsNullOrEmpty(file.FileName) => UnreadableBundle(Path.GetFileName(file.FileName)),
            _ => error.Message
        };

        internal string UnreadableBundle(string file) =>
            ShortcutLabel("无法读取资源包 ", "無法讀取資源包 ", "Cannot read asset bundle ", "アセットバンドルを読み込めません ") + file;

        internal string MissingFile(string file) =>
            ShortcutLabel("缺少文件  ", "缺少檔案  ", "Missing file  ", "ファイルがありません  ") + file;

        internal void DrawAssetWarning()
        {
            if (Event.current.type != EventType.Repaint) return;
            var matrix = GUI.matrix;
            BeginSurface();
            var box = NoticeLane(504, 82);
            if (ListNoticeVisible) box.y += 72;
            Surface(box, PaperWhite, 12);
            UiArt.Draw(Center(box.x + 28, box.center.y, 38), UiIcon.Warning);
            Type(new Rect(box.x + 55, box.y + 6, box.width - 68, 26),
                ShortcutLabel("场景资源未通过校验", "場景資源未通過驗證", "Scene verification failed", "シーンの検証に失敗しました"), 16, Rose, true);
            AssetHint(new Rect(box.x + 55, box.y + 32, box.width - 68, 44),
                ShortcutLabel("请在设置中检查资源。完整性校验不验证发布者身份。", "請在設定中檢查資源。完整性驗證不會驗證發行者身分。",
                    "Check resources in Settings. Integrity checks do not identify publishers.",
                    "設定で素材を確認してください。検証は配布元の身元を保証しません。"), 13);
            FinishSurface();
            SetPanelMatrix(matrix);
        }
    }
}
