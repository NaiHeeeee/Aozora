// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections;
using UnityEngine;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        StartupPlayer intro;
        bool startupChecked;

        IEnumerator BeginIntro(Library assets)
        {
            if (startupChecked) return null;
            startupChecked = true;
#if LUMA_PORTABLE
            if (!deck.CustomIntro) return null;
            var (video, audio) = assets.StartupMedia();
#else
            if (!deck.CustomIntro || (check != null && Arg("--startup-test") == null)) return null;
            var (video, audio) = check != null && Arg("--startup-fixture") is string fixture
                ? Library.PersonalMedia(fixture) : assets.StartupMedia();
#endif
            if (video == null && (audio == null || mute || deck.Levels.Master <= 0)) return null;
            intro = new StartupPlayer(mute, deck.Levels.Master, check != null);
            ApplyPause();
            return PlayIntro(video, audio);
        }

        IEnumerator PlayIntro(string video, string audio)
        {
            // A failed local codec must not strand the first scene behind the startup overlay.
            var job = intro.Play(video, audio);
            while (true)
            {
                bool more;
                try { more = job.MoveNext(); }
                catch (Exception error)
                {
                    Debug.LogWarning("Startup media failed: " + error.Message);
                    break;
                }
                if (!more) break;
                yield return job.Current;
            }
            intro.Dispose();
            intro = null;
            ApplyPause();
        }
    }
}
