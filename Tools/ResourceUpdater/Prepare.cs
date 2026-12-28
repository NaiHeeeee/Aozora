// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools;

internal sealed partial class Prepare
{
    readonly Library baseline;
    readonly string root, pictures, cache;
    readonly Dictionary<string, string> voices = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, HashSet<string>> cues = new(StringComparer.OrdinalIgnoreCase);
    readonly SortedDictionary<string, byte[]> files = new(StringComparer.Ordinal);
    readonly JObject assets = new();
    readonly JArray tracks = new();
    readonly Dictionary<string,ILookup<long,JToken>> dialogues = new();
    readonly JObject sources;
    readonly JArray musicInfo;
    readonly JArray rows;
    readonly JObject details = new();

    internal Prepare(string original, string metadata, string output, string local, string artwork)
    {
        baseline = Library.Open(original, true);
        cache = Local(metadata);
        root = Local(output);
        pictures = artwork == "-" ? null : Local(artwork);
        var report = Json(Under(cache, "candidates.json"));
        Require((string)report["base"] == baseline.RevisionId, "原生库已切换，请重新同步。");
        rows = (JArray)report["scenes"];
        sources = (JObject)report["sources"];
        JArray Snapshot(string name)
        {
            var snapshot = sources[name];
            if (snapshot == null || (string)snapshot["state"] == "missing") return new JArray();
            return (JArray)Json(Under(cache, name + ".json"), HashValue(snapshot["sha256"], name))["data_list"];
        }
        musicInfo = Snapshot("jp-music");
        foreach (var set in Catalog.VoiceSets)
        {
            string extra = Under(cache, "local/" + set + "-dialogue.json");
            var input = Snapshot(set + "-dialogue").AsEnumerable();
            if (File.Exists(extra)) input = input.Concat(Json(extra)["data_list"]);
            dialogues[set] = input.Where(r => (int?)r["dialog_category"] == 8 &&
                (bool?)r["teen_mode"] != true && (int?)r["production_step"] == 3).ToLookup(t => (long)t["character_id"]);
        }
        if (local == "-") return;
        local = Local(local);
        // Only the requested projects' audio folders and memorial voice clips.
        foreach (var directory in Directory.EnumerateDirectories(local, "index*").Order(StringComparer.Ordinal))
        {
            string path = Under(local, Path.GetFileName(directory) + "/assets/audio");
            if (!Directory.Exists(path)) continue;
            string model = Under(local, Path.GetFileName(directory) + "/assets/2k");
            if (Directory.Exists(model))
                foreach (var skeleton in Directory.EnumerateFiles(model, "*_home.skel"))
                {
                    string dev = Path.GetFileNameWithoutExtension(skeleton)[..^5];
                    if (!rows.Any(v => (string)v["dev"] == dev && !(bool)v["installed"])) continue;
                    string names = Encoding.Latin1.GetString(File.ReadAllBytes(Under(model, Path.GetFileName(skeleton))));
                    var used = Regex.Matches(names, Regex.Escape(dev) + @"_memoriallobby_\d+(?:_\d+)?", RegexOptions.IgnoreCase)
                        .Select(m => m.Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    if (used.Count != 0) cues[dev] = used;
                }
            foreach (var track in Directory.EnumerateFiles(path, "Theme_*.ogg"))
            {
                var name = Path.GetFileNameWithoutExtension(track);
                if (!themes.TryGetValue(name, out var choices)) themes[name] = choices = new();
                choices.Add(Under(path, Path.GetFileName(track)));
            }
            foreach (var voice in Directory.EnumerateFiles(path, "*_memoriallobby_*.ogg"))
            {
                string key = Path.GetFileNameWithoutExtension(voice);
                if (!voices.TryAdd(key, Under(path, Path.GetFileName(voice)))) voices[key] = null;
            }
        }
    }

    string Include(string path, string key, string kind, string unityId = null)
    {
        using var input = File.OpenRead(path);
        string digest = Hash(input);
        if (assets[key] != null)
        {
            Require((string)assets[key]["sha256"] == digest && (string)assets[key]["kind"] == kind,
                "同标识资源内容冲突 " + key);
            return key;
        }
        Store.Object(root, path, ObjectName(kind, digest), digest);
        assets[key] = new JObject { ["kind"] = kind, ["sha256"] = digest, ["bytes"] = input.Length };
        if (unityId != null) assets[key]["unityId"] = unityId;
        return key;
    }

    int Group(string field, JToken label)
    {
        if (label == null || label.Type == JTokenType.Null) return 0;
        var ids = rows.Where(r => (string)r[field] == (string)label)
            .Select(r => baseline.Find("Home/" + r["id"])).Where(s => s != null)
            .Select(s => field == "club" ? s.Club : s.School).Distinct().ToList();
        return ids.Count == 1 ? ids[0] : 0;
    }

    void Dialogue(string prefix, JToken row, JObject report)
    {
        long student = (long)row["character"];
        string dev = Text(row["dev"], "dev");
        var records = new Dictionary<(int group,int order),Dictionary<string,JToken>>();
        foreach (var set in row["regions"].Values<string>())
            foreach (var block in dialogues[set][student].GroupBy(t => (int)t["group_id"]))
            {
                var source = block.OrderBy(x => (int)x["display_order"]).ToArray();
                var prior = records.Keys.Where(k => k.group == block.Key).Order().ToArray();
                // Some localizations renumber the entire group. Only align a shifted
                // group if every cue and original line agrees, including blank actions.
                bool same = prior.Length == source.Length && prior.Select((k, i) =>
                {
                    var original = records[k].Values.First();
                    return !string.IsNullOrWhiteSpace((string)original["localize_jp"])
                        && (string)original["localize_jp"] == (string)source[i]["localize_jp"]
                        && (string)original["animation_name"] == (string)source[i]["animation_name"]
                        && (int?)original["duration"] == (int?)source[i]["duration"];
                }).All(x => x);
                for (int i = 0; i < source.Length; i++)
                {
                    var key = same ? prior[i] : (block.Key, (int)source[i]["display_order"]);
                    if (!records.TryGetValue(key, out var value)) records[key] = value = new();
                    if (!value.TryAdd(set, source[i]) && !JToken.DeepEquals(value[set], source[i]))
                        throw new InvalidDataException($"对白冲突 {dev} {key} {set}");
                }
            }
        var events = new JArray();
        var actions = new JArray();
        var captions = Catalog.Locales.ToDictionary(x => x, _ => new JArray());
        var clips = new JArray();
        var missing = new JArray();
        foreach (var group in records.Keys.Order().GroupBy(k => k.group))
        {
            int line = 0;
            var rowsInGroup = group.ToList();
            string animation = rowsInGroup.SelectMany(k => records[k].Values).Select(v => (string)v["animation_name"])
                .FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
            if (animation != null) actions.Add(new JObject { ["name"] = animation, ["group"] = group.Key, ["count"] = rowsInGroup.Count });
            foreach (var pos in rowsInGroup)
            {
                string id = $"g{pos.group}.d{pos.order}";
                line++;
                var ms = new JObject();
                var localized = records[pos];
                foreach (var (set, item) in localized)
                    ms[set] = (int?)(set == "gl" ? item["duration_kr"] : null) ?? (int?)item["duration"] ?? 0;
                events.Add(new JObject { ["id"] = id, ["group"] = group.Key, ["line"] = line, ["ms"] = ms });
                void Add(string set, string field, string locale)
                {
                    if (!localized.TryGetValue(set, out var value)) return;
                    string text = (string)value[field];
                    if (string.IsNullOrWhiteSpace(text)) return;
                    captions[locale].Add(new JObject { ["event"] = id, ["text"] = text, ["ms"] = (int?)value["duration"] ?? 0 });
                }
                Add("jp", "localize_jp", "ja");
                Add("gl", "localize_kr", "ko");
                Add("gl", "localize_tw", "zh-Hant");
                Add("gl", "localize_en", "en");
                Add("gl", "localize_th", "th");
                Add("cn", "localize_cn", "zh-Hans");
                string cue = $"{dev}_memoriallobby_{group.Key}".ToLowerInvariant();
                var variants = new[] { cue + "_" + line, line == 1 ? cue : "" };
                if (cues.TryGetValue(dev, out var expected) && !variants.Any(expected.Contains)) continue;
                var actual = variants.FirstOrDefault(k => voices.TryGetValue(k, out string file) && file != null);
                if (actual == null) { missing.Add(variants[0]); continue; }
                AudioCheck.Decode(voices[actual]);
                string asset = Include(voices[actual], $"voice-{student}-jp-{actual}", "audio");
                clips.Add(new JObject { ["cue"] = actual, ["event"] = id, ["asset"] = asset });
            }
        }
        report["events"] = events.Count;
        report["missingVoice"] = missing;
        if (events.Count == 0) return;
        files.Add(prefix + "dialogue.json", Store.Bytes(new JObject { ["events"] = events, ["actions"] = actions }));
        if (missing.Count == 0 && clips.Count != 0)
            files.Add(prefix + "voices/jp.json", Store.Bytes(new JObject { ["clips"] = clips }));
        foreach (var (locale, lines) in captions.Where(kv => kv.Value.Count > 0))
            files.Add(prefix + "subtitles/" + locale + ".json", Store.Bytes(new JObject { ["lines"] = lines,
                ["script"] = new JArray(), ["actions"] = new JArray() }));
    }

    internal void Run(string windows)
    {
        WindowsBundles bundles = null;
        SourceInventory.Separate(baseline.Root, root);
        SourceInventory.Fresh(root);
        ReadPortraits(windows);
        var music = (JArray)baseline.Current.Document("music.json")["tracks"];
        foreach (var row in rows.Where(x => (bool?)x["conflict"] != true))
        {
            string id = Number(row["id"]?.ToString(), "id").ToString();
            var report = (JObject)(details["Home/" + id] = new JObject());
            if ((bool)row["installed"])
            {
                if (row["missingLanguages"] is JArray || row["missingMusic"] != null || (bool?)row["missingPortrait"] == true ||
                    Directory.Exists(Under(cache, "local/voices/" + id)))
                    Supplement(row, report, music);
                if (report.Count == 0) details.Remove("Home/" + id);
                continue;
            }
            string prefab = Text(row["prefab"], "prefab");
            string[] ids;
            if (windows == "-") { report["missing"] = "未提供 Windows 演出文件"; continue; }
            bundles ??= new WindowsBundles(windows, baseline);
            try { ids = bundles.Resolve(prefab); }
            catch (InvalidDataException e) { report["missing"] = e.Message; Console.WriteLine($"{id}: {e.Message}"); continue; }
            string prefix = "scenes/home/" + id + "/";
            var all = ids.Select(cab => Include(bundles.FileOf(cab), "bundle-" + cab.Substring(4), "bundle", cab)).ToList();
            var card = new JObject { ["kind"] = "home", ["id"] = id, ["prefab"] = prefab, ["developer"] = row["dev"],
                ["names"] = row["names"], ["aliases"] = new JArray(), ["school"] = Group("school", row["school"]),
                ["club"] = Group("club", row["club"]), ["portraits"] = new JArray() };
            var data = new JObject { ["card"] = card, ["main"] = all.Last(), ["dependencies"] = new JArray(all.SkipLast(1)),
                ["additional"] = new JArray(), ["thumbnail"] = Portrait(row, report) };
            AttachTrack(row, data, report, music);
            files.Add(prefix + "scene.json", Store.Bytes(data));
            Dialogue(prefix, row, report);
            AddVoices(row, prefix, report);
            Console.WriteLine($"{id} {prefab} {report.ToString(Newtonsoft.Json.Formatting.None)}");
        }
        Layout();
        Store.Create(root, "preparation.json", Store.Bytes(details));
        if (files.Count == 0) { Console.WriteLine("没有可制作的场景变更，缺项见 preparation.json。"); return; }
        files.Add("assets.json", Store.Bytes(assets));
        files.Add("music.json", Store.Bytes(new JObject { ["tracks"] = tracks }));
        files.Add("artwork.json", Store.Bytes(new JObject { ["covers"] = new JArray(), ["portraits"] = new JArray(), ["schools"] = new JArray() }));
        Store.Publish(root, "prepared", files, null);
        Console.WriteLine($"Verified: {Library.Open(root).Scenes.Count} scenes");
    }
}
