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
        void ReportZones()
        {
            var pointer = current.Pointer;
            string Zone(BoxCollider box, string type, SpineCharacter actor) =>
                System.FormattableString.Invariant($"TOUCH_ZONE {current.Info.Key} type={type} name={box.name} actor={actor?.name} width={box.size.x:F3} height={box.size.y:F3}");
            foreach (var body in pointer.Bodies)
                Debug.Log(Zone(body, nameof(SpineCharacterBodyTouch), body.GetComponent<SpineCharacterBodyTouch>().SpineCharacter));
            foreach (var box in pointer.Zones)
            {
                var ik = box.GetComponent<SpineDragIK>();
                Debug.Log(Zone(box, nameof(SpineDragIK), ik.SpineController) + System.FormattableString.Invariant(
                    $" delay={ik.TriggerDelay:F4} drag={ik.FollowDragSpeed01:F4} release={ik.FollowReleaseSpeed01:F4} start={ik.IngClip?.ClipName} end={ik.EndClip?.ClipName}"));
            }
        }

        IEnumerator CheckEmptyBodyTap(float x, float y)
        {
            string key = current.Info.Key;
            Expect(current.Pointer.Bodies.Length == 0 && !paused && !current.Actor.Opening &&
                !current.Actor.InteractionBlocked, "ready for tap without body " + key);
            int prior = lastUserTalkFrame;
            var point = new Vector3(x * lens.pixelWidth, y * lens.pixelHeight, 0);
            HandlePress(point, true, true, false);
            yield return null;
            bool tap = HandlePress(point, true, false, true);
            Debug.Log($"PROBE_NO_BODY {key} x={point.x:F1} y={point.y:F1} enabled={current.Pointer.TapsEnabled} tap={tap}");
            Expect(!tap && lastUserTalkFrame == prior, "tap without body " + key);
            yield return null;
        }

        IEnumerator CheckAllZones(bool throughControls = false)
        {
            var pointer = current.Pointer;
            string key = current.Info.Key;
            bool Visible(Vector3 p) => p.x >= 0 && p.x < lens.pixelWidth && p.y >= 0 && p.y < lens.pixelHeight;
            Vector3 World(Vector3 p) => lens.ScreenToWorldPoint(new Vector3(p.x, p.y, -lens.transform.position.z));
            IEnumerator WaitForInput()
            {
                float start = Time.time;
                while (current.Actor.InteractionBlocked && Time.time - start < 30) yield return null;
                Debug.Log($"PROBE_INPUT_WAIT {key} seconds={Time.time - start:F4}");
                Expect(!current.Actor.InteractionBlocked, "interaction remains blocked " + key);
            }
            Vector3 Project(BoxCollider box, float x, float y) => lens.WorldToScreenPoint(box.transform.TransformPoint(
                box.center + new Vector3(box.size.x * x, box.size.y * y, 0)));
            // The center can be outside the viewport or covered by a smaller zone.
            Vector3 HitPoint(BoxCollider box, bool drag)
            {
                var offsets = new[] { 0f, -.25f, .25f, -.45f, .45f };
                foreach (float y in offsets)
                foreach (float x in offsets)
                {
                    var p = Project(box, x, y);
                    p = new Vector3(Mathf.Round(p.x), Mathf.Round(p.y), 0);
                    if (!Visible(p) || throughControls && !PointerFree(p)) continue;
                    var world = World(p);
                    if (!Pointer.Contains(box, world)) continue;
                    var zone = pointer.DragZone(world);
                    if (drag ? zone == box : !zone || zone.GetComponent<SpineDragIK>().TriggerDelay > 0) return p;
                }
                Expect(false, "no visible target " + key + " " + box.name);
                return Project(box, 0, 0);
            }
            foreach (var box in pointer.Zones)
            {
                if (current.Actor.InteractionBlocked) yield return WaitForInput();
                var ik = box.GetComponent<SpineDragIK>();
                var state = ik.SpineController.SkeletonAnimation.AnimationState;
                var joint = ik.Bone.GetComponent<Spine.Unity.SkeletonUtilityBone>();
                var mode = joint.mode;
                string label = key + " " + box.name;
                bool interrupt = !throughControls && key is "Home/10088" or "Home/10124" or "Home/10142" or "Home/10148"
                    or "Home/16020" or "Home/20056" or "Home/20057";
                bool delayedVoice = key is "Home/20056" or "Home/20057";
                int cues = current.Audio.SpeechCues;
                bool Talking() => state.Tracks.Items.Take(state.Tracks.Count).Any(t =>
                    t != null && t.Animation.Name.StartsWith("Talk_", System.StringComparison.Ordinal));
                if (interrupt)
                {
                    Replay();
                    current.Actor.Skip();
                    yield return null;
                    UserTalk();
                    yield return new WaitForSeconds(1);
                    Expect(Talking() && (!delayedVoice || current.Audio.SpeechCues == cues + 1), "first line before drag " + label);
                }
                var point = HitPoint(box, true);
                if (interrupt)
                {
                    HandlePress(point, true, true, false);
                    yield return new WaitForSeconds(ik.TriggerDelay + .03f);
                    HandlePress(point, true, false, true);
                    Expect(Talking() && !pointer.Target && !pointer.Dragging && lastUserTalkFrame != Time.frameCount,
                        "active dialogue keeps the touch lock " + label);
                    // Exercise the underlying track replacement separately from the window input guard.
                    pointer.Begin(World(point));
                    pointer.Move(World(point));
                }
                double began = Time.timeAsDouble;
                if (!interrupt) HandlePress(point, !throughControls || PointerFree(point), true, false);
                Expect(Visible(point) && pointer.Target == ik && pointer.Dragging == (ik.TriggerDelay == 0), "initial hit " + label);
                while (!pointer.Dragging && pointer.Target == ik && Time.timeAsDouble - began < ik.TriggerDelay + .5f)
                {
                    yield return null;
                    HandlePress(point, true, false, false);
                }
                double delay = Time.timeAsDouble - began;
                string entered = state.GetCurrent(ik.IngClip.Track)?.Animation.Name;
                Expect(pointer.Dragging && delay >= ik.TriggerDelay && entered == ik.IngClip.ClipName,
                    "hold " + label);
                if (key == "Home/10148" || (key == "Home/10002" && box.name == "EyeIK"))
                {
                    var entry = state.GetCurrent(ik.IngClip.Track);
                    // Move off the gaze limits so clamping cannot hide a missing center offset.
                    if (ik.BoneCenterOffset != Vector3.zero)
                    {
                        point = lens.WorldToScreenPoint(ik.Bone.parent.TransformPoint(-ik.BoneCenterOffset));
                        HandlePress(point, true, false, false);
                    }
                    var local = ik.Bone.parent.InverseTransformPoint(World(point)) + ik.BoneCenterOffset;
                    var destination = Vector3.Max(ik.MinLocalPos, Vector3.Min(ik.MaxLocalPos, local));
                    double until = Time.timeAsDouble + 1.6;
                    while (Time.timeAsDouble < until)
                    {
                        yield return null;
                        HandlePress(point, true, false, false);
                    }
                    Expect(Vector2.Distance(ik.Bone.localPosition, destination) < .005f, "stationary drag target " + label);
                    if (key == "Home/10148" && (box.name is "EyeIK" or "Touch_IK"))
                        Expect(pointer.Dragging && entry != null && entry.IsComplete && !entry.Loop &&
                            state.GetCurrent(ik.IngClip.Track) == entry, "hold final pose until release " + label);
                }
                if (throughControls)
                {
                    Debug.Log($"PROBE_LOBBY_TOUCH visible={deck.Visible} zone={box.name} held={pointer.Dragging} at={point}");
                    yield return Capture((deck.Visible ? "visible-" : "hidden-") + System.Array.IndexOf(pointer.Zones,box));
                }
                bool leftover = interrupt && Talking();
                var away = Project(box, 3, 3);
                for (int frame = 0; frame < 3; frame++)
                {
                    yield return null;
                    HandlePress(away, false, false, false);
                }
                var moved = ik.Bone.localPosition;
                bool finite = !float.IsInfinity(moved.sqrMagnitude) && !float.IsNaN(moved.sqrMagnitude);
                bool bounded = moved.x >= ik.MinLocalPos.x - .001f && moved.x <= ik.MaxLocalPos.x + .001f &&
                    moved.y >= ik.MinLocalPos.y - .001f && moved.y <= ik.MaxLocalPos.y + .001f;
                Expect(finite && pointer.Dragging && bounded, "drag outside " + label);
                HandlePress(away, false, false, true);
                string release = state.GetCurrent(ik.EndClip.Track)?.Animation.Name;
                Expect(!pointer.Dragging && release == ik.EndClip.ClipName, "release " + label);
                float limit = Time.time + 6;
                while (pointer.Target && Time.time < limit)
                {
                    yield return null;
                    HandlePress(away, false, false, false);
                }
                float distance = Vector3.Distance(ik.Bone.localPosition, ik.OrigLocalPos);
                bool restored = !pointer.Target && joint.mode == mode && distance < .001f;
                Debug.Log(System.FormattableString.Invariant($"PROBE_GESTURE {key} type=SpineDragIK name={box.name} visible={Visible(point)} delay={delay:F5} start={entered} end={release} moved={Vector3.Distance(moved, ik.OrigLocalPos):F7} remaining={distance:F7} restored={restored}"));
                Expect(restored, "restore " + label);
                if (!restored) pointer.Reset();
                if (interrupt)
                {
                    // Wait past the second voice key of the interrupted first line.
                    if (delayedVoice) yield return new WaitForSeconds(key == "Home/20056" ? 4 : 2.4f);
                    int fired = current.Audio.SpeechCues - cues;
                    Debug.Log($"PROBE_DRAG_TALK {key} zone={box.name} leftover={leftover} cues={fired} idle={state.GetCurrent(0)?.Animation.Name}");
                    Expect(!leftover && !Talking() && (!delayedVoice || fired == 1) && state.GetCurrent(0) != null,
                        "drag ends only the old dialogue " + label);
                }
            }
            if (pointer.Bodies.Length == 0)
            {
                if (current.Actor.InteractionBlocked) yield return WaitForInput();
                yield return CheckEmptyBodyTap(.5f, .45f);
            }
            foreach (var body in pointer.Bodies)
            {
                if (current.Actor.InteractionBlocked) yield return WaitForInput();
                var point = HitPoint(body, false);
                HandlePress(point, !throughControls || PointerFree(point), true, false);
                yield return null;
                int before = current.Audio.SpeechCues;
                bool tap = HandlePress(point, true, false, true);
                bool talked = lastUserTalkFrame == Time.frameCount;
                Expect(tap && Visible(point), "body hit " + key + " " + body.name);
                Expect(talked == (current.Actor.LineCount > 0), "body dialogue dispatch " + key);
                if (current.Actor.LineCount == 0)
                {
                    yield return null;
                    int fired = current.Audio.SpeechCues - before;
                    Expect(!current.Actor.DialogueActive && !current.Audio.Speaking && fired == 0 &&
                        current.Audio.Caption == null, "unexpected dialogue after silent tap " + key);
                    Debug.Log($"PROBE_BODY_SILENT {key} tap={tap} talk={talked} cues={fired}");
                }
                Debug.Log($"PROBE_GESTURE {key} type=SpineCharacterBodyTouch name={body.name} visible={Visible(point)} tap={tap}");
            }
        }

        // Prime a real track before measuring the next line. An empty track has no source pose.
        IEnumerator CheckTalkMix()
        {
            var actor = current.Actor;
            if (actor.LineCount == 0) yield break;
            var state = actor.Lead.AnimationState;
            var clips = current.Placement.GetComponentsInChildren<SpineCharacter>(true)
                .SelectMany(a => a.spineClipPool ?? System.Array.Empty<SpineClip>())
                .Where(c => c && c.SkeletonDataAsset == actor.Lead.skeletonDataAsset)
                .SelectMany(c => (c.SyncPlayClipObjects ?? System.Array.Empty<Object>()).OfType<SpineClip>().Append(c))
                .Distinct().ToArray();
            actor.Talk();
            for (int i = 0; i < actor.LineCount; i++)
            {
                yield return null;
                actor.Talk();
                int main = 0;
                for (int t = 0; t < state.Tracks.Count; t++)
                {
                    var entry = state.GetCurrent(t);
                    if (entry == null || !entry.Animation.Name.StartsWith("Talk_")) continue;
                    var name = entry.Animation.Name;
                    if (name.EndsWith("_M")) main++;
                    string key = $"{current.Info.Key} clip={name} track={t}";
                    var clip = clips.SingleOrDefault(c => c.Track == t && c.ClipName == name);
                    Expect(clip && entry.MixingFrom != null, "line replaces applied track " + key);
                    if (!clip || entry.MixingFrom == null) continue;
                    float intro = clip.UseDefaultIntroMix ? state.Data.GetMix(entry.MixingFrom.Animation, entry.Animation) : clip.IntroMix;
                    var next = entry.Next;
                    Debug.Log(System.FormattableString.Invariant($"PROBE_TALK_MIX {key} from={entry.MixingFrom.Animation.Name} intro={entry.MixDuration:F5} default={state.Data.DefaultMix:F5} duration={entry.AnimationEnd:F5} outro={next?.MixDuration:F5} delay={next?.Delay:F5}"));
                    Expect(Mathf.Approximately(entry.MixDuration, intro), "talk transition " + key);
                    if (clip.NextClipObject is SpineClip follow)
                    {
                        CheckQueuedMix(entry, follow.ClipName);
                        continue;
                    }
                    float outro = clip.UseDefaultOutroMix ? state.Data.DefaultMix : clip.OutroMix;
                    float start = entry.AnimationEnd + (clip.OutroStartOffset < 0 ? clip.OutroStartOffset : -outro);
                    Expect(next != null && Mathf.Approximately(next.MixDuration, outro) &&
                        Mathf.Abs(next.Delay - start) < .0001f, "talk fade " + key);
                    if (current.Info.Key == "Home/10008" && name is "Talk_04_M" or "Talk_04_A")
                        Expect(Mathf.Approximately(clip.OutroStartOffset, -.3f) && next != null &&
                            Mathf.Abs(next.Delay - 6.033333f) < .0001f, "Neru fourth line fade " + key);
                }
                Expect(main == 1, "one main line " + current.Info.Key);
            }
            if (current.Info.Key == "Home/10008" && Arg("--sweep") != "all")
            {
                Replay();
                actor.Skip();
                for (int dialogue = 1; dialogue <= 4; dialogue++)
                {
                    yield return null;
                    UserTalk();
                    Expect(state.GetCurrent(1)?.Animation.Name == $"Talk_0{dialogue}_M", "Neru line " + dialogue);
                    if (dialogue < 4) yield return new WaitForSeconds(1 + state.GetCurrent(1).AnimationEnd);
                }
                yield return new WaitForSeconds(5.8f);
                Expect(state.GetCurrent(1)?.Animation.Name == "Talk_04_M" &&
                    state.GetCurrent(2)?.Animation.Name == "Talk_04_A", "Neru pose before fade");
                yield return Capture("neru-before");
                yield return new WaitForSeconds(.32f);
                var main = state.GetCurrent(1);
                var layer = state.GetCurrent(2);
                Expect(main?.MixingFrom?.Animation.Name == "Talk_04_M" &&
                    layer?.MixingFrom?.Animation.Name == "Talk_04_A" &&
                    Mathf.Approximately(main.MixTime, layer.MixTime), "Neru both layers fading");
                Debug.Log(System.FormattableString.Invariant($"PROBE_OUTRO_10008 main={main?.MixTime:F5} sync={layer?.MixTime:F5} from={main?.MixingFrom?.TrackTime:F5}"));
                yield return Capture("neru-fade");
                yield return new WaitForSeconds(.8f);
                Expect(state.GetCurrent(1) == null && state.GetCurrent(2) == null &&
                    state.GetCurrent(0)?.Animation.Name == "Idle_01", "Neru back to idle");
                yield return Capture("neru-idle");
            }
            if (Arg("--sweep") == "all")
            {
                // Cover every line and drag pairing independently of screen-space hit testing.
                if (current.Info.Scenario) yield break;
                foreach (var box in current.Pointer.Zones)
                {
                    var ik = box.GetComponent<SpineDragIK>();
                    for (int i = 0; i < actor.LineCount; i++)
                    {
                        actor.Talk();
                        yield return null;
                        var main = state.Tracks.Items.Take(state.Tracks.Count).FirstOrDefault(t =>
                            t != null && t.Animation.Name.StartsWith("Talk_") && t.Animation.Name.EndsWith("_M"));
                        string key = $"{current.Info.Key} zone={box.name} talk={main?.Animation.Name}";
                        Expect(main != null, "missing line before drag " + key);
                        actor.StartDrag(ik.IngClip);
                        string incoming = state.GetCurrent(ik.IngClip.Track)?.Animation.Name;
                        bool stale = state.Tracks.Items.Take(state.Tracks.Count)
                            .Any(t => t != null && t.Animation.Name.StartsWith("Talk_"));
                        Debug.Log($"PROBE_DRAG_MIX {key} incoming={incoming} stale={stale}");
                        Expect(!stale && incoming == ik.IngClip.ClipName, "drag replaces dialogue " + key);
                        actor.EndDrag(ik.IngClip, ik.EndClip);
                    }
                }
                yield break;
            }
            if (current.Info.Key != "Home/10001") yield break;
            yield return new WaitForSeconds(.08f);
            Pause();
            yield return null;
            var line = state.GetCurrent(1);
            float frozen = line.MixTime;
            Expect(line.MixingFrom?.Animation.Name == "Talk_05_M" && frozen > 0 && frozen < .26f, "interrupted talk blending");
            yield return Capture("mix-paused");
            yield return new WaitForSecondsRealtime(.3f);
            Expect(line.MixTime == frozen, "pause freezes blend");
            Pause();
            yield return new WaitForSeconds(.35f);
            Expect(line.MixingFrom == null && line == state.GetCurrent(1), "previous talk released");
            yield return new WaitForSeconds(line.Next.Delay - line.TrackTime + .06f);
            var fade = state.GetCurrent(1);
            Debug.Log($"PROBE_TALK_FADE paused={frozen:F5} from={fade?.MixingFrom?.Animation.Name} elapsed={fade?.MixTime:F5} mix={fade?.MixDuration:F5}");
            Expect(fade?.MixingFrom == line && fade.MixTime > 0 && fade.MixTime < .26f, "return to idle blending");
            yield return new WaitForSeconds(.45f);
            Expect(state.GetCurrent(1) == null && state.GetCurrent(2) == null, "main and sync return to idle");
        }

        IEnumerator CheckVoiceTail()
        {
            Expect(current.Info.Key == "Home/10002" && !remember && AudioListener.volume == 0, "isolated CN voice fixture");
            var audio = current.Audio;
            var actor = current.Actor;
            var pointer = current.Pointer;
            foreach (string zone in new[] { "HairPatIK", "EyeIK" })
            foreach (bool next in new[] { false, true })
            {
                Replay();
                actor.Skip();
                yield return new WaitForSeconds(.45f);
                audio.SetDialog(VoiceSource.CnAndroid, CaptionLanguage.SimplifiedChinese, true);
                // The voice cursor advances per cue. Let the first action consume all four recordings.
                int first = audio.SpeechStarts;
                Talk();
                yield return null;
                float limit = Time.time + 45;
                while ((actor.DialogueActive || audio.Speaking || audio.SpeechStarts < first + 4) && Time.time < limit)
                    yield return null;
                Expect(audio.SpeechStarts == first + 4 && !audio.Speaking, "CN first action finishes all four clips");
                Talk();
                yield return null;
                limit = Time.time + 25;
                while (actor.DialogueActive && Time.time < limit) yield return null;
                if (next) yield return new WaitForSeconds(.12f);
                var box = pointer.Zones.Single(b => b.name == zone);
                var offset = zone == "EyeIK" ? new Vector3(.35f, -.33f) : Vector3.zero;
                var point = lens.WorldToScreenPoint(box.transform.TransformPoint(box.center + Vector3.Scale(box.size, offset)));
                int starts = audio.SpeechStarts, sample = audio.SpeechSample, total = audio.SpeechSamples;
                Expect(!actor.DialogueActive && audio.Speaking && total == 302976 && sample > 0, "CN second line has a tail");
                HandlePress(point, true, true, false);
                yield return new WaitForSeconds(box.GetComponent<SpineDragIK>().TriggerDelay + .03f);
                HandlePress(point, true, false, false);
                int during = audio.SpeechSample;
                Expect(pointer.Dragging && audio.Speaking && during > sample, "voice advances at " + zone);
                point.x += 70;
                HandlePress(point, true, false, false);
                yield return new WaitForSeconds(.25f);
                bool tapped = HandlePress(point, true, false, true);
                int released = audio.SpeechSample;
                Expect(!tapped && !pointer.Dragging && audio.Speaking && audio.SpeechStarts == starts && released > during,
                    "release keeps playing " + zone);
                int last = released;
                if (next)
                {
                    UserTalk();
                    Expect(lastUserTalkFrame == Time.frameCount && !audio.Speaking && audio.SpeechSamples == 0,
                        "next line retires the previous source in the same frame");
                    limit = Time.time + 5;
                    while (audio.SpeechStarts == starts && Time.time < limit) yield return null;
                    Expect(audio.Speaking && audio.SpeechStarts == starts + 1 && audio.SpeechSamples == 256896,
                        "CN third line starts with its own voice");
                }
                else
                {
                    limit = Time.time + 4;
                    while (audio.Speaking && Time.time < limit)
                    {
                        last = Mathf.Max(last, audio.SpeechSample);
                        yield return null;
                    }
                    Expect(!audio.Speaking && audio.SpeechStarts == starts && last > released && total - last < 4800,
                        "tail reaches the natural end " + zone);
                }
                Debug.Log($"PROBE_VOICE_TAIL zone={zone} next={next} samples={sample}/{during}/{released}/{last} total={total} starts={starts}/{audio.SpeechStarts}");
            }
        }

        IEnumerator CheckTouch()
        {
            var cases = new (int id, string name)[]
            {
                (10088, "HairPatIK"), (10088, "EyeIK"), (10122, "HairPatIK"),
                (10117, "Pinch_L"), (10148, "Touch_IK"), (10145, "EyeIK"),
                (20056, "HandFollowIK"), (20057, "EyeIK"), (10142, "HairPatIK"),
                (20046, "EyeIK"), (20048, "HairPatIK"), (20049, "HairPatIK")
            };
            int tested = 0;
            foreach (var (id, name) in cases)
            {
                var scene = library.Find(false, id);
                if (scene == null) { Expect(false, "touch fixture missing " + id); continue; }
                if (current.Info != scene) Request(scene);
                while (pending != null) yield return null;
                if (current.Info != scene) { Expect(false, "touch load " + id); continue; }
                current.Actor.Skip();
                yield return new WaitForSeconds(.3f);
                var pointer = current.Pointer;
                var box = pointer.Zones.SingleOrDefault(b => b.name == name);
                if (!box) { Expect(false, "touch zone missing " + id + " " + name); continue; }
                var ik = box.GetComponent<SpineDragIK>();
                var state = ik.SpineController.SkeletonAnimation.AnimationState;
                var offset = name == "EyeIK" ? new Vector3(.35f, -.33f) :
                    id == 10122 ? new Vector3(.47f, .47f) : Vector3.zero;
                var origin = box.transform.TransformPoint(box.center + Vector3.Scale(box.size, offset));
                if (ik.TriggerDelay > 0)
                {
                    pointer.Begin(origin);
                    pointer.Move(origin);
                    Expect(!pointer.Dragging, "hold delay " + id);
                    pointer.End(false);
                    yield return new WaitForSeconds(ik.TriggerDelay + .03f);
                    pointer.Move(origin);
                    Expect(!pointer.Dragging, "short release cancels hold " + id);
                }
                if (id == 10088 && name == "HairPatIK")
                {
                    Talk();
                    yield return new WaitForSeconds(1.6f);
                    Expect(current.Audio.Caption != null && current.Audio.Speaking, "dialog before touch");
                }
                pointer.Begin(origin);
                float started = Time.time;
                if (ik.TriggerDelay > 0) yield return new WaitForSeconds(ik.TriggerDelay + .02f);
                int startsBefore = current.Audio.SpeechStarts;
                int sampleBefore = current.Audio.SpeechSample;
                bool playingBefore = current.Audio.Speaking;
                pointer.Move(origin);
                float delay = Time.time - started;
                var entered = state.GetCurrent(ik.IngClip.Track);
                Expect(pointer.Dragging && entered?.Animation.Name == ik.IngClip.ClipName, "touch begins " + id);
                Expect(current.Audio.Caption == null && current.Audio.Speaking == playingBefore &&
                    current.Audio.SpeechStarts == startsBefore, "touch clears the text and keeps active speech " + id);
                if (id == 10088 && name == "HairPatIK")
                {
                    yield return new WaitForSeconds(.12f);
                    Expect(playingBefore && sampleBefore > 0 && current.Audio.SpeechSample > sampleBefore &&
                        current.Audio.SpeechStarts == startsBefore, "voice advances during a hold");
                    Debug.Log($"PROBE_HOLD_VOICE scene={id} samples={sampleBefore}/{current.Audio.SpeechSample}");
                }
                bool follow = id == 20046 || id == 20048 || id == 20049;
                if (follow && entered != null)
                {
                    string action = id == 20046 ? "Look" : "Pat";
                    CheckQueuedMix(entered, action + "_02_M");
                    float duration = entered.AnimationEnd;
                    int starts = 0;
                    void TrackStart(Spine.TrackEntry entry)
                    {
                        if (entry.Animation.Name == action + "_02_A") starts++;
                    }
                    state.Start += TrackStart;
                    pointer.End(false);
                    yield return new WaitForSeconds(duration + .2f);
                    Expect(starts == 0, "no late layer after early release " + id);
                    pointer.Begin(origin);
                    yield return new WaitForSeconds(ik.TriggerDelay + .02f);
                    pointer.Move(origin);
                    yield return new WaitForSeconds(duration + .15f);
                    state.Start -= TrackStart;
                    var main = state.GetCurrent(1);
                    var layer = state.GetCurrent(2);
                    Debug.Log($"PROBE_SYNC_HOLD scene={id} main={main?.Animation.Name} layer={layer?.Animation.Name} count={starts} mix={layer?.MixDuration:F4} mainTime={main?.TrackTime:F4} layerTime={layer?.TrackTime:F4}");
                    Expect(main?.Animation.Name == action + "_02_M" && main.Loop &&
                        layer?.Animation.Name == action + "_02_A" && layer.Loop && layer.MixDuration == 0 &&
                        starts == 1 && Mathf.Abs(main.TrackTime - layer.TrackTime) < .0001f, "one synchronized hold layer " + id);
                }
                var away = box.transform.TransformPoint(box.center + box.size * 3);
                for (int i = 0; i < 8; i++)
                {
                    yield return null;
                    pointer.Move(away);
                }
                var moved = ik.Bone.localPosition;
                bool clamped = moved.x >= ik.MinLocalPos.x - .001f && moved.x <= ik.MaxLocalPos.x + .001f
                    && moved.y >= ik.MinLocalPos.y - .001f && moved.y <= ik.MaxLocalPos.y + .001f;
                Expect(pointer.Dragging && clamped, "touch clamped outside box " + id);
                yield return Capture("drag-" + id + "-" + name);
                if (id == 20057 || id == 10122) OnApplicationFocus(false);
                else Expect(!pointer.End(true), "drag cannot also click " + id);
                var released = state.GetCurrent(ik.EndClip.Track);
                Expect(!pointer.Dragging && released?.Animation.Name == ik.EndClip.ClipName, "touch release " + id);
                if (follow)
                {
                    var release = state.GetCurrent(2);
                    Expect(release?.Animation.Name == (id == 20046 ? "LookEnd_01_A" : "PatEnd_01_A"), "hold release layer " + id);
                    yield return new WaitForSeconds((release?.AnimationEnd ?? 0) + .5f);
                    Expect(state.GetCurrent(2) == null, "no hold layer after release " + id);
                }
                if (ik.EndClip.Track != ik.IngClip.Track)
                    Expect(state.GetCurrent(ik.IngClip.Track)?.Animation.Name != ik.IngClip.ClipName, "old drag track released " + id);
                float deadline = Time.time + 4;
                while (Vector3.Distance(ik.Bone.localPosition, ik.OrigLocalPos) >= .001f && Time.time < deadline)
                {
                    yield return null;
                    pointer.Move(away);
                }
                float remaining = Vector3.Distance(ik.Bone.localPosition, ik.OrigLocalPos);
                Debug.Log($"PROBE_TOUCH scene={id} zone={name} elapsed={delay:F4} delay={ik.TriggerDelay:F4} tracks={ik.IngClip.Track}/{ik.EndClip.Track} move={Vector3.Distance(moved, ik.OrigLocalPos):F5} remaining={remaining:F6}");
                Expect(remaining < .001f, "bone restored " + id);
                tested++;
            }
            Debug.Log($"PROBE_TOUCH_CASES count={tested}");
            yield return CheckReleaseFrame(10122, false);
            yield return CheckReleaseFrame(10148, true);
            yield return CheckGazeTap();
            yield return CheckPressRouting();
        }

        IEnumerator CheckReleaseFrame(int id, bool immediate)
        {
            Request(library.Find(false, id));
            while (pending != null) yield return null;
            Expect(current.Info.Id == id, "release frame scene");
            current.Actor.Skip();
            yield return new WaitForSeconds(.2f);
            var pointer = current.Pointer;
            var box = immediate ? pointer.Zones.Single(b => b.name == "Touch_IK") : pointer.Bodies.Single();
            var world = box.transform.TransformPoint(box.center + Vector3.up * (immediate ? 0 : box.size.y * .35f));
            var point = lens.WorldToScreenPoint(world);
            var zone = pointer.DragZone(world).GetComponent<SpineDragIK>();
            Expect((zone.TriggerDelay == 0) == immediate && point.x >= 0 && point.x < lens.pixelWidth &&
                point.y >= 0 && point.y < lens.pixelHeight, "visible overlapping input zone");
            int starts = 0;
            void Started() => starts++;
            pointer.DragStarted += Started;
            if (!immediate)
            {
                HandlePress(point, true, true, false);
                yield return new WaitForSeconds(zone.TriggerDelay + .02f);
                OnApplicationFocus(false);
                Expect(!pointer.Target && starts == 0, "focus loss cancels a pending hold");
                HandlePress(point, true, true, false);
                yield return new WaitForSeconds(zone.TriggerDelay + .02f);
            }
            // No intermediate pointer update before the release frame.
            HandlePress(point, true, immediate, true);
            pointer.DragStarted -= Started;
            bool tap = lastUserTalkFrame == Time.frameCount;
            Debug.Log($"PROBE_RELEASE_FRAME scene={id} zone={zone.name} delay={zone.TriggerDelay:F3} starts={starts} tap={tap}");
            Expect(starts == 1 && tap == !immediate && !pointer.Dragging, "release distinguishes gaze from a touch action");
        }

        IEnumerator CheckGazeTap()
        {
            Request(library.Find(false, 13001));
            while (pending != null) yield return null;
            current.Actor.Skip();
            yield return new WaitForSeconds(.3f);
            var pointer = current.Pointer;
            var body = pointer.Bodies.Single();
            var world = body.transform.TransformPoint(body.center);
            var point = lens.WorldToScreenPoint(world);
            Expect(pointer.DragZone(world)?.name == "EyeIK", "gaze overlaps body");
            foreach (bool enabled in new[] { true, false })
            {
                pointer.DragsEnabled = enabled;
                HandlePress(point, true, true, false);
                yield return new WaitForSeconds(1.08f);
                HandlePress(point, true, false, false);
                Expect(pointer.Dragging == enabled, "long gaze follows drag setting");
                Expect(!HandlePress(point, true, false, true), "long hold cannot talk");
            }
            pointer.DragsEnabled = true;
            HandlePress(point, true, true, false);
            yield return new WaitForSeconds(.2f);
            HandlePress(point + Vector3.right * 12, true, false, false);
            Expect(!HandlePress(point, true, false, true), "returning to origin after dragging cannot talk");
            HandlePress(point, true, true, false);
            yield return new WaitForSeconds(.32f);
            HandlePress(point, true, false, false);
            Expect(pointer.Dragging, "gaze follows a stationary press");
            bool tap = HandlePress(point, true, false, true);
            Expect(tap && lastUserTalkFrame == Time.frameCount && current.Actor.DialogueActive && !pointer.Dragging,
                "stationary gaze release starts dialogue");
            Debug.Log($"PROBE_GAZE_TAP scene={current.Info.Id} tap={tap}");
        }

        IEnumerator CheckPressRouting()
        {
            Request(library.Find(false, 10088));
            while (pending != null) yield return null;
            if (current.Info.Id != 10088) { Expect(false, "routing scene load"); yield break; }
            var visible = current;
            var pointer = visible.Pointer;
            var actor = visible.Actor;
            var state = actor.Lead.AnimationState;
            bool Has(string name) => state.Tracks.Items.Take(state.Tracks.Count).Any(t => t?.Animation.Name == name);

            visible.Toggle(Stage.Option.Tap);
            pointer.Begin(Vector3.one * 500);
            Expect(pointer.End(true), "opening prompt remains accessible with taps disabled");
            pointer.Begin(Vector3.one * 500);
            actor.Skip();
            Expect(!pointer.End(true), "opening press must not become idle tap");
            yield return new WaitForSeconds(.3f);

            var body = pointer.Bodies.First();
            var tap = lens.WorldToScreenPoint(body.transform.TransformPoint(body.center));
            HandlePress(tap, true, true, false);
            HandlePress(tap, true, false, true);
            Expect(lastUserTalkFrame != Time.frameCount && !Has("Talk_01_M"), "disabled body tap");
            var hair = pointer.Zones.Single(b => b.name == "HairPatIK");
            var anchor = lens.WorldToScreenPoint(hair.transform.TransformPoint(hair.center));
            var hairIK = hair.GetComponent<SpineDragIK>();
            HandlePress(anchor, true, true, false);
            yield return new WaitForSeconds(hairIK.TriggerDelay + .05f);
            HandlePress(anchor, true, false, false);
            Expect(pointer.Dragging, "stationary hold starts drag");
            float before = Vector3.Distance(hairIK.Bone.localPosition, hairIK.OrigLocalPos);
            HandlePress(anchor + Vector3.up * 220, false, false, true);
            float after = Vector3.Distance(hairIK.Bone.localPosition, hairIK.OrigLocalPos);
            Debug.Log($"PROBE_DRAG_RELEASE before={before:F6} after={after:F6}");
            Expect(!pointer.Dragging && after <= before + .001f, "release returns joint without following cursor");
            HandlePress(anchor, true, true, false);
            yield return new WaitForSeconds(.15f);
            HandlePress(anchor, true, false, false);
            Expect(pointer.Dragging, "drag remains available with taps disabled");
            visible.Toggle(Stage.Option.Drag);
            Expect(!pointer.Dragging, "disabling active drag releases the joint");
            visible.Toggle(Stage.Option.Tap);
            HandlePress(anchor, true, true, false);
            yield return new WaitForSeconds(.15f);
            HandlePress(anchor, true, false, false);
            Expect(!pointer.Dragging && !pointer.Target, "disabled drag cannot start");
            HandlePress(anchor, false, false, true);
            HandlePress(tap, true, true, false);
            HandlePress(tap, true, false, true);
            double began = Time.timeAsDouble;
            Expect(lastUserTalkFrame == Time.frameCount && Has("Talk_01_M"), "tap remains available with drags disabled");
            visible.Toggle(Stage.Option.Drag);
            Debug.Log("PROBE_INPUT_OPTIONS complete");
            UserTalk();
            Expect(Has("Talk_01_M") && !Has("Talk_02_M"), "same-frame tap and key produce one line");
            yield return new WaitForSeconds(1.6f);
            Pause();
            string frozen = visible.Audio.Caption;
            UserTalk();
            Expect(frozen != null && visible.Audio.Caption == frozen && Has("Talk_01_M"), "pause protects dialogue");
            Pause();

            // Talk_01_M finishes at 13.667 s. Its subtitle remains visible beyond the outro.
            while (Time.timeAsDouble - began < 13.5) yield return null;
            HandlePress(tap, true, true, false);
            HandlePress(tap, true, false, true);
            Expect(actor.DialogueActive && lastUserTalkFrame != Time.frameCount && !Has("Talk_02_M"),
                "early tap ignored during the outro");
            while (Time.timeAsDouble - began < 13.9) yield return null;
            Expect(!actor.DialogueActive && visible.Audio.Continuation != null, "input unlocks before the script clear");
            HandlePress(tap, true, true, false);
            HandlePress(tap, true, false, true);
            Expect(Has("Talk_02_M") && visible.Audio.Caption == null && visible.Audio.Continuation == null,
                "new action clears the previous page");

            // A press during dialogue and a camera drag must not survive a failed switch.
            Replay();
            actor.Skip();
            yield return new WaitForSeconds(.2f);
            UserTalk();
            yield return new WaitForSeconds(1.6f);
            Expect(visible.Audio.Caption != null, "dialogue before failed switch");
            var box = pointer.Zones.Single(b => b.name == "HairPatIK");
            visible.View.Set(new Vector2(.1f, -.15f), 1.18f, 12, true);
            visible.View.Apply(lens);
            var head = lens.WorldToScreenPoint(box.transform.TransformPoint(box.center));
            HandlePress(head, true, true, false);
            pan = true;
            const string fault = "PROBE_PRESS_ROLLBACK";
            Request(library.Find(false, 10000));
            if (pending != null) pending.BeforePrefabForCheck = () => throw new System.IO.InvalidDataException(fault);
            while (pending != null) yield return null;
            Expect(current == visible && problem == fault, "press rollback");
            Expect(current.View.Flipped && current.View.Angle == 12 &&
                Vector3.Distance(head, lens.WorldToScreenPoint(box.transform.TransformPoint(box.center))) < .1f,
                "failed switch preserves active view");
            if (current != visible) yield break;
            yield return new WaitForSeconds(.15f);
            HandlePress(head, false, false, false);
            Expect(!pan && !pointer.Dragging && visible.Audio.Caption != null, "switch cancels pending gesture");
            UserTalk();
            Expect(Has("Talk_01_M"), "error notice blocks dialogue");
            HandlePress(head, false, false, true);
            pan = false;
            problem = null;

            yield return null;
            HandlePress(head, true, true, false);
            yield return new WaitForSeconds(.15f);
            HandlePress(head, true, false, true);
            Expect(Has("Talk_01_M") && visible.Audio.Caption != null && !pointer.Target, "rollback keeps dialogue protected");
            Replay();
            actor.Skip();
            yield return null;
            HandlePress(head, true, true, false);
            yield return new WaitForSeconds(.15f);
            var ik = pointer.Target;
            var joint = ik.Bone.GetComponent<Spine.Unity.SkeletonUtilityBone>();
            var mode = joint.mode;
            HandlePress(head + new Vector3(42, 15), true, false, false);
            Expect(pointer.Dragging && !visible.Audio.Speaking && ik.Bone.localPosition != ik.OrigLocalPos,
                "drag after rollback");
            Request(library.Find(false, 10000));
            Expect(!pointer.Dragging && !pointer.Target && joint.mode == mode && ik.Bone.localPosition == ik.OrigLocalPos,
                "switch releases active gesture and restores joint before loading");
            while (pending != null) yield return null;
            Expect(current.Info.Id == 10000 && problem == null, "successful switch after hold");
            Debug.Log("PROBE_PRESS_ROUTING complete");
        }
    }
}
#endif
