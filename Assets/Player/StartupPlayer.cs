// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Video;
using Object = UnityEngine.Object;

namespace LumaDeck
{
    internal sealed class StartupPlayer : IDisposable
    {
        readonly GameObject host = new("Startup media");
        internal readonly AudioSource Sound;
        internal VideoPlayer Movie { get; private set; }
        internal bool Skip;
        bool movieError, movieDone;

        readonly bool forceSilence;
        readonly float hintsUntil = Time.unscaledTime + 2.4f;
        bool muted;
        internal bool Muted
        {
            get => muted;
            set { muted = value; Sound.mute = value || forceSilence; }
        }

        internal StartupPlayer(bool mute, float volume, bool forceSilence)
        {
            this.forceSilence = forceSilence;
            Sound = host.AddComponent<AudioSource>();
            Sound.playOnAwake = false;
            Sound.volume = volume;
            Muted = mute;
        }

        internal void Draw(Deck deck)
        {
            if (Event.current.type != EventType.Repaint) return;
            var screen = new Rect(0, 0, Screen.width, Screen.height);
            GUI.DrawTexture(screen, Texture2D.blackTexture);
            if (Movie && Movie.texture && Movie.frame >= 0)
                GUI.DrawTexture(screen, Movie.texture, ScaleMode.ScaleToFit, false);
            else if (Time.unscaledTime < hintsUntil)
                deck.DrawIntroHints(Muted);
        }

        internal IEnumerator Play(string video, string audio)
        {
            if (audio != null)
            {
                var format = Path.GetExtension(audio).ToLowerInvariant() switch
                {
                    ".ogg" => AudioType.OGGVORBIS, ".mp3" => AudioType.MPEG, _ => AudioType.WAV
                };
                using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(audio).AbsoluteUri, format);
                request.timeout = 10;
                var download = request.SendWebRequest();
                while (!download.isDone && !Skip) yield return null;
                if (Skip) yield break;
                if (request.result == UnityWebRequest.Result.Success)
                    Sound.clip = DownloadHandlerAudioClip.GetContent(request);
                else Debug.LogWarning("Startup audio unavailable: " + request.error);
            }

            double Now() => Time.realtimeSinceStartupAsDouble;
            if (video != null)
            {
                Movie = host.AddComponent<VideoPlayer>();
                Movie.playOnAwake = false;
                Movie.renderMode = VideoRenderMode.APIOnly;
                Movie.source = VideoSource.Url;
                Movie.url = video;
                Movie.waitForFirstFrame = true;
                Movie.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
                Movie.audioOutputMode = Sound.clip ? VideoAudioOutputMode.None : VideoAudioOutputMode.AudioSource;
                if (!Sound.clip)
                {
                    Movie.controlledAudioTrackCount = 1;
                    Movie.SetTargetAudioSource(0, Sound);
                }
                Movie.errorReceived += (_, error) => { movieError = true; Debug.LogWarning("Startup video unavailable: " + error); };
                Movie.loopPointReached += _ => movieDone = true;
                Movie.Prepare();
                double timeout = Now() + 10;
                while (!Skip && !movieError && !Movie.isPrepared && Now() < timeout) yield return null;
                if (Skip) yield break;
                if (!movieError && Movie.isPrepared)
                {
                    Movie.Play();
                }
                else movieError = true;
            }
            if (Sound.clip) Sound.Play();
            long frame = -1;
            double deadline = Now() + 10;
            while (!Skip)
            {
                bool playing = Movie && !movieDone && !movieError;
                if (playing && Movie.frame != frame)
                {
                    frame = Movie.frame;
                    deadline = Now() + 10;
                }
                if (playing && Now() >= deadline)
                {
                    Debug.LogWarning("Startup video stalled");
                    break;
                }
                if (!playing && (Muted || Sound.volume <= 0 || !Sound.clip || !Sound.isPlaying)) break;
                yield return null;
            }
        }

        public void Dispose()
        {
            if (Movie) Movie.Stop();
            Sound.Stop();
            if (Sound.clip) Object.Destroy(Sound.clip);
            Object.Destroy(host);
        }
    }
}
