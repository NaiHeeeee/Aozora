// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools;

internal static class ScenarioScripts
{
    // Keep just the lobby section between the initial background and its exit.
    // Story group numbers need not equal the lobby ID, especially for alternate scenes.
    static void Extract(byte[] bytes, Dictionary<long,string> backgrounds, JObject result)
    {
        using var text = new StreamReader(new MemoryStream(bytes), Utf8);
        using var reader = new JsonTextReader(text) { DateParseHandling = DateParseHandling.None };
        Require(reader.Read() && reader.TokenType == JsonToken.StartObject && reader.Read() &&
            (string)reader.Value == "data_list" && reader.Read() && reader.TokenType == JsonToken.StartArray, "剧情表无效");
        string prefab = null;
        long group = 0;
        var rows = new JArray();
        while (reader.Read() && reader.TokenType != JsonToken.EndArray)
        {
            var row = JObject.Load(reader);
            if ((bool?)row["teen_mode"] == true) continue;
            long bg = (long)row["bg_name"], id = (long)row["group_id"];
            backgrounds.TryGetValue(bg, out string found);
            if (prefab != null && group != id) { rows.Clear(); prefab = null; }
            if (prefab == null && found == null) continue;
            if (prefab == null) { prefab = found; group = id; }
            // Retain only fields needed by the native layout step.
            rows.Add(new JObject(row.Properties().Where(p => p.Name is
                "group_id" or "selection_group" or "bg_name" or "sound" or "voice_id" or
                "script_kr" or "text_jp" or "text_th" or "text_tw" or "text_en")));
            if (bg == 0 || found == prefab) continue;
            if (rows.Count > 1 && rows.Any(t => ((string)t["script_kr"])?.Contains("#st;") == true))
            {
                Require(result[prefab] == null, "演出脚本重复 " + prefab);
                result.Add(prefab, rows);
            }
            rows = new JArray();
            prefab = null;
        }
        Require(reader.TokenType == JsonToken.EndArray && reader.Read() && reader.TokenType == JsonToken.EndObject &&
            !reader.Read(), "剧情表不完整");
    }

    internal static int Sync(string folder, string input)
    {
        folder = Local(folder);
        input = Local(input);
        var report = Json(Under(folder, "candidates.json"));
        int missing = 0;
        foreach (var (region,first) in new[] { ("jp",1), ("gl",2) })
        {
            var wanted = report["scenes"].Where(s => (bool?)s["conflict"] != true &&
                    (!(bool)s["installed"] || s["missingLanguages"] != null) && s["regions"].Values<string>().Contains(region))
                .Select(s => (string)s["prefab"]).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (wanted.Count == 0) continue;
            var results = new JObject();
            var inputs = new JObject();
            string path = Under(folder,region + "-scripts.json");
            try
            {
                const string prefix = "ScenarioScriptExcel_";
                var files = Directory.EnumerateFiles(input, region + "-" + prefix + "*.json")
                    .Select(p => Path.GetFileName(p)[3..]);

                byte[] Read(string name)
                {
                    Require(Path.GetFileName(name) == name && name.EndsWith(".json"),"剧情文件名无效");
                    byte[] data = File.ReadAllBytes(Under(input, region + "-" + name));
                    inputs[name] = Hash(data);
                    return data;
                }
                var map = JObject.Parse(Utf8.GetString(Read("ScenarioBGNameExcel.json")));
                var backgrounds = new Dictionary<long,string>();
                foreach (var entry in map["data_list"])
                {
                    string name = Path.GetFileName((string)entry["bg_file_name"]);
                    if (name != null && name.StartsWith("SpineBG_") && wanted.TryGetValue(name[8..], out var prefab))
                        backgrounds.Add((long)entry["name"],prefab);
                }
                foreach (string name in files.OrderByDescending(n => n == prefix + first + ".json"))
                {
                    Extract(Read(name), backgrounds, results);
                    if (results.Count == wanted.Count) break;
                }
                var absent = wanted.Where(p => results[p] == null).ToArray();
                missing += absent.Length;
                Console.WriteLine($"{region} scripts: {results.Count}/{wanted.Count} {string.Join(",",absent)}");
                if (absent.Length == 0) Regions.Save(path, Store.Bytes(new JObject
                    { ["revision"] = "local", ["files"] = inputs, ["scripts"] = results }));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or JsonException)
            {
                Console.Error.WriteLine(region + " scripts: " + e.Message);
                missing++;
            }
        }
        return missing == 0 ? 0 : 2;
    }
}
