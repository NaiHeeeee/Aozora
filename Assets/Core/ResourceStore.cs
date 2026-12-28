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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools
{
    internal static partial class Store
    {
        internal static byte[] Bytes(JObject value) =>
            Utf8.GetBytes(value.ToString(Formatting.Indented).Replace("\r\n", "\n") + "\n");

        internal static void CheckSpace(long required, long available) =>
            Require(available >= required, $"目标空间不足，需要 {required} 字节，可用 {available} 字节。");

        internal static JObject Entry(string revision, string digest) => new()
        {
            ["format"] = Format, ["revision"] = NativeFiles.Version(revision), ["indexSha256"] = digest
        };

        internal static byte[] Index(SortedDictionary<string, byte[]> files)
        {
            var hashes = new JObject();
            var scenes = new List<JObject>();
            foreach (var (name, bytes) in files)
            {
                if (name == "index.json") continue;
                hashes.Add(name, Hash(bytes));
                if (!name.EndsWith("/scene.json", StringComparison.Ordinal)) continue;
                using var content = new StringReader(Utf8.GetString(bytes));
                using var reader = new JsonTextReader(content) { DateParseHandling = DateParseHandling.None };
                var card = JObject.Load(reader)["card"] as JObject;
                var row = new SceneInfo(null, card);
                Require(row.Prefix + "scene.json" == name, "类型或编号与目录不一致 " + name);
                scenes.Add(card);
            }
            return Bytes(new JObject
            {
                ["files"] = hashes,
                ["scenes"] = new JArray(scenes.OrderBy(s => (string)s["kind"], StringComparer.Ordinal)
                    .ThenBy(s => Number(s["id"], "id")))
            });
        }

        internal static string Create(string directory, string relative, byte[] bytes)
        {
            var path = Under(directory, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            file.Write(bytes);
            file.Flush(true);
            return path;
        }

        static string Pending() => ".pending-" + Guid.NewGuid().ToString("N");

        internal static void Object(string root, string from, string relative, string digest)
        {
            string path = Under(root, relative);
            if (File.Exists(path))
            {
                using var existing = File.OpenRead(path);
                Require(Hash(existing) == digest, "已有对象内容不符 " + relative);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp = Under(root, Pending());
            using (var input = File.OpenRead(from))
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                input.CopyTo(output);
                output.Flush(true);
                output.Position = 0;
                Require(Hash(output) == digest, "对象写入校验失败 " + relative);
            }
            File.Move(temp, path);
        }

        static FileStream Writer(string root) => new(Under(root, ".publish.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        // Published catalogs and receipts are immutable. Only the entry pointer is replaced.
        internal static void Publish(string root, string revision, SortedDictionary<string, byte[]> files, Catalog expected,
            System.Threading.CancellationToken cancel = default, bool allowEmpty = false, Action<LibraryCheck.Progress> report = null)
        {
            using var writer = Writer(root);
            var live = expected == null ? null : Library.Open(root, true);
            var entry = Under(root, "library.json");
            Require(live == null ? !File.Exists(entry) : live.RevisionId == expected.Revision && live.Current.IndexHash == expected.IndexHash,
                "当前修订已改变，请重新生成草稿。");
            string output = Under(root, "catalogs/" + NativeFiles.Version(revision));
            files["index.json"] = Index(files);
            string hash = Hash(files["index.json"]);
            CheckSpace(files.Values.Sum(f => f.LongLength) + 2 * Store.Bytes(Entry(revision, hash)).Length,
                new DriveInfo(Path.GetPathRoot(root)).AvailableFreeSpace);
            Require(!Directory.Exists(output) && !File.Exists(output) &&
                !File.Exists(Under(root, "receipts/" + revision + ".json")), "修订已存在 " + revision);
            string pending = "pending-" + Guid.NewGuid().ToString("N");
            string staging = Under(root, "catalogs/" + pending);
            Require(!File.Exists(staging) && !Directory.Exists(staging), "暂存目录已存在。");
            Directory.CreateDirectory(staging);
            int written = 0;
            foreach (var file in files)
            {
                cancel.ThrowIfCancellationRequested();
                report?.Invoke(new LibraryCheck.Progress(file.Key, written++, files.Count, phase: ReadPhase.Publish));
                Create(staging, file.Key, file.Value);
            }
            var candidate = new Library(new Catalog(root, pending, hash, allowEmpty && (expected == null || expected.Scenes.Count == 0)));
            if (live != null) Require(candidate.HasContent, "不能发布空目录。");
            if (live != null)
                foreach (var scene in live.Scenes)
                    Require(candidate.Find(scene.Key) != null, "修订遗漏场景 " + scene.Key);
            candidate.VerifyAll(cancel, report: report);
            cancel.ThrowIfCancellationRequested();
            Directory.Move(Under(root, "catalogs/" + pending), Under(root, "catalogs/" + revision));
            var bytes = Bytes(Entry(revision, hash));
            Create(root, "receipts/" + revision + ".json", bytes);
            Switch(root, bytes);
        }

        static void Switch(string root, byte[] bytes)
        {
            var temp = Create(root, Pending(), bytes);
            var entry = Under(root, "library.json");
            if (File.Exists(entry)) File.Replace(temp, entry, null);
            else File.Move(temp, entry);
        }
    }
}
