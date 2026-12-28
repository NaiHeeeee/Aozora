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
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace LumaDeck
{
    // Only the offline tool interprets source scripts or associates labels by matching text.
    public sealed partial class OpeningCommand
    {
        internal string ReferenceText { get; }
        internal bool Prompt { get; }
        static readonly Regex Show = new(@"\A#st;\[(-?[0-9]+),(-?[0-9]+)\];([^;]+);([0-9]+);(.*)\z");
        internal int ScriptIndex { get; set; }
        internal JObject Native { get; }

        internal OpeningCommand(int index, JToken row, string command, string column)
            : this(ConvertCommand(index, row, command, column), row, command) { }

        internal OpeningCommand(JObject native, JToken row, string command) : this(native)
        {
            Native = native;
            ReferenceText = (string)row["text_jp"] ?? "";
            Prompt = command.StartsWith("[ns]", StringComparison.Ordinal);
        }

        internal static JObject ConvertCommand(int index, JToken row, string command, string column)
        {
            var output = new JObject { ["row"] = index, ["op"] = "other" };
            if ((long?)row["group_id"] > 0) output["group"] = (long)row["group_id"];
            if ((int?)row["selection_group"] > 0) output["choice"] = (int)row["selection_group"];
            if ((long?)row["bg_name"] > 0) output["background"] = (long)row["bg_name"];
            if (row["voice_id"] != null) output["voice"] = (string)row["voice_id"];
            if (row["sound"] != null) output["sound"] = (string)row["sound"];
            if (command == "#clearST") output["op"] = "clear";
            else if (command.StartsWith("#wait;", StringComparison.Ordinal))
            {
                output["op"] = "wait";
                output["ms"] = int.Parse(command.Substring(6), NumberStyles.None, CultureInfo.InvariantCulture);
            }
            else if (command.StartsWith("#st;", StringComparison.Ordinal))
            {
                var match = Show.Match(command);
                if (!match.Success) throw new InvalidDataException($"Invalid #st at row {index}");
                output["op"] = "show";
                output["x"] = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                output["y"] = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                output["mode"] = match.Groups[3].Value;
                output["stepMs"] = int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);
                output["text"] = column == null ? match.Groups[5].Value : (string)row[column] ?? "";
            }
            return output;
        }
    }

    public sealed partial class CaptionPage
    {
        public sealed partial class Line
        {
            internal JObject Binding { get; private set; }
            internal string MatchKey { get; private set; }
            internal int KeyLength => MatchKey.Length;

            partial void Describe(OpeningCommand command, string replacement)
            {
                Binding = new JObject { ["show"] = command.ScriptIndex };
                if (replacement != null) Binding["replacement"] = replacement;
                MatchKey = Key(Text);
            }

            partial void Describe(Line source, int start, int end)
            {
                Binding = new JObject(source.Binding);
                if (start != 0) Binding["from"] = start;
                if (end != source.offsets.Length) Binding["to"] = end;
                MatchKey = Key(Text);
            }

            internal static string PlainKey(string text) => Key(Tags.Replace(text, ""));

            // MatchGroups has already verified the whole dialogue. Prefer the script's wait if present.
            static readonly Regex SentenceEnd = new(@"[.。…?!？！]+\s*");
            int Boundary(int length)
            {
                if (length == 0) return 0;
                if (length == KeyLength) return offsets.Length;
                int found = -1;
                for (int i = 1; i < offsets.Length; i++)
                {
                    if (times[i] - times[i - 1] <= step) continue;
                    string prefix = Key(Text.Substring(0, offsets[i]));
                    if (prefix.Length != length || !MatchKey.StartsWith(prefix, StringComparison.Ordinal)) continue;
                    if (found >= 0) return -1;
                    found = i;
                }
                if (found >= 0) return found;
                foreach (Match mark in SentenceEnd.Matches(Text))
                {
                    int at = mark.Index + mark.Length;
                    int i = Array.BinarySearch(offsets, at);
                    if (i <= 0) continue;
                    string prefix = Key(Text.Substring(0, at));
                    if (prefix.Length != length || prefix + Key(Text.Substring(at)) != MatchKey) continue;
                    if (found >= 0) return -1;
                    found = i;
                }
                return found;
            }

            internal Line Portion(int from, int to)
            {
                if (from == 0 && to == KeyLength) return this;
                int start = Boundary(from), end = Boundary(to);
                return start >= 0 && end > start ? new Line(this, start, end) : null;
            }
        }

        internal JObject Export()
        {
            var data = new JObject { ["top"] = First.Binding };
            if (Second != null) data["bottom"] = Second.Binding;
            if (delay != 0) data["delayMs"] = delay;
            if (background != 0) data["background"] = background;
            if (Hold) data["hold"] = true;
            if (Carry) data["carry"] = true;
            if (retainTop) data["retainTop"] = true;
            if (Next != null)
            {
                data["next"] = Next.Export();
                data["changeMs"] = ChangeMs;
            }
            return data;
        }

        public sealed partial class Sequence
        {
            internal JObject Export(int group) => new()
            {
                ["group"] = group, ["background"] = Background, ["state"] = Suppressed ? "hidden" : "visible",
                ["screens"] = new JArray(screens.Select(s => new JObject
                {
                    ["spanMs"] = s.span, ["gapMs"] = s.gap, ["page"] = s.page.Export()
                }))
            };
        }

        static readonly Regex Ignored = new(@"[\p{P}\p{Z}\s]");
        static string Key(string text)
        {
            string normalized = text.Normalize(NormalizationForm.FormKC);
            string key = Ignored.Replace(normalized, "");
            // An entire reaction can be punctuation. Keep it distinct, except for the script's dialogue dash.
            return key.Length != 0 ? key : normalized.Trim().TrimStart('―', '—').TrimStart();
        }

        internal static Dictionary<(int, int), CaptionPage> Match(
            Dictionary<(int group, int line), (string text, int ms)> rows, IReadOnlyList<OpeningCommand> commands,
            Dictionary<(int group, int line), string> reference = null, Dictionary<int, Sequence> sequences = null,
            Dictionary<long, int> trackGroups = null)
        {
            sequences?.Clear();
            var result = new Dictionary<(int group, int line), CaptionPage>();
            if (rows.Count == 0 || commands.Count == 0) return result;
            var keys = rows.Where(r => r.Key.group > 0).GroupBy(r => Key(r.Value.text))
                .Where(g => g.Key.Length > 0 && g.Count() == 1).ToDictionary(g => g.Key, g => g.Single().Key);
            var ambiguous = new HashSet<(int group, int line)>();
            void Add((int, int) key, CaptionPage page)
            {
                if (result.ContainsKey(key)) ambiguous.Add(key);
                else result.Add(key, page);
            }

            // Keep the first of two adjacent choices for the same line. The translation
            // and timing may vary even when both Japanese labels have the same wording.
            static bool SameChoice(OpeningCommand first, OpeningCommand other)
            {
                if (first.SelectionGroup == 0 || other.SelectionGroup == 0 || first.SelectionGroup == other.SelectionGroup ||
                    other.Background != first.Background || other.GroupId != first.GroupId || other.Parameter != first.Parameter)
                    return false;
                if (first.Text == other.Text) return true;
                if (first.Background == 0 || other.ScriptRow != first.ScriptRow + 1 ||
                    other.SelectionGroup != first.SelectionGroup + 1) return false;
                string key = Line.PlainKey(first.ReferenceText);
                return key.Length > 0 && key == Line.PlainKey(other.ReferenceText);
            }

            var pairs = new List<(OpeningCommand top, OpeningCommand bottom, Line a, Line b)>();
            var runs = new List<List<(CaptionPage page, long span, long gap)>>();
            List<(CaptionPage page, long span, long gap)> run = null;
            long runGroup = 0, gap = 0;
            OpeningCommand top = null, bottom = null, anchor = null;
            long wait = 0, total = 0;
            bool invalid = false, alternate = false, pairedWait = false;
            CaptionPage pending = null;
            long pendingMs = 0, pendingGroup = 0;
            void Flush()
            {
                var before = pending;
                pending = null;
                if (top == null) return;
                long background = top.Background != 0 ? top.Background :
                    anchor?.GroupId == top.GroupId && (anchor.SelectionGroup == 0 || pairedWait) ? anchor.Background : 0;
                if (background != 0)
                {
                    run = new();
                    runs.Add(run);
                    runGroup = top.GroupId;
                }
                else if (top.GroupId != runGroup) run = null;
                if (invalid || (top.SelectionGroup != 0 && !alternate) ||
                    (bottom != null && bottom.Background != 0 && bottom.Background != top.Background))
                {
                    run?.Clear();
                    run = null;
                    return;
                }
                var a = new Line(top);
                var b = bottom == null ? null : new Line(bottom);
                long span = total + a.Waits + (b?.Waits ?? 0);
                if (b != null && b.Waits > 0 && string.IsNullOrWhiteSpace(b.Text)) b = null;
                bool Valid(Line l) => !l.Text.Contains("[") && !l.Text.Contains("]") && l.KeyLength > 0;
                if (!Valid(a) || (b != null && !Valid(b)))
                {
                    run?.Clear();
                    run = null;
                    return;
                }
                if (reference?.Count > 0 && b != null && top.Background != 0 && bottom.Background == 0 && top.SelectionGroup == 0)
                    pairs.Add((top, bottom, a, b));
                long delay = wait + a.Waits - a.Lead;
                var screen = new CaptionPage(a, b, delay, background: background);
                run?.Add((screen, span, background == 0 ? gap : 0));

                // Some single dialogue rows include a clear and another page under the same background.
                bool Bind(CaptionPage lead)
                {
                    string prefix = lead == null ? "" : lead.First.MatchKey + lead.Second?.MatchKey;
                    CaptionPage Join(CaptionPage body) => lead == null ? body :
                        new CaptionPage(lead.First, lead.Second, lead.delay, body.Hold,
                            next: body, changeMs: Math.Max(pendingMs + a.Lead, lead.CompleteMs + 60));
                    if (keys.TryGetValue(prefix + a.MatchKey + b?.MatchKey, out var key))
                        Add(key, Join(screen));
                    else if (b != null && keys.TryGetValue(prefix + a.MatchKey, out var first)
                        && keys.TryGetValue(b.MatchKey, out var second) && second == (first.group, first.line + 1))
                    {
                        Add(first, Join(new CaptionPage(a, hold: true)));
                        Add(second, new CaptionPage(a, b, -b.Lead, carry: true, retainTop: true));
                    }
                    else return false;
                    return true;
                }

                if (Bind(null)) return;
                if (before != null && top.Background == 0 && pendingGroup == top.GroupId && pendingMs > 0 && Bind(before)) return;
                pending = screen;
                pendingGroup = top.GroupId;
                pendingMs = span - a.Lead;
            }

            foreach (var cmd in commands)
            {
                switch (cmd.Kind)
                {
                    case OpeningCommandKind.Clear:
                        Flush();
                        top = bottom = null;
                        anchor = cmd.Background == 0 ? null : cmd;
                        pairedWait = false;
                        if (anchor != null)
                        {
                            pending = null;
                            run = null;
                        }
                        wait = total = gap = 0;
                        invalid = alternate = false;
                        break;
                    case OpeningCommandKind.Wait when top == null && cmd.Background != 0:
                        // A background may start on #wait. The first #st starts the action clock.
                        pairedWait = anchor != null && anchor.SelectionGroup != 0 && cmd.SelectionGroup != 0 &&
                            anchor.SelectionGroup != cmd.SelectionGroup && anchor.Background == cmd.Background &&
                            anchor.GroupId == cmd.GroupId && anchor.WaitMs == cmd.WaitMs;
                        anchor = cmd;
                        pending = null;
                        run = null;
                        break;
                    case OpeningCommandKind.Wait when top == null && run != null && cmd.Background == 0 &&
                        cmd.GroupId == runGroup && cmd.SelectionGroup == 0:
                        // A wait between a clear and a continuation belongs to this action only.
                        gap += cmd.WaitMs;
                        pending = null;
                        break;
                    case OpeningCommandKind.Wait when top != null:
                        if (cmd.SelectionGroup != 0) invalid = true;
                        if (bottom == null) wait += cmd.WaitMs;
                        total += cmd.WaitMs;
                        break;
                    case OpeningCommandKind.Show:
                        if (cmd.Mode != "serial" || cmd.Parameter <= 0) invalid = true;
                        if (top == null) top = cmd;
                        else if (cmd.X == top.X && cmd.Y == top.Y)
                        {
                            if (wait != 0 || bottom != null || alternate || !SameChoice(top, cmd)) invalid = true;
                            alternate = true;
                        }
                        else if (bottom != null || cmd.SelectionGroup != 0 || cmd.Y >= top.Y || cmd.GroupId != top.GroupId) invalid = true;
                        else bottom = cmd;
                        break;
                    default:
                        if (top == null)
                        {
                            pending = null;
                            run = null;
                            if (cmd.Kind != OpeningCommandKind.Wait) anchor = null;
                        }
                        break;
                }
            }
            foreach (var key in ambiguous) result.Remove(key);
            foreach (var (key, page) in result.ToArray())
            {
                if (page.Hold && (!result.TryGetValue((key.group, key.line + 1), out var lower)
                    || !lower.Carry || lower.First != (page.Next ?? page).First)) result.Remove(key);
                if (page.Carry && (!result.TryGetValue((key.group, key.line - 1), out var upper)
                    || !upper.Hold || page.First != (upper.Next ?? upper).First)) result.Remove(key);
            }
            if (sequences != null) MatchSequences(rows, runs, result, commands, sequences, trackGroups);
            if (result.Count < rows.Count) MatchGroups(rows, runs, result);
            if (result.Count < rows.Count && pairs.Count > 0) MatchTranslations();
            return result;

            // GL stores Japanese alongside each translation in both tables. Use it only to
            // identify a unique pair. Never display it or transfer waits between different texts.
            void MatchTranslations()
            {
                var groups = reference.Keys.Where(k => k.group > 0).GroupBy(k => k.group)
                    .Where(g => g.Count() == 2)
                    .GroupBy(g => (Key(reference[(g.Key, 1)]), Key(reference[(g.Key, 2)])))
                    .Where(g => g.Count() == 1 && g.Key.Item1.Length > 0 && g.Key.Item2.Length > 0)
                    .ToDictionary(g => g.Key, g => g.Single().Key);
                var scriptKeys = commands.Where(c => c.Kind == OpeningCommandKind.Show)
                    .Select(c => Line.PlainKey(c.Text)).ToArray();
                var rowKeys = new HashSet<string>(rows.Values.Select(r => Key(r.text)));
                foreach (var pair in pairs.GroupBy(p => (Line.PlainKey(p.top.ReferenceText), Line.PlainKey(p.bottom.ReferenceText))))
                {
                    if (pair.Count() != 1 || !groups.TryGetValue(pair.Key, out int group)) continue;
                    var first = (group, 1);
                    var second = (group, 2);
                    if (result.ContainsKey(first) || result.ContainsKey(second) || ambiguous.Contains(first) || ambiguous.Contains(second)
                        || !rows.TryGetValue(first, out var one) || !rows.TryGetValue(second, out var two)) continue;
                    var (upper, lower, a, b) = pair.Single();
                    bool matchA = a.MatchKey == Key(one.text), matchB = b.MatchKey == Key(two.text);
                    if (matchA == matchB) continue;
                    string anchor = matchA ? a.MatchKey : b.MatchKey;
                    string other = matchA ? two.text : one.text;
                    if (!keys.ContainsKey(anchor) || scriptKeys.Count(k => k == anchor) != 1 ||
                        rowKeys.Contains(matchA ? b.MatchKey : a.MatchKey) || scriptKeys.Contains(Key(other)) ||
                        other.Contains("[") || other.Contains("]")) continue;
                    if (matchA) b = new Line(lower, other);
                    else a = new Line(upper, other);
                    result[first] = new CaptionPage(a, hold: true);
                    result[second] = new CaptionPage(a, b, -b.Lead, carry: true, retainTop: true);
                }
            }
        }

        static void MatchSequences(Dictionary<(int group, int line), (string text, int ms)> rows,
            List<List<(CaptionPage page, long span, long gap)>> runs,
            Dictionary<(int group, int line), CaptionPage> pages, IReadOnlyList<OpeningCommand> commands,
            Dictionary<int, Sequence> sequences, Dictionary<long, int> trackGroups)
        {
            // Normalize the complete action. A silent punctuation page may have no voice row.
            var groups = rows.Where(r => r.Key.group > 0).GroupBy(r => r.Key.group)
                .Select(g => g.OrderBy(r => r.Key.line).ToArray())
                .Where(g => !g.Where((r, i) => r.Key.line != i + 1).Any())
                .ToDictionary(g => g[0].Key.group, g => Key(string.Concat(g.Select(r => r.Value.text)).Replace("><", "")));
            var byText = groups.Where(g => g.Value.Length > 0).ToLookup(g => g.Value, g => g.Key);
            var unique = runs.Where(r => r.Count > 0).GroupBy(r => r[0].page.background)
                .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());

            // Three-column smooth passages play the voice track without showing labels.
            for (int i = 0; i + 6 < commands.Count; i++)
            {
                var start = commands[i];
                if (start.Mode != "smooth" || start.Background == 0 || commands[i + 6].Kind != OpeningCommandKind.Clear) continue;
                var lines = new[] { start, commands[i + 2], commands[i + 4] };
                if (lines.Any(c => c.Mode != "smooth" || c.Parameter != 140 || c.GroupId != start.GroupId ||
                    c.SelectionGroup != 0 || c.Y <= 0) || lines.Skip(1).Any(c => c.Background != 0) ||
                    !lines.Select((_, k) => commands[i + 2 * k + 1]).All(c => c.Kind == OpeningCommandKind.Wait)) continue;
                int group;
                if (trackGroups == null || !trackGroups.TryGetValue(start.Background, out group))
                {
                    var matches = byText[Key(string.Concat(lines.Select(c => c.Text.Replace("#n", ""))))];
                    if (matches.Count() != 1) continue;
                    group = matches.Single();
                }
                if (groups.ContainsKey(group) && !sequences.ContainsKey(group))
                    sequences.Add(group, new Sequence(start.Background));
            }

            // Use two independently identified complete pages when only the interior wording differs.
            foreach (int group in groups.Keys)
            {
                if (sequences.ContainsKey(group)) continue;
                int count = rows.Keys.Count(k => k.group == group);
                if (count < 3 || !pages.TryGetValue((group, 1), out var first) || !pages.TryGetValue((group, count), out var last))
                    continue;
                int a = runs.FindIndex(r => r.Count > 0 && r[0].page == first);
                int b = runs.FindIndex(r => r.Count > 0 && r[r.Count - 1].page == last);
                if (a < 0 || b < a || first == last || !unique.TryGetValue(first.background, out var screens)) continue;
                if (trackGroups != null && trackGroups.TryGetValue(first.background, out int mapped) && mapped != group) continue;
                if (a != b)
                {
                    // A [ns] prompt can separate the three spoken lines of one full action.
                    if (count != 3 || b != a + 2 || runs[a].Count != 1 || runs[a + 1].Count != 1 || runs[b].Count != 1)
                        continue;
                    screens = runs.GetRange(a, 3).SelectMany(r => r).ToList();
                    if (screens.Any(p => p.page.Second != null || !unique.ContainsKey(p.page.background)) ||
                        !SeparatedByPrompts(screens)) continue;
                    if (pages.TryGetValue((group, 2), out var middle) ? middle != screens[1].page :
                        trackGroups == null || !trackGroups.TryGetValue(first.background, out int known) || known != group) continue;
                }
                if (screens.All(p => p.page.First.UsesSerial60 && p.page.Second?.UsesSerial60 != false) &&
                    !pages.Any(p => p.Key.group != group && screens.Any(s => s.page == p.Value)))
                    sequences.Add(group, new Sequence(screens));
            }

            bool SeparatedByPrompts(List<(CaptionPage page, long span, long gap)> screens)
            {
                for (int i = 0; i + 10 < commands.Count; i++)
                {
                    if (commands[i].Background != screens[0].page.background) continue;
                    if (!commands[i + 3].Prompt || !commands[i + 7].Prompt) return false;
                    for (int n = 0; n < screens.Count; n++)
                    {
                        int k = i + 4 * n;
                        var line = commands[k];
                        if (line.Background != screens[n].page.background || line.GroupId != commands[i].GroupId ||
                            line.Kind != OpeningCommandKind.Show || commands[k + 1].Kind != OpeningCommandKind.Wait ||
                            commands[k + 2].Kind != OpeningCommandKind.Clear) return false;
                    }
                    return true;
                }
                return false;
            }

            foreach (var match in unique.Values.GroupBy(r => Key(string.Concat(r.Select(p => p.page.First.Text + p.page.Second?.Text)))))
            {
                foreach (var screens in match)
                {
                    if (screens.Any(p => !p.page.First.UsesSerial60 || p.page.Second?.UsesSerial60 == false)) continue;
                    // Use the JP background only as an identity. Text and waits come from the selected script.
                    int group;
                    if (trackGroups != null && trackGroups.TryGetValue(screens[0].page.background, out group))
                    {
                        if (!groups.ContainsKey(group)) continue;
                    }
                    else
                    {
                        if (match.Count() != 1 || byText[match.Key].Count() != 1) continue;
                        group = byText[match.Key].Single();
                        if (trackGroups?.ContainsValue(group) == true) continue;
                    }
                    if (!sequences.ContainsKey(group)) sequences.Add(group, new Sequence(screens));
                }
            }
        }

        // Some voice rows divide one label, or straddle a clear. Require one exact match
        // for the entire dialogue group under a single background before using those boundaries.
        static void MatchGroups(Dictionary<(int group, int line), (string text, int ms)> rows,
            List<List<(CaptionPage page, long span, long gap)>> runs, Dictionary<(int group, int line), CaptionPage> result)
        {
            var groups = rows.Where(r => r.Key.group > 0).GroupBy(r => r.Key.group)
                .Select(g => g.OrderBy(r => r.Key.line).ToArray())
                .GroupBy(g => string.Concat(g.Select(r => Key(r.Value.text))))
                .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
            foreach (var candidates in runs.Where(r => r.Count > 0)
                .GroupBy(r => string.Concat(r.Select(p => p.page.First.MatchKey + p.page.Second?.MatchKey))))
            {
                if (candidates.Count() != 1 || !groups.TryGetValue(candidates.Key, out var group)) continue;
                var positions = candidates.Single();
                if (group.Where((r, i) => r.Key.line != i + 1).Any()) continue;
                if (group.All(r => result.ContainsKey(r.Key))) continue;
                var mapped = new CaptionPage[group.Length];
                int screen = 0, start = 0;
                for (int i = 0; i < group.Length; i++)
                {
                    int count = Key(group[i].Value.text).Length;
                    if (count == 0) break;
                    mapped[i] = Read(count);
                    if (mapped[i] == null) break;
                }
                if (mapped.Any(p => p == null) || screen != positions.Count) continue;
                for (int i = 0; i < group.Length; i++) result[group[i].Key] = mapped[i];

                CaptionPage Read(int count)
                {
                    if (screen == positions.Count) return null;
                    var (page, span, _) = positions[screen];
                    int split = page.First.KeyLength, length = split + (page.Second?.KeyLength ?? 0);
                    int end = Math.Min(length, start + count);
                    bool lower = start >= split;
                    var a = lower ? page.First : page.First.Portion(start, Math.Min(end, split));
                    var b = end > split ? page.Second.Portion(Math.Max(0, start - split), end - split) : null;
                    if (a == null || (end > split && b == null)) return null;
                    long secondAt = page.delay + page.First.Lead;
                    long origin = lower ? secondAt + b.ElapsedWait : a.ElapsedWait;
                    long delay = lower ? -b.Lead : secondAt - origin;
                    bool carry = start != 0;
                    count -= end - start;
                    if (end == length) { screen++; start = 0; }
                    else start = end;
                    var part = new CaptionPage(a, b, delay, start != 0, carry, retainTop: lower);
                    if (count == 0) return part;
                    var next = Read(count);
                    if (next == null || span <= origin) return null;
                    long change = Math.Max(span - origin + next.First.Lead, part.CompleteMs + 60);
                    return new CaptionPage(a, b, delay, next.Hold, carry, next, change, lower);
                }
            }
        }
    }
}

namespace LumaDeck.Tools
{
    internal static class DialogExport
    {
        sealed class Translation
        {
            internal readonly List<OpeningCommand> Commands = new();
            internal readonly Dictionary<(int group, int line), (string text, int ms)> Rows = new();
            internal readonly Dictionary<(int group, int line), string> Reference = new();
            internal readonly Dictionary<(int group, int line), JObject> Lines = new();
        }

        static readonly (CaptionLanguage language, int region, string script)[] Locales =
        {
            (CaptionLanguage.Japanese, 0, "text_jp"),
            (CaptionLanguage.Korean, 1, null),
            (CaptionLanguage.English, 1, "text_en"),
            (CaptionLanguage.Thai, 1, "text_th"),
            (CaptionLanguage.TraditionalChinese, 1, "text_tw"),
            (CaptionLanguage.SimplifiedChinese, 2, null)
        };

        internal static Dictionary<string,JObject> Layout(JObject dialogue, Dictionary<string,JObject> captions, JArray[] scripts)
        {
            var slots = dialogue["events"].ToDictionary(e => (string)e["id"], e => ((int)e["group"],(int)e["line"]));
            var reference = captions.GetValueOrDefault("subtitles/ja.json")?["lines"]
                .ToDictionary(t => (string)t["event"], t => (string)t["text"]);
            var translations = new Dictionary<CaptionLanguage, Translation>();
            foreach (var (language, region, display) in Locales)
            {
                if (scripts[region] == null || !captions.TryGetValue(Library.SubtitleFile(language), out var subtitles)) continue;
                var data = new Translation();
                foreach (JObject row in subtitles["lines"])
                {
                    var id = (string)row["event"];
                    var slot = slots[id];
                    string label = (string)row["text"];
                    if (!string.IsNullOrWhiteSpace(label)) data.Rows.Add(slot, (label, (int)row["ms"]));
                    if (region == 1) data.Reference.Add(slot, reference?.GetValueOrDefault(id) ?? "");
                    data.Lines.Add(slot,row);
                }
                int index = 0;
                foreach (var row in scripts[region])
                {
                    foreach (string command in ((string)row["script_kr"] ?? "").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries))
                    {
                        // A localized display can override the complete positioning command.
                        string value = display == null ? null : (string)row[display];
                        bool positioned = command.StartsWith("#st;") && value?.StartsWith("#st;") == true;
                        var entry = OpeningCommand.ConvertCommand(index,row,positioned ? value : command,positioned ? null : display);
                        if ((string)entry["op"] == "show") entry["text"] = ((string)entry["text"]).Replace("#n","\n");
                        data.Commands.Add(new OpeningCommand(entry,row,command) { ScriptIndex = data.Commands.Count });
                    }
                    index++;
                }
                translations.Add(language,data);
            }
            var files = new Dictionary<string,JObject>();
            Bind(translations,files);
            return files;
        }

        static void Bind(Dictionary<CaptionLanguage, Translation> translations, Dictionary<string, JObject> files)
        {
            Dictionary<int, CaptionPage.Sequence> Identify(CaptionLanguage language)
            {
                var result = new Dictionary<int, CaptionPage.Sequence>();
                if (translations.TryGetValue(language, out var x))
                    CaptionPage.Match(x.Rows, x.Commands, sequences: result);
                return result;
            }
            var trackGroups = Identify(CaptionLanguage.Japanese).GroupBy(p => p.Value.Background)
                .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single().Key);
            Dictionary<int, CaptionPage.Sequence> english = null;
            foreach (var (language, data) in translations)
            {
                var sequences = new Dictionary<int, CaptionPage.Sequence>();
                var pages = CaptionPage.Match(data.Rows, data.Commands, data.Reference, sequences,
                    language == CaptionLanguage.Japanese ? null : trackGroups);
                // An English label can identify an otherwise ambiguous background, never supply translated text.
                if (language != CaptionLanguage.English && data.Commands.Count > 0 &&
                    data.Rows.Keys.Any(k => k.group > 0 && !sequences.ContainsKey(k.group)))
                {
                    english ??= Identify(CaptionLanguage.English);
                    var extra = english.Where(x => data.Rows.ContainsKey((x.Key, 1)) && !sequences.ContainsKey(x.Key) &&
                        !sequences.Values.Any(s => s.Background == x.Value.Background))
                        .GroupBy(x => x.Value.Background).Where(g => g.Count() == 1)
                        .ToDictionary(g => g.Key, g => g.Single().Key);
                    if (extra.Count > 0)
                    {
                        var found = new Dictionary<int, CaptionPage.Sequence>();
                        CaptionPage.Match(data.Rows, data.Commands, sequences: found, trackGroups: extra);
                        foreach (var pair in found)
                            if (extra.TryGetValue(pair.Value.Background, out int group) && group == pair.Key)
                                sequences.TryAdd(pair.Key, pair.Value);
                    }
                }
                foreach (var pair in pages) data.Lines[pair.Key]["page"] = pair.Value.Export();
                files.Add(Library.SubtitleFile(language), new JObject
                {
                    ["lines"] = new JArray(data.Lines.Values),
                    ["script"] = new JArray(data.Commands.Select(c => c.Native)),
                    ["actions"] = new JArray(sequences.OrderBy(x => x.Key).Select(x => x.Value.Export(x.Key)))
                });
            }
        }
    }
}
