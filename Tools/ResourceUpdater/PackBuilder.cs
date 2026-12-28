// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools;

internal static class PackBuilder
{
    const long Target = 512L * 1024 * 1024;

    internal static void Build(Library source, string output, long version, RSA signer, Library baseline = null,
        bool test = false, string provenance = null, string[] selected = null)
    {
        output = Local(output);
        Require(version > 0, "版本号必须为正整数。");
        SourceInventory.Separate(source.Root, output);
        Require(selected == null || selected.Length > 0 && selected.All(k => source.Find(k) != null), "打包场景不存在。");
        source.VerifyAll(default);
        Directory.CreateDirectory(output);
        string index = Under(output, "resources.json");
        JObject prior = File.Exists(index) ? ResourceUpdate.Verify(File.ReadAllBytes(index), Signing.Modulus(signer)) : null;
        if (prior != null)
        {
            Require(version > (long)prior["version"], "请使用递增的发布版本。");
            Require((bool)prior["testOnly"] == test, "测试目录与正式目录不能混用。");
        }
        var previous = prior == null ? new() : ((JArray)prior["scenes"]).Select(x => new ResourceItem((JObject)x))
            .ToDictionary(x => x.Key, StringComparer.Ordinal);
        var parts = new JObject();
        var packs = new JObject();
        var scenes = new JArray();
        var files = new Dictionary<string, string>();
        var owners = new Dictionary<string, List<string>>();
        var changes = new List<string>();
        foreach (var scene in source.Scenes.Where(s => selected == null || selected.Contains(s.Key)))
        {
            var item = ResourceItem.Describe(source, scene);
            var replaces = new HashSet<string>();
            if (previous.TryGetValue(scene.Key, out var former))
            {
                replaces.UnionWith(former.Data["replaces"].Values<string>());
                replaces.Add(former.Digest);
            }
            if (baseline?.Find(scene.Key) is SceneInfo old) replaces.Add(ResourceItem.Describe(baseline, old).Digest);
            replaces.Remove(item.Digest);
            bool same = former?.Digest == item.Digest;
            item.Data["replaces"] = new JArray(replaces.Order(StringComparer.Ordinal));
            item.Data["version"] = same ? (long)former.Data["version"] : version;
            scenes.Add(item.Data);
            if (!same) changes.Add(scene.Key);
            foreach (var doc in item.Files.Properties())
                files.TryAdd((string)doc.Value, Under(scene.Owner.Directory, scene.Prefix + doc.Name));
            foreach (var part in source.SceneAssets(scene))
                files.TryAdd(part.Sha, Under(source.Root, part.Relative));
            foreach (string digest in item.Hashes)
            {
                if (!owners.TryGetValue(digest, out var list)) owners[digest] = list = new();
                list.Add(scene.Key);
            }
        }
        var reused = new HashSet<string>();
        var retained = previous.Values.Where(old => source.Find(old.Key) == null || selected != null && !selected.Contains(old.Key)).ToArray();
        foreach (var item in retained) scenes.Add(item.Data);
        foreach (var digest in files.Keys.Concat(retained.SelectMany(i => i.Hashes)).Distinct().Order(StringComparer.Ordinal))
        {
            var old = prior?["parts"]?[digest];
            if (old == null) continue;
            string pack = (string)old["pack"];
            if (reused.Add(pack))
            {
                using var stream = File.OpenRead(Under(output, pack + ".ldpack"));
                Require(Hash(stream) == pack, "历史分包损坏 " + pack);
                packs[pack] = prior["packs"][pack];
            }
            parts[digest] = old;
        }
        var known = baseline == null ? new HashSet<string>() : baseline.Current.Files.Values
            .Concat(baseline.Current.Objects.Values.Select(x => x.Sha)).ToHashSet(StringComparer.Ordinal);
        int created = 0;
        foreach (var group in files.Keys.Where(d => parts[d] == null).Order(StringComparer.Ordinal)
                     .GroupBy(d => (known.Contains(d), string.Join(",", owners[d]))))
        {
            var batch = new List<string>();
            long bytes = 0;
            foreach (var digest in group)
            {
                long size = new FileInfo(files[digest]).Length;
                Require(size < ResourceUpdate.PackLimit, "单个文件超过发布限制 " + digest);
                if (bytes > 0 && bytes + size > Target) { Flush(batch); batch.Clear(); bytes = 0; }
                batch.Add(digest);
                bytes += size;
            }
            if (batch.Count > 0) Flush(batch);
        }
        void Flush(List<string> batch)
        {
            var temp = Under(output, ".building-" + Guid.NewGuid().ToString("N"));
            string hash;
            using (var outputFile = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                foreach (var digest in batch)
                {
                    using var input = File.OpenRead(files[digest]);
                    Require(Hash(input) == digest, "打包时源文件发生变化。");
                    parts[digest] = new JObject { ["offset"] = outputFile.Position, ["bytes"] = input.Length };
                    input.Position = 0;
                    input.CopyTo(outputFile);
                }
                outputFile.Flush(true);
                outputFile.Position = 0;
                hash = Hash(outputFile);
                packs[hash] = new JObject { ["version"] = version, ["bytes"] = outputFile.Length };
            }
            foreach (var digest in batch) parts[digest]["pack"] = hash;
            string destination = Under(output, hash + ".ldpack");
            if (File.Exists(destination))
            {
                using var existing = File.OpenRead(destination);
                Require(Hash(existing) == hash, "目标分包已损坏 " + hash);
                File.Delete(temp);
            }
            else File.Move(temp, destination);
            created++;
        }

        var releases = new JObject();
        if (provenance != null)
            foreach (var entry in Json(Local(provenance)).Properties().Where(p => (string)p.Value["state"] != "missing"))
                releases[entry.Name] = HashValue(entry.Value["sha256"], "source hash");
        var body = new JObject { ["format"] = 1, ["minimumInstaller"] = 1, ["version"] = version,
            ["testOnly"] = test, ["sources"] = releases, ["scenes"] = scenes, ["packs"] = packs, ["parts"] = parts };
        var blob = Sign(body, signer);
        Require(created + 2 <= 1000, "本次分包数量超过单个 Release 限制。");
        var report = new JObject { ["version"] = version, ["changed"] = new JArray(changes),
            ["upload"] = new JArray(packs.Properties().Where(p => (long)p.Value["version"] == version).Select(p => p.Name + ".ldpack")),
            ["reuse"] = new JArray(reused.Order()) };
        Regions.Save(Under(output, "release-" + version + ".json"), Store.Bytes(report));
        Regions.Save(index, blob);
        Console.WriteLine($"resources-{version}: scenes={scenes.Count} changes={changes.Count} new packs={created} reused={reused.Count}");
    }

    static byte[] Sign(JObject body, RSA signer)
    {
        byte[] data = Utf8.GetBytes(body.ToString(Formatting.None));
        var signed = new JObject { ["content"] = Convert.ToBase64String(data),
            ["signature"] = Convert.ToBase64String(signer.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) };
        var blob = Store.Bytes(signed);
        ResourceUpdate.Verify(blob, Signing.Modulus(signer));
        return blob;
    }

    internal static void Export(string source, string directory, string[] keys, RSA signer)
    {
        source = Local(source);
        directory = Local(directory);
        SourceInventory.Separate(source, directory);
        var body = ResourceUpdate.Verify(File.ReadAllBytes(Under(source, "resources.json")), Signing.Modulus(signer));
        var rows = ((JArray)body["scenes"]).Select(t => new ResourceItem((JObject)t))
            .Where(r => keys.Length == 0 || keys.Contains(r.Key)).ToArray();
        Require(rows.Length > 0 && keys.All(k => rows.Any(i => i.Key == k)), "离线导出含未知场景。");
        var hashes = rows.SelectMany(r => r.Hashes).ToHashSet();
        var parts = (JObject)body["parts"];
        var packs = (JObject)body["packs"];
        foreach (var property in parts.Properties().Where(p => !hashes.Contains(p.Name)).ToArray()) property.Remove();
        var used = parts.Properties().Select(p => HashValue(p.Value["pack"], "pack")).ToHashSet();
        foreach (var property in packs.Properties().Where(p => !used.Contains(p.Name)).ToArray()) property.Remove();
        SourceInventory.Fresh(directory);
        foreach (var hash in used)
            Store.Object(directory, Under(source, hash + ".ldpack"), hash + ".ldpack", hash);
        body["scenes"] = new JArray(rows.Select(i => i.Data));
        Store.Create(directory, "resources.json", Sign(body, signer));
        Console.WriteLine($"Offline: scenes={rows.Length} packs={used.Count}");
    }

    // Deliberately not playable. The regular client will never offer a test catalog.
    internal static void Demo(string directory, long version)
    {
        string demo = Local(directory);
        SourceInventory.Fresh(demo);
        byte[] data = Utf8.GetBytes($"Aozora generated test fixture {version}\n");
        string digest = Hash(data);
        var scene = new JObject
        {
            ["card"] = new JObject { ["kind"] = "home", ["id"] = "90000000001", ["prefab"] = "TestOnly",
                ["names"] = new JObject { ["zh"] = "晴窗 Aozora 传输测试" }, ["school"] = 0, ["club"] = 0,
                ["aliases"] = new JArray(), ["portraits"] = new JArray() },
            ["main"] = "sample", ["dependencies"] = new JArray(), ["additional"] = new JArray()
        };
        Store.Create(demo, ObjectName("bundle", digest), data);
        var assets = new JObject { ["sample"] = new JObject { ["kind"] = "bundle", ["sha256"] = digest,
            ["bytes"] = data.Length, ["unityId"] = "CAB-" + digest[..32] } };
        Store.Publish(demo, "demo", new SortedDictionary<string,byte[]>(StringComparer.Ordinal)
        {
            ["assets.json"] = Store.Bytes(assets),
            ["music.json"] = Store.Bytes(new JObject { ["tracks"] = new JArray() }),
            ["artwork.json"] = Store.Bytes(new JObject { ["covers"] = new JArray(), ["portraits"] = new JArray(), ["schools"] = new JArray() }),
            ["scenes/home/90000000001/scene.json"] = Store.Bytes(scene)
        }, null);
    }
}
