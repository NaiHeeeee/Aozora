// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if !LUMA_PORTABLE
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        RenderTexture surface;
        int failures;

        void Expect(bool result, string message)
        {
            if (result) return;
            failures++;
            Debug.LogError("PROBE_FAIL " + message);
        }

        static HashSet<int> LoadedBundles() => new(AssetBundle.GetAllLoadedAssetBundles().Select(b => b.GetInstanceID()));

#if AOZORA_SPINE_TESTS
        IEnumerator CheckSharedRollback(SceneInfo other, HashSet<int> before, int shared, int added)
        {
            const string fault = "PROBE_AFTER_BUNDLES";
            var visible = current;
            Request(other);
            // The candidate yields on its first private CAB. Fail only after all real CABs are held.
            if (pending != null) pending.BeforePrefabForCheck = () =>
            {
                var loaded = LoadedBundles();
                Expect(shared > 0 && added > 0 && before.IsSubsetOf(loaded) && loaded.Count == before.Count + added,
                    "shared and private bundles acquired");
                Debug.Log($"PROBE_BUNDLES before={before.Count} shared={shared} added={added} loaded={loaded.Count}");
                throw new InvalidDataException(fault);
            };
            while (pending != null) yield return null;
            Expect(current == visible && problem == fault, "late load rollback");
            Expect(before.SetEquals(LoadedBundles()), "late load released private bundles");
            problem = null;
            Talk();
            yield return new WaitForSecondsRealtime(.25f);
            var tracks = current.Actor.Lead.AnimationState.Tracks;
            Expect(tracks.Items.Take(tracks.Count).Any(t => t != null && t.Animation.Name.StartsWith("Talk_")),
                "visible scene still interactive");
            yield return Capture("shared-rollback");
        }

        IEnumerator CheckCorruptMain(string fixture)
        {
            var previous = library;
            var visible = current;
            var before = LoadedBundles();
            library = Library.Open(fixture);
            var other = library.Find(false, 10000);
            string dependency = File.ReadAllText(Path.Combine(check, "dependency.name"));
            Expect(previous.Bundles(visible.Info).Any(p => Path.GetFileName(p) == dependency),
                "withheld dependency shared by both scenes");
            Request(other);
            while (pending != null) yield return null;
            bool missing = problem == deck.MissingFile(dependency);
            Expect(missing && current == visible && before.SetEquals(LoadedBundles()), "missing shared bundle rollback");
            if (!missing) { library = previous; yield break; }
            yield return Capture("missing-shared");
            problem = null;
            Talk();
            yield return new WaitForSecondsRealtime(.25f);
            Expect(current.Actor.Lead.AnimationState.GetCurrent(1)?.Animation.Name.StartsWith("Talk_") == true,
                "interactive while shared dependency is missing");
            File.WriteAllText(Path.Combine(check, "dependency.request"), dependency);
            double until = Time.realtimeSinceStartupAsDouble + 10;
            while (!File.Exists(Path.Combine(check, "dependency.done")) && Time.realtimeSinceStartupAsDouble < until)
                yield return null;
            if (!File.Exists(Path.Combine(check, "dependency.done")))
            {
                Expect(false, "shared bundle restored");
                library = previous;
                yield break;
            }
            Debug.Log($"PROBE_SHARED_REPAIR kept={current.Info.Key} dependency={dependency} loaded={before.Count}");
            // Bundles() rejects the truncated object before it can return its path.
            var healthy = Directory.GetFiles(Path.Combine(fixture, "objects", "bundles"), "*.bundle.healthy",
                SearchOption.AllDirectories).Single();
            string path = healthy.Substring(0, healthy.Length - ".healthy".Length);
            var original = previous.Bundles(previous.Find(other.Key)).Last();
            long bytes = new FileInfo(healthy).Length;
            Expect(Path.GetFileName(path) == Path.GetFileName(original) && bytes == new FileInfo(original).Length &&
                bytes > 32 && new FileInfo(path).Length == 32, "truncated main bundle fixture");
            Request(other);
            while (pending != null) yield return null;
            bool failed = problem?.Contains(Path.GetFileName(path)) == true && problem != deck.MissingFile(Path.GetFileName(path));
            Expect(failed && current == visible && before.SetEquals(LoadedBundles()), "corrupt main rollback");
            if (!failed) { library = previous; yield break; }
            problem = null;
            Talk();
            yield return new WaitForSecondsRealtime(.25f);
            yield return Capture("corrupt-rollback");
            // Only the test harness can repair the disposable copy. The player never writes library files.
            File.WriteAllText(Path.Combine(check, "repair.request"), Path.GetFileName(path));
            double deadline = Time.realtimeSinceStartupAsDouble + 10;
            while (new FileInfo(path).Length != bytes && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Expect(new FileInfo(path).Length == bytes, "main bundle restored");
            Request(other);
            while (pending != null) yield return null;
            Expect(current.Info == other && problem == null && !current.Unverified, "restored main retry");
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.25f);
            yield return Capture("repaired");
            library = previous;
            Request(visible.Info);
            while (pending != null) yield return null;
            Expect(current.Info == visible.Info && problem == null, "return to original library");
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.25f);
            Debug.Log($"PROBE_REPAIR shared={before.Intersect(LoadedBundles()).Count()} returned={current.Info.Key}");
        }

        IEnumerator CheckNaturalDock()
        {
            var actor = current.Actor;
            Color32 plate = Deck.Ocean;
            var frames = new List<Texture2D>();
            double handoff = -1, idle = -1, bodyHit = -1, dockPixels = -1;
            double limit = Time.realtimeSinceStartupAsDouble + actor.OpeningEnd + 5;
            while (actor.Elapsed < actor.OpeningEnd + .5 && Time.realtimeSinceStartupAsDouble < limit)
            {
                yield return new WaitForEndOfFrame();
                if (actor.Elapsed < actor.OpeningEnd - .15) continue;
                if (idle < 0 && actor.Lead.AnimationState.GetCurrent(0)?.Animation.Name == "Idle_01")
                    idle = actor.Elapsed;
                if (handoff < 0 && !HideControls) handoff = actor.Elapsed;
                if (bodyHit < 0 && !actor.Opening)
                {
                    var box = current.Pointer.Bodies[0];
                    var world = box.transform.TransformPoint(box.center);
                    var point = lens.WorldToScreenPoint(world);
                    if (lens.pixelRect.Contains(point) && !deck.Blocks(point))
                    {
                        current.Pointer.Begin(world);
                        if (current.Pointer.End(true)) bodyHit = actor.Elapsed;
                    }
                }
                Debug.Log(System.FormattableString.Invariant($"PROBE_NATURAL_FRAME index={frames.Count} time={actor.Elapsed:F6} opening={actor.Opening} hidden={HideControls}"));
                var frame = ReadFrame();
                frames.Add(frame);
                if (dockPixels >= 0 || actor.Opening) continue;
                var bar = deck.PlayerStrip;
                int x = Mathf.RoundToInt((bar.xMax - 22) * Deck.UiScale);
                int run = 0;
                for (int y = 0; y < Mathf.Min(frame.height,Mathf.CeilToInt(90*Deck.UiScale)); y++)
                {
                    Color32 c = frame.GetPixel(x,y);
                    run = Mathf.Abs(c.r - plate.r) <= 3 && Mathf.Abs(c.g - plate.g) <= 3 &&
                          Mathf.Abs(c.b - plate.b) <= 3 ? run+1 : 0;
                    if (run == 5) { dockPixels = actor.Elapsed; break; }
                }
            }
            for (int i = 0; i < frames.Count; i++)
            {
                File.WriteAllBytes(Path.Combine(check, $"dock-{i}.png"), frames[i].EncodeToPNG());
                Destroy(frames[i]);
            }
            Expect(handoff >= actor.OpeningEnd && idle >= 0 && bodyHit >= handoff && frames.Count >= 8,
                "natural dock, idle and body hit");
            Expect(dockPixels >= handoff && dockPixels < handoff + .25, "dock becomes visible during entry");
            Debug.Log(System.FormattableString.Invariant($"PROBE_NATURAL_DOCK handoff={handoff:F6} idle={idle:F6} bodyHit={bodyHit:F6} pixels={dockPixels:F6} frames={frames.Count}"));
        }

#endif

        static Vector2 Pixel(Vector2 point) => point * Deck.UiScale;
        static Vector2 Pixel(Rect rect) => Pixel(rect.center);

        Vector2? testHover;
        Event testClick;

        // Send only local IMGUI events in the isolated player. Leave the Windows pointer untouched.
        void DrawPanelTest()
        {
            var e = Event.current;
            var oldType = e.type;
            int oldButton = e.button;
            var oldPosition = e.mousePosition;
            var oldDelta = e.delta;
            var oldKey = e.keyCode;
            var oldCharacter = e.character;
            var oldModifiers = e.modifiers;
            bool send = oldType == EventType.Layout && testClick != null;
            if (send)
            {
                e.type = testClick.type;
                e.button = testClick.button;
                e.clickCount = 1;
                e.mousePosition = testClick.mousePosition;
                e.delta = testClick.delta;
                e.keyCode = testClick.keyCode;
                e.character = testClick.character;
                e.modifiers = testClick.modifiers;
            }
            deck.PanelInput = send ? testClick.mousePosition : testHover;
            if (deck.PanelInput.HasValue) e.mousePosition = deck.PanelInput.Value;
            try { DrawInterface(); }
            finally
            {
                if (send)
                {
                    Debug.Log($"PROBE_GUI {testClick.type} window={testClick.mousePosition} end={e.type} capture={GUIUtility.hotControl}");
                    testClick = null;
                    e.type = oldType;
                    e.button = oldButton;
                    e.delta = oldDelta;
                    e.keyCode = oldKey;
                    e.character = oldCharacter;
                    e.modifiers = oldModifiers;
                }
                deck.PanelInput = null;
                e.mousePosition = oldPosition;
            }
        }

        IEnumerator PanelEvent(EventType type, Vector2 point, float wheel = 0, int button = 0)
        {
            testClick = new Event { type = type, mousePosition = point, button = button, clickCount = 1, delta = Vector2.up * wheel };
            yield return null;
            yield return new WaitForEndOfFrame();
            Expect(testClick == null, "panel event " + type);
            testClick = null;
        }

        IEnumerator PanelKey(KeyCode key, char letter = '\0', EventModifiers modifiers = EventModifiers.None)
        {
            testClick = new Event { type = EventType.KeyDown, keyCode = key, character = letter, modifiers = modifiers };
            yield return null;
            yield return new WaitForEndOfFrame();
            Expect(testClick == null, "panel key " + key);
            testClick = null;
        }

        IEnumerator ClickPanel(Vector2 point)
        {
            yield return PanelEvent(EventType.MouseDown, point);
            yield return PanelEvent(EventType.MouseUp, point);
        }

#if AOZORA_SPINE_TESTS
        Color32? feedbackBackdrop;

        IEnumerator CheckTouchColor(Vector2 point)
        {
            // Measure the center and the smallest of four radii to avoid passing fragments.
            (Color32 color, int radius) Sample()
            {
                var frame = ReadFrame();
                int x = (int)point.x, y = (int)point.y;
                Color32 color = frame.GetPixel(x, y);
                int radius = 0;
                while (radius < .11f * frame.height && frame.GetPixel(x + radius, y).b > .74f &&
                    frame.GetPixel(x - radius, y).b > .74f && frame.GetPixel(x, y + radius).b > .74f &&
                    frame.GetPixel(x, y - radius).b > .74f) radius++;
                Destroy(frame);
                return (color, radius);
            }
            feedbackBackdrop = new Color32(40, 59, 85, 255);
            feedback.Tick(point, true, true, 0);
            feedback.Tick(point, false, true, .005);
            feedback.GlowEnabled = false;
            yield return Capture("flash-unlit", validate: false);
            feedback.GlowEnabled = true;
            yield return Capture("color-flash", validate: false);
            var early = Sample();
            feedbackBackdrop = Color.black;
            feedback.Tick(point, false, true, .08);
            feedback.GlowEnabled = false;
            yield return Capture("ring-unlit", validate: false);
            var unlit = Sample();
            feedback.GlowEnabled = true;
            yield return Capture("color-0", validate: false);
            var later = Sample();
            Expect(later.radius > early.radius + .011f * Screen.height && early.color.r > later.color.r + 50 &&
                later.color.b > later.color.r + 60 && later.color.g > unlit.color.g,
                "white flash expands into a blue pulse with glow");
            Debug.Log($"PROBE_COLOR ring={early.color}->{later.color} radius={early.radius}->{later.radius} unlit={unlit.color}");
            foreach (var tint in new Color32[] { Color.gray, Color.white, new Color32(166, 46, 98, 255) })
            {
                feedbackBackdrop = tint;
                yield return Capture("color-" + (tint.r == 166 ? "rose" : tint.r.ToString()), validate: false);
            }
            feedback.Clear();
        }

        IEnumerator CheckTrailTurn(Vector2 start)
        {
            float h = Screen.height;
            var corner = start + Vector2.right * (.62f * h);
            var end = corner + Vector2.up * (.085f * h);
            feedback.Tick(start, true, true, Time.unscaledTime);
            yield return null;
            feedback.Tick(corner, false, true, Time.unscaledTime);
            yield return Capture("pointer-line", validate: false);
            var lineFrame = ReadFrame();
            var mid = lineFrame.GetPixel((int)(corner.x - h * .15f), (int)corner.y);
            Destroy(lineFrame);
            Expect(mid.b > .7f, "visible trail between input samples");
            float at = Time.unscaledTime;
            feedback.Tick(end, false, true, at);
            yield return Capture("pointer-turn", validate: false);
            // Outside the bend, the halo should fade smoothly without single-pixel rays.
            float spike = 0;
            if (corner.x + .05f * h < Screen.width)
            {
                var frame = ReadFrame();
                int columns = (int)(.036f * h);
                var halo = frame.GetPixels((int)(corner.x + .014f * h), (int)(corner.y - .04f * h), columns, (int)(.07f * h));
                Destroy(frame);
                for (int i = columns; i + columns < halo.Length; i++)
                    spike = Mathf.Max(spike, halo[i].b - Mathf.Max(halo[i - columns].b, halo[i + columns].b));
                Expect(spike * 255 < 7, "smooth glow outside trail corner");
            }
            float turn = 0;
            for (int i = 2; i < feedback.Points.Count; i++)
                turn = Mathf.Max(turn, Vector3.Angle(feedback.Points[i - 1] - feedback.Points[i - 2],
                    feedback.Points[i] - feedback.Points[i - 1]));
            float width = feedback.Width * h / 2;
            Debug.Log($"PROBE_TURN vertices={feedback.Points.Count} maxAngle={turn:F3} width={width:F3} outerSpike={spike * 255:F1}");
            Expect(feedback.Points.Count > 3 && turn > 0 && turn < (h >= 480 ? 12 : 20), "rounded trail");
            Expect(Mathf.Abs(width - Mathf.Clamp(2.5f * h / 720, 2, 5)) < .01f, "trail scales with height");
            feedback.Tick(end, false, true, at + .1f);
            Expect(Mathf.Abs(feedback.Width * h - width) < .01f, "trail narrows during rest");
            feedback.Tick(end, false, true, at + .23f);
            Expect(feedback.Points.Count == 0, "holding still expires the path");
            feedback.Tick(corner, false, true, at + .25f);
            feedback.Tick(end, false, true, at + .27f);
            Expect(feedback.Points.Count >= 3 &&
                Vector3.Distance(feedback.Points[0], feedback.Points[feedback.Points.Count - 1]) < .0001f &&
                Enumerable.Range(0, feedback.Points.Count).All(i =>
                    Vector3.Distance(feedback.Points[0], feedback.Points[i]) <= .1701f), "reverse without overshoot");
            feedback.Tick(end + Vector2.right * Screen.width, false, true, at + .29f);
            yield return Capture("pointer-outside", validate: false);
            feedback.Tick(end + Vector2.right * Screen.width, false, false, at + .5f);
            Expect(feedback.Points.Count == 0, "release outside");
            feedback.Clear();
        }

        IEnumerator CheckSparsePath(Vector2 start)
        {
            float h = Screen.height;
            var end = start + Vector2.right * (.45f * h);
            float now = Time.unscaledTime;
            float Pixels(int i) => feedback.Points[i].x * h / 2 + Screen.width / 2f;
            foreach (int height in new[] { 480, 720, 1080, 2160, 4320 })
            {
                var pixel = Vector3.right * (2f / height);
                Expect(ClickFeedback.HasMoved(pixel, height) && !ClickFeedback.HasMoved(pixel * .1f, height),
                    "one-pixel input threshold at height " + height);
            }
            feedback.Tick(start, true, true, now);
            feedback.Tick(start + Vector2.right, false, false, now);
            Expect(feedback.Points.Count >= 2 && Mathf.Abs(Pixels(0) - start.x - 1) < .01f,
                "one-pixel stroke includes mouse-up");
            Debug.Log($"PROBE_PIXEL size={Screen.width}x{Screen.height} vertices={feedback.Points.Count}");
            feedback.Tick(start, true, true, now);
            feedback.Tick(end, false, false, now + .08f);
            int release = feedback.Points.Count;
            Expect(release >= 4 && Mathf.Abs(Pixels(0) - end.x) < .01f, "release includes final input");
            yield return Capture("pointer-release", validate: false);
            feedback.Tick(start, false, false, now + .12f);
            Expect(feedback.Points.Count >= 4 && Mathf.Abs(Pixels(0) - end.x) < .01f, "released endpoint stays fixed");
            feedback.Tick(start, false, false, now + .29f);
            Expect(feedback.Points.Count == 0, "released line expires");
            feedback.Tick(start, true, true, now + .3f);
            feedback.Tick(end, false, true, now + .51f);
            float span = feedback.Points.Count >= 4 ? Pixels(0) - Pixels(feedback.Points.Count - 1) : 0;
            Expect(Mathf.Abs(span - .45f * h * .2f / .21f) < .1f, "sparse input clips to trail lifetime");
            yield return Capture("pointer-sparse", validate: false);
            feedback.Tick(end, false, true, now + .74f);
            Expect(feedback.Points.Count == 0, "sparse stationary input expires");
            feedback.Tick(start, false, true, now + .76f);
            Expect(feedback.Points.Count >= 4 && Mathf.Abs(Pixels(feedback.Points.Count - 1) - end.x) < .01f, "resume after stationary input");
            feedback.Tick(start, true, true, now + 1);
            feedback.Tick(end, false, true, now + 1.02f);
            feedback.Tick(end, false, true, now + 1.21f);
            Expect(feedback.Width * h / 2 < 1, "resting path fades to subpixel width");
            feedback.Tick(end + Vector2.up * 18, false, true, now + 1.215f);
            Expect(feedback.Points.Count >= 4 && Mathf.Abs(Pixels(feedback.Points.Count - 1) - end.x) < .01f, "resume without reflashing old segment");
            // Resume while the old stroke is still wider than one pixel.
            feedback.Tick(start, true, true, now + 1.5f);
            feedback.Tick(end, false, true, now + 1.5f + 1 / 60f);
            feedback.Tick(end, false, true, now + 1.65f);

            float VisibleWidth()
            {
                var frame = ReadFrame();
                int width = 0;
                int x = (int)Mathf.Lerp(start.x, end.x, .6f);
                for (int y = (int)start.y - 12; y < (int)start.y + 12; y++)
                    if (frame.GetPixel(x, y).b > .5f) width++;
                Destroy(frame);
                return width;
            }
            yield return Capture("pointer-pause", validate: false);
            float beforeResume = VisibleWidth();
            feedback.Tick(end + Vector2.up * 18, false, true, now + 1.5f + 10 / 60f);
            yield return Capture("pointer-resume", validate: false);
            float afterResume = VisibleWidth();
            Debug.Log($"PROBE_RESUME oldWidth={beforeResume}->{afterResume} stopFrames=8 fps=60");
            Expect(afterResume <= beforeResume && Mathf.Abs(Pixels(0) - end.x) < .1f, "old stroke must not thicken on resume");
            // Sample one fixed point on the resumed stroke as each end of a pause expires.
            const double t0 = 524288; // At this uptime a float clock already steps by 62.5 ms.
            Vector2 Along(float x) => start + Vector2.right * (x * h);
            feedback.Tick(start, true, true, t0);
            feedback.Tick(Along(.25f), false, true, t0 + .02f);
            feedback.Tick(Along(.25f), false, true, t0 + .10f);
            feedback.Tick(Along(.50f), false, true, t0 + .12f);
            float Sample(float time)
            {
                feedback.Tick(Along(.62f + (time - .219f) * .5f), false, true, t0 + time);
                float x = Mathf.InverseLerp(Pixels(0), Pixels(feedback.Points.Count - 1), Along(.435f).x);
                return feedback.WidthAt(x) * h / 2;
            }
            float enter = Sample(.219f), tail = Sample(.221f), middle = Sample(.260f);
            float leaving = Sample(.299f), departed = Sample(.301f);
            Debug.Log($"PROBE_TAPER arrival={enter:F4}->{tail:F4} middle={middle:F4} departure={leaving:F4}->{departed:F4}");
            Expect(enter > 0 && tail < middle && middle < leaving && Mathf.Abs(enter - tail) < .1f &&
                Mathf.Abs(leaving - departed) < .1f, "continuous width at both pause boundaries");

            feedback.Tick(start, true, true, now + 2);
            feedback.Tick(end, false, true, now + 2.02f);
            feedback.Tick(end, false, true, now + 2.12f);
            feedback.Tick(start, false, true, now + 2.26f);
            Expect(feedback.Points.Count >= 4 && Mathf.Abs(Pixels(feedback.Points.Count - 1) - end.x) < .01f, "sparse movement after a stop");
            feedback.ResetPath();
            feedback.Tick(start, false, true, now + 2.27f);
            Expect(feedback.Points.Count == 0, "resize clears old projection");
            feedback.Tick(end, false, true, now + 2.28f);
            Expect(feedback.Points.Count >= 4, "continues dragging after resize");

            Vector3[] Resume(bool extra)
            {
                float t = now + (extra ? 2.6f : 2.3f);
                feedback.Tick(start, true, true, t);
                feedback.Tick(end, false, true, t + .02f);
                feedback.Tick(end, false, true, t + .12f);
                if (extra) feedback.Tick(end, false, true, t + .21f);
                feedback.Tick(end + Vector2.up * 18, false, true, t + .215f);
                return feedback.Points.ToArray();
            }
            var fewSamples = Resume(false);
            var moreSamples = Resume(true);
            Debug.Log($"PROBE_RESTART fewSamples={fewSamples.Length} moreSamples={moreSamples.Length} same={fewSamples.SequenceEqual(moreSamples)}");
            Expect(fewSamples.Length >= 4 && fewSamples.SequenceEqual(moreSamples) && Mathf.Abs(Pixels(moreSamples.Length - 1) - end.x) < .01f,
                "resuming after fade is independent of last stationary sample");

            float Miss(int degrees)
            {
                float angle = degrees * Mathf.Deg2Rad;
                var next = end + .2f * h * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                feedback.Tick(start, true, true, now + 3);
                feedback.Tick(end, false, true, now + 3.02f);
                feedback.Tick(next, false, true, now + 3.04f);
                var corner = new Vector2(end.x - Screen.width * .5f, end.y - h * .5f);
                float distance = float.PositiveInfinity;
                for (int i = 0; i < feedback.Points.Count; i++)
                    distance = Mathf.Min(distance, Vector2.Distance(corner, feedback.Points[i] * (h / 2)));
                return distance;
            }
            float before = Miss(161), after = Miss(162);
            Expect(Mathf.Abs(before - after) < .5f, "hairpin stays anchored");
            Debug.Log($"PROBE_SPARSE releaseVertices={release} clippedPixels={span:F3} hairpin={before:F3}/{after:F3}");
            // Adjacent samples one pixel from a corner must not collapse its radius.
            Vector3[] Bend(bool dense)
            {
                var next = end + Vector2.up * (.2f * h);
                feedback.Tick(start, true, true, now + 3.5f);
                if (dense) feedback.Tick(end - Vector2.right, false, true, now + 3.5f);
                feedback.Tick(end, false, true, now + 3.5f);
                if (dense) feedback.Tick(end + Vector2.up, false, true, now + 3.5f);
                feedback.Tick(next, false, true, now + 3.5f);
                return feedback.Points.ToArray();
            }
            var wide = Bend(false);
            var dense = Bend(true);
            float error = wide.Zip(dense, Vector3.Distance).Max() * h / 2;
            Debug.Log($"PROBE_BEND vertices={wide.Length}/{dense.Length} maxDelta={error:F4}");
            Expect(wide.Length == dense.Length && error < .01f, "corner independent of collinear samples");
            // A 1:3 diagonal reported in whole screen pixels should not become a staircase.
            for (int i = 0; i <= 120; i++)
                feedback.Tick(start + new Vector2(i, Mathf.Round(i / 3f)), i == 0, true, now + 3.75f);
            float deviation = 0;
            for (int i = 0; i < feedback.Points.Count; i++)
            {
                var p = (Vector2)feedback.Points[i] * (h / 2) + new Vector2(Screen.width, h) / 2 - start;
                deviation = Mathf.Max(deviation, Mathf.Abs(p.x - 3 * p.y) / Mathf.Sqrt(10));
            }
            Debug.Log($"PROBE_DIAGONAL samples=121 vertices={feedback.Points.Count} deviation={deviation:F4}");
            Expect(deviation < .01f, "pixel-rounded samples keep the diagonal straight");
            yield return Capture("pointer-diagonal", validate: false);
            // Compare the trail gradient at equal distances with different input densities.
            Color32[] sparse = null;
            foreach (int samples in new[] { 1, 12, -12 })
            {
                int count = Mathf.Abs(samples);
                for (int i = 0; i <= count; i++)
                {
                    float t = (float)i / count;
                    feedback.Tick(Vector2.Lerp(start, end, samples < 0 ? 1 - t : t), i == 0, true, now + 4 + t * .12f);
                }

                yield return Capture("pointer-density-" + samples, validate: false);
                var frame = ReadFrame();
                int left = (int)(start.x + .45f * (end.x - start.x));
                int right = (int)(start.x + .78f * (end.x - start.x));
                var row = new Color32[right - left];
                for (int i = 0; i < row.Length; i++)
                    row[i] = frame.GetPixel(samples > 0 ? left + i : Mathf.RoundToInt(start.x + end.x - left - i - 1), (int)start.y);
                Destroy(frame);
                Expect(row[^1].g > row[0].g && row[^1].b > 220, "visible trail gradient");
                if (samples == 1)
                {
                    sparse = row;
                    var backdrop = feedbackBackdrop;
                    foreach (var tint in new Color32[] { Color.black, Color.gray, new Color32(166, 46, 98, 255), Color.white })
                    {
                        feedbackBackdrop = tint;
                        if (tint.r == 0)
                        {
                            feedback.GlowEnabled = false;
                            yield return Capture("trail-unlit", validate: false);
                            feedback.GlowEnabled = true;
                        }
                        yield return Capture("trail-on-" + tint.r, validate: false);
                    }
                    feedbackBackdrop = backdrop;
                }
                else if (samples > 0) Expect(sparse.SequenceEqual(row), "same gradient on a subdivided line");
            }
            feedback.Clear();
        }

        IEnumerator CheckPointerEvents(Vector2 start)
        {
            float h = Screen.height;
            var corner = start + Vector2.right * (.38f * h);
            var end = corner + Vector2.up * (.17f * h);
            void Send(EventType type, Vector2 p) => feedback.ReadPointer(new Event
            {
                type = type, button = 0, mousePosition = new Vector2(p.x, h - p.y)
            });
            Send(EventType.MouseDown, start);
            Send(EventType.MouseDrag, corner);
            Send(EventType.MouseUp, end);
            Send(EventType.Repaint, start);
            Vector2 Pixel(int i) => (Vector2)feedback.Points[i] * h / 2 + new Vector2(Screen.width, h) / 2;
            int count = feedback.Points.Count;
            Expect(count > 3 && Vector2.Distance(Pixel(0), end) < .1f && Vector2.Distance(Pixel(count - 1), start) < .1f
                && Enumerable.Range(0, count).Min(i => Vector2.Distance(Pixel(i), corner)) < h * .02f,
                "down, bend and release in one frame");
            Debug.Log($"PROBE_INPUT_FRAME vertices={count} start={start} corner={corner} end={end}");
            yield return Capture("pointer-one-frame", validate: false);
            feedback.Tick(start, false, false, Time.unscaledTime + .21f);
            Expect(feedback.Points.Count == 0, "single frame stroke expires");
            feedback.Clear();
        }

        IEnumerator CheckGlow()
        {
            feedbackBackdrop = Color.black;
            int w = Screen.width, h = Screen.height;
            foreach (bool edge in new[] { false, true })
            {
                string key = edge ? "edge" : "offset";
                var p = edge ? new Vector2(w - 4, 8) : new Vector2(w * .29f, h * .73f);
                feedback.Tick(p, true, true, 0);
                feedback.Tick(p, false, true, .08);
                feedback.GlowEnabled = false;
                yield return Capture("glow-" + key + "-before", validate: false);
                var before = ReadFrame();
                feedback.GlowEnabled = true;
                yield return Capture("glow-" + key, validate: false);
                var after = ReadFrame();
                int near = 0, far = 0;
                var a = before.GetPixels32();
                var b = after.GetPixels32();
                for (int i = 0; i < a.Length; i++)
                {
                    if (b[i].b - a[i].b <= 12) continue;
                    float d = (new Vector2(i % w + .5f, i / w + .5f) - p).magnitude;
                    if (d < h * .16f) near++;
                    if (d > h * .35f) far++;
                }
                Destroy(before);
                Destroy(after);
                Debug.Log($"PROBE_GLOW {key} near={near} far={far}");
                Expect(near > 100 && far == 0, "localized glow " + key);
                feedback.Clear();
            }
        }

        IEnumerator CheckPointerPath()
        {
            feedbackBackdrop = new Color32(40, 59, 85, 255);
            yield return Capture("pointer-before", validate: false);
            var start = new Vector2(.3f * Screen.width, .5f * Screen.height);
            feedback.Tick(start, true, true, 0);
            feedback.Tick(start, false, true, .07);
            yield return Capture("pointer-press", validate: false);
            var frame = ReadFrame();
            var pixels = frame.GetPixels32();
            int bright = pixels.Count(p => p.r > 195 && p.g > 195 && p.b > 195);
            int sky = pixels.Count(p => p.b > 190 && p.r + 35 < p.b);
            Destroy(frame);
            Expect(feedback.TriangleCount == 4 && bright > 5 && sky > 20, "white fragments and blue pulse");
            Debug.Log($"PROBE_BURST triangles={feedback.TriangleCount} white={bright} sky={sky}");
            var drag = start + Vector2.right * (Screen.height * .25f);
            feedback.Tick(drag, false, true, .09);
            Expect(feedback.TriangleCount == 6, "two more fragments over a quarter screen height");
            feedback.Tick(drag, false, false, .11);
            feedback.Tick(drag, false, false, .52);
            Expect(feedback.TriangleCount == 4, "drag fragments expire before initial burst");
            feedback.Tick(drag, false, false, .72);
            Expect(!feedback.Active && feedback.TriangleCount == 0, "pulse expires");
            feedback.Clear();
            feedback.Tick(start, true, true, Time.unscaledTimeAsDouble);
            var point = start;
            for (int sample = 1; sample <= 14; sample++)
            {
                point = start + Vector2.Scale(new Vector2(Screen.width, Screen.height),
                    new Vector2(sample / 32f, .17f * Mathf.Sin(sample * .24f)));
                feedback.Tick(point, false, true, Time.unscaledTime);
                yield return null;
            }
            int positions = feedback.Points.Count;
            yield return Capture("pointer-trail", validate: false);
            float deadline = Time.unscaledTime + 2;
            while (feedback.Active && Time.unscaledTime < deadline)
            {
                feedback.Tick(point, false, false, Time.unscaledTime);
                yield return null;
            }
            Expect(!feedback.Active && feedback.Points.Count == 0, "released stroke expires");
            yield return Capture("pointer-after", validate: false);
            feedback.TrailOnly = true;
            yield return CheckTrailTurn(start);
            yield return CheckSparsePath(start);
            yield return CheckPointerEvents(start);
            feedback.TrailOnly = false;
            yield return CheckTouchColor(start);
            yield return CheckGlow();
            feedbackBackdrop = null;
            Expect(positions > 1 && !feedback.Active && feedback.Points.Count == 0, "pointer path");
            Debug.Log($"PROBE_POINTER_PATH positions={positions} released={!feedback.Active}");
        }

        IEnumerator CheckAozoraCursor()
        {
            var arrow = cursor.Arrow;
            var pixels = arrow.GetPixels32();
            Color32 At(int x, int y) => pixels[(31 - y) * 32 + x];
            bool local = arrow.name == "Local Arrow";
            var tip = LocalCursor.Hotspot;
            Expect(cursor.Enabled && arrow.width == 32 && arrow.height == 32 && tip == new Vector2(2, 1),
                "cursor size and hotspot");
            if (!local)
            {
                var sky = At(5, 8);
                var lilac = At(16, 17);
                Expect(At(2, 1).a > 220 && At(2, 1).r > 210 && At(31, 31).a == 0 &&
                    At(23, 6).a == 0 && At(15, 26).a == 0 && At(2, 26).a == 255 &&
                    sky.a == 255 && sky.g > 210 && sky.b > sky.r + 70 &&
                    lilac.a == 255 && lilac.b > 235 && lilac.r > lilac.g + 15 &&
                    pixels.Any(p => p.a > 0 && p.a < 255), "static gradient, left edge and white tip");
            }
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var digest = sha.ComputeHash(arrow.GetRawTextureData());
                Debug.Log($"PROBE_CURSOR_IMAGE local={local} sha256={System.BitConverter.ToString(digest).Replace("-", "")}");
            }
            cursor.Tick(true);
            for (int i = 0; i < 15; i++)
            {
                yield return null;
                cursor.Tick(true);
                Expect(cursor.Applied && cursor.Arrow == arrow, "stable custom cursor");
            }
            cursor.SetEnabled(false);
            cursor.Tick(true);
            Expect(!cursor.Applied, "disabled pointer stays off");
            cursor.SetEnabled(true);
            cursor.Tick(true);
            Expect(cursor.Applied, "re-enable arrow");
            cursor.Tick(false);
            Expect(!cursor.Applied, "restore system cursor");
            Debug.Log($"PROBE_AOZORA_CURSOR size={arrow.width} hotspot={tip.x},{tip.y} restored={!cursor.Applied}");
        }

        IEnumerator CheckFeedback()
        {
            if (!surface) yield return CheckAozoraCursor();
            Expect(feedback.Ready, "pointer shader available");
            var origin = new Vector2(Screen.width * .22f, Screen.height * .42f);
            var target = origin + new Vector2(Screen.height * .25f, Screen.height * .1f);
            double frozen = current.Actor.Elapsed;
            feedback.Tick(origin, true, true, 0);
            Expect(feedback.Active, "feedback down");
            feedback.Tick(target, false, true, .09);
            Expect(feedback.Points.Count >= 2, "trail follows a drag");
            if (!surface) yield return Capture("feedback-drag");
            feedback.Tick(target, false, false, .1);
            feedback.Tick(target, false, false, .32);
            Expect(feedback.Active && feedback.Points.Count == 0, "trail expires before sparks");
            if (!surface) yield return Capture("feedback-sparks");
            feedback.Tick(target, true, true, Time.unscaledTimeAsDouble);
            Expect(feedback.Active && feedback.Points.Count == 0, "press resets the effect");
            feedback.Tick(target, false, false, Time.unscaledTimeAsDouble);
            if (!surface) yield return Capture("feedback-over-ui");
            float deadline = Time.unscaledTime + 2;
            while (feedback.Active && Time.unscaledTime < deadline)
            {
                feedback.Tick(target, false, false, Time.unscaledTime);
                yield return null;
            }
            Expect(!feedback.Active && feedback.Points.Count == 0
                && current.Actor.Elapsed == frozen && skipPrompt, "feedback expires while paused");
            if (!surface)
            {
                var dark = new Vector2(Screen.width * .78f, Screen.height * .32f);
                feedback.Tick(dark, true, true, Time.unscaledTime);
                yield return new WaitForSecondsRealtime(.08f);
                var end = dark + new Vector2(Screen.height * .22f, Screen.height * .08f);
                feedback.Tick(end, false, true, Time.unscaledTime);
                yield return null;
                yield return Capture("feedback-dark");
            }
            feedback.Tick(origin, true, true, Time.unscaledTime);
            feedback.Clear();
            feedback.Tick(target, false, true, Time.unscaledTime);
            Expect(!feedback.Active, "focus loss cancels tracking");
            Debug.Log($"PROBE_FEEDBACK size={Screen.width}x{Screen.height} paused={AudioListener.pause} active={feedback.Active}");
        }

        IEnumerator CheckMaterialMotion(bool hold)
        {
            string label = hold ? "hold" : "material";
            Color32[] previous = null;
            float start = Time.unscaledTime;
            int peak = 0, total = 0, blue = 0;
            for (int i = 0; i <= (hold ? 1 : 5); i++)
            {
                do { yield return new WaitForEndOfFrame(); }
                while (Time.unscaledTime - start < i);
                var frame = ReadFrame();
                var pixels = frame.GetPixels32();
                var suffix = i == 0 ? "start" : i == 1 ? "end" : i.ToString();
                File.WriteAllBytes(Path.Combine(check, label + "-" + suffix + ".png"), frame.EncodeToPNG());
                Destroy(frame);
                if (previous != null)
                {
                    int changed = 0;
                    for (int j = 0; j < pixels.Length; j++)
                    {
                        int x = j % Screen.width, y = Screen.height - 1 - j / Screen.width;
                        if ((x >= 406 && x < 874 && y >= 220 && y < 502) || (x < 200 && y > 520)) continue;
                        var a = previous[j];
                        var b = pixels[j];
                        bool blueChanged = Mathf.Abs(a.b - b.b) > 10;
                        if (blueChanged) blue++;
                        if (blueChanged || Mathf.Abs(a.r - b.r) > 10 || Mathf.Abs(a.g - b.g) > 10) changed++;
                    }
                    total += changed;
                    peak = Mathf.Max(peak, changed);
                    Debug.Log($"PROBE_SHADER sample={label} step={i} changed={changed}");
                }
                previous = pixels;
            }
            Expect(hold ? peak == 0 : peak > 1000, "notice material motion " + label);
            if (!hold)
            {
                // Both reference openings stay below 3% blue changes. HDR pushed them above 17%.
                var pipeline = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
                Debug.Log($"PROBE_GLOW_RANGE hdr={pipeline.supportsHDR} blue={blue} changed={total}");
                Expect(!pipeline.supportsHDR && blue * 10 < total, "opening highlight range");
            }
        }

        IEnumerator CheckSkipPrompt(bool sampleMotion = false)
        {
            var clocks = current.Placement.GetComponentsInChildren<ParticleSystem>(true)
                .Select(p => (effect: p, unscaled: p.main.useUnscaledTime)).ToArray();
            bool ClocksRestored() => clocks.All(c => c.effect.main.useUnscaledTime == c.unscaled);
            bool notices = Arg("--notice-test") == "yes";
            if (!notices && !surface && feedback.Ready) yield return CheckPointerPath();
            Expect(HideControls && current.Actor.Opening, "opening hides controls");
            if (notices)
            {
                testHover = Vector2.zero;
                var point = new Vector3(Screen.width / 2f, Screen.height / 2f);
                HandlePress(point, true, true, false);
                yield return new WaitForSecondsRealtime(.08f);
                Expect(!skipPrompt, "opening press waits for release");
                HandlePress(point, true, false, true);
            }
            else Talk();
            yield return new WaitForEndOfFrame();
            double frozen = current.Actor.Elapsed;
            if (notices)
            {
                // Defer PNG encoding so it cannot stall the transition during sampling.
                var frames = new List<(string name, Texture2D image)> { ("before", ReadFrame()) };
                foreach (int ms in new[] { 0, 50, 100, 200, 300 })
                {
                    do { yield return new WaitForEndOfFrame(); }
                    while (Time.unscaledTime - promptStarted < ms / 1000f);
                    frames.Add((ms.ToString(), ReadFrame()));
                    Debug.Log($"PROBE_ENTER target={ms} actual={Time.unscaledTime - promptStarted:F4}");
                }
                foreach (var frame in frames)
                {
                    File.WriteAllBytes(Path.Combine(check, "enter-" + frame.name + ".png"), frame.image.EncodeToPNG());
                    Destroy(frame.image);
                }
            }
            yield return new WaitForSecondsRealtime(.3f);
            Expect(skipPrompt && !paused && current.Actor.Elapsed == frozen && AudioListener.pause, "skip notice pauses playback");
            yield return Capture("skip-notice");
            var artwork = Resources.Load<Texture2D>("LumaDeckSkip");
            Expect(artwork && artwork.width == 384 && artwork.height == 384, "bundled skip artwork");
            if (notices)
            {
                testHover = Pixel(Deck.ConfirmButton(true));
                yield return Capture("skip-hover");
                testHover = Vector2.zero;
            }
            if (notices && (sampleMotion || current.Info.Key != "Home/10088"))
            {
                var dust = current.Placement.GetComponentsInChildren<ParticleSystem>().Where(p => p.isPlaying).ToArray();
                var times = dust.Select(p => p.time).ToArray();
                var track = current.Actor.Lead.AnimationState.GetCurrent(0);
                float pose = track.TrackTime;
                yield return Capture("dust-start");
                yield return new WaitForSecondsRealtime(1);
                yield return Capture("dust-end");
                var moving = dust.Where((p, i) => p.time != times[i]).ToArray();
                bool stopped = track.TrackTime == pose && current.Actor.Elapsed == frozen;
                Debug.Log($"PROBE_NOTICE_DUST active={dust.Length} moving={moving.Length} poseFrozen={stopped} time={frozen:F6}");
                Expect(stopped && moving.Length > 0 && clocks.All(c => c.effect.main.useUnscaledTime),
                    "only ambient particles advance under the notice");
                if (sampleMotion)
                {
                    Expect(lens.transform.position.z == 0 && lens.nearClipPlane == -10 && lens.farClipPlane == 10,
                        "scene camera depth and clipping planes");
                    for (int i = 4; i <= 9; i++)
                    {
                        do { yield return new WaitForEndOfFrame(); }
                        while (Time.unscaledTime - promptStarted < i - 1.4f);
                        CaptureFrame(i.ToString(), true, false);
                        bool held = current.Actor.Elapsed == frozen && track.TrackTime == pose && AudioListener.pause;
                        Debug.Log($"PROBE_INTERVAL at={i} delta={Time.unscaledTime - promptStarted:F6} director={current.Actor.Elapsed:F6} frozen={held}");
                        Expect(held && skipPrompt, "notice holds the director, pose and audio");
                    }
                }
                if (current.Info.Key == "Scenario/9000200002" || current.Info.Key == "Scenario/9000200003")
                {
                    // Isolate material motion from emitters, then hold both for a negative control.
                    current.Actor.SetPlaybackClocks(true, false);
                    yield return null;
                    var settled = dust.Select(p => p.time).ToArray();
                    yield return CheckMaterialMotion(false);
                    Expect(dust.Select(p => p.time).SequenceEqual(settled) && track.TrackTime == pose
                        && current.Actor.Elapsed == frozen, "material clock independent of particles and pose");
                    Pause();
                    yield return new WaitForSecondsRealtime(.2f);
                    yield return CheckMaterialMotion(true);
                    Pause();
                }
            }
            if (!notices) yield return CheckFeedback();
            {
                var saved = deck.Strings;
                var before = LoadedBundles();
                foreach (string locale in new[] { "zh", "zh-TW", "ja", "en" })
                {
                    deck.Strings = UiStrings.Load(locale);
                    var text = deck.Strings;
                    var popup = "Notice";
                    string message = text.Get(popup, "SkipIntro", null);
                    Debug.Log($"PROBE_LOCALE code={locale} tables={text.TableCount} entries={text.Count} prompt={message}");
                    Expect(text.Locale == locale && !string.IsNullOrWhiteSpace(message) &&
                        text.Get(popup, "Title", null) != null &&
                        text.Get(popup, "Cancel", null) != null &&
                        text.Get(popup, "Confirm", null) != null, "localized notice " + locale);
                    Expect(text.Get("Guide", "Tip7", null) != null, "localized guide " + locale);
                    Expect(before.SetEquals(LoadedBundles()), "locale switch is self-contained " + locale);
                    if (!surface)
                    {
                        yield return null;
                        yield return Capture("notice-" + locale);
                    }
                }
                deck.Strings = saved;
            }
            Talk();
            Expect(skipPrompt && current.Actor.Opening, "dialog captures further taps");
            var gap = Pixel(new Vector2(Deck.NoticeBox.center.x,Deck.DeclineButton.center.y));
            if (notices)
            {
                yield return ClickPanel(gap);
                testHover = Pixel(Deck.ConfirmButton(true));
                yield return PanelEvent(EventType.MouseDown, testHover.Value);
                yield return Capture("skip-pressed");
                testHover = Pixel(Deck.DeclineButton);
                yield return Capture("skip-drag-out");
                yield return PanelEvent(EventType.MouseUp, testHover.Value);
                testHover = Vector2.zero;
                Expect(skipPrompt && current.Actor.Elapsed == frozen, "gap and dragged release keep prompt");
                if (current.Info.Key is "Home/10088" or "Scenario/9000200001")
                {
                    bool flipped = current.View.Flipped;
                    Expect(!ViewShortcut(KeyCode.E) && !ViewShortcut(KeyCode.M) && !ViewShortcut(KeyCode.R) &&
                        !editing && current.View.Flipped == flipped,"skip dialog isolates all view shortcuts");
                    bool tapsEnabled = current.Enabled(Stage.Option.Tap);
                    var tap = Control(4);
                    Expect(deck.Blocks(new Vector2(tap.x, Screen.height - tap.y)), "scene options under dialog");
                    yield return ClickPanel(tap);
                    Expect(skipPrompt && current.Actor.Elapsed == frozen && AudioListener.pause &&
                        current.Enabled(Stage.Option.Tap) == tapsEnabled && !deck.Popup,
                        "toolbar behind dialog cannot resume playback");
                    Debug.Log("PROBE_NOTICE_EDIT " + current.Info.Key);
                }
                yield return ClickPanel(Pixel(Deck.DeclineButton));
            }
            else ResolveSkip(false);
            yield return new WaitForSecondsRealtime(.2f);
            Expect(!skipPrompt && current.Actor.Opening && current.Actor.Elapsed > frozen && !AudioListener.pause, "cancel resumes opening");
            Expect(ClocksRestored(), "cancel restores particle clocks");
            Pause();
            if (notices)
            {
                yield return new WaitForSecondsRealtime(.36f);
                double at = current.Actor.Elapsed;
                var pausedParticles = current.Placement.GetComponentsInChildren<ParticleSystem>().Where(p => p.isPlaying).ToArray();
                var pausedTimes = pausedParticles.Select(p => p.time).ToArray();
                Vector3 center = new Vector3(Screen.width / 2f, Screen.height / 2f);
                HandlePress(center, true, true, false);
                yield return null;
                Expect(!skipPrompt, "paused opening waits for release");
                HandlePress(center, true, false, true);
                Debug.Log($"PROBE_PAUSED_PRESS prompt={skipPrompt} paused={paused} frozen={current.Actor.Elapsed == at}");
                Expect(skipPrompt && paused && current.Actor.Elapsed == at, "paused opening tap shows prompt");
                yield return new WaitForSecondsRealtime(.36f);
                Expect(clocks.All(c => !c.effect.main.useUnscaledTime) && pausedParticles.Select(p => p.time).SequenceEqual(pausedTimes),
                    "manual pause holds particles under the notice");
                yield return Capture("skip-paused");
                yield return ClickPanel(Pixel(Deck.NoticeClose));
                Expect(!skipPrompt && current.Actor.Opening, "close button while paused");
                Talk();
                yield return PanelEvent(EventType.MouseDown, Pixel(Deck.ConfirmButton(true)));
                yield return PanelKey(KeyCode.Escape);
                yield return PanelEvent(EventType.MouseUp, Pixel(Deck.ConfirmButton(true)));
                Expect(!skipPrompt && paused && current.Actor.Opening && current.Actor.Elapsed == at &&
                    GUIUtility.hotControl == 0,"Escape cancels pending press without resuming");
                Debug.Log($"PROBE_MODAL_ESCAPE paused={paused} frozen={current.Actor.Elapsed == at} capture={GUIUtility.hotControl}");
            }
            else
            {
                Talk();
                Expect(skipPrompt, "paused opening accepts skip command");
                ResolveSkip(false);
            }
            Expect(paused && AudioListener.pause && Time.timeScale == 0, "cancel preserves manual pause");
            Pause();
            Talk();
            yield return new WaitForSecondsRealtime(.2f);
            if (notices)
            {
                yield return ClickPanel(Pixel(Deck.ConfirmButton(true)));
                testHover = null;
            }
            else ResolveSkip(true);
            Expect(!skipPrompt && !current.Actor.Opening && !HideControls && !AudioListener.pause, "confirm skips opening");
            Expect(ClocksRestored(), "confirm restores particle clocks");
            if (notices)
            {
                float first = deck.Shift;
                yield return new WaitForSecondsRealtime(.35f);
                Debug.Log($"PROBE_PAUSED_DOCK first={first:F3} settled={deck.Shift:F3}");
                Expect(first > 0 && deck.Shift == 0, "dock enters after resuming and skipping opening");
                if (current.Info.Key == "Home/10088" && !sampleMotion)
                {
                    Replay();
                    yield return new WaitForSecondsRealtime(.25f);
                    Pause();
                    Talk();
                    yield return null;
                    Expect(skipPrompt && paused && current.Actor.Opening,"replay restores opening");
                    yield return ClickPanel(Pixel(Deck.ConfirmButton(true)));
                    double afterSkip = current.Actor.Elapsed;
                    yield return new WaitForSecondsRealtime(.2f);
                    Expect(!skipPrompt && paused && !current.Actor.Opening && AudioListener.pause &&
                        current.Actor.Elapsed == afterSkip,"skip preserves manual pause");
                    Debug.Log($"PROBE_NOTICE_CONFIRM paused={paused} frozen={current.Actor.Elapsed == afterSkip}");
                    Pause();
                }
            }
            Debug.Log($"PROBE_SKIP frozen={frozen:F3} confirmed={current.Actor.Elapsed:F3}");
        }

        IEnumerator CheckParticleEvents()
        {
            var actor = current.Actor;
            var state = actor.Lead.AnimationState;
            var binding = actor.Lead.GetComponent<SpineEventToggleObjects>();
            var targets = binding ? binding.toggleObjects : null;
            if (targets == null || targets.Length != 7 || targets.Any(o => !o))
            {
                Expect(false, "fish and bubble targets");
                yield break;
            }
            var seen = new List<string>();
            void Observe(Spine.TrackEntry track, Spine.Event cue)
            {
                if (cue.Data.Name != "EnableObject" && cue.Data.Name != "DisableObject") return;
                bool on = cue.Data.Name == "EnableObject";
                int n = cue.Int;
                seen.Add((on ? "+" : "-") + n);
                Expect(targets[n].activeInHierarchy == on, "particle event " + n);
                Debug.Log($"PROBE_PARTICLE animation={track.Animation.Name} index={n} at={cue.Time:F3} enabled={on}");
            }
            state.Event += Observe;
            Expect(targets.All(o => !o.activeSelf), "initial hidden targets");
            yield return new WaitForSeconds(7.25f);
            foreach (int n in new[] { 0, 2, 5 })
                Expect(targets[n].activeSelf && targets[n].GetComponentsInChildren<ParticleSystem>().Any(p => p.isPlaying),
                    "active particle system " + n);
            yield return Capture("fish");
            Pause();
            int events = seen.Count;
            var particles = targets[0].GetComponentsInChildren<ParticleSystem>();
            var times = particles.Select(p => p.time).ToArray();
            yield return new WaitForSecondsRealtime(.25f);
            Expect(seen.Count == events && particles.Select(p => p.time).SequenceEqual(times), "event particles paused");
            Pause();
            yield return new WaitForSeconds(29.5f);
            Expect(targets.All(o => !o.activeSelf), "idle effects end");
            for (int i = 0; i < 4; i++) { Talk(); yield return new WaitForSeconds(.1f); }
            yield return new WaitForSeconds(.75f);
            Expect(targets[4].activeSelf, "talk starts bubbles");
            yield return Capture("bubbles");
            yield return new WaitForSeconds(3.8f);
            Expect(!targets[4].activeSelf, "talk stops bubbles");
            state.Event -= Observe;
            string sequence = string.Join(",", seen);
            Debug.Log("PROBE_PARTICLES " + sequence);
            Expect(sequence == "+2,+0,+5,-2,+6,-0,-5,-6,+1,+5,+6,+3,-1,-5,-3,-6,+4,-4", "all particle event pairs");
            Replay();
            actor.Skip();
            yield return null;
            for (int i = 0; i < 4; i++) { Talk(); yield return new WaitForSeconds(.1f); }
            yield return new WaitForSeconds(.5f);
            Expect(targets[4].activeSelf, "bubble trigger after replay");
            Talk();
            yield return new WaitForSeconds(.5f);
            Expect(!targets[4].activeSelf, "interrupted talk releases bubbles");
            Replay();
            actor.Skip();
            Expect(targets.All(o => !o.activeSelf), "particle reset");
            Replay();
            var background = state.GetCurrent(4);
            yield return new WaitForSeconds(3.3f);
            Expect(actor.Opening && background?.Animation.Name == "BG_Loop_00_R" && targets[2].activeSelf,
                "background fish already swimming during opening");
            double until = Time.realtimeSinceStartupAsDouble + 30;
            while (actor.Opening && Time.realtimeSinceStartupAsDouble < until) yield return null;
            yield return new WaitForSeconds(.15f);
            var idle = state.GetCurrent(0);
            yield return new WaitForSeconds(7);
            var layer = state.GetCurrent(4);
            Debug.Log($"PROBE_NATURAL_FX main={idle?.Animation.Name}@{idle?.TrackTime:F3} sync={layer?.Animation.Name}@{layer?.TrackTime:F3}");
            Expect(!actor.Opening && idle == state.GetCurrent(0) && idle?.Animation.Name == "Idle_01" &&
                layer != null && layer == background && System.Math.Abs(layer.TrackTime - actor.Elapsed) < .15,
                "natural handoff preserves the opening background clock");
            Expect(targets[0].activeSelf && !targets[2].activeSelf && targets[5].activeSelf, "independent fish and bubble windows");
            while (actor.Elapsed < 22.8 && Time.realtimeSinceStartupAsDouble < until) yield return null;
            yield return new WaitForEndOfFrame();
            var first = FishCenter("Fish_Side_Body_17");
            var second = FishCenter("Fish_Side_Body_16");
            Debug.Log($"PROBE_SWIM time={actor.Elapsed:F5} first={first:F4} second={second:F4}");
            Expect(Vector2.Distance(first, new Vector2(.26f, .85f)) < .04f &&
                Vector2.Distance(second, new Vector2(.375f, .695f)) < .04f, "both striped fish pass the hand");
            yield return Capture("natural-fish");

            Vector2 FishCenter(string name)
            {
                var slot = actor.Lead.Skeleton.FindSlot(name);
                if (slot == null || slot.A <= 0) return Vector2.zero;
                var xy = new float[slot.Attachment is Spine.VertexAttachment v ? v.WorldVerticesLength : 8];
                if (slot.Attachment is Spine.VertexAttachment mesh) mesh.ComputeWorldVertices(slot, xy);
                else if (slot.Attachment is Spine.RegionAttachment image) image.ComputeWorldVertices(slot, xy, 0);
                else return Vector2.zero;
                var bounds = new Bounds(new Vector3(xy[0], xy[1]), Vector3.zero);
                for (int i = 2; i < xy.Length; i += 2) bounds.Encapsulate(new Vector3(xy[i], xy[i + 1]));
                return lens.WorldToViewportPoint(actor.Lead.transform.TransformPoint(bounds.center));
            }
        }

        IEnumerator CheckScenerySkip()
        {
            SetWallpaperMode(true);
            var (track, clip, phase, seed) = current.Info.Key switch
            {
                "Home/10131" => (4, "Breath_01_R", 1.5f, 1),
                "Home/10085" => (4, "star_01_R", .64f, 20),
                "Home/10055" => (3, "Train_00_R", 1f, 1),
                "Home/10110" => (3, "Butterfly_01_R", 16.7f, 1),
                _ => throw new System.ArgumentException("Unknown scenery test scene")
            };
            var frame = new WaitForEndOfFrame();
            yield return frame;
            // Pick a draw that overlaps the opening without changing the authored delay.
            UnityEngine.Random.InitState(seed);
            Replay();
            var actor = current.Actor;
            var state = actor.Lead.AnimationState;
            var layer = state.GetCurrent(track);
            if (layer?.Animation.Name != clip)
            {
                Expect(false, "missing opening scenery " + clip);
                yield break;
            }
            double deadline = Time.realtimeSinceStartupAsDouble + 35;
            while (actor.Opening && layer.TrackTime < phase && Time.realtimeSinceStartupAsDouble < deadline)
                yield return frame;
            float before = layer.TrackTime;
            Expect(actor.Opening && before >= phase && layer.WasApplied, "active scenery before skip");
            Talk();
            yield return new WaitForSecondsRealtime(.55f);
            Expect(skipPrompt && layer.TrackTime == before, "prompt freezes scenery");
            ResolveSkip(true);
            yield return new WaitForSecondsRealtime(.35f);
            var after = state.GetCurrent(track);
            Debug.Log($"PROBE_SCENERY_SKIP clip={clip} same={after == layer} before={before:F6} after={after?.TrackTime:F6} delay={after?.Delay:F6}");
            Expect(!actor.Opening && after == layer && layer.Delay == 0 && layer.TrackTime > before,
                "active scenery continues after skip");
        }

        IEnumerator CheckBlink()
        {
            var actor = current.Actor;
            var state = actor.Lead.AnimationState;
            Expect(actor.VariationCount == 1, "single random clip");
            for (int i = 0; i < 2; i++)
            {
                double since = Time.timeAsDouble;
                while (state.GetCurrent(4)?.Animation.Name != "Eye_Close_01" && Time.timeAsDouble - since < 16)
                    yield return null;
                var entry = state.GetCurrent(4);
                if (entry?.Animation.Name != "Eye_Close_01")
                {
                    Expect(false, "blink triggered");
                    yield break;
                }
                double started = Time.timeAsDouble;
                double wait = started - since;
                Expect(wait >= 3.8 && wait <= 15.2, "blink interval");
                yield return new WaitForSeconds(.15f);
                yield return Capture("blink" + i);
                if (i == 0)
                {
                    Pause();
                    yield return new WaitForEndOfFrame();
                    float frozen = entry.TrackTime;
                    yield return new WaitForSecondsRealtime(.25f);
                    Expect(entry.TrackTime == frozen, "paused blink");
                    Pause();
                    while (entry == state.GetCurrent(4) && Time.timeAsDouble - started < 2) yield return null;
                    double elapsed = Time.timeAsDouble - started;
                    Debug.Log($"PROBE_BLINK wait={wait:F3} length={elapsed:F3}");
                    Expect(System.Math.Abs(elapsed - 22d / 30) < .1 || System.Math.Abs(elapsed - 33d / 30) < .1,
                        "blink completes two or three cycles");
                }
                else
                {
                    Talk();
                    yield return new WaitForSeconds(.25f);
                    Expect(state.GetCurrent(4)?.Animation.Name != "Eye_Close_01" &&
                        state.GetCurrent(1)?.Animation.Name.StartsWith("Talk_") == true, "talk interrupts blink");
                    Debug.Log($"PROBE_INTERRUPT wait={wait:F3} talk={state.GetCurrent(1)?.Animation.Name}");
                    yield return Capture("blink-interrupted");
                }
            }
            Replay();
            yield return null;
            Expect(actor.Opening && state.GetCurrent(4) == null, "replay resets random motion");
            actor.Skip();
            // Outlast the 4–15 s timer while the gaze drag interrupts an actual blink.
            double until = Time.timeAsDouble + 16;
            while (state.GetCurrent(4)?.Animation.Name != "Eye_Close_01" && Time.timeAsDouble < until)
                yield return null;
            Expect(state.GetCurrent(4)?.Animation.Name == "Eye_Close_01", "blink before gaze");
            yield return new WaitForSeconds(.1f);
            var point = new Vector3(2, 2);
            HandlePress(point, true, true, false);
            double down = Time.timeAsDouble;
            while (Time.timeAsDouble - down < 17.5)
            {
                yield return null;
                HandlePress(point, true, false, false);
            }
            Expect(current.Pointer.Dragging && state.GetCurrent(1)?.Animation.Name == "Look_01_M" &&
                state.GetCurrent(4) == null, "gaze interrupts blink");
            HandlePress(point, true, false, true);
            double released = Time.timeAsDouble;
            Expect(state.GetCurrent(1)?.Animation.Name == "LookEnd_01_M", "gaze release");
            while (state.GetCurrent(4)?.Animation.Name != "Eye_Close_01" && Time.timeAsDouble - released < 16)
            {
                yield return null;
                HandlePress(point, true, false, false);
            }
            double after = Time.timeAsDouble - released;
            Debug.Log($"PROBE_GAZE_RESTORE hold={released-down:F4} wait={after:F4} track={state.GetCurrent(4)?.Animation.Name} restored={!current.Pointer.Target}");
            Expect(!current.Pointer.Target && state.GetCurrent(4)?.Animation.Name == "Eye_Close_01" &&
                after >= 4 && after <= 15.2, "expired blink rescheduled after gaze");
            Replay();
            yield return null;
            actor.Skip();
        }

        void CheckQueuedMix(Spine.TrackEntry first, string next)
        {
            var queued = first?.Next;
            Debug.Log($"PROBE_QUEUE scene={current.Info.Id} first={first?.Animation.Name} duration={first?.AnimationEnd:F6} next={queued?.Animation.Name} delay={queued?.Delay:F6} mix={queued?.MixDuration:F6}");
            Expect(queued?.Animation.Name == next && queued.MixDuration == 0 &&
                Mathf.Abs(queued.Delay - first.AnimationEnd) < .00001f, "explicit zero mix at full clip length " + next);
        }

        IEnumerator CheckPause()
        {
            var actor = current.Actor;
            var particles = current.Placement.GetComponentsInChildren<ParticleSystem>()
                .Where(p => p.isPlaying).ToArray();
            Pause();
            yield return new WaitForEndOfFrame();
            double at = actor.Elapsed;
            var track = actor.Lead.AnimationState.GetCurrent(0);
            float time = track?.TrackTime ?? 0;
            var swim = current.Info.Key == "Home/10005" ? current.Placement
                .GetComponentsInChildren<Spine.Unity.SkeletonAnimation>()
                .Single(r => r.name == "Hoshino_home_background").AnimationState.GetCurrent(0) : null;
            float swimTime = swim?.TrackTime ?? 0;
            var times = particles.Select(p => p.time).ToArray();
            var audio = current.Audio;
            var fx = audio.Effects;
            bool sample = !current.Info.Scenario && (current.Info.Id == 10088 || current.Info.Id == 10122);
            if (sample) yield return new WaitForSecondsRealtime(.08f);
            int bed = fx.Ambient ? fx.Ambient.timeSamples : 0;
            int bgm = audio.Music?.Current.timeSamples ?? 0;
            yield return new WaitForSecondsRealtime(.25f);
            var moved = particles.Where((p, i) => p.time != times[i]).ToArray();
            Debug.Log($"PROBE_PAUSE active={particles.Length} changed={moved.Length} timeline={actor.Elapsed - at:F6} spine={(track?.TrackTime ?? 0) - time:F6}");
            Expect(actor.Elapsed == at && (track == null || time == track.TrackTime), "pause timeline and spine");
            Expect(moved.Length == 0, "pause particles");
            if (current.Info.Key == "Home/10005")
                Expect(swim != null && swimTime > 0 && swim.TrackTime == swimTime, "fish paused");
            if (sample)
            {
                Debug.Log($"PROBE_SOUND at={at:F3} bgm={bgm}/{audio.Music?.Current.timeSamples} bed={bed}/{fx.Ambient?.timeSamples} fired={fx.Fired} peak={fx.Peak} routed={fx.Routed} mix={fx.Mix}");
                Expect(bgm > 0 && bgm == audio.Music?.Current.timeSamples, "music sample pause");
                Expect(bed > 0 && bed == fx.Ambient?.timeSamples, "ambient sample pause");
                Expect(fx.Mix == "LobbySpine" && fx.Routed == fx.Fired && fx.Fired > 0, "opening mixer routing");
                if (current.Info.Id == 10122) Expect(fx.Peak >= 2, "concurrent opening cues");
            }
            if (current.Info.Id == 9000200001)
                Expect(particles.Length > 0 && track != null, "scenario pause coverage");
            Pause();
            yield return new WaitForSecondsRealtime(.2f);
            Expect(actor.Elapsed > at && (track == null || track.TrackTime > time), "resume timeline and spine");
            if (sample)
            {
                Expect(fx.Ambient && fx.Ambient.isPlaying && fx.Ambient.timeSamples > bed, "ambient resume");
                Expect(audio.PlayingMusic && audio.Music.Current.timeSamples > bgm, "music resume");
            }
            if (swim != null) Expect(swim.TrackTime > swimTime, "fish resumed");
            if (current.Info.Id == 9000200001)
            {
                Expect(particles.Where((p, i) => p.time != times[i]).Any(), "resume particles");
                while (actor.Elapsed < actor.OpeningEnd - .18 && actor.Opening) yield return null;
                double requested = actor.Elapsed;
                Pause();
                yield return new WaitForEndOfFrame();
                double boundary = actor.Elapsed;
                var active = actor.Lead.AnimationState.GetCurrent(0);
                float frozen = active?.TrackTime ?? 0;
                yield return new WaitForSecondsRealtime(.35f);
                Debug.Log($"PROBE_BOUNDARY request={requested:F6} rendered={boundary:F6} paused={actor.Elapsed:F6} opening={actor.Opening} clip={active?.Animation?.Name}");
                Expect(actor.Opening && actor.Elapsed == boundary && active?.Animation.Name == "Start_Idle_01"
                    && active.TrackTime == frozen, "pause before idle");
                Pause();
                yield return new WaitForSecondsRealtime(.4f);
                Expect(!actor.Opening && actor.Lead.AnimationState.GetCurrent(0)?.Animation.Name == "Idle_01", "resume into idle");
                Debug.Log($"PROBE_RESUME before={boundary:F3} after={actor.Elapsed:F3}");
            }
        }

        void ReportVoiceCues()
        {
            if (current.Info.Scenario) return;
            var lead = current.Actor.Lead;
            var bindings = current.Placement.GetComponentsInChildren<SpineCharacter>(true)
                .Where(actor => actor.SkeletonAnimation == lead).ToArray();
            if (bindings.Length != 1 || bindings[0].MuteVoice) return;
            // Exclude development animations with no corresponding clip asset.
            var names = Resources.FindObjectsOfTypeAll<SpineClip>()
                .Where(clip => clip.SkeletonDataAsset == lead.skeletonDataAsset)
                .Select(clip => clip.ClipName).ToHashSet();
            foreach (var animation in lead.Skeleton.Data.Animations)
            {
                if (!names.Contains(animation.Name)) continue;
                foreach (var timeline in animation.Timelines)
                {
                    if (timeline is not Spine.EventTimeline events) continue;
                    foreach (var cue in events.Events)
                    {
                        string routed = Performance.EventKey(animation, cue);
                        if (Library.TryVoiceKey(routed, out _, out _))
                            Debug.Log(System.FormattableString.Invariant($"SPEECH_CUE {current.Info.Key} animation={animation.Name} at={(double)cue.Time:F6} key={routed}"));
                        if (cue.Data.Name != "Talk") continue;
                        string key = string.IsNullOrEmpty(cue.String) ? "-" : cue.String;
                        Debug.Log(System.FormattableString.Invariant($"VOICE_CUE {current.Info.Key} animation={animation.Name} at={(double)cue.Time:F6} key={key}"));
                    }
                }
            }
        }

        void ReportRendering()
        {
            var root = current.Placement;
            var loaders = root.GetComponentsInChildren<RenderConfigLoader>(true);
            var config = loaders.FirstOrDefault()?.cameraConfigData;
            var volumes = root.GetComponentsInChildren<Volume>(true);
            var effects = volumes.Where(v => v.sharedProfile).SelectMany(v => v.sharedProfile.components);
            int colorLayers = 0, depthLayers = 0, lensLayers = 0;
            int switches = 0;
            foreach (var v in volumes)
            {
                if (!v.sharedProfile) continue;
                foreach (var source in v.sharedProfile.components)
                {
                    if (!source) continue;
                    if (v.name == "PPV" && (source is LiftGammaGain || source is ChromaticAberration))
                    {
                        bool authored = source.active;
                        var option = source is LiftGammaGain ? Stage.Option.Grading : Stage.Option.Aberration;
                        var other = source is LiftGammaGain ? Stage.Option.Aberration : Stage.Option.Grading;
                        bool initial = current.Enabled(option);
                        bool untouched = current.Enabled(other);
                        bool running = v.enabled;
                        float weight = v.weight;
                        current.Toggle(option);
                        Expect(current.Enabled(option) != initial && source.active == authored && current.Enabled(other) == untouched
                            && v.enabled == running && v.weight == weight, "independent adjustment " + current.Info.Key + "/" + option);
                        current.Toggle(option);
                        Expect(current.Enabled(option) == initial && source.active == authored, "restore " + current.Info.Key + "/" + option);
                        switches++;
                    }
                    bool color = v.name == "PPV_C" && source is ColorAdjustments;
                    bool depth = v.name == "PPV_D" && source is DepthOfField;
                    bool distortion = v.name == "PPV_L" && source is LensDistortion;
                    if (color && source.active) colorLayers++;
                    if (depth && source.active) depthLayers++;
                    if (distortion && source.active) lensLayers++;
                    bool active = v.name == "PPV" && source is LiftGammaGain
                        || source.active && !(color || depth || distortion || source is PaniniProjection);
                    var local = v.profile.components.FirstOrDefault(x => x && x.GetType() == source.GetType());
                    Expect(local && local != source && local.active == active,
                        $"post-processing {current.Info.Key}/{v.name}/{source.name}");
                }
            }
            Expect(switches == 2, "two adjustment controls " + current.Info.Key);
            Debug.Log($"PROBE_OPTIONS {current.Info.Key} grade={current.Enabled(Stage.Option.Grading)} aberration={current.Enabled(Stage.Option.Aberration)}");
            Debug.Log($"RENDER_COLOR {current.Info.Key} suppressed={colorLayers} depth={depthLayers} lens={lensLayers}");
            int panini = effects.OfType<PaniniProjection>().Count(p => p.active && p.distance.overrideState && p.distance.value > 0);
            var camera = lens.GetUniversalAdditionalCameraData();
            bool sceneEffects = camera.renderPostProcessing && camera.volumeLayerMask.value != 0;
            Debug.Log($"RENDER_CONFIG {current.Info.Key} loaders={loaders.Length} camera={config?.name ?? "-"} setPP={(config && config.SetPostProcess ? 1 : 0)} post={(sceneEffects ? 1 : 0)} volumes={volumes.Length} effects={effects.Count()} panini={panini}");
        }

        IEnumerator CheckPictureControls()
        {
            Pause();
            yield return null;
            yield return Capture("filters-default");
            ApplySceneRendering(current.Actor.PostProcessing, SceneAA.Enhanced);
            yield return null;
            yield return Capture("filters-enhanced");
            ApplySceneRendering(current.Actor.PostProcessing, SceneAA.Off);
            yield return null;
            yield return Capture("filters-no-aa");
            var camera = lens.GetUniversalAdditionalCameraData();
            ApplySceneRendering(false, SceneAA.Off);
            Expect(!camera.renderPostProcessing, "bypass post-processing when both options are off");
            yield return null;
            yield return Capture("filters-off");
            ApplySceneRendering(false, SceneAA.Enhanced);
            Expect(camera.renderPostProcessing && camera.volumeLayerMask.value == 0 &&
                camera.antialiasing == AntialiasingMode.SubpixelMorphologicalAntiAliasing, "SMAA without scene volumes");
            yield return null;
            yield return Capture("filters-aa-only");
            ApplySceneRendering(current.Actor.PostProcessing, deck.AntiAliasing);
            current.Toggle(Stage.Option.Grading);
            yield return null;
            yield return Capture("filters-grade");
            current.Toggle(Stage.Option.Grading);
            current.Toggle(Stage.Option.Aberration);
            yield return null;
            yield return Capture("filters-aberration");
            current.Toggle(Stage.Option.Aberration);
            yield return null;
            yield return Capture("filters-restored");
            Pause();
        }

        IEnumerator CheckProjection()
        {
            var targets = new List<PaniniProjection>();
            foreach (var v in current.Placement.GetComponentsInChildren<Volume>())
                if (v.sharedProfile && v.sharedProfile.TryGet<PaniniProjection>(out var profile) &&
                    profile.active && profile.distance.overrideState && profile.distance.value > 0 &&
                    v.profile.TryGet<PaniniProjection>(out var effect))
                    targets.Add(effect);
            Pause();
            yield return null;
            yield return Capture("projection-off");
            foreach (var target in targets) target.active = true;
            yield return null;
            yield return Capture("projection-on");
            foreach (var target in targets) target.active = false;
            Debug.Log($"PROBE_PROJECTION scene={current.Info.Key} overrides={targets.Count} fov={lens.fieldOfView:F2} orthographic={lens.orthographic}");
            Pause();
        }

        void ReportIdleLayers()
        {
            foreach (var rig in current.Placement.GetComponentsInChildren<Spine.Unity.SkeletonAnimation>(true))
            {
                if (!rig.valid) continue;
                var tracks = rig.AnimationState.Tracks;
                for (int i = 0; i < tracks.Count; i++)
                {
                    var track = tracks.Items[i];
                    if (track == null) continue;
                    Debug.Log($"IDLE_TRACK {current.Info.Key} rig={rig.name} track={i} animation={track.Animation.Name} loop={(track.Loop ? 1 : 0)}");
                }
            }
        }

        void ReportMotionSounds()
        {
            var players = current.Placement.GetComponentsInChildren<MX.Audio.AudioPlayer>(true);
            var motions = current.Actor.MotionSounds().ToList();
            var key = current.Info.Key;
            int slots = players.Sum(p => p.AudioSourceDatas?.Length ?? 0);
            int keys = motions.Sum(m => m.clip.SoundKeys.Length);
            Debug.Log($"MOTION_AUDIO {key} players={players.Length} enabled={players.Count(p => p.enabled)} auto={players.Count(p => p.PlayOnEnable)} slots={slots} keys={keys}");
            foreach (var (clip, _) in motions)
            foreach (var point in clip.SoundKeys)
            {
                var sound = point.Event as MX.Audio.AnimationAudioEvent;
                var data = sound?.AudioData;
                var file = data?.AudioClips?.FirstOrDefault();
                Debug.Log(System.FormattableString.Invariant($"MOTION_CUE {key} animation={clip.ClipName} track={clip.Track} at={(double)point.Time:F6} event={sound?.name} clip={file?.name} volume={data?.Volume:F4} pitch={data?.Pitch:F4} group={data?.AudioMixerGroup?.name}"));
            }
        }

        void ReportSoundCues()
        {
            ReportRendering();
            ReportMotionSounds();
            var actor = current.Actor;
            var bed = actor.Ambient;
            var key = current.Info.Key;
            Debug.Log($"AUDIO_CATALOG {key} cues={actor.SoundClips.Count} ambient={(bed ? bed.Clip.name : "-")}");
            foreach (var clip in actor.Snapshots)
            {
                var marker = (TimeLineAudioMixerSnapshotsController)clip.asset;
                var snap = marker.AudioMixerSnapshot;
                Debug.Log(System.FormattableString.Invariant($"MIXER_CUE {key} at={clip.start:F6} default={(marker.DefaultSnapShot ? 1 : 0)} target={snap?.AudioMixerSnapshot?.name ?? "-"} duration={snap?.TimeToReach:F4}"));
            }
            foreach (var clip in actor.SoundClips)
            {
                var sound = (TimeLineAudioController)clip.asset;
                var data = sound.AudioData;
                var names = data?.AudioClips == null ? "-" : string.Join("|", data.AudioClips.Select(c => c ? c.name : "-"));
                Debug.Log(System.FormattableString.Invariant($"AUDIO_CUE {key} at={clip.start:F6} dur={clip.duration:F6} vol={data?.Volume:F4} pitch={data?.Pitch:F4} delay={data?.Delay:F4} voice={sound.VoiceId} clips={names}"));
            }
        }

#endif

        IEnumerator Verify()
        {
            Directory.CreateDirectory(check);
#if AOZORA_SPINE_TESTS
            Expect(ScenePlayback.Available, "scene module registered before startup");
            bool sweep = Arg("--sweep") == "all";
            bool gestures = Arg("--gestures") == "yes";
            bool variations = Arg("--variations") == "yes";
            bool transitions = Arg("--transitions") == "yes";
            bool mirror = Arg("--mirror") == "yes";
            string playback = Arg("--playback");
            if (Arg("--window-test") != "yes")
            {
                surface = playback == null ? new RenderTexture(960, 540, 24) : new RenderTexture(1280, 720, 24);
                lens.targetTexture = surface;
            }
            if (guideTest != null)
            {
                Expect(!surface && deck.GuideAvailable && (remember || guideTest == "flow"), "guide test needs window, UI and test profile");
                if (failures == 0) yield return CheckGuide();
            }
            else
            {
                if (Arg("--startup-test") is string phase) yield return ObserveIntro(phase);
                while (intro != null || wanted != null || pending != null) yield return null;
                if (current == null && Arg("--asset-test") == null && Arg("--resource-test") != "empty") { Application.Quit(2); yield break; }
            }

            if (guideTest != null)
            {
                Expect(guideTest == "interrupt" ? current == null && deck.GuidePage == 2 :
                    current != null && deck.GuidePage == 0, "guide final state");
            }
            else if (Arg("--resource-test") is string phaseName)
            {
                Expect(!surface && !remember && tray == null && AudioListener.volume == 0, "isolated resource check");
                if (failures == 0) yield return CheckResources(phaseName);
            }
            else if (Arg("--scenery-test") == "skip") yield return CheckScenerySkip();
            else if (Arg("--surface-test") is string page)
            {
                Expect(!surface && deck.Art.Face && AudioListener.volume == 0 && tray == null && !remember,
                    "isolated interface check");
                if (failures == 0) yield return CheckSurface(page);
            }
            else if (Arg("--music-test") is string musicPhase)
            {
                Expect(!surface && deck.Art.Face && AudioListener.volume == 0 && tray == null &&
                    (musicPhase is "write" or "restore" ? preferencePhase == "music" : !remember), "isolated music window");
                if (failures == 0) yield return CheckMusicWindow(musicPhase);
            }
            else if (Arg("--management-test") is string management)
            {
                Expect(!surface && deck.Art.Face && AudioListener.volume == 0 && tray == null &&
                    (management is "write" or "restore" or "recover" or "restart" ? preferencePhase == "management" : !remember), "isolated management window");
                if (failures == 0) yield return CheckManagement(management);
            }
            else if (Arg("--startup-test") is string startup)
            {
                Expect(!surface && AudioListener.volume == 0 && deck.Art.Face && deck.ApplyLogin == null &&
                    (startup is "write" or "restore" ? preferencePhase == "startup" : !remember), "isolated startup window");
                if (failures == 0) yield return CheckStartup(startup);
            }
            else if (Arg("--wallpaper-test") is string wall)
            {
                Expect(!surface && AudioListener.volume == 0 && deck.Art.Face && !desktop.Active &&
                    (wall is "write" or "restore" ? preferencePhase == "wallpaper" : !remember), "isolated wallpaper check");
                if (failures == 0) yield return CheckWallpaper(wall);
            }
            else if (Arg("--graphics-test") is string graphics)
            {
                Expect(!surface && AudioListener.volume == 0 && deck.Art.Face &&
                    (graphics == "flow" ? !remember : preferencePhase == "graphics"), "isolated graphics window");
                if (failures == 0) yield return CheckGraphics(graphics);
            }
            else if (Arg("--coverage-test") == "yes")
            {
                Expect(!surface && !remember && AudioListener.volume == 0, "isolated coverage window");
                if (failures == 0) yield return CheckCoverage();
            }
            else if (Arg("--asset-test") is string assets)
            {
                Expect(!surface && !remember && AudioListener.volume == 0 && deck.Art.Face &&
                    (assets == "NoLibrary" ? library == null && current == null && deck.Reporting : library != null), "isolated asset window");
                if (failures == 0) yield return CheckAssets(assets);
            }
            else if (Arg("--selector-test") is string selector)
            {
                Expect(!surface && deck.Art.Face && (selector == "flow" || preferencePhase == "selector"),
                    "selector test requires window, interface assets and isolated preferences");
                if (failures == 0) yield return CheckSelector(selector);
            }
            else if (Arg("--preference-test") != null)
            {
                Expect(preferencePhase != null && remember, "dedicated preference check build required");
                if (preferencePhase != null) yield return CheckPreferences();
            }
            else if (Arg("--view-test") == "yes")
            {
                Expect(!surface && deck.Art.Face, "view test requires a window with a system font");
                yield return CheckView();
            }
            else if (Arg("--loading-test") == "cancel") yield return CheckLateCancel();
            else if (Arg("--loading-test") == "yes")
            {
                Expect(!surface && deck.Art.Face, "loading test requires a window with a system font");
                yield return CheckLoading();
            }
            else if (Arg("--notice-test") == "yes")
            {
                Expect(!surface && AudioListener.volume == 0 && deck.Art.Face, "isolated notice window");
                bool motion = Arg("--notice-motion") == "yes";
                double at = current.Info.Key switch { "Home/10088" when !motion => .55, "Scenario/9000200001" => 3, _ => 1.3 };
                while (current.Actor.Opening && current.Actor.Elapsed < at) yield return null;
                yield return CheckSkipPrompt(motion);
            }
            else if (Arg("--pointer-test") is "yes" or "cursor")
            {
                Expect(!surface && feedback.Ready, "pointer test requires a window and cursor shader");
                Debug.Log($"PROBE_POINTER_SHADER ready={feedback.Ready}");
                yield return new WaitForSecondsRealtime(.55f);
                if (Arg("--pointer-test") == "cursor") yield return CheckSkipPrompt();
                else
                {
                    yield return CheckAozoraCursor();
                    yield return CheckPointerPath();
                }
            }
            else if (Arg("--dock-test") == "natural")
            {
                Expect(!surface && !remember && deck.Art.Face && current.Info.Key == "Home/10088" &&
                    current.Actor.Opening && AudioListener.volume == 0 && Screen.width == 1280 && Screen.height == 720,
                    "natural dock fixture");
                if (failures == 0) yield return CheckNaturalDock();
            }
            else if (Arg("--dock-test") == "widths")
            {
                Expect(!surface && !remember && deck.Art.Face && current.Info.Key == "Home/10088", "dock width fixture");
                if (failures == 0) yield return CheckDockWidths();
            }
            else if (Arg("--dock-test") == "yes")
            {
                Expect(!surface && deck.Art.Face, "dock test requires a window with a system font");
                current.Actor.Skip();
                yield return new WaitForSecondsRealtime(.55f);
                yield return CheckDock();
                yield return CheckPanels();
            }
            else if (Arg("--touch-test") == "tail") yield return CheckVoiceTail();
            else if (Arg("--touch-test") == "yes") yield return CheckTouch();
            else if (Arg("--dialog-test") == "routing") yield return CheckVoiceRouting();
            else if (Arg("--dialog-test") == "translated") yield return CheckTranslatedCues();
            else if (Arg("--dialog-test") == "cues") yield return CheckCaptionCues();
            else if (Arg("--dialog-test") == "actions") yield return CheckCaptionActions();
            else if (Arg("--dialog-test") is "segments" or "localized") yield return CheckCaptionSegments(Arg("--dialog-test") == "localized");
            else if (Arg("--dialog-test") == "captions") yield return CheckCaptionWindow();
            else if (Arg("--dialog-test") == "motion") yield return CheckDialogueEffects();
            else if (Arg("--dialog-test") == "story") yield return CheckStory();
            else if (Arg("--dialog-test") == "yes") yield return CheckDialog();
            else if (transitions && !sweep)
            {
                current.Actor.Skip();
                yield return null;
                yield return CheckTalkMix();
            }
            else if (gestures && !sweep)
            {
                current.Actor.Skip();
                yield return null;
                yield return null;
                ReportZones();
                yield return CheckAllZones();
            }
            else if (playback != null) yield return CheckPlayback(playback);
            else if (sweep)
            {
                Application.targetFrameRate = -1;
                var natural = new HashSet<string>((Arg("--natural") ?? "").Split(',', System.StringSplitOptions.RemoveEmptyEntries));
                foreach (var item in library.Scenes)
                {
                    if (current.Info != item) Request(item);
                    while (pending != null) yield return null;
                    Expect(current.Info == item, "load " + item.Id);
                    if (current.Info != item) continue;
                    ReportSoundCues();
                    ReportVoiceCues();
                    ReportZones();
                    if (!item.Scenario && natural.Remove(item.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)))
                    {
                        Application.targetFrameRate = 60;
                        var actor = current.Actor;
                        double limit = Time.realtimeSinceStartupAsDouble + actor.OpeningEnd + 30;
                        while (actor.Opening && Time.realtimeSinceStartupAsDouble < limit) yield return null;
                        Expect(!actor.Opening, "natural handoff " + item.Key);
                        Debug.Log($"PROBE_HANDOFF {item.Key} time={actor.Elapsed:F6} expected={actor.OpeningEnd:F6}");
                    }
                    else if (current.Actor.Opening) current.Actor.Skip();
                    else
                    {
                        // Some stories open directly on an idle track under a one-second fade.
                        double deadline = Time.realtimeSinceStartupAsDouble + 5;
                        while (current.Actor.Elapsed < 1.05 && Time.realtimeSinceStartupAsDouble < deadline)
                            yield return null;
                        Expect(current.Actor.Elapsed >= 1.05, "idle timeline advances");
                    }
                    yield return null;
                    yield return null;
                    ReportIdleLayers();
                    yield return Capture("sample", false);
                    if (mirror) CheckMirror();
                    if (variations) yield return CheckVariations();
                    if (transitions) yield return CheckTalkMix();
                    if (gestures)
                    {
                        Application.targetFrameRate = 60;
                        yield return CheckAllZones();
                    }
                    Application.targetFrameRate = -1;
                }
                Expect(natural.Count == 0, "absent natural handoffs " + string.Join(",", natural));
            }
            else
            {
                ReportSoundCues();
                bool testLevels = Arg("--audio-test") == "yes";
                if (testLevels) deck.Levels[3] = .75f;
                current.Audio.EnableSound(true);
                yield return new WaitForSecondsRealtime(1);
                if (testLevels) CheckSceneLevels();
                yield return Capture("intro");
                yield return CheckPause();
                if (current.Info.Id is 10060 or 16018 or 16020) CheckMixerOrder();
                if (!current.Info.Scenario && current.Info.Id == 10088) yield return CheckSkipPrompt();
                else if (current.Info.Key == "Home/20007") yield return CheckTriangleOverlap();
                else if (current.Info.Key is "Scenario/9000200001" or "Home/10139")
                {
                    double deadline = Time.realtimeSinceStartupAsDouble + 30;
                    while (current.Actor.Opening && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                    Expect(!current.Actor.Opening && current.Actor.Lead.AnimationState.GetCurrent(0)?.Animation.Name == "Idle_01",
                        "scene enters idle naturally");
                }
                else current.Actor.Skip();
                if (!current.Info.Scenario && current.Info.Id == 26016) yield return CheckPendingPress();
                if (!current.Info.Scenario && current.Info.Id == 10122) yield return CheckBlink();
                if (!current.Info.Scenario && current.Info.Id == 10124) yield return CheckIdleLight();
                if (!current.Info.Scenario && current.Info.Id == 10139) yield return CheckRandomLayers();
                if (!current.Info.Scenario && current.Info.Id == 10072) yield return CheckParticleEvents();
                if (!current.Info.Scenario && (current.Info.Id == 10005 || current.Info.Id == 10055))
                    yield return CheckIdleSounds();
                if (!current.Info.Scenario && (current.Info.Id == 10000 || current.Info.Id == 20000 || current.Info.Id == 10081))
                    yield return CheckMotionSounds();
                yield return new WaitForSecondsRealtime(.35f);
                yield return Capture("idle");
                if (current.Info.Id == 10088) yield return CheckDock();
                if (current.Info.Id is 10088 or 10001 or 20005 or 5200001) yield return CheckPictureControls();
                if (current.Info.Id == 10088 || current.Info.Id == 10122 || current.Info.Id == 5200001 || current.Info.Id == 9000200001)
                    yield return CheckProjection();
                if (current.Info.Id == 10088)
                    Expect(current.Audio.Effects.Fired == 0 && current.Audio.Effects.Mix == "DefaultMix", "skip cancels effects");
                if (current.Info.Id is 5200001 or 9000200001)
                {
                    yield return CheckEmptyBodyTap(.5f, .45f);
                    if (current.Info.Id == 5200001)
                    {
                        yield return new WaitForSecondsRealtime(1.2f);
                        yield return Capture("after-tap");
                        yield return CheckEmptyBodyTap(462f / 854, 1 - 187f / 480);
                        yield return CheckEmptyBodyTap(.1f, .5f);
                        current.Toggle(Stage.Option.Tap);
                        yield return CheckEmptyBodyTap(.5f, .45f);
                        current.Toggle(Stage.Option.Tap);
                        yield return CheckEmptyBodyTap(.5f, .45f);
                        yield return CheckEmptyBodyTap(.5f, .45f);
                        Expect(current.Actor.Lead.AnimationState.GetCurrent(1) == null, "story taps leave dialogue idle");
                    }
                    UserTalk();
                }
                else Talk();
                if (current.Info.Id == 9000200001)
                {
                    var actor = current.Actor;
                    var state = actor.Lead.AnimationState;
                    var entry = state.GetCurrent(1);
                    var idle = state.GetCurrent(0);
                    const float cueTime = 35 / 30f;
                    int audioKeys = 0, talkKeys = 0;
                    void ObserveStory(Spine.TrackEntry track, Spine.Event cue)
                    {
                        if (track != entry) return;
                        if (cue.Data.Name == "Audio/Main_90002000_001") audioKeys++;
                        else if (cue.Data.Name == "Talk" && cue.String == "Main_90002000_001") talkKeys++;
                        else return;
                        Expect(Mathf.Abs(cue.Time - cueTime) < .0001f && track.TrackTime >= cue.Time && !paused,
                            "story key crosses at normal speed after resume");
                    }
                    state.Event += ObserveStory;
                    yield return new WaitForSeconds(.25f);
                    Expect(entry?.Animation.Name == "Talk_01_M" && idle?.Animation.Name == "Idle_01",
                        "story command after natural opening");
                    Pause();
                    yield return new WaitForEndOfFrame();
                    float frozen = entry?.TrackTime ?? 0, baseTime = idle?.TrackTime ?? 0;
                    double director = actor.Elapsed;
                    UserTalk();
                    // Hold longer than the time remaining to the paired keys.
                    yield return new WaitForSecondsRealtime(1.2f);
                    float stopped = entry?.TrackTime ?? 0;
                    Expect(entry != null && entry == state.GetCurrent(1) && frozen == stopped && frozen < cueTime &&
                        idle != null && idle == state.GetCurrent(0) && idle.TrackTime == baseTime && actor.Elapsed == director &&
                        AudioListener.pause && audioKeys == 0 && talkKeys == 0, "story command and keys held during pause");
                    Pause();
                    double until = Time.realtimeSinceStartupAsDouble + 4;
                    while (entry != null && entry == state.GetCurrent(1) && entry.TrackTime < cueTime + .15f &&
                        Time.realtimeSinceStartupAsDouble < until) yield return null;
                    Expect(entry != null && entry == state.GetCurrent(1) && entry.TrackTime >= cueTime &&
                        idle != null && idle == state.GetCurrent(0) && idle.TrackTime > baseTime && actor.Elapsed > director &&
                        Time.timeScale == 1 && !AudioListener.pause, "story resumes the same line and idle");
                    Expect(audioKeys == 1 && talkKeys == 1, "story emits both keys exactly once");
                    Debug.Log($"PROBE_STORY_RESUME before={frozen:F4} paused={stopped:F4} resumed={entry?.TrackTime:F4}");
                    Pause();
                    yield return new WaitForSecondsRealtime(.2f);
                    Pause();
                    yield return new WaitForSecondsRealtime(.25f);
                    state.Event -= ObserveStory;
                    Expect(audioKeys == 1 && talkKeys == 1, "second story resume does not replay keys");
                    Debug.Log($"PROBE_STORY_KEYS audio={audioKeys} talk={talkKeys} idle={baseTime:F4}->{idle?.TrackTime:F4} director={director:F4}->{actor.Elapsed:F4}");
                }
                if (current.Info.Scenario && current.Info.Id == 6100001)
                {
                    var actor = current.Actor;
                    var state = actor.Lead.AnimationState;
                    var early = state.GetCurrent(0);
                    Expect(early?.Animation.Name == "Idle_01" && !early.Loop, "director owns the initial non-looping clip");
                    yield return new WaitForSeconds(20);
                    var late = state.GetCurrent(0);
                    Debug.Log($"PROBE_IDLE_END director={actor.Elapsed:F3} animation={late?.Animation.Name} time={late?.TrackTime:F3} speed={late?.TimeScale:F2} loop={late?.Loop}");
                    Expect(late == early && late?.Loop == true && late.TrackTime > late.AnimationEnd,
                        "idle-only director hands the track back without a reset");
                    float local = late?.AnimationTime ?? 0;
                    yield return Capture("after-director");
                    yield return new WaitForSeconds(.25f);
                    Expect(late != null && Mathf.Abs(late.AnimationTime - local) > .15f,
                        "idle animation advances beyond director duration");
                }
                if (current.Info.Id == 5200001)
                {
                    yield return new WaitForSecondsRealtime(.2f);
                    var firstLine = current.Actor.Lead.AnimationState.GetCurrent(1);
                    Expect(firstLine?.Animation.Name == "Talk_01_M", "scenario command starts first line");
                    CheckQueuedMix(firstLine, "Talk_02_M");
                    yield return Capture("first");
                    var queued = firstLine?.Next;
                    float delay = queued?.Delay ?? 0;
                    float previous = 0;
                    double deadline = Time.realtimeSinceStartupAsDouble + 2;
                    while (firstLine != null && current.Actor.Lead.AnimationState.GetCurrent(1) == firstLine &&
                        Time.realtimeSinceStartupAsDouble < deadline)
                    {
                        previous = firstLine.TrackTime;
                        yield return null;
                    }
                    float overshoot = queued?.TrackTime ?? -1;
                    Debug.Log($"PROBE_STORY_HANDOFF previous={previous:F6} delay={delay:F6} follow={overshoot:F6} frame={Time.deltaTime:F6}");
                    Expect(queued != null && current.Actor.Lead.AnimationState.GetCurrent(1) == queued &&
                        Mathf.Abs(previous + Time.deltaTime - delay - overshoot) < .002f,
                        "carry frame remainder into automatic loop");
                }
                yield return new WaitForSecondsRealtime(1.5f);
                yield return Capture("talk");
                if (current.Info.Key == "Scenario/5100002") yield return CheckStoryEndCues();
                Debug.Log($"AUDIO music={current.Audio.PlayingMusic} voice={current.Audio.Speaking} caption={current.Audio.Caption != null}");
                if (current.Info.Id == 5200001)
                {
                    var state = current.Actor.Lead.AnimationState;
                    double limit = Time.realtimeSinceStartupAsDouble + 20;
                    while (state.GetCurrent(1)?.Animation.Name == "Talk_01_M" && Time.realtimeSinceStartupAsDouble < limit)
                        yield return null;
                    var follow = state.GetCurrent(1);
                    Expect(follow?.Animation.Name == "Talk_02_M" && follow.Loop, "scenario automatic loop");
                    yield return Capture("loop");
                    if (follow?.Loop == true)
                    {
                        float until = follow.TrackTime + Mathf.Max(follow.AnimationEnd,
                            (float)(current.Actor.Duration - current.Actor.Elapsed)) + .15f;
                        double timeout = Time.realtimeSinceStartupAsDouble + current.Actor.Duration + 4;
                        while (state.GetCurrent(1) == follow && follow.TrackTime < until && Time.realtimeSinceStartupAsDouble < timeout)
                            yield return null;
                        Expect(state.GetCurrent(1) == follow && follow.TrackTime >= until &&
                            current.Actor.Elapsed >= current.Actor.Duration - .0001, "story loops past director end");
                        Debug.Log($"PROBE_STORY_LOOP duration={follow.AnimationEnd:F4} time={follow.TrackTime:F4} director={current.Actor.Elapsed:F4}");
                    }
                    UserTalk();
                    yield return null;
                    Expect(state.GetCurrent(1)?.Animation.Name == "Talk_03_M", "scenario command exits loop");
                    yield return Capture("exit");
                    yield return new WaitForSecondsRealtime(1.1f);
                    Expect(state.GetCurrent(1) == null && state.GetCurrent(0)?.Animation.Name == "Idle_01", "scenario return to idle");
                    yield return Capture("returned");
                    UserTalk();
                    yield return new WaitForSeconds(.2f);
                    var active = state.GetCurrent(1);
                    var queued = active?.Next;
                    Pause();
                    yield return new WaitForEndOfFrame();
                    float held = active?.TrackTime ?? 0;
                    yield return new WaitForSecondsRealtime(.6f);
                    Expect(active != null && state.GetCurrent(1) == active && active.TrackTime == held &&
                        queued?.Animation.Name == "Talk_02_M" && active.Next == queued, "pause preserves queued loop");
                    Pause();
                    UserTalk();
                    yield return new WaitForSeconds(.1f);
                    var exit = state.GetCurrent(1);
                    Expect(exit?.Animation.Name == "Talk_03_M" && exit.Next?.Animation.Name != "Talk_02_M",
                        "second command replaces pending loop");
                    yield return Capture("early-exit");
                    UserTalk();
                    yield return new WaitForSeconds(.2f);
                    var restart = state.GetCurrent(1);
                    Expect(restart?.Animation.Name == "Talk_01_M" && restart.Next?.Animation.Name == "Talk_02_M",
                        "third command replaces exit with a fresh queue");
                    yield return Capture("rapid-restart");
                    Replay();
                    yield return new WaitForSeconds(.85f);
                    Expect(state.GetCurrent(1) == null && state.GetCurrent(0)?.Animation.Name == "Idle_01",
                        "replay discards pending loop");
                    UserTalk();
                    yield return new WaitForSeconds(.1f);
                    Expect(state.GetCurrent(1)?.Animation.Name == "Talk_01_M", "replay resets story command order");
                    Debug.Log($"PROBE_STORY_RAPID pausedAt={held:F4} afterReplay={state.GetCurrent(1)?.Animation.Name}");
                    var boundary = state.GetCurrent(1);
                    var next = boundary?.Next;
                    int starts = 0;
                    void Observe(Spine.TrackEntry entry) { if (entry == next) starts++; }
                    state.Start += Observe;
                    double cutDeadline = Time.realtimeSinceStartupAsDouble + 2;
                    while (boundary != null && state.GetCurrent(1) == boundary && !boundary.IsNextReady &&
                        Time.realtimeSinceStartupAsDouble < cutDeadline) yield return new WaitForEndOfFrame();
                    Expect(boundary != null && boundary.IsNextReady && next?.Animation.Name == "Talk_02_M", "ready at loop boundary");
                    float cut = boundary?.TrackTime ?? 0;
                    Pause();
                    yield return new WaitForSecondsRealtime(.25f);
                    bool heldQueue = boundary != null && state.GetCurrent(1) == boundary && boundary.Next == next &&
                        boundary.TrackTime == cut && starts == 0;
                    Pause();
                    yield return new WaitForSeconds(.15f);
                    state.Start -= Observe;
                    Debug.Log($"PROBE_STORY_BOUNDARY at={cut:F6} held={heldQueue} starts={starts} next={state.GetCurrent(1)?.Animation.Name}");
                    Expect(heldQueue && state.GetCurrent(1) == next && starts == 1, "pause holds a ready loop until resume");
                    Replay();
                }
                if (current.Info.Id == 10088)
                {
                    Expect(current.Audio.PlayingMusic && current.Audio.Speaking && current.Audio.Caption != null, "local media");
                    var body = current.Placement.GetComponentInChildren<SpineCharacterBodyTouch>().GetComponent<BoxCollider>();
                    current.Pointer.Begin(body.transform.TransformPoint(body.center));
                    Expect(current.Pointer.End(true), "body tap");
                    Talk();
                    Expect(!current.Audio.Speaking && current.Audio.Caption == null, "clear old line");
                    var box = current.Pointer.Zones.First(b => b.name == "HairPatIK");
                    var origin = box.transform.TransformPoint(box.center);
                    current.Pointer.Begin(origin);
                    yield return new WaitForSeconds(.2f);
                    current.Pointer.Move(origin + Vector3.right * .08f);
                    Expect(current.Pointer.Dragging, "hold");
                    yield return new WaitForSeconds(.25f);
                    yield return Capture("hold");
                    current.Pointer.End(false);
                    var look = current.Pointer.Zones.First(b => b.name == "EyeIK");
                    var eye = look.GetComponent<SpineDragIK>();
                    current.Pointer.Begin(look.transform.TransformPoint(look.center));
                    yield return new WaitForSeconds(eye.TriggerDelay + .05f);
                    current.Pointer.Move(eye.Bone.parent.TransformPoint(eye.MaxLocalPos));
                    Expect(current.Pointer.Dragging && Vector3.Distance(eye.OrigLocalPos, eye.Bone.localPosition) > 0, "gaze");
                    current.Pointer.End(false);
                    float release = Time.realtimeSinceStartup;
                    while (Vector3.Distance(eye.OrigLocalPos, eye.Bone.localPosition) >= .002f &&
                        Time.realtimeSinceStartup - release < 3)
                    {
                        yield return null;
                        current.Pointer.Move(Vector3.zero);
                    }
                    Expect(Vector3.Distance(eye.OrigLocalPos, eye.Bone.localPosition) < .002f, "gaze release");
                }
                deck.ShowList(current.Info);
                yield return null;
                yield return Capture("list");
                deck.ShowList(current.Info);
                if (current.Info.Id == 10088)
                {
                    Replay();
                    yield return null;
                    Expect(current.Actor.Opening, "replay");
                    // The opening of 10088 ends on frame 460 (30 fps).
                    var actor = current.Actor;
                    double started = Time.realtimeSinceStartupAsDouble;
                    while (actor.Opening && Time.realtimeSinceStartupAsDouble - started < 30) yield return null;
                    Debug.Log($"PROBE_INTRO timeline={actor.Elapsed:F3} real={Time.realtimeSinceStartupAsDouble - started:F3}");
                    Expect(!actor.Opening && System.Math.Abs(actor.Elapsed - 460d / 30) < .15, "opening to idle timing");
                    yield return Capture("natural");
                    var idle = actor.Lead.AnimationState.GetCurrent(0);
                    Expect(idle?.Animation?.Name == "Idle_01", "main idle at handoff");
                    yield return new WaitForSecondsRealtime(8.6f);
                    var after = actor.Lead.AnimationState.GetCurrent(0);
                    Expect(actor.Elapsed >= 23.3 && after == idle && after?.TrackTime > 8, "no idle restart at timeline end");
                    yield return Capture("after-timeline");
                    var fx = current.Audio.Effects;
                    Debug.Log($"PROBE_EFFECTS cues={fx.Fired} peak={fx.Peak} routed={fx.Routed} mix={fx.Mix}");
                    Expect(fx.Fired == 8 && fx.Peak >= 2 && fx.Routed == 8 && fx.Mix == "DefaultMix", "natural sound timeline");
                    if (Arg("--audio-test") == "yes")
                    {
                        yield return CheckAudio();
                        yield return CheckMusicSelection();
                    }
                }
                var first = current.Info;
                string missing = Path.Combine(check, "Missing");
                if (Directory.Exists(missing))
                {
                    var prior = library;
                    var visible = current;
                    library = Library.Open(missing);
                    Request(library.Scenes[0]);
                    while (pending != null) yield return null;
                    library = prior;
                    Expect(current == visible && problem != null, "failed load rollback");
                    problem = null;
                    yield return null;
                    yield return Capture("rollback");
                }
                if (Arg("--recovery") == "yes")
                    yield return CheckCorruptMain(Path.Combine(check, "Recovery"));
                if (library.Scenes.Count > 1)
                {
                    var other = first.Id == 10088 ? library.Scenes.FirstOrDefault(x => !x.Scenario && x.Id == 10000) : null;
                    other ??= library.Scenes.First(x => x != first);
                    var before = LoadedBundles();
                    int shared = 0, added = 0;
                    if (first.Id == 10088 && other.Id == 10000)
                    {
                        var target = library.Bundles(other);
                        shared = target.Intersect(library.Bundles(first)).Count();
                        added = target.Length - shared;
                        yield return CheckSharedRollback(other, before, shared, added);
                    }
                    if (testLevels) deck.Levels[2] = .375f;
                    var previousStage = current;
                    Request(other);
                    yield return null;
                    if (shared > 0) Expect(pending?.Info == other, "cancel while loading");
                    Request(first);
                    while (pending != null) yield return null;
                    Expect(current == previousStage && current.Info == first && problem == null, "superseded load");
                    if (shared > 0) Expect(before.SetEquals(LoadedBundles()), "cancel released candidate bundles");
                    Request(other);
                    while (pending != null) yield return null;
                    Expect(current.Info == other && problem == null, "switch");
                    if (testLevels) Expect(current.Audio.VoiceLevel == .375f, "levels survive cancelled and successful scene switch");
                    if (shared > 0)
                    {
                        var loaded = LoadedBundles();
                        Expect(loaded.Count == shared + added && loaded.Count(before.Contains) == shared,
                            "retry kept shared bundles and retired old private bundles");
                    }
                    current.Actor.Skip();
                    yield return new WaitForSecondsRealtime(.25f);
                    yield return Capture("switch");
                }
            }

#else
            Expect(!ScenePlayback.Available && !remember && !surface && AudioListener.volume == 0 &&
                deck.Art.Face && Application.productName == AppIdentity.TestName, "isolated library-only build");
            if (Arg("--asset-test") == "NoLibrary" && Arg("--fixture") == null)
                yield return CheckWelcome(null);
            else if (Arg("--asset-test") == "NoPlayer")
                yield return CheckLibraryOnly();
            else Expect(false, "scene checks require a build with -WithSpine");
#endif
            current?.Dispose();
            current = null;
            yield return null;
            Expect(LoadedBundles().Count == 0, "all stage bundles released");
            if (surface)
            {
                var finished = surface;
                surface = null;
                lens.targetTexture = null;
                Graphics.SetRenderTarget(null);
                yield return null;
                Destroy(finished);
            }
            Debug.Log($"PROBE_COMPLETE failures={failures}");
            Application.Quit(failures == 0 ? 0 : 1);
        }

        Texture2D ReadFrame()
        {
            Texture2D frame;
            if (surface)
            {
                var old = RenderTexture.active;
                RenderTexture.active = surface;
                frame = new Texture2D(surface.width, surface.height, TextureFormat.RGB24, false);
                frame.ReadPixels(new Rect(0, 0, surface.width, surface.height), 0, 0);
                frame.Apply();
                RenderTexture.active = old;
            }
            else frame = ScreenCapture.CaptureScreenshotAsTexture();
            return frame;
        }

        IEnumerator Capture(string label, bool save = true, bool validate = true)
        {
            yield return new WaitForEndOfFrame();
            CaptureFrame(label, save, validate);
        }

        void CaptureFrame(string label, bool save, bool validate, Queue<Task> writes = null)
        {
            var frame = ReadFrame();
            var colors = frame.GetPixels32();
            if (save)
            {
                string path = Path.Combine(check, label + ".png");
                if (writes == null) File.WriteAllBytes(path, frame.EncodeToPNG());
                else
                {
                    // Only immutable CPU pixels leave the render thread. Limit outstanding frames on slow disks.
                    if (writes.Count == 4) writes.Dequeue().GetAwaiter().GetResult();
                    uint w = (uint)frame.width, h = (uint)frame.height;
                    writes.Enqueue(Task.Run(() => File.WriteAllBytes(path, ImageConversion.EncodeArrayToPNG(
                        colors, UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, w, h))));
                }
            }
            int lo = 255, hi = 0, pink = 0, samples = 0;
            bool fullPanel = Arg("--surface-test") != null || deck.Expanded;
#if AOZORA_SPINE_TESTS
            if (label == "dock-favorites")
            {
                var tile = deck.BrowserTile(0,deck.BrowserScroll);
                tile.position += Deck.BrowserList.position;
                tile.height -= 47;
                var middle = Pixel(tile);
                int contrast = 0;
                bool shown = tile.yMin >= Deck.BrowserList.y && tile.yMax <= Deck.BrowserList.yMax;
                if (shown)
                {
                    for (int y = -12; y <= 12; y++)
                    for (int x = -22; x <= 22; x++)
                    {
                        var sample = colors[(frame.height - 1 - Mathf.RoundToInt(middle.y + y))*frame.width + Mathf.RoundToInt(middle.x+x)];
                        if (sample.r < 178 || sample.g < 212 || sample.b < 211) contrast++;
                    }
                }
                Expect(deck.BrowserCount == 1 && deck.Listed[0] == current.Info && deck.IsFavorite(current.Info) &&
                    shown && contrast > 25,"favorite tile rendered at visible anchor");
            }
#endif
            for (int y = fullPanel ? 0 : frame.height / 4; y < (fullPanel ? frame.height : frame.height * 3 / 4); y += 7)
            for (int x = fullPanel ? 0 : frame.width / 4; x < (fullPanel ? frame.width : frame.width * 3 / 4); x += 7)
            {
                var c = colors[y * frame.width + x];
                lo = Mathf.Min(lo, c.g);
                hi = Mathf.Max(hi, c.g);
                if (c.r > 245 && c.g < 10 && c.b > 245) pink++;
                samples++;
            }
            Destroy(frame);
            if (current == null && (guideTest != null || Arg("--asset-test") != null || Arg("--resource-test") == "empty"))
            {
                Debug.Log($"PROBE_{(guideTest == null ? "ASSET" : "GUIDE")}_FRAME {label} range={hi - lo} magenta={pink}/{samples} page={deck.GuidePage}");
                Expect(hi - lo > 8 && pink * 20 < samples, "guide frame " + label);
                return;
            }
#if AOZORA_SPINE_TESTS
            var tracks = current.Actor.Lead.AnimationState.Tracks;
            string state = string.Join(",", tracks.Items.Take(tracks.Count).Where(t => t != null).Select(t => t.Animation.Name + "@" + t.TrackTime));
            string kind = current.Info.Scenario ? "Scenario" : "Home";
            string marker = current.Actor.IconMarker?.ToString("F6", System.Globalization.CultureInfo.InvariantCulture) ?? "-";
            string end = current.Actor.OpeningEnd.ToString("F6", System.Globalization.CultureInfo.InvariantCulture);
            Debug.Log($"FRAME {label} {current.Info.Id} range={hi - lo} magenta={pink}/{samples} {state} icons={marker} openEnd={end} kind={kind}");
            if (validate && label == "talk" && current.Info.Key == "Scenario/5100002")
            {
                var line = current.Actor.Lead.AnimationState.GetCurrent(1);
                var fade = current.Actor.Lead.Skeleton.FindSlot("Fx_Fade");
                Expect(line?.Animation.Name == "Talk_01_M" && line.TrackTime >= 40 / 30f && line.TrackTime < 200 / 30f &&
                    fade?.A == 1 && colors.All(c => c.r == 0 && c.g == 0 && c.b == 0), "scripted full black");
            }
            else if (validate && label != "intro")
                Expect(state.Length > 0 && hi - lo > 8 && pink * 20 < samples, "frame " + current.Info.Id + " " + label);
#else
            Expect(false, "unexpected scene in library-only build");
#endif
        }
    }
}
#endif
