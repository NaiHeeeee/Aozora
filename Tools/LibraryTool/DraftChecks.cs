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
    internal static class DraftChecks
    {
        internal static void Validate(Catalog active, SortedDictionary<string, byte[]> files)
        {
            foreach (var (name, digest) in active.Files)
            {
                bool voice = name.Contains("/voices/", StringComparison.Ordinal);
                if (!voice && !name.Contains("/subtitles/", StringComparison.Ordinal)) continue;
                Require(files.TryGetValue(name, out var bytes), "草稿遗漏清单 " + name);
                if (Hash(bytes) == digest) continue;
                try
                {
                    var before = active.Document(name);
                    var after = Read(bytes);
                    string folder = voice ? "/voices/" : "/subtitles/";
                    string dialogue = name.Substring(0, name.IndexOf(folder, StringComparison.Ordinal)) + "/dialogue.json";
                    var original = active.Document(dialogue);
                    var edited = files.TryGetValue(dialogue, out var data) ? Read(data) : original;
                    if (voice) CheckVoices(before, after, original, edited);
                    else CheckCaptions(before, after, original, edited);
                }
                catch (InvalidDataException e) { throw new InvalidDataException(name + " " + e.Message, e); }
            }
        }

        static JObject Read(byte[] bytes)
        {
            using var reader = new JsonTextReader(new StringReader(Utf8.GetString(bytes))) { DateParseHandling = DateParseHandling.None };
            return JObject.Load(reader);
        }

        static void CheckVoices(JObject before, JObject after, JObject original, JObject edited)
        {
            static (string id, string cue) Key(JObject clip) =>
                (Text(clip["event"], "event"), Text(clip["cue"], "cue").ToUpperInvariant());
            static bool HasAudio(JObject clip) => !string.IsNullOrWhiteSpace((string)clip["asset"]);

            var retained = DialogData.Array(after, "clips").Where(HasAudio).Select(Key).ToHashSet();
            foreach (var clip in DialogData.Array(before, "clips").Where(HasAudio))
                Require(retained.Contains(Key(clip)), $"配音 {clip["event"]} / {clip["cue"]} 已遗漏或置空，请保留事件和 cue 并指定录音 asset。");
            // A missing required clip disables the entire voice set in the player.
            if (new DialogData(original).ReadVoices(before, _ => "").Map.Count > 0)
                Require(new DialogData(edited).ReadVoices(after, _ => "").Complete, "新增必需配音缺少 asset，将停用整套配音，请补全录音。");
        }

        static void CheckCaptions(JObject before, JObject after, JObject original, JObject edited)
        {
            var current = Captions(after, edited);
            foreach (var (id, prior) in Captions(before, original))
            {
                Require(current.TryGetValue(id, out var next), $"字幕 {id} 已遗漏或置空，请保留 lines 中的事件和正文。");
                if (string.IsNullOrWhiteSpace(prior.display)) continue;
                Require(!string.IsNullOrWhiteSpace(next.display),
                    $"字幕 {id} 的显示内容已清空，请检查 actions、page 和 script。");
                Require(prior.text == next.text || prior.display != next.display,
                    $"字幕 {id} 正文已修改但显示内容未变，请同步修改 actions 或 page 中 show 指向的 script 文本或 replacement。");
            }
        }

        static Dictionary<string, (string text, string display)> Captions(JObject file, JObject dialogue)
        {
            var result = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
            var script = DialogData.Script(file);
            var actions = DialogData.Array(file, "actions").ToDictionary(a => DialogData.Number(a, "group"));
            foreach (var row in DialogData.Array(file, "lines"))
            {
                string text = (string)row["text"];
                if (string.IsNullOrWhiteSpace(text)) continue;
                string id = Text(row["event"], "event");
                var slot = DialogData.Array(dialogue, "events").FirstOrDefault(e => (string)e["id"] == id);
                Require(slot != null, "字幕引用了未知事件 " + id);
                var bindings = Bindings(row["page"] as JObject).ToList();
                string display = text;
                // Action screens take precedence over per-cue pages. A screen may combine multiple rows.
                if (actions.TryGetValue(DialogData.Number(slot, "group"), out var action))
                {
                    var screens = DialogData.Array(action, "screens").SelectMany(s => Bindings(s["page"] as JObject)).ToList();
                    var shows = bindings.Select(b => DialogData.Number(b, "show")).ToHashSet();
                    bindings = screens.Where(b => shows.Contains(DialogData.Number(b, "show"))).ToList();
                    if (bindings.Count == 0) bindings = screens;
                    display = "";
                }
                if (bindings.Count > 0)
                    display = string.Join("\n", bindings.Select(b => CaptionPage.Line.Read(b, script).Text));
                Require(result.TryAdd(id, (text, display)), "字幕事件重复 " + id);
            }
            return result;
        }

        static IEnumerable<JObject> Bindings(JObject page)
        {
            for (; page != null; page = page["next"] as JObject)
            {
                yield return DialogData.Object(page["top"]);
                if (page["bottom"] != null) yield return DialogData.Object(page["bottom"]);
            }
        }
    }
}
