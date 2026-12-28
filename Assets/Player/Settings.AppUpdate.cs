// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        sealed class Transfer
        {
            internal long Received;
            internal long Size;
        }
        Transfer transfer;

        string DownloadProgress()
        {
            if (transfer == null || ManagementPrompt != Prompt.Busy || request == null) return null;
            long count = Interlocked.Read(ref transfer.Received);
            if (count == transfer.Size)
                return ShortcutLabel("正在校验程序包并准备安装…", "正在驗證程式包並準備安裝…",
                    "Verifying the package and preparing installation…", "パッケージを検証し、更新を準備しています…");
            return ShortcutLabel("正在下载程序更新", "正在下載程式更新", "Downloading update", "更新をダウンロード中")
                + $"    {count * 100 / transfer.Size}%\n{SizeText(count)} / {SizeText(transfer.Size)}";
        }

        async void InstallApplication(AppRelease release)
        {
            var runtime = Directory.GetParent(Application.dataPath);
            string helper = Path.Combine(runtime.FullName, "AozoraUpdate.exe");
            if (isolated || runtime.Name != "Runtime" || runtime.Parent?.Name != "Resources" ||
                !File.Exists(helper) || !File.Exists(Path.Combine(runtime.FullName, "Aozora.version")))
            {
                Inform(ShortcutLabel("请从完整的 Windows 程序包启动后更新。", "請從完整的 Windows 程式包啟動後更新。",
                    "Start the complete Windows package to install updates.", "Windows 版の完全なパッケージから起動してください。"));
                return;
            }
            string stage = Path.Combine(runtime.Parent.Parent.FullName, ".aozora-update-" + Guid.NewGuid().ToString("N"));
            string package = Path.Combine(stage, "package.zip");
            string copy = Path.Combine(stage, "AozoraUpdate.exe");
            using var pending = request = new CancellationTokenSource();
            var token = pending.Token;
            string proxy = ProxyAddress;
            var job = transfer = new Transfer { Size = release.Size };
            Inform("", Prompt.Busy);
            Process worker = null;
            bool committed = false;
            try
            {
                Directory.CreateDirectory(stage);
                await Task.Run(() => AppDownload.Fetch(release, package, proxy, token,
                    n => Interlocked.Exchange(ref job.Received, n)), token);
                token.ThrowIfCancellationRequested();
                File.Copy(helper, copy);
                using var self = Process.GetCurrentProcess();
                worker = Process.Start(new ProcessStartInfo(copy,
                    $"{self.Id} {release.Sha256} {release.Version} {Edition}") {
                    UseShellExecute = false, WorkingDirectory = stage, CreateNoWindow = true
                });
                var timer = Stopwatch.StartNew();
                while (!File.Exists(Path.Combine(stage, "ready")))
                {
                    if (worker == null || worker.HasExited || timer.Elapsed.TotalSeconds > 90)
                        throw new InvalidDataException("Update helper did not prepare the package.");
                    await Task.Delay(100, token);
                }
                token.ThrowIfCancellationRequested();
                if (!NetworkEnabled || request != pending) return;
                File.WriteAllText(Path.Combine(stage, "commit"), "");
                committed = true;
                Application.Quit();
            }
            catch (Exception ex)
            {
                if (request == pending)
                {
                    UnityEngine.Debug.LogWarning("Application update: " + ex.GetType().Name);
                    Inform(ex is InvalidDataException
                        ? ShortcutLabel("程序包校验失败，已保留当前版本。", "程式包驗證失敗，已保留目前版本。",
                            "Package verification failed. The current version is unchanged.", "検証に失敗しました。現在のバージョンを保持します。")
                        : ShortcutLabel("更新未完成，请检查网络、磁盘空间和目录写入权限。", "更新未完成，請檢查網路、磁碟空間和目錄寫入權限。",
                            "Check the network, free space and folder permissions.", "通信、空き容量、フォルダーへの書き込み権限を確認してください。"));
                }
            }
            finally
            {
                if (request == pending) request = null;
                if (transfer == job) transfer = null;
                if (!committed && Directory.Exists(stage))
                {
                    try
                    {
                        File.WriteAllText(Path.Combine(stage, "cancel"), "");
                        if ((worker == null || worker.HasExited || await Task.Run(() => worker.WaitForExit(15000))) &&
                            !Directory.Exists(Path.Combine(stage, "previous")) &&
                            (File.GetAttributes(stage) & FileAttributes.ReparsePoint) == 0)
                            Directory.Delete(stage, true);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
                worker?.Dispose();
            }
        }
    }
}
