// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System.Collections;
using System.Linq;
using UnityEngine;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        void CheckSceneLevels()
        {
            var data = ((TimeLineAudioController)current.Actor.SoundClips[0].asset).AudioData;
            var effect = current.Audio.GetComponents<AudioSource>().FirstOrDefault(s => s.clip && data.AudioClips.Contains(s.clip));
            Expect(effect && Mathf.Approximately(effect.volume, .75f), "scheduled effect starts at current level");
            if (effect)
            {
                float initial = effect.volume;
                int sample = effect.timeSamples;
                deck.Levels[3] = .25f;
                Expect(Mathf.Approximately(effect.volume, .25f) && !effect.mute, "adjust live effect level");
                Debug.Log($"PROBE_EFFECT_LEVEL clip={effect.clip.name} authored={data.Volume:F3} start={initial:F3} adjusted={effect.volume:F3} sample={sample}");
                deck.Levels[3] = 0;
                Expect(effect.volume == 0 && effect.timeSamples >= sample, "zero level without restarting the effect");
            }
            deck.Levels[3] = 1;
            Expect(effect && Mathf.Approximately(effect.volume, 1), "restore full effect gain");
        }

        IEnumerator CheckAudioPanel()
        {
            if (Application.productName != AppIdentity.TestName || check == null || remember)
            {
                Expect(false, "isolated audio panel product required");
                yield break;
            }
            Expect(AudioListener.volume == 0 && AudioListener.pause && buttons != null, "silent button sound fixtures");
            if (buttons == null) yield break;
            var levels = deck.Levels;
            var audio = current.Audio;
            var music = audio.Music?.Current;
            int frozen = music ? music.timeSamples : 0;
            var bed = audio.Effects.Ambient;
            float baseline = bed ? bed.volume : 0;
            int touches = buttons.TouchCount;
            yield return ClickPanel(Pixel(Deck.PreferencesTab(1)));
            Expect(deck.AudioSettingsVisible && deck.AudioScroll == 0 && buttons.TouchCount == touches + 1
                && buttons.Source.ignoreListenerPause && !buttons.Source.ignoreListenerVolume, "audio tab and touch sound");
            Vector2 Thumb(int index, float value)
            {
                var track = Deck.SoundTrack(index);
                // The right edge itself is outside Rect.Contains on mouse down.
                float x = Mathf.Min(track.xMax - 1, track.x + track.width * value);
                return Pixel(Deck.PreferencesArea.position + new Vector2(x, track.center.y - deck.AudioScroll));
            }
            float bottom = Mathf.Max(0, Deck.PreferencesRow(6).yMax - Deck.PreferencesArea.height);
            var locale = deck.Strings.Locale;
            float[] values = { .5f, .4f, .6f, .8f, .3f, .7f };
            for (int start = 0; start < 6; start += 3)
            {
                if (start == 3)
                {
                    yield return PanelEvent(EventType.ScrollWheel, Pixel(Deck.PreferencesArea), 40);
                    Expect(Mathf.Abs(deck.AudioScroll - bottom) < .1f, "audio scroll to bottom");
                }
                for (int i = start; i < start + 3; i++)
                {
                    yield return PanelEvent(EventType.MouseDown, Thumb(i, 1));
                    yield return PanelEvent(EventType.MouseDrag, Thumb(i, values[i]));
                    Expect(Mathf.Abs(values[i] - levels[i]) < .003f, "volume drag " + i);
                    yield return PanelEvent(EventType.MouseUp, Thumb(i, values[i]));
                }
                foreach (string code in new[] { "zh", "zh-TW", "ja", "en" })
                {
                    Expect(deck.ChangeLanguage(library, code), "volume language " + code);
                    yield return Capture("levels-" + start + "-" + code);
                }
            }
            Expect(deck.ChangeLanguage(library, locale), "restore volume language");
            if (music && music.clip)
            {
                var pair = audio.GetComponents<AudioSource>().Where(x => x.clip == music.clip).ToArray();
                Expect(pair.Length == 2 && pair.All(x => Mathf.Abs(x.volume - audio.Track.Gain * .2f) < .003f)
                    && music.timeSamples == frozen, "paused scheduled pair gain and clock");
            }
            if (bed) Expect(baseline > 0 && Mathf.Abs(bed.volume - baseline * .15f) < .003f, "ambient fade retained");
            Expect(Mathf.Abs(audio.VoiceLevel - .3f) < .003f && Mathf.Abs(buttons.Source.volume - .35f) < .003f,
                "voice and interface gains");
            Debug.Log($"PROBE_LEVELS {current.Info.Key} music={music?.volume:F4} voice={audio.VoiceLevel:F4} ambient={baseline:F4}->{bed?.volume:F4} ui={buttons.Source.volume:F4} touches={buttons.TouchCount} scroll={deck.AudioScroll:F3}");
            yield return PanelKey(KeyCode.M, modifiers: EventModifiers.Control);
            Expect(!mute, "ignore Ctrl+M in audio settings");
            yield return PanelKey(KeyCode.M, modifiers: EventModifiers.Alt);
            Expect(!mute, "ignore Alt+M in audio settings");
            yield return PanelKey(KeyCode.M);
            Expect(mute && buttons.Source.mute && (!music || music.mute) && deck.AudioSettingsVisible,
                "mute shortcut in audio settings");
            yield return PanelEvent(EventType.MouseDown, Thumb(5, .7f));
            yield return PanelEvent(EventType.MouseDrag, Thumb(5, .6f));
            yield return PanelEvent(EventType.MouseUp, Thumb(5, .6f));
            Expect(mute && buttons.Source.mute && Mathf.Abs(levels[5] - .6f) < .003f, "drag while muted");
            Debug.Log($"PROBE_LEVEL_KEY muted={mute} ui={levels[5]:F3} paused={paused} settings={deck.AudioSettingsVisible}");
            levels[5] = .7f;
            levels[0] = 0;
            levels[0] = float.NaN;
            buttons.Press(false);
            Expect(buttons.Source.mute && buttons.Source.volume == 0 && audio.VoiceLevel == 0 && (!music || music.mute),
                "zero master, preserve mute and ignore invalid input");
            levels[0] = .5f;
            Expect(buttons.Source.mute && Mathf.Abs(buttons.Source.volume - .35f) < .003f, "gain survives mute");
            yield return PanelKey(KeyCode.M);
            Expect(!mute && deck.AudioSettingsVisible && paused && Mathf.Abs(deck.AudioScroll - bottom) < .1f, "unmute without leaving audio settings");
            for (int i = 0; i < 6; i++) levels[i] = 1;
            Expect(AudioListener.volume == 0 && AudioListener.pause && !buttons.Source.mute && buttons.Source.volume == 1
                && (!music || !music.mute && Mathf.Approximately(music.volume, audio.Track.Gain) && music.timeSamples == frozen)
                && (!bed || Mathf.Approximately(bed.volume, baseline)), "restore original gains without restarting");
        }
    }
}
#endif
