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
using System.Threading;
using LumaDeck.Tools;
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck
{
    public sealed class ResourceResult
    {
        public string Revision { get; internal set; }
        public int Added { get; internal set; }
        public bool ReplacedBundles { get; internal set; }
        public readonly List<string> Installed = new();
        public readonly Dictionary<string, string> Failed = new();
        public readonly Dictionary<string, string[]> FailedPacks = new();
    }

    public sealed partial class ResourceUpdate
    {
        readonly Dictionary<ResourceItem, HashSet<string>> required = new();
        readonly Dictionary<ResourceItem, HashSet<string>> retired = new();

        // Conflicting identifiers may change only when every old reference is replaced together.
        void CheckConflicts(CancellationToken cancel)
        {
            if (library == null || items.Count == 0) return;
            var catalog = library.Current;
            var byCab = catalog.Objects.Values.Where(a => a.UnityId != null).ToLookup(a => a.UnityId, StringComparer.OrdinalIgnoreCase);
            var tracks = catalog.Document("music.json")["tracks"].ToDictionary(t => (string)t["id"]);
            var affected = new HashSet<string>();
            foreach (var item in items.Where(x => x.Available))
            {
                if (item.Music != null && tracks.TryGetValue((string)item.Music["id"], out var track) && !JToken.DeepEquals(item.Music, track))
                    item.Problem = "与本地曲目资料冲突。";
                foreach (var entry in item.Assets.Properties())
                {
                    var asset = new ObjectRef(entry.Name, entry.Value as JObject);
                    if (catalog.Objects.TryGetValue(asset.Id, out var before) && (before.Kind != asset.Kind || before.Sha != asset.Sha))
                        Retire(before.Id);
                    if (asset.UnityId == null) continue;
                    if (catalog.BundleIds.TryGetValue(asset.Sha, out string cab) && cab != asset.UnityId)
                        item.Problem = "同一文件对应多个资源包标识。";
                    foreach (var old in byCab[asset.UnityId])
                        if (old.Sha != asset.Sha) Retire(old.Id);
                }
                void Retire(string id)
                {
                    if (!retired.TryGetValue(item, out var old)) retired[item] = old = new();
                    old.Add(id);
                    affected.Add(id);
                }
            }
            if (affected.Count == 0) return;
            var users = affected.ToDictionary(id => id, _ => new HashSet<string>());
            foreach (var scene in library.Scenes)
            {
                cancel.ThrowIfCancellationRequested();
                foreach (var obj in library.SceneAssets(scene))
                    if (users.TryGetValue(obj.Id, out var scenes)) scenes.Add(scene.Key);
            }
            var reserved = new HashSet<string>(catalog.Music.Values.Select(t => t.Audio.Id));
            foreach (var group in new[] { "covers", "portraits", "schools" })
                reserved.UnionWith(catalog.Artwork[group].Values<string>());
            foreach (var pair in retired)
            {
                var other = required[pair.Key] = new();
                foreach (var id in pair.Value)
                {
                    if (reserved.Contains(id) || users[id].Count == 0)
                        pair.Key.Problem = "与资源库的公共文件冲突，已保留原件。";
                    other.UnionWith(users[id]);
                }
                other.Remove(pair.Key.Key);
            }
            foreach (var pair in Conflicts(items.Where(x => x.Available)))
                items.First(x => x.Key == pair.Key).Problem = pair.Value;
        }

        public Dictionary<string, string> Conflicts(IEnumerable<ResourceItem> selection)
        {
            var selected = selection.ToDictionary(x => x.Key);
            var result = new Dictionary<string, string>();
            bool changed;
            do
            {
                changed = false;
                foreach (var pair in required)
                {
                    string key = pair.Key.Key;
                    if (!selected.ContainsKey(key) || result.ContainsKey(key)) continue;
                    var missing = pair.Value.Where(x => !selected.ContainsKey(x) || result.ContainsKey(x)).ToList();
                    if (missing.Count == 0) continue;
                    result[key] = "共享资源需要同时更新 " + string.Join("、", missing);
                    changed = true;
                }
            } while (changed);
            return result;
        }

        string Cache(string hash) => Under(Root, ".updates/" + hash + ".ldpack");

        HashSet<string> VerifiedCache(IEnumerable<string> packs, CancellationToken cancel, Action<LibraryCheck.Progress> report,
            Dictionary<string, string> failures = null)
        {
            var present = packs.Where(p => File.Exists(Cache(p))).ToArray();
            var valid = new HashSet<string>();
            long done = 0, total = present.Sum(p => (long)Packs[p]["bytes"]);
            for (int i = 0; i < present.Length; i++)
            {
                cancel.ThrowIfCancellationRequested();
                string hash = present[i];
                var status = report == null ? null : new LibraryCheck.Progress(hash + ".ldpack", i, present.Length, done, total, ReadPhase.Cache);
                report?.Invoke(status);
                try
                {
                    string path = Cache(hash);
                    using (var input = File.OpenRead(path))
                    {
                        if (input.Length == (long)Packs[hash]["bytes"])
                        {
                            if (Hash(input, cancel, status == null ? null : status.Read) == hash) valid.Add(hash);
                            done += input.Length;
                        }
                    }
                    // Plan inspection is read-only. Never remove an unreadable or locked cache.
                    if (Online && failures != null && !valid.Contains(hash)) File.Delete(path);
                }
                catch (Exception e) when (failures != null && (e is IOException or UnauthorizedAccessException or InvalidDataException))
                {
                    cancel.ThrowIfCancellationRequested();
                    if (status != null) done = status.Bytes;
                    failures[hash] = e.Message;
                }
            }
            return valid;
        }

        string Partial(string hash) => Under(Root, ".updates/" + hash + ".ldpack.part");

        // Snapshot only for estimates. Fetch always re-reads the length under exclusive access.
        long Prefix(string hash, CancellationToken cancel, bool verifyComplete = false)
        {
            if (!Online) return 0;
            try
            {
                var file = new FileInfo(Partial(hash));
                long size = (long)Packs[hash]["bytes"];
                if (!file.Exists || file.Length > size) return 0;
                if (verifyComplete && file.Length == size)
                {
                    using var input = file.OpenRead();
                    if (Hash(input, cancel) != hash) return 0;
                }
                return file.Length;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return 0;
        }

        static void Discard(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        void Fetch(string hash, string destination, CancellationToken cancel, Action<long> progress,
            LibraryCheck.Progress status)
        {
            string temp = Online ? Partial(hash) :
                Under(Path.GetDirectoryName(destination), ".incoming-" + Guid.NewGuid().ToString("N"));
            long size = (long)Packs[hash]["bytes"];
            string version = ((long)Packs[hash]["version"]).ToString(CultureInfo.InvariantCulture);
            bool discard = false;
            try
            {
                using (var output = new FileStream(temp, Online ? FileMode.OpenOrCreate : FileMode.CreateNew,
                    FileAccess.ReadWrite, FileShare.None))
                {
                    discard = !Online;
                    try { Receive(output, hash, version, size, cancel, progress, status); }
                    finally { discard |= output.Length == 0; }
                }
                cancel.ThrowIfCancellationRequested();
                if (File.Exists(destination)) File.Replace(temp, destination, null);
                else File.Move(temp, destination);
            }
            finally { if (discard) Discard(temp); }
        }

        void Receive(FileStream output, string hash, string version, long size, CancellationToken cancel,
            Action<long> progress, LibraryCheck.Progress status)
        {
            if (output.Length > size) output.SetLength(0);
            bool usedPrefix = output.Length > 0;
            if (Online) progress(output.Length);
            for (int pass = 0; ; pass++)
            {
                cancel.ThrowIfCancellationRequested();
                if (output.Length < size)
                    transport.CopyTo(hash, version, output, size, cancel, progress, state: (retry, resume) =>
                    {
                        if (retry == 0) usedPrefix = resume;
                        status?.NetworkState(retry, resume);
                    });
                output.Flush(true);
                output.Position = 0;
                if (output.Length == size && Hash(output, cancel) == hash) return;
                // An unverified prefix can be corrupt. Allow a single clean recovery.
                output.SetLength(0);
                progress(0);
                Require(usedPrefix && pass == 0, "分包校验失败 " + hash);
            }
        }

        public long RequiredSpace(IEnumerable<ResourceItem> selection)
        {
            var rows = ExpandSelection(selection);
            return Space(rows, Bytes(rows));
        }

        long Space(IReadOnlyList<ResourceItem> rows, long transfer)
        {
            long extra = rows.SelectMany(i => i.Hashes).Distinct().Where(d => !local.Contains(d)).Sum(d => (long)Parts[d]["bytes"]);
            return rows.Count == 0 ? 0 : checked(transfer + extra + catalogBytes + 1024 * 1024);
        }

        void CheckRoot()
        {
            Local(Root);
            if (library != null)
            {
                var live = Library.Open(Root, true);
                Require(live.RevisionId == library.RevisionId && live.Current.IndexHash == library.Current.IndexHash,
                    "本地修订已改变，请重新检查。");
                return;
            }
            if (!Directory.Exists(Root)) return;
            Require(!File.Exists(Under(Root, "library.json")) &&
                (!Directory.EnumerateFileSystemEntries(Root).Any() || File.Exists(Under(Root, ".updates/initializing"))),
                "请选择空目录或已有的晴窗 Aozora 资源库。");
        }

        public ResourceResult Apply(IEnumerable<ResourceItem> selection, CancellationToken cancel,
            Action<long, long, string> progress = null, Action<LibraryCheck.Progress> report = null)
        {
            cancel.ThrowIfCancellationRequested();
            var chosen = ExpandSelection(selection).ToList();
            Require(chosen.Count > 0 && chosen.All(i => items.Contains(i) && i.Available), "请选择可用的更新。");
            CheckRoot();
            var result = new ResourceResult();
            void ExcludeConflicts()
            {
                foreach (var pair in Conflicts(chosen)) result.Failed[pair.Key] = pair.Value;
                chosen.RemoveAll(i => result.Failed.ContainsKey(i.Key));
            }
            ExcludeConflicts();
            if (chosen.Count == 0 || FullLibrary && result.Failed.Count > 0) return result;
            var failures = new Dictionary<string, string>();
            var needed = Needed(chosen).ToArray();
            var valid = VerifiedCache(needed, cancel, report, failures);
            var fetch = needed.Where(p => !valid.Contains(p) && !failures.ContainsKey(p)).ToArray();
            var offsets = fetch.ToDictionary(p => p, p => Prefix(p, cancel));
            long total = fetch.Sum(p => (long)Packs[p]["bytes"]), done = offsets.Values.Sum();
            Store.CheckSpace(Space(chosen, total - done), new DriveInfo(Path.GetPathRoot(Root)).AvailableFreeSpace);
            Directory.CreateDirectory(Under(Root, ".updates"));
            if (library == null && !File.Exists(Under(Root, ".updates/initializing")))
                Store.Create(Root, ".updates/initializing", Utf8.GetBytes("LumaDeck\n"));
            for (int i = 0; i < fetch.Length; i++)
            {
                cancel.ThrowIfCancellationRequested();
                string pack = fetch[i];
                // All prefixes are already credited. Replace only the current pack's contribution.
                long basis = done - offsets[pack];
                var status = report == null ? null : new LibraryCheck.Progress(pack + ".ldpack", i, fetch.Length, done, total, ReadPhase.Transfer);
                report?.Invoke(status);
                try
                {
                    Fetch(pack, Cache(pack), cancel, bytes =>
                    {
                        done = basis + bytes;
                        status?.SetBytes(done);
                        progress?.Invoke(done, total, "transfer");
                    }, status);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Net.Http.HttpRequestException)
                {
                    cancel.ThrowIfCancellationRequested();
                    failures[pack] = e.Message;
                }
            }
            foreach (var item in chosen)
            {
                var bad = Needed(new[] { item }).Where(failures.ContainsKey).ToArray();
                if (bad.Length == 0) continue;
                result.FailedPacks[item.Key] = bad.Select(p => p + ".ldpack").ToArray();
                result.Failed[item.Key] = string.Join("\n", bad.Select(p => p + ".ldpack " + failures[p]));
            }
            if (FullLibrary && failures.Count > 0) return result;
            chosen.RemoveAll(i => result.Failed.ContainsKey(i.Key));
            ExcludeConflicts();
            if (chosen.Count == 0) return result;
            progress?.Invoke(done, total, "verify");
            CheckRoot();
            var files = Merge(chosen, cancel, report);
            var version = "update-" + Version.ToString(CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N");
            Store.Publish(Root, version, files, library?.Current, cancel, allowEmpty: FullLibrary, report: report);
            result.Revision = version;
            result.Installed.AddRange(chosen.Select(x => x.Key));
            result.Added = chosen.Count(x => x.IsNew);
            result.ReplacedBundles = chosen.Any(i => retired.TryGetValue(i, out var ids) &&
                ids.Any(id => library.Current.Objects[id].UnityId != null));
            var retry = items.Where(i => result.Failed.ContainsKey(i.Key));
            foreach (var hash in Needed(chosen).Except(Needed(retry)))
            {
                Discard(Cache(hash));
                if (Online && valid.Contains(hash)) Discard(Partial(hash));
            }
            return result;
        }

        SortedDictionary<string, byte[]> Merge(List<ResourceItem> chosen, CancellationToken cancel, Action<LibraryCheck.Progress> report)
        {
            var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            var catalog = library?.Current;
            if (catalog != null)
            {
                foreach (var pair in catalog.Files)
                {
                    cancel.ThrowIfCancellationRequested();
                    report?.Invoke(new LibraryCheck.Progress(pair.Key, files.Count, catalog.Files.Count, phase: ReadPhase.Merge));
                    var data = File.ReadAllBytes(Under(catalog.Directory, pair.Key));
                    Require(Hash(data) == pair.Value, "本地清单已变化 " + pair.Key);
                    files.Add(pair.Key, data);
                }
            }
            var artwork = catalog?.Document("artwork.json") ??
                new JObject { ["covers"] = new JArray(), ["portraits"] = new JArray(), ["schools"] = new JArray() };
            var assets = catalog?.Document("assets.json") ?? new JObject();
            var music = catalog?.Document("music.json") ?? new JObject { ["tracks"] = new JArray() };
            var tracks = (JArray)music["tracks"];
            foreach (var item in chosen)
                if (retired.TryGetValue(item, out var old))
                    foreach (var key in old) assets.Remove(key);
            var saved = new HashSet<string>();
            int merged = 0;
            foreach (var item in chosen)
            {
                cancel.ThrowIfCancellationRequested();
                report?.Invoke(new LibraryCheck.Progress(item.Key, merged++, chosen.Count, phase: ReadPhase.Merge));
                if (item.IsScene)
                    foreach (string name in Catalog.SceneFiles) files.Remove(item.Prefix + name);
                if (item.Kind == ResourceKind.Artwork)
                    artwork[item.Group] = item.Data["assetIds"].DeepClone();
                foreach (var field in item.Files.Properties())
                {
                    var hash = (string)field.Value;
                    using var data = new MemoryStream();
                    if (documents.TryGetValue(hash, out var file))
                    {
                        using var source = File.OpenRead(Local(file));
                        Require(source.Length == (long)Parts[hash]["bytes"], "本地清单长度已变化 " + field.Name);
                        source.CopyTo(data);
                    }
                    else Extract(hash, data, cancel);
                    var bytes = data.ToArray();
                    Require(Hash(bytes) == hash, "清单内容校验失败 " + field.Name);
                    if (FullLibrary && field.Name == "scene.json")
                    {
                        using var stream = new MemoryStream(bytes);
                        string musicId = (string)ReadJson(stream, item.Key)["music"];
                        Require(item.MusicKey == (musicId == null ? null : "Music/" + musicId), "场景曲目依赖不一致 " + item.Key);
                    }
                    files[item.Prefix + field.Name] = bytes;
                }
                foreach (var field in item.Assets.Properties())
                {
                    var obj = new ObjectRef(field.Name, field.Value as JObject);
                    if (assets[obj.Id] == null) assets.Add(obj.Id, field.Value);
                    else Require((string)assets[obj.Id]["sha256"] == obj.Sha && (string)assets[obj.Id]["kind"] == obj.Kind,
                        "资源标识冲突 " + obj.Id);
                    if (!saved.Add(obj.Relative) || File.Exists(Under(Root, obj.Relative))) continue;
                    string path = Under(Root, obj.Relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    var staged = Under(Root, ".updates/.object-" + Guid.NewGuid().ToString("N"));
                    try
                    {
                        using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                        {
                            Extract(obj.Sha, output, cancel);
                            output.Flush(true);
                            output.Position = 0;
                            Require(Hash(output, cancel) == obj.Sha, "资源校验失败 " + obj.Id);
                        }
                        File.Move(staged, path);
                    }
                    finally { if (File.Exists(staged)) File.Delete(staged); }
                }
                if (item.Music != null)
                {
                    var previous = tracks.FirstOrDefault(t => (string)t["id"] == (string)item.Music["id"]);
                    if (previous == null) tracks.Add(item.Music);
                    else if (item.Kind == ResourceKind.Music) previous.Replace(item.Music.DeepClone());
                }
            }
            files["assets.json"] = Store.Bytes(new JObject(assets.Properties().OrderBy(p => p.Name, StringComparer.Ordinal)));
            music["tracks"] = new JArray(tracks.OrderBy(t => Number(t["id"], "music.id")));
            files["music.json"] = Store.Bytes(music);
            if (catalog == null || chosen.Any(i => i.Kind == ResourceKind.Artwork))
                files["artwork.json"] = Store.Bytes(artwork);
            return files;
        }

        void Extract(string hash, Stream output, CancellationToken cancel)
        {
            var part = Parts[hash];
            using var input = File.OpenRead(Cache((string)part["pack"]));
            input.Position = (long)part["offset"];
            long left = (long)part["bytes"];
            var buffer = new byte[Math.Min(65536L, left)];
            while (left > 0)
            {
                cancel.ThrowIfCancellationRequested();
                int count = input.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                Require(count > 0, "分包被截断 " + hash);
                output.Write(buffer, 0, count);
                left -= count;
            }
        }
    }
}
