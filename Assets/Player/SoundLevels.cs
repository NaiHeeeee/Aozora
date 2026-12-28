// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using UnityEngine;

namespace LumaDeck
{
    internal sealed class SoundLevels
    {
        static readonly string[] Keys = { "Volume/Master", "Volume/BGM", "Volume/Voice", "Volume/SFX", "Volume/Ambient", "Volume/UI" };
        readonly float[] values = new float[Keys.Length];
        readonly bool remember;

        internal SoundLevels(bool remember)
        {
            this.remember = remember;
            for (int i = 0; i < values.Length; i++)
            {
                float stored = remember ? PlayerPrefs.GetFloat(Keys[i], 1) : 1;
                values[i] = stored >= 0 && stored <= 1 ? stored : 1;
            }
        }

        internal event Action Changed;

        internal float this[int channel]
        {
            get => values[channel];
            set
            {
                if (!float.IsFinite(value)) return;
                value = Mathf.Clamp01(value);
                if (values[channel] == value) return;
                values[channel] = value;
                if (remember) PlayerPrefs.SetFloat(Keys[channel], value);
                Changed?.Invoke();
            }
        }

        bool covered;
        internal bool Covered
        {
            get => covered;
            set
            {
                if (covered == value) return;
                covered = value;
                Changed?.Invoke();
            }
        }

        internal float Master => covered ? 0 : values[0];
        internal float Music => Master * values[1];
        internal float Voice => Master * values[2];
        internal float Effects => Master * values[3];
        internal float Ambient => Master * values[4];
        internal float Interface => Master * values[5];
    }
}
