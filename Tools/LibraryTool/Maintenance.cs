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
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools
{
    // Daily operations use the native catalogs only.
    internal sealed class Maintenance
    {
        readonly Library library;
        readonly Catalog active;
        readonly string root;

        internal Maintenance(string path)
        {
            library = Library.Open(path, allowEmpty: true);
            root = library.Root;
            active = library.Current;
        }

        SortedDictionary<string, byte[]> ReadCatalog()
        {
            var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var (name, sha) in active.Files)
            {
                byte[] bytes = File.ReadAllBytes(Under(active.Directory, name));
                Require(Hash(bytes) == sha, "清单已变化 " + name);
                files.Add(name, bytes);
            }
            return files;
        }

        internal void Draft(string path)
        {
            string target = Local(path);
            SourceInventory.Separate(root, target);
            SourceInventory.Fresh(target);
            foreach (var (name, bytes) in ReadCatalog()) Store.Create(target, name, bytes);
            Store.Create(target, "base.json", Store.Bytes(Store.Entry(active.Revision, active.IndexHash)));
            Console.WriteLine($"Draft {active.Revision} files={active.Files.Count}");
        }

        internal void Publish(string path, string revision)
        {
            var draft = Local(path);
            SourceInventory.Separate(root, draft);
            Require(JToken.DeepEquals(Json(Under(draft, "base.json")), Store.Entry(active.Revision, active.IndexHash)),
                "草稿来源已过期，请从当前版本重新生成。");
            var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var file in SourceInventory.Walk(draft))
            {
                string name = Path.GetRelativePath(draft, file).Replace('\\', '/');
                if (name == "base.json") continue;
                Require(name != "index.json" && name.EndsWith(".json", StringComparison.Ordinal), "禁止在草稿中加入 " + name);
                var bytes = File.ReadAllBytes(file);
                var document = Json(file, Hash(bytes));
                if (name == "assets.json" && Hash(bytes) != active.Files[name]) CheckAssets(document, root);
                files.Add(name, bytes);
            }
            foreach (string name in active.Files.Keys) Require(files.ContainsKey(name), "草稿遗漏清单 " + name);
            DraftChecks.Validate(active, files);
            Store.Publish(root, revision, files, active);
        }

        void CheckAssets(JObject assets, string source)
        {
            var bundles = new Dictionary<string, string>(StringComparer.Ordinal);
            var knownAudio = active.Objects.Values.Where(a => a.Kind == "audio").Select(a => a.Sha).ToHashSet();
            foreach (var pair in assets.Properties())
            {
                var item = new ObjectRef(pair.Name, pair.Value as JObject);
                if (item.Kind == "audio" && knownAudio.Add(item.Sha))
                    AudioCheck.Decode(item.Resolve(source, true));
                if (item.UnityId == null) continue;
                Require(!active.BundleIds.TryGetValue(item.Sha, out var original) || original == item.UnityId,
                    "已有资源包的 Unity 标识不能改变 " + item.Id);
                Require(!bundles.TryGetValue(item.UnityId, out var sha) || sha == item.Sha,
                    "资源包标识冲突 " + item.Id + " " + item.UnityId);
                bundles[item.UnityId] = item.Sha;
            }
        }

        internal void ReplaceVoice(string revision, string id, string path)
        {
            NativeFiles.Version(revision);
            var old = active.Asset(id, "audio");
            Require(active.Music.Values.All(t => t.Audio.Id != id) &&
                library.Scenes.SelectMany(library.SceneAssets).Where(a => a.Id == id).Take(2).Count() == 1,
                "请选择仅被一个配音片段引用的独立标识 " + id);
            string from = Local(path);
            using var input = File.OpenRead(from);
            AudioCheck.Decode(from);
            string hash = Hash(input);
            Require(hash != old.Sha, "音频内容未变化。");
            var files = ReadCatalog();
            var assets = active.Document("assets.json");
            assets[id]["sha256"] = hash;
            assets[id]["bytes"] = input.Length;
            files["assets.json"] = Store.Bytes(assets);
            Store.Object(root, from, ObjectName("audio", hash), hash);
            Store.Publish(root, revision, files, active);
            Console.WriteLine($"{id} {old.Sha} -> {hash}");
        }

        internal void Import(string revision, string path)
        {
            NativeFiles.Version(revision);
            string from = Local(path);
            var donor = Library.OpenSelection(from, out var scene);
            var other = donor.Current;
            SourceInventory.Separate(root, other.Root);
            Require(string.Equals(Path.GetFileName(from), "scene.json", StringComparison.OrdinalIgnoreCase),
                "请选择来源原生库当前修订中的 scene.json。");
            Require(library.Find(scene.Key) == null, "目标库已有场景 " + scene.Key);
            donor.VerifyScene(scene, default);
            var files = ReadCatalog();
            var assets = active.Document("assets.json");
            var source = other.Document("assets.json");
            var copies = new Dictionary<string, ObjectRef>(StringComparer.Ordinal);
            void Include(ObjectRef asset)
            {
                if (assets[asset.Id] != null)
                    Require(JToken.DeepEquals(assets[asset.Id], source[asset.Id]), "同名资源内容冲突 " + asset.Id);
                else assets[asset.Id] = source[asset.Id];
                copies.TryAdd(asset.Relative, asset);
            }
            foreach (var asset in donor.SceneAssets(scene)) Include(asset);
            var music = donor.Music(scene);
            if (music != null)
            {
                var row = other.Document("music.json")["tracks"].Single(t => Number(t["id"], "music") == music.Id);
                var table = active.Document("music.json");
                var tracks = (JArray)table["tracks"];
                var existing = tracks.SingleOrDefault(t => Number(t["id"], "music") == music.Id);
                if (existing == null)
                {
                    tracks.Add(row);
                    files["music.json"] = Store.Bytes(table);
                }
                else Require(JToken.DeepEquals(existing, row), "同名曲目冲突 " + music.Id);
            }
            if (!scene.Scenario)
            {
                var art = active.Artwork;
                var merged = (JObject)art.DeepClone();
                foreach (string role in new[] { "covers", "portraits", "schools" })
                {
                    var group = (JArray)merged[role];
                    foreach (string id in Library.References(other.Artwork, role))
                    {
                        Include(other.Asset(id, "bundle"));
                        if (!group.Values<string>().Contains(id)) group.Add(id);
                    }
                }
                if (!JToken.DeepEquals(art, merged)) files["artwork.json"] = Store.Bytes(merged);
            }
            if (assets.Count != active.Objects.Count)
            {
                CheckAssets(assets, other.Root);
                files["assets.json"] = Store.Bytes(assets);
            }
            foreach (var (name, digest) in other.Files.Where(p => p.Key.StartsWith(scene.Prefix, StringComparison.Ordinal)))
            {
                var bytes = File.ReadAllBytes(Under(other.Directory, name));
                Require(Hash(bytes) == digest, "导入清单已变化 " + name);
                files.Add(name, bytes);
            }
            int added = 0;
            foreach (var asset in copies.Values)
            {
                if (!File.Exists(Under(root, asset.Relative))) added++;
                Store.Object(root, Under(other.Root, asset.Relative), asset.Relative, asset.Sha);
            }
            Store.Publish(root, revision, files, active);
            Console.WriteLine($"Imported {scene.Key} objects={copies.Count} new={added}");
        }

        internal void Find(string key)
        {
            if (library.Find(key) is SceneInfo scene)
            {
                Console.WriteLine(scene.Key + "\t" + Under(active.Directory, scene.Prefix + "scene.json"));
                foreach (var obj in library.SceneAssets(scene)) Console.WriteLine($"{obj.Id}\t{obj.Relative}");
                return;
            }
            var items = active.Objects.Values.Where(a => a.Id == key || a.Sha == key || a.Relative == key || a.UnityId == key).ToArray();
            Require(items.Length > 0, "未找到场景或对象 " + key);
            var paths = items.Select(a => a.Relative).ToHashSet();
            var uses = active.Objects.Values.Where(a => paths.Contains(a.Relative))
                .ToDictionary(a => a.Id, _ => new HashSet<string>(StringComparer.Ordinal));
            foreach (var item in library.Scenes)
                foreach (var obj in library.SceneAssets(item))
                    if (uses.TryGetValue(obj.Id, out var group)) group.Add(item.Key);
            foreach (var track in active.Music.Values)
                if (uses.TryGetValue(track.Audio.Id, out var group)) group.Add("music/" + track.Id);
            foreach (string role in new[] { "covers", "portraits", "schools" })
                foreach (var id in Library.References(active.Artwork, role))
                    if (uses.TryGetValue(id, out var group)) group.Add("artwork/" + role);
            foreach (var (id, group) in uses)
                Console.WriteLine($"{id}\t{active.Objects[id].Relative}\t{string.Join(",", group.OrderBy(s => s, StringComparer.Ordinal))}");
        }

        internal void Unused()
        {
            var live = active.Objects.Values.Select(a => a.Relative).ToHashSet();
            var retained = new HashSet<string>(live, StringComparer.Ordinal);
            string history = Under(root, "receipts");
            if (Directory.Exists(history))
                foreach (string file in SourceInventory.Walk(history))
                {
                    var receipt = Json(file);
                    string revision = Text(receipt["revision"], "revision");
                    var saved = new Catalog(root, revision, HashValue(receipt["indexSha256"], "indexSha256"), allowEmpty: true);
                    foreach (var obj in saved.Objects.Values) retained.Add(obj.Relative);
                }
            foreach (string path in SourceInventory.Walk(Under(root, "objects")))
            {
                string name = Path.GetRelativePath(root, path).Replace('\\', '/');
                if (!live.Contains(name)) Console.WriteLine((retained.Contains(name) ? "history" : "unreferenced") + "\t" + name);
            }
        }
    }
}
