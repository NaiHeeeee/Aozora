// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools;

internal static class Regions
{
    internal static int Sync(string library, string cache)
    {
        var baseline = Library.Open(library, true);
        cache = Local(cache);
        SourceInventory.Separate(baseline.Root, cache);
        var status = new JObject();
        JObject Read(string name, Func<JObject, bool> valid)
        {
            string path = Under(cache, name + ".json");
            if (!File.Exists(path)) return null;
            using var input = File.OpenRead(path);
            Require(input.Length > 0 && input.Length <= 32 * 1024 * 1024, "清单大小无效 " + name);
            var digest = Hash(input);
            input.Position = 0;
            var table = ReadJson(input, path);
            Require(valid(table), "清单内容不完整 " + name);
            status[name] = new JObject { ["state"] = "local", ["sha256"] = digest };
            return table;
        }

        static bool HasList(JObject data) => data["data_list"] is JArray a && a.Count > 0 && a.All(t => t is JObject);
        static bool Lobbies(JObject data) => HasList(data) && data["data_list"].All(t =>
            t["production_step"]?.Type == JTokenType.Integer && ((long)t["production_step"] != 3 ||
            (t["id"]?.Type == JTokenType.Integer && (long)t["id"] > 0 &&
             t["character_id"]?.Type == JTokenType.Integer && (long)t["character_id"] > 0 &&
             t["prefab_name"]?.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)t["prefab_name"]) &&
             (t["bgm_id"]?.Type is null or JTokenType.Null or JTokenType.Integer))));
        var roster = new Dictionary<string,JObject>();
        foreach (string lang in new[] { "zh", "en", "jp" })
            roster[lang] = Read("students-" + lang,
                data => data.Properties().Any() && data.Properties().All(x => x.Value is JObject &&
                    x.Value["IsReleased"] is JArray regions && regions.Count >= 3 && regions[2].Type == JTokenType.Boolean &&
                    (x.Value["MemoryLobby"] is not JArray lobbies || lobbies.Count >= 3 && lobbies[2].Type == JTokenType.Integer)));
        var config = Read("regions", x =>
            x["Regions"] is JArray a && a.All(t => t is JObject) && a.Select(v => (string)v["Name"]).SequenceEqual(new[] { "Jp", "Global", "Cn" }));
        Read("jp-music", HasList);
        var rows = new SortedDictionary<long,JObject>();
        var conflicts = new JArray();
        void Add(string region, long id, long student, string prefab, long? music)
        {
            var key = "Home/" + id;
            var old = baseline.Find(key);
            var detail = roster["zh"]?[student.ToString()];
            string dev = (string)detail?["DevName"] ?? prefab.Substring(5);
            if (!rows.TryGetValue(id, out var row))
            {
                row = rows[id] = new JObject
                {
                    ["id"] = id, ["character"] = student, ["prefab"] = prefab, ["dev"] = dev,
                    ["music"] = music, ["regions"] = new JArray(), ["installed"] = old != null,
                    ["names"] = new JObject { ["zh"] = (string)detail?["Name"] ?? dev,
                        ["en"] = roster["en"]?[student.ToString()]?["Name"], ["ja"] = roster["jp"]?[student.ToString()]?["Name"] },
                    ["school"] = detail?["School"], ["club"] = detail?["Club"], ["pathName"] = detail?["PathName"]
                };
            }
            if ((long)row["character"] != student || !string.Equals((string)row["prefab"], prefab, StringComparison.OrdinalIgnoreCase)
                || old != null && !string.Equals(old.Prefab, prefab, StringComparison.OrdinalIgnoreCase))
            {
                row["conflict"] = true;
                conflicts.Add($"{region} {key} {student} {prefab} != {row["character"]} {old?.Prefab ?? (string)row["prefab"]}");
                return;
            }
            var regions = (JArray)row["regions"];
            if (!regions.Values<string>().Contains(region)) regions.Add(region);
        }
        foreach (string region in new[] { "jp", "gl", "cn" })
        {
            Read(region + "-dialogue", HasList);
            foreach (var name in new[] { region + "-lobbies", "local/" + region + "-lobbies" })
            {
                var input = Read(name, Lobbies);
                if (input == null) continue;
                foreach (var item in (JArray)input["data_list"])
                {
                    if ((int?)item["production_step"] != 3) continue;
                    string prefab = Text(item["prefab_name"], "prefab_name");
                    if (prefab.Length <= 5 || !prefab.StartsWith("Lobby", StringComparison.OrdinalIgnoreCase)) continue;
                    Add(region, (long)item["id"], (long)item["character_id"], prefab, (long?)item["bgm_id"]);
                }
            }
        }
        if (config != null && roster["zh"] != null)
        {
            foreach (var pair in roster["zh"].Properties())
            {
                var entry = pair.Value;
                if ((bool?)entry["IsReleased"]?[2] != true || entry["MemoryLobby"] is not JArray unlock ||
                    unlock.Count < 3 || (int?)unlock[2] <= 0) continue;
                long id = (long)entry["Id"];
                if (rows.TryGetValue(id, out var row) && (long)row["character"] == id)
                    Add("cn", id, id, (string)row["prefab"], (long?)row["music"]);
                else
                    Add("cn", id, id, "Lobby" + Text(entry["DevName"], "DevName"), (long?)entry["MemoryLobbyBGM"]);
            }
        }
        foreach (var row in rows.Values)
        {
            var current = baseline.Find("Home/" + row["id"]);
            row["platform"] = "Windows";
            row["visibility"] = "local";
            row["state"] = (bool?)row["conflict"] == true ? "conflict" : current == null ? "new" : "installed";
            if (current == null) continue;
            var present = Catalog.SceneFiles.Where(f => baseline.Current.Files.ContainsKey(current.Prefix + f)).Order().ToArray();
            row["installedFiles"] = new JArray(present);
            var data = baseline.SceneDocument(current);
            if (current.PortraitPaths.Count == 0 && ((string)data["thumbnail"] == null ||
                (string)data["thumbnail"] == "cover-" + current.Id && !Prepare.IsPortrait(baseline.ThumbnailFile(current))))
                row["missingPortrait"] = true;
            if ((long?)row["music"] > 0 && data["music"] == null)
                row["missingMusic"] = row["music"];
            if (!present.Contains("dialogue.json")) continue;
            var translations = new List<string>();
            if (row["regions"].Values<string>().Contains("gl"))
                translations.AddRange(new[] { "ko", "en", "th", "zh-Hant" });
            if (row["regions"].Values<string>().Contains("cn")) translations.Add("zh-Hans");
            var missing = translations.Where(l => !present.Contains("subtitles/" + l + ".json")).ToArray();
            if (missing.Length != 0) row["missingLanguages"] = new JArray(missing);
        }
        Require(rows.Count > 0, "没有可用清单，保留之前的差异报告。");
        var report = new JObject { ["base"] = baseline.RevisionId, ["scenes"] = new JArray(rows.Values),
            ["conflicts"] = conflicts, ["sources"] = status };
        Save(Under(cache, "candidates.json"), Store.Bytes(report));
        foreach (var region in new[] { "jp", "gl", "cn" })
            Console.WriteLine($"{region}: {rows.Values.Count(x => x["regions"].Values<string>().Contains(region))}");
        Console.WriteLine($"Union={rows.Count}; new={rows.Values.Count(x => !(bool)x["installed"])}; conflicts={conflicts.Count}");
        foreach (var x in rows.Values.Where(x => !(bool)x["installed"]))
            Console.WriteLine($"Home/{x["id"]} {x["prefab"]} {x["names"]["zh"]} {x["names"]["en"]}");
        return 0;
    }

    internal static void Save(string path, byte[] bytes)
    {
        string file = Store.Create(Path.GetDirectoryName(path), ".writing-" + Guid.NewGuid().ToString("N"), bytes);
        File.Move(file, path, true);
    }
}
