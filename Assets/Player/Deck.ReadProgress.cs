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
        string ReadTitleFor(ReadPhase phase) => phase switch
        {
            ReadPhase.Scenes => ShortcutLabel("正在检查场景清单", "正在檢查場景清單", "Checking scenes", "シーン一覧を確認中") + "  ·  1 / 2",
            ReadPhase.Files => ShortcutLabel("正在校验文件", "正在驗證檔案", "Verifying files", "ファイルを検証中") + "  ·  2 / 2",
            ReadPhase.Feed => ShortcutLabel("正在读取资源目录", "正在讀取資源目錄", "Reading catalog", "一覧を読み込み中"),
            ReadPhase.Signature => ShortcutLabel("正在验证目录签名", "正在驗證目錄簽章", "Verifying catalog signature", "一覧の署名を検証中"),
            ReadPhase.Inventory => ShortcutLabel("正在读取本地场景", "正在讀取本機場景", "Reading local scenes", "ローカルのシーンを確認中"),
            ReadPhase.Catalog => ShortcutLabel("正在检查资源目录", "正在檢查資源目錄", "Checking catalog entries", "リソース一覧を確認中"),
            ReadPhase.Compare => ShortcutLabel("正在比对资源清单", "正在比對資源清單", "Comparing libraries", "リソースを比較中"),
            ReadPhase.LocalFiles => ShortcutLabel("正在校验本地资源", "正在驗證本機資源", "Verifying local resources", "ローカルファイルを検証中"),
            ReadPhase.Cache => ShortcutLabel("正在校验缓存分包", "正在驗證快取分包", "Checking cached packages", "キャッシュを検証中"),
            ReadPhase.Transfer => resourceJob?.Online == true
                ? ShortcutLabel("正在下载资源包", "正在下載資源包", "Downloading packages", "ダウンロード中")
                : ShortcutLabel("正在导入资源包", "正在匯入資源包", "Importing packages", "読み込み中"),
            ReadPhase.Merge => ShortcutLabel("正在合并资源", "正在合併資源", "Merging resources", "リソースを統合中"),
            _ => ShortcutLabel("正在写入资源清单", "正在寫入資源清單", "Saving library index", "一覧を保存中")
        };

        static string RemainingTime(long? seconds) => seconds is long s
            ? (s >= 3600 ? $"{s / 3600}:" : "") + $"{s / 60 % 60:00}:{s % 60:00}" : "—";

        void ReadBar(Rect bar, double fraction)
        {
            Paint(bar, Rule, 5);
            bar.width *= Mathf.Clamp01((float)fraction);
            if (bar.width > 0) Paint(bar, Accent, 5);
        }

        void DrawReadout(Rect box, ReadMeter meter, LibraryCheck.Progress status)
        {
            long bytes = status.Bytes;
            bool bySize = status.TotalBytes > 0;
            bool byCount = status.Total > 0;
            string count = byCount ? $"{status.Done} / {status.Total}" : "";
            string progress = bySize
                ? (byCount ? count + "    ·    " : "") + SizeText(bytes) + " / " + SizeText(status.TotalBytes)
                : byCount ? count : SizeText(bytes);
            var right = TextAnchor.MiddleRight;
            float x = box.x, y = box.y, w = box.width;
            Type(new Rect(x, y, w * .7f, 30), progress, 16, InkBlue, true);
            if (bySize || byCount)
            {
                double ratio = bySize ? (double)bytes / status.TotalBytes : (double)status.Done / status.Total;
                string basis = bySize ? ShortcutLabel("按容量", "按容量", "By size", "容量別") + "  " : "";
                string percent = $"{Math.Min(100, Math.Floor(ratio * 10000) / 100):0.00}%";
                Type(new Rect(x + w * .7f, y, w * .3f, 30), basis + percent, 19, Accent, true, right);
                ReadBar(new Rect(x, y + 37, w, 9), ratio);
            }

            bool rateBySize = bySize || status.Phase == ReadPhase.Feed;
            string rate = rateBySize
                ? (status.Phase == ReadPhase.Transfer && resourceJob?.Online == true
                    ? ShortcutLabel("下载速度", "下載速度", "Download", "ダウンロード速度")
                    : ShortcutLabel("读取速度", "讀取速度", "Read speed", "読み込み速度"))
                : ShortcutLabel("处理速度", "處理速度", "Check speed", "処理速度");
            string value = !meter.Sampled ? "—" : rateBySize ? SizeText((long)meter.PerSecond) + "/s"
                : $"{meter.PerSecond:0.#} " + ShortcutLabel("项/秒", "項/秒", "items/s", "件/秒");
            string eta = ShortcutLabel("预计剩余", "預計剩餘", "Est. remaining", "残り時間");
            Type(new Rect(x, y + 54, w * .52f, 28), rate + "   " + value, 16, InkBlue, true);
            Type(new Rect(x + w * .52f, y + 54, w * .48f, 28), eta + "   " + RemainingTime(meter.RemainingSeconds), 16, InkBlue, true, right);
            Type(new Rect(x, y + 85, w, 29), status.Current, 14, Subtle);
        }
    }
}
