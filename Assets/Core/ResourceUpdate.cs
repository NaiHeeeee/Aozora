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
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck
{
    public enum ResourceKind { Home, Scenario, Music, Artwork }

    public sealed class ResourceItem
    {
        public string Key { get; }
        public ResourceKind Kind { get; }
        public bool IsScene => Kind == ResourceKind.Home || Kind == ResourceKind.Scenario;
        internal string MusicKey { get; }
        internal string Group => Key.Substring(Key.IndexOf('/') + 1);
        public string Name { get; }
        public bool IsNew { get; internal set; }
        public int AssetCount => Assets.Count;
        public string MusicAuthor => (string)Music?["author"];
        public string[] SubtitleUpdates { get; internal set; } = Array.Empty<string>();
        public int SubtitleCount => Files.Properties().Count(p => p.Name.StartsWith("subtitles/", StringComparison.Ordinal));
        public string Problem { get; internal set; }
        public bool Available => Problem == null;
        public string NameFor(string locale) => (string)Data["names"]?[locale] ?? Name;
        internal readonly string Prefix, Digest;
        internal readonly JObject Data, Files, Assets, Music;
        internal readonly HashSet<string> Hashes = new(StringComparer.Ordinal);
        internal readonly List<ObjectRef> Objects = new();

        internal ResourceItem(JObject row, JObject inventory = null)
        {
            Require(row != null, "资源条目无效。");
            Data = row;
            Key = Text(row["key"], "resource key");
            var match = Regex.Match(Key, @"\A(?:(Home|Scenario|Music)/([1-9][0-9]*)|Artwork/(covers|portraits|schools))\z");
            Require(match.Success && (match.Groups[3].Success || long.TryParse(match.Groups[2].Value, out _)),
                "无效资源编号 " + Key);
            Kind = match.Groups[3].Success ? ResourceKind.Artwork :
                (ResourceKind)Enum.Parse(typeof(ResourceKind), match.Groups[1].Value);
            Name = Text(row["name"], "name");
            Music = row["track"] as JObject;
            Prefix = IsScene ? "scenes/" + Key.ToLowerInvariant() + "/" : null;
            Files = IsScene ? row["files"] as JObject : new JObject();
            Require(!IsScene || Files?["scene.json"] != null, "场景文件列表缺失 " + Key);
            if (inventory == null)
            {
                Assets = row["assets"] as JObject;
                Require(IsScene && Assets != null, "旧版场景条目无效 " + Key);
            }
            else
            {
                Require(row["assetIds"] is JArray && (IsScene || row["files"] == null) &&
                    (Kind == ResourceKind.Music) == (Music != null), "资源条目类型不符 " + Key);
                Assets = new JObject();
                foreach (var token in row["assetIds"])
                {
                    string id = Text(token, "asset id");
                    Require(inventory[id] is JObject && Assets[id] == null, "缺少或重复的对象 " + id);
                    Assets.Add(id, inventory[id]);
                }
                if (IsScene && row["musicId"] != null && row["musicId"].Type != JTokenType.Null)
                    MusicKey = "Music/" + Text(row["musicId"], "musicId");
                if (Kind == ResourceKind.Music)
                    Require(Text(Music["id"], "track.id") == Group && Assets.Count == 1 &&
                        (string)Assets[Text(Music["asset"], "track.asset")]?["kind"] == "audio", "曲目与对象不符 " + Key);
            }
            foreach (var entry in Files.Properties())
            {
                Require(Catalog.SceneFiles.Contains(entry.Name), "非法场景文件 " + entry.Name);
                Hashes.Add(HashValue(entry.Value, entry.Name));
            }
            foreach (var entry in Assets.Properties())
            {
                var asset = new ObjectRef(entry.Name, entry.Value as JObject);
                Objects.Add(asset);
                Require(Kind != ResourceKind.Artwork || asset.Kind == "bundle", "图集类型错误 " + Key);
                Hashes.Add(asset.Sha);
            }
            var contents = new JArray(Files.DeepClone(), Assets.DeepClone(), Music?.DeepClone());
            if (MusicKey != null) contents.Add(MusicKey);
            Digest = Hash(Utf8.GetBytes(contents.ToString(Formatting.None)));
        }

        internal static ResourceItem Describe(Library library, SceneInfo scene, JObject inventory = null)
        {
            var docs = new JObject();
            foreach (var file in Catalog.SceneFiles.OrderBy(f => f, StringComparer.Ordinal))
                if (scene.Owner.Files.TryGetValue(scene.Prefix + file, out string digest)) docs[file] = digest;
            var objects = library.SceneAssets(scene, inventory == null).OrderBy(o => o.Id, StringComparer.Ordinal);
            var result = new JObject { ["key"] = scene.Key, ["name"] = scene.Name, ["names"] = scene.Card["names"], ["files"] = docs };
            var number = (string)library.SceneDocument(scene)["music"];
            if (inventory != null)
            {
                result["assetIds"] = new JArray(objects.Select(o => o.Id));
                if (number != null) result["musicId"] = number;
                return new ResourceItem(result, inventory);
            }
            var assets = new JObject();
            foreach (var obj in objects)
            {
                var data = new JObject { ["kind"] = obj.Kind, ["sha256"] = obj.Sha, ["bytes"] = obj.Bytes };
                if (obj.UnityId != null) data["unityId"] = obj.UnityId;
                assets[obj.Id] = data;
            }
            result["assets"] = assets;
            if (number != null)
                result["track"] = scene.Owner.Document("music.json")["tracks"].Single(t => (string)t["id"] == number);
            return new ResourceItem(result);
        }
    }

    public sealed partial class ResourceUpdate
    {
        public const string PublicKey = "7dUp21Y6R2qh7O5LIi9gnT2d8beEjj1tDPiJpf8sF/TDPuPnWCJbqAHeBrNe0qgMtfn0huIqoxN2T0ARNdWTO6i9VeAxMHYCURoPkOApQFnWFhm/AO0+PYAQvW5BurGFv7rU2Ax82fdzYkI4fA39Dlr85C7bvkANouHqrFuYn0hWWokhZYmbk+KGpC2QohssNfpjsQg5/juMA7xqboLutvJ/iHaJjMv0/PvTrr5NAb15r/eHAcz9C4G5HqXntUZPKzMiGvcQQQzzovQEps2OBmMp8n3sVdmdmdVqo3AdDeHNEOsbGkvNmn39WhQn6myaOfj/PwbbycmeZ5jh9SywDJ7IQ5XTADM1/5OoQFd2ec9whKLBPWrF+1YYWQX6OozxXxJTMu3mJOO/nyRdZ8s08Na3DWd9EnxrrQuSff+CV0K7lD0pznoViSaTgDKOXnGtxNIMCj8oUBfY2GBNwiqhLgEC1eaainxQizR+ObXcrdmRH3D4iIHa8QHpYMrGfoi5";
        internal const int MaxIndex = 32 * 1024 * 1024;
        internal const long PackLimit = 2L * 1024 * 1024 * 1024;
        public long Version { get; }
        public bool TestOnly { get; }
        public bool FullLibrary { get; }
        public bool Online => transport.Online;
        public int CurrentCount { get; private set; }
        public (int Files, long Bytes, double Seconds) LocalCheck { get; }
        public IReadOnlyList<ResourceItem> Items => items;
        public string Root { get; }
        public bool SingleItem { get; }
        readonly List<ResourceItem> items = new();
        readonly ResourceTransport transport;
        readonly JObject catalog;
        readonly string scope;
        readonly bool testing;
        readonly long catalogBytes;
        readonly Library library;
        readonly HashSet<string> local = new(StringComparer.Ordinal);
        readonly HashSet<string> cached = new(StringComparer.Ordinal);
        readonly Dictionary<string, long> prefixes = new(StringComparer.Ordinal);
        readonly Dictionary<string, string> documents = new(StringComparer.Ordinal);
        internal readonly JObject Packs, Parts;
        internal readonly List<ResourceItem> CatalogItems = new();

        internal static JObject Verify(byte[] bytes, string modulus)
        {
            Require(bytes.Length > 0 && bytes.Length <= MaxIndex, "更新目录过大或为空。");
            var envelope = ReadJson(new MemoryStream(bytes), "resources.json");
            var payload = Convert.FromBase64String(Text(envelope["content"], "content"));
            var signature = Convert.FromBase64String(Text(envelope["signature"], "signature"));
            using var rsa = RSA.Create();
            rsa.ImportParameters(new RSAParameters { Modulus = Convert.FromBase64String(modulus), Exponent = new byte[] { 1, 0, 1 } });
            Require(rsa.VerifyData(payload, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1),
                "更新目录签名无效，已停止。");
            return ReadJson(new MemoryStream(payload), "资源目录");
        }

        public static ResourceUpdate Check(string root, string source, string proxy, CancellationToken cancel,
            string sceneKey = null, Action<LibraryCheck.Progress> report = null)
            => Read(root, source, proxy, PublicKey, cancel, sceneKey, false, report);

        internal static ResourceUpdate Read(string root, string source, string proxy, string modulus, CancellationToken cancel,
            string sceneKey = null, bool test = false, Action<LibraryCheck.Progress> report = null)
            => Read(root, new ResourceTransport(source, proxy), modulus, cancel, sceneKey, test, report);

        internal static ResourceUpdate Read(string root, ResourceTransport transport, string modulus, CancellationToken cancel,
            string sceneKey = null, bool test = false, Action<LibraryCheck.Progress> report = null)
        {
            using var data = new MemoryStream();
            LibraryCheck.Progress feed = null;
            transport.CopyTo(null, null, data, MaxIndex, cancel, n => feed?.SetBytes(n),
                length => report?.Invoke(feed = new LibraryCheck.Progress("resources.json", 0, 0, 0, length, ReadPhase.Feed)),
                (attempt, resume) =>
                {
                    if (attempt > 0 && feed == null)
                        report?.Invoke(feed = new LibraryCheck.Progress("resources.json", 0, 0, phase: ReadPhase.Feed));
                    feed?.NetworkState(attempt, resume);
                });
            report?.Invoke(new LibraryCheck.Progress("resources.json", 0, 0, data.Length, phase: ReadPhase.Signature));
            return new ResourceUpdate(root, transport, Verify(data.ToArray(), modulus), cancel, sceneKey, test, report);
        }

        internal ResourceUpdate(string root, ResourceTransport source, JObject body, CancellationToken cancel,
            string sceneKey, bool allowTest, Action<LibraryCheck.Progress> report = null)
        {
            transport = source;
            catalog = body;
            scope = sceneKey;
            testing = allowTest;
            Root = Local(root);
            SingleItem = sceneKey != null;
            var format = body["format"];
            var minimum = body["minimumInstaller"];
            Require(format?.Type == JTokenType.Integer && minimum?.Type == JTokenType.Integer &&
                (int)format is 1 or 2 && (int)minimum == (int)format,
                "资源目录与当前版本的晴窗 Aozora 不兼容。");
            FullLibrary = (int)format == 2;
            Version = (long?)body["version"] ?? 0;
            TestOnly = (bool?)body["testOnly"] == true;
            Packs = body["packs"] as JObject;
            Parts = body["parts"] as JObject;
            Require(Version > 0 && Packs != null && Parts != null && body["scenes"] is JArray, "资源目录字段不完整。");
            foreach (var p in Packs.Properties())
            {
                HashValue(p.Name, "pack");
                long size = (long?)p.Value["bytes"] ?? 0;
                long release = (long?)p.Value["version"] ?? 0;
                Require(size > 0 && size < PackLimit && release >= 1 && release <= Version, "分包长度或版本无效");
            }
            foreach (var p in Parts.Properties())
            {
                HashValue(p.Name, "part");
                string pack = HashValue(p.Value["pack"], "pack");
                long bytes = (long?)p.Value["bytes"] ?? 0, offset = (long?)p.Value["offset"] ?? -1;
                Require(Packs[pack] != null && offset >= 0 && bytes > 0 && bytes <= (long)Packs[pack]["bytes"] - offset,
                    "分包范围不合法。");
            }
            if (TestOnly && !allowTest) return;
            if (File.Exists(Under(Root, "library.json")))
            {
                library = Library.Open(Root, true);
                var previous = Regex.Match(library.RevisionId, @"^update-([0-9]+)-");
                if (previous.Success && long.TryParse(previous.Groups[1].Value, out var installed))
                    Require(Version >= installed, "资源目录版本较旧，已保留本机版本。");
            }
            if (FullLibrary && library != null)
            {
                report?.Invoke(new LibraryCheck.Progress("assets.json", 0, library.Scenes.Count, phase: ReadPhase.Inventory));
                foreach (var prior in FullCatalog.Describe(library, library.Current.Document("assets.json"), cancel))
                {
                    installedItems.Add(prior.Key, prior);
                    if (prior.IsScene)
                        report?.Invoke(new LibraryCheck.Progress(prior.Key, installedItems.Count, library.Scenes.Count, phase: ReadPhase.Inventory));
                }
            }
            var keys = new HashSet<string>();
            var declared = new HashSet<string>(StringComparer.Ordinal);
            var checkedFiles = new HashSet<string>();
            var files = new List<ObjectRef>();
            var matching = new HashSet<ResourceItem>();
            var entries = FullLibrary ? FullCatalog.Read(body) : body["scenes"].Select(t => new ResourceItem((JObject)t));
            int count = ((JArray)body["scenes"]).Count + (FullLibrary ?
                ((body["music"] as JArray)?.Count ?? 0) + ((body["artwork"] as JArray)?.Count ?? 0) : 0);
            report?.Invoke(new LibraryCheck.Progress("resources.json", 0, count, phase: ReadPhase.Catalog));
            foreach (var item in entries)
            {
                cancel.ThrowIfCancellationRequested();
                declared.UnionWith(item.Hashes);
                Require(keys.Add(item.Key) && item.Hashes.All(h => Parts[h] != null), "条目重复或依赖缺失 " + item.Key);
                long revision = (long?)item.Data["version"] ?? 0;
                Require(revision >= 1 && revision <= Version, "场景版本无效 " + item.Key);
                CatalogItems.Add(item);
                report?.Invoke(new LibraryCheck.Progress(item.Key, CatalogItems.Count, count, phase: ReadPhase.Catalog));
            }
            var focusMusic = sceneKey == null ? null : CatalogItems.FirstOrDefault(i => i.Key == sceneKey)?.MusicKey;
            int compared = 0;
            foreach (var item in CatalogItems)
            {
                cancel.ThrowIfCancellationRequested();
                report?.Invoke(new LibraryCheck.Progress(item.Key, compared++, CatalogItems.Count, phase: ReadPhase.Compare));
                if (!FullLibrary && sceneKey != null && item.Key != sceneKey) continue;
                var before = item.IsScene ? library?.Find(item.Key) : null;
                installedItems.TryGetValue(item.Key, out var prior);
                // Keep changed shared objects in conflict checks, but don't hash unrelated installed files for a card.
                if (sceneKey != null && item.Key != sceneKey && item.Key != focusMusic && prior?.Digest == item.Digest)
                    continue;
                item.IsNew = FullLibrary ? prior == null : before == null;
                if (item.Kind == ResourceKind.Artwork && prior == null && item.Assets.Count == 0)
                {
                    CurrentCount++;
                    continue;
                }
                bool unchanged = false;
                if (!item.IsNew)
                {
                    try
                    {
                        prior ??= ResourceItem.Describe(library, before);
                        foreach (var file in prior.Files.Properties())
                        {
                            string path = Under(before.Owner.Directory, before.Prefix + file.Name);
                            using var stream = File.OpenRead(path);
                            Require(Hash(stream, cancel) == (string)file.Value, "本地清单已改变 " + item.Key);
                            documents[(string)file.Value] = path;
                            local.Add((string)file.Value);
                        }
                    }
                    catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
                    {
                        item.Problem = e.Message;
                        items.Add(item);
                        continue;
                    }
                    unchanged = prior.Digest == item.Digest;
                    item.SubtitleUpdates = item.Files.Properties()
                        .Where(p => p.Name.StartsWith("subtitles/",StringComparison.Ordinal) &&
                            (string)p.Value != (string)prior.Files[p.Name])
                        .Select(p => Path.GetFileNameWithoutExtension(p.Name)).ToArray();
                    if (prior.Files.Properties().Any(p => item.Files[p.Name] == null))
                        item.Problem = "更新缺少原有场景资料，已保留当前版本。";
                    if (!unchanged && !(item.Kind == ResourceKind.Artwork && prior.Assets.Count == 0))
                    {
                        var known = (item.Data["replaces"] as JArray ?? new JArray()).Values<string>();
                        if (!known.Contains(prior.Digest) &&
                            !(FullLibrary && before != null && known.Contains(ResourceItem.Describe(library, before).Digest)))
                            item.Problem = "本地内容与已知版本不同，保留现有资料。";
                    }
                }
                foreach (var hash in item.Files.Properties().Select(x => (string)x.Value))
                    Require((long)Parts[hash]["bytes"] <= MaxIndex, "场景清单过大。");
                foreach (var obj in item.Objects)
                {
                    Require(obj.Bytes == (long)Parts[obj.Sha]["bytes"], "对象长度不匹配。");
                    if (checkedFiles.Add(obj.Relative) && File.Exists(Under(Root, obj.Relative))) files.Add(obj);
                }
                if (unchanged) matching.Add(item);
                items.Add(item);
            }
            // Count only existing, scoped, unique files before reporting the first byte.
            var broken = new HashSet<string>();
            long bytesRead = 0, totalBytes = report == null ? 0 : files.Sum(f => f.Bytes);
            var localTime = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < files.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();
                var obj = files[i];
                var status = report == null ? null : new LibraryCheck.Progress(obj.Relative, i, files.Count, bytesRead, totalBytes, ReadPhase.LocalFiles);
                report?.Invoke(status);
                try
                {
                    obj.Resolve(Root, true, cancel, status == null ? null : status.Read);
                    local.Add(obj.Sha);
                    if (status == null) bytesRead += obj.Bytes;
                }
                catch (InvalidDataException) { broken.Add(obj.Relative); }
                if (status != null) bytesRead = status.Bytes;
            }
            LocalCheck = (files.Count, bytesRead, localTime.Elapsed.TotalSeconds);
            CurrentCount += items.RemoveAll(item =>
            {
                if (broken.Count > 0 && item.Objects.Any(obj => broken.Contains(obj.Relative)))
                    item.Problem = "本地共享文件已损坏，需修复后重试。";
                return matching.Contains(item) && item.Available && item.Hashes.All(local.Contains);
            });
            if (FullLibrary)
            {
                Require(declared.SetEquals(Parts.Properties().Select(p => p.Name)) &&
                    new HashSet<string>(Parts.Properties().Select(p => (string)p.Value["pack"]))
                        .SetEquals(Packs.Properties().Select(p => p.Name)), "分包与资源引用不一致。");
                CheckFullConflicts(cancel);
                if (sceneKey != null)
                {
                    var focus = ChangesFor(sceneKey);
                    items.RemoveAll(i => !focus.Contains(i));
                }
            }
            if (library != null && items.Count != 0) ReuseHistory(cancel);
            var needed = Needed(items).ToArray();
            cached.UnionWith(VerifiedCache(needed, cancel, report));
            if (Online)
                foreach (string hash in needed)
                {
                    cancel.ThrowIfCancellationRequested();
                    if (!cached.Contains(hash)) prefixes[hash] = Prefix(hash, cancel, verifyComplete: true);
                }
            if (!FullLibrary) CheckConflicts(cancel);
            if (library != null && items.Count != 0)
            {
                catalogBytes = new FileInfo(Under(library.Current.Directory, "index.json")).Length;
                foreach (string name in library.Current.Files.Keys)
                {
                    cancel.ThrowIfCancellationRequested();
                    catalogBytes += new FileInfo(Under(library.Current.Directory, name)).Length;
                }
            }
        }

        // A rollback retains the other catalogs. Only trust documents matching the signed offer.
        void ReuseHistory(CancellationToken cancel)
        {
            var receipts = Under(Root, "receipts");
            if (!Directory.Exists(receipts)) return;
            var wanted = items.Where(i => i.Available).SelectMany(i => i.Files.Properties()
                .Select(p => (path: i.Prefix + p.Name, hash: (string)p.Value))).Where(p => !local.Contains(p.hash)).ToList();
            foreach (var receipt in Directory.EnumerateFiles(receipts, "*.json"))
            {
                if (wanted.Count == 0) return;
                string revision = Path.GetFileNameWithoutExtension(receipt);
                if (revision == library.RevisionId) continue;
                try
                {
                    var folder = Under(Root, "catalogs/" + NativeFiles.Version(revision));
                    for (int i = wanted.Count - 1; i >= 0; i--)
                    {
                        cancel.ThrowIfCancellationRequested();
                        var (path, hash) = wanted[i];
                        string file = Under(folder, path);
                        if (!File.Exists(file)) continue;
                        using var stream = File.OpenRead(file);
                        if (stream.Length != (long)Parts[hash]["bytes"] || Hash(stream, cancel) != hash) continue;
                        documents[hash] = file;
                        local.Add(hash);
                        wanted.RemoveAt(i);
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
                { /* An unavailable prior revision never blocks the signed download. */ }
            }
        }

        public ResourceUpdate Recheck(CancellationToken cancel, Action<LibraryCheck.Progress> report = null) =>
            new(Root, transport, catalog, cancel, scope, testing, report);

        internal IEnumerable<string> Needed(IEnumerable<ResourceItem> selection)
            => selection.SelectMany(x => x.Hashes).Where(hash => !local.Contains(hash))
                .Select(hash => (string)Parts[hash]["pack"]).Distinct(StringComparer.Ordinal);

        public long Bytes(IEnumerable<ResourceItem> selection) =>
            Needed(ExpandSelection(selection)).Where(p => !cached.Contains(p)).Sum(p =>
                (long)Packs[p]["bytes"] - (prefixes.TryGetValue(p, out var length) ? length : 0));
    }
}
