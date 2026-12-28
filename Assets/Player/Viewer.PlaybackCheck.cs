// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        IEnumerator CheckStoryEndCues()
        {
            var state = current.Actor.Lead.AnimationState;
            // The first line holds a solid black overlay, then clears it at frame 260.
            yield return new WaitForSeconds(7.5f);
            Expect(state.GetCurrent(1)?.Animation.Name == "Talk_01_M" &&
                current.Actor.Lead.Skeleton.FindSlot("Fx_Fade")?.A == 0, "first story line clears black");
            yield return Capture("talk-return");
            int startAudio = 0, startText = 0, endAudio = 0, endText = 0;
            void Record(Spine.TrackEntry track, Spine.Event cue)
            {
                if (track.Animation.Name != "Talk_02_M") return;
                bool audio = cue.Data.Name == "images/Audio/Main_51000_005";
                if (!audio && !(cue.Data.Name == "Talk" && cue.String == "Main_51000_005")) return;
                bool first = cue.Time == 0;
                Expect(!paused && (first || cue.Time == track.AnimationEnd), "story cue at clip boundary");
                if (first) { if (audio) startAudio++; else startText++; }
                else { if (audio) endAudio++; else endText++; }
                Debug.Log($"PROBE_STORY_BOUNDARY event={cue.Data.Name} key={cue.Time:R} duration={track.AnimationEnd:R} track={track.TrackTime:F5}");
            }
            state.Event += Record;
            UserTalk();
            var second = state.GetCurrent(1);
            Expect(second?.Animation.Name == "Talk_02_M", "second story command");
            if (second != null)
            {
                yield return new WaitForSeconds(second.AnimationEnd - .25f);
                Pause();
                yield return new WaitForSecondsRealtime(.5f);
                Expect(startAudio == 1 && startText == 1 && endAudio == 0 && endText == 0,
                    "end cues held across pause");
                Pause();
                yield return new WaitForSeconds(.6f);
                Expect(endAudio == 1 && endText == 1 && state.GetCurrent(1) == null, "end cues before clearing track");
            }
            state.Event -= Record;
        }

        IEnumerator CheckTriangleOverlap()
        {
            var actor = current.Actor;
            var triangles = current.Placement.GetComponentsInChildren<ParticleSystem>(true)
                .Where(p => (p.name is "tri_par1" or "tri_par2") && p.transform.parent.name.StartsWith("FX_UI_CH9999_Transition_")).ToArray();
            int Active() => triangles.Count(p => p.gameObject.activeInHierarchy);
            Expect(triangles.Length == 11 && Active() == 0, "six inactive triangle groups");
            // FX3 through FX6 overlap only between 12.266667 and 12.4 seconds.
            while (actor.Elapsed < 12.29 && actor.Opening) yield return null;
            Pause();
            yield return new WaitForEndOfFrame();
            double at = actor.Elapsed;
            var live = triangles.Where(p => p.gameObject.activeInHierarchy).ToArray();
            var snapshot = live.Select(p => (p.time, p.particleCount)).ToArray();
            int groups = live.Select(p => p.transform.parent).Distinct().Count();
            int count = live.Sum(p => p.particleCount);
            Expect(at >= 12.26666 && at < 12.4 && live.Length == 7 && groups == 4 && count > 0, "triangle overlap");
            yield return Capture("overlap");
            yield return new WaitForSecondsRealtime(.4f);
            bool frozen = at == actor.Elapsed && Active() == live.Length &&
                snapshot.SequenceEqual(live.Select(p => (p.time, p.particleCount)));
            Expect(frozen, "overlapping triangles freeze");
            Pause();
            yield return new WaitForSeconds(.25f);
            int resumed = Active();
            Expect(resumed == 5 && actor.Elapsed > 12.4, "third triangle group exits on resume");
            Replay();
            yield return null;
            Expect(actor.Opening && Active() == 0, "replay hides overlapping triangles");
            while (actor.Elapsed < 4.5 && actor.Opening) yield return null;
            int replay = Active();
            actor.Skip();
            yield return null;
            Debug.Log($"PROBE_TRIANGLES at={at:F6} groups={groups} emitters={live.Length} particles={count} frozen={frozen} resumed={resumed} replay={replay} skipped={Active()}");
            Expect(replay == 2 && Active() == 0 && !actor.Opening, "first triangle group returns and clears on skip");
        }

        IEnumerator CheckCueSpacing(bool simultaneous)
        {
            var fx = current.Audio.Effects;
            Replay();
            // Simulate several keys becoming due before the mixer consumes another block.
            fx.AdvanceTimeline(simultaneous ? .067 : .33333334);
            var voices = current.Audio.GetComponents<AudioSource>().Where(s => s.isPlaying &&
                s.outputAudioMixerGroup && s.outputAudioMixerGroup.audioMixer.name == "TimelineEffects").ToArray();
            int count = simultaneous ? 3 : 5;
            Expect(fx.Fired == count && fx.Routed == count && voices.Length == count, "queued timeline channels");
            if (voices.Length != count) yield break;
            Pause();
            yield return new WaitForSecondsRealtime(.12f);
            Expect(voices.All(s => s.timeSamples == 0), "scheduled cues held during pause");
            Pause();
            yield return new WaitForSeconds(.15f);
            var positions = new int[count];
            for (int attempt = 0; attempt < 4; attempt++)
            {
                double block = AudioSettings.dspTime;
                for (int i = 0; i < count; i++) positions[i] = voices[i].timeSamples;
                if (AudioSettings.dspTime == block) break;
                yield return null;
            }
            Debug.Log($"PROBE_CUE_SPACING {current.Info.Key} samples={string.Join(",", positions)}");
            Expect(positions.All(p => p > 0), "scheduled cues start after resume");
            for (int i = 1; i < count; i++)
                Expect(simultaneous && i == 2 ? positions[i - 1] == positions[i] : positions[i - 1] > positions[i],
                    "cue order and simultaneous starts " + i);
            Expect(Math.Abs((positions[0] - positions[count - 1]) * 30 - voices[0].clip.frequency) <= 60,
                "one timeline frame from first to last cue");

            Replay();
            fx.AdvanceTimeline(.067);
            current.Actor.Skip();
            yield return new WaitForSeconds(.15f);
            Expect(fx.Fired == 0 && voices.All(s => !s.isPlaying), "skip cancels pending cues");
        }

        // Use the regular Update path and a silent listener. Never seek, skip or change timeScale.
        IEnumerator CheckPlayback(string keys)
        {
            var selected = new HashSet<string>(keys.Split(','), StringComparer.Ordinal);
            var shots = (Arg("--shots") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(t => double.Parse(t, CultureInfo.InvariantCulture)).ToArray();
            foreach (var item in library.Scenes)
            {
                if (keys != "all" && !selected.Remove(item.Key)) continue;
                if (current.Info != item) Request(item);
                while (pending != null) yield return null;
                Expect(current.Info == item, "playback load " + item.Key);
                if (current.Info != item) continue;
                if (Arg("--mirror") == "yes")
                {
                    var view = current.View;
                    view.Set(view.Position, view.Scale, view.Angle, true);
                    view.Apply(lens);
                }
                yield return PlayThrough(shots);
                if (Arg("--cue-spacing") == "yes")
                {
                    if (item.Key is "Home/10060" or "Home/16020") CheckMixerOrder();
                    else if (item.Key is "Home/26012" or "Home/26013")
                        yield return CheckCueSpacing(item.Key == "Home/26013");
                    else Expect(false, "unexpected cue test scene " + item.Key);
                }
            }
            if (keys != "all") Expect(selected.Count == 0, "unknown playback scenes " + string.Join(",", selected));
        }

        IEnumerator PlayThrough(double[] shots)
        {
            var actor = current.Actor;
            string key = current.Info.Key;
            double clock = Time.realtimeSinceStartupAsDouble, start = actor.Elapsed, last = start;
            int firstFrame = Time.frameCount, sampleFrame = -1, shot = 0;
            double controls = -1, input = -1, idle = -1;
            int observed = 0;
            void ObserveSounds()
            {
                while (observed < current.Audio.Effects.Fired)
                {
                    var sound = actor.SoundClips[observed++];
                    double at = sound.start;
                    if (key is "Home/10000" or "Home/10062" or "Home/26009" or "Home/10106" or "Home/10129" or "Home/10141" or "Home/20049")
                    {
                        var data = ((TimeLineAudioController)sound.asset).AudioData;
                        if (data.AudioClips?.Length == 1)
                        {
                            var clip = data.AudioClips[0];
                            var source = current.Audio.GetComponents<AudioSource>().FirstOrDefault(a => a.clip == clip);
                            Expect(source && source.outputAudioMixerGroup && source.outputAudioMixerGroup.audioMixer.name == "TimelineEffects" &&
                                Mathf.Approximately(source.pitch, 1) &&
                                Mathf.Approximately(source.volume, deck.Levels.Effects), "timeline sound " + key + " " + clip.name);
                            if (source)
                                Debug.Log(FormattableString.Invariant($"PROBE_FX_SOURCE {key} at={at:F6} clip={clip.name} pitch={data.Pitch:F3} actual={source.pitch:F3} volume={data.Volume:F3} gain={source.volume:F3} length={clip.length:F6}"));
                        }
                    }
                    if (at <= actor.OpeningEnd) continue;
                    Debug.Log(FormattableString.Invariant($"PROBE_LATE_FX {key} scheduled={at:F6} observed={actor.Elapsed:F6} opening={actor.OpeningEnd:F6}"));
                    Expect(!actor.Opening && actor.Elapsed >= at, "late effect after handoff " + key);
                }
            }
            bool compareGrading = Arg("--compare-grading") == "yes" && surface;
            bool compareExposure = Arg("--compare-exposure") == "yes" && surface;
            bool openingOnly = Arg("--first-steps") == "yes";
            bool hidden = Arg("--hide-ui") == "yes";
            int sampled = 0, controlsShown = 0, panelsShown = 0;
            if (hidden) deck.Visible = false;
            void ObserveInterface()
            {
                if (!hidden || Time.frameCount == firstFrame) return;
                sampled++;
                if (deck.Visible || deck.Reveal.yMax > 0) controlsShown++;
                if (deck.Popup || deck.Expanded || deck.AssetOverlay || deck.GuidePage != 0 ||
                    LoadingVisible || skipPrompt || editing || problem != null) panelsShown++;
            }
            if (openingOnly && current.Audio.Track != null)
            {
                var audio = current.Audio;
                Debug.Log($"PROBE_INITIAL_MUSIC {key} id={audio.Track.Id} loading={audio.ChoosingSong} playing={audio.PlayingMusic}");
                Expect(start == 0 && !audio.ChoosingSong && audio.PlayingMusic, "music at activation " + key);
            }
            current.Audio.EnableSound(true);
            if (openingOnly) SetWallpaperMode(true);
            else
            {
                ReportSoundCues();
                ReportVoiceCues();
                ReportZones();
            }
            var endOfFrame = new WaitForEndOfFrame();
            var writes = new Queue<Task>();
            while (Time.realtimeSinceStartupAsDouble - clock < actor.Duration + 30)
            {
                // Sample the director and the rendered pixels on the same frame.
                yield return endOfFrame;
                double now = actor.Elapsed;
                if (Time.frameCount == firstFrame + 1)
                {
                    Debug.Log(FormattableString.Invariant($"PROBE_FIRST_STEP {key} at={now:F7} dt={Time.deltaTime:F7} unscaled={Time.unscaledDeltaTime:F7} limit={Time.maximumDeltaTime:F7}"));
                    Expect(start == 0 && now > 0 && now <= Time.fixedDeltaTime + .000001 &&
                        Time.maximumDeltaTime == Time.fixedDeltaTime, "first loading step " + key);
                }
                if (Time.frameCount == firstFrame + 2)
                {
                    Debug.Log(FormattableString.Invariant($"PROBE_SECOND_STEP {key} at={now:F7} dt={Time.deltaTime:F7} unscaled={Time.unscaledDeltaTime:F7} limit={Time.maximumDeltaTime:F7}"));
                    Expect(now > last && now - last <= Time.fixedDeltaTime + .000001 &&
                        Time.maximumDeltaTime > Time.fixedDeltaTime, "first render step and restored timestep " + key);
                }
                if (Time.timeScale != 1 || now < last)
                {
                    Expect(false, "discontinuous playback " + key);
                    break;
                }
                last = now;
                ObserveSounds();
                if (openingOnly)
                {
                    var effects = current.Audio.Effects;
                    int due = actor.SoundClips.Count(clip => clip.start <= now);
                    Expect(effects.Fired == due && effects.Routed == due, "opening audio " + key);
                    if (now >= .36)
                    {
                        Debug.Log(FormattableString.Invariant($"PROBE_OPENING_AUDIO {key} at={now:F7} cues={due}"));
                        yield break;
                    }
                    continue;
                }
                ObserveInterface();
                if (controls < 0 && !HideControls && (hidden || deck.Visible)) controls = now;
                if (idle < 0 && !actor.Opening) idle = now;
                if (input < 0 && !actor.Opening && !actor.InteractionBlocked && !skipPrompt && pending == null)
                    input = now;
                if (idle >= 0 && sampleFrame < 0 && now >= 1.05) sampleFrame = Time.frameCount + 2;
                if (sampleFrame >= 0 && Time.frameCount >= sampleFrame)
                {
                    ReportIdleLayers();
                    CaptureFrame("sample", false, true);
                    sampleFrame = int.MaxValue;
                }
                while (shot < shots.Length && now >= shots[shot])
                {
                    string label = key.Replace('/', '-') + "-" + shots[shot++].ToString(CultureInfo.InvariantCulture);
                    CaptureFrame(label, true, false, writes);
                    ReportUnboundControls(label);
                    if (compareGrading || compareExposure) CompareRendering(label, compareGrading, compareExposure);
                    Debug.Log(FormattableString.Invariant($"PROBE_SHOT {label} time={actor.Elapsed:F6}"));
                }
                if (now >= actor.Duration - .0001 && sampleFrame == int.MaxValue) break;
            }
            // Allow late audio updates on the last director frame before taking the final reading.
            yield return null;
            ObserveInterface();
            yield return null;
            ObserveInterface();
            ObserveSounds();
            double real = Time.realtimeSinceStartupAsDouble - clock;
            int frames = Time.frameCount - firstFrame, fired = current.Audio.Effects.Fired;
            if (hidden)
            {
                Debug.Log($"PROBE_HIDDEN {key} frames={sampled} visible={controlsShown} overlays={panelsShown}");
                Expect(sampled == frames && controlsShown == 0 && panelsShown == 0, "hidden controls throughout " + key);
            }
            Debug.Log(FormattableString.Invariant($"PROBE_PLAYBACK {key} start={start:F6} controls={controls:F6} input={input:F6} idle={idle:F6} end={actor.Elapsed:F6} duration={actor.Duration:F6} opening={actor.OpeningEnd:F6} real={real:F6} frames={frames} cues={fired}/{actor.SoundClips.Count}"));
            Expect(controls >= 0 && input >= 0 && idle >= 0 && actor.Elapsed >= actor.Duration - .0001,
                "playback did not reach end " + key);
            Expect(fired == actor.SoundClips.Count, "unfired timeline audio " + key);
            while (writes.Count > 0) writes.Dequeue().GetAwaiter().GetResult();
            Expect(shot == shots.Length, "unreached shot " + key);
            yield return Capture("final", false);
        }

        void ReportUnboundControls(string label)
        {
            var director = current.Placement.GetComponentInChildren<PlayableDirector>(true);
            if (director.playableAsset is not TimelineAsset timeline) return;
            foreach (var track in timeline.GetOutputTracks().OfType<ControlTrack>())
            {
                if (track.mutedInHierarchy) continue;
                foreach (var clip in track.GetClips())
                {
                    if (clip.asset is not ControlPlayableAsset control || control.prefabGameObject ||
                        control.sourceGameObject.Resolve(director)) continue;
                    var matches = current.Placement.GetComponentsInChildren<Transform>(true)
                        .Where(t => t.name == clip.displayName).ToArray();
                    bool active = matches.Length == 1 && matches[0].gameObject.activeInHierarchy;
                    int count = matches.Length == 1 ? matches[0].GetComponentsInChildren<ParticleSystem>(true).Sum(p => p.particleCount) : -1;
                    Debug.Log(FormattableString.Invariant($"PROBE_UNBOUND {label} clip={clip.displayName} time={director.time:F4} inside={director.time >= clip.start && director.time < clip.end} matches={matches.Length} active={active} particles={count}"));
                }
            }
        }

        void CompareRendering(string label, bool compareGrading, bool compareExposure)
        {
            byte[] Render(string suffix)
            {
                lens.Render();
                var frame = ReadFrame();
                try
                {
                    var png = frame.EncodeToPNG();
                    if (suffix != null) System.IO.File.WriteAllBytes(System.IO.Path.Combine(check, label + suffix + ".png"), png);
                    return png;
                }
                finally { Destroy(frame); }
            }

            if (compareGrading)
            {
                var grade = current.Actor.Grading;
                bool initial = grade.active;
                var baseline = Render(initial ? "-grade-on" : "-grade-off");
                try
                {
                    grade.active = !initial;
                    Render(initial ? "-grade-off" : "-grade-on");
                }
                finally { grade.active = initial; }
                bool stable = baseline.SequenceEqual(Render(null));
                Debug.Log($"PROBE_GRADING {label} initial={initial} stable={stable}");
                Expect(stable, "grading control changed " + label);
            }
            if (!compareExposure) return;
            foreach (var volume in current.Placement.GetComponentsInChildren<Volume>())
            {
                if (volume.enabled && volume.name == "PPV_L" && volume.profile.TryGet<LensDistortion>(out var distortion))
                {
                    bool initial = distortion.active;
                    var before = Render(initial ? "-lens-on" : "-lens-off");
                    try
                    {
                        distortion.active = !initial;
                        Render(initial ? "-lens-off" : "-lens-on");
                    }
                    finally { distortion.active = initial; }
                    bool restored = before.SequenceEqual(Render(null));
                    Debug.Log(FormattableString.Invariant($"PROBE_LENS {label} weight={volume.weight:F6} intensity={distortion.intensity.value:F3} initial={initial} stable={restored}"));
                    Expect(restored, "lens control changed " + label);
                }
                if (!volume.enabled || volume.name != "PPV_C" ||
                    !volume.profile.TryGet<ColorAdjustments>(out var settings)) continue;
                var param = settings.postExposure;
                float exposure = param.value;
                bool active = settings.active;
                var baseline = Render("-base");
                try
                {
                    settings.active = true;
                    Render("-raw");
                    param.value = 0;
                    Render("-zero");
                    settings.active = false;
                    Render("-off");
                    var depthVolume = current.Placement.GetComponentsInChildren<Volume>()
                        .FirstOrDefault(v => v.name == "PPV_D" && v.enabled && v.sharedProfile);
                    if (depthVolume && depthVolume.profile.TryGet<DepthOfField>(out var depth))
                    {
                        bool applied = depth.active;
                        try
                        {
                            depth.active = true;
                            Render("-depth");
                            depth.active = false;
                            Render("-no-depth");
                        }
                        finally { depth.active = applied; }
                        Debug.Log(FormattableString.Invariant($"PROBE_DEPTH {label} weight={depthVolume.weight:F6}"));
                    }
                }
                finally
                {
                    param.value = exposure;
                    settings.active = active;
                }
                bool stable = baseline.SequenceEqual(Render(null));
                Debug.Log(FormattableString.Invariant($"PROBE_EXPOSURE {label} time={current.Actor.Elapsed:F6} weight={volume.weight:F6} exposure={exposure:F3} active={active} stable={stable}"));
                Expect(stable, "exposure control changed " + label);
            }
        }
    }
}
#endif
