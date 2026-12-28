// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.Linq;
using LumaDeck;
using LumaDeck.Tools;
using Newtonsoft.Json.Linq;

internal static class OpeningScriptTests
{
    static void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    static void Fixture()
    {
        var scripts = new[]
        {
            JArray.Parse(@"[
                {'script_kr':'#clearST\n#wait;42'},
                {'script_kr':'#st;[-5,10];serial;60;[wa:19]K','text_jp':'[wa: 24]J;[wa:12]','group_id':123,'selection_group':4,'voice_id':7},
                {'script_kr':'#st;[0,0];instant;1;K','sound':'SE_A'}]"),
            null,
            JArray.Parse("[{'script_kr':'#st;[0,0];smooth;140;[log=sample]二[/log]'}]")
        };
        var captions = new Dictionary<string,JObject>
        {
            ["subtitles/ja.json"] = new() { ["lines"] = new JArray() },
            ["subtitles/zh-Hans.json"] = new() { ["lines"] = new JArray() }
        };
        var files = DialogExport.Layout(new JObject { ["events"] = new JArray() }, captions, scripts);
        IReadOnlyList<OpeningCommand> Read(CaptionLanguage language) =>
            DialogData.Script(files.GetValueOrDefault(Library.SubtitleFile(language)));
        var cmd = Read(CaptionLanguage.Japanese);
        Check(cmd.Count == 4 && cmd[0].Kind == OpeningCommandKind.Clear && cmd[1].Kind == OpeningCommandKind.Wait
            && cmd[1].WaitMs == 42 && cmd[1].ScriptRow == 0, "Compound script command");
        var show = cmd[2];
        Check(show.Kind == OpeningCommandKind.Show && show.X == -5 && show.Y == 10 && show.Mode == "serial"
            && show.Parameter == 60 && show.ScriptRow == 1 && show.GroupId == 123 && show.SelectionGroup == 4
            && show.VoiceId == "7", "Script metadata");
        Check(show.InlineWaits.SequenceEqual(new[] { (0, 24), (10, 12) }), "Wait offsets in localized text");
        Check(cmd[3].Text == "" && cmd[3].Sound == "SE_A", "Missing translation and independent sound");
        Check(Read(CaptionLanguage.English).Count == 0, "No language substitution");
        Check(Read(CaptionLanguage.SimplifiedChinese).Single().Mode == "smooth", "CN speaker tag");
        files["subtitles/ja.json"]["script"][2]["text"] = "Edited";
        Check(Read(CaptionLanguage.Japanese)[2].Text == "Edited", "Subtitle-only change");
    }

    static void PageFixture()
    {
        var rows = new System.Collections.Generic.Dictionary<(int, int), (string, int)>
        {
            [(1, 1)] = ("A\u0301b\nCD", 5000), [(2, 1)] = ("One", 4000), [(2, 2)] = ("Two", 3000)
        };
        OpeningCommand Cmd(string s, int branch = 0) =>
            new(0, new Newtonsoft.Json.Linq.JObject { ["selection_group"] = branch }, s, null);
        var a = Cmd("#st;[-12,-5];serial;60;[wa:40][wa:30][log=x]A\u0301[wa: 20]b[/log]");
        var b = Cmd("#st;[-12,-6];serial;60;[wa:10]C[wa:300]D");
        var clear = Cmd("#clearST");
        var delay = Cmd("#wait;200");
        Check(CaptionPage.CharacterOffsets("ทำงาน น้ำตก").SequenceEqual(new[] { 0, 2, 3, 4, 5, 6, 9, 10 }),
            "Thai SARA AM with and without a tone mark");
        Check(CaptionPage.CharacterOffsets("A\u0301\U0001F600\nทำ").SequenceEqual(new[] { 0, 2, 4, 5 }),
            "Combining mark, surrogate pair, line break and Thai");
        var thai = new CaptionPage.Line(Cmd("#st;[0,0];serial;60;ทำ[wa:90]น้ำตก"));
        Check(thai.At(0) == "ทำ" && thai.At(149) == "ทำ" && thai.At(150) == "ทำน้ำ" &&
            thai.At(270) == "ทำน้ำตก", "Thai grouped reveal with an explicit wait");
        var first = Cmd("#st;[-12,-5];serial;60;One");
        var next = Cmd("#st;[-12,-6];serial;60;[wa:300]Two");
        var pages = CaptionPage.Match(rows, new[] { Cmd("#wait;9999"), a, delay, b, clear, first, delay, next, clear });
        var page = pages[(1, 1)];
        Check(page.First.Lead == 70 && page.At(0) == ("A\u0301", null) && page.At(79).top.Length == 2
            && page.At(80).top == "A\u0301b", "Grapheme boundary, leading and inline waits");
        Check(page.At(229).bottom == null && page.At(230).bottom == "C" && page.At(589).bottom == "C"
            && page.At(590).bottom == "CD", "Second anchor waits and reveal");
        Check(pages[(2, 1)].Hold && pages[(2, 2)].Carry && pages[(2, 2)].At(0) == ("One", "T"),
            "Retain previous anchor across two distinct voices");
        Check(CaptionPage.Match(rows, new[] { first, clear, first, clear }).Count == 0, "Non-unique script");
        var blank = Cmd("#st;[-12,-6];serial;60;[wa:100] ");
        var waiting = CaptionPage.Match(rows, new[] { first, blank, clear });
        Check(waiting.Count == 1 && waiting[(2, 1)].Second == null, "A wait-only label adds no visible line");
        Check(CaptionPage.Match(rows, new[] { first, Cmd("#st;[-12,-6];serial;60; "), clear }).Count == 0,
            "Missing translation is not a wait");
        Check(CaptionPage.Match(rows, new[] { first }).Count == 0, "Unterminated page");
        var branch = Cmd("#st;[-12,-5];serial;60;One", 7);
        Check(CaptionPage.Match(rows, new[] { branch, Cmd("#st;[-12,-5];serial;60;Other", 8), clear }).Count == 0,
            "Diverging selections");
        Check(CaptionPage.Match(rows, new[] { branch, Cmd("#st;[-12,-5];serial;60;One", 8), clear }).Count == 1,
            "Equivalent selections");
        rows[(3, 1)] = ("……！！", 2000);
        var marks = Cmd("#st;[-12,-5];serial;60;[wa:50]― [log=test]……！！[/log]");
        Check(CaptionPage.Match(rows, new[] { marks, clear })[(3, 1)].First.Text == "― ……！！",
            "Punctuation-only cue with script leader");
        Check(CaptionPage.Match(rows, new[] { marks, next, clear }).Count == 0,
            "Do not omit an unvoiced punctuation label");
        rows[(3, 1)] = ("……！！！", 2000);
        Check(CaptionPage.Match(rows, new[] { marks, clear }).Count == 0, "Punctuation count differs");
        rows[(3, 1)] = ("One!", 3000);
        Check(CaptionPage.Match(rows, new[] { first, clear }).Count == 0, "Non-unique dialogue");
    }

    static void TranslationFixture()
    {
        OpeningCommand Show(string text, string original, bool upper) =>
            new(0, new Newtonsoft.Json.Linq.JObject { ["bg_name"] = upper ? 1 : 0, ["text_jp"] = original },
                $"#st;[-12,{(upper ? -5 : -6)}];serial;60;{text}", null);
        var a = Show("he[wa:200]llo", "[wa:50]甲", true);
        var b = Show("diffe[wa:500]rent", "乙", false);
        var clear = new OpeningCommand(1, new Newtonsoft.Json.Linq.JObject(), "#clearST", null);
        var script = new[] { a, b, clear };
        var reference = new System.Collections.Generic.Dictionary<(int, int), string>
        {
            [(1, 1)] = "甲", [(1, 2)] = "乙"
        };
        var rows = new System.Collections.Generic.Dictionary<(int, int), (string, int)>
        {
            [(1, 1)] = ("hello", 2000), [(1, 2)] = ("new wording", 2000)
        };
        var pages = CaptionPage.Match(rows, script, reference);
        Check(pages.Count == 2 && pages[(1, 1)].Hold && pages[(1, 1)].First.Waits == 200 &&
            pages[(1, 2)].Carry && pages[(1, 2)].Second.Waits == 0 && pages[(1, 2)].At(0) == ("hello", "n") &&
            pages[(1, 2)].At(3000) == ("hello", "new wording"), "Keep the local text and only its own waits");
        var timed = new System.Collections.Generic.Dictionary<int, CaptionPage.Sequence>();
        var backgrounds = new System.Collections.Generic.Dictionary<long, int> { [1] = 1 };
        CaptionPage.Match(rows, script, sequences: timed, trackGroups: backgrounds);
        Check(timed[1].At(1000).bottom == "diffe" && timed[1].At(1200).bottom == "diffe",
            "The selected script owns both labels and waits");
        CaptionPage.Match(rows, script.Concat(script).ToArray(), sequences: timed, trackGroups: backgrounds);
        Check(timed.Count == 0, "No ambiguous background");
        CaptionPage.Match(rows, script, sequences: timed);
        Check(timed.Count == 0, "No guessed track without a matching background or dialogue");
        Check(CaptionPage.Match(rows, script, null).Count == 0, "No identity without reference");
        Check(CaptionPage.Match(rows, script.Concat(script).ToArray(), reference).Count == 0, "Repeated reference page");
        reference[(1, 2)] = "丙";
        Check(CaptionPage.Match(rows, script, reference).Count == 0, "Only one reference line matches");
        reference[(1, 2)] = "乙";
        rows[(1, 1)] = ("another", 2000);
        Check(CaptionPage.Match(rows, script, reference).Count == 0, "No localized anchor");
        rows[(1, 2)] = ("different", 2000);
        pages = CaptionPage.Match(rows, script, reference);
        Check(pages[(1, 1)].First.Waits == 0 && pages[(1, 2)].Second.Waits == 500 &&
            pages[(1, 2)].At(0) == ("another", "d"), "Localized anchor in the lower label");
        rows[(2, 1)] = ("hello", 2000);
        Check(CaptionPage.Match(rows, script, reference).Count == 0, "Other label belongs to a different cue");
        rows.Remove((2, 1));
        reference[(2, 1)] = "甲";
        reference[(2, 2)] = "乙";
        Check(CaptionPage.Match(rows, script, reference).Count == 0, "Repeated reference group");
    }

    static void GroupFixture()
    {
        OpeningCommand Cmd(string text, long bg = 0) =>
            new(0, new Newtonsoft.Json.Linq.JObject { ["bg_name"] = bg, ["group_id"] = 7 }, text, null);
        var rows = new System.Collections.Generic.Dictionary<(int, int), (string, int)>
        {
            [(1, 1)] = ("one", 1000), [(1, 2)] = ("twoB", 3000), [(1, 3)] = ("Ctail", 3000)
        };
        var clear = Cmd("#clearST");
        var first = Cmd("#st;[-12,-5];serial;60;one[wa:500]two", 12);
        var second = Cmd("#st;[-12,-6];serial;60;B[wa:600]C");
        var end = Cmd("#st;[-12,-5];serial;60;tail");
        OpeningCommand[] Sequence(OpeningCommand a, OpeningCommand b, OpeningCommand c) =>
            new[] { a, Cmd("#wait;200"), b, Cmd("#wait;450"), clear, c, clear };
        var full = Sequence(first, second, end);
        var pages = CaptionPage.Match(rows, full);
        Check(pages.Count == 3 && pages[(1, 1)].At(5000) == ("one", null), "No later cue on the first label");
        var middle = pages[(1, 2)];
        Check(middle.Carry && middle.Hold && middle.At(0) == ("onet", null) &&
            middle.At(199) == ("onetwo", null) && middle.At(200) == ("onetwo", "B"),
            "Continue first label and delay second relative to the cue");
        var last = pages[(1, 3)];
        Check(last.At(0) == ("onetwo", "BC") && last.At(449) == last.At(0) &&
            last.At(450) == ("t", null) && last.ScreenAt(450) == last.Next, "Continue lower label, clear and advance");
        var sentence = Cmd("#st;[-12,-5];serial;60;one... two", 12);
        var divided = CaptionPage.Match(rows, Sequence(sentence, second, end));
        Check(divided.Count == 3 && divided[(1, 1)].At(5000).top.TrimEnd() == "one..." &&
            divided[(1, 2)].At(0) == ("one... t", null), "Localized sentence boundary without a wait");
        foreach (string text in new[] { "one……two", "one？！ two", "one。two" })
            Check(CaptionPage.Match(rows, Sequence(Cmd("#st;[-12,-5];serial;60;" + text, 12), second, end)).Count == 3,
                "Localized terminal punctuation " + text);
        foreach (string text in new[] { "one two", "one-two", "one'two", "one... other", "one. ! two" })
            Check(CaptionPage.Match(rows, Sequence(Cmd("#st;[-12,-5];serial;60;" + text, 12), second, end)).Count == 0,
                "Ambiguous or missing sentence boundary " + text);
        Check(CaptionPage.Match(rows, Sequence(Cmd("#st;[-12,-5];serial;60;onetwo", 12), second, end)).Count == 0,
            "No inferred split inside a word");
        Check(CaptionPage.Match(rows, Sequence(first, second, Cmd("#st;[-12,-5];serial;60;tail", 13))).Count == 0,
            "No merge across backgrounds");
        Check(CaptionPage.Match(rows, full.Concat(full).ToArray()).Count == 0, "Repeated complete script is ambiguous");
        Check(CaptionPage.Match(rows, Sequence(first, Cmd("#st;[-12,-6];serial;60;B[wa:600]C", 13), end)).Count == 0,
            "No merge across a new background in the lower label");
        Check(CaptionPage.Match(rows, full.Take(5).Append(Cmd("#other")).Concat(full.Skip(5)).ToArray()).Count == 0,
            "Unrelated command interrupts grouped pages");
        rows.Remove((1, 2));
        Check(CaptionPage.Match(rows, full).Count == 0, "Missing row must not shift subsequent text");

        var timed = new Dictionary<int, CaptionPage.Sequence>();
        var isolated = new Dictionary<(int, int), (string, int)>
        {
            [(1, 1)] = ("Alpha", 1000), [(1, 2)] = ("Beta", 1000), [(1, 3)] = ("Gamma", 1000)
        };
        var separated = new[] {
            Cmd("#st;[-12,-5];serial;60;Alpha", 1), Cmd("#wait;500"), clear, Cmd("[ns] Question"),
            Cmd("#st;[-12,-5];serial;60;Beta", 2), Cmd("#wait;500"), clear, Cmd("[ns] Question"),
            Cmd("#st;[-12,-5];serial;60;Gamma", 3), Cmd("#wait;500"), clear
        };
        CaptionPage.Match(isolated, separated, sequences: timed);
        Check(timed[1].At(1000).top == "Beta" && timed[1].At(1700).top == "Gamma", "Prompt-separated pages");
        separated[7] = Cmd("#other");
        CaptionPage.Match(isolated, separated, sequences: timed);
        Check(timed.Count == 0, "Unrelated command cannot join three backgrounds");
        separated[7] = Cmd("[ns] Question");
        separated[4] = Cmd("#st;[-12,-5];serial;60;Beta", 1);
        CaptionPage.Match(isolated, separated, sequences: timed);
        Check(timed.Count == 0, "Repeated background cannot join three pages");
    }

    static void DialogueClock()
    {
        var command = new OpeningCommand(0, new JObject { ["bg_name"] = 7 },
            "#st;[-5,-6];serial;60;[wa:100]Ab", null);
        var page = CaptionPage.Read(JObject.Parse("{'top':{'show':0},'background':7}"), new[] { command });
        var timed = new CaptionPage.Sequence(new List<(CaptionPage, long, long)> { (page, 500, 80) });
        Check(timed.At(79).page == null && timed.At(229).top == null && timed.At(230).top == "A"
            && timed.At(279).top == "A" && timed.At(280).top == "Ab" && timed.At(680).page == null, "Gap and inline waits on the action clock");
        Check(page.At(0).top == "A" && page.At(page.Clock(79, 80)).top == "Ab",
            "Voice cue starts on the first character and fits a short recording");
        var hidden = new CaptionPage.Sequence(7);
        Check(hidden.Suppressed && hidden.At(0).page == null && hidden.At(1000).page == null, "Suppressed action");
    }

    public static void Run(string source)
    {
        Fixture();
        PageFixture();
        GroupFixture();
        TranslationFixture();
        DialogueClock();
        if (source == null) return;
        var lib = Library.Open(source);
        var backgrounds = new Dictionary<(string, int), long>();
        int visible = 0, suppressed = 0;
        foreach (CaptionLanguage language in Enum.GetValues<CaptionLanguage>())
        {
            int matched = 0, matchedScenes = 0, dialogRows = 0, pairs = 0, overruns = 0;
            int scenes = 0, shows = 0, waits = 0, clears = 0, inlineWaits = 0;
            foreach (var scene in lib.Scenes)
            {
                var commands = lib.OpeningScript(scene, language);
                if (commands.Count != 0) scenes++;
                var sequences = new Dictionary<int, CaptionPage.Sequence>();
                var tracks = new Dictionary<string, (int group, int count)>();
                var rows = lib.Captions(scene, language, VoiceSource.JpWindows, out var pages, out _, tracks, sequences);
                var sourceRows = lib.ReadSceneFile(scene, Library.SubtitleFile(language));
                var expectedGroups = sourceRows?["actions"]?.Values<int>("group") ?? Enumerable.Empty<int>();
                Check(sequences.Keys.OrderBy(g => g).SequenceEqual(expectedGroups.OrderBy(g => g)),
                    $"Unmapped action {scene.Id}/{language}");
                foreach (var (group, sequence) in sequences)
                {
                    Check(tracks.Values.Any(t => t.group == group), $"No matching animation {scene.Id}/{group}");
                    var key = (scene.Key, group);
                    Check(sequence.Background > 0 && (!backgrounds.TryGetValue(key, out long bg) || bg == sequence.Background),
                        $"Conflicting background {scene.Id}/{group}/{language}");
                    backgrounds[key] = sequence.Background;
                    if (sequence.Suppressed) suppressed++;
                    else visible++;
                }
                dialogRows += rows.Count;
                matched += pages.Count;
                if (pages.Count != 0) matchedScenes++;
                pairs += pages.Values.Count(p => p.Second != null);
                foreach (var (key, page) in pages)
                {
                    Check(rows.ContainsKey(key) && page.At(0).top != null && !page.First.Text.Contains("["),
                        "Invalid script mapping " + scene.Id);
                    int duration = rows[key].ms;
                    if (duration > 0)
                    {
                        var final = page;
                        long boundary = 0;
                        while (final.Next != null)
                        {
                            boundary += final.ChangeMs;
                            Check(page.ScreenAt(boundary - 1) == final && page.ScreenAt(boundary) == final.Next &&
                                page.At(boundary) == final.Next.At(0), "Screen and text disagree " + scene.Id + "/" + key);
                            var shown = page.At(boundary - 1);
                            Check(shown.top?.TrimEnd() == final.First.Text.TrimEnd() &&
                                shown.bottom?.TrimEnd() == final.Second?.Text.TrimEnd(),
                                "Truncated before page change " + language + " " + scene.Id + "/" + key);
                            final = final.Next;
                        }
                        var end = page.At(page.Clock(duration - 1, duration));
                        Check(end.top?.TrimEnd() == final.First.Text.TrimEnd() && end.bottom?.TrimEnd() == final.Second?.Text.TrimEnd(),
                            "Truncated page " + scene.Id + "/" + key);
                        if (page.CompleteMs >= duration) overruns++;
                    }
                    if (page.Hold)
                    {
                        var next = pages[(key.group, key.line + 1)];
                        var prior = page.At(page.CompleteMs);
                        var resumed = next.At(0);
                        Check(next.Carry && resumed.top.StartsWith(prior.top, StringComparison.Ordinal)
                            && (prior.bottom == null || resumed.bottom?.StartsWith(prior.bottom, StringComparison.Ordinal) == true),
                            "Missing retained characters " + scene.Id + "/" + key);
                    }
                    if (page.Carry) Check(pages[(key.group, key.line - 1)].Hold, "Unpaired continuation " + scene.Id);
                }
                Check(commands.Count == (sourceRows?["script"]?.Count() ?? 0), "Script count " + scene.Key);
                foreach (var command in commands)
                {
                    if (command.Kind == OpeningCommandKind.Show) shows++;
                    if (command.Kind == OpeningCommandKind.Wait) waits++;
                    if (command.Kind == OpeningCommandKind.Clear) clears++;
                    inlineWaits += command.InlineWaits.Count;
                }
            }
            Console.WriteLine($"Script mapping {language}: scenes={matchedScenes} rows={matched}/{dialogRows} second={pairs} late={overruns}");
            Console.WriteLine($"Opening scripts {language}: scenes={scenes} shows={shows} waits={waits} clears={clears} inline={inlineWaits}");
        }
        Console.WriteLine($"Action scripts visible={visible} suppressed={suppressed} unique={backgrounds.Count}");
    }
}
