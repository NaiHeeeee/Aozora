// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck
{
    internal sealed class Catalog
    {
        internal readonly string Root, Directory, Revision, IndexHash;
        internal readonly Dictionary<string, string> Files = new(StringComparer.Ordinal);
        internal readonly IReadOnlyList<SceneInfo> Scenes;
        readonly Lazy<Dictionary<string, ObjectRef>> objects;
        readonly Lazy<Dictionary<long, MusicTrack>> music;
        readonly Lazy<JObject> artwork;
        readonly Dictionary<string, string> bundleIds = new(StringComparer.Ordinal);
        internal Dictionary<string, string> BundleIds { get { _ = Objects; return bundleIds; } }
        internal Dictionary<string, ObjectRef> Objects => objects.Value;
        internal Dictionary<long, MusicTrack> Music => music.Value;
        internal JObject Artwork => artwork.Value;
        internal static readonly string[] Tables = { "assets.json", "artwork.json", "music.json" };
        internal static readonly string[] VoiceSets = { "jp", "gl", "cn" };
        internal static readonly string[] Locales = { "ja", "ko", "en", "th", "zh-Hant", "zh-Hans" };
        internal static readonly HashSet<string> SceneFiles = new(
            new[] { "scene.json", "dialogue.json" }.Concat(VoiceSets.Select(v => "voices/" + v + ".json"))
                .Concat(Locales.Select(v => "subtitles/" + v + ".json")), StringComparer.Ordinal);

        internal static Catalog Read(string root, bool allowEmpty)
        {
            string path = Under(root, "library.json");
            if (!File.Exists(path)) throw new InvalidDataException("请选择包含 library.json 的晴窗 Aozora 原生资源库。");
            var entry = Json(path);
            Require(entry.Count == 3 && entry["format"]?.Type == JTokenType.Integer &&
                entry["format"].ToString() == Format.ToString(CultureInfo.InvariantCulture), "不支持的晴窗 Aozora 资源库版本。");
            return new Catalog(root, Text(entry["revision"], "revision"), HashValue(entry["indexSha256"], "indexSha256"), allowEmpty);
        }

        internal Catalog(string root, string revision, string hash, bool allowEmpty)
        {
            Root = root;
            Revision = NativeFiles.Version(revision);
            IndexHash = hash;
            Directory = Under(root, "catalogs/" + Revision);
            var index = Json(Under(Directory, "index.json"), hash);
            if (index["files"] is not JObject digests || index["scenes"] is not JArray rows)
                throw new InvalidDataException("资源索引不完整。");
            var items = new List<SceneInfo>();
            var prefixes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in rows)
            {
                var item = new SceneInfo(this, row as JObject);
                Require(prefixes.Add(item.Prefix), "重复场景 " + item.Key);
                items.Add(item);
            }
            Require(allowEmpty || items.Count > 0, "库内没有可用场景。");
            Scenes = items.OrderBy(i => i.Scenario).ThenBy(i => i.Id).ToList().AsReadOnly();
            foreach (var pair in digests.Properties())
            {
                var parts = pair.Name.Split('/');
                Require(Tables.Contains(pair.Name) || (parts.Length >= 4 &&
                    prefixes.Contains(string.Join("/", parts, 0, 3) + "/") &&
                    SceneFiles.Contains(string.Join("/", parts, 3, parts.Length - 3))), "清单路径无效 " + pair.Name);
                Files.Add(pair.Name, HashValue(pair.Value, pair.Name));
            }
            foreach (string key in Tables.Concat(items.Select(s => s.Prefix + "scene.json")))
                Require(Files.ContainsKey(key), "缺少清单 " + key);
            objects = new Lazy<Dictionary<string, ObjectRef>>(ReadAssets);
            music = new Lazy<Dictionary<long, MusicTrack>>(ReadMusic);
            artwork = new Lazy<JObject>(() => Document("artwork.json"));
        }

        internal JObject Document(string relative)
        {
            if (!Files.TryGetValue(relative, out string sha)) return null;
            string path = Under(Root, "catalogs/" + Revision + "/" + relative);
            return Json(path, sha);
        }

        Dictionary<string, ObjectRef> ReadAssets()
        {
            var entries = Document("assets.json");
            var result = new Dictionary<string, ObjectRef>(StringComparer.Ordinal);
            var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var hashes = bundleIds;
            var sizes = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var p in entries.Properties())
            {
                Require(Regex.IsMatch(p.Name, @"\A[a-z0-9][a-z0-9_.-]{0,159}\z"), "资源标识无效 " + p.Name);
                var entry = new ObjectRef(p.Name, p.Value as JObject);
                if (entry.UnityId != null)
                {
                    Require(!ids.TryGetValue(entry.UnityId, out var known) || known == entry.Sha, "资源包标识冲突 " + entry.UnityId);
                    Require(!hashes.TryGetValue(entry.Sha, out var cab) || cab == entry.UnityId, "资源包内容标识冲突 " + p.Name);
                    ids[entry.UnityId] = entry.Sha;
                    hashes[entry.Sha] = entry.UnityId;
                }
                Require(!sizes.TryGetValue(entry.Relative, out long size) || size == entry.Bytes, "对象长度冲突 " + p.Name);
                sizes[entry.Relative] = entry.Bytes;
                result.Add(p.Name, entry);
            }
            return result;
        }

        Dictionary<long, MusicTrack> ReadMusic()
        {
            var result = new Dictionary<long, MusicTrack>();
            if (Document("music.json")["tracks"] is not JArray rows) throw new InvalidDataException("曲目表无效。");
            foreach (var r in rows)
            {
                var track = new MusicTrack(this, r as JObject);
                Require(result.TryAdd(track.Id, track), "曲目编号重复 " + track.Id);
            }
            return result;
        }

        internal ObjectRef Asset(string id, string kind)
        {
            if (string.IsNullOrEmpty(id) || !Objects.TryGetValue(id, out var asset) || kind != asset.Kind)
                throw new InvalidDataException($"缺少 {kind} 资源 {id}");
            return asset;
        }
    }

    internal sealed class ObjectRef
    {
        internal readonly string Id, Kind, Sha, Relative, UnityId;
        internal readonly long Bytes;

        internal ObjectRef(string id, JObject obj)
        {
            Id = id;
            Kind = Text(obj?["kind"], id);
            Sha = HashValue(obj["sha256"], id);
            Relative = ObjectName(Kind, Sha);
            Require(obj["bytes"]?.Type == JTokenType.Integer && (long)obj["bytes"] > 0, "无效文件长度 " + id);
            Bytes = (long)obj["bytes"];
            if (Kind == "bundle")
            {
                UnityId = Text(obj["unityId"], id);
                Require(Regex.IsMatch(UnityId, @"\ACAB-[0-9a-f]{32}\z"), "资源包标识无效 " + id);
            }
        }

        internal string Resolve(string root, bool checkHash = false, CancellationToken cancel = default, Action<int> read = null)
        {
            cancel.ThrowIfCancellationRequested();
            var path = Under(root, Relative);
            var file = new FileInfo(path);
            if (!file.Exists) throw new FileNotFoundException("缺少对象 " + Id + " " + Relative, path);
            Require(file.Length == Bytes, "对象大小不符 " + Id + " " + Relative);
            if (checkHash)
            {
                using var stream = File.OpenRead(path);
                Require(Hash(stream, cancel, read) == Sha, "对象 SHA-256 不符 " + Id + " " + Relative);
            }
            return path;
        }
    }
}
