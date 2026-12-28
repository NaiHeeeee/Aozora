// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using UnityEngine;

namespace LumaDeck
{
    internal sealed class SceneView
    {
        const float StartScale = 1.24f;
        public Vector2 Position { get; private set; }
        public float Scale { get; private set; }
        public float Angle { get; private set; }
        public bool Flipped { get; private set; }
        readonly string key;
        readonly Transform placement;

        internal SceneView(string scene, bool remember, Transform placement)
        {
            this.placement = placement;
            if (!remember)
            {
                SetScale(StartScale);
                return;
            }
            key = scene + "/view/";
            float Read(string field, float fallback = 0)
            {
                float value = PlayerPrefs.GetFloat(key + field, fallback);
                return float.IsFinite(value) ? value : fallback;
            }
            Position = new Vector2(Read("x"), Read("y"));
            float scale = Read("scale", StartScale);
            SetScale(scale >= .01f && scale <= 10 ? scale : StartScale);
            Angle = Read("angle") % 360;
            Flipped = PlayerPrefs.GetInt(key + "flip") == 1;
        }

        // World gravity stays constant while local particle forces scale with the character.
        void SetScale(float scale)
        {
            if (Scale == scale) return;
            Scale = scale;
            placement.localScale = Vector3.one * (scale / 1080);
        }

        internal void Set(Vector2 position, float scale, float angle, bool flipped)
        {
            scale = Mathf.Clamp(scale, .01f, 10);
            angle %= 360;
            if (key != null)
            {
                if (Position.x != position.x) PlayerPrefs.SetFloat(key + "x", position.x);
                if (Position.y != position.y) PlayerPrefs.SetFloat(key + "y", position.y);
                if (Scale != scale) PlayerPrefs.SetFloat(key + "scale", scale);
                if (Angle != angle) PlayerPrefs.SetFloat(key + "angle", angle);
                if (Flipped != flipped) PlayerPrefs.SetInt(key + "flip", flipped ? 1 : 0);
            }
            Position = position;
            SetScale(scale);
            Angle = angle;
            Flipped = flipped;
        }

        internal void Reset() => Set(Vector2.zero, StartScale, 0, false);

        internal static float HalfHeight(Camera camera) => Mathf.Min(1, (16f / 9) / camera.aspect);

        // Project the scene once. Text, the dock and the pointer stay in screen space.
        internal void Apply(Camera camera)
        {
            var rotation = Quaternion.Euler(0, 0, -Angle);
            var shift = new Vector3(Flipped ? -Position.x : Position.x, Position.y, 0);
            // The camera's depth affects stretched particle billboards even in orthographic mode.
            camera.transform.SetPositionAndRotation(rotation * -shift, rotation);
            camera.orthographicSize = HalfHeight(camera);
            camera.ResetProjectionMatrix();
            if (!Flipped) return;
            var projection = camera.projectionMatrix;
            projection.m00 = -projection.m00;
            camera.projectionMatrix = projection;
        }
    }
}
