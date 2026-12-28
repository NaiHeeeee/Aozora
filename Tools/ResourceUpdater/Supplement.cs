// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools;

internal sealed partial class Prepare
{
    readonly Dictionary<string, List<string>> themes = new(StringComparer.OrdinalIgnoreCase);

    void AttachTrack(JToken row, JObject scene, JObject report, JArray music)
    {
        var id = (string)row["music"];
        var track = music.FirstOrDefault(x => (string)x["id"] == id);
        if (track != null)
        {
            string key = (string)track["asset"];
            Include(baseline.Current.Asset(key, "audio").Resolve(baseline.Root, true), key, "audio");
            if (!tracks.Any(t => (string)t["id"] == id)) tracks.Add(track);
            scene["music"] = id;
            return;
        }
        var info = musicInfo.SingleOrDefault(t => (string)t["id"] == id);
        string name = (string)info?["path"]?.First;
        if (name == null || !name.StartsWith("Audio/BGM/", StringComparison.Ordinal) ||
            !themes.TryGetValue(Path.GetFileName(name), out var available))
        {
            report["missingMusic"] = row["music"];
            report["expectedFile"] = name;
            return;
        }
        var files = available.GroupBy(p => { using var input = File.OpenRead(p); return Hash(input); }).ToArray();
        if (files.Length > 1) { report["musicConflict"] = name; return; }
        string path = available.First();
        AudioCheck.Decode(path);
        string asset = Include(path, "music-" + id, "audio");
        if (!tracks.Any(t => (string)t["id"] == id))
            tracks.Add(new JObject { ["id"] = id, ["asset"] = asset, ["title"] = Path.GetFileName(name),
                ["author"] = "", ["gain"] = info["volume"].First, ["loopStart"] = info["loop_start_time"].First,
                ["loopEnd"] = info["loop_end_time"].First, ["loopTransition"] = info["loop_transtion_time"].First,
                ["loopOffset"] = info["loop_offset_time"].First });
        scene["music"] = id;
        report["localTrack"] = Path.GetFileName(path);
    }

    // A translation may only fill an absent file. Keep all existing Japanese page and voice timing.
    void AddSubtitles(JToken row, JObject report, SceneInfo scene)
    {
        var original = baseline.Current.Document(scene.Prefix + "subtitles/ja.json");
        if (original == null) { report["missing"] = "没有可对照的日文对白"; return; }
        var jp = original["lines"].ToDictionary(x => (string)x["event"]);
        var actions = baseline.Current.Document(scene.Prefix + "dialogue.json")["actions"];
        var added = new JObject();
        var skipped = new JArray();
        foreach (var language in row["missingLanguages"].Values<string>())
        {
            string set = language == "zh-Hans" ? "cn" : "gl";
            string field = language switch { "zh-Hant" => "tw", "zh-Hans" => "cn", "ko" => "kr", _ => language };
            var lines = new JArray();
            var seen = new HashSet<string>();
            foreach (var entry in dialogues[set][(long)row["character"]].OrderBy(x => (int)x["display_order"]))
            {
                string key = $"g{entry["group_id"]}.d{entry["display_order"]}";
                string text = (string)entry["localize_" + field];
                string animation = (string)entry["animation_name"];
                if (!jp.TryGetValue(key, out var source) || !seen.Add(key) || string.IsNullOrWhiteSpace(text) ||
                    (string)source["text"] != (string)entry["localize_jp"] || (int?)source["ms"] != (int?)entry["duration"] ||
                    !string.IsNullOrWhiteSpace(animation) && !actions.Any(a => (string)a["name"] == animation &&
                        (int?)a["group"] == (int?)entry["group_id"]))
                {
                    lines.Clear();
                    break;
                }
                lines.Add(new JObject { ["event"] = key, ["text"] = text, ["ms"] = source["ms"] });
            }
            if (lines.Count == 0 || lines.Count != jp.Count) { skipped.Add(language); continue; }
            files.Add(scene.Prefix + "subtitles/" + language + ".json", Store.Bytes(new JObject
                { ["lines"] = lines, ["script"] = new JArray(), ["actions"] = new JArray() }));
            added[language] = lines.Count;
        }
        if (skipped.Count > 0) report["unaligned"] = skipped;
        if (added.Count == 0) return;
        report["subtitles"] = added;
        Console.WriteLine($"{scene.Key} subtitles: {added.ToString(Newtonsoft.Json.Formatting.None)}");
    }

    // Only import a complete set matching a known cue map and regional timing.
    bool AddVoices(JToken row, string prefix, JObject report)
    {
        string root = Under(cache, "local/voices/" + row["id"]);
        if (!Directory.Exists(root)) return false;
        JObject Read(string name) => files.TryGetValue(prefix + name, out var bytes)
            ? ReadJson(new MemoryStream(bytes), name) : baseline.Current.Document(prefix + name);
        var events = Read("dialogue.json")?["events"].ToDictionary(e => (string)e["id"]);
        var template = Catalog.VoiceSets.Select(set => Read($"voices/{set}.json")?["clips"] as JArray)
            .FirstOrDefault(c => c?.Count > 0 && c.All(x => x["asset"]?.Type == JTokenType.String));
        bool changed = false;
        foreach (string set in row["regions"].Values<string>().Where(Catalog.VoiceSets.Contains))
        {
            string folder = Under(root, set), name = $"voices/{set}.json";
            if (!Directory.Exists(folder) || Read(name) != null) continue;
            var paths = Directory.EnumerateFiles(folder, "*.ogg").ToDictionary(
                Path.GetFileNameWithoutExtension, p => Under(folder, Path.GetFileName(p)), StringComparer.OrdinalIgnoreCase);
            if (template == null || events == null || !template.All(c =>
                events.TryGetValue((string)c["event"], out var e) && e["ms"]?[set]?.Type == JTokenType.Integer))
            {
                report["unalignedVoice-" + set] = "缺少可核对的配音事件或该区服的时间表";
                continue;
            }
            var cues = template.Values<string>("cue").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var missing = cues.Where(cue => !paths.ContainsKey(cue)).ToArray();
            if (missing.Length != 0) { report["missingVoice-" + set] = new JArray(missing); continue; }
            try { foreach (var cue in cues) AudioCheck.Decode(paths[cue]); }
            catch (InvalidDataException e) { report["invalidVoice-" + set] = e.Message; continue; }
            var clips = (JArray)template.DeepClone();
            foreach (var clip in clips)
            {
                string cue = ((string)clip["cue"]).ToLowerInvariant();
                clip["asset"] = Include(paths[cue], $"voice-{row["id"]}-{set}-{cue}", "audio");
            }
            files.Add(prefix + name, Store.Bytes(new JObject { ["clips"] = clips }));
            report["addedVoice-" + set] = clips.Count;
            changed = true;
        }
        return changed;
    }

    void Supplement(JToken row, JObject report, JArray music)
    {
        var scene = baseline.Find("Home/" + row["id"]);
        if (row["missingLanguages"] is JArray) AddSubtitles(row, report, scene);
        var data = baseline.SceneDocument(scene);
        bool missing = data["music"] == null && row["missingMusic"] != null;
        if (missing) AttachTrack(row, data, report, music);
        bool attached = missing && data["music"] != null;
        string previous = (string)data["thumbnail"];
        string portrait = null;
        if ((bool?)row["missingPortrait"] == true && scene.PortraitPaths.Count == 0 &&
            (previous == null || previous == "cover-" + scene.Id))
            portrait = Portrait(row, report);
        bool voiced = AddVoices(row, scene.Prefix, report);
        if (report["subtitles"] == null && !attached && !voiced && portrait == null) return;
        foreach (var file in Catalog.SceneFiles)
        {
            string rel = scene.Prefix + file;
            if (!baseline.Current.Files.TryGetValue(rel, out var digest)) continue;
            var bytes = File.ReadAllBytes(Under(baseline.Current.Directory, rel));
            Require(Hash(bytes) == digest, "本地清单发生变化 " + rel);
            files.Add(rel, bytes);
        }
        foreach (var obj in baseline.SceneAssets(scene))
            if (portrait == null || obj.Id != previous) Include(obj.Resolve(baseline.Root), obj.Id, obj.Kind, obj.UnityId);
        if (portrait != null) data["thumbnail"] = portrait;
        if (attached || portrait != null && portrait != previous) files[scene.Prefix + "scene.json"] = Store.Bytes(data);
        string track = (string)data["music"];
        if (track != null && !tracks.Any(t => (string)t["id"] == track))
            tracks.Add(baseline.Current.Document("music.json")["tracks"].Single(t => (string)t["id"] == track));
    }
}
