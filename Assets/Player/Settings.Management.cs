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
        internal enum Prompt { None, Info, Disable, Clear, Busy, Download }
        internal Prompt ManagementPrompt { get; private set; }
        bool ManagementOpen => ManagementPrompt != Prompt.None;
        internal string ManagementMessage { get; private set; }
        internal string Installation { get; private set; }
        internal string TemporaryFolder { get; private set; }
        internal string OpenedLink { get; private set; }
        internal float ManagementScroll => settingsScroll;
        bool isolated;
        float noticeTime;
        AppRelease download;

        internal void InitManagement(bool save, string check, bool testProfile, string feed, string local)
        {
            isolated = check != null || testProfile || Application.isEditor;
            TemporaryFolder = Path.Combine(check ?? Path.GetDirectoryName(Application.dataPath), "Temp Files", AppIdentity.ShortName);
            Installation = save ? PlayerPrefs.GetString("Installation") : "";
            if (!Guid.TryParseExact(Installation, "N", out _))
            {
                Installation = Guid.NewGuid().ToString("N");
                if (save) PlayerPrefs.SetString("Installation", Installation);
            }
            InitNetwork(save, feed, local);
        }

        string Message(string key, string fallback) => Strings.Get("Notice", key, fallback);

        void ShowLocalHelp() => Inform(Message("Help", "Tab 显示或隐藏控件，M 切换静音，Ctrl + E 编辑画面。"));

        void Inform(string detail, Prompt prompt = Prompt.Info)
        {
            ManagementPrompt = prompt;
            ManagementMessage = detail;
            noticeTime = Time.unscaledTime;
        }

        internal void CloseManagement()
        {
            request?.Cancel();
            request = null;
            transfer = null;
            ManagementPrompt = Prompt.None;
            ManagementMessage = null;
            download = null;
            proxyText = ProxyAddress;
            feedText = customFeed;
        }

        void DrawManagementNotice()
        {
            bool? result;
            var e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                result = false;
                GUIUtility.hotControl = GUIUtility.keyboardControl = 0;
                e.Use();
            }
            else
            {
                bool offer = ManagementPrompt == Prompt.Download;
                string title = offer ? Message("ReleaseTitle", "检测到新版本！") : null;
                string ok = offer && download?.Sha256 != null
                    ? ShortcutLabel("下载并重启", "下載並重啟", "Install & restart", "更新して再起動")
                    : offer ? Message("Download", "前往下载")
                    : ManagementPrompt == Prompt.Busy ? Message("Cancel", "取消") : null;
                result = DrawNoticeDialog(Time.unscaledTime - noticeTime, DownloadProgress() ?? ManagementMessage, title, ok,
                    ManagementPrompt is Prompt.Disable or Prompt.Clear or Prompt.Download);
            }
            if (!result.HasValue) return;
            var previous = ManagementPrompt;
            var link = download;
            CloseManagement();
            if (!result.Value) return;
            if (previous == Prompt.Disable) EnableNetwork(false);
            if (previous == Prompt.Download && NetworkEnabled && link != null)
            {
                if (link.Sha256 == null) OpenLink(link.Download.AbsoluteUri);
                else InstallApplication(link);
            }
            if (previous == Prompt.Clear) CleanTemporary();
        }

        void OpenLink(string link)
        {
            if (isolated) OpenedLink = link;
            else Application.OpenURL(link);
        }

        void OpenPlayerLog(bool folder)
        {
            string path = Application.consoleLogPath;
            try
            {
                if (string.IsNullOrWhiteSpace(path) || path == "-") throw new FileNotFoundException();
                path = Path.GetFullPath(path);
                if (folder) path = Path.GetDirectoryName(path);
                if (!(folder ? Directory.Exists(path) : File.Exists(path))) throw new FileNotFoundException();
                // Always read the log as text, even when -logFile changes the extension.
                string app = folder ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")
                    : Path.Combine(Environment.SystemDirectory, "notepad.exe");
                if (!Path.IsPathFullyQualified(app) || !File.Exists(app)) throw new FileNotFoundException(app);
                if (isolated) { OpenedLink = path; return; }
                using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(app, "\"" + path + "\"")
                    { UseShellExecute = false });
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Open player log: " + ex.Message);
                Inform((folder ? ShortcutLabel("无法打开日志目录","無法開啟記錄目錄","Cannot open the log folder.","ログフォルダーを開けません。")
                    : ShortcutLabel("无法打开运行日志","無法開啟執行記錄","Cannot open the player log.","実行ログを開けません。")) + "\n" + path);
            }
        }

        // Only this product's flat scratch directory is eligible. Never recurse into a library or a junction.
        void CleanTemporary()
        {
            int removed = 0;
            bool incomplete = false;
            try
            {
                var folder = new DirectoryInfo(TemporaryFolder);
                if (folder.Exists)
                {
                    for (var part = folder; part != null; part = part.Parent)
                        if ((part.Attributes & FileAttributes.ReparsePoint) != 0) throw new IOException();
                    foreach (var file in folder.EnumerateFiles("*.tmp"))
                    {
                        if (!file.Extension.Equals(".tmp", StringComparison.OrdinalIgnoreCase) ||
                            !Guid.TryParseExact(Path.GetFileNameWithoutExtension(file.Name), "N", out _) ||
                            (file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        try
                        {
                            file.Delete();
                            removed++;
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { incomplete = true; }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { incomplete = true; }
            Inform(incomplete
                ? ShortcutLabel("部分临时文件无法清理", "部分暫存檔無法清理",
                    "Some temporary files could not be removed.", "一部の一時ファイルを削除できませんでした。")
                : string.Format(ShortcutLabel("已清理 {0} 个临时文件", "已清理 {0} 個暫存檔",
                    "Removed {0} temporary files.", "一時ファイルを {0} 件削除しました"), removed));
        }
    }
}
