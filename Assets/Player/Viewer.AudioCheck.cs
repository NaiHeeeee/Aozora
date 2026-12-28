// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        IEnumerator CheckIdleSounds()
        {
            bool whale = current.Info.Id == 10005;
            var fx = current.Audio.Effects;
            var actor = current.Actor;
            var loop = actor.MotionSounds().First(m => m.clip.Loop);
            var state = loop.rig.AnimationState;
            var fish = whale ? loop.rig.Skeleton.FindBone("Middle fish_move3") : null;
            var shark = whale ? loop.rig.Skeleton.FindBone("whale_move") : null;

            IEnumerator CheckFish(Spine.TrackEntry swim, string phase)
            {
                yield return new WaitForSeconds(.15f);
                float x = fish.X, before = swim.TrackTime, sharkX = shark.X;
                var filter = loop.rig.GetComponent<MeshFilter>();
                var vertices = filter.sharedMesh.vertices;
                yield return Capture("fish-" + phase + "-start", validate: false);
                yield return new WaitForSeconds(.5f);
                yield return Capture("fish-" + phase + "-end", validate: false);
                Expect(filter.GetComponent<MeshRenderer>().enabled && vertices.Length > 0 &&
                    !vertices.SequenceEqual(filter.sharedMesh.vertices), "moving fish background mesh " + phase);
                Debug.Log($"PROBE_FISH phase={phase} track={swim.TrackTime:F3} local={swim.AnimationTime:F3} x={x:F5}->{fish.X:F5} whale={sharkX:F5}->{shark.X:F5}");
                Expect(shark.X < sharkX, "whale moves " + phase);
                Expect(state.GetCurrent(0) == swim && swim.Loop && swim.TrackTime > before &&
                    Mathf.Abs(fish.X - x) > .0001f, "fish bone moves " + phase);
            }

            for (int run = 0; run < 2; run++)
            {
                if (run == 1)
                {
                    if (whale) Pause();
                    Replay();
                }
                float leadIn = 0;
                var swim = state.GetCurrent(0);
                if (whale)
                {
                    Expect(fish != null && swim?.Animation.Name == "Idle_01" && swim.Loop, "fish loop on opening and skip");
                    var lead = state.GetCurrent(loop.clip.Track);
                    Debug.Log($"PROBE_WHALE natural={run == 1} fish={swim?.TrackTime:F5} whale={lead?.TrackTime:F5} x={shark?.X:F5}");
                    Expect(shark != null && lead?.Animation.Name == "Start_WhaleMove_01_R" &&
                        swim != null && (run == 1 || swim.TrackTime > .5f) &&
                        Mathf.Abs(swim.TrackTime - lead.TrackTime) < .05f, "whale and fish start together and survive skip");
                    if (fish == null || swim == null || shark == null || lead == null)
                    {
                        if (paused) Pause();
                        yield break;
                    }
                    var queued = lead.Next;
                    leadIn = queued?.Delay ?? 0;
                    float wait = leadIn - lead.AnimationEnd;
                    Debug.Log($"PROBE_WHALE_QUEUE next={queued?.Animation.Name} intro={lead.AnimationEnd:F6} delay={leadIn:F6} wait={wait:F6} mix={queued?.MixDuration:F6}");
                    Expect(queued?.Animation.Name == "WhaleMove_01_R" && queued.MixDuration == 0 &&
                        wait >= 2.9999f && wait <= 4.0001f, "whale wait before loop");
                    if (run == 1)
                    {
                        var pose = new Spine.Skeleton(loop.rig.Skeleton.Data);
                        swim.Animation.Apply(pose, -1, 0, true, null, 1, Spine.MixBlend.Setup, Spine.MixDirection.In);
                        lead.Animation.Apply(pose, -1, 0, false, null, 1, Spine.MixBlend.Setup, Spine.MixDirection.In);
                        float first = pose.FindBone(fish.Data.Name).X;
                        yield return new WaitForSecondsRealtime(.2f);
                        Debug.Log($"PROBE_FISH_REPLAY paused={paused} time={swim.TrackTime:F6} x={fish.X:F6} expected={first:F6}");
                        Expect(paused && swim.TrackTime == 0 && lead.TrackTime == 0 &&
                            Mathf.Abs(shark.X - pose.FindBone(shark.Data.Name).X) < .001f && Mathf.Abs(fish.X - first) < .001f,
                            "paused replay shows the first fish pose without advancing");
                        Pause();
                    }
                    yield return CheckFish(swim, run == 0 ? "skip" : "opening");
                    yield return new WaitForSeconds(lead.AnimationEnd + 1 - swim.TrackTime);
                    Debug.Log($"PROBE_WHALE_WAIT fish={swim.TrackTime:F5} whale={lead.TrackTime:F5} x={shark.X:F5}");
                    Expect(state.GetCurrent(loop.clip.Track) == lead && lead.Next == queued &&
                        lead.TrackTime > lead.AnimationEnd && lead.TrackTime < leadIn && shark.X > 25,
                        "whale holds off screen while fish keep moving");
                }
                // Wait on animation time so a suppressed sound cannot make the test pass early.
                float key = loop.clip.SoundKeys[0].Time;
                var entry = state.GetCurrent(loop.clip.Track);
                if (!whale)
                {
                    leadIn = entry?.Delay ?? 0;
                    Debug.Log($"PROBE_TRAIN_WAIT natural={run == 1} delay={leadIn:F6}");
                    Expect(entry?.Animation.Name == "Train_00_R" && leadIn >= 13 && leadIn <= 18,
                        "train lead-in and first interval " + run);
                }
                double until = Time.realtimeSinceStartupAsDouble + leadIn + key + 5;
                while ((entry?.Animation.Name != loop.clip.ClipName || entry.TrackTime < key + .1f) &&
                    Time.realtimeSinceStartupAsDouble < until)
                {
                    yield return null;
                    entry = state.GetCurrent(loop.clip.Track);
                }
                Debug.Log($"PROBE_IDLE_SOUND scene={current.Info.Id} natural={run == 1} routed={fx.Routed} timeline={fx.Fired} track={entry?.Animation.Name} local={entry?.AnimationTime:F3} duration={entry?.AnimationEnd:F3}");
                Expect(fx.Routed == fx.Fired && entry?.Animation.Name == loop.clip.ClipName && entry.Loop &&
                    entry.AnimationTime > key && entry.AnimationTime < key + .35f, "silent idle layer " + run);
                if (entry?.Animation.Name != loop.clip.ClipName) yield break;
                if (whale && run == 1)
                {
                    Expect(!actor.Opening && state.GetCurrent(0) == swim &&
                        Mathf.Abs(swim.TrackTime - leadIn - entry.AnimationTime) < .1f,
                        "natural whale handoff does not restart the fish");
                    double deadline = Time.realtimeSinceStartupAsDouble + 32;
                    while (state.GetCurrent(0) == swim && swim.TrackTime < 60.25f &&
                        Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                    Expect(state.GetCurrent(0) == swim && swim.TrackTime >= 60.25f && swim.AnimationTime < 2,
                        "fish wrap at 60 seconds");
                    if (state.GetCurrent(0) == swim) yield return CheckFish(swim, "wrapped");
                    Expect(fx.Routed == fx.Fired && state.GetCurrent(loop.clip.Track) == entry,
                        "whale continues silently across fish wrap");
                }
            }
        }

        void CheckMixerOrder()
        {
            var fx = current.Audio.Effects;
            int expected = current.Info.Id == 16018 ? 1 : 2;
            foreach (bool split in new[] { true, false })
            {
                fx.Reset(false);
                if (split) fx.AdvanceTimeline(0);
                fx.AdvanceTimeline(.05);
                Debug.Log($"PROBE_MIX_ORDER scene={current.Info.Id} split={split} before={fx.CuesAtTransition} fired={fx.Fired} mix={fx.Mix}");
                Expect(fx.CuesAtTransition == 1 && fx.Fired == expected && fx.Mix == "LobbySpine",
                    "first cue before mixer and simultaneous cue after mixer, split=" + split);
            }
            Replay();
        }

        IEnumerator CheckMotionSounds()
        {
            var id = current.Info.Id;
            var fx = current.Audio.Effects;
            int line = id == 20000 ? 4 : 5;
            for (int i = 1; i < line; i++)
            {
                Talk();
                yield return new WaitForSeconds(.2f);
            }
            Talk();
            yield return new WaitForSeconds(id == 10081 ? 4.3f : .9f);
            var entry = current.Actor.Lead.AnimationState.GetCurrent(1);
            string name = $"Talk_{line:00}_M";
            if (entry == null) { Expect(false, "missing " + name); yield break; }
            int crossed = current.Actor.MotionSounds().Single(m => m.clip.ClipName == name).clip.SoundKeys
                .Count(point => point.Time <= entry.TrackTime);
            Debug.Log($"PROBE_MOTION scene={id} animation={entry.Animation.Name} keys={crossed} peak={fx.Peak} routed={fx.Routed}");
            Expect(entry.Animation.Name == name && crossed == (id == 10081 ? 1 : 3), "dialogue crosses the expected keys");
            Expect(fx.Peak == 0 && fx.Routed == 0, "dialogue does not replay timeline effects");
            if (id == 20000)
            {
                Pause();
                float held = entry.TrackTime;
                yield return new WaitForSecondsRealtime(.4f);
                Expect(entry.TrackTime == held && fx.Routed == 0, "paused dialogue remains quiet");
                Pause();
                Talk();
                yield return new WaitForSeconds(1.3f);
                Expect(fx.Peak == 0 && fx.Routed == 0, "interrupted dialogue remains quiet");
            }
            Replay();
            current.Actor.Skip();
            Expect(fx.Peak == 0 && fx.Routed == 0, "replay and skip clear effects");
        }

        IEnumerator CheckDialogueEffects()
        {
            Expect(!surface && !remember && AudioListener.volume == 0 && Time.timeScale == 1, "isolated dialogue playback");
            int reviewed = 0;
            // Last manual dialogue carrying SoundKeys in each test lobby.
            foreach (var (id, last) in new[] {
                (10001, 5), (20001, 5), (20000, 4), (10003, 6), (10010, 5), (10013, 2), (10000, 5),
                (10002, 5), (10004, 4), (10006, 3), (10007, 2), (10018, 4), (10079, 5), (10081, 5), (13007, 2) })
            {
                var scene = library.Find("Home/" + id);
                if (current.Info != scene) Request(scene);
                while (pending != null) yield return null;
                Expect(current.Info == scene && problem == null, "load motion scene " + id);
                if (current.Info != scene) yield break;
                var audio = current.Audio;
                var actor = current.Actor;
                audio.EnableSound(true);
                actor.Skip();
                var state = actor.Lead.AnimationState;
                for (int line = 1; line <= last; line++)
                {
                    string name = $"Talk_{line:00}_M";
                    string label = scene.Key + " " + name;
                    int speech = audio.SpeechCues;
                    UserTalk();
                    var entry = state.GetCurrent(1);
                    Expect(entry?.Animation.Name == name, "dialogue started " + label);
                    if (entry?.Animation.Name != name) yield break;
                    var points = actor.MotionSounds().Where(m => m.clip.ClipName == name).SelectMany(m => m.clip.SoundKeys).ToArray();
                    double finish = Time.timeAsDouble + entry.AnimationEnd + .1;
                    float observed = 0;
                    while (Time.timeAsDouble < finish)
                    {
                        if (state.GetCurrent(1) == entry) observed = entry.TrackTime;
                        yield return null;
                    }
                    int crossed = points.Count(k => k.Time <= observed);
                    reviewed += crossed;
                    var fx = audio.Effects;
                    Debug.Log($"PROBE_DIALOGUE_FX {label} keys={crossed} speech={audio.SpeechCues - speech} timeline={fx.Fired} routed={fx.Routed} peak={fx.Peak}");
                    Expect(crossed == points.Length && audio.SpeechCues > speech && state.GetCurrent(1) == null, "complete dialogue " + label);
                    Expect(fx.Peak == 0 && fx.Routed == 0 && fx.Fired == 0, "no extra dialogue effects " + label);
                }
            }
            Expect(reviewed == 97, "complete dialogue sound key coverage");
        }

        IEnumerator CheckTranslatedCues()
        {
            Expect(!surface && !remember && AudioListener.volume == 0, "isolated translated cues");
            foreach (int id in new[] { 10123, 23006 })
            {
                Request(library.Find(false, id));
                while (pending != null) yield return null;
                if (current.Info.Id != id) { Expect(false, "cue scene " + id); yield break; }
                bool korean = id == 10123;
                current.Actor.Skip();
                yield return new WaitForSeconds(.25f);
                var audio = current.Audio;
                var voice = korean ? VoiceSource.GlWindows : VoiceSource.CnAndroid;
                audio.SetDialog(voice, korean ? CaptionLanguage.Korean : CaptionLanguage.SimplifiedChinese, true);
                for (int i = 0; i < 2; i++)
                {
                    Talk();
                    yield return new WaitForSeconds(.1f);
                }
                int starts = audio.SpeechStarts;
                Talk();
                double began = Time.timeAsDouble;
                IEnumerator Sample(double time, int line, int clips)
                {
                    while (Time.timeAsDouble - began < time) yield return null;
                    bool shown = !string.IsNullOrEmpty(audio.Caption);
                    Debug.Log($"PROBE_TRANSLATED id={id} voice={voice} time={Time.timeAsDouble - began:F3} key={audio.CaptionKey} shown={shown} clips={audio.SpeechStarts - starts}");
                    Expect(audio.SpeechStarts == starts + clips && shown && audio.CaptionKey == (3, line), "translated cue " + id + " at " + time);
                    yield return Capture($"translated-{id}-{(int)(time * 10)}");
                }
                if (korean)
                {
                    yield return Sample(6, 2, 1);
                    yield return Sample(8.5, 2, 1);
                    Expect(audio.Page?.First.Text.TrimEnd().Length == 17 && audio.Continuation == null,
                        "next Korean page starts before the next voice file");
                    yield return Sample(14, 3, 2);
                    yield return Sample(17.5, 4, 2);
                }
                else
                {
                    yield return Sample(12, 1, 1);
                    yield return Sample(14, 2, 2);
                    yield return Sample(17, 2, 3);
                }
            }
        }

        IEnumerator CheckCaptionCues()
        {
            Expect(!surface && !remember && AudioListener.volume == 0 && current.Info.Key == "Home/10088",
                "isolated cue window");
            current.Actor.Skip();
            yield return new WaitForSeconds(.25f);
            var audio = current.Audio;
            audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.Japanese, true);
            if (mute) ToggleSound();
            Talk();
            yield return new WaitForSeconds(2);
            Expect(audio.Speaking && audio.CaptionKey == (1, 1), "first voice before mute");
            int starts = audio.SpeechStarts;
            ToggleSound();
            yield return new WaitForSeconds(3.3f);
            int before = audio.SpeechSample;
            Expect(audio.CaptionKey == (1, 2) && audio.SpeechMuted && before > 0 &&
                audio.SpeechStarts == starts + 1, "next voice progresses under mute");
            Pause();
            yield return new WaitForEndOfFrame();
            int held = audio.SpeechSample;
            yield return new WaitForSecondsRealtime(.25f);
            Expect(held == audio.SpeechSample, "paused muted speech holds");
            Pause();
            ToggleSound();
            yield return new WaitForSeconds(.2f);
            Debug.Log($"PROBE_MUTE_CUE starts={starts}->{audio.SpeechStarts} samples={before}/{held}/{audio.SpeechSample} caption={audio.CaptionKey}");
            Expect(!audio.SpeechMuted && audio.Speaking && audio.SpeechSample > held && held > 0 &&
                audio.SpeechStarts == starts + 1, "unmute current word without restarting");
            yield return Capture("voice-resume");

            foreach (int id in new[] { 10000, 20044, 10004, 20002, 10005, 10010, 10050 })
            {
                Request(library.Find(false, id));
                while (pending != null) yield return null;
                if (current.Info.Id != id) { Expect(false, "cue scene " + id); yield break; }
                current.Actor.Skip();
                yield return new WaitForSeconds(.25f);
                audio = current.Audio;
                bool thai = id is 10000 or 20044 or 10004;
                audio.SetDialog(VoiceSource.JpWindows, thai ? CaptionLanguage.Thai : CaptionLanguage.Japanese, true);
                int group = id switch { 10005 => 2, 10010 => 5, _ => 1 };
                for (int i = 0; i < group; i++)
                {
                    if (i > 0) yield return new WaitForSeconds(.1f);
                    Talk();
                }
                if (id == 20002 || id == 10005 || id == 10010)
                {
                    int cues = audio.SpeechCues;
                    double start = Time.timeAsDouble;
                    IEnumerator Sample(double at, string label, bool bottom = false)
                    {
                        while (Time.timeAsDouble < start + at) yield return null;
                        string text = bottom ? audio.Continuation : audio.Caption;
                        Debug.Log($"PROBE_SCRIPT id={id} time={Time.timeAsDouble - start:F3} visible={text?.Length ?? 0} cues={audio.SpeechCues - cues}");
                        Expect(label == null ? text == null : text?.StartsWith(label, StringComparison.Ordinal) == true,
                            "script screen " + id + " at " + at);
                        yield return Capture($"script-{id}-{(int)(at * 10)}");
                    }
                    if (id == 20002)
                    {
                        yield return Sample(.6, "― ぼく様");
                        Expect(audio.SpeechCues == cues, "caption before first audio cue");
                        yield return Sample(5.5, null, true);
                        yield return Sample(6.3, "― なんて", true);
                    }
                    else if (id == 10005)
                    {
                        yield return Sample(8, "― あれ見て！");
                        yield return Sample(9, "― ……。");
                        yield return Sample(11.9, null);
                    }
                    else
                    {
                        yield return Sample(.3, null);
                        yield return Sample(.95, "― こ、");
                    }
                    continue;
                }
                if (id == 10050)
                {
                    yield return new WaitForSeconds(.2f);
                    ToggleSound();
                    Talk();
                    yield return new WaitForSeconds(17.5f);
                    Debug.Log($"PROBE_MUTE_EFFECT starts={audio.EffectStarts} muted={audio.EffectMuted} listener={AudioListener.volume}");
                    Expect(audio.EffectStarts == 1 && audio.EffectMuted, "independent effect inherits mute");
                    ToggleSound();
                    Expect(!audio.EffectMuted && audio.EffectStarts == 1, "unmute effect without replay");
                    continue;
                }
                double until = Time.timeAsDouble + 4;
                while (audio.Caption == null && Time.timeAsDouble < until) yield return null;
                string first = audio.Caption;
                Expect(first != null && audio.CaptionKey == (1, 1) && audio.Page != null, "Thai cue " + id);
                if (id == 10000 && audio.Page != null)
                {
                    Expect(audio.Page.At(1320).top.EndsWith("ทำ", StringComparison.Ordinal) &&
                        audio.Page.At(1380).top.EndsWith("ทำง", StringComparison.Ordinal), "Thai scripted boundary");
                }
                if (id == 20044)
                    Expect(audio.Page?.Second?.Text.Contains("จริงๆ") == true, "Thai label from the localized script");
                yield return Capture("thai-first-" + id);
                yield return new WaitForSeconds(id == 10004 ? 3.5f : 1.5f);
                if (id == 10004)
                    Expect(audio.Caption?.TrimEnd().Length == 63 && audio.Caption.Contains("รู้สึก"), "Thai script wording");
                Debug.Log($"PROBE_THAI id={id} script={audio.Page != null} first={first?.Length} last={audio.Page?.First.LastMs}");
                yield return Capture("thai-" + id);
            }
        }

        IEnumerator CheckCaptionWindow()
        {
            Expect(!surface && current.Info.Key == "Home/10088" && deck.Art?.Face && !remember,
                "caption window needs 10088, system font and isolated settings");
            current.Actor.Skip();
            yield return new WaitForSeconds(.25f);
            Talk();
            var audio = current.Audio;
            double deadline = Time.timeAsDouble + 7;
            while (audio.CaptionKey != (1, 2) && Time.timeAsDouble < deadline) yield return null;
            Expect(audio.CaptionKey == (1, 2), "second voice cue");
            yield return new WaitForSeconds(7);
            Pause();
            audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.Japanese, false);
            yield return Capture("caption-off");
            var folder = deck.FolderTab;
            var gap = (deck.BottomBar.xMax + deck.PlayerStrip.x)*.5f;
            Expect(deck.DockTop(folder.x-15,folder.center.x) == folder.y &&
                deck.DockTop(folder.xMax+5,deck.PlayerStrip.xMax) == deck.PlayerStrip.y &&
                deck.DockTop(gap-30,gap+30) == Deck.UiHeight &&
                deck.DockTop(deck.BottomBar.x,gap) == deck.BottomTool(0).y, "caption limits follow visible dock segments");
            foreach (CaptionLanguage language in Enum.GetValues(typeof(CaptionLanguage)))
            {
                audio.SetDialog(VoiceSource.JpWindows, language, true);
                yield return Capture("caption-" + language);
                Expect(deck.CaptionBottom > 0 && deck.CaptionBottom + 7.9f < deck.BottomTool(0).y * Deck.UiScale,
                    "no overlap with protruding artwork " + language);
                var page = audio.Page;
                Expect(page?.Second != null && audio.Caption == page.First.Text &&
                    audio.Continuation == page.Second.Text, "two complete lines " + language);
                bool system = deck.CaptionFont == deck.Art.Face && deck.CaptionFont.dynamic;
                Expect(system && (audio.Caption + audio.Continuation).All(c =>
                    char.IsWhiteSpace(c) || deck.CaptionFont.HasCharacter(c)), "caption glyphs " + language);
                Debug.Log($"PROBE_CAPTION_WINDOW language={language} system={system} top={audio.Caption?.Length} bottom={audio.Continuation?.Length} paused={paused}");
            }
            float withBar = deck.CaptionBottom;
            float art = deck.BottomTool(0).y * Deck.UiScale;
            ViewShortcut(KeyCode.E);
            yield return Capture("caption-edit");
            Expect(editing && deck.CaptionBottom + 7.9f < Deck.EditPanel.y * Deck.UiScale &&
                !string.IsNullOrEmpty(audio.Continuation), "both lines clear view editor");
            ViewShortcut(KeyCode.E);
            ToggleControls();
            yield return Capture("caption-hidden");
            Expect(!deck.Visible && deck.CaptionBottom >= withBar && deck.CaptionBottom < Screen.height &&
                !string.IsNullOrEmpty(audio.Continuation), "both lines survive hiding controls");
            Debug.Log($"PROBE_CAPTION_OFFSET shown={withBar} hidden={deck.CaptionBottom} art={art}");
            ToggleControls();
            yield return new WaitForSecondsRealtime(.35f);
            audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.Japanese, false);
            yield return Capture("caption-clear");
            Expect(audio.Caption == null && audio.Continuation == null, "clear both labels");
            Pause();
        }

        IEnumerator CheckCaptionActions()
        {
            Expect(!surface && !remember && AudioListener.volume == 0, "isolated caption window");
            foreach (int id in new[] { 13001, 16018, 10026, 16011, 10073 })
            {
                Request(library.Find(false, id));
                while (pending != null) yield return null;
                if (current.Info.Id != id) { Expect(false, "action scene " + id); yield break; }
                current.Actor.Skip();
                yield return new WaitForSeconds(.25f);
                var audio = current.Audio;
                var language = id switch
                {
                    10026 or 16011 => CaptionLanguage.Thai,
                    10073 => CaptionLanguage.English,
                    _ => CaptionLanguage.Japanese
                };
                audio.SetDialog(VoiceSource.JpWindows, language, true);
                int group = id switch { 13001 or 10026 => 3, 16011 => 5, 10073 => 2, _ => 1 };
                for (int i = 0; i < group; i++)
                {
                    if (i > 0) yield return new WaitForSeconds(.1f);
                    Talk();
                }
                double start = Time.timeAsDouble;
                IEnumerator CheckAt(double time, string expected, bool lower = false)
                {
                    while (Time.timeAsDouble < start + time) yield return null;
                    string text = lower ? audio.Continuation : audio.Caption;
                    Expect(expected == null ? audio.Caption == null && audio.Continuation == null :
                        text?.Contains(expected) == true, "caption action " + id + " at " + time);
                    Debug.Log($"PROBE_ACTION_TEXT id={id} group={group} time={Time.timeAsDouble - start:F3} top={audio.Caption?.Length ?? 0} lower={audio.Continuation?.Length ?? 0}");
                    yield return Capture($"action-{id}-{group}-{(int)(time * 10)}");
                }
                if (id == 13001)
                {
                    int cues = audio.SpeechCues;
                    yield return CheckAt(8.7, null);
                    Expect(audio.SpeechCues == cues + 3 && audio.CaptionKey == (3, 3), "silent labels still deliver voice events");
                    Pause();
                    audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.English, true);
                    yield return Capture("action-poem-english");
                    Expect(audio.Caption == null && audio.Page == null, "paused language change keeps poem hidden");
                    audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.Japanese, true);
                    Pause();
                    Talk();
                    yield return new WaitForSeconds(.1f);
                    Talk();
                    group = 5;
                    start = Time.timeAsDouble;
                    yield return CheckAt(4.5, "見て。");
                    yield return CheckAt(9.6, null);
                    yield return CheckAt(13, "月、綺麗だね。");
                    yield return CheckAt(21.4, "本当に、綺麗……。");
                    yield return CheckAt(27.9, null);
                }
                else if (id == 16018) yield return CheckAt(11.2, "6羽", true);
                else if (id == 10026) yield return CheckAt(3.7, "บอกไว้ก่อนเลยนะ");
                else if (id == 16011) yield return CheckAt(4, "ชะ... ใช่ค่ะ");
                else yield return CheckAt(8.5, "It's comfier", true);
            }
        }

        IEnumerator CheckCaptionSegments(bool localized)
        {
            Expect(!surface && !remember && AudioListener.volume == 0, "isolated caption window");
            foreach (int id in localized ? new[] { 10000, 10012, 10051 } : new[] { 10021, 10012, 20020, 10105 })
            {
                Request(library.Find(false, id));
                while (pending != null) yield return null;
                if (current.Info.Id != id) { Expect(false, "caption scene " + id); yield break; }
                current.Actor.Skip();
                yield return new WaitForSeconds(.25f);
                int group = id switch { 10021 => 1, 10000 => 2, 10051 => 3, _ => 5 };
                if (localized) current.Audio.SetDialog(VoiceSource.JpWindows,
                    id == 10000 ? CaptionLanguage.Thai : CaptionLanguage.English, true);
                for (int i = 0; i < group; i++)
                {
                    if (i > 0) yield return new WaitForSeconds(.1f);
                    Talk();
                }
                var audio = current.Audio;
                var began = Time.timeAsDouble;
                IEnumerator Sample(float at, int row, int top, int bottom, int fullTop = 0, int fullBottom = 0)
                {
                    while (Time.timeAsDouble < began + at) yield return null;
                    string Visible(string text) => localized ? text?.TrimEnd() : text;
                    int first = Visible(audio.Caption)?.Length ?? 0, second = Visible(audio.Continuation)?.Length ?? 0;
                    Debug.Log($"PROBE_SEGMENT id={id} at={Time.timeAsDouble - began:F3} key={audio.CaptionKey} visible={first}/{second}");
                    bool Matches(string text, string source, int count, int total)
                    {
                        if (count == 0) return text == null;
                        string full = Visible(source);
                        return full?.Length == (total == 0 ? count : total) &&
                            full.StartsWith(Visible(text), StringComparison.Ordinal);
                    }
                    Expect(audio.CaptionKey == (group, row) && first == top && second == bottom &&
                        Matches(audio.Caption, audio.Page?.First.Text, top, fullTop) &&
                        Matches(audio.Continuation, audio.Page?.Second?.Text, bottom, fullBottom),
                        "voice and screen segment " + id + " at " + at);
                    yield return Capture($"segment-{id}-{(int)(at * 10)}");
                }
                if (id == 10000)
                {
                    yield return Sample(5f, 1, 47, 0);
                    yield return Sample(12f, 2, 47, 46);
                }
                else if (id == 10051)
                {
                    // The last visible character precedes a trailing wait and a clear.
                    while (Time.timeAsDouble < began + 4.5 && audio.Continuation?.TrimEnd().Length != 38) yield return null;
                    Expect(audio.CaptionKey == (3, 1) && audio.Page?.Second?.Text.TrimEnd().Length == 38 &&
                        audio.Continuation?.TrimEnd() == audio.Page.Second.Text.TrimEnd(), "complete English line before clear");
                    Debug.Log($"PROBE_SEGMENT id={id} at={Time.timeAsDouble - began:F3} key={audio.CaptionKey} before-clear={audio.Continuation?.Length}");
                    yield return Capture("segment-10051-before-clear");
                    yield return Sample(9.5f, 1, 31, 26);
                }
                else if (id == 10012 && localized)
                {
                    yield return Sample(4f, 1, 29, 0);
                    yield return Sample(10f, 2, 29, 38);
                    yield return Sample(17.5f, 3, 19, 0);
                }
                else if (id == 10021)
                {
                    yield return Sample(2f, 1, 7, 0, fullTop: 16);
                    yield return Sample(11f, 2, 16, 21);
                }
                else if (id == 10012)
                {
                    yield return Sample(4.5f, 1, 21, 0);
                    yield return Sample(11f, 2, 21, 17, fullBottom: 21);
                    yield return Sample(15.1f, 3, 21, 21);
                    yield return Sample(19f, 3, 12, 0);
                }
                else if (id == 10105)
                {
                    yield return Sample(3f, 1, 6, 0);
                    yield return Sample(8f, 2, 6, 20);
                    yield return Sample(11f, 3, 8, 0);
                }
                else
                {
                    yield return Sample(1.8f, 1, 8, 0);
                    yield return Sample(7.2f, 1, 22, 10);
                    yield return Sample(10f, 1, 14, 0);
                    yield return Sample(20f, 2, 14, 23);
                }
            }
        }

        IEnumerator CheckStory()
        {
            Expect(!remember && !surface && AudioListener.volume == 0 && Time.timeScale == 1, "isolated story playback");
            if (failures != 0) yield break;

            foreach (var scene in library.Scenes.Where(s => s.Scenario))
            {
                if (current.Info != scene) Request(scene);
                while (pending != null) yield return null;
                Expect(problem == null && current.Info == scene, "load " + scene.Key);
                if (current.Info != scene) yield break;

                var actor = current.Actor;
                var state = actor.Lead.AnimationState;
                var audio = current.Audio;
                audio.EnableSound(true);
                var observed = new System.Collections.Generic.List<Spine.Event>();
                void Record(Spine.TrackEntry entry, Spine.Event cue)
                {
                    if (entry.TrackIndex != 1) return;
                    observed.Add(cue);
                    Debug.Log(FormattableString.Invariant($"PROBE_STORY_EVENT {scene.Key} {entry.Animation.Name} {cue.Data.Name} text={cue.String} time={cue.Time:F9} observed={entry.TrackTime:F6}"));
                }
                state.Event += Record;
                while (actor.Opening || LoadingVisible) yield return null;
                yield return new WaitForSeconds(.5f);
                Expect(actor.CanTalk(false) == (actor.LineCount > 0) && !actor.CanTalk(true), "story commands " + scene.Key);
                if (actor.LineCount > 0)
                {
                    yield return CheckEmptyBodyTap(.5f, .5f);
                    yield return CheckEmptyBodyTap(.642f, .259f);
                    int before = lastUserTalkFrame;
                    Pause();
                    UserTalk();
                    yield return null;
                    Expect(paused && lastUserTalkFrame == before, "paused story command " + scene.Key);
                    Pause();
                }
                Expect(state.GetCurrent(1) == null && observed.Count == 0, "no automatic story dialogue " + scene.Key);

                for (int i = 0; i < actor.LineCount; i++)
                {
                    observed.Clear();
                    UserTalk();
                    var line = state.GetCurrent(1);
                    UserTalk();
                    Expect(line != null && line == state.GetCurrent(1), "single story start " + scene.Key);
                    if (line == null) yield break;

                    string name = line.Animation.Name;
                    var expected = line.Animation.Timelines.OfType<Spine.EventTimeline>().SelectMany(t => t.Events).ToArray();
                    var follow = line.Next;
                    bool loop = follow?.Loop == true;
                    float duration = line.AnimationEnd;
                    double start = Time.timeAsDouble;
                    double deadline = start + duration + (loop ? follow.AnimationEnd : 0) + 2;
                    while (Time.timeAsDouble < deadline)
                    {
                        var active = state.GetCurrent(1);
                        if (loop ? active == follow && active.IsComplete : active == null) break;
                        yield return null;
                    }
                    var after = state.GetCurrent(1);
                    Expect(loop ? after == follow && after.IsComplete : after == null, "story end " + scene.Key + " " + name);
                    Expect(observed.SequenceEqual(expected), "story events in order " + scene.Key + " " + name);
                    string next = after?.Animation.Name ?? "-";
                    Debug.Log(FormattableString.Invariant($"PROBE_STORY_LINE {scene.Key} {name} next={next} duration={duration:F6} elapsed={Time.timeAsDouble - start:F6} events={observed.Count}"));
                }
                state.Event -= Record;
                Debug.Log($"PROBE_STORY_SCENE {scene.Key} lines={actor.LineCount} speech={audio.SpeechStarts} effects={audio.EffectStarts} routed={audio.Effects.Routed} timeline={audio.Effects.Fired} text={audio.HasText}");
            }
        }

        IEnumerator CheckVoiceRouting()
        {
            if (remember || surface || AudioListener.volume != 0 || current.Info.Key != "Home/16000")
                throw new InvalidOperationException("Voice routing requires a silent test window on Home/16000");
            current.Actor.Skip();
            yield return new WaitForSeconds(.25f);
            var audio = current.Audio;
            audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.Japanese, true);
            audio.EnableSound(true);
            int origin = audio.SpeechStarts;
            // Nine cues consume eight dialogue clips. The next animation cycle continues from the second clip.
            int[] totals = { 1, 3, 5, 8, 9, 10, 12 };
            int[] last = { 279668, 520556, 396812, 328266, 279668, 354608, 337306 };
            for (int i = 0; i < totals.Length; i++)
            {
                Talk();
                double until = Time.timeAsDouble + 28;
                while (audio.SpeechStarts < origin + totals[i] && Time.timeAsDouble < until) yield return null;
                yield return new WaitForSeconds(.2f);
                Debug.Log($"PROBE_ROUTE action={i + 1} starts={audio.SpeechStarts - origin} samples={audio.SpeechSamples}");
                Expect(audio.SpeechStarts == origin + totals[i] && audio.SpeechSamples == last[i], "dialogue order " + (i + 1));
                if (i != 3) continue;
                var pair = audio.GetComponents<AudioSource>().Where(s => s.isPlaying && s.clip &&
                    (s.clip.samples == 348258 || s.clip.samples == 328266)).OrderBy(s => s.clip.samples).ToArray();
                Expect(pair.Length == 2 && pair[0].clip != pair[1].clip, "both lines continue across the 33 ms gap");
                audio.EnableSound(false);
                Expect(pair.All(s => s.mute), "mute every overlapping line");
                Pause();
                yield return new WaitForSecondsRealtime(.1f);
                var offsets = pair.Select(s => s.timeSamples).ToArray();
                yield return new WaitForSecondsRealtime(.25f);
                Expect(pair.Select(s => s.timeSamples).SequenceEqual(offsets), "pause every overlapping line");
                Pause();
                yield return new WaitForSeconds(.2f);
                Expect(pair.Select((s, j) => s.timeSamples > offsets[j]).All(x => x), "resume muted lines");
                audio.EnableSound(true);
                Expect(pair.All(s => !s.mute), "unmute every overlapping line");
            }
            Replay();
            current.Actor.Skip();
            yield return new WaitForSeconds(.25f);
            Expect(!audio.Speaking, "replay stops dialogue");
            Talk();
            yield return new WaitForSeconds(1);
            Expect(audio.Speaking && audio.SpeechSamples == last[0], "replay resets dialogue order");
            audio.SetDialog(VoiceSource.GlWindows, CaptionLanguage.English, true);
            Expect(!audio.Speaking, "voice change stops dialogue");
        }

        IEnumerator CheckDialog()
        {
            int count = 0;
            foreach (int id in new[] { 10140, 10006, 10015, 13001, 10088, 10000, 10013, 10001, 10122, 10050, 10039, 10134, 13008, 20004, 10026, 10086 })
            {
                var item = library.Find(false, id);
                if (item == null) { Expect(false, "dialog fixture " + id); yield break; }
                if (id == 10000) Replay();
                if (current.Info != item) Request(item);
                if (id == 10000 && pending != null)
                {
                    Talk();
                    Expect(!skipPrompt && !AudioListener.pause, "scene change rejects stale skip input");
                }
                while (pending != null) yield return null;
                if (current.Info != item) { Expect(false, "load dialog " + id); yield break; }
                var audio = current.Audio;
                audio.EnableSound(true);
                var actor = current.Actor;
                var rows = library.Captions(item, CaptionLanguage.Japanese, VoiceSource.JpWindows, out var pages);
                bool Showing(int group, int line)
                {
                    pages.TryGetValue((group, line), out var page);
                    return audio.CaptionKey == (group, line) && !string.IsNullOrEmpty(audio.Caption)
                        && (page?.First.Text ?? rows[(group, line)].text).StartsWith(audio.Caption, StringComparison.Ordinal)
                        && (audio.Continuation == null || page?.Second?.Text.StartsWith(audio.Continuation, StringComparison.Ordinal) == true);
                }
                if (id == 10140)
                {
                    deck.SetDialogDefault(current, true, 2);
                    if (library.DialogLanguages(item).captions.Contains(CaptionLanguage.English))
                    {
                        deck.SetDialogDefault(current, false, 3);
                        Expect(audio.Language == CaptionLanguage.English, "added English subtitles are selectable");
                    }
                    deck.SetDialogDefault(current, false, 6);
                    double until = Time.timeAsDouble + 7;
                    while (!audio.Speaking && Time.timeAsDouble < until) yield return null;
                    Expect(audio.Voice == VoiceSource.JpWindows && audio.Language == CaptionLanguage.Japanese &&
                        audio.Speaking && audio.SpeechStarts == 1 && audio.HasText,
                        "unsupported default languages use the scene's Japanese opening");
                    Expect(audio.SpeechSamples == 86897, "10140 opens with the first announcement clip");
                    Debug.Log($"PROBE_LANGUAGE scene={id} voice={audio.Voice} caption={audio.Language} starts={audio.SpeechStarts} text={audio.HasText} samples={audio.SpeechSamples}");
                    deck.SetDialogDefault(current, true, 0);
                    deck.SetDialogDefault(current, false, 0);
                }
                if (id == 10026 || id == 10086)
                {
                    yield return new WaitForSeconds(id == 10026 ? 7.5f : .8f);
                    Expect(audio.SpeechCues == 1 && audio.SpeechStarts == (id == 10026 ? 1 : 0),
                        "standalone opening voice event " + id);
                }
                else if (id == 10000)
                {
                    // Aru_home starts 5 s into the director, the paired events are 4.3 s into that clip.
                    double deadline = Time.realtimeSinceStartupAsDouble + 18;
                    while (audio.SpeechCues == 0 && actor.Elapsed < 10 && Time.realtimeSinceStartupAsDouble < deadline)
                        yield return null;
                    Debug.Log($"PROBE_OPENING_VOICE scene={id} timeline={actor.Elapsed:F3} track={actor.Lead.AnimationState.GetCurrent(0)?.TrackTime:F3}");
                    Expect(Math.Abs(actor.Elapsed - 9.3) < .15, "opening cue time including clip offset");
                    yield return new WaitForSeconds(.45f);
                    Expect(audio.SpeechCues == 1 && audio.SpeechStarts == 1, "one opening line from paired events");
                    Expect(audio.Subtitles && audio.Caption == null && audio.Page == null && audio.Continuation == null,
                        "opening speech without dialogue labels");
                    actor.Skip();
                    yield return new WaitForSeconds(.2f);
                    Expect(!audio.Speaking && audio.Caption == null, "opening voice cancelled");
                }
                else
                {
                    actor.Skip();
                    yield return new WaitForSeconds(.2f);
                    if (id == 10122)
                    {
                        audio.SetDialog(VoiceSource.CnAndroid, CaptionLanguage.Japanese, true);
                        Expect(audio.Voice == VoiceSource.JpWindows && audio.HasVoice && audio.HasText, "unavailable CN selection uses JP");
                    }
                    Talk();
                    switch (id)
                    {
                        case 10140:
                            for (int click = 2; click <= 3; click++)
                            {
                                yield return new WaitForSeconds(.1f);
                                Talk();
                            }
                            double start = Time.timeAsDouble;
                            IEnumerator CheckAnnouncement(double at, int row, string upper, string reply = null)
                            {
                                while (Time.timeAsDouble < start + at) yield return null;
                                Expect(audio.CaptionKey == (3, row) && audio.Caption?.TrimEnd() == upper &&
                                    audio.Continuation?.TrimEnd() == reply, "announcement and response at " + at);
                                Debug.Log($"PROBE_ANNOUNCEMENT time={Time.timeAsDouble - start:F3} key={audio.CaptionKey} visible={audio.Caption?.Length}/{audio.Continuation?.Length ?? 0}");
                                yield return Capture($"announcement-{row}-{(int)(at * 10)}");
                            }
                            const string lead = "― <撮影を行います――";
                            const string full = lead + "3、2、1。>";
                            yield return CheckAnnouncement(1, 1, lead);
                            yield return CheckAnnouncement(3.5, 2, lead + "3、");
                            yield return CheckAnnouncement(6.8, 3, full, "― に、");
                            yield return CheckAnnouncement(8, 3, full, "― に、にっ！");
                            for (int click = 4; click <= 6; click++)
                            {
                                yield return new WaitForSeconds(.1f);
                                Talk();
                            }
                            yield return new WaitForSeconds(1.1f);
                            Expect(Showing(6, 1), "prompt starts mixed sequence");
                            yield return new WaitForSeconds(1.85f);
                            Expect(Showing(6, 2), "short reply between two prompts");
                            yield return new WaitForSeconds(1.35f);
                            Expect(Showing(6, 3), "second prompt after reply");
                            yield return new WaitForSeconds(3.6f);
                            Expect(Showing(6, 4), "last reply after second prompt");
                            break;
                        case 10006:
                            Talk();
                            yield return new WaitForSeconds(.1f);
                            Talk();
                            yield return new WaitForSeconds(9);
                            Expect(Showing(3, 2), "third sound retains the second row");
                            yield return new WaitForSeconds(3.7f);
                            Expect(Showing(3, 2) && audio.Continuation == pages[(3, 2)].Second.Text, "retained row finishes");
                            yield return new WaitForSeconds(2.5f);
                            Expect(Showing(3, 3), "fourth sound advances to the third row");
                            break;
                        case 10015:
                            for (int click = 2; click <= 5; click++)
                            {
                                yield return new WaitForSeconds(.1f);
                                Talk();
                            }
                            double deadline = Time.timeAsDouble + 5;
                            while (Time.timeAsDouble < deadline && audio.CaptionKey != (5, 2)) yield return null;
                            Expect(audio.CaptionKey == (5, 2) && audio.Caption?.Length == 16,
                                "second sound does not compress the inline wait on page one");
                            yield return new WaitForSeconds(1);
                            Expect(audio.Caption == pages[(5, 1)].First.Text, "page one finishes after the second sound");
                            yield return new WaitForSeconds(2.5f);
                            Expect(Showing(5, 2), "page two follows the script clear");
                            break;
                        case 13001:
                            for (int click = 2; click <= 5; click++)
                            {
                                yield return new WaitForSeconds(.1f);
                                Talk();
                            }
                            yield return new WaitForSeconds(1);
                            Expect(!string.IsNullOrEmpty(audio.Caption), "complete dialogue group shows its script");
                            for (int part = 6; part <= 8; part++)
                            {
                                int starts = audio.SpeechStarts;
                                Talk();
                                yield return new WaitForSeconds(2);
                                Expect(actor.Lead.AnimationState.GetCurrent(1)?.Animation.Name == $"Talk_{part:00}_M" &&
                                    audio.SpeechStarts == starts + 1, "isolated voice plays " + part);
                                Expect(audio.Caption == null && audio.Continuation == null && audio.Page == null,
                                    "isolated voice has no dialogue script " + part);
                                audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.English, true);
                                Expect(audio.Caption == null && audio.Page == null, "isolated voice stays uncaptioned in English " + part);
                                audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.Japanese, true);
                            }
                            Talk();
                            yield return new WaitForSeconds(1);
                            Expect(Showing(1, 1), "dialogue script returns after isolated voices");
                            break;
                        case 10088:
                            double until = Time.timeAsDouble + 3;
                            while (audio.SpeechCues == 0 && Time.timeAsDouble < until) yield return null;
                            Expect(audio.SpeechCues == 1 && Showing(1, 1) && audio.Caption.StartsWith("―", StringComparison.Ordinal),
                                "first cue deduplicated with script punctuation");
                            yield return new WaitForSeconds(4.2f);
                            Expect(Showing(1, 2) && audio.Caption.Length == 9 && audio.Continuation == null, "single visible anchor");
                            yield return new WaitForSeconds(1.5f);
                            Expect(Showing(1, 2) && audio.Continuation?.Length == 8, "second anchor pauses after eight characters");
                            Pause();
                            string held = audio.Continuation;
                            yield return new WaitForSecondsRealtime(.35f);
                            Expect(held == audio.Continuation, "pause freezes both anchors");
                            Pause();
                            audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.Japanese, false);
                            Expect(audio.Caption == null && audio.Continuation == null && audio.Page == null, "hide both anchors");
                            audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.Japanese, true);
                            Expect(Showing(1, 2) && audio.Continuation == held, "restore both anchors");
                            yield return new WaitForSeconds(1.8f);
                            Expect(Showing(1, 2) && audio.Continuation?.Length == 15, "second inline wait");
                            Debug.Log($"PROBE_CAPTION scene={id} top={audio.Caption?.Length} bottom={audio.Continuation?.Length} anchors={audio.Page?.First.Y}/{audio.Page?.Second?.Y}");
                            yield return Capture("dialog-pair");
                            Talk();
                            yield return new WaitForSeconds(.4f);
                            Expect(!audio.Speaking && audio.Caption == null && audio.Continuation == null, "no stale voice after interruption");
                            yield return new WaitForSeconds(1);
                            Expect(audio.Speaking && Showing(2, 1) && audio.SpeechCues == 3, "new voice after interruption");
                            audio.SetDialog(VoiceSource.GlWindows, CaptionLanguage.Korean, true);
                            Expect(!audio.Speaking && audio.Caption == null, "voice change stops old language");
                            yield return new WaitForSeconds(3.7f);
                            Expect(audio.CaptionKey == (2, 2) && audio.Caption?.TrimEnd().Length == 6 &&
                                audio.Continuation == null, "next cue resumes Korean on the original action clock");
                            audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.Japanese, true);
                            Talk();
                            yield return new WaitForSeconds(.15f);
                            Talk();
                            yield return new WaitForSeconds(15.05f);
                            Expect(Showing(4, 2) && audio.Continuation == null, "hold upper row pending next voice");
                            yield return new WaitForSeconds(2);
                            Expect(Showing(4, 3) && audio.Continuation != null && audio.Caption == pages[(4, 2)].First.Text,
                                "third row appears under retained previous row");
                            break;
                        case 10013:
                            yield return new WaitForSeconds(1);
                            Expect(Showing(1, 1), "first caption from single voice");
                            yield return new WaitForSeconds(4.75f);
                            Expect(audio.SpeechCues == 1 && audio.SpeechStarts == 1 && Showing(1, 2), "second caption from single voice");
                            break;
                        case 10001:
                            yield return new WaitForSeconds(2);
                            Expect(Showing(1, 1), "single caption first sound");
                            yield return new WaitForSeconds(3.8f);
                            Expect(Showing(1, 1) && audio.SpeechCues == 2 && audio.SpeechStarts == 2, "single caption retained over two sounds");
                            break;
                        case 10122:
                            yield return new WaitForSeconds(1.4f);
                            Expect(Showing(1, 1) && audio.SpeechCues == 1 && audio.SpeechStarts == 1, "available voice starts once");
                            audio.SetDialog(VoiceSource.CnAndroid, CaptionLanguage.SimplifiedChinese, true);
                            yield return new WaitForSeconds(2.1f);
                            Expect(audio.Language == CaptionLanguage.SimplifiedChinese && audio.Caption?.Contains("저기, 선생님.") == true,
                                "SC displays its own Korean script");
                            Debug.Log($"PROBE_LANGUAGE scene={id} voice={audio.Voice} caption={audio.Language} starts={audio.SpeechStarts} text={audio.Caption?.Length}");
                            yield return Capture("sc-original");
                            audio.SetDialog(VoiceSource.CnAndroid, CaptionLanguage.Japanese, true);
                            Expect(Showing(1, 1), "translation restored mid-line");
                            audio.SetDialog(VoiceSource.CnAndroid, CaptionLanguage.SimplifiedChinese, true);
                            yield return new WaitForSeconds(2.55f);
                            audio.SetDialog(VoiceSource.CnAndroid, CaptionLanguage.Japanese, true);
                            Expect(Showing(1, 2) && audio.SpeechCues == 2 && audio.SpeechStarts == 2, "changing text preserves current voice");
                            break;
                        case 10039:
                            Talk();
                            yield return new WaitForSeconds(.15f);
                            Talk();
                            yield return new WaitForSeconds(7.6f);
                            Expect(Showing(3, 2), "additional row contained in first clip");
                            yield return new WaitForSeconds(6.8f);
                            Expect(audio.Continuation == pages[(3, 2)].Second.Text, "page held after the first clip rows");
                            yield return new WaitForSeconds(2);
                            Expect(Showing(3, 3), "second clip does not rewind previous row");
                            break;
                        case 13008:
                            yield return new WaitForSeconds(10.6f);
                            Expect(audio.SpeechCues == 2 && audio.SpeechStarts == 2 && Showing(1, 2),
                                "paired alias must not change dialogue group");
                            break;
                        case 20004:
                            yield return new WaitForSeconds(1);
                            Expect(audio.SpeechCues == 1 && audio.SpeechStarts == 1, "paired alias with different prefix");
                            break;
                        case 10134:
                            Talk();
                            yield return new WaitForSeconds(2.8f);
                            Expect(audio.SpeechCues == 1 && audio.SpeechStarts == 1 && Showing(2, 1), "first numbered cue");
                            yield return new WaitForSeconds(5.8f);
                            Expect(audio.SpeechCues == 2 && audio.SpeechStarts == 2 && Showing(2, 2), "bare and numbered cues at the same time");
                            yield return new WaitForSeconds(7.5f);
                            Expect(Showing(2, 3), "last caption after paired cues");
                            break;
                        case 10050:
                            yield return new WaitForSeconds(2);
                            Expect(audio.SpeechStarts == 1 && Showing(1, 1), "standalone Talk event");
                            Talk();
                            yield return new WaitForSeconds(17.65f);
                            Expect(audio.SpeechStarts == 2 && audio.EffectStarts == 1 && Showing(2, 2),
                                "late effect leaves second caption intact");
                            Talk();
                            yield return new WaitForSeconds(3);
                            Expect(audio.CaptionKey == (3, 1) && audio.Continuation != null, "first page of one voice");
                            string upper = audio.Caption;
                            yield return new WaitForSeconds(5);
                            Expect(audio.CaptionKey == (3, 1) && audio.Continuation != null && audio.Caption != upper
                                && audio.SpeechStarts == 3, "page break without a new voice");
                            break;
                    }
                }
                Debug.Log($"PROBE_LINE scene={id} cues={audio.SpeechCues} voices={audio.SpeechStarts} effects={audio.EffectStarts} characters={audio.Caption?.Length ?? 0}");
                yield return Capture("dialog-" + id);
                count++;
            }
            Debug.Log($"PROBE_DIALOG_CASES count={count}");
        }

        // Called only for the full 10088 library. The listener remains silent during all probes.
        IEnumerator CheckAudio()
        {
            var audio = current.Audio;
            var music = audio.Music;
            if (music == null) { Expect(false, "music source"); yield break; }
            var track = library.Music(current.Info);
            var clip = music.Current.clip;
            if (!clip || !track.TryLoop(clip.frequency, clip.samples, out int first, out int last))
            {
                Expect(false, "music loop metadata");
                yield break;
            }
            Debug.Log($"PROBE_MUSIC rate={clip.frequency} total={clip.samples} first={first} last={last} gain={music.Current.volume:F3}");
            Expect(Mathf.Approximately(music.Current.volume, .6f), "music gain");
            foreach (VoiceSource voice in Enum.GetValues(typeof(VoiceSource)))
            {
                audio.SetDialog(voice, CaptionLanguage.Japanese, true);
                Replay();
                current.Actor.Skip();
                yield return null;
                Talk();
                double deadline = Time.realtimeSinceStartupAsDouble + 3;
                while ((!audio.Speaking || audio.Caption == null) && Time.realtimeSinceStartupAsDouble < deadline)
                    yield return null;
                Expect(audio.Speaking && audio.Caption != null, "voice and captions " + voice);
                if (audio.Caption == null) continue;
                int start = audio.Caption.Length;
                yield return new WaitForSeconds(.3f);
                Expect(audio.Caption != null && audio.Caption.Length > start, "progressive text " + voice);
                Pause();
                string partial = audio.Caption;
                yield return new WaitForSecondsRealtime(.25f);
                Expect(partial == audio.Caption, "subtitle stops in pause");
                Pause();
                foreach (CaptionLanguage language in Enum.GetValues(typeof(CaptionLanguage)))
                {
                    var rows = library.Captions(current.Info, language, voice, out var pages);
                    pages.TryGetValue((1, 1), out var page);
                    var expected = page?.First.Text ?? rows[(1, 1)].text;
                    audio.SetDialog(voice, language, true);
                    Expect(audio.CaptionKey == (1, 1) && !string.IsNullOrEmpty(audio.Caption)
                        && expected.StartsWith(audio.Caption, StringComparison.Ordinal) && audio.Page?.First.Text == page?.First.Text,
                        "selected caption " + language);
                }
                audio.SetDialog(voice, CaptionLanguage.SimplifiedChinese, false);
                Expect(audio.Caption == null && audio.Speaking, "captions disabled independently");
                audio.SetDialog(voice, CaptionLanguage.SimplifiedChinese, true);
                Expect(!string.IsNullOrEmpty(audio.Caption), "caption restored");
                Debug.Log($"PROBE_DIALOG voice={voice} languages=6 reveal={start}/{partial?.Length} speaking={audio.Speaking}");
                audio.EnableSound(false);
                int before = music.Current.timeSamples;
                yield return new WaitForSeconds(.2f);
                Expect(music.Current.mute && audio.Effects.Ambient.mute && music.Current.timeSamples > before, "mute maintains clocks");
                audio.EnableSound(true);
                audio.ClearLine();
                yield return null;
                Expect(!audio.Speaking && audio.Caption == null, "line cleared");
            }

            double timeout = Time.realtimeSinceStartupAsDouble + (last - music.Current.timeSamples) / (double)clip.frequency + 5;
            int previous = 0;
            while (music.LoopCount == 0 && Time.realtimeSinceStartupAsDouble < timeout)
            {
                previous = Math.Max(previous, music.Current.timeSamples);
                yield return null;
            }
            yield return new WaitForSeconds(.15f);
            int next = music.Current.timeSamples;
            Debug.Log($"PROBE_MUSIC_LOOP count={music.LoopCount} before={previous} after={next} playing={audio.PlayingMusic}");
            Expect(music.LoopCount == 1 && audio.PlayingMusic && previous > last - clip.frequency / 4
                && previous <= last + clip.frequency / 10 && next >= first && next < first + clip.frequency / 2,
                "scheduled music loop reaches specified range");
        }
    }
}
#endif
