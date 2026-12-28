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
    internal static partial class Store
    {
        internal static Library Initialize(string path)
        {
            var root = Local(path);
            SourceInventory.Fresh(root);
            Directory.CreateDirectory(Under(root, "objects"));
            var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
            {
                ["assets.json"] = Bytes(new JObject()),
                ["artwork.json"] = Bytes(new JObject { ["covers"] = new JArray(), ["portraits"] = new JArray(), ["schools"] = new JArray() }),
                ["music.json"] = Bytes(new JObject { ["tracks"] = new JArray() })
            };
            Publish(root, "initial", tables, null, allowEmpty: true);
            return Library.Open(root, allowEmpty: true);
        }

        static string Receipt(string root, string revision)
        {
            var receipt = Json(Under(root, "receipts/" + NativeFiles.Version(revision) + ".json"));
            string hash = HashValue(receipt["indexSha256"], "indexSha256");
            Require(JToken.DeepEquals(receipt, Entry(revision, hash)), "修订凭据不完整。");
            Require(Directory.Exists(Under(root, "catalogs/" + revision)), "缺少修订目录 " + revision);
            return hash;
        }

        internal static void Activate(string root, string revision)
        {
            string hash = Receipt(root, revision);
            using var writer = Writer(root);
            Require(Receipt(root, revision) == hash, "修订凭据已变化。");
            new Library(new Catalog(root, revision, hash, false)).VerifyAll(default);
            Switch(root, Bytes(Entry(revision, hash)));
        }

        internal static Library Reindex(string root, string revision)
        {
            string hash = Receipt(root, revision);
            using var writer = Writer(root);
            string directory = Under(root, "catalogs/" + revision);
            string path = Under(directory, "index.json");
            var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var file in SourceInventory.Walk(directory))
            {
                string name = Path.GetRelativePath(directory, file).Replace('\\', '/');
                if (name == "index.json") continue;
                Require(name.EndsWith(".json", StringComparison.Ordinal), "修订目录包含未知文件 " + name);
                Json(file);
                files.Add(name, File.ReadAllBytes(file));
            }
            byte[] index = Index(files);
            Require(Hash(index) == hash && Receipt(root, revision) == hash, "清单与原修订凭据不匹配，未改写索引。");
            if (!File.Exists(path)) File.Move(Create(root, Pending(), index), path);
            else if (Hash(File.ReadAllBytes(path)) != hash)
            {
                string backup = Under(root, "index-" + revision + "-" + Guid.NewGuid().ToString("N") + ".bak");
                File.Replace(Create(root, Pending(), index), path, backup);
                Console.WriteLine("Previous index: " + backup);
            }
            var result = new Library(new Catalog(root, revision, hash, allowEmpty: true));
            result.VerifyAll(default);
            return result;
        }
    }
}
