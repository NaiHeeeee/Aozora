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
using LumaDeck;
using Newtonsoft.Json.Linq;

internal static class DialogTests
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    static void CheckFixture()
    {
        var dialog = new DialogData(JObject.Parse(@"{
          'events': [
            {'id':'first','group':5,'line':1,'ms':{'jp':700,'gl':600,'cn':411}},
            {'id':'second','group':5,'line':2,'ms':{'jp':800,'gl':610,'cn':422}},
            {'id':'fx','sound':true,'optional':true}
          ], 'actions':[{'name':'Talk_05_M','group':5,'count':2}]}"));
        JObject Captions(string first, string second) => new()
        {
            ["lines"] = new JArray(
                new JObject { ["event"] = "first", ["text"] = first == null ? JValue.CreateNull() : new JValue(first), ["ms"] = 500 },
                new JObject { ["event"] = "second", ["text"] = second == null ? JValue.CreateNull() : new JValue(second), ["ms"] = 500 }),
            ["script"] = new JArray()
        };
        JObject Voices(string first, string second) => new()
        {
            ["clips"] = new JArray(
                new JObject { ["event"] = "first", ["cue"] = "a_memoriallobby_5_1", ["asset"] = first == null ? JValue.CreateNull() : new JValue(first) },
                new JObject { ["event"] = "second", ["cue"] = "a_memoriallobby_5_2", ["asset"] = second == null ? JValue.CreateNull() : new JValue(second) },
                new JObject { ["event"] = "fx", ["cue"] = "a_memoriallobby_2_sfx", ["asset"] = null })
        };
        var files = new Dictionary<string, JObject>
        {
            ["voices/jp.json"] = Voices("jp1", null),
            ["voices/gl.json"] = Voices(null, "gl2"),
            ["subtitles/ja.json"] = Captions("J1", "J2"),
            ["subtitles/ko.json"] = Captions("K1", null),
            ["subtitles/en.json"] = Captions(null, "E2"),
            ["subtitles/zh-Hans.json"] = Captions("一", "二"),
            ["subtitles/zh-Hant.json"] = Captions("T1", null)
        };
        var physical = new string('e', 64) + ".ogg";
        DialogData.Recordings Recordings(string set) => dialog.ReadVoices(files.GetValueOrDefault("voices/" + set + ".json"), _ => physical);
        Dictionary<(int,int), (string text,int ms)> Rows(string locale, string set = "jp") =>
            dialog.ReadCaptions(files.GetValueOrDefault("subtitles/" + locale + ".json"), set, out _, out _);
        var en = Rows("en", "cn");
        Check(en.Count == 1 && en[(5, 2)] == ("E2", 422), "Missing translations must not shift the next line");
        Check(Rows("ja", "gl")[(5, 1)] == ("J1", 600), "Independent timing and locale");
        Check(Rows("ko")[(5, 1)] == ("K1", 700), "Korean column");
        Check(Rows("zh-Hans")[(5, 2)] == ("二", 800), "CN column");
        Check(Rows("zh-Hant")[(5, 1)] == ("T1", 700), "TW column");
        Check(!files.ContainsKey("subtitles/th.json") && Rows("th").Count == 0, "No language substitution");
        Check(!files.ContainsKey("voices/cn.json") && Recordings("jp").Files.Count == 1 &&
            Recordings("jp").Map.Count == 0 && Recordings("gl").Map.Count == 0, "Incomplete voice sets stay isolated");
        files["voices/jp.json"] = Voices("jp1", "jp2");
        files["voices/gl.json"] = Voices("gl1", "gl2");
        Check(Recordings("gl").Map.Count == 2, "Missing standalone effect is optional");
        var first = Recordings("jp");
        Check(first.Dialogue.SequenceEqual(new[] { physical, physical }) && first.Map.Count == 2 &&
            first.Map["a_memoriallobby_5_1"] == physical && first.Map["a_memoriallobby_5_2"] == physical &&
            (string)files["voices/jp.json"]["clips"][0]["asset"] != (string)files["voices/jp.json"]["clips"][1]["asset"],
            "Independent cues and ordered asset IDs may resolve to a single physical file");
        files["voices/jp.json"]["clips"][2]["asset"] = "effect";
        Check(Library.ResolveVoice(Recordings("jp").Map, "A_MemorialLobby_2_SFX") == physical &&
            Library.ResolveVoice(Recordings("gl").Map, "A_MemorialLobby_2_SFX") == null,
            "A restored effect is local to its own language");
        var jp = files["voices/jp.json"];
        ((JArray)jp["clips"]).Add(jp["clips"][0].DeepClone());
        Check(Recordings("jp").Dialogue.Count == 3, "Repeated triggers must not collapse");
        jp["clips"][0]["event"] = "absent";
        try { Recordings("jp"); throw new Exception("Dangling event accepted"); }
        catch (InvalidDataException) { }

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["A_MemorialLobby_3"] = "single", ["A_MemorialLobby_1_1"] = "part1",
            ["A_MemorialLobby_1_2"] = "part2", ["A_MemorialLobby_2_SFX"] = "effect"
        };
        Check(Library.ResolveVoice(map, "Sound/a_memoriallobby_1_2.ogg") == "part2", "Direct event");
        Check(Library.ResolveVoice(map, "B_MemorialLobby_3_1") == "single", "Unique single file");
        Check(Library.ResolveVoice(map, "B_MemorialLobby_1") == null, "Ambiguous group");
        Check(Library.ResolveVoice(map, "B_MemorialLobby_1_2") == "part2", "Renamed character");
        map.Add("C_MemorialLobby_1_2", "other");
        Check(Library.ResolveVoice(map, "B_MemorialLobby_1_2") == null, "Ambiguous alias");
        Check(!Library.TryVoiceKey("A_MemorialLobby_2_SFX", out _, out _)
            && Library.ResolveVoice(map, "a_memoriallobby_2_sfx") == "effect", "SFX cannot consume dialogue");
        Check(Library.TryVoiceKey("Sound/A_MemorialLobby_0", out int group, out int line)
            && group == 0 && line == 1, "Opening cue");
    }

    static void CheckCaptionRanges()
    {
        var rows = new Dictionary<(int, int), (string, int)>
        {
            [(1, 3)] = ("C", 1000), [(1, 1)] = ("A", 1000), [(1, 2)] = ("B", 1000),
            [(1, 4)] = ("D", 1000), [(2, 1)] = ("X", 900)
        };
        var cues = new SortedDictionary<int, double> { [1] = 5, [2] = 6, [3] = 7.9 };
        (int, int) Range(int n) => Library.CaptionRange(rows, 1, n, cues);
        Check(Range(1) == (1, 1) && Range(2) == (2, 3) && Range(3) == (4, 4), "Nearest local interval");
        Check(Range(0) == (0, 0) && Range(4) == (0, 0), "Unknown event");
        Check(Library.CaptionRange(rows, 2, 2, cues) == (0, 0), "Extra speech cannot restart a caption");
        cues[2] = 50;
        cues[3] = 60;
        Check(Range(1) == (1, 2) && Range(2) == (3, 3) && Range(3) == (4, 4), "Reserve remaining rows");
        cues[3] = 50;
        Check(Range(1) == (1, 1), "Equal event times");
        cues[3] = 40;
        Check(Range(1) == (1, 1), "Out-of-order event times");
        cues.Remove(2);
        Check(Range(1) == (1, 1) && Range(3) == (3, 3), "Missing event number");
        cues.Remove(3);
        Check(Range(1) == (1, 4), "Single cue owns all caption rows");
        rows.Remove((1, 2));
        Check(Range(1) == (1, 1) && Range(2) == (0, 0) && Range(3) == (3, 3), "Translation gap");
        Check(Library.CaptionRange(rows, 1, 3, null) == (3, 3), "No event timing");
    }

    public static void Run(string source)
    {
        CheckFixture();
        CheckCaptionRanges();
        if (source == null) return;
        var lib = Library.Open(source);
        var inventory = lib.Scenes.Where(s => !s.Scenario).Select(lib.DialogLanguages)
            .GroupBy(d => string.Concat(d.voices.Select(v => (int)v)) + "/" + string.Concat(d.captions.Select(c => (int)c)))
            .ToDictionary(g => g.Key, g => g.Count());
        Check(inventory.Values.Sum() == lib.Scenes.Count(x => !x.Scenario), "Each home belongs to one language group");
        Console.WriteLine($"Dialog choices {inventory.Values.Sum()} homes, {inventory.Count} combinations");
        foreach (var scene in lib.Scenes) lib.ValidateDialog(scene);
        foreach (var voice in Enum.GetValues<VoiceSource>())
        {
            int count = 0, effects = 0;
            foreach (var scene in lib.Scenes)
            {
                var map = lib.VoiceMap(scene, voice, out var order);
                var clips = lib.ReadSceneFile(scene, "voices/" + Library.VoiceSet(voice) + ".json")?["clips"];
                if (map.Count == 0)
                {
                    Check(order.opening.Length == 0 && order.dialogue.Length == 0, "Missing voice order " + scene.Key);
                    continue;
                }
                var events = lib.ReadSceneFile(scene, "dialogue.json")["events"].ToDictionary(e => (string)e["id"]);
                var available = clips.Where(c => c["asset"]?.Type == JTokenType.String);
                IEnumerable<string> Group(bool opening) => available.Where(c =>
                {
                    var e = events[(string)c["event"]];
                    return (bool?)e["sound"] != true && ((int)e["group"] == 0) == opening;
                }).Select(c => map[(string)c["cue"]]);
                Check(order.opening.SequenceEqual(Group(true)) && order.dialogue.SequenceEqual(Group(false)),
                    "Voice playback order " + scene.Key);
                foreach (var pair in map)
                {
                    Check(Library.ResolveVoice(map, "Sound/" + pair.Key.ToUpperInvariant()) == pair.Value, "Cue " + scene.Id);
                    if (!Library.TryVoiceKey(pair.Key, out _, out _)) effects++;
                    count++;
                }
            }
            Console.WriteLine($"Voice keys {voice}: {count} files, {effects} non-dialogue keys");
        }
    }
}
