// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        sealed class ResourceJob
        {
            internal readonly CancellationTokenSource Cancel = new();
            internal bool Online, Installing;
            internal string Focus;
            internal readonly ReadMeter Meter = new();
            internal Task<ResourceUpdate> Task;
            internal ResourceResult Result;
        }

        Library resourceOwner;
        string resourceRoot, resourceRevision, resourceFeed, resourceKey, resourceError;
        ResourceJob resourceJob;
        ResourceUpdate plan;
        ResourceResult outcome;
        bool offline;
        readonly HashSet<string> marked = new(), automatic = new(), notifications = new();
        readonly ListMotion updateMotion = new();
        Dictionary<string, string> blocked = new();
        ResourceItem[] rows = Array.Empty<ResourceItem>(), ready = Array.Empty<ResourceItem>();
        long transferBytes, requiredSpace;
        float updateScroll;
        internal bool ResourcesOpen { get; private set; }
        internal bool ResourceBusy => resourceJob != null;
        internal string OfflinePath = "";
        internal int ResourceSelection => ready.Length;
        internal long ResourceBytes => transferBytes;
        internal int ResourceNotices => notifications.Count;
        internal int ResourceChecks { get; private set; }
        internal bool HasTestFeed => plan?.TestOnly == true;
        internal ResourceResult ResourceOutcome => outcome;
        internal string ResourceError => resourceError;

        internal void InitResources(Library library, string fallback, string feed, bool allowStartup)
        {
            resourceRoot = fallback;
            resourceFeed = feed?.Trim() ?? AppIdentity.ResourceFeed;
            resourceOwner = library;
            resourceRevision = library?.RevisionId;
            // Only an explicit feed opts into a startup check. The built-in feed is read on demand.
            if (allowStartup && NetworkEnabled && !string.IsNullOrWhiteSpace(feed)) ReadResources();
        }

        string Target => resourceOwner?.Root ?? resourceRoot;

        internal void StopResources()
        {
            var job = resourceJob;
            resourceJob = null;
            if (job == null) return;
            job.Cancel.Cancel();
            _ = job.Task.ContinueWith(t => { _ = t.Exception; job.Cancel.Dispose(); },
                CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        void ForgetResources()
        {
            StopResources();
            notifications.Clear();
            resourceError = resourceKey = null;
            plan = null;
            outcome = null;
            ResetSelection();
        }

        internal void OpenResources(string scene = null, bool local = false)
        {
            if (Refreshing || CheckingLibrary || resourceJob?.Installing == true) return;
            GUI.FocusControl(null);
            Typing = false;
            dropdown = 0;
            StopSelectorDrag();
            ResourcesOpen = true;
            resourceKey = scene;
            if (resourceJob != null && !local && resourceJob.Online &&
                (resourceJob.Focus == null || resourceJob.Focus == scene)) return;
            StopResources();
            offline = local;
            resourceError = null;
            outcome = null;
            if (local || !NetworkEnabled)
            {
                plan = null;
                ResetSelection();
            }
            else if (plan != null && plan.Online && !plan.SingleItem) ResetSelection();
            else ReadResources();
        }

        void CloseResources()
        {
            if (resourceJob?.Installing == true) return;
            ResourcesOpen = Typing = false;
            resourceKey = null;
            GUI.FocusControl(null);
            updateMotion.Stop();
        }

        internal void ReadResources()
        {
            if (resourceJob != null) return;
            string source = offline ? OfflinePath.Trim().Trim('"') : resourceFeed;
            if (!offline && !NetworkEnabled) return;
            if (!offline && string.IsNullOrEmpty(source))
            {
                resourceError = ShortcutLabel("未配置更新源，请使用离线导入。", "未設定更新來源，請使用離線匯入。",
                    "No feed configured. Use Import to open a local pack.", "更新元が未設定です。オフラインで取り込んでください。");
                return;
            }
            if (offline ? !Path.IsPathFullyQualified(source) || ReleaseFeed.Https(source, out _) : !ReleaseFeed.Https(source, out _))
            {
                resourceError = offline
                    ? ShortcutLabel("请输入本地更新包的绝对路径。","請輸入本機更新包的絕對路徑。","Enter the full local path.","ローカルの絶対パスを入力してください。")
                    : ShortcutLabel("需要 HTTPS 更新地址。","需要 HTTPS 更新網址。","An HTTPS feed is required.","HTTPS の更新先が必要です。");
                return;
            }
            var job = resourceJob = new ResourceJob { Online = !offline, Focus = resourceKey };
            var cancel = job.Cancel.Token;
            string root = Target, proxy = ProxyAddress, key = resourceKey;
            resourceError = null;
            outcome = null;
            ResourceChecks++;
            job.Task = Task.Run(() => ResourceUpdate.Check(root, source, proxy, cancel, key, job.Meter.Report), cancel);
        }

        void ResetSelection(bool retry = false)
        {
            rows = plan?.ChangesFor(resourceKey).OrderByDescending(x => x.Available).ThenBy(x => x.Kind)
                .ThenByDescending(x => x.IsNew).ToArray() ?? Array.Empty<ResourceItem>();
            updateMotion.Stop();
            updateScroll = 0;
            if (retry && plan.FullLibrary)
                marked.IntersectWith(rows.Where(i => i.Available).Select(i => i.Key));
            else
            {
                marked.Clear();
                foreach (var item in rows)
                    if (item.Available && (!retry || outcome.Failed.ContainsKey(item.Key))) marked.Add(item.Key);
            }
            CountSelection();
        }

        void CountSelection()
        {
            var chosen = plan?.ExpandSelection(rows.Where(i => i.Available && marked.Contains(i.Key)))
                ?? Array.Empty<ResourceItem>();
            blocked = plan?.Conflicts(chosen) ?? new Dictionary<string,string>();
            ready = chosen.Where(i => !blocked.ContainsKey(i.Key)).ToArray();
            automatic.Clear();
            foreach (var item in ready)
                if (!marked.Contains(item.Key)) automatic.Add(item.Key);
            transferBytes = plan?.Bytes(ready) ?? 0;
            requiredSpace = plan?.RequiredSpace(ready) ?? 0;
        }

        void InstallResources()
        {
            if (ready.Length == 0 || ResourceBusy || Refreshing || plan.Online && !NetworkEnabled) return;
            var job = resourceJob = new ResourceJob { Online = plan.Online, Installing = true };
            var cancel = job.Cancel.Token;
            var source = plan;
            var chosen = ready;
            resourceError = null;
            outcome = null;
            job.Task = Task.Run(() =>
            {
                job.Result = source.Apply(chosen, cancel, report: job.Meter.Report);
                return source.Recheck(CancellationToken.None, job.Meter.Report);
            }, cancel);
        }

        internal void PollResources(Library library)
        {
            if (resourceOwner != library || !Refreshing && library?.RevisionId != resourceRevision)
            {
                ForgetResources();
                resourceOwner = library;
                resourceRevision = library?.RevisionId;
                ResourcesOpen = false;
            }
            var job = resourceJob;
            if (job == null || !job.Task.IsCompleted) return;
            resourceJob = null;
            try
            {
                plan = job.Task.GetAwaiter().GetResult();
                outcome = job.Result;
                if (outcome != null)
                    foreach (var failure in outcome.Failed)
                        Debug.LogWarning("Resource update " + failure.Key + ": " + failure.Value);
                if (plan.Online && !plan.SingleItem) notifications.Clear();
                if (resourceKey != null) notifications.Remove(resourceKey);
                foreach (var row in plan.Items)
                    if (row.Available && row.IsScene) notifications.Add(row.Key);
                ResetSelection(outcome?.Failed.Count > 0);
            }
            catch (OperationCanceledException)
            {
                if (job.Online && job.Installing)
                {
                    plan = null;
                    ResetSelection();
                    resourceError = ShortcutLabel("已取消，资源库未切换。再次检查更新后可从已缓存的位置继续下载。",
                        "已取消，資源庫未切換。再次檢查更新後可從已快取的位置繼續下載。",
                        "Cancelled. Library unchanged. Check again to resume from cached data.",
                        "中止しました。ライブラリは変更されていません。更新を再確認すると保存済みのデータから再開できます。");
                }
                else resourceError = ShortcutLabel("已取消，未切换资源库。","已取消，未切換資源庫。","Cancelled. Library unchanged.","中止しました。ライブラリは変更されていません。");
            }
            catch (Exception error)
            {
                Debug.LogWarning("Resource update: " + error.Message);
                resourceError = offline && error is System.IO.FileNotFoundException or System.IO.DirectoryNotFoundException
                    ? ShortcutLabel("找不到 resources.json，请检查导入路径。","找不到 resources.json，請檢查匯入路徑。",
                        "Cannot find resources.json. Check the import path.","resources.json が見つかりません。パスを確認してください。")
                    : error.Message;
            }
            finally { job.Cancel.Dispose(); }
            if (job.Result?.Revision != null)
            {
                outcome = job.Result;
                foreach (var key in outcome.Installed) notifications.Remove(key);
                if (library != null)
                {
                    resourceRevision = outcome.Revision;
                    RefreshIndex(library, true, Reporting);
                }
            }
        }
    }
}
