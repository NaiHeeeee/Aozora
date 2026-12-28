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
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace LumaDeck
{
    public enum CaptionLanguage { Japanese, Korean, English, Thai, TraditionalChinese, SimplifiedChinese }

    // Display lines and clips share event IDs but need not be one-to-one.
    internal sealed class DialogData
    {
        readonly Dictionary<string, (int group, int line, JObject ms, bool optional)> events = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, (int group, int count)> Tracks = new(StringComparer.Ordinal);

        internal static JObject Object(JToken token) =>
            token as JObject ?? throw new InvalidDataException("Invalid dialogue object");

        internal static IEnumerable<JObject> Array(JObject file, string field) =>
            (file[field] as JArray ?? throw new InvalidDataException("Missing dialogue array " + field)).Select(Object);

        internal static string Text(JObject row, string field) =>
            row[field]?.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)row[field])
                ? (string)row[field] : throw new InvalidDataException("Missing dialogue field " + field);

        internal static int Number(JObject row, string field, bool signed = false)
        {
            if (row[field]?.Type != JTokenType.Integer || !int.TryParse((string)row[field], NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out int n) || (!signed && n < 0))
                throw new InvalidDataException("Invalid dialogue number " + field);
            return n;
        }

        internal DialogData(JObject data)
        {
            if (data == null) return;
            var slots = new HashSet<(int, int)>();
            foreach (var e in Array(data, "events"))
            {
                var id = Text(e, "id");
                bool sound = (bool?)e["sound"] ?? false;
                int group = sound ? -1 : Number(e, "group"), line = sound ? 0 : Number(e, "line");
                if (!sound && (line == 0 || !slots.Add((group, line))))
                    throw new InvalidDataException("Invalid dialogue slot " + id);
                JObject ms = e["ms"] == null ? null : Object(e["ms"]);
                if (ms != null)
                    foreach (var p in ms.Properties()) Number(ms, p.Name);
                if (!events.TryAdd(id, (group, line, ms, sound && (bool?)e["optional"] == true)))
                    throw new InvalidDataException("Duplicate dialogue event " + id);
            }
            foreach (var a in Array(data, "actions"))
            {
                string name = Text(a, "name");
                int group = Number(a, "group"), count = Number(a, "count");
                if (count == 0 || !slots.Contains((group, count)))
                    throw new InvalidDataException("Missing dialogue action " + name);
                if (!Tracks.TryAdd(name, (group, count))) Tracks[name] = default;
            }
        }

        (int group, int line, JObject ms, bool optional) Lookup(JObject row)
        {
            string id = Text(row, "event");
            return events.TryGetValue(id, out var slot) ? slot :
                throw new InvalidDataException("Unknown dialogue event " + id);
        }

        internal sealed class Recordings
        {
            internal readonly List<string> Files = new(), Opening = new(), Dialogue = new();
            internal readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase);
            internal bool Complete = true;
        }

        internal Recordings ReadVoices(JObject file, Func<string, string> resolve)
        {
            var result = new Recordings();
            if (file == null) return result;
            foreach (var r in Array(file, "clips"))
            {
                var slot = Lookup(r);
                var cue = Text(r, "cue");
                if (r["asset"]?.Type == JTokenType.Null)
                {
                    if (!slot.optional) result.Complete = false;
                    continue;
                }
                string path = resolve(Text(r, "asset"));
                if (!result.Map.TryAdd(cue, path) && result.Map[cue] != path)
                    throw new InvalidDataException("Ambiguous dialogue cue " + cue);
                // Playback order is by declaration. Separate cues can share one physical audio file.
                result.Files.Add(path);
                if (slot.group == 0) result.Opening.Add(path);
                else if (slot.group > 0) result.Dialogue.Add(path);
            }
            if (!result.Complete)
            {
                result.Map.Clear();
                result.Opening.Clear();
                result.Dialogue.Clear();
            }
            return result;
        }

        internal static IReadOnlyList<OpeningCommand> Script(JObject file) => file == null
            ? System.Array.Empty<OpeningCommand>() : Array(file, "script").Select(r => new OpeningCommand(r)).ToArray();

        internal Dictionary<(int group, int line), (string text, int ms)> ReadCaptions(
            JObject file, string set, out Dictionary<(int group, int line), CaptionPage> pages,
            out Dictionary<(int group, int line), (string text, int ms)> cueRows,
            Dictionary<int, CaptionPage.Sequence> sequences = null, bool layout = true)
        {
            var rows = new Dictionary<(int, int), (string, int)>();
            pages = new();
            cueRows = set == "jp" ? rows : new();
            sequences?.Clear();
            if (file == null) return rows;
            var script = layout ? Script(file) : null;
            var seen = new HashSet<(int,int)>();
            foreach (var row in Array(file, "lines"))
            {
                var slot = Lookup(row);
                var key = (slot.group, slot.line);
                if (slot.group < 0 || !seen.Add(key)) throw new InvalidDataException("Invalid subtitle event");
                if (row["text"]?.Type == JTokenType.Null) continue;
                string text = Text(row, "text");
                int fallback = Number(row, "ms");
                rows.Add(key, (text, (int?)slot.ms?[set] ?? fallback));
                // The displayed budget follows the voice, cue spacing follows the animation.
                if (set != "jp") cueRows.Add(key, (text, (int?)slot.ms?["jp"] ?? fallback));
                if (layout && row["page"] != null) pages.Add(key, CaptionPage.Read(Object(row["page"]), script));
            }
            if (sequences != null)
            {
                foreach (var action in Array(file, "actions"))
                {
                    int group = Number(action, "group");
                    if (!seen.Contains((group, 1)) || !sequences.TryAdd(group, CaptionPage.ReadSequence(action, script)))
                        throw new InvalidDataException("Invalid subtitle action " + group);
                }
            }
            return rows;
        }
    }

    public sealed partial class Library
    {
        internal static string VoiceSet(VoiceSource source) => source switch
        {
            VoiceSource.JpWindows => "jp",
            VoiceSource.GlWindows => "gl",
            VoiceSource.CnAndroid => "cn",
            _ => throw new ArgumentOutOfRangeException(nameof(source))
        };

        internal static string SubtitleFile(CaptionLanguage language) => language switch
        {
            CaptionLanguage.Japanese => "subtitles/ja.json",
            CaptionLanguage.Korean => "subtitles/ko.json",
            CaptionLanguage.English => "subtitles/en.json",
            CaptionLanguage.Thai => "subtitles/th.json",
            CaptionLanguage.TraditionalChinese => "subtitles/zh-Hant.json",
            CaptionLanguage.SimplifiedChinese => "subtitles/zh-Hans.json",
            _ => throw new ArgumentOutOfRangeException(nameof(language))
        };

        DialogData Dialog(SceneInfo item) => new(ReadSceneFile(item, "dialogue.json"));

        DialogData.Recordings Recordings(SceneInfo item, VoiceSource source, DialogData data) =>
            data.ReadVoices(ReadSceneFile(item, "voices/" + VoiceSet(source) + ".json"), id => AssetPath(item, id, "audio"));

        public string[] Voices(SceneInfo item) => Voices(item, VoiceSource.JpWindows);

        public string[] Voices(SceneInfo item, VoiceSource source) => Recordings(item, source, Dialog(item)).Files.ToArray();

        public Dictionary<string, string> VoiceMap(SceneInfo item, VoiceSource source) =>
            VoiceMap(item, source, out _);

        public Dictionary<string, string> VoiceMap(SceneInfo item, VoiceSource source,
            out (string[] opening, string[] dialogue) order)
        {
            var clips = Recordings(item, source, Dialog(item));
            order = (clips.Opening.ToArray(), clips.Dialogue.ToArray());
            return clips.Map;
        }

        public void ValidateDialog(SceneInfo item)
        {
            var data = Dialog(item);
            foreach (VoiceSource voice in Enum.GetValues(typeof(VoiceSource)))
                Recordings(item, voice, data);
            foreach (CaptionLanguage language in Enum.GetValues(typeof(CaptionLanguage)))
                data.ReadCaptions(ReadSceneFile(item, SubtitleFile(language)), "jp", out _, out _, new());
        }

        public (VoiceSource[] voices, CaptionLanguage[] captions) DialogLanguages(SceneInfo item)
        {
            var data = Dialog(item);
            bool HasVoice(VoiceSource source) => Recordings(item, source, data).Map.Count > 0;
            bool HasCaption(CaptionLanguage language) =>
                data.ReadCaptions(ReadSceneFile(item, SubtitleFile(language)), "jp", out _, out _, layout: false).Count > 0;
            return (((VoiceSource[])Enum.GetValues(typeof(VoiceSource))).Where(HasVoice).ToArray(),
                ((CaptionLanguage[])Enum.GetValues(typeof(CaptionLanguage))).Where(HasCaption).ToArray());
        }

        public Dictionary<(int group, int line), (string text, int ms)> Captions(
            SceneInfo item, CaptionLanguage language, VoiceSource voice = VoiceSource.JpWindows)
            => Dialog(item).ReadCaptions(ReadSceneFile(item, SubtitleFile(language)), VoiceSet(voice), out _, out _, layout: false);

        public Dictionary<(int group, int line), (string text, int ms)> Captions(
            SceneInfo item, CaptionLanguage language, VoiceSource voice,
            out Dictionary<(int group, int line), CaptionPage> pages,
            Dictionary<string, (int group, int count)> tracks = null)
            => Captions(item, language, voice, out pages, out _, tracks);

        public Dictionary<(int group, int line), (string text, int ms)> Captions(
            SceneInfo item, CaptionLanguage language, VoiceSource voice,
            out Dictionary<(int group, int line), CaptionPage> pages,
            out Dictionary<(int group, int line), (string text, int ms)> cueRows,
            Dictionary<string, (int group, int count)> tracks = null,
            Dictionary<int, CaptionPage.Sequence> sequences = null)
        {
            var data = Dialog(item);
            if (tracks != null)
            {
                tracks.Clear();
                foreach (var pair in data.Tracks) tracks.Add(pair.Key, pair.Value);
            }
            return data.ReadCaptions(ReadSceneFile(item, SubtitleFile(language)), VoiceSet(voice), out pages, out cueRows, sequences);
        }

        public static (int first, int last) CaptionRange(
            Dictionary<(int group, int line), (string text, int ms)> rows,
            int group, int voiceLine, SortedDictionary<int, double> voiceTimes)
        {
            var direct = voiceLine > 0 && rows.ContainsKey((group, voiceLine)) ? (voiceLine, voiceLine) : (0, 0);
            if (voiceTimes == null || voiceTimes.Count == 0) return direct;
            int count = rows.Keys.Count(key => key.group == group);
            if (count == voiceTimes.Count || count <= 1) return direct;

            // Missing translations or incomplete event sequences must not shift later lines.
            for (int i = 1; i <= count; i++)
                if (!rows.TryGetValue((group, i), out var row) || row.ms <= 0) return direct;
            double previous = double.NegativeInfinity;
            for (int i = 1; i <= voiceTimes.Count; i++)
            {
                if (!voiceTimes.TryGetValue(i, out double time) || double.IsNaN(time)
                    || double.IsInfinity(time) || time <= previous) return direct;
                previous = time;
            }
            if (voiceLine < 1 || voiceLine > voiceTimes.Count) return (0, 0);

            // Several numbered clips can share a single displayed row. Only the first starts that row.
            if (count < voiceTimes.Count)
            {
                int start = 1;
                for (int row = 1; row <= count; row++)
                {
                    if (voiceLine == start) return (row, row);
                    if (row == count) break;
                    double target = voiceTimes[start] + rows[(group, row)].ms / 1000d;
                    int next = start + 1;
                    int limit = voiceTimes.Count - (count - row - 1);
                    while (next < limit && Math.Abs(voiceTimes[next + 1] - target) < Math.Abs(voiceTimes[next] - target))
                        next++;
                    start = next;
                }
                return (0, 0);
            }

            int first = 1;
            for (int i = 1; i < voiceTimes.Count; i++)
            {
                double gap = (voiceTimes[i + 1] - voiceTimes[i]) * 1000;
                int limit = count - (voiceTimes.Count - i);
                int last = first;
                double elapsed = rows[(group, first)].ms;
                while (last < limit)
                {
                    double next = elapsed + rows[(group, last + 1)].ms;
                    if (Math.Abs(next - gap) >= Math.Abs(elapsed - gap)) break;
                    elapsed = next;
                    last++;
                }
                if (i == voiceLine) return (first, last);
                first = last + 1;
            }
            return (first, count);
        }

        private static readonly Regex VoiceName = new(
            @"\A[a-z0-9_-]+_memoriallobby_([0-9]{1,3})(?:_([0-9]{1,3}))?\z",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static string VoiceStem(string cue)
        {
            if (string.IsNullOrEmpty(cue)) return "";
            if (cue.StartsWith("Sound/", StringComparison.OrdinalIgnoreCase)) cue = cue.Substring(6);
            return cue.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase) ? cue.Substring(0, cue.Length - 4) : cue;
        }

        public static bool TryVoiceKey(string cue, out int group, out int line)
        {
            var match = VoiceName.Match(VoiceStem(cue));
            group = line = 0;
            if (!match.Success) return false;
            group = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            line = match.Groups[2].Success ? int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) : 1;
            return true;
        }

        public static string ResolveVoice(Dictionary<string, string> map, string cue)
        {
            string name = VoiceStem(cue);
            if (map.TryGetValue(name, out string path)) return path;
            if (!TryVoiceKey(name, out int group, out int line)) return null;
            // Some prefabs and their files have different character names. Only use an unambiguous suffix.
            string match = null;
            int count = 0;
            bool single = !VoiceName.Match(name).Groups[2].Success;
            bool otherForm = false;
            foreach (var file in map)
            {
                if (!TryVoiceKey(file.Key, out int g, out int l) || g != group) continue;
                count++;
                if (line != l) continue;
                if (match != null) return null;
                match = file.Value;
                otherForm = single != !VoiceName.Match(file.Key).Groups[2].Success;
            }
            return otherForm && count > 1 ? null : match;
        }
    }
}
