// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System.Collections.Generic;
using System.Linq;

namespace LumaDeck
{
    internal sealed class UiStrings
    {
        public string Locale { get; private set; } = "zh";
        public string AppName => Locale is "en" or "ja" ? AppIdentity.ShortName : AppIdentity.Name;
        public int Count => Values.Count;
        public int TableCount => Values.Keys.Select(pair => pair.Group).Distinct().Count();

        public static UiStrings Load(string language) => new()
        {
            Locale = language?.ToLowerInvariant() switch
            {
                "zh-tw" => "zh-TW", "en" => "en", "ja" => "ja", _ => "zh"
            }
        };

        public string Get(string group, string key, string fallback)
        {
            if (!Values.TryGetValue((group, key), out var entry)) return fallback;
            return Locale switch
            {
                "zh-TW" => entry.Traditional, "en" => entry.English, "ja" => entry.Japanese, _ => entry.Simplified
            };
        }

        static readonly Dictionary<(string Group, string Key),
            (string Simplified, string Traditional, string English, string Japanese)> Values = new()
        {
            { ("Guide", "Welcome"), ("欢迎使用晴窗", "歡迎使用晴窗", "Welcome to Aozora", "Aozora へようこそ") },
            { ("Guide", "Language"), ("选择界面语言", "選擇介面語言", "Choose your language", "表示言語を選択") },
            { ("Guide", "Basics"), ("从资源库到桌面", "從資源庫到桌面", "From your library to your desktop", "ライブラリからデスクトップへ") },
            { ("Guide", "BasicsHint"), ("场景、语音和音乐来自你选择的本地资源库。", "場景、語音和音樂來自你選擇的本機資源庫。", "Scenes, voices and music come from the library you choose.", "選んだライブラリにあるシーン、ボイス、音楽を再生します。") },
            { ("Guide", "Privacy"), ("数据与联网", "資料與網路連線", "Your data and network access", "保存データと通信") },
            { ("Guide", "PrivacyHint"), ("播放本地场景无需联网。", "播放本機場景不需要網路連線。", "You can play local scenes offline.", "手元のシーンはオフラインで再生できます。") },
            { ("Guide", "Tips"), ("调整画面", "調整畫面", "Adjust the view", "画面の調整") },
            { ("Guide", "Tip1"), ("开始或结束画面编辑", "開始或結束畫面編輯", "Enter or leave view editing", "画面編集を開始または終了") },
            { ("Guide", "Tip2"), ("将当前场景的视角还原为默认值", "將目前場景的視角還原為預設值", "Reset the view for this scene", "現在のシーンの表示をリセット") },
            { ("Guide", "Tip3"), ("编辑时按住 Shift 微调位置、缩放或角度", "編輯時按住 Shift 微調位置、縮放或角度", "Hold Shift while editing for finer adjustments", "編集中に Shift を押しながら微調整") },
            { ("Guide", "Tip4"), ("编辑时拖动画面，移动取景位置", "編輯時拖曳畫面，移動取景位置", "Drag in edit mode to move the scene", "編集中にドラッグして位置を調整") },
            { ("Guide", "Tip5"), ("编辑时上下拖动，放大或缩小画面", "編輯時上下拖曳，放大或縮小畫面", "Drag up or down in edit mode to zoom", "編集中に上下にドラッグして拡大・縮小") },
            { ("Guide", "Tip6"), ("编辑时滚动以旋转画面", "編輯時捲動以旋轉畫面", "Scroll in edit mode to rotate the view", "編集中にホイールで回転") },
            { ("Guide", "Tip7"), ("编辑时切换水平镜像", "編輯時切換水平鏡像", "Flip the view horizontally in edit mode", "編集中に左右反転を切り替え") },
            { ("Guide", "Ready"), ("准备好了", "準備好了", "You’re all set", "準備ができました") },
            { ("Guide", "Controls"), ("按 Tab 隐藏或显示控件", "按 Tab 隱藏或顯示控制列", "Press Tab to hide or show controls", "Tab で操作パネルの表示を切り替え") },
            { ("Guide", "Sound"), ("按 M 切换静音", "按 M 切換靜音", "Press M to mute or unmute", "M で消音を切り替え") },
            { ("Guide", "Start"), ("开始播放", "開始播放", "Play", "再生") },
            { ("Guide", "Done"), ("返回设置", "返回設定", "Settings", "設定に戻る") },

            { ("Notice", "Title"), ("提示", "提示", "Notice", "お知らせ") },
            { ("Notice", "Cancel"), ("取消", "取消", "Cancel", "キャンセル") },
            { ("Notice", "Confirm"), ("确认", "確認", "Confirm", "確認") },
            { ("Notice", "SkipIntro"), ("跳过本次开场，直接播放场景？", "略過這次開場，直接播放場景嗎？", "Skip the opening and start the scene?", "オープニングを飛ばしてシーンを再生しますか？") },
            { ("Notice", "ReleaseTitle"), ("有新版本可用", "有新版本可用", "Update available", "新しいバージョンがあります") },
            { ("Notice", "Download"), ("打开下载页", "開啟下載頁", "Download", "ダウンロード") },
            { ("Notice", "InvalidProxy"), (
                    "请输入含 HTTP 或 HTTPS 的完整代理地址。",
                    "請輸入含 HTTP 或 HTTPS 的完整代理網址。",
                    "Enter a full proxy URL starting with HTTP or HTTPS.",
                    "プロキシの URL は HTTP または HTTPS から入力してください。") },
            { ("Notice", "DisableNetwork"), (
                    "关闭联网功能后，将无法在线检查应用和资源更新。继续关闭？",
                    "關閉連線功能後，將無法在線上檢查應用程式和資源更新。要繼續嗎？",
                    "Turn off network access? App and library update checks will be unavailable.",
                    "通信をオフにしますか？ アプリとライブラリの更新を確認できなくなります。") },
            { ("Notice", "Offline"), (
                    "晴窗 Aozora 的联网功能已关闭。可在设置中开启。",
                    "晴窗 Aozora 的連線功能已關閉。可在設定中開啟。",
                    "Network access is off in Aozora. You can enable it in Settings.",
                    "Aozora の通信はオフです。設定からオンにできます。") },
            { ("Notice", "Connected"), ("连接成功，用时 {0} 毫秒。", "連線成功，耗時 {0} 毫秒。", "Connected in {0} ms.", "接続できました（{0} ミリ秒）。") },
            { ("Notice", "UpdateError"), ("未能检查应用更新。\n{0}", "無法檢查應用程式更新。\n{0}", "Couldn’t check for updates.\n{0}", "更新の確認に失敗しました。\n{0}") },
            { ("Notice", "ConnectionError"), ("连接失败。\n{0}", "連線失敗。\n{0}", "Couldn’t connect.\n{0}", "接続できませんでした。\n{0}") },
            { ("Notice", "NoRelease"), ("{0}通道暂无可用版本。", "{0}通道暫無可用版本。", "No releases on the {0} channel yet.", "{0}チャンネルにはまだリリースがありません。") },
            { ("Notice", "CurrentVersion"), ("当前版本 {0} 已是最新版本。", "目前版本 {0} 已是最新版本。", "You’re up to date with version {0}.", "バージョン {0} は最新です。") },
            { ("Notice", "Release"), (
                    "晴窗 Aozora v{0} → v{1}\n{2} 发布 · {3}",
                    "晴窗 Aozora v{0} → v{1}\n{2} 發布 · {3}",
                    "Aozora v{0} → v{1}\nReleased {2} · {3}",
                    "Aozora v{0} → v{1}\n{2} 公開 · {3}") },
            { ("Notice", "Help"), (
                    "选择含有 library.json 的资源库目录。\n播放时按 Tab 显示或隐藏控件，按 M 切换静音。\n按 Ctrl + E 调整画面，再按一次退出。",
                    "選擇含有 library.json 的資源庫資料夾。\n播放時按 Tab 顯示或隱藏控制列，按 M 切換靜音。\n按 Ctrl + E 調整畫面，再按一次離開。",
                    "Open the folder containing library.json.\nPress Tab to show or hide controls and M to toggle sound.\nPress Ctrl + E to enter or leave view editing.",
                    "library.json が入ったフォルダーを選択します。\nTab で操作パネルの表示、M で消音を切り替えます。\nCtrl + E で画面の編集を開始、終了できます。") },

            { ("Options", "Stable"), ("正式版", "正式版", "Stable", "安定版") },
            { ("Options", "Beta"), ("测试版", "測試版", "Beta", "ベータ版") },
            { ("Options", "Master"), ("主音量", "主音量", "Master volume", "全体音量") },
            { ("Options", "Music"), ("背景音乐", "背景音樂", "Music", "BGM") },
            { ("Options", "Voice"), ("语音", "語音", "Voices", "ボイス") },
            { ("Options", "Effects"), ("场景音效", "場景音效", "Scene effects", "シーン効果音") },
            { ("Options", "Ambient"), ("环境音", "環境音", "Ambience", "環境音") },
            { ("Options", "Interface"), ("界面音效", "介面音效", "Interface sounds", "操作音") },

            { ("Tray", "StoryFavorites"), ("收藏的剧情", "收藏的劇情", "Favorite stories", "お気に入りのストーリー") },
            { ("Tray", "HomeFavorites"), ("收藏的大厅", "收藏的大廳", "Favorite lobbies", "お気に入りのロビー") },
            { ("Tray", "SkipIntro"), ("跳过开场", "略過開場", "Skip opening", "オープニングをスキップ") },
            { ("Tray", "DefaultScene"), ("切换到默认场景", "切換到預設場景", "Open default scene", "既定のシーンを開く") },

            { ("Toast", "TrackTitle"), ("音乐已保存", "已儲存音樂", "Music saved", "BGM を保存しました") },
            { ("Toast", "TrackDetail"), ("曲目编号  ", "曲目編號  ", "Track ID  ", "曲番号  ") },
            { ("Toast", "ReloadTitle"), ("已刷新场景列表", "已重新整理場景清單", "Scene list refreshed", "シーン一覧を更新しました") },
            { ("Toast", "ReloadDetail"), ("变更数量  ", "變更數量  ", "Changes  ", "変更件数  ") },

            { ("Sort", "Default"), ("默认排序", "預設順序", "Default", "標準順") },
            { ("Sort", "NameUp"), ("名称升序", "名稱遞增", "Name A–Z", "名前の昇順") },
            { ("Sort", "NameDown"), ("名称降序", "名稱遞減", "Name Z–A", "名前の降順") },
            { ("Sort", "IdUp"), ("编号升序", "編號遞增", "ID ↑", "番号の昇順") },
            { ("Sort", "IdDown"), ("编号降序", "編號遞減", "ID ↓", "番号の降順") },
            { ("Sort", "School"), ("学校", "學校", "School", "学園") },
            { ("Sort", "Club"), ("社团", "社團", "Club", "部活") },

            { ("Loading", "Prepare"), ("正在准备场景", "正在準備場景", "Preparing scene", "シーンを準備中") },
            { ("Loading", "Verify"), ("正在核对文件", "正在檢查檔案", "Checking files", "ファイルを確認中") },
            { ("Loading", "VerifyProgress"), ("正在核对文件  {0}/{1}", "正在檢查檔案  {0}/{1}", "Checking files  {0}/{1}", "ファイルを確認中  {0}/{1}") },
            { ("Loading", "HomeShared"), ("正在载入共享资源", "正在載入共用資源", "Loading shared assets", "共通データを読込中") },
            { ("Loading", "HomeAssets"), ("正在载入大厅资源", "正在載入大廳資源", "Loading lobby assets", "ロビー素材を読込中") },
            { ("Loading", "HomeScene"), ("正在载入大厅", "正在載入大廳", "Loading lobby", "ロビーを読込中") },
            { ("Loading", "CreateHome"), ("正在准备大厅动画", "正在準備大廳動畫", "Preparing animation", "アニメーションを準備中") },
            { ("Loading", "HomeReady"), ("大厅已就绪", "大廳準備完成", "Lobby ready", "ロビーの準備完了") },
            { ("Loading", "StoryShared"), ("正在载入共享资源", "正在載入共用資源", "Loading shared assets", "共通データを読込中") },
            { ("Loading", "StoryAssets"), ("正在载入剧情资源", "正在載入劇情資源", "Loading story assets", "ストーリー素材を読込中") },
            { ("Loading", "StoryScene"), ("正在载入剧情", "正在載入劇情", "Loading story", "ストーリーを読込中") },
            { ("Loading", "CreateStory"), ("正在准备剧情背景", "正在準備劇情背景", "Preparing backdrop", "背景を準備中") },
            { ("Loading", "StoryReady"), ("剧情已就绪", "劇情準備完成", "Story ready", "ストーリーの準備完了") },

            { ("School", "None"), ("全部学校", "全部學校", "All schools", "すべての学園") },
            { ("School", "Hyakkiyako"), ("百鬼夜行", "百鬼夜行", "Hyakkiyako", "百鬼夜行") },
            { ("School", "RedWinter"), ("赤冬", "赤冬", "Red Winter", "レッドウィンター") },
            { ("School", "Trinity"), ("三一", "三一", "Trinity", "トリニティ") },
            { ("School", "Gehenna"), ("歌赫娜", "格黑娜", "Gehenna", "ゲヘナ") },
            { ("School", "Abydos"), ("阿拜多斯", "阿拜多斯", "Abydos", "アビドス") },
            { ("School", "Millennium"), ("千年", "千年", "Millennium", "ミレニアム") },
            { ("School", "Arius"), ("阿里乌斯", "奧利斯", "Arius", "アリウス") },
            { ("School", "Shanhaijing"), ("山海经", "山海經", "Shanhaijing", "山海経") },
            { ("School", "Valkyrie"), ("瓦尔基里", "女武神", "Valkyrie", "ヴァルキューレ") },
            { ("School", "WildHunt"), ("狂猎", "狂獵", "Wildhunt", "ワイルドハント") },
            { ("School", "SRT"), ("SRT", "SRT", "SRT", "SRT") },
            { ("School", "SCHALE"), ("夏莱", "夏萊", "Schale", "シャーレ") },
            { ("School", "ETC"), ("其他", "其他", "Other", "その他") },
            { ("School", "Tokiwadai"), ("常盘台", "常盤台", "Tokiwadai", "常盤台") },
            { ("School", "Sakugawa"), ("栅川", "柵川", "Sakugawa", "柵川") },
            { ("School", "Highlander"), ("海兰德", "海蘭德", "Highlander", "ハイランダー") },

            { ("Club", "None"), ("全部社团", "全部社團", "All clubs", "すべての部活") },
            { ("Club", "Engineer"), ("工程部", "工程部", "Engineering", "エンジニア部") },
            { ("Club", "CleanNClearing"), ("C&C", "C&C", "C&C", "C&C") },
            { ("Club", "KnightsHospitaller"), ("救护骑士团", "救護騎士團", "Medical Knights", "救護騎士団") },
            { ("Club", "IndeGEHENNA"), ("歌赫娜 · 其他", "格黑娜 · 其他", "Gehenna · Other", "ゲヘナ・その他") },
            { ("Club", "IndeMILLENNIUM"), ("千年 · 其他", "千年 · 其他", "Millennium · Other", "ミレニアム・その他") },
            { ("Club", "IndeHyakkiyako"), ("百鬼夜行 · 其他", "百鬼夜行 · 其他", "Hyakkiyako · Other", "百鬼夜行・その他") },
            { ("Club", "IndeShanhaijing"), ("山海经 · 其他", "山海經 · 其他", "Shanhaijing · Other", "山海経・その他") },
            { ("Club", "IndeTrinity"), ("三一 · 其他", "三一 · 其他", "Trinity · Other", "トリニティ・その他") },
            { ("Club", "FoodService"), ("供餐部", "供餐部", "Food Services", "給食部") },
            { ("Club", "Countermeasure"), ("对策委员会", "對策委員會", "Task Force", "対策委員会") },
            { ("Club", "BookClub"), ("图书委员会", "圖書委員會", "Library Committee", "図書委員会") },
            { ("Club", "MatsuriOffice"), ("祭典运营委员会", "祭典營運委員會", "Festival Committee", "お祭り運営委員会") },
            { ("Club", "GourmetClub"), ("美食研究会", "美食研究會", "Gourmet Club", "美食研究会") },
            { ("Club", "HoukagoDessert"), ("放学后甜点部", "放學後甜點部", "Dessert Club", "放課後スイーツ部") },
            { ("Club", "RedwinterSecretary"), ("赤冬事务局", "赤冬事務局", "Red Winter Office", "レッドウィンター事務局") },
            { ("Club", "Schale"), ("夏莱", "夏萊", "Schale", "シャーレ") },
            { ("Club", "TheSeminar"), ("研讨会", "研討會", "Seminar", "セミナー") },
            { ("Club", "AriusSqud"), ("阿里乌斯小队", "奧利斯小隊", "Arius Squad", "アリウススクワッド") },
            { ("Club", "Justice"), ("正义实现委员会", "正義實現委員會", "Justice Committee", "正義実現委員会") },
            { ("Club", "Fuuki"), ("风纪委员会", "風紀委員會", "Prefect Team", "風紀委員会") },
            { ("Club", "Kohshinjo68"), ("便利屋 68", "便利屋 68", "Problem Solver 68", "便利屋68") },
            { ("Club", "Meihuayuan"), ("梅花园", "梅花園", "Plum Blossom Garden", "梅花園") },
            { ("Club", "SisterHood"), ("修女会", "修女會", "Sisterhood", "シスターフッド") },
            { ("Club", "GameDev"), ("游戏开发部", "遊戲開發部", "Game Development", "ゲーム開発部") },
            { ("Club", "anzenkyoku"), ("生活安全局", "生活安全局", "Safety Bureau", "生活安全局") },
            { ("Club", "RemedialClass"), ("补课部", "補課部", "Make-Up Class", "補習授業部") },
            { ("Club", "SPTF"), ("特殊任务组", "特殊任務組", "SPTF", "特殊部隊") },
            { ("Club", "TrinityVigilance"), ("三一自警团", "三一自警團", "Trinity Patrol", "トリニティ自警団") },
            { ("Club", "Veritas"), ("真理部", "真理部", "Veritas", "ヴェリタス") },
            { ("Club", "TrainingClub"), ("训练部", "訓練部", "Training Club", "トレーニング部") },
            { ("Club", "Onmyobu"), ("阴阳部", "陰陽部", "Yin-Yang Club", "陰陽部") },
            { ("Club", "Shugyobu"), ("修行部", "修行部", "Discipline Club", "修行部") },
            { ("Club", "Endanbou"), ("烟火部", "煙火部", "Fireworks", "花火部") },
            { ("Club", "NinpoKenkyubu"), ("忍术研究部", "忍術研究部", "Ninjutsu Research", "忍術研究部") },
            { ("Club", "Class227"), ("227 号特别班", "227 號特別班", "Class 227", "227号特別クラス") },
            { ("Club", "EmptyClub"), ("未加入社团", "未加入社團", "No club", "無所属") },
            { ("Club", "Emergentology"), ("急救医学部", "急救醫學部", "Emergency Medicine", "救急医学部") },
            { ("Club", "RabbitPlatoon"), ("RABBIT 小队", "RABBIT 小隊", "RABBIT Squad", "RABBIT小隊") },
            { ("Club", "PandemoniumSociety"), ("万魔殿", "萬魔殿", "Pandemonium", "万魔殿") },
            { ("Club", "HotSpringsDepartment"), ("温泉开发部", "溫泉開發部", "Hot Springs", "温泉開発部") },
            { ("Club", "TeaParty"), ("茶会", "茶會", "Tea Party", "ティーパーティー") },
            { ("Club", "PublicPeaceBureau"), ("公安局", "公安局", "Public Safety", "公安局") },
            { ("Club", "Genryumon"), ("玄龙门", "玄龍門", "Genryumon", "玄龍門") },
            { ("Club", "BlackTortoisePromenade"), ("玄武商会", "玄武商會", "Black Tortoise", "玄武商会") },
            { ("Club", "LaborParty"), ("工务部", "工務部", "Labor Party", "工務部") },
            { ("Club", "KnowledgeLiberationFront"), ("知识解放战线", "知識解放戰線", "Knowledge Front", "知識解放戦線") },
            { ("Club", "Hyakkayouran"), ("百花缭乱", "百花繚亂", "Hyakkaryouran", "百花繚乱") },
            { ("Club", "ShinySparkleSociety"), ("闪耀研究会", "閃耀研究會", "Shiny Sparkle", "キラキラ部") },
            { ("Club", "AbydosStudentCouncil"), ("阿拜多斯学生会", "阿拜多斯學生會", "Abydos Council", "アビドス生徒会") },
            { ("Club", "CentralControlCenter"), ("中央管制室", "中央管制室", "Central Control", "中央管制室") },
            { ("Club", "FreightLogisticsDepartment"), ("货运部", "貨運部", "Freight Logistics", "貨物輸送部") },
            { ("Club", "OccultClub"), ("超自然研究部", "超自然研究部", "Occult Club", "オカルト部") },
            { ("Club", "PrefectBrigade"), ("风纪队", "風紀隊", "Prefect Brigade", "風紀隊") },
            { ("Club", "FreeTradeCartel"), ("自由贸易联盟", "自由貿易聯盟", "Free Trade", "自由貿易連合") },
            { ("Club", "NicomediasTroop"), ("尼科米底亚小队", "尼科米底亞小隊", "Nicomedia’s Troop", "ニコメディア隊") },
            { ("Club", "PublishingDepartment"), ("出版部", "出版部", "Publishing", "出版部") },
            { ("Club", "FoxSquad"), ("FOX 小队", "FOX 小隊", "FOX Squad", "FOX小隊") },

            { ("Guide", "LibraryHelp"), (
                    "<b>打开本地资源库</b>\n" +
                    "选择含有 library.json 的文件夹。也可以粘贴该文件的完整路径，或直接指定当前版本的 scene.json。晴窗会先检查路径，再切换场景。\n\n" +
                    "<b>找到想播放的场景</b>\n" +
                    "打开场景库，输入名称或编号来查找。点选卡片开始播放。点亮爱心后，可在收藏中快速找到它。\n\n" +
                    "<b>切换到桌面</b>\n" +
                    "先在窗口中调整画面和音量，再切换到壁纸模式。想回到播放器时，右键点击 Windows 托盘中的晴窗图标，选择「返回窗口」。\n\n" +
                    "<b>资源库换了位置</b>\n" +
                    "保留资源库的目录结构。移动整个文件夹后，从资源管理或恢复页面打开新位置，再刷新场景列表。",

                    "<b>開啟本機資源庫</b>\n" +
                    "選擇含有 library.json 的資料夾。也可以貼上該檔案的完整路徑，或直接指定目前版本的 scene.json。晴窗會先檢查路徑，再切換場景。\n\n" +
                    "<b>找到想播放的場景</b>\n" +
                    "開啟場景庫，輸入名稱或編號來尋找。點選卡片開始播放。點亮愛心後，就能在收藏中快速找到它。\n\n" +
                    "<b>切換到桌面</b>\n" +
                    "先在視窗中調整畫面和音量，再切換到桌布模式。想回到播放器時，在 Windows 通知區域的晴窗圖示上按右鍵，選擇「返回視窗」。\n\n" +
                    "<b>資源庫換了位置</b>\n" +
                    "請保留資源庫的目錄結構。移動整個資料夾後，從資源管理或復原頁面開啟新位置，再重新整理場景清單。",

                    "<b>Open a local library</b>\n" +
                    "Choose the folder containing library.json. You can also paste the full path to that file or to a scene.json in the active revision. Aozora checks the path before switching.\n\n" +
                    "<b>Choose a scene</b>\n" +
                    "Search by name or ID in the scene library. Select a card to play it. Use the heart to keep it in Favorites.\n\n" +
                    "<b>Set a wallpaper</b>\n" +
                    "Adjust the view and volume in the window, then switch to wallpaper mode. To return, right-click Aozora in the Windows notification area and choose “Return to window”.\n\n" +
                    "<b>If you move your files</b>\n" +
                    "Keep the library folders together. After moving the whole library, open its new location from library settings or the recovery screen, then refresh the list.",

                    "<b>ライブラリを開く</b>\n" +
                    "library.json があるフォルダーを選びます。ファイルのフルパスや、現行版の scene.json も指定できます。パスの確認後にシーンが切り替わります。\n\n" +
                    "<b>シーンを選ぶ</b>\n" +
                    "シーン一覧で名前や番号を検索し、カードを選んで再生します。ハートを付けるとお気に入りから開けます。\n\n" +
                    "<b>壁紙にする</b>\n" +
                    "ウィンドウで画面と音量を調整してから壁紙に切り替えます。戻るときは Windows の通知領域で Aozora を右クリックし、ウィンドウに戻る項目を選びます。\n\n" +
                    "<b>保存場所を変えたとき</b>\n" +
                    "ライブラリのフォルダー構成を保ったまま移動してください。リソース管理または復旧画面で新しい場所を開き、一覧を更新します。") },
            { ("Guide", "PrivacyHelp"), (
                    "<b>个人偏好</b>\n" +
                    "晴窗将语言、音量、收藏、上次播放的场景和观看时长保存在当前 Windows 用户的设置中。只有当前资源库包含相应场景时，才能从收藏中打开它。\n\n" +
                    "<b>网络请求</b>\n" +
                    "联网功能默认关闭。开启后，测试连接、检查版本和下载更新会访问相应的服务器。你可以在网络设置里改用自己的代理，或再次关闭联网。\n\n" +
                    "<b>离线更新</b>\n" +
                    "如果你已有配套的本地更新包，可在场景资源更新中选择它。更新前请核对目标资源库、变更内容与可用空间，备份重要文件。\n\n" +
                    "<b>分享日志前</b>\n" +
                    "运行日志可能包含文件路径。提交问题前，先检查要分享的片段，隐去用户名和私人文件夹名称。",

                    "<b>個人偏好</b>\n" +
                    "晴窗將語言、音量、收藏、上次播放的場景和觀看時間儲存在目前 Windows 使用者的設定中。只有目前資源庫含有對應場景時，才能從收藏中開啟它。\n\n" +
                    "<b>網路請求</b>\n" +
                    "網路連線功能預設關閉。開啟後，測試連線、檢查版本和下載更新會存取相應的伺服器。你可以在網路設定裡改用自己的代理伺服器，或再次關閉連線。\n\n" +
                    "<b>離線更新</b>\n" +
                    "如果你已有配套的本機更新套件，可在場景資源更新中選擇它。更新前請核對目標資源庫、變更內容與可用空間，並備份重要檔案。\n\n" +
                    "<b>分享記錄前</b>\n" +
                    "執行記錄可能包含檔案路徑。回報問題前，請先檢查要分享的片段，隱去使用者名稱和私人資料夾名稱。",

                    "<b>Preferences</b>\n" +
                    "Aozora saves language, volume, favorites, recent playback and viewing time for the current Windows user. A saved scene is available only when the selected library includes it.\n\n" +
                    "<b>Network requests</b>\n" +
                    "Network access starts off. Once enabled, connection tests, version checks and downloads contact the configured servers. Use network settings to specify a proxy or turn access off again.\n\n" +
                    "<b>Offline updates</b>\n" +
                    "If you have a local update package, select it in Scene updates. Before installing, check the target library, the changes and the available space. Back up files you want to keep.\n\n" +
                    "<b>Before sharing a log</b>\n" +
                    "Player logs may include file paths. Review the excerpt you plan to share and remove your username and private folder names.",

                    "<b>個人設定</b>\n" +
                    "言語、音量、お気に入り、前回のシーンと再生時間は現在の Windows ユーザーの設定に保存されます。保存したシーンを開くには、そのシーンを含むライブラリが必要です。\n\n" +
                    "<b>通信の設定</b>\n" +
                    "通信は初期設定でオフです。オンにすると接続テスト、更新の確認、ダウンロードで指定先のサーバーに接続します。ネットワーク設定でプロキシを指定したり、通信をオフに戻したりできます。\n\n" +
                    "<b>オフライン更新</b>\n" +
                    "手元の更新パックはシーン更新から選べます。適用前に対象のライブラリ、変更内容、空き容量を確認し、大切なファイルをバックアップしてください。\n\n" +
                    "<b>ログを共有する前に</b>\n" +
                    "実行ログにはファイルのパスが含まれることがあります。共有する部分を確認し、ユーザー名や個人用フォルダーの名前を伏せてください。") },
        };
    }
}
