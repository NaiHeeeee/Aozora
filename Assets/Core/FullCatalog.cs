// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck
{
    // Version 2 separates reusable objects from their users. The installed library stays at format 1.
    internal static class FullCatalog
    {
        internal static readonly string[] Groups = { "portraits", "covers", "schools" };

        internal static IEnumerable<ResourceItem> Describe(Library library, JObject assets, CancellationToken cancel = default)
        {
            foreach (var scene in library.Scenes)
            {
                cancel.ThrowIfCancellationRequested();
                yield return ResourceItem.Describe(library, scene, assets);
            }
            foreach (var track in library.Current.Document("music.json")["tracks"])
            {
                cancel.ThrowIfCancellationRequested();
                yield return Track(track, assets);
            }
            foreach (string group in Groups)
                yield return new ResourceItem(new JObject
                {
                    ["key"] = "Artwork/" + group, ["name"] = group, ["assetIds"] = library.Current.Artwork[group]
                }, assets);
        }

        internal static ResourceItem Track(JToken track, JObject assets) => new(new JObject
        {
            ["key"] = "Music/" + Text(track["id"], "track.id"), ["name"] = track["title"],
            ["track"] = track, ["assetIds"] = new JArray(track["asset"])
        }, assets);

        internal static IEnumerable<ResourceItem> Read(JObject body)
        {
            var assets = body["assets"] as JObject;
            Require(assets != null && body["music"] is JArray && body["artwork"] is JArray &&
                body["scenes"] is JArray, "缺少全库清单。");
            var remaining = new HashSet<string>(StringComparer.Ordinal);
            var bundles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var identities = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var field in assets.Properties())
            {
                var obj = new ObjectRef(field.Name, field.Value as JObject);
                Require(Regex.IsMatch(obj.Id, @"\A[a-z0-9][a-z0-9_.-]{0,159}\z"), "无效对象标识 " + obj.Id);
                if (obj.UnityId != null)
                {
                    Require(!bundles.TryGetValue(obj.UnityId, out var other) || other == obj.Sha, "图集标识冲突。");
                    Require(!identities.TryGetValue(obj.Sha, out var id) || id == obj.UnityId, "资源包内容标识冲突。");
                    bundles[obj.UnityId] = obj.Sha;
                    identities[obj.Sha] = obj.UnityId;
                }
                remaining.Add(obj.Id);
            }
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (string table in new[] { "music", "artwork", "scenes" })
                foreach (var row in body[table])
                {
                    var item = new ResourceItem(row as JObject, assets);
                    Require(keys.Add(item.Key) && (item.IsScene ? table == "scenes" :
                        item.Kind == ResourceKind.Music ? table == "music" : table == "artwork"), "资源重复或分类错误 " + item.Key);
                    Require(item.MusicKey == null || keys.Contains(item.MusicKey), "缺少依赖曲目 " + item.Key);
                    foreach (var obj in item.Assets.Properties()) remaining.Remove(obj.Name);
                    yield return item;
                }
            Require(remaining.Count == 0 && Groups.All(g => keys.Contains("Artwork/" + g)), "未引用的对象或缺少图集分组。");
        }
    }

    public sealed partial class ResourceUpdate
    {
        readonly Dictionary<string, ResourceItem> installedItems = new(StringComparer.Ordinal);

        // A shared ID or Unity bundle can only change when all of its existing users agree.
        void CheckFullConflicts(CancellationToken cancel)
        {
            var offered = items.ToDictionary(i => i.Key, StringComparer.Ordinal);
            var users = installedItems.Values.SelectMany(i => i.Assets.Properties().Select(a => (id: a.Name, i.Key)))
                .ToLookup(x => x.id, x => x.Key, StringComparer.Ordinal);
            var catalog = library?.Current;
            var byCab = catalog?.Objects.Values.Where(a => a.UnityId != null)
                .ToLookup(a => a.UnityId, StringComparer.OrdinalIgnoreCase);
            foreach (var item in items.Where(i => i.Available))
            {
                cancel.ThrowIfCancellationRequested();
                var needs = required[item] = new HashSet<string>(StringComparer.Ordinal);
                if (item.MusicKey != null && offered.ContainsKey(item.MusicKey)) needs.Add(item.MusicKey);
                if (catalog == null) continue;
                foreach (var asset in item.Assets.Properties())
                {
                    var obj = new ObjectRef(asset.Name, (JObject)asset.Value);
                    if (catalog.Objects.TryGetValue(obj.Id, out var before) &&
                        (before.Sha != obj.Sha || before.Kind != obj.Kind || before.UnityId != obj.UnityId))
                        Retire(before.Id);
                    if (obj.UnityId == null) continue;
                    if (catalog.BundleIds.TryGetValue(obj.Sha, out string cab) && cab != obj.UnityId)
                        item.Problem = "同一文件对应多个资源包标识。";
                    foreach (var old in byCab[obj.UnityId])
                        if (old.Sha != obj.Sha) Retire(old.Id);
                }
                void Retire(string id)
                {
                    if (!retired.TryGetValue(item, out var ids)) retired[item] = ids = new();
                    if (!ids.Add(id)) return;
                    if (!users.Contains(id)) item.Problem = "已保留自定义资源 " + id;
                    foreach (string key in users[id]) if (key != item.Key) needs.Add(key);
                }
            }
            foreach (var pair in Conflicts(items.Where(i => i.Available))) offered[pair.Key].Problem = pair.Value;
        }

        public IReadOnlyList<ResourceItem> ChangesFor(string sceneKey)
        {
            if (sceneKey == null) return items;
            var music = CatalogItems.FirstOrDefault(i => i.Key == sceneKey)?.MusicKey;
            return ExpandSelection(items.Where(i => i.Key == sceneKey || i.Key == music));
        }

        public IReadOnlyList<ResourceItem> ExpandSelection(IEnumerable<ResourceItem> selection)
        {
            var chosen = selection.Distinct().ToList();
            if (!FullLibrary) return chosen;
            var available = items.Where(i => i.Available).ToDictionary(i => i.Key, StringComparer.Ordinal);
            var keys = new HashSet<string>(chosen.Select(i => i.Key), StringComparer.Ordinal);
            for (int i = 0; i < chosen.Count; i++)
                if (required.TryGetValue(chosen[i], out var needs))
                    foreach (string key in needs)
                        if (keys.Add(key) && available.TryGetValue(key, out var item)) chosen.Add(item);
            return chosen;
        }
    }
}
