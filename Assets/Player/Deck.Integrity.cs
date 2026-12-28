// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        internal static Rect AssetVerify => new Rect(AssetBox.xMax - 208, AssetBox.y + 252, 164, 38);
        internal bool CheckingLibrary => checking != null;
        internal LibraryCheck.Progress CheckProgress => checking?.Meter.Current;
        internal LibraryCheck LastLibraryCheck { get; private set; }
        IntegrityJob checking;

        // The worker owns its counters. A cancelled library cannot update the next report.
        sealed class IntegrityJob
        {
            internal readonly Library Owner;
            internal readonly CancellationTokenSource Cancel = new();
            internal readonly Task<LibraryCheck> Work;
            internal readonly ReadMeter Meter = new();

            internal IntegrityJob(Library library)
            {
                Owner = library;
                string root = library.Root;
                var token = Cancel.Token;
                Work = Task.Run(() => LibraryCheck.Run(root, token, report: Meter.Report), token);
            }
        }

        void StopIntegrity()
        {
            var job = checking;
            checking = null;
            if (job == null) return;
            job.Cancel.Cancel();
            _ = job.Work.ContinueWith(t => { _ = t.Exception; job.Cancel.Dispose(); },
                CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        void CancelIntegrity()
        {
            StopIntegrity();
            AssetMessage = ShortcutLabel("已取消校验。", "已取消驗證。", "Verification cancelled.", "検証を中止しました。");
        }

        void PollIntegrity(Library library)
        {
            var job = checking;
            if (job == null) return;
            if (job.Owner != library) { StopIntegrity(); return; }
            if (!job.Work.IsCompleted) return;
            checking = null;
            try { LastLibraryCheck = job.Work.GetAwaiter().GetResult(); }
            catch (Exception error) { AssetMessage = LoadError(error); }
            finally { job.Cancel.Dispose(); }
        }

        void DrawIntegrity(Library library)
        {
            var box = AssetBox;
            var area = new Rect(box.x + 24, box.y + 238, box.width - 48, box.height - 322);
            Paint(Grow(area, 1), Rule, 15);
            Paint(area, Color.white, 14);
            if (library != null && !Refreshing && Chip(AssetVerify,
                CheckingLibrary ? ShortcutLabel("取消校验", "取消驗證", "Cancel check", "検証を中止")
                    : ShortcutLabel("校验全库", "驗證整個資源庫", "Verify library", "全体を検証"),
                CheckingLibrary ? UiIcon.Close : UiIcon.Shield, primary: !CheckingLibrary))
            {
                if (CheckingLibrary) CancelIntegrity();
                else
                {
                    LastLibraryCheck = null;
                    AssetMessage = null;
                    checking = new IntegrityJob(library);
                }
            }

            var result = LastLibraryCheck;
            var job = checking;
            bool empty = library == null || library.Scenes.Count == 0;
            bool failed = result != null && !result.Passed;
            string heading, advice, detail = AssetMessage;
            var meter = job?.Meter ?? refreshMeter;
            if (meter?.Sample(Time.realtimeSinceStartupAsDouble) is { } status)
            {
                UiArt.Draw(Center(area.x + 35, area.y + 33, 32), UiIcon.Shield);
                Type(new Rect(area.x + 60, area.y + 14, area.width - 265, 38), ReadTitleFor(status.Phase), 18, InkBlue, true);
                DrawReadout(new Rect(area.x + 20, area.y + 54, area.width - 40, area.height - 54), meter, status);
                return;
            }
            if (job != null || Refreshing)
            {
                heading = Refreshing ? ShortcutLabel("刷新资源库", "重新整理資源庫", "Refreshing library", "ライブラリを更新中")
                    : ShortcutLabel("正在读取资源索引", "正在讀取資源索引", "Reading library index", "索引を読み込み中");
                advice = "library.json   ·   index.json   ·   assets.json";
                detail = null;
            }
            else if (result?.Passed == true)
            {
                ReadBar(new Rect(area.x + 20, area.y + 91, area.width - 40, 9), 1);
                heading = ShortcutLabel("资源完整", "資源完整", "Verification passed", "検証完了") + "    100%    " + result.Revision;
                advice = string.Format(ShortcutLabel("已核对 {0} 个场景和 {1} 个独立文件。", "已核對 {0} 個場景和 {1} 個獨立檔案。",
                    "Verified {0} scenes and {1} unique files.", "シーン {0} 件と重複を除くファイル {1} 件を検証しました。"), result.SceneCount, result.ObjectCount);
                if (result.Revision != library?.RevisionId)
                    detail = ShortcutLabel("磁盘修订已更新。请刷新以应用到场景库。", "磁碟修訂已更新。請重新整理以套用至場景庫。",
                        "The disk revision differs. Refresh the library to apply it.", "ディスクの版が異なります。更新すると反映されます。");
            }
            else if (failed)
            {
                (heading, advice) = RepairHint(result.Issue);
                detail = result.Detail;
            }
            else if (empty)
            {
                heading = ShortcutLabel("没有可用场景", "沒有可用場景", "No scenes available", "利用できるシーンがありません");
                advice = ShortcutLabel("打开包含 library.json 的本地资源库，或恢复备份后刷新。", "開啟含 library.json 的本機資源庫，或還原備份後重新整理。",
                    "Open a local library containing library.json or restore a backup and refresh.", "library.json を含むライブラリを開くか、バックアップから復元して更新してください。");
            }
            else
            {
                heading = ShortcutLabel("资源完整性", "資源完整性", "Library integrity", "リソースの整合性");
                advice = !ScenePlayback.Available ? PlaybackHint : ShortcutLabel("检查当前修订的场景、语音、音乐和图像。校验仅读取文件，不会自动修复或删除。", "檢查目前修訂的場景、語音、音樂與圖片。驗證只會讀取檔案，不會自動修復或刪除。",
                    "Check scenes, voices, music and images in the active revision. No files will be changed or removed.", "現行版のシーン、音声、楽曲、画像を確認します。ファイルの変更や削除は行いません。");
            }
            var statusIcon = job != null || Refreshing ? UiIcon.Refresh : failed ? UiIcon.Warning :
                result?.Passed == true ? UiIcon.Check : empty ? UiIcon.Folder : UiIcon.Shield;
            UiArt.Draw(Center(area.x + 35, area.y + 33, 32), statusIcon);
            Type(new Rect(area.x + 60, area.y + 14, area.width - 265, 38), heading, 18, failed ? Rose : InkBlue, true);
            AssetHint(new Rect(area.x + 20, area.y + 56, area.width - 40, 44), advice);
            Details(new Rect(area.x + 20, area.y + 108, area.width - 40, area.height - 122), detail, failed ? Rose : InkBlue);
        }

        (string, string) RepairHint(LibraryIssue issue) => issue switch
        {
            LibraryIssue.EntryOrIndex => (
                ShortcutLabel("入口或索引不可用", "入口或索引無法使用", "Library entry or index unavailable", "入口または索引が無効です"),
                ShortcutLabel("先检查 library.json。仅当索引损坏且清单与修订凭据一致时，才用离线工具 reindex。\n清单不符请停止重建，恢复完整备份或回退到已校验的修订。",
                    "先檢查 library.json。僅在索引損壞且清單與修訂憑據相符時，才用離線工具 reindex。\n清單不符請停止重建，還原完整備份或回復已驗證的修訂。",
                    "Check library.json. Use reindex only for a damaged index if the manifests match the receipt.\nIf they differ, stop rebuilding. Restore a backup or roll back to a verified revision.",
                    "library.json を確認し、マニフェストと記録が一致して索引が破損している場合に限り reindex を使用します。\n不一致なら再構築を中止し、バックアップまたは検証済みの版に戻してください。")),
            LibraryIssue.Contents => (
                ShortcutLabel("清单或资源引用异常", "清單或資源引用異常", "Invalid manifest or reference", "マニフェストまたは参照に問題があります"),
                ShortcutLabel("检查下方场景或清单。内容不符时请停止重建索引。\n从完整备份恢复，或回退到已校验的修订。",
                    "檢查下方場景或清單。內容不符時請停止重建索引。\n從完整備份還原，或回復已驗證的修訂。",
                    "Check the scene or manifest below. Stop rebuilding the index if the contents differ.\nRestore a complete backup or roll back to a verified revision.",
                    "以下のシーンまたは一覧を確認してください。内容が異なる場合は索引の再構築を中止し、\n完全なバックアップまたは検証済みの版に戻してください。")),
            LibraryIssue.Object => (
                ShortcutLabel("文件缺失或内容不符", "檔案遺失或內容不符", "Missing or damaged file", "ファイルが不足または破損しています"),
                ShortcutLabel("从完整备份恢复下方文件，再次校验。没有可用备份时，可回退到已校验的修订。",
                    "從完整備份還原下方檔案，再次驗證。沒有可用備份時，可回復已驗證的修訂。",
                    "Restore the file below from a complete backup, then verify again.\nIf no backup is available, roll back to a verified revision.",
                    "下記のファイルをバックアップから復元して再検証してください。\nバックアップがない場合は検証済みの版に戻してください。")),
            LibraryIssue.Access => (
                ShortcutLabel("无法读取资源", "無法讀取資源", "Cannot read library files", "ファイルを読み取れません"),
                ShortcutLabel("检查磁盘连接、文件占用和读取权限后重试。", "檢查磁碟連線、檔案占用與讀取權限後重試。",
                    "Check the drive connection, file locks and read permissions, then try again.", "ドライブ接続、ファイルの使用状況、読み取り権限を確認し、再試行してください。")),
            _ => (
                ShortcutLabel("校验期间入口有变化", "驗證期間入口有變更", "Library entry changed", "検証中に入口が変更されました"),
                ShortcutLabel("请等资源更新完成后刷新，再重新校验。", "請等資源更新完成後重新整理，再重新驗證。",
                    "Wait for the update to finish, refresh the library and verify again.", "更新が完了したらライブラリを更新して再度検証してください。"))
        };
    }
}
