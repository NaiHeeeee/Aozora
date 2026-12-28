// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using Newtonsoft.Json.Linq;
using System.Text.RegularExpressions;

namespace LumaDeck
{
    // Entries are indexed by dialogue group and row, independently of the number of voice clips.
    public sealed partial class CaptionPage
    {
        public static int[] CharacterOffsets(string text)
        {
            int[] offsets = StringInfo.ParseCombiningCharacters(text);
            // Unity Mono treats Thai SARA AM as a new element even after a consonant and tone mark.
            if (text.IndexOf('\u0E33') < 0) return offsets;
            int count = 1;
            for (int i = 1; i < offsets.Length; i++)
            {
                int at = offsets[i];
                if (text[at] == '\u0E33' && text[offsets[i - 1]] is >= '\u0E01' and <= '\u0E2E') continue;
                offsets[count++] = at;
            }
            Array.Resize(ref offsets, count);
            return offsets;
        }

        public sealed partial class Line
        {
            static readonly Regex Tags = new(@"\[wa:\s*([0-9]+)\]|\[(?:log|ruby)=[^\]]*\]|\[/log\]\]?|\[/ruby\]");
            readonly int[] offsets;
            readonly long[] times;
            readonly int step;
            internal long ElapsedWait { get; }
            public string Text { get; }
            public int X { get; }
            public int Y { get; }
            public long Waits { get; }
            public long Lead { get; }
            public long LastMs { get; }
            int lastCount;
            string partial;

            // The converter retains a reference to the display command; the player needs no lookup by text.
            partial void Describe(OpeningCommand command, string replacement);
            partial void Describe(Line source, int start, int end);

            internal static Line Read(JObject data, IReadOnlyList<OpeningCommand> script)
            {
                int index = DialogData.Number(data, "show");
                if (index >= script.Count || script[index].Kind != OpeningCommandKind.Show)
                    throw new InvalidDataException("Unbound display command");
                var line = new Line(script[index], (string)data["replacement"]);
                int start = (int?)data["from"] ?? 0, end = (int?)data["to"] ?? line.offsets.Length;
                if (start < 0 || start >= end || end > line.offsets.Length)
                    throw new InvalidDataException("Invalid subtitle character range");
                return start == 0 && end == line.offsets.Length ? line : new Line(line, start, end);
            }

            internal Line(OpeningCommand command, string dialogue = null)
            {
                step = command.Parameter;
                X = command.X;
                Y = command.Y;
                var waits = new List<(int index, int ms)>();
                int removed = 0;
                Text = Tags.Replace(dialogue ?? command.Text, tag =>
                {
                    if (tag.Groups[1].Success)
                        waits.Add((tag.Index - removed, int.Parse(tag.Groups[1].Value, CultureInfo.InvariantCulture)));
                    removed += tag.Length;
                    return "";
                });
                Describe(command, dialogue);
                offsets = CharacterOffsets(Text);
                times = new long[offsets.Length];
                Waits = waits.Sum(p => (long)p.ms);
                Lead = waits.Where(p => p.index == 0).Sum(p => (long)p.ms);
                ElapsedWait = Lead;
                long elapsed = 0;
                int w = 0;
                int visible = Text.TrimEnd().Length;
                for (int i = 0; i < offsets.Length; i++)
                {
                    while (w < waits.Count && waits[w].index <= offsets[i]) elapsed += waits[w++].ms;
                    times[i] = elapsed;
                    if (offsets[i] < visible) LastMs = elapsed;
                    elapsed += command.Parameter;
                }
            }
            Line(Line source, int start, int end)
            {
                X = source.X;
                Y = source.Y;
                step = source.step;
                // Keep already spoken characters visible, but anchor the new part to this cue.
                Text = end == source.offsets.Length ? source.Text : source.Text.Substring(0, source.offsets[end]);
                Describe(source, start, end);
                offsets = source.offsets.Take(end).ToArray();
                times = source.times.Take(end).ToArray();
                Lead = times[start];
                ElapsedWait = Lead - (long)start * step;
                int visible = Text.TrimEnd().Length;
                LastMs = times[Array.FindLastIndex(offsets, p => p < visible)];
                Waits = end == source.offsets.Length ? source.Waits : times[end - 1] - (long)(end - 1) * step;
            }
            // Serial timing counts combining marks, but never split a glyph between frames.
            internal bool UsesSerial60 => step == 60;
            internal long SerialDuration => Text.Length * 50L;

            internal string SerialText(long ms)
            {
                int count = 0;
                while (count < times.Length && times[count] - (long)step * count + (offsets[count] + 1) * 50L <= ms)
                    count++;
                return Prefix(count);
            }

            public string At(long elapsedMs)
            {
                int i = Array.BinarySearch(times, elapsedMs);
                return Prefix(i < 0 ? ~i : i + 1);
            }

            string Prefix(int count)
            {
                if (count == 0) return null;
                if (count == offsets.Length) return Text;
                if (count != lastCount)
                {
                    lastCount = count;
                    partial = Text.Substring(0, offsets[count]);
                }
                return partial;
            }
        }

        // A complete script runs from the start of the action, independent of voice files and cue boundaries.
        public sealed partial class Sequence
        {
            readonly List<(CaptionPage page, long span, long gap)> screens;
            internal Sequence(List<(CaptionPage page, long span, long gap)> screens)
            {
                this.screens = screens;
                Background = screens[0].page.background;
            }

            internal Sequence(long background)
            {
                Background = background;
                screens = new();
            }

            internal long Background { get; }
            internal bool Suppressed => screens.Count == 0;

            public (CaptionPage page, string top, string bottom) At(long ms)
            {
                foreach (var (page, span, gap) in screens)
                {
                    ms -= gap;
                    if (ms < 0) return default;
                    long first = page.First.SerialDuration;
                    long duration = span + first + (page.Second?.SerialDuration ?? 0);
                    if (ms < duration)
                        return (page, page.First.SerialText(ms),
                            page.Second?.SerialText(ms - first - page.delay - page.First.Lead));
                    ms -= duration;
                }
                return default;
            }
        }

        public Line First { get; }
        public Line Second { get; }
        public bool Hold { get; }
        public bool Carry { get; }
        public CaptionPage Next { get; }
        public long ChangeMs { get; }
        readonly long delay, background;
        readonly bool retainTop;
        public long CompleteMs => Next != null ? ChangeMs + Next.CompleteMs :
            Math.Max(retainTop ? 0 : First.LastMs - First.Lead, Second == null ? 0 : delay + Second.LastMs);

        CaptionPage(Line first, Line second = null, long delay = 0, bool hold = false, bool carry = false,
            CaptionPage next = null, long changeMs = 0, bool retainTop = false, long background = 0)
        {
            First = first;
            Second = second;
            Hold = hold;
            Carry = carry;
            this.retainTop = retainTop;
            this.delay = delay;
            this.background = background;
            Next = next;
            ChangeMs = changeMs;
        }

        // A replacement voice or row can arrive before the script would finish revealing the text.
        public long Clock(long elapsed, long budget)
        {
            long room = Math.Max(1, budget - 60);
            return CompleteMs <= room ? elapsed : (long)(Math.Min(1d, (double)elapsed / room) * CompleteMs);
        }

        // The event already anchors the first visible character. Do not count its leading waits twice.
        public (string top, string bottom) At(long ms) => Next != null && ms >= ChangeMs ? Next.At(ms - ChangeMs) :
            (retainTop ? First.Text : First.At(ms + First.Lead), Second?.At(ms - delay));

        public CaptionPage ScreenAt(long ms) => Next != null && ms >= ChangeMs ? Next.ScreenAt(ms - ChangeMs) : this;

        internal static CaptionPage Read(JObject data, IReadOnlyList<OpeningCommand> script)
        {
            var first = Line.Read(DialogData.Object(data["top"]), script);
            var second = data["bottom"] == null ? null : Line.Read(DialogData.Object(data["bottom"]), script);
            var next = data["next"] == null ? null : Read(DialogData.Object(data["next"]), script);
            long change = (long?)data["changeMs"] ?? 0;
            if ((next != null) != (change > 0)) throw new InvalidDataException("Invalid page change");
            return new CaptionPage(first, second, (long?)data["delayMs"] ?? 0, (bool?)data["hold"] ?? false,
                (bool?)data["carry"] ?? false, next, change, (bool?)data["retainTop"] ?? false,
                (long?)data["background"] ?? 0);
        }

        internal static Sequence ReadSequence(JObject data, IReadOnlyList<OpeningCommand> script)
        {
            long background = (long?)data["background"] ?? 0;
            if (background <= 0) throw new InvalidDataException("Missing action background");
            var screens = new List<(CaptionPage page, long span, long gap)>();
            foreach (var row in DialogData.Array(data, "screens"))
                screens.Add((Read(DialogData.Object(row["page"]), script),
                    DialogData.Number(row, "spanMs"), DialogData.Number(row, "gapMs")));
            if ((string)data["state"] == "hidden" && screens.Count == 0) return new Sequence(background);
            if ((string)data["state"] != "visible" || screens.Count == 0 || screens[0].page.background != background)
                throw new InvalidDataException("Inconsistent action screens");
            return new Sequence(screens);
        }
    }
}
