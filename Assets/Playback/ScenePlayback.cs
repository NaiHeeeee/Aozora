// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LumaDeck
{
    public static class ScenePlayback
    {
        static Func<GameObject, ISceneActor> create;
        public static bool Available => create != null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => create = null;

        public static void Register(Func<GameObject, ISceneActor> factory)
        {
            if (Available) throw new InvalidOperationException("A scene player is already registered.");
            create = factory ?? throw new ArgumentNullException(nameof(factory));
        }

        public static ISceneActor Create(GameObject scene) =>
            (create ?? throw new InvalidOperationException("No scene player is installed."))(scene);
    }

    // A dialogue line can share a time with an alias or reuse a cue from another motion.
    public readonly struct SceneMotion
    {
        public readonly string Name;
        public readonly IEnumerable<(string key, float time)> Cues;

        public SceneMotion(string name, IEnumerable<(string key, float time)> cues)
        {
            Name = name;
            Cues = cues;
        }
    }

    public interface ISceneActor
    {
        LiftGammaGain Grading { get; }
        ChromaticAberration Aberration { get; }
        bool Opening { get; }
        bool DialogueActive { get; }
        bool InteractionBlocked { get; }
        bool PostProcessing { get; }
        bool MuteVoice { get; }
        double Elapsed { get; }
        IEnumerable<SceneMotion> Motions { get; }
        event Action<string> TrackStarted;
        event Action<SceneMotion, string, float> Cue;
        event Action<bool> TimelineReset;
        IScenePointer CreatePointer();
        ISceneEffects CreateEffects(GameObject owner);
        bool CanTalk(bool paused);
        void Start();
        void Replay();
        void Tick(bool dragging);
        void Skip();
        void Talk();
        void SetPlaybackClocks(bool freezeAll, bool notice);
    }

    public interface IScenePointer
    {
        bool Dragging { get; }
        bool TapsEnabled { get; set; }
        bool DragsEnabled { get; set; }
        BoxCollider[] Zones { get; }
        BoxCollider[] Bodies { get; }
        BoxCollider[] DebugDragBoxes { get; }
        event Action DragStarted;
        void Begin(Vector3 world);
        void Move(Vector3 world);
        bool Release(bool allowClick);
        bool End(bool allowClick);
        void Reset();
    }

    public interface ISceneEffects
    {
        void SetLevels(float effects, float ambient);
        void Mute(bool value);
        void Reset(bool skip);
        void Tick();
    }
}
