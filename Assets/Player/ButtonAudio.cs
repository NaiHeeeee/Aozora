// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LumaDeck
{
    internal sealed class ButtonAudio : IDisposable
    {
        readonly AudioClip touch, back;
        internal bool LocalPress { get; }
        internal bool LocalBack { get; }
        internal int PressLength => touch.samples;
        internal int BackLength => back.samples;
        internal AudioSource Source { get; private set; }
        internal int TouchCount { get; private set; }
        internal int BackCount { get; private set; }

        internal ButtonAudio(GameObject owner, string resources)
        {
            Source = owner.AddComponent<AudioSource>();
            Source.playOnAwake = false;
            Source.ignoreListenerPause = true;
            touch = Clip(resources, false, out bool localPress);
            back = Clip(resources, true, out bool localBack);
            LocalPress = localPress;
            LocalBack = localBack;
        }

        static AudioClip Clip(string resources, bool close, out bool local)
        {
            var samples = ButtonSound.Load(resources, close, out local);
            var clip = AudioClip.Create(close ? "Back" : "Press", samples.Length, 1, ButtonSound.Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        internal void Press(bool close)
        {
            if (Source.mute || Source.volume == 0) return;
            Source.PlayOneShot(close ? back : touch);
            if (close) BackCount++;
            else TouchCount++;
        }

        public void Dispose()
        {
            if (Source)
            {
                Source.Stop();
                Object.Destroy(Source);
            }
            Object.Destroy(touch);
            Object.Destroy(back);
        }
    }
}
