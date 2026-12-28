// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System.Collections;
using System.Linq;
using UnityEngine;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        // Force a single selection at a time. CheckRandomLayers and CheckBlink exercise real timers.
        IEnumerator CheckVariations()
        {
            var actor = current.Actor;
            var actors = current.Placement.GetComponentsInChildren<SpineCharacter>(true);
            var clips = actors.SelectMany(a => a.idleBaseRandomClipPool ?? System.Array.Empty<SpineClip>())
                .Where(c => c).Distinct().ToArray();
            Expect(actor.VariationCount == clips.Length, "all random clips resolved " + current.Info.Key);
            if (clips.Length == 0) yield break;
            var rigs = current.Placement.GetComponentsInChildren<Spine.Unity.SkeletonAnimation>(true);
            foreach (var clip in clips)
            {
                Replay();
                actor.Skip();
                var rig = rigs.Single(r => r.skeletonDataAsset == clip.SkeletonDataAsset);
                var state = rig.AnimationState;
                var before = state.GetCurrent(clip.Track);
                bool permanent = before?.Animation.Name == clip.ClipName;
                var pointer = current.Pointer;
                var body = pointer.Bodies.FirstOrDefault(b => b.gameObject.activeInHierarchy);
                if (!permanent && body)
                {
                    var point = body.transform.TransformPoint(body.center);
                    pointer.Begin(point);
                    Expect(pointer.End(true), "body accepts a tap before " + clip.ClipName);
                    pointer.Begin(point);
                }
                // Exercise an optional second pass even when the clip itself is not a standing loop.
                int minimum = clip.AddRandomLoopMin;
                int drawMin = clip.Loop ? minimum : clip.AddRandomLoopMax;
                if (!permanent)
                {
                    try
                    {
                        clip.AddRandomLoopMin = drawMin;
                        actor.Play(clip, true, true);
                    }
                    finally { clip.AddRandomLoopMin = minimum; }
                }
                var entry = state.GetCurrent(clip.Track);
                string key = $"{current.Info.Key} clip={clip.ClipName} track={clip.Track}";
                if (entry?.Animation.Name != clip.ClipName)
                {
                    Expect(false, "random clip did not start " + key);
                    continue;
                }
                int loops = 0;
                bool empty = entry.AnimationEnd == 0;
                if (permanent) Expect(entry.Loop && entry.Next == null, "permanent layer " + key);
                else if (empty)
                {
                    Expect(current.Info.Key == "Home/20061" && clip.ClipName == "Idle_01_R" && clip.Track == 4 &&
                        entry.Animation.Timelines.Count == 0 && !entry.Loop && entry.Next != null,
                        "empty random track " + key);
                }
                else
                {
                    float span = entry.Next?.Delay ?? 0;
                    loops = Mathf.RoundToInt(span / entry.AnimationEnd);
                    int min = 1 + drawMin;
                    int max = 1 + clip.AddRandomLoopMax;
                    Expect(loops >= min && loops <= max && Mathf.Abs(span - loops * entry.AnimationEnd) < .001f &&
                        entry.Loop == (loops > 1), "random lifetime " + key);
                }
                bool blocked = actor.InteractionBlocked;
                Expect(blocked == (!permanent && clip.BlockInteractionOnPlay), "random input lock " + key);
                if (!permanent && body)
                {
                    bool tap = pointer.End(true);
                    Expect(tap != blocked, "pending tap respects lock " + key);
                    Debug.Log($"PROBE_PENDING_TAP {key} blocked={blocked} tap={tap}");
                }
                Talk();
                bool playing = state.GetCurrent(clip.Track)?.Animation.Name == clip.ClipName;
                Expect(playing == (permanent || blocked || actor.LineCount == 0), "random interruption " + key);
                if (empty)
                {
                    for (int tick = 0; tick < 3; tick++) yield return null;
                    Expect(state.GetCurrent(clip.Track)?.Animation.Name != clip.ClipName && !actor.InteractionBlocked,
                        "empty random track releases input " + key);
                    Debug.Log($"PROBE_EMPTY_VARIATION {key} blocked={actor.InteractionBlocked}");
                }
                Debug.Log($"PROBE_VARIATION {key} loops={loops} blocked={blocked} kept={playing} lines={actor.LineCount}");
            }
        }

        IEnumerator CheckPendingPress()
        {
            var actor = current.Actor;
            var pointer = current.Pointer;
            var hair = pointer.Zones.Single(b => b.name == "HairPatIK");
            var ik = hair.GetComponent<SpineDragIK>();
            var joint = ik.Bone.GetComponent<Spine.Unity.SkeletonUtilityBone>();
            var mode = joint.mode;
            var state = ik.SpineController.SkeletonAnimation.AnimationState;
            int starts = 0;
            void CountDrag() => starts++;
            pointer.DragStarted += CountDrag;
            // Keep the real scheduler and lock path, with a short, known first draw for this test.
            var clip = current.Placement.GetComponentsInChildren<SpineCharacter>(true)
                .SelectMany(a => a.idleBaseRandomClipPool ?? System.Array.Empty<SpineClip>())
                .Single(c => c && c.ClipName == "Idle_01_R");
            float min = clip.RandomDelayMin, max = clip.RandomDelayMax;
            Expect(clip.IntroDelayDuration == 3 && min == 50 && max == 90, "original pending press timing");
            const float draw = 1;
            try
            {
                clip.RandomDelayMin = clip.RandomDelayMax = draw;
                Replay();
                actor.Skip();
            }
            finally
            {
                clip.RandomDelayMin = min;
                clip.RandomDelayMax = max;
            }
            double since = Time.timeAsDouble;
            double expected = clip.IntroDelayDuration + draw;
            while (Time.timeAsDouble - since < expected - .06) yield return null;
            Expect(!actor.InteractionBlocked && state.GetCurrent(5) == null, "first idle includes the random interval");
            var point = lens.WorldToScreenPoint(hair.transform.TransformPoint(hair.center));
            HandlePress(point, true, true, false);
            double down = Time.timeAsDouble;
            Expect(pointer.Target == ik && !pointer.Dragging && !actor.InteractionBlocked, "press before random idle");
            while (!actor.InteractionBlocked && Time.timeAsDouble - since < expected + .3)
            {
                yield return null;
                HandlePress(point, true, false, false);
            }
            double locked = Time.timeAsDouble;
            Expect(actor.InteractionBlocked && state.GetCurrent(5)?.Animation.Name == "Idle_01_R" &&
                locked - since >= expected - .001 && locked - down < ik.TriggerDelay, "random lock during the hold delay");
            yield return new WaitForSeconds(ik.TriggerDelay + .05f);
            HandlePress(point, true, false, false);
            Debug.Log($"PROBE_PRESS_LOCK down={down - since:F4} lock={locked - since:F4} delay={ik.TriggerDelay:F3} blocked={actor.InteractionBlocked} dragging={pointer.Dragging} starts={starts} track={state.GetCurrent(ik.IngClip.Track)?.Animation.Name}");
            Expect(actor.InteractionBlocked && !pointer.Target && !pointer.Dragging && starts == 0 &&
                joint.mode == mode && state.GetCurrent(ik.IngClip.Track) == null, "lock cancels pending drag");
            yield return Capture("press-locked");
            while (actor.InteractionBlocked && Time.timeAsDouble - locked < 20) yield return null;
            HandlePress(point, true, false, false);
            Expect(!actor.InteractionBlocked && !pointer.Dragging && starts == 0 && !pointer.End(true), "no deferred click or drag");
            pointer.End(false);
            point = lens.WorldToScreenPoint(hair.transform.TransformPoint(hair.center));
            HandlePress(point, true, true, false);
            yield return new WaitForSeconds(ik.TriggerDelay + .05f);
            HandlePress(point, true, false, false);
            Expect(pointer.Dragging && starts == 1, "new press after random lock");
            HandlePress(point, true, false, true);
            pointer.DragStarted -= CountDrag;
            Debug.Log($"PROBE_PRESS_RETRY elapsed={Time.timeAsDouble - locked:F4} starts={starts} released={!pointer.Dragging}");
            Replay();
            actor.Skip();
        }

        IEnumerator CheckRandomLayers()
        {
            var actor = current.Actor;
            var state = actor.Lead.AnimationState;
            var pool = current.Placement.GetComponentInChildren<SpineCharacter>().idleBaseRandomClipPool;
            var primary = pool.Single(c => c.ClipName == "Ear_L_01_R");
            var companion = pool.Single(c => c.ClipName == "Ear_L_02_R");
            Expect(primary.SyncPlayClipObjects.Contains(companion) && !primary.Loop && !companion.Loop &&
                primary.Track == 4 && companion.Track == 6, "10139 synchronized random clip settings");

            double start = Time.timeAsDouble;
            while (state.GetCurrent(4)?.Animation.Name != primary.ClipName && Time.timeAsDouble - start < 61)
                yield return null;
            var first = state.GetCurrent(4);
            var second = state.GetCurrent(6);
            double wait = Time.timeAsDouble - start;
            if (first?.Animation.Name != primary.ClipName || second?.Animation.Name != companion.ClipName)
            {
                Expect(false, "10139 active companion on random trigger");
                yield break;
            }
            Debug.Log($"PROBE_EARS wait={wait:F3} durations={first.AnimationEnd:F4}/{second.AnimationEnd:F4} loop={first.Loop}/{second.Loop} time={first.TrackTime:F4}/{second.TrackTime:F4}");
            Expect(wait >= 49.9 && wait <= 60.1 && !first.Loop && !second.Loop, "finite pair within configured interval");
            // The companion is also independently scheduled and may already be in progress.
            Pause();
            yield return new WaitForEndOfFrame();
            float t4 = first.TrackTime, t6 = second.TrackTime;
            float duration = Mathf.Max(first.AnimationEnd, second.AnimationEnd);
            yield return Capture("ears-paused");
            yield return new WaitForSecondsRealtime(.2f);
            Expect(t4 == first.TrackTime && t6 == second.TrackTime, "pause both random tracks");
            Pause();
            yield return new WaitForSeconds(duration + .25f);
            Debug.Log($"PROBE_EARS_END primary={state.GetCurrent(4)?.Animation.Name} companion={state.GetCurrent(6)?.Animation.Name} time={state.GetCurrent(6)?.TrackTime:F4}");
            Expect(state.GetCurrent(4) == null && state.GetCurrent(6) == null &&
                state.GetCurrent(0)?.Animation.Name == "Idle_01", "release both ears after a single pass");
            yield return Capture("ears-released");

            Replay();
            yield return null;
            actor.Skip();
            actor.Play(companion, true, true);
            yield return new WaitForSeconds(.3f);
            var active = state.GetCurrent(6);
            var end = active?.Next;
            float played = active?.TrackTime ?? 0;
            actor.Play(primary, true, true);
            Expect(active != null && end != null && played > .25f && active == state.GetCurrent(6) &&
                active.TrackTime == played && active.Next == end && end.Next == null,
                "preserve a running companion and its planned end");
            yield return new WaitForSeconds(.85f);
            Expect(state.GetCurrent(4) == null && state.GetCurrent(6) == active && active.TrackTime > played,
                "shorter primary ends first");
            yield return new WaitForSeconds(.5f);
            Expect(state.GetCurrent(6) == null, "companion releases on original schedule");
            Debug.Log($"PROBE_EARS_OVERLAP lead={played:F4} released={state.GetCurrent(6) == null}");

            actor.Play(primary, true, true);
            yield return new WaitForSeconds(.08f);
            var restarted = state.GetCurrent(6);
            Expect(state.GetCurrent(4)?.Animation.Name == primary.ClipName && restarted?.Animation.Name == companion.ClipName &&
                restarted.TrackTime > 0 && Mathf.Abs(restarted.TrackTime - state.GetCurrent(4).TrackTime) < .001f,
                "both layers can start again in sync");
            Debug.Log($"PROBE_EARS_SYNC t4={state.GetCurrent(4)?.TrackTime:F4} t6={restarted?.TrackTime:F4}");
            Talk();
            yield return new WaitForSeconds(.25f);
            Expect(state.GetCurrent(4) == null && state.GetCurrent(6) == null &&
                state.GetCurrent(1)?.Animation.Name.StartsWith("Talk_") == true, "talk interrupts both ears");
            yield return Capture("ears-interrupted");
            Replay();
            yield return null;
            Expect(actor.Opening && state.GetCurrent(4) == null && state.GetCurrent(6) == null,
                "replay clears random companions");
            actor.Skip();
        }

        IEnumerator CheckIdleLight()
        {
            var actor = current.Actor;
            var state = actor.Lead.AnimationState;
            var light = state.GetCurrent(4);
            var sweat = state.GetCurrent(6);
            Expect(light?.Animation.Name == "Idle_Light_01_R" && light.Loop &&
                sweat?.Animation.Name == "Sweat_01_R" && sweat.Loop, "permanent idle companions");
            if (light == null || sweat == null) yield break;
            float lightWait = light.Delay, sweatWait = sweat.Delay;
            Expect(lightWait >= 40 && lightWait <= 45 && sweatWait >= 25 && sweatWait <= 30,
                "idle layer lead-in and first interval after skip");
            Pause();
            yield return new WaitForSecondsRealtime(.25f);
            Expect(light.Delay == lightWait && sweat.Delay == sweatWait, "paused idle delays");
            Pause();
            yield return new WaitForSeconds(10.5f);
            Talk();
            yield return new WaitForSeconds(.25f);
            Expect(state.GetCurrent(4) == light && light.TrackTime == 0 && light.Delay > 0 && light.Delay < lightWait &&
                state.GetCurrent(6) == sweat && sweat.TrackTime == 0 && sweat.Delay > 0 && sweat.Delay < sweatWait &&
                state.GetCurrent(7)?.Animation.Name == "Talk_01_M" && state.GetCurrent(8)?.Animation.Name == "Talk_01_A",
                "idle light and sweat survive random timer and talk");
            Debug.Log($"PROBE_IDLE_LIGHT light={light?.TrackTime:F3} sweat={sweat?.TrackTime:F3} speech={state.GetCurrent(7)?.Animation.Name}");
            yield return Capture("light-talk");
            double deadline = Time.timeAsDouble + 37;
            while (light.TrackTime < light.AnimationEnd && Time.timeAsDouble < deadline) yield return null;
            Debug.Log($"PROBE_IDLE_INTERVAL first={lightWait:F4}/{sweatWait:F4} next={light.Delay:F4} light={light.TrackTime:F4} sweat={sweat.TrackTime:F4}");
            Expect(state.GetCurrent(4) == light && light.TrackTime >= light.AnimationEnd &&
                light.Delay >= 30 && light.Delay <= 35 && sweat.TrackTime >= sweat.AnimationEnd,
                "idle companions play and wait again without another lead-in");
            Replay();
            yield return null;
            actor.Skip();
        }
    }
}
#endif
