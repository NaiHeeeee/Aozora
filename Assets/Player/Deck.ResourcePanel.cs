// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Linq;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        string ResourceTitle => ShortcutLabel("场景资源更新","場景資源更新","Scene updates","シーン更新");
        string ShortCheck => ShortcutLabel("检查更新","檢查更新","Updates","更新確認");
        string OfflineTitle => ShortcutLabel("离线导入","離線匯入","Import","オフライン");
        string NetworkOn => ShortcutLabel("联网已开启","已連線","Network on","通信オン");
        string NetworkOff => ShortcutLabel("开启联网","開啟網路","Go online","通信を許可");
        string ReadTitle => ShortcutLabel("读取目录","讀取目錄","Read","読込");
        float EntryHeight => UpdateList.height / Mathf.Max(1,Mathf.Floor(UpdateList.height/59));
        internal static Rect RecoveryUpdates => new(AssetBox.x+178,AssetBox.yMax-63,Mathf.Min(124,(AssetBox.width-608)/2),40);
        internal static Rect RecoveryOffline => new(RecoveryUpdates.xMax+14,AssetBox.yMax-63,RecoveryUpdates.width,40);
        internal static Rect RecoveryNetwork => new(AssetBox.x+24,AssetBox.yMax-63,140,40);
        internal static Rect UpdateBox => Center(UiWidth/2,UiHeight/2,Mathf.Min(1016,UiWidth-54),Mathf.Min(684,UiHeight-48));
        internal static Rect UpdateClose => Center(UpdateBox.xMax-39,UpdateBox.y+40,38);
        internal static Rect UpdateTab(bool local) => new(UpdateBox.xMax-(local ? 219 : 377),UpdateBox.y+19,142,40);
        internal static Rect UpdateDisable => Center((UpdateBox.x+286+UpdateTab(false).x)/2, UpdateTab(false).center.y,
            Mathf.Min(146,UpdateBox.width-694),40);
        internal static Rect UpdateSubmit => new(UpdateBox.xMax-209,UpdateBox.yMax-64,182,43);
        internal static Rect UpdateCheck => new(UpdateBox.xMax-385,UpdateBox.yMax-64,157,43);
        static Rect SummaryBox => new(UpdateBox.x+23,UpdateBox.y+101,Mathf.Min(UpdateBox.width*.235f,232),UpdateBox.height-204);
        static Rect ResourceBody => new(SummaryBox.xMax+20,SummaryBox.y,UpdateBox.xMax-SummaryBox.xMax-44,SummaryBox.height);
        internal static Rect UpdatePath => new(ResourceBody.x,ResourceBody.y,ResourceBody.width-139,40);
        internal static Rect UpdateRead => new(ResourceBody.xMax-122,ResourceBody.y,119,40);
        internal Rect UpdateAll => new(ResourceBody.xMax-158,ResourceBody.y+(offline?56:0),72,32);
        internal Rect UpdateNone => new(ResourceBody.xMax-76,UpdateAll.y,72,32);
        internal Rect UpdateList => new(ResourceBody.x,UpdateAll.yMax+11,ResourceBody.width,ResourceBody.yMax-UpdateAll.yMax-11);
        internal static Rect UpdateEnable => Center(ResourceBody.center.x,ResourceBody.center.y+53,213,42);

        static string SizeText(long bytes) => bytes >= 1073741824 ? $"{bytes/1073741824d:0.00} GiB" :
            bytes >= 1048576 ? $"{bytes/1048576d:0.00} MiB" : bytes >= 1024 ? $"{bytes/1024d:0.0} KiB" : bytes+" B";

        static void UpdateDot(float x, float y)
        {
            Paint(Center(x,y,15),Color.white,8);
            Paint(Center(x,y,12),new Color32(249,75,42,255),6);
        }

        internal Action DrawResources()
        {
            var matrix = GUI.matrix;
            BeginSurface();
            try
            {
                var box = UpdateBox;
                var e = Event.current;
                Paint(BoundsUI, Dim);
                Surface(box, PaperWhite);
                Ribbon(box,ResourceTitle,246);
                if (!ResourceBusy && !Refreshing)
                {
                    if (Reporting && !offline && NetworkEnabled && outcome?.Revision == null &&
                        Chip(UpdateDisable,ShortcutLabel("关闭联网","關閉網路","Go offline","通信オフ"))) EnableNetwork(false);
                    if (Chip(UpdateTab(false),ShortcutLabel("在线更新","線上更新","Online","オンライン"),UiIcon.Network,!offline) && offline)
                    {
                        offline = false;
                        plan = null;
                        OpenResources(resourceKey);
                    }
                    if (Chip(UpdateTab(true),OfflineTitle,UiIcon.Folder,offline) && !offline) OpenResources(resourceKey,true);
                }
                bool escape = e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && string.IsNullOrEmpty(Input.compositionString);
                if (escape) e.Use();
                if (resourceJob?.Installing != true && (ToolButton(UpdateClose,UiIcon.Close,DismissTitle,back:true) || escape))
                {
                    CloseResources();
                    return Action.None;
                }
                DrawResourceSummary();
                if (ResourceBusy || Refreshing) DrawResourceProgress();
                else if (!offline && !NetworkEnabled)
                {
                    CenterMessage(ShortcutLabel("联网功能已关闭","網路功能已關閉","Network access is off","通信はオフです"),
                        ShortcutLabel("开启后仅检查目录，安装前会请你确认。","開啟後僅檢查目錄，安裝前會請你確認。",
                            "Checking reads the catalog only. You decide what to install.","一覧を取得します。インストール前に内容を確認できます。"));
                    string connect = ShortcutLabel("开启联网 · 检查更新","開啟網路 · 檢查更新","Go online & check","通信して確認");
                    if (Chip(UpdateEnable,connect,UiIcon.Network,primary:true))
                    {
                        EnableNetwork(true);
                        ReadResources();
                    }
                }
                else
                {
                    if (offline) DrawOfflineField();
                    if (resourceError != null) CenterMessage(ShortcutLabel("更新未完成","更新未完成","Update incomplete","更新未完了"),resourceError);
                    else if (plan == null) CenterMessage(
                        ShortcutLabel("选择本地更新包","選擇本機更新包","Choose a local update","更新パックを選択"),
                        ShortcutLabel("粘贴 resources.json 或其所在文件夹的路径。","貼上 resources.json 或其所在資料夾的路徑。",
                            "Paste the path to resources.json or its folder.","resources.json またはフォルダーのパスを入力してください。"));
                    else if (rows.Length == 0) DrawResourceStatus();
                    else DrawResourceRows();
                }
                return DrawResourceFooter();
            }
            finally { FinishSurface(); SetPanelMatrix(matrix); }
        }

        void DrawResourceSummary()
        {
            var area = SummaryBox;
            float x = area.center.x;
            float height = Mathf.Clamp(area.height*.39f,112,169);
            float y = area.y + height*.42f;
            Paint(area,Pearl,12);
            Paint(new Rect(area.x,area.y,area.width,height),Ocean,12);
            Weave(new Rect(area.x+4,area.y+3,area.width-8,height-5),new Color32(109,198,255,37));
            var scene = resourceKey == null ? null : resourceOwner?.Find(resourceKey);
            var portrait = scene == null ? null : thumbnails?.Get(scene);
            if (portrait)
            {
                var frame = new Rect(area.x+6,area.y+6,area.width-12,height-44);
                GUI.DrawTexture(frame,portrait,ScaleMode.ScaleAndCrop,true,0,Color.white,0,8);
            }
            else
            {
                UiArt.Draw(Center(x,y,Mathf.Min(94,height-41)),offline ? UiIcon.Folder : UiIcon.Network,tint:Color.white);
                Paint(Center(x+34,y+16,40),Color.white,20);
                UiArt.Draw(Center(x+34,y+16,35),UiIcon.Download);
            }
            string provider = resourceFeed == AppIdentity.ResourceFeed ? "Aozora-Resources" :
                ReleaseFeed.Https(resourceFeed, out var url) ? url.Host : "";
            var caption = scene?.NameFor(Strings.Locale) ?? (offline ? OfflineTitle : provider);
            Headline(Center(x,area.y+height-18,area.width-16,28),caption,16,Color.white,TextAnchor.MiddleCenter);
            var labels = new[] { ShortcutLabel("目录版本","目錄版本","Catalog","バージョン"),
                plan?.FullLibrary == true ? ShortcutLabel("新增资源","新增資源","New items","追加素材") :
                    ShortcutLabel("新增场景","新增場景","New scenes","追加"),
                ShortcutLabel("已有更新","已有更新","Revisions","変更"),
                ShortcutLabel("暂缓安装","暫緩安裝","On hold","保留") };
            int count = rows.Count(r => r.Available && r.IsNew);
            var values = new[] { plan == null ? "—" : "v" + plan.Version, count.ToString(),
                rows.Count(r => r.Available && !r.IsNew).ToString(), (rows.Count(r => !r.Available)+blocked.Count).ToString() };
            if (outcome != null && rows.Length == 0)
            {
                values[1] = outcome.Added.ToString();
                values[2] = (outcome.Installed.Count - outcome.Added).ToString();
            }
            float stride = (area.height-height-12)/4;
            for (int i=0;i<4;i++)
            {
                float top = area.y+height+6+i*stride;
                Type(new Rect(area.x+15,top,area.width-88,stride),labels[i],15,Subtle,true);
                Headline(new Rect(area.xMax-84,top,69,stride),values[i],18,i==3 && values[i]!="0" ? Rose : Ocean,TextAnchor.MiddleRight);
                if (i<3) Paint(new Rect(area.x+15,top+stride,area.width-30,1),Rule);
            }
        }

        GUIStyle updateDetail;

        void CenterMessage(string title, string message)
        {
            var area = ResourceBody;
            float y = area.center.y+(offline?18:0);
            Headline(Center(area.center.x,y-36,area.width-38,38),title,23,Ocean,TextAnchor.MiddleCenter);
            updateDetail ??= new GUIStyle(text) { wordWrap=true, alignment=TextAnchor.MiddleCenter };
            updateDetail.fontSize = 15;
            updateDetail.alignment = TextAnchor.UpperCenter;
            updateDetail.normal.textColor = Subtle.gamma;
            GUI.Label(new Rect(area.x+12,y-9,area.width-24,Mathf.Min(105,area.yMax-y)),message,updateDetail);
        }

        void DrawOfflineField()
        {
            var box = UpdatePath;
            Paint(Grow(box,1),GUI.GetNameOfFocusedControl() == "resource-file" ? Accent : Rule,11);
            Paint(box,Color.white,10);
            var browse = Center(box.xMax-22,box.center.y,34);
            box.width -= 44;
            GUI.SetNextControlName("resource-file");
            string edit = GUI.TextField(box,OfflinePath,32767,field);
            bool picked = false;
            if (ToolButton(browse,UiIcon.Folder,ShortcutLabel("选择目录文件","選擇目錄檔","Browse for resources.json","一覧ファイルを選択")))
            {
                try
                {
                    string path = ResourceFilePicker.Pick(OfflineTitle);
                    if (path != null) { edit = path; picked = true; }
                }
                catch (Exception ex) { resourceError = ex.Message; }
            }
            Typing = GUI.GetNameOfFocusedControl()=="resource-file";
            if (OfflinePath != edit)
            {
                OfflinePath = edit;
                plan = null;
                resourceError = null;
                outcome = null;
                ResetSelection();
            }
            if (edit.Length==0 && !Typing) Type(Grow(box,-9),"resources.json",15,Subtle);
            var e=Event.current;
            bool enter = Typing && e.type==EventType.KeyDown && (e.keyCode==KeyCode.Return || e.keyCode==KeyCode.KeypadEnter);
            if (enter) e.Use();
            if (Chip(UpdateRead,ReadTitle,UiIcon.Library,primary:true) || enter || picked) ReadResources();
        }

        void DrawResourceStatus()
        {
            if (plan.TestOnly) CenterMessage(
                ShortcutLabel("当前仅提供测试目录","目前僅提供測試目錄","Test catalog only","テスト用の一覧です"),
                ShortcutLabel("合成测试样本不会加入场景库。","合成測試樣本不會加入場景庫。","Test data will not be installed.","テストデータはインストールされません。"));
            else if (outcome?.Installed.Count > 0) CenterMessage(
                ShortcutLabel("更新完成","更新完成","Update complete","更新完了"),
                ShortcutLabel("已保存到本地资源库","已儲存到本機資源庫","Saved to the local library","ライブラリに保存しました")+" · "+outcome.Installed.Count);
            else CenterMessage(plan.CurrentCount>0 ? ShortcutLabel("已是最新","已是最新","Up to date","最新版です")
                : ShortcutLabel("暂无可用版本","暫無可用版本","No available release","利用可能な更新はありません"),resourceKey ?? Target);
            if (!plan.TestOnly && (outcome?.Installed.Count>0 || plan.CurrentCount>0))
            {
                UiArt.Draw(Center(ResourceBody.center.x,ResourceBody.center.y+(offline?18:0)-94,72),UiIcon.Check);
                float y = ResourceBody.center.y + (offline ? 18 : 0) + 50;
                ReadBar(Center(ResourceBody.center.x, y, ResourceBody.width * .86f, 9), 1);
                var read = plan.LocalCheck;
                if ((resourceKey == null || plan.SingleItem) && read.Bytes > 0 && read.Seconds > 0)
                {
                    string label = ShortcutLabel("已校验 {0} 个文件", "已驗證 {0} 個檔案", "{0} files verified", "{0} 件を検証済み");
                    string mean = ShortcutLabel("平均读取", "平均讀取", "Average", "平均速度");
                    string report = $"100%    ·    {string.Format(label, read.Files)}    ·    {SizeText(read.Bytes)}    ·    " +
                        $"{mean} {SizeText((long)(read.Bytes / read.Seconds))}/s";
                    Type(Center(ResourceBody.center.x, y + 27, ResourceBody.width * .90f, 30), report, 15, Subtle, true, TextAnchor.MiddleCenter);
                }
            }
        }

        void DrawResourceProgress()
        {
            var meter = resourceJob?.Meter ?? refreshMeter;
            var status = meter?.Sample(Time.realtimeSinceStartupAsDouble);
            if (status == null)
            {
                string title = Refreshing || resourceJob?.Installing == true
                    ? ShortcutLabel("正在读取资源索引", "正在讀取資源索引", "Reading library index", "索引を読み込み中")
                    : offline ? ReadTitleFor(ReadPhase.Feed)
                    : ShortcutLabel("正在连接资源服务器", "正在連線至資源伺服器", "Connecting to resource server", "サーバーに接続中");
                CenterMessage(title, Refreshing || resourceJob?.Installing == true ? "library.json" : "resources.json");
                return;
            }
            if (status.Phase == ReadPhase.Signature)
            {
                CenterMessage(ReadTitleFor(status.Phase), status.Current + "   ·   " + SizeText(status.Bytes));
                return;
            }
            var body = ResourceBody;
            float width = body.width * .86f;
            float x = body.center.x - width / 2, y = body.center.y - 85;
            int attempt = status.Retry;
            string heading = attempt > 0
                ? ShortcutLabel("即将自动重试", "即將自動重試", "Retrying shortly", "まもなく再試行") + "  ·  " + attempt
                : status.Resuming
                    ? ShortcutLabel("正在续传资源包", "正在續傳資源包", "Resuming download", "ダウンロードを再開中")
                    : ReadTitleFor(status.Phase);
            Headline(new Rect(x, y, width, 40), heading, 23, Ocean, TextAnchor.MiddleCenter);
            DrawReadout(new Rect(x, y + 56, width, 114), meter, status);
        }

        string ResourceName(ResourceItem item) => item.Key switch
        {
            "Artwork/portraits" => ShortcutLabel("角色头像","角色頭像","Character portraits","キャラアイコン"),
            "Artwork/covers" => ShortcutLabel("场景封面","場景封面","Scene covers","シーンの表紙"),
            "Artwork/schools" => ShortcutLabel("学校图标","學校圖示","School icons","学園アイコン"),
            _ => item.NameFor(Strings.Locale)
        };

        string ChangeDetail(ResourceItem item)
        {
            if (item.Kind == ResourceKind.Artwork)
                return ShortcutLabel("公共图集","共用圖集","Shared artwork","共通画像") + " × " + item.AssetCount;
            if (item.Kind == ResourceKind.Music)
                return item.Key + (string.IsNullOrEmpty(item.MusicAuthor) ? "" : "    ·    " + item.MusicAuthor);
            if (item.IsNew)
            {
                int count = item.SubtitleCount;
                return count == 0 ? item.Key : item.Key+"    ·    "+SubtitleTitle+" × "+count;
            }
            return item.SubtitleUpdates.Length == 0 ? item.Key : item.Key+"    ·    "+SubtitleTitle+"  "+
                string.Join(" / ",item.SubtitleUpdates.Select(s => s switch
                {
                    "ko"=>"KR", "ja"=>"JP", "zh-Hans"=>"SC", "zh-Hant"=>"TC", _=>s.ToUpperInvariant()
                }));
        }

        void DrawResourceRows()
        {
            var view=UpdateList;
            string title = ShortcutLabel("可用变更","可用變更","Available changes","更新内容");
            if (outcome!=null) title = ShortcutLabel("已安装","已安裝","Installed","完了")+" "+outcome.Installed.Count+"  ·  "+
                ShortcutLabel("失败","失敗","Failed","失敗")+" "+outcome.Failed.Count;
            Headline(new Rect(view.x,UpdateAll.y,view.width-171,33),title,18,Ocean);
            if (Chip(UpdateAll,ShortcutLabel("全选","全選","All","全選択")))
            {
                foreach (var row in rows) if (row.Available) marked.Add(row.Key);
                CountSelection();
            }
            if (Chip(UpdateNone,ShortcutLabel("清空","清空","None","解除")))
            {
                marked.Clear();
                CountSelection();
            }
            float pitch = EntryHeight;
            var rail=new Rect(view.xMax-6,view.y,6,view.height);
            var thumb=updateMotion.Move(view,rail,pitch*rows.Length,ref updateScroll,false);
            int first=Mathf.Max(0,Mathf.FloorToInt(updateScroll/pitch));
            var matrix=GUI.matrix;
            GUI.BeginGroup(view);
            for(int i=first;i<rows.Length;i++)
            {
                var item=rows[i];
                var line=new Rect(1,i*pitch-updateScroll+1,view.width-15,pitch-6);
                if(line.y>=view.height) break;
                var hit=line;
                hit.position+=view.position;
                if(item.Available && updateMotion.Clicked(hit))
                {
                    if(!marked.Remove(item.Key)) marked.Add(item.Key);
                    ButtonPressed?.Invoke(false);
                    CountSelection();
                }
                if(Event.current.type!=EventType.Repaint) continue;
                bool linked=automatic.Contains(item.Key);
                bool active=linked || marked.Contains(item.Key);
                blocked.TryGetValue(item.Key,out string reason);
                reason ??= item.Problem;
                if (reason == null && outcome != null)
                {
                    if (outcome.FailedPacks.TryGetValue(item.Key,out var files))
                    {
                        var id=files[0].Substring(0,12)+"…"+(files.Length>1 ? " +"+(files.Length-1) : "");
                        reason=(offline ? ShortcutLabel("请补齐或替换分包","請補齊或替換分包","Check or replace pack","パックを確認")
                            : ShortcutLabel("分包下载失败","分包下載失敗","Download failed","ダウンロード失敗"))+"  "+id;
                    }
                    else outcome.Failed.TryGetValue(item.Key,out reason);
                }
                Paint(Grow(line,1),active ? CyanEdge : Rule,9);
                Paint(line,Over(line) ? Ice : active ? new Color32(235,250,255,255) : Color.white,8);
                var check=Center(line.x+27,line.center.y,24);
                Paint(check,active ? Accent : Rule,5);
                if (active) UiArt.Draw(Grow(check,1),UiIcon.Check,tint:Color.white);
                else if (item.Available) Paint(Grow(check,-2),Color.white,4);
                else UiArt.Draw(check,UiIcon.Warning);
                Headline(new Rect(line.x+54,line.y+3,line.width-169,27),ResourceName(item),17,Ocean);
                Type(new Rect(line.x+54,line.y+29,line.width-74,21),reason ?? ChangeDetail(item),13,reason != null ? new Color32(169,54,68,255) : Subtle);
                var tag=Center(line.xMax-55,line.y+19,82,24);
                Cut(tag,reason!=null ? new Color32(255,216,219,255) : item.IsNew ? Lemon : Ice);
                Type(tag,reason!=null ? ShortcutLabel("待处理","待處理","Review","要確認") :
                    linked ? ShortcutLabel("自动选中","自動選取","Required","必須") : item.IsNew ?
                    ShortcutLabel("新增","新增","New","追加") : ShortcutLabel("更新","更新","Update","変更"),13,Ocean,true,TextAnchor.MiddleCenter);
            }
            GUI.EndGroup();
#if !LUMA_PORTABLE
            if (PanelInput.HasValue) SetPanelMatrix(matrix);
#endif
            DrawScrollbar(rail, thumb);
        }

        Action DrawResourceFooter()
        {
            var box=UpdateBox;
            float x=box.x+28, y=box.yMax-74, w=UpdateCheck.x-x-14;
            Paint(new Rect(box.x+20,y-7,box.width-40,1),Rule);
            string count=ShortcutLabel("已选","已選","Selected","選択中")+" "+ready.Length+"  /  "+rows.Length;
            bool complete = outcome?.Installed.Count > 0 && rows.Length == 0;
            string remaining = !offline && ready.Length > 0 ? ShortcutLabel("待下载 ", "待下載 ", "Left ", "残り ") : "";
            string total = complete ? ShortcutLabel("已安装","已安裝","Installed","インストール済み")+"  "+outcome.Installed.Count
                : count+"     "+remaining+SizeText(transferBytes);
            Headline(new Rect(x,y,w,31),total,18,Ocean);
            string hint=ShortcutLabel("所需空间","所需空間","Space needed","必要な空き容量")+"  "+SizeText(requiredSpace);
            if (resourceOwner==null) hint=Target;
            else if (outcome?.ReplacedBundles == true) hint=ShortcutLabel("已加载的同名资源重启后生效。","已載入的同名資源重啟後生效。",
                "Restart to reload changed bundles in use.","使用中の同名リソースは再起動後に反映されます。");
            else if (complete) hint=ShortcutLabel("重新选择场景即可使用新内容。","重新選擇場景即可使用新內容。",
                "Reopen a scene to use its new content.","シーンを再選択すると反映されます。");
            if (resourceOwner == null) AssetHint(new Rect(x,y+29,w,37),hint,13);
            else Type(new Rect(x,y+30,w,25),hint,13,Subtle);
            if (ResourceBusy || Refreshing)
            {
                if (ResourceBusy && Chip(UpdateSubmit,ShortcutLabel("取消","取消","Cancel","中止"),UiIcon.Close)) resourceJob.Cancel.Cancel();
                return Action.None;
            }
            if (!offline && NetworkEnabled && Chip(UpdateCheck,ShortcutLabel("检查更新","檢查更新","Check again","更新を確認"),UiIcon.Refresh)) ReadResources();
            if (resourceOwner==null && outcome?.Revision!=null)
            {
                if (Chip(UpdateSubmit,ShortcutLabel("打开资源库","開啟資源庫","Open library","ライブラリを開く"),UiIcon.Library,primary:true))
                {
                    Folder=Target;
                    CloseResources();
                    return Action.OpenFolder;
                }
            }
            else if (ready.Length>0 && resourceError==null)
            {
                var label=outcome?.Failed.Count>0 ? ShortcutLabel("重试所选","重試所選","Retry selected","再試行") :
                    offline ? ShortcutLabel("确认导入","確認匯入","Import selected","インポート") :
                    ShortcutLabel("下载并安装","下載並安裝","Download & install","ダウンロード");
                if (Chip(UpdateSubmit,label,UiIcon.Download,primary:true)) InstallResources();
            }
            else if (Chip(UpdateSubmit,DismissTitle)) CloseResources();
            return Action.None;
        }
    }
}
