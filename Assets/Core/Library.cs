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
using static LumaDeck.NativeFiles;
using Newtonsoft.Json.Linq;

namespace LumaDeck
{
    public enum VoiceSource { JpWindows, GlWindows, CnAndroid }

    public sealed class MusicTrack
    {
        public long Id { get; }
        public string File { get; }
        public float Gain { get; }
        public double LoopStart { get; }
        public double LoopEnd { get; }

        internal readonly ObjectRef Audio;
        internal readonly string Title, Author;

        internal MusicTrack(Catalog catalog, JObject row)
        {
            Id = Number(row?["id"], "music.id");
            Audio = catalog.Asset(Text(row["asset"], "music.asset"), "audio");
            File = Under(catalog.Root, Audio.Relative);
            Title = Text(row["title"], "music.title");
            Author = (string)row["author"] ?? "";
            Gain = (float)Value("gain");
            LoopStart = Value("loopStart");
            LoopEnd = Value("loopEnd");
            Require(!float.IsInfinity(Gain), "曲目增益无效 " + Id);

            double Value(string field)
            {
                var token = row[field];
                Require(token?.Type is JTokenType.Float or JTokenType.Integer, "曲目参数无效 " + field);
                double value = (double)token;
                Require(value >= 0 && !double.IsInfinity(value), "曲目参数无效 " + Id);
                return value;
            }
        }

        public bool TryLoop(int frequency, int samples, out int start, out int end)
        {
            start = end = 0;
            if (frequency <= 0 || samples <= 0 || !(LoopEnd > LoopStart && LoopStart >= 0)) return false;
            double last = Math.Round(LoopEnd * frequency);
            if (last > samples || last - Math.Round(LoopStart * frequency) < 1) return false;
            start = (int)Math.Round(LoopStart * frequency);
            end = (int)last;
            return true;
        }
    }

    public sealed class SceneInfo
    {
        public long Id { get; }
        public string Name { get; }
        public string Prefab { get; }
        public bool Scenario { get; }
        public int School { get; }
        public int Club { get; }
        public string TexturePath { get; }
        public IReadOnlyList<string> PortraitPaths { get; }
        public string Key => (Scenario ? "Scenario/" : "Home/") + Id.ToString(CultureInfo.InvariantCulture);

        private readonly string search, traditional, japanese, english;

        public string NameFor(string locale)
        {
            string value = locale switch { "zh-TW" => traditional, "ja" => japanese, "en" => english, _ => Name };
            return string.IsNullOrWhiteSpace(value) ? Name : value;
        }

        internal readonly Catalog Owner;
        internal readonly string Prefix;
        internal readonly JObject Card;

        internal SceneInfo(Catalog catalog, JObject card)
        {
            Owner = catalog;
            Card = card;
            string kind = Text(card?["kind"], "scene.kind");
            Require(kind == "home" || kind == "scenario", "未知场景类型 " + kind);
            Scenario = kind == "scenario";
            Id = Number(card["id"], kind);
            Prefix = $"scenes/{kind}/{(string)card["id"]}/";
            Prefab = Text(card["prefab"], "scene.prefab");
            if (card["names"] is not JObject names || card["aliases"] is not JArray aliases
                || card["portraits"] is not JArray portraits) throw new InvalidDataException("场景资料不完整 " + Key);
            Name = Text(names["zh"], "names.zh");
            traditional = (string)names["zh-TW"];
            japanese = (string)names["ja"];
            english = (string)names["en"];
            School = (int)card["school"];
            Club = (int)card["club"];
            TexturePath = (string)card["cover"];
            PortraitPaths = Array.AsReadOnly(portraits.Select(t => Text(t, "portrait")).ToArray());
            foreach (string asset in PortraitPaths.Append(TexturePath).Where(s => s != null))
                Require(Regex.IsMatch(asset, @"\AAssets/(?:[a-zA-Z0-9_-]+/)*[a-zA-Z0-9_-]+\.png\z",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), "无效的图集路径 " + Key);
            search = string.Join("\n", (string)card["id"], Prefab, (string)card["developer"], Name,
                (string)names["dev"], traditional, japanese, english, (string)names["ko"],
                string.Join("\n", aliases.Values<string>()));
        }

        internal bool SameCard(SceneInfo other) => JToken.DeepEquals(Card, other.Card);
        public bool Matches(string query) => string.IsNullOrWhiteSpace(query)
            || search.IndexOf(query.Trim(), StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public sealed partial class Library
    {
        Catalog catalog;
        public string Root => catalog.Root;
        public string RevisionId => catalog.Revision;
        public IReadOnlyList<SceneInfo> Scenes => catalog.Scenes;
        public int Revision { get; private set; }
        internal Catalog Current => catalog;
        internal bool HasContent => Scenes.Count > 0 || Current.Music.Count > 0 ||
            FullCatalog.Groups.Any(group => Current.Artwork[group].Any());

        public static Library Open(string path, bool allowEmpty = false) =>
            new(Catalog.Read(Local(path), allowEmpty));

        public static Library OpenSelection(string path, out SceneInfo scene, bool allowEmpty = false)
        {
            path = path?.Trim().Trim('"');
            Require(!string.IsNullOrWhiteSpace(path) && Path.IsPathFullyQualified(path), "请选择本地资源库的绝对路径。");
            var full = Local(path);
            if (!Directory.Exists(full) && !File.Exists(full)) throw new DirectoryNotFoundException(full);
            const StringComparison same = StringComparison.OrdinalIgnoreCase;
            if (string.Equals(Path.GetFileName(full), "library.json", same)) full = Path.GetDirectoryName(full);
            if (File.Exists(Under(full, "library.json")))
            {
                var library = Open(full, allowEmpty);
                scene = library.Scenes.FirstOrDefault();
                return library;
            }
            if (string.Equals(Path.GetFileName(full), "scene.json", same)) full = Path.GetDirectoryName(full);
            var folder = new DirectoryInfo(full);
            var group = folder.Parent;
            var revision = group?.Parent?.Parent;
            Require(revision?.Parent?.Parent != null && string.Equals(revision.Parent.Name, "catalogs", same) &&
                string.Equals(group.Parent.Name, "scenes", same) && File.Exists(Under(full, "scene.json")),
                "请选择晴窗 Aozora 原生库或当前修订内的场景。");
            var selected = Open(revision.Parent.Parent.FullName);
            scene = selected.Scenes.FirstOrDefault(s => string.Equals(s.Prefix, $"scenes/{group.Name}/{folder.Name}/", same));
            Require(revision.Name == selected.RevisionId && scene != null, "该场景不在当前修订中。");
            return selected;
        }

        internal Library(Catalog catalog) => this.catalog = catalog;
        public Library Snapshot() => new Library(catalog) { Revision = this.Revision };

        public int RefreshScenes(bool allowEmpty = false)
        {
            var next = PrepareRefresh(allowEmpty);
            return ApplyRefresh(next);
        }

        public (Library candidate, int changes) PrepareRefresh(bool allowEmpty, CancellationToken cancel = default,
            Action<LibraryCheck.Progress> report = null)
        {
            var previous = Snapshot();
            var next = Open(previous.Root, allowEmpty);
            if (next.RevisionId == previous.RevisionId)
            {
                Require(next.catalog.IndexHash == previous.catalog.IndexHash, "不能原地修改已发布的资源修订。");
                return (previous, 0);
            }
            next.VerifyAll(cancel, report: report);
            var old = previous.Scenes.ToDictionary(s => s.Key);
            bool tablesChanged = Catalog.Tables.Any(key => next.catalog.Files[key] != previous.catalog.Files[key]);
            int changes = 0;
            foreach (var scene in next.Scenes)
            {
                cancel.ThrowIfCancellationRequested();
                if (!old.TryGetValue(scene.Key, out var before) || !scene.SameCard(before) ||
                    Catalog.SceneFiles.Any(name => Digest(scene, name) != Digest(before, name)) ||
                    (tablesChanged && !next.SceneAssets(scene).Select(a => a.Relative)
                        .SequenceEqual(previous.SceneAssets(before).Select(a => a.Relative)))) changes++;
            }
            changes += previous.Scenes.Count(scene => next.Find(scene.Key) == null);
            return (next, changes);

            static string Digest(SceneInfo scene, string file) =>
                scene.Owner.Files.TryGetValue(scene.Prefix + file, out var sha) ? sha : null;
        }

        public int ApplyRefresh((Library candidate, int changes) update)
        {
            var next = update.candidate;
            Require(next.Root == Root, "资源库不一致。");
            if (catalog == next.catalog) return 0;
            var marker = Json(Under(Root, "library.json"));
            Require(marker["format"]?.Type == JTokenType.Integer && (int)marker["format"] == Format &&
                (string)marker["revision"] == next.RevisionId && (string)marker["indexSha256"] == next.catalog.IndexHash,
                "刷新过程中修订已更改。");
            catalog = next.catalog;
            Revision++;
            return update.changes;
        }

        public SceneInfo Find(bool scenario, long id) =>
            Scenes.FirstOrDefault(scene => scene.Scenario == scenario && scene.Id == id);

        public SceneInfo Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            int slash = key.IndexOf('/');
            string number = key.Substring(slash + 1);
            if (!long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out long id)) return null;
            if (slash < 0) return Find(false, id) ?? Find(true, id);
            return key.Substring(0, slash) switch
            {
                "Home" => Find(false, id),
                "Scenario" => Find(true, id),
                _ => null
            };
        }

        internal JObject ReadSceneFile(SceneInfo item, string relative)
        {
            if (item == null) throw new ArgumentNullException(nameof(item));
            Require(item.Owner.Root == Root && Catalog.SceneFiles.Contains(relative), "场景文件无效 " + relative);
            return item.Owner.Document(item.Prefix + relative);
        }

        internal string AssetPath(SceneInfo item, string id, string kind)
        {
            Require(item.Owner.Root == Root, "资源库不一致 " + item.Key);
            return item.Owner.Asset(id, kind).Resolve(Root);
        }

        internal JObject SceneDocument(SceneInfo item)
        {
            var data = ReadSceneFile(item, "scene.json");
            Require(data != null && JToken.DeepEquals(data["card"], item.Card), "场景与索引不一致 " + item.Key);
            return data;
        }

        internal static IEnumerable<string> References(JObject data, string group)
        {
            if (data?[group] is not JArray array) throw new InvalidDataException("缺少引用列表 " + group);
            return array.Select(token => Text(token, group));
        }

        static IEnumerable<string> Packages(JObject data)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var name in References(data, "dependencies").Concat(References(data, "additional")).Append(Text(data["main"], "main")))
            {
                Require(seen.Add(name), "重复的资源包 " + name);
                yield return name;
            }
        }

        public string[] Bundles(SceneInfo item) => Bundles(item, out _);
        public string[] Bundles(SceneInfo item, out int sharedCount)
        {
            var data = SceneDocument(item);
            var result = Packages(data).Select(id => AssetPath(item, id, "bundle")).ToArray();
            sharedCount = ((JArray)data["dependencies"]).Count;
            return result;
        }

        public (string unityId, string sha256) BundleIdentity(SceneInfo item, string path) =>
            BundleIdentity(item.Owner, path);

        public (string unityId, string sha256) ArtworkIdentity(string path) => BundleIdentity(catalog, path);

        static (string unityId, string sha256) BundleIdentity(Catalog owner, string path)
        {
            string hash = Path.GetFileNameWithoutExtension(path);
            if (!owner.BundleIds.TryGetValue(hash, out string id) ||
                !string.Equals(path, Path.Combine(owner.Root, ObjectName("bundle", hash).Replace('/', Path.DirectorySeparatorChar)),
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("未知的资源包 " + path);
            return (id, hash);
        }

        public string Bgm(SceneInfo item) => Music(item)?.File;

        public MusicTrack Music(SceneInfo item)
        {
            var data = SceneDocument(item);
            if (data["music"] == null || data["music"].Type == JTokenType.Null) return null;
            long id = Number(data["music"], item.Key);
            if (!item.Owner.Music.TryGetValue(id, out var track)) throw new InvalidDataException("未登记曲目 " + id);
            track.Audio.Resolve(item.Owner.Root);
            return track;
        }
    }
}
