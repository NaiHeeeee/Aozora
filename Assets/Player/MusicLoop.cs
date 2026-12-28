// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using UnityEngine;

namespace LumaDeck
{
    // Two sources share the user's original clip. The DSP clock holds the scheduled boundary during pause.
    internal sealed class MusicLoop
    {
        readonly MusicTrack track;
        AudioSource current, next;
        double boundary, period;
        int first, last, frozen;
        bool once, waitForListener;
        const int StartChecks = 3;
        double checkedAt;
        int checkedSample, checksLeft, delayBlocks;

        public MusicLoop(GameObject owner, MusicTrack track)
        {
            this.track = track;
            current = owner.AddComponent<AudioSource>();
            current.playOnAwake = false;
            current.volume = Mathf.Clamp01(track.Gain);
        }

        public int LoopCount { get; private set; }
        public AudioSource Current => current;
        public bool Paused { get; private set; }
        public bool Finished { get; private set; }
        public float Duration => current && current.clip ? current.clip.length : 0;
        public float Position => !current || !current.clip ? 0 : Finished ? Duration :
            (Paused ? frozen : current.timeSamples) / (float)current.clip.frequency;

        public void Play(AudioClip clip, bool muted, bool once = false)
        {
            if (next) ReleaseSource(next);
            next = null;
            current.Stop();
            if (current.clip && current.clip != clip) Object.Destroy(current.clip);
            // Repeat the entire file only when both loop points are unset.
            bool region = !once && track.TryLoop(clip.frequency, clip.samples, out first, out last);
            this.once = once || (!region && (track.LoopStart != 0 || track.LoopEnd != 0));
            Paused = Finished = false;
            LoopCount = 0;
            current.mute = muted;
            current.clip = clip;
            current.loop = !this.once && !region;
            if (region)
            {
                next = current.gameObject.AddComponent<AudioSource>();
                next.playOnAwake = false;
                next.mute = muted;
                next.volume = current.volume;
                next.clip = clip;
                period = (last - first) / (double)clip.frequency;
            }
            StartAt(0);
        }

        public void Restart()
        {
            if (!current || !current.clip) return;
            current.Stop();
            if (next) next.Stop();
            Finished = false;
            LoopCount = frozen = 0;
            if (Paused) current.timeSamples = 0;
            else StartAt(0);
        }

        void StartAt(int sample)
        {
            current.timeSamples = sample;
            waitForListener = next && AudioListener.pause;
            if (waitForListener) return;
            if (!next) { current.Play(); return; }
            double remaining = (last - sample) / (double)current.clip.frequency;
            AudioSettings.GetDSPBufferSize(out int size, out int buffers);
            double block = size / (double)AudioSettings.outputSampleRate;
            checkedSample = sample;
            checksLeft = StartChecks;
            double start = AudioSettings.dspTime;
            // A short remainder cannot be rescheduled once the mixer reaches it.
            if (remaining <= (buffers + 1 + StartChecks) * block) start += block;
            checkedAt = start;
            boundary = start + remaining;
            current.PlayScheduled(start);
            current.SetScheduledEndTime(boundary);
            QueueRepeat();
        }

        void QueueRepeat()
        {
            next.Stop();
            next.timeSamples = first;
            next.PlayScheduled(boundary);
            next.SetScheduledEndTime(boundary + period);
        }

        // PlayScheduled(now) can miss the first mixer blocks. Confirm a stable delay
        // across distinct blocks and move the handoff without seeking the playing source.
        void CheckStart(double now)
        {
            if (now <= checkedAt || AudioListener.pause || !current.isPlaying || current.isVirtual) return;
            int sample = current.timeSamples;
            if (sample <= checkedSample || now != AudioSettings.dspTime) return;
            checkedAt = now;
            checkedSample = sample;
            AudioSettings.GetDSPBufferSize(out int size, out int buffers);
            double block = size / (double)AudioSettings.outputSampleRate;
            double delay = now + (last - sample) / (double)current.clip.frequency - boundary;
            int blocks = (int)System.Math.Round(delay / block);
            if (blocks != delayBlocks)
            {
                checksLeft = StartChecks;
                delayBlocks = blocks;
            }
            if (--checksLeft > 0 || blocks <= 0 || now + (buffers + 1) * block >= boundary) return;
            boundary += blocks * block;
            current.SetScheduledEndTime(boundary);
            QueueRepeat();
        }

        public void SetPaused(bool value)
        {
            if (Paused == value || !current || !current.clip) return;
            if (value)
            {
                Tick();
                if (Finished) return;
                frozen = current.timeSamples;
                // Cancel both DSP deadlines. The listener can pause the DSP clock separately.
                current.Stop();
                if (next) next.Stop();
                current.timeSamples = frozen;
            }
            else StartAt(frozen);
            Paused = value;
        }

        public void Tick()
        {
            if (Paused || Finished || !current || !current.clip) return;
            if (waitForListener)
            {
                if (!AudioListener.pause) StartAt(current.timeSamples);
                return;
            }
            if (once)
            {
                if (!AudioListener.pause && !current.isPlaying) Finished = true;
                return;
            }
            double now = AudioSettings.dspTime;
            if (!next) return;
            if (now < boundary)
            {
                if (checksLeft > 0) CheckStart(now);
                return;
            }
            checksLeft = 0;
            if (now >= boundary + period)
            {
                // Both scheduled segments elapsed while the main thread was stalled.
                LoopCount += 1 + (int)((now - boundary) / period);
                StartAt(first + (int)(((now - boundary) % period) * current.clip.frequency));
                return;
            }
            (current, next) = (next, current);
            LoopCount++;
            boundary += period;
            QueueRepeat();
        }

        public void SetLevel(float level)
        {
            current.volume = Mathf.Clamp01(track.Gain) * level;
            if (next) next.volume = current.volume;
        }

        public void Mute(bool muted)
        {
            current.mute = muted;
            if (next) next.mute = muted;
        }

        public void Release()
        {
            var clip = current ? current.clip : null;
            ReleaseSource(current);
            ReleaseSource(next);
            current = next = null;
            if (clip) Object.Destroy(clip);
        }

        static void ReleaseSource(AudioSource source)
        {
            if (!source) return;
            source.Stop();
            source.clip = null;
            Object.Destroy(source);
        }
    }
}
