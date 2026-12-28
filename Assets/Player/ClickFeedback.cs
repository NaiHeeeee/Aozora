// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using UnityEngine;

namespace LumaDeck
{
    internal sealed class ClickFeedback : IDisposable
    {
        const double Lifetime = .2;
        readonly TouchGlow glow = new();
        readonly List<Vector3> bends = new(16);
        readonly Stack<int> segments = new(16);
        readonly List<Vector3> curve = new(96);
        readonly List<(Vector3 point, double time, double departure)> path = new(16);
        readonly AnimationCurve taper = AnimationCurve.Constant(0, 1, 1);
        bool held, tapered;
        int inputFrame = -1;
        Vector2Int viewport;
        Vector2 origin;
        double started;
        float age;

        internal bool GlowEnabled = true;
#if !LUMA_PORTABLE
        internal bool TrailOnly;
        internal int TriangleCount => glow.Count;
#endif
        internal bool Ready => glow.Ready;
        internal bool Active { get; private set; }
        internal IReadOnlyList<Vector3> Points => curve;
        internal bool Tapered => tapered;
        internal float Width { get; private set; }
        internal float WidthAt(float distance) => Width * taper.Evaluate(distance);

        // IMGUI can deliver a complete stroke between two Updates. Preserve those positions
        // before any controls consume the events. Poll only as a fallback for missing events.
        internal void ReadPointer(Event e)
        {
            if (!Ready) return;
            if (e.type == EventType.Repaint)
            {
                if (inputFrame != Time.frameCount)
                    Tick(Input.mousePosition, Input.GetMouseButtonDown(0), Input.GetMouseButton(0), Time.unscaledTimeAsDouble);
                return;
            }
            if (e.button != 0 || (e.type != EventType.MouseDown && e.type != EventType.MouseDrag && e.type != EventType.MouseUp)) return;
            var p = e.mousePosition;
            Tick(new Vector2(p.x, Screen.height - p.y), e.type == EventType.MouseDown, e.type != EventType.MouseUp, Time.unscaledTimeAsDouble);
            inputFrame = Time.frameCount;
        }

        public void Tick(Vector2 point, bool down, bool pressed, double now)
        {
            if (!Ready || (!down && !Active)) return;
            var size = new Vector2Int(Screen.width, Screen.height);
            if (down || size != viewport)
            {
                ResetPath();
                viewport = size;
                origin = point;
                glow.Begin(point, down);
            }
            if (down)
            {
                started = now;
                held = true;
            }
            age = Mathf.Max(0, (float)(now - started));
            glow.Step(point, held, age);
            var center = (Vector2)size * .5f;
            DrawPath((point - center) / center.y, now);
            held &= pressed;
            Active = held || curve.Count > 0 || glow.Count > 0 || age < TouchGlow.Duration;
        }

        internal void ResetPath()
        {
            path.Clear();
            curve.Clear();
        }

        // The projection spans two units vertically. Ignore jitter below a quarter pixel.
        internal static bool HasMoved(Vector3 delta, float height)
        {
            float epsilon = .5f / height;
            return delta.sqrMagnitude > epsilon * epsilon;
        }

        // Use the unscaled input clock even when a dialog pauses the scene.
        void DrawPath(Vector3 point, double now)
        {
            // Clip after sampling so a frame longer than the lifetime still has a moving segment.
            if (held)
            {
                if (path.Count == 0) path.Add((point, now, now));
                else if (HasMoved(path[^1].point - point, Screen.height))
                {
                    var anchor = path[^1];
                    // A paused stroke can fade below one pixel between two input samples.
                    if (path.Count > 1 && anchor.departure > anchor.time &&
                        StrokeWidth * Fade(now - anchor.time) * Screen.height < 2)
                    {
                        path.Clear();
                        path.Add((anchor.point, anchor.departure, anchor.departure));
                    }
                    path.Add((point, now, now));
                }
                else path[^1] = (path[^1].point, path[^1].time, now);
            }
            double cutoff = now - Lifetime;
            int first = 0;
            while (first + 1 < path.Count && path[first + 1].time <= cutoff) first++;
            if (first != 0) path.RemoveRange(0, first);
            if (path.Count == 1)
            {
                if (held) path[0] = (path[0].point, now, now);
                else if (path[0].time <= cutoff) path.Clear();
            }
            // Slide the fading end between input samples instead of dropping a whole segment.
            if (path.Count >= 2 && path[0].departure < cutoff)
            {
                var a = path[0];
                var b = path[1];
                path[0] = (Vector3.Lerp(a.point, b.point, (float)((cutoff - a.departure) / (b.time - a.departure))), cutoff, cutoff);
            }
            if (path.Count < 2)
            {
                curve.Clear();
                return;
            }
            UpdateWidth(now);
            FindBends();
            curve.Clear();
            curve.Add(bends[0]);
            for (int i = 1; i < bends.Count - 1; i++)
            {
                var p = bends[i];
                var a = bends[i - 1] - p;
                var b = bends[i + 1] - p;
                // Round the bend locally, keeping both ends and sharp reversals on the input path.
                float radius = Mathf.Min(.06f, .45f * Mathf.Min(a.magnitude, b.magnitude));
                a.Normalize();
                b.Normalize();
                float dot = Vector3.Dot(a, b);
                // Taper the radius towards a reversal instead of snapping across a fixed angle.
                radius *= 1 - Mathf.SmoothStep(0, 1, dot / .95f);
                if (dot < -.995f || radius < .5f / Screen.height)
                {
                    curve.Add(p);
                    continue;
                }
                // The midpoint error of a quadratic falls as 1 / steps². Keep it below 1/16 pixel.
                float error = radius * (a + b).magnitude * Screen.height / 8;
                int steps = Mathf.Max(6, Mathf.CeilToInt(Mathf.Sqrt(16 * error)));
                for (int step = 0; step <= steps; step++)
                {
                    float t = (float)step / steps;
                    curve.Add(p + radius * ((1 - t) * (1 - t) * a + t * t * b));
                }
            }
            curve.Add(bends[^1]);
            SampleGradient();
            curve.Reverse();
        }

        // Whole-pixel mouse events can stair-step along a diagonal. Simplify only the
        // geometry within half a screen pixel. Keep every timestamp in the original path.
        void FindBends()
        {
            bends.Clear();
            bends.Add(path[0].point);
            int start = 0;
            segments.Push(path.Count - 1);
            float tolerance = 1f / Screen.height;
            while (segments.Count > 0)
            {
                int end = segments.Peek();
                var a = path[start].point;
                var line = path[end].point - a;
                float length2 = line.sqrMagnitude;
                int split = -1;
                float maxError = tolerance * tolerance;
                for (int i = start + 1; i < end; i++)
                {
                    var delta = path[i].point - a;
                    float t = length2 > 0 ? Mathf.Clamp01(Vector3.Dot(delta, line) / length2) : 0;
                    float error = (delta - t * line).sqrMagnitude;
                    if (error <= maxError) continue;
                    maxError = error;
                    split = i;
                }
                if (split >= 0) segments.Push(split);
                else
                {
                    start = segments.Pop();
                    bends.Add(path[start].point);
                }
            }
        }

        // The orthographic overlay spans two units vertically. Keep the line between 2 and 5 px.
        static float StrokeWidth => Mathf.Clamp(Screen.height / 288f, 2f, 5f) * 2f / Screen.height;
        float Fade(double age) => Mathf.SmoothStep(1, 0, (float)(age / Lifetime));

        // A resumed stroke gets a new head. Keep the portion behind each pause fading on its own clock.
        void UpdateWidth(double now)
        {
            float head = Fade(now - path[^1].time);
            float length = 0;
            var tail = path[0];
            bool stopsAlongPath = tail.departure > tail.time;
            for (int i = 1; i < path.Count; i++)
            {
                length += Vector3.Distance(path[i].point, path[i - 1].point);
                if (i < path.Count - 1 && path[i].departure > path[i].time) stopsAlongPath = true;
            }
            if (stopsAlongPath || tapered)
            {
                while (taper.length > 1) taper.RemoveKey(taper.length - 1);
                float distance = 0, width = 1;
                for (int i = path.Count - 2; i > 0 && head > 0; i--)
                {
                    distance += Vector3.Distance(path[i].point, path[i + 1].point);
                    if (path[i].departure <= path[i].time) continue;
                    width = Fade(now - path[i].time) / head;
                    taper.AddKey(new Keyframe(distance / length, width));
                }
                // As the cutoff crosses a pause, blend back to the next segment's width.
                if (tail.departure > tail.time)
                    width *= Mathf.SmoothStep(0, 1, (float)((now - Lifetime - tail.time) / (tail.departure - tail.time)));
                taper.AddKey(new Keyframe(1, width));
                tapered = stopsAlongPath;
            }
            Width = StrokeWidth * head;
        }

        // Keep a consistent gradient regardless of how frequently the mouse reports positions.
        void SampleGradient()
        {
            float length = 0;
            for (int i = 1; i < curve.Count; i++) length += Vector3.Distance(curve[i - 1], curve[i]);
            const int samples = 32;
            int key = 1;
            float travelled = 0, previous = 0;
            float epsilon = .5f / Screen.height;
            for (int i = curve.Count - 1; i > 0 && key < samples; i--)
            {
                var head = curve[i];
                var tail = curve[i - 1];
                float span = Vector3.Distance(head, tail);
                while (key < samples && key * length / samples <= travelled + span)
                {
                    float at = key++ * length / samples - travelled;
                    if (at > epsilon && span - at > epsilon && travelled + at - previous > epsilon)
                    {
                        curve.Insert(i, Vector3.Lerp(head, tail, at / span));
                        previous = travelled + at;
                    }
                }
                travelled += span;
            }
        }

        internal void Draw()
        {
            if (!Active || Event.current.type != EventType.Repaint) return;
            bool pulse = true;
#if !LUMA_PORTABLE
            pulse = !TrailOnly;
#endif
            glow.Draw(this, origin, age, GlowEnabled, pulse);
        }

        public void Clear()
        {
            held = Active = false;
            glow.Clear();
            ResetPath();
        }

        public void Dispose()
        {
            Clear();
            glow.Dispose();
        }
    }
}
