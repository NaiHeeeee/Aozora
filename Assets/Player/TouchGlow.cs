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
    internal sealed class TouchGlow : IDisposable
    {
        internal const float Duration = .6f;
        const int DragLimit = 50;
        static readonly Color Blue = new Color32(61, 100, 255, 255);
        static readonly Color Ice = new Color32(95, 197, 255, 255);
        static readonly float[] Blink = { .288f, .365f, .471f, .574f, .668f, .756f, .853f };
        readonly System.Random random = new();
        readonly Material material;
        readonly List<Shard> shards = new(DragLimit + 4);
        Vector2 last;
        float phase, spread, remainder;
        internal bool Ready => material;
        internal int Count => shards.Count;

        struct Shard
        {
            public Vector2 position, velocity;
            public float birth, duration, size;
        }

        internal TouchGlow()
        {
            var shader = Resources.Load<Shader>("AozoraPointer");
            if (shader && shader.isSupported) material = new Material(shader);
            else Debug.LogWarning("指针反馈着色器不可用。");
        }

        float Pick(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

        static Vector2 Axis(float angle) => new(Mathf.Cos(angle), Mathf.Sin(angle));

        internal void Clear() => shards.Clear();

        internal void Begin(Vector2 point, bool down)
        {
            Clear();
            remainder = 0;
            last = point;
            if (!down) return;
            phase = Pick(0, 2 * Mathf.PI);
            spread = Pick(1.8f, 4.5f);
            for (int i = 0; i < 4; i++)
                Emit(point, Axis(phase + i * Mathf.PI / 2 + Pick(-.65f, .65f)), 0, false);
        }

        void Emit(Vector2 point, Vector2 direction, float birth, bool moving)
        {
            float scale = Screen.height * .154f;
            shards.Add(new Shard
            {
                position = point + direction * (scale * (moving ? .15f : .3f)),
                velocity = direction * (scale * (moving ? Pick(.2f, .3f) : Pick(.3f, .4f))),
                size = Pick(.087f, .156f) * scale * (random.Next(2) == 0 ? 1 : -1),
                birth = birth,
                duration = moving ? Pick(.2f, .4f) : Pick(.6f, .7f)
            });
        }

        internal void Step(Vector2 point, bool held, float age)
        {
            int free = DragLimit;
            for (int i = shards.Count - 1; i >= 0; i--)
            {
                var shard = shards[i];
                if (age - shard.birth >= shard.duration) shards.RemoveAt(i);
                else if (shard.duration < Duration) free--;
            }
            if (!held) return;

            // Emit by distance rather than by frame. Carry the fractional step across turns.
            float length = Vector2.Distance(point, last);
            if (length <= .25f) return;
            float step = Screen.height * .1f;
            int count = Mathf.FloorToInt((length + remainder) / step);
            for (int i = Mathf.Max(1, count - free + 1); i <= count; i++)
            {
                float t = (i * step - remainder) / length;
                Emit(Vector2.Lerp(last, point, t), Axis(Pick(0, 2 * Mathf.PI)), age, true);
            }
            remainder += length - count * step;
            last = point;
        }

        internal void Draw(ClickFeedback stroke, Vector2 origin, float age, bool glow, bool pulse)
        {
            if ((!pulse || age >= Duration && shards.Count == 0) && stroke.Points.Count < 2) return;
            float scale = Screen.height / 720f;
            material.SetFloat("_Halo", glow ? 1 : 0);
            material.SetFloat("_Scale", scale);
            material.SetFloat("_Age", age / Duration);
            float angle = phase - age * (10 - age * 4);
            var a = Axis(angle);
            var b = Axis(angle + spread + age);
            material.SetVector("_Arcs", new Vector4(a.x, a.y, b.x, b.y));
            bool srgb = GL.sRGBWrite;
            GL.PushMatrix();
            try
            {
                GL.sRGBWrite = true;
                GL.LoadPixelMatrix(0, Screen.width, 0, Screen.height);
                if (!material.SetPass(0)) return;
                if (pulse)
                {
                    GL.Begin(GL.QUADS);
                    if (age < Duration) Pulse(origin, age, scale);
                    foreach (var shard in shards) Triangle(shard, age - shard.birth);
                    GL.End();
                }
                if (stroke.Points.Count >= 2) Trail(stroke);
            }
            finally
            {
                GL.sRGBWrite = srgb;
                GL.PopMatrix();
            }
        }

        static void Vertex(Vector2 position, float x, float y, float radius)
        {
            GL.MultiTexCoord3(0, x, y, radius);
            GL.Vertex3(position.x, position.y, 0);
        }

        // Positive radii draw the pulse, negative radii a triangle. Zero selects the ribbon.
        static void Stamp(Vector2 center, float radius, float extent, bool flip, Color tint)
        {
            float y = flip ? -extent : extent;
            GL.Color(tint);
            Vertex(center + new Vector2(-extent, -extent), -extent, -y, radius);
            Vertex(center + new Vector2(-extent, extent), -extent, y, radius);
            Vertex(center + new Vector2(extent, extent), extent, y, radius);
            Vertex(center + new Vector2(extent, -extent), extent, -y, radius);
        }

        static void Pulse(Vector2 origin, float age, float scale)
        {
            float u = Mathf.Clamp01(1 - age / .2f);
            float radius = (38.2f - 25.3f * u * u * u) * scale;
            var tint = Color.Lerp(Color.white, Blue, age / .0241f);
            tint.a = Mathf.Clamp01(u / .891f);
            Stamp(origin, radius, 54 * scale + 102, false, tint);
        }

        static void Triangle(Shard shard, float elapsed)
        {
            float t = elapsed / shard.duration;
            float size = Mathf.SmoothStep(0, 1, t / .154f);
            float fade = Mathf.Clamp01((t - .154f) / .846f);
            size *= Mathf.Abs(shard.size) * (1 - fade * fade);
            if (size < .5f) return;
            var tint = Color.Lerp(Color.white, Ice, (t - .182f) / .1f);
            for (int i = 1; i < Blink.Length; i++)
            {
                if (t >= Blink[i]) continue;
                float v = Mathf.InverseLerp(Blink[i - 1], Blink[i], t);
                tint.a = i % 2 == 1 ? 1 - v : v;
                break;
            }
            Stamp(shard.position + shard.velocity * elapsed, -.289f * size,
                size * .6f + 34, shard.size < 0, tint);
        }

        static void Trail(ClickFeedback stroke)
        {
            var points = stroke.Points;
            float length = 0;
            for (int i = 1; i < points.Count; i++) length += Vector3.Distance(points[i - 1], points[i]);
            if (length == 0) return;
            var center = new Vector2(Screen.width, Screen.height) * .5f;
            // Integrate the glow along each line segment. A single wide strip folds
            // over itself at tight corners and leaves bright rays across the bend.
            float distance = 0, radius = stroke.WidthAt(0) * center.y / 2;
            float extent = stroke.GlowEnabled ? 88 : 4;
            GL.Begin(GL.QUADS);
            for (int i = 0; i + 1 < points.Count && distance < .686f * length;)
            {
                var a = points[i++];
                var axis = (points[i] - a).normalized;
                if (axis == Vector3.zero) continue;
                // Combine straight spans unless a previous pause is narrowing the ribbon.
                while (!stroke.Tapered && i + 1 < points.Count &&
                    Vector3.Dot(axis, (points[i + 1] - points[i]).normalized) > .999999f) i++;
                var delta = points[i] - a;
                float span = delta.magnitude;
                float start = distance / length;
                distance += span;
                float end = Mathf.Clamp01(distance / length);
                float nextRadius = stroke.WidthAt(end) * center.y / 2;
                float pixels = span * center.y;
                var tangent = (Vector2)(delta / span);
                var normal = new Vector2(-tangent.y, tangent.x);
                var p = center + (Vector2)a * center.y - extent * tangent;
                var q = center + (Vector2)points[i] * center.y + extent * tangent;
                GL.MultiTexCoord3(1, pixels, start, end);
                GL.MultiTexCoord2(2, radius, nextRadius);
                Vertex(p - normal * extent, -extent, -extent, 0);
                Vertex(p + normal * extent, -extent, extent, 0);
                Vertex(q + normal * extent, pixels + extent, extent, 0);
                Vertex(q - normal * extent, pixels + extent, -extent, 0);
                radius = nextRadius;
            }
            GL.End();
        }

        public void Dispose()
        {
            if (material) UnityEngine.Object.Destroy(material);
        }
    }
}
