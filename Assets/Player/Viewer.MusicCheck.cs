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
using UnityEngine.Networking;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        IEnumerator CheckMusicClock()
        {
            yield return CheckMusicClock(90001);
            yield return CheckMusicClock(20001);
        }

        IEnumerator CheckMusicClock(int id)
        {
            var track = library.MusicById(id);
            if (check == null || AudioListener.volume != 0 || AudioListener.pause || track == null ||
                !System.Uri.TryCreate(track.File, System.UriKind.Absolute, out var uri) || !uri.IsFile || uri.IsUnc)
            {
                Expect(false, "music clock requires the silent probe and local track " + id);
                yield break;
            }
            using var guard = library.OpenAudio(track.File, System.Threading.CancellationToken.None, out var verified);
            while (!verified.IsCompleted) yield return null;
            if (!verified.GetAwaiter().GetResult()) { Expect(false, "music checksum " + id); yield break; }
            using var request = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.OGGVORBIS);
            yield return request.SendWebRequest();
            var clip = request.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(request) : null;
            double loadedBy = Time.realtimeSinceStartupAsDouble + 5;
            while (clip && clip.loadState == AudioDataLoadState.Loading && Time.realtimeSinceStartupAsDouble < loadedBy)
                yield return null;
            if (!clip || clip.loadState != AudioDataLoadState.Loaded || clip.length < 2 ||
                !track.TryLoop(clip.frequency, clip.samples, out int first, out int last))
            {
                if (clip) Destroy(clip);
                Expect(false, "music clock segmented recording");
                yield break;
            }

            var clock = new MusicLoop(gameObject, track);
            try
            {
                double started = AudioSettings.dspTime;
                clock.Play(clip, true);
                if (id == 20001)
                {
                    // The 3-7 second region reuses the first source on the second pass.
                    double until = Time.realtimeSinceStartupAsDouble + 20;
                    for (int n = 1; n <= 3; n++)
                    {
                        while (clock.LoopCount < n && Time.realtimeSinceStartupAsDouble < until)
                        {
                            yield return null;
                            clock.Tick();
                        }
                        int sample = clock.Current.timeSamples;
                        Debug.Log($"PROBE_MUSIC_REPEAT count={clock.LoopCount} first={first} sample={sample}");
                        Expect(clock.LoopCount == n && clock.Current.isPlaying && first > 0 &&
                            sample >= first && sample < first + clip.frequency / 2, "repeat uses the configured start " + n);
                    }
                    var source = clock.Current;
                    clock.Restart();
                    yield return new WaitForSecondsRealtime(.2f);
                    clock.Tick();
                    Expect(clock.Current == source && source.isPlaying && source.timeSamples > 0 && source.timeSamples < first &&
                        clock.LoopCount == 0, "replay returns from the loop region to the intro");
                    until = Time.realtimeSinceStartupAsDouble + 9;
                    while (clock.LoopCount == 0 && Time.realtimeSinceStartupAsDouble < until)
                    {
                        yield return null;
                        clock.Tick();
                    }
                    Expect(clock.LoopCount == 1 && clock.Current.isPlaying && clock.Current.timeSamples >= first &&
                        clock.Current.timeSamples < first + clip.frequency / 2, "replay reschedules the next loop");
                    Debug.Log($"PROBE_REPLAY_REGION count={clock.LoopCount} first={first} sample={clock.Current.timeSamples}");
                    yield break;
                }
                double deadline = Time.realtimeSinceStartupAsDouble + 3;
                while (clock.Position < .4f && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
                clock.SetPaused(true);
                float frozen = clock.Position;
                double lead = AudioSettings.dspTime - started - frozen;
                var initial = clock.Current;
                yield return new WaitForSecondsRealtime(.42f);
                clock.Tick();
                Expect(frozen >= .4f && frozen < last / (float)clip.frequency && clock.Paused && !clock.Finished &&
                    clock.Position == frozen && clock.LoopCount == 0 &&
                    GetComponents<AudioSource>().All(s => s.clip != clip || !s.isPlaying), "pause cancels the scheduled repeat");

                AudioListener.pause = true;
                clock.SetPaused(false);
                yield return new WaitForSecondsRealtime(.42f);
                clock.Tick();
                Expect(!clock.Paused && !clock.Finished && clock.LoopCount == 0 &&
                    Mathf.Abs(clock.Position - frozen) < .02f, "listener holds a locally resumed pair");
                AudioListener.pause = false;
                deadline = Time.realtimeSinceStartupAsDouble + 3;
                bool sawFirst = false;
                while (clock.LoopCount < 2 && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    yield return null;
                    clock.Tick();
                    if (clock.LoopCount == 1 && clock.Current != initial && clock.Current.isPlaying) sawFirst = true;
                }
                int repeats = clock.LoopCount;
                Expect(sawFirst && repeats == 2 && clock.Current == initial && initial.isPlaying && initial.mute &&
                    clock.Position < .4f && !clock.Finished, "both sources resume their scheduled loop");

                clock.Play(clip, true, once: true);
                yield return new WaitForSecondsRealtime(.12f);
                clock.Current.timeSamples = clip.samples - clip.frequency;
                yield return new WaitForSecondsRealtime(.08f);
                clock.SetPaused(true);
                float nearEnd = clock.Position;
                yield return new WaitForSecondsRealtime(.15f);
                clock.Tick();
                Expect(clock.Paused && !clock.Finished && clock.Position == nearEnd && nearEnd > track.LoopEnd &&
                    !clock.Current.loop && GetComponents<AudioSource>().Count(s => s.clip == clip) == 1,
                    "full preview pauses beyond the scene loop");
                clock.SetPaused(false);
                deadline = Time.realtimeSinceStartupAsDouble + 3;
                while (!clock.Finished && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    yield return null;
                    clock.Tick();
                }
                Expect(clock.Finished && !clock.Current.isPlaying && clock.LoopCount == 0 &&
                    clock.Position == clock.Duration && Mathf.Approximately(clock.Duration, clip.length),
                    "single preview reaches the end of the full recording");
                Debug.Log($"PROBE_MUSIC_CLOCK frozen={frozen:F3} repeats={repeats} preview={nearEnd:F3}/{clock.Duration:F3} finished={clock.Finished} startDelta={lead:F3}");
            }
            finally
            {
                AudioListener.pause = false;
                clock.Release();
            }
            yield return null;
            Expect(!clip, "music clock test releases its private clip");
        }

        IEnumerator CheckSceneMusicEnds()
        {
            Request(library.Find("Home/10130"));
            while (pending != null || wanted != null) yield return null;
            Expect(current.Info.Key == "Home/10130" && !remember && AudioListener.volume == 0, "isolated song endings");
            current.Actor.Skip();
            var audio = current.Audio;
            foreach (int id in new[] { 10027, 10028, 257, 1502, 10009 })
            {
                if (id != 10027) audio.SelectMusic(library.MusicById(id));
                double until = Time.realtimeSinceStartupAsDouble + 5;
                while (audio.ChoosingSong && Time.realtimeSinceStartupAsDouble < until) yield return null;
                yield return new WaitForSecondsRealtime(.2f);
                var clock = audio.Music;
                var source = clock?.Current;
                if (audio.Track?.Id != id || !source || !source.clip || !source.isPlaying)
                {
                    Expect(false, "music load " + id);
                    yield break;
                }
                source.timeSamples = source.clip.samples - source.clip.frequency;
                yield return new WaitForSecondsRealtime(.2f);
                clock.SetPaused(true);
                float held = clock.Position;
                yield return new WaitForSecondsRealtime(.1f);
                Expect(held > clock.Duration - 1 && held == clock.Position && !clock.Finished, "pause before song end " + id);
                clock.SetPaused(false);
                yield return new WaitForSecondsRealtime(1.3f);
                bool stopped = !source.loop && !source.isPlaying && clock.Finished && clock.Position == clock.Duration;
                bool wrapped = source.loop && source.isPlaying && !clock.Finished && clock.Position < 2;
                Debug.Log($"PROBE_SONG_END id={id} custom={audio.CustomMusic} duration={clock.Duration:F3} held={held:F3} after={clock.Position:F3} stopped={stopped} wrapped={wrapped}");
                Expect(audio.Track.Id == id && audio.Music == clock && !audio.Previewing && (id == 10009 ? wrapped : stopped),
                    "scene music ending " + id);
                if (id == 10027 || id == 10009)
                {
                    Replay();
                    yield return new WaitForSecondsRealtime(.25f);
                    Expect(audio.Music == clock && clock.Current == source && !clock.Finished && source.isPlaying &&
                        clock.Position > 0 && clock.Position < 1 && source.loop == (id == 10009), "scene replay after end " + id);
                    Debug.Log($"PROBE_REPLAY_END id={id} wrapped={wrapped} sample={source.timeSamples}");
                    current.Actor.Skip();
                }
                if (id != 10028) continue;
                audio.TogglePlay();
                until = Time.realtimeSinceStartupAsDouble + 5;
                while (audio.ChoosingSong && Time.realtimeSinceStartupAsDouble < until) yield return null;
                yield return new WaitForSecondsRealtime(.2f);
                Expect(audio.Track.Id == id && audio.Previewing && !audio.Music.Finished && audio.Music.Current.isPlaying &&
                    audio.Music.Position > 0 && audio.Music.Position < 2, "manual replay after invalid loop");
            }
        }

        IEnumerator CheckSceneReplay()
        {
            current.Actor.Skip();
            if (!mute) ToggleSound();
            yield return new WaitForSecondsRealtime(.85f);
            var audio = current.Audio;
            var original = audio.Music?.Current;
            if (!original || !original.clip || original.timeSamples == 0)
            {
                Expect(false, "scene replay requires a playing original");
                yield break;
            }
            var clip = original.clip;
            int before = original.timeSamples;
            yield return ClickPanel(Control(3));
            yield return new WaitForSecondsRealtime(.16f);
            int restarted = original.timeSamples;
            Expect(current.Actor.Opening && audio.Music.Current == original && original.clip == clip &&
                original.mute && restarted > 0 && restarted < before && audio.Music.LoopCount == 0,
                "lobby replay restarts the muted original with its own clip");
            Talk();
            Expect(skipPrompt, "opening prompt after replay");
            ResolveSkip(true);
            yield return new WaitForSecondsRealtime(.08f);
            Expect(!current.Actor.Opening && original.timeSamples > restarted, "skip preserves music progress");
            Debug.Log($"PROBE_REPLAY_ORIGINAL before={before} replay={restarted} skip={original.timeSamples} muted={original.mute}");

            ToggleSound();
            var song = library.MusicById(2);
            audio.SelectMusic(song);
            double end = Time.realtimeSinceStartupAsDouble + 6;
            while (audio.ChoosingSong && Time.realtimeSinceStartupAsDouble < end) yield return null;
            yield return new WaitForSecondsRealtime(.5f);
            var selected = audio.Music.Current;
            before = selected.timeSamples;
            float level = selected.volume;
            Expect(audio.Track == song && audio.SavedTrack == song && before > 0, "custom track running");
            yield return ClickPanel(PlayControl);
            yield return ClickPanel(WindowAction(0));
            Expect(paused && deck.SettingsVisible, "settings while paused");
            yield return ClickPanel(Pixel(Deck.PreferencesTransport(2)));
            yield return new WaitForSecondsRealtime(.34f);
            int frozen = selected.timeSamples;
            Expect(!deck.Popup && paused && AudioListener.pause && current.Actor.Opening && frozen == 0 &&
                audio.Track == song && audio.SavedTrack == song && selected == audio.Music.Current &&
                !selected.mute && selected.volume == level, "settings replay holds the selected track at zero");
            yield return ClickPanel(PlayControl);
            yield return new WaitForSecondsRealtime(.26f);
            Expect(!paused && selected.isPlaying && selected.timeSamples > 0, "custom song resumes after replay");
            Debug.Log($"PROBE_REPLAY_CUSTOM id={song.Id} before={before} paused={frozen} resumed={selected.timeSamples} volume={selected.volume:F3}");

            current.Actor.Skip();
            audio.TogglePlay();
            Expect(audio.Music.Paused && audio.Music.Position > 0, "independent music pause");
            Replay();
            yield return new WaitForSecondsRealtime(.15f);
            Expect(!paused && audio.Music.Paused && audio.Music.Position == 0 && selected.timeSamples == 0 &&
                !selected.isPlaying && current.Actor.Elapsed > 0, "replay keeps independent music pause");
            audio.TogglePlay();
            yield return new WaitForSecondsRealtime(.2f);
            Expect(selected.isPlaying && selected.timeSamples > 0 && !audio.Music.Paused, "independent resume from zero");
            Debug.Log($"PROBE_REPLAY_INDEPENDENT resumed={selected.timeSamples}");
            current.Actor.Skip();
            var pendingTrack = library.MusicById(1);
            audio.Preview(pendingTrack);
            audio.Preview(pendingTrack);
            Expect(audio.ChoosingSong && audio.Track == song, "same preview pending at replay");
            Replay();
            yield return new WaitForSecondsRealtime(.45f);
            Expect(!audio.ChoosingSong && !audio.Previewing && audio.Track == song && audio.Music.Current == selected &&
                selected.timeSamples > 0 && selected.timeSamples < selected.clip.frequency, "late preview cannot replace replay");
            Debug.Log($"PROBE_REPLAY_PENDING id={audio.Track.Id} pending={audio.ChoosingSong} sample={selected.timeSamples}");
        }

        IEnumerator CheckPausedAudition()
        {
            if (remember || AudioListener.volume != 0 || paused || skipPrompt || current.Info.Key != "Home/10088")
            {
                Expect(false, "paused audition needs the isolated 10088 player");
                yield break;
            }
            var stage = current;
            var audio = stage.Audio;
            var original = audio.Track;
            var first = library.MusicById(1);
            var second = library.MusicById(2);
            var saved = audio.SavedTrack;
            var levels = deck.Levels;
            float master = levels[0], music = levels[1];
            bool muted = mute, covered = levels.Covered;
            IEnumerator WaitForPreview(MusicTrack track)
            {
                double end = Time.realtimeSinceStartupAsDouble + 8;
                while (audio.ChoosingSong && Time.realtimeSinceStartupAsDouble < end) yield return null;
                yield return new WaitForSecondsRealtime(.2f);
                Expect(!audio.ChoosingSong && audio.AuditionTrack == track && audio.CanAssign != audio.SelectionSaved &&
                    audio.AuditionSource && audio.AuditionSource.isPlaying, "paused preview loaded " + track.Id);
            }

            try
            {
                stage.Actor.Skip();
                if (mute) ToggleSound();
                yield return new WaitForSecondsRealtime(.4f);
                Pause();
                yield return new WaitForSecondsRealtime(.15f);
                var main = audio.Music.Current;
                int at = main.timeSamples;
                double pose = stage.Actor.Elapsed;
                bool Frozen() => current == stage && paused && Time.timeScale == 0 && AudioListener.pause &&
                    stage.Actor.Elapsed == pose && audio.Track == original && audio.SavedTrack == saved &&
                    audio.Music.Current == main && main.timeSamples == at;
                Expect(at > 0 && Frozen() && !audio.AuditionSource, "pause alone starts no preview");

                audio.Preview(first);
                audio.Preview(second);
                if (audio.ChoosingSong) Expect(!audio.AssignCurrent(), "pending song cannot be saved");
                yield return WaitForPreview(second);
                var preview = audio.AuditionSource;
                if (!preview) yield break;
                int sample = preview.timeSamples;
                yield return new WaitForSecondsRealtime(.25f);
                Expect(Frozen() && preview != main && preview.ignoreListenerPause && !preview.ignoreListenerVolume &&
                    !preview.mute && preview.timeSamples > sample, "only the requested preview advances");
                Debug.Log($"PROBE_AUDITION track={audio.AuditionTrack?.Id} preview={sample}/{preview.timeSamples} main={at}/{main.timeSamples} paused={paused}");

                audio.TogglePlay();
                yield return new WaitForSecondsRealtime(.1f);
                sample = preview.timeSamples;
                yield return new WaitForSecondsRealtime(.15f);
                Expect(audio.AuditionPaused && preview.timeSamples == sample && Frozen(), "local preview pause");
                audio.TogglePlay();
                yield return new WaitForSecondsRealtime(.25f);
                Expect(!audio.AuditionPaused && preview.timeSamples > sample && Frozen(), "local preview resume");
                ToggleSound();
                Expect(mute && main.mute && preview.mute, "preview respects mute");
                levels.Covered = true;
                ToggleSound();
                Expect(!mute && !preview.mute && preview.volume == 0 && main.volume == 0, "covered preview stays silent");
                levels[0] = .5f;
                levels[1] = .4f;
                levels.Covered = false;
                Expect(Mathf.Approximately(preview.volume, Mathf.Clamp01(second.Gain) * .2f) && Frozen(),
                    "volume and cover changes keep both clocks independent");

                audio.MoveMusic(-1);
                yield return WaitForPreview(first);
                Expect(!preview && Frozen(), "replace the old preview and keep the original");
                preview = audio.AuditionSource;
                var discard = preview ? preview.clip : null;
                audio.CancelAudition();
                yield return null;
                Expect(!preview && !discard && !audio.AuditionSource && audio.AuditionTrack == null &&
                    !audio.CanAssign && Frozen(), "cancel releases only the audition");
                audio.Preview(first);
                audio.CancelAudition();
                yield return new WaitForSecondsRealtime(.3f);
                Expect(!audio.ChoosingSong && !audio.AuditionSource && Frozen(), "late preview cannot restart after cancel");
                var foreign = Library.Open(library.Root).MusicById(2);
                audio.Preview(first);
                audio.Preview(foreign);
                Expect(audio.MusicError && !audio.ChoosingSong && !audio.AssignCurrent() && Frozen(),
                    "unavailable preview does not assign the original");
                audio.MusicError = false;
                yield return new WaitForSecondsRealtime(.2f);
                Expect(!audio.AuditionSource && Frozen(), "no stale completion after a failed preview");
                Debug.Log($"PROBE_AUDITION_CANCEL held={at}/{main.timeSamples} frozen={Frozen()}");

                audio.Preview(second);
                yield return WaitForPreview(second);
                preview = audio.AuditionSource;
                if (!preview) yield break;
                var adopted = preview.clip;
                Expect(preview.timeSamples > 0 && Frozen(), "original remains frozen until save");
                bool committed = audio.AssignCurrent();
                Expect(committed, "save an already decoded preview");
                if (!committed) yield break;
                var replacement = audio.Music.Current;
                yield return new WaitForSecondsRealtime(.2f);
                Expect(!preview && !main && !audio.AuditionSource && !audio.Previewing && audio.CustomMusic &&
                    audio.SavedTrack == second && audio.Track == second && replacement.clip == adopted &&
                    !replacement.ignoreListenerPause && replacement.timeSamples == 0 && AudioListener.pause &&
                    stage.Actor.Elapsed == pose, "saved music waits at the beginning in a paused scene");
                Pause();
                yield return new WaitForSecondsRealtime(.4f);
                Expect(!paused && !AudioListener.pause && audio.PlayingMusic && replacement.timeSamples > 0 &&
                    audio.Track == second && !audio.AuditionSource, "resume the saved scene music");
                Debug.Log($"PROBE_AUDITION_SAVE id={audio.SavedTrack?.Id} samples={replacement.timeSamples} paused={paused}");

                Pause();
                int held = replacement.timeSamples;
                audio.Preview(second);
                yield return WaitForPreview(second);
                Expect(audio.SelectionSaved && !audio.CanAssign && !audio.AssignCurrent() && audio.Music.Current == replacement &&
                    replacement.timeSamples == held, "previewing the saved track cannot replace its own paused source");
                Debug.Log($"PROBE_AUDITION_SAME held={held}/{replacement.timeSamples} saved={audio.SelectionSaved}");
                audio.Preview(first);
                Pause();
                yield return new WaitForSecondsRealtime(.35f);
                Expect(!audio.ChoosingSong && !audio.AuditionSource && audio.Music.Current == replacement &&
                    audio.Track == second && audio.PlayingMusic, "resume cancels an unfinished audition");
            }
            finally
            {
                audio.CancelAudition();
                levels.Covered = covered;
                levels[0] = master;
                levels[1] = music;
                if (mute != muted) ToggleSound();
                if (paused) Pause();
            }
        }

        IEnumerator CheckAuditionPreferences(string phase)
        {
            if (Application.productName != AppIdentity.TestName || preferencePhase != "music" || !remember ||
                check == null || AudioListener.volume != 0 || current.Info.Key != "Home/10088" ||
                phase is not ("write" or "restore"))
            {
                Expect(false, "audition persistence requires the dedicated, silent test product");
                yield break;
            }

            string key = current.Info.Key + "/music", enabled = current.Info.Key + "/customMusic";
            const string backup = "Probe/Audition";
            var audio = current.Audio;
            var second = library.MusicById(2);
            bool writing = phase == "write";
            if (PlayerPrefs.HasKey(backup) == writing)
            {
                Expect(false, "audition preference backup missing or already in use");
                yield break;
            }
            if (writing)
            {
                PlayerPrefs.SetInt(backup, (PlayerPrefs.HasKey(key) ? 1 : 0) | (PlayerPrefs.HasKey(enabled) ? 2 : 0));
                PlayerPrefs.SetString(backup + "/id", PlayerPrefs.GetString(key));
                PlayerPrefs.SetInt(backup + "/enabled", PlayerPrefs.GetInt(enabled));
                PlayerPrefs.Save();
            }
            IEnumerator WaitForSong()
            {
                double end = Time.realtimeSinceStartupAsDouble + 8;
                while (audio.ChoosingSong && Time.realtimeSinceStartupAsDouble < end) yield return null;
                Expect(!audio.ChoosingSong, "preference song loading completed");
                yield return new WaitForSecondsRealtime(.15f);
            }
            bool ready = false;
            try
            {
                current.Actor.Skip();
                yield return new WaitForSecondsRealtime(.4f);
                Debug.Log($"PROBE_PLAYER phase={phase} size={Screen.width}x{Screen.height} tracks={library.Playlist().Count} initial={audio.Track?.Id} custom={audio.CustomMusic}");
                if (writing)
                {
                    audio.SelectMusic(library.MusicById(3));
                    yield return WaitForSong();
                    Pause();
                    audio.Preview(second);
                    yield return WaitForSong();
                    string before = PlayerPrefs.GetString(key);
                    Expect(before == "3" && audio.AuditionTrack == second && audio.AssignCurrent(), "only save commits paused audition");
                    string selected = PlayerPrefs.GetString(key);
                    audio.Preview(library.MusicById(1));
                    yield return WaitForSong();
                    Expect(audio.AuditionTrack?.Id == 1, "second paused audition loaded");
                    audio.CancelAudition();
                    Expect(paused && selected == "2" && audio.Music.Current.timeSamples == 0, "saved track waits for resume");
                    Debug.Log($"PROBE_PLAYER_SAVE preview={before} save={selected} nextPreview={PlayerPrefs.GetString(key)}");
                    PlayerPrefs.Save();
                }
                else
                {
                    int start = audio.Music.Current.timeSamples;
                    yield return new WaitForSecondsRealtime(.35f);
                    Expect(!paused && !AudioListener.pause && audio.Music.Current.timeSamples > start, "restored song advances");
                }
                Expect(second != null && audio.Track == second && audio.SavedTrack == second && audio.CustomMusic &&
                    !audio.Previewing && !audio.AuditionSource && PlayerPrefs.GetString(key) == "2" &&
                    PlayerPrefs.GetInt(enabled) == 1, "cancelled audition cannot replace the saved song");
                ready = failures == 0;
                Debug.Log($"PROBE_AUDITION_PREF phase={phase} saved={audio.SavedTrack?.Id} ready={ready}");
            }
            finally
            {
                if (!writing || !ready)
                {
                    int flags = PlayerPrefs.GetInt(backup);
                    if ((flags & 1) != 0) PlayerPrefs.SetString(key, PlayerPrefs.GetString(backup + "/id"));
                    else PlayerPrefs.DeleteKey(key);
                    if ((flags & 2) != 0) PlayerPrefs.SetInt(enabled, PlayerPrefs.GetInt(backup + "/enabled"));
                    else PlayerPrefs.DeleteKey(enabled);
                    PlayerPrefs.DeleteKey(backup + "/id");
                    PlayerPrefs.DeleteKey(backup + "/enabled");
                    PlayerPrefs.DeleteKey(backup);
                    PlayerPrefs.Save();
                }
            }
        }

        IEnumerator CheckMusicWindow(string phase)
        {
            if (Arg("--audition") == "yes")
            {
                yield return CheckAuditionPreferences(phase);
                yield break;
            }
            if (phase == "audition")
            {
                yield return CheckPausedAudition();
                yield break;
            }
            if (phase == "replay")
            {
                yield return CheckSceneReplay();
                yield break;
            }
            if (phase == "clock")
            {
                yield return CheckMusicClock();
                yield break;
            }
            var audio = current.Audio;
            current.Actor.Skip();
            if (mute) ToggleSound();
            yield return new WaitForSecondsRealtime(.4f);
            var songs = library.Playlist();
            var first = songs[0];
            var second = songs[1];
            float width = Deck.UiWidth < 1024 ? 402 : Deck.UiWidth < 1360 ? 432 : 456;
            float height = Mathf.Min(804, Deck.UiHeight - (Deck.UiHeight < 620 ? 28 : 44));
            var sheet = new Rect(Deck.UiWidth - width - 24, (Deck.UiHeight - height) / 2, width, height);
            Vector2 At(float x, float y) => Pixel(sheet.position + new Vector2(x, y));
            var close = At(width - 34, 29);
            var header = At(width / 2, 266);
            var query = At(width / 2, 307);
            var clear = At(width - 38, 307);
            var save = At(width / 2 + 106, height - 35);
            var outside = Pixel(new Vector2(60, Deck.UiHeight / 2));
            IEnumerator Song(int index)
            {
                if (deck.Music.Scroll > 0) yield return PanelEvent(EventType.ScrollWheel, At(width/2,359), -999);
                yield return ClickPanel(At(width / 2, 359 + index * 50));
            }
            IEnumerator Transport(int slot) => ClickPanel(At(width / 2 + slot * 64, 176));
            IEnumerator Loaded(MusicTrack track, bool audition = false)
            {
                double end = Time.realtimeSinceStartupAsDouble + 5;
                while (audio.ChoosingSong && Time.realtimeSinceStartupAsDouble < end) yield return null;
                yield return null;
                Expect((audition ? audio.AuditionTrack == track && audio.AuditionSource : audio.Track == track) &&
                    !audio.ChoosingSong && !audio.MusicError && (audition || audio.HasMainClip) &&
                    audio.CanAssign == !(audio.SelectionSaved || audio.SelectionOriginal), "music loaded " + track.Id);
            }

            int Contrast(Vector2 center, Vector2 background, int radius)
            {
                var frame = ReadFrame();
                Color32 Read(int x, int y) => frame.GetPixel(x, Screen.height - 1 - y);
                int count = 0;
                int bx = Mathf.RoundToInt(background.x), by = Mathf.RoundToInt(background.y);
                if (bx >= 0 && bx < Screen.width && by >= 0 && by < Screen.height)
                {
                    Color32 sample = Read(bx, by);
                    float edge = radius * Deck.UiScale;
                    for (int y = Mathf.Max(0, (int)(center.y - edge)); y < Mathf.Min(Screen.height, center.y + edge); y++)
                    for (int x = Mathf.Max(0, (int)(center.x - edge)); x < Mathf.Min(Screen.width, center.x + edge); x++)
                    {
                        Color32 c = Read(x, y);
                        if (Mathf.Abs(c.r - sample.r) + Mathf.Abs(c.g - sample.g) + Mathf.Abs(c.b - sample.b) > 100) count++;
                    }
                }
                Destroy(frame);
                return count;
            }

            void CheckArrow()
            {
                int pixels = Contrast(At(width - 34, 266), At(width - 21, 266), 10);
                Debug.Log($"PROBE_PLAYER_ARROW expanded={deck.Music.Expanded} pixels={pixels}");
                Expect(pixels > 8 * Deck.UiScale * Deck.UiScale, "playlist chevron in the sheet header");
            }

            void CheckSlideFrame(bool returning)
            {
                var (tab, panel) = deck.Music.Offsets;
                float shift = panel * (width + 24) / (1000 / 3f);
                int pixels = Contrast(At(shift + 48, 122), At(shift + 10, 122), 9);
                Debug.Log($"PROBE_PLAYER_SLIDE returning={returning} tab={tab:F3} panel={panel:F3} pixels={pixels}");
                Expect(deck.Music.Closing == returning && deck.Popup && deck.Blocks(outside) &&
                    pixels > 90 * Deck.UiScale * Deck.UiScale, "visible moving music card blocks scene input");
            }

            IEnumerator Open(bool sample = false)
            {
                yield return ClickPanel(Control(1));
                if (sample)
                {
                    double end = Time.realtimeSinceStartupAsDouble + 1;
                    while (deck.Music.Offsets.panel > 220 && Time.realtimeSinceStartupAsDouble < end) yield return null;
                    yield return Capture("player-opening");
                    CheckSlideFrame(false);
                }
                yield return new WaitForSecondsRealtime(.35f);
                Expect(deck.Popup && deck.Music.Visible && deck.Music.Expanded && deck.Music.Count == songs.Count &&
                    deck.Blocks(outside), "music opens with the playlist and blocks scene input");
            }
            Debug.Log($"PROBE_PLAYER phase={phase} size={Screen.width}x{Screen.height} tracks={songs.Count} initial={audio.Track?.Id} custom={audio.CustomMusic}");
            Expect(first.Id == 1 && second.Id == 2 && songs.Select(t => t.File).Distinct().Count() == songs.Count,
                "playlist fixtures and unique recordings");
            if (phase == "restore")
            {
                yield return Loaded(second);
                Expect(audio.CustomMusic && audio.SavedTrack == second && !audio.Previewing, "restore only saved track");
                yield return Open();
                yield return ClickPanel(At(62, height - 35));
                yield return Loaded(library.Music(current.Info));
                Expect(!audio.CustomMusic && audio.SavedTrack == second && !audio.Previewing, "restore scene original");
                yield return ClickPanel(save);
                Expect(!audio.CustomMusic && audio.SavedTrack == second, "original cannot overwrite the previous custom song");
                yield return ClickPanel(At(168, height - 35));
                yield return Loaded(second);
                Expect(audio.CustomMusic && !audio.Previewing, "restore last saved music");
                PlayerPrefs.DeleteKey(current.Info.Key + "/music");
                PlayerPrefs.DeleteKey(current.Info.Key + "/customMusic");
                yield break;
            }
            if (phase == "write")
            {
                string key = current.Info.Key + "/music";
                audio.SelectMusic(songs[2]);
                yield return Loaded(songs[2]);
                Expect(PlayerPrefs.GetString(key) == "3", "distinct baseline selection");
                yield return Open();
                yield return Song(1);
                yield return Loaded(second);
                string beforeSave = PlayerPrefs.GetString(key);
                yield return ClickPanel(save);
                string saved = PlayerPrefs.GetString(key);
                yield return Song(0);
                yield return Loaded(first);
                Debug.Log($"PROBE_PLAYER_SAVE preview={beforeSave} save={saved} nextPreview={PlayerPrefs.GetString(key)}");
                Expect(beforeSave == "3" && saved == "2" && PlayerPrefs.GetString(key) == "2" &&
                    audio.SavedTrack == second && audio.Previewing, "only explicit save may persist preview");
                PlayerPrefs.Save();
                yield break;
            }

            var moving = Deck.MusicPanel.SlideOffsets(.05f);
            var reverse = Deck.MusicPanel.SlideOffsets(.25f, .025f);
            Expect(moving.tab > 0 && moving.panel > 0 && moving.panel < Deck.MusicPanel.SlideOffsets(0).panel &&
                reverse.tab > moving.tab && Deck.MusicPanel.SlideOffsets(.05f, 0) == moving &&
                Deck.MusicPanel.SlideOffsets(.25f).panel == 0, "continuous panel entry and early reversal");
            foreach (var locale in new[] { "zh", "zh-TW", "ja", "en" })
            {
                Expect(deck.ChangeLanguage(library, locale), "music locale " + locale);
                yield return Open(locale == "zh");
                yield return Capture("queue-" + locale);
                if (locale == "zh") CheckArrow();
                yield return ClickPanel(header);
                Expect(!deck.Music.Expanded && deck.Popup, "collapse playlist without leaving the player");
                yield return Capture("player-" + locale);
                if (locale == "zh") CheckArrow();
                yield return ClickPanel(header);
                Expect(deck.Music.Expanded && deck.Music.Count == songs.Count, "reopen playlist");
                yield return ClickPanel(close);
                Expect(deck.Popup && deck.Music.Closing && deck.Blocks(outside), "closing animation blocks scene");
                if (locale == "zh")
                {
                    yield return new WaitForSecondsRealtime(.15f);
                    yield return Capture("player-closing");
                }
                else if (locale == "zh-TW")
                {
                    double end = Time.realtimeSinceStartupAsDouble + 1;
                    while (deck.Music.Closing && deck.Music.Offsets.panel < 30 && Time.realtimeSinceStartupAsDouble < end)
                        yield return null;
                    yield return Capture("player-returning");
                    CheckSlideFrame(true);
                }
                else if (locale == "ja")
                {
                    yield return ClickPanel(Control(1));
                    Expect(deck.Music.Closing && GUIUtility.hotControl == 0, "exit ignores the music shortcut beneath it");
                }
                yield return new WaitForSecondsRealtime(.3f);
                Expect(!deck.Popup && !deck.Music.Visible && GUIUtility.hotControl == 0, "close music button");
            }
            Expect(deck.ChangeLanguage(library, "zh"), "music reset locale");
            yield return Open();
            yield return ClickPanel(save);
            Expect(audio.SelectionOriginal && !audio.CanAssign && !audio.AssignCurrent() && audio.SavedTrack == null &&
                !audio.UseCustomMusic, "the native song does not need a custom assignment");
            yield return PanelKey(KeyCode.M);
            Expect(mute && audio.Music.Current.mute, "mute shortcut when search is unfocused");
            yield return PanelKey(KeyCode.M);
            Expect(!mute && !audio.Music.Current.mute, "unmute shortcut in player");
            yield return Transport(0);
            float frozen = audio.Music.Position;
            yield return new WaitForSecondsRealtime(.2f);
            Expect(!paused && audio.Music.Paused && audio.Music.Position == frozen, "local pause");
            yield return Capture("player-paused");
            yield return Transport(0);
            yield return new WaitForSecondsRealtime(.2f);
            Expect(!audio.Music.Paused && audio.Music.Position > frozen, "local resume");

            // A stale catalog entry cannot take over either the active clip or the pending request.
            var original = audio.Track;
            var retained = audio.Music.Current;
            var stale = Library.Open(library.Root).MusicById(second.Id);
            Expect(stale != null && stale != second, "stale choice fixture");
            audio.Preview(first);
            audio.Preview(stale);
            yield return new WaitForSecondsRealtime(.25f);
            Expect(audio.MusicError && !audio.ChoosingSong && audio.Music.Current == retained &&
                audio.Track == original && audio.PlayingMusic && audio.SavedTrack == null, "failed switch retains original");
            yield return Capture("player-error");
            yield return PanelKey(KeyCode.F, modifiers: EventModifiers.Control);
            yield return PanelKey(KeyCode.DownArrow);
            yield return PanelKey(KeyCode.Return);
            yield return Loaded(first);
            Expect(!audio.MusicError && audio.Previewing && audio.SavedTrack == null, "keyboard retry clears the error");
            Debug.Log($"PROBE_PLAYER_RETRY original={original?.Id} recovered={audio.Track?.Id} error={audio.MusicError}");

            string artist = library.MusicInfo(first).author;
            int byArtist = songs.Count(t => library.MusicInfo(t).author == artist);
            yield return ClickPanel(query);
            foreach (char c in artist) yield return PanelKey(KeyCode.None, c);
            Expect(byArtist > 0 && deck.Music.Count >= byArtist && deck.Music.Count < songs.Count, "artist search");
            yield return ClickPanel(clear);
            Expect(deck.Music.Count == songs.Count && deck.Music.Scroll == 0, "clear music search");
            string number = songs[songs.Count - 1].Id.ToString();
            foreach (char c in number) yield return PanelKey(KeyCode.None, c);
            Expect(deck.Music.Count == 1, "search by final track ID");
            yield return ClickPanel(clear);
            foreach (var c in "luminous") yield return PanelKey(c == 'm' ? KeyCode.M : KeyCode.None, c);
            Expect(!mute, "search absorbs mute shortcut");
            Expect(deck.Music.Count == 2, "filter by native title");
            deck.Music.Open(library,current);
            Expect(deck.Music.Count == 2 && deck.Music.Expanded, "reopening the current sheet preserves its filter");
            yield return Capture("player-filter");
            yield return Song(0);
            yield return Loaded(second);
            Expect(!audio.CustomMusic && audio.SavedTrack == null && audio.Previewing, "preview without saving");
            yield return ClickPanel(save);
            Expect(audio.SavedTrack == second && audio.CustomMusic && deck.Notice.EndsWith("2"), "save and toast");
            yield return new WaitForSecondsRealtime(.5f);
            yield return Capture("player-saved");
            var active = audio.Music;
            yield return ClickPanel(save);
            Expect(audio.Music == active && audio.SelectionSaved && !audio.CanAssign && !audio.AssignCurrent() &&
                audio.SavedTrack == second, "repeat save leaves playback intact");
            yield return PanelKey(KeyCode.Escape);
            Expect(!deck.Music.Expanded && deck.Music.Visible, "escape closes list");
            yield return Transport(-1);
            yield return Loaded(first);
            yield return Transport(1);
            yield return Loaded(second);
            yield return Transport(-2);
            yield return Transport(2);
            Expect(audio.Repeat && audio.Shuffle, "toggle transport modes");
            yield return Transport(1);
            double until = Time.realtimeSinceStartupAsDouble + 5;
            while (audio.ChoosingSong && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Expect(!audio.ChoosingSong && audio.Track != second && audio.SavedTrack == second && audio.Previewing,
                "shuffle changes only playback");
            yield return Transport(-2);
            audio.Preview(second);
            yield return Loaded(second);
            IEnumerator Finish(MusicTrack wanted)
            {
                var prior = audio.Music.Current.clip;
                audio.Music.Current.timeSamples = prior.samples - prior.frequency / 3;
                double end = Time.realtimeSinceStartupAsDouble + 5;
                bool repeat = audio.Repeat;
                while ((repeat ? audio.Music.Position > 1 : audio.Music.Current.clip == prior) &&
                    Time.realtimeSinceStartupAsDouble < end) yield return null;
                yield return Loaded(wanted);
                Expect((audio.Music.Current.clip == prior) == repeat && audio.Music.Position < 1 && audio.PlayingMusic,
                    "automatic playback and clip ownership " + wanted.Id);
            }
            yield return Finish(second);
            yield return Transport(2);
            yield return Finish(songs[2]);
            Expect(!audio.Shuffle && !audio.Repeat && audio.SavedTrack == second, "playback modes and saved track are independent");
            Pause();
            yield return new WaitForSecondsRealtime(.15f);
            var main = audio.Music.Current;
            float heldAt = audio.Music.Position;
            bool Frozen() => paused && AudioListener.pause && audio.Music.Current == main && audio.Track == songs[2] &&
                audio.Music.Position == heldAt && !audio.Music.Finished && audio.SavedTrack == second;
            audio.Preview(songs[3]);
            audio.Preview(songs[2]);
            yield return Loaded(songs[2], true);
            var audition = audio.AuditionSource;
            int auditionSample = audition ? audition.timeSamples : 0;
            yield return new WaitForSecondsRealtime(.25f);
            Expect(Frozen(), "paused main music stays frozen");
            Expect(audition && audition.timeSamples > auditionSample && audio.AuditionTrack == songs[2],
                "only the latest temporary preview advances");
            Pause();
            yield return new WaitForSecondsRealtime(.25f);
            Expect(!audition && audio.Music.Position > heldAt && audio.SavedTrack == second, "resume the original without saving");

            Pause();
            yield return new WaitForSecondsRealtime(.15f);
            heldAt = audio.Music.Position;
            yield return ClickPanel(header);
            yield return Song(0);
            yield return Loaded(first, true);
            yield return Transport(2);
            Expect(Frozen() && audio.AuditionSource && audio.AuditionSource.loop && audio.Repeat, "loop only the preview");
            yield return Transport(2);
            yield return ClickPanel(At(width - 73, 229));
            Expect(Frozen() && !audio.AuditionSource && !audio.CanAssign && !audio.Repeat, "cancel preview in the sheet");
            yield return Song(1);
            yield return Loaded(second, true);
            var ending = audio.AuditionSource;
            Expect(Frozen() && deck.Blocks(outside), "audition blocks the scene");
            yield return ClickPanel(outside);
            Expect(deck.Music.Closing && deck.Blocks(outside) && !audio.AuditionSource && Frozen(),
                "outside press ends audition at exit start without click-through");
            yield return new WaitForSecondsRealtime(.35f);
            Expect(!deck.Popup && !deck.Expanded && !ending && !audio.ChoosingSong && Frozen(),
                "sheet exit releases the preview and keeps the scene paused");
            Debug.Log($"PROBE_PLAYER_EXIT frozen={Frozen()} audition={audio.AuditionTrack?.Id ?? 0} saved={audio.SavedTrack?.Id}");
            Pause();
            yield return Open();
            var middle = At(width / 2, 359);
            float before = deck.Music.Scroll;
            yield return PanelEvent(EventType.ScrollWheel, middle, 3);
            Expect(deck.Music.Scroll > before, "playlist wheel");
            var high = At(width / 2, 344);
            yield return PanelEvent(EventType.MouseDown, At(width / 2, height - 82));
            yield return PanelEvent(EventType.MouseDrag, high);
            yield return PanelEvent(EventType.MouseUp, high);
            Expect(deck.Music.Scroll > 150 && audio.Track == songs[2] && !audio.ChoosingSong, "drag suppresses click");
            yield return PanelEvent(EventType.MouseDown, middle);
            OnApplicationFocus(false);
            yield return PanelEvent(EventType.MouseUp, middle);
            Expect(!audio.ChoosingSong && audio.Track == songs[2], "focus loss cancels selection");
            yield return ClickPanel(At(width - 21.5f, height - 72));
            Expect(deck.Music.Scroll > 13000, "scrollbar end");
            yield return Capture("queue-end");
            yield return ClickPanel(query);
            foreach (var c in "zzzzzz") yield return PanelKey(KeyCode.None, c);
            Expect(deck.Music.Count == 0, "empty search");
            yield return Capture("queue-empty");
            yield return PanelKey(KeyCode.Escape);
            yield return PanelKey(KeyCode.Escape);
            yield return new WaitForSecondsRealtime(.3f);
            Expect(!deck.Popup && audio.SavedTrack == second, "close music without changing selection");
            Debug.Log($"PROBE_PLAYER_FLOW saved={audio.SavedTrack?.Id} track={audio.Track?.Id} count={songs.Count} listener={AudioListener.volume}");
            if (Screen.height != 720 || Screen.width != 1280) yield break;
            yield return Open();
            audio.Preview(first);
            Request(library.Find("Scenario/9000200001"));
            double deadline = Time.realtimeSinceStartupAsDouble + 20;
            while ((pending != null || wanted != null) && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            bool story = pending == null && wanted == null && !deck.Popup && current.Info.Scenario && current.Audio.Track == null;
            Expect(story, "change scene during preview load");
            if (!story) yield break;
            Replay();
            yield return null;
            Expect(current.Audio.Music == null && !current.Audio.ChoosingSong, "no music to create for silent story replay");
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.4f);
            audio = current.Audio;
            yield return Open();
            yield return Capture("player-story");
            yield return Transport(0);
            yield return Loaded(first);
            Expect(audio.Previewing && audio.SavedTrack == null, "story independent from lobby");
            yield return ClickPanel(close);
            yield return new WaitForSecondsRealtime(.3f);
            Expect(!deck.Popup && audio.PlayingMusic && audio.Track == first, "closing keeps the story preview running");
            yield return CheckMusicClock();
            yield return CheckSceneMusicEnds();
        }

        IEnumerator CheckMusicSelection()
        {
            if (check == null || AudioListener.volume != 0 || paused || skipPrompt || current.Info.Key != "Home/10088")
            {
                Expect(false, "music selection requires the silent 10088 probe");
                yield break;
            }
            var audio = current.Audio;
            var original = library.Music(current.Info);
            var choices = library.Playlist();
            var alias = choices.FirstOrDefault(t => t.Id == 135);
            var first = choices.FirstOrDefault(t => t.Id == 1);
            var second = choices.FirstOrDefault(t => t.Id == 2);
            if (original?.Id != 10023 || alias?.File != original.File || first == null || second == null
                || first.File == second.File || audio.Track != original || audio.CustomMusic || !audio.PlayingMusic)
            {
                Expect(false, "music selection fixtures and initial scene track");
                yield break;
            }
            bool enabledBefore = !audio.Music.Current.mute;
            var ambient = audio.Effects.Ambient;

            IEnumerator Change(MusicTrack choice, bool muted, MusicTrack superseded = null)
            {
                var wanted = choice ?? original;
                var saved = choice ?? audio.SavedTrack;
                var retired = audio.Music.Current.clip;
                var sources = audio.GetComponents<AudioSource>().Where(s => s.clip == retired).ToArray();
                if (superseded != null) audio.SelectMusic(superseded);
                audio.SelectMusic(choice);
                Expect(audio.Music.Current.clip == retired, "retain music during asynchronous switch");
                double until = Time.realtimeSinceStartupAsDouble + 5;
                while ((audio.Track != wanted || !audio.Music.Current.clip || (!paused && !audio.PlayingMusic))
                    && Time.realtimeSinceStartupAsDouble < until) yield return null;
                yield return null; // Object.Destroy retires both scheduled sources at the end of the frame.
                var source = audio.Music.Current;
                var clip = source.clip;
                var active = audio.GetComponents<AudioSource>().Where(s => s.clip == clip).ToArray();
                int count = clip && wanted.TryLoop(clip.frequency, clip.samples, out _, out _) ? 2 : 1;
                Expect(audio.Track == wanted && audio.SavedTrack == saved && audio.CustomMusic == (choice != null)
                    && clip && clip.loadState == AudioDataLoadState.Loaded && (paused || audio.PlayingMusic),
                    "commit music selection " + wanted.Id);
                Expect(active.Length == count && active.All(s => s.mute == muted && Mathf.Approximately(s.volume, wanted.Gain * deck.Levels.Music)),
                    "music gain, mute and scheduled pair " + wanted.Id);
                Expect(!retired && sources.Length > 0 && sources.All(s => !s), "release previous music " + wanted.Id);
                Expect(ambient && audio.Effects.Ambient == ambient && ambient.mute == muted && AudioListener.volume == 0,
                    "ambient source and silent listener " + wanted.Id);
                Debug.Log($"PROBE_MUSIC_SELECTION id={audio.Track?.Id} custom={audio.CustomMusic} saved={audio.SavedTrack?.Id} superseded={superseded?.Id} gain={source.volume:F3} muted={source.mute} paused={paused} sources={active.Length}");
            }

            try
            {
                deck.Levels[1] = .4f;
                audio.EnableSound(false);
                yield return Change(alias, true);
                audio.EnableSound(true);
                Expect(!audio.Music.Current.mute && audio.PlayingMusic, "unmute selected alias");
                Pause();
                yield return Change(first, false);
                int frozen = audio.Music.Current.timeSamples;
                yield return new WaitForSecondsRealtime(.2f);
                Expect(AudioListener.pause && audio.Music.Current.timeSamples == frozen && !audio.AuditionSource,
                    "selection stays paused without starting a preview");
                Pause();
                double until = Time.realtimeSinceStartupAsDouble + 2;
                while (audio.Music.Current.timeSamples == frozen && Time.realtimeSinceStartupAsDouble < until)
                    yield return null;
                Expect(audio.PlayingMusic && audio.Music.Current.timeSamples > frozen, "selected music resumes");

                yield return Change(second, false, alias);
                yield return Change(null, false, first);
                deck.Levels[1] = 1;
                var restored = audio.Music.Current.clip;
                audio.SelectMusic(alias);
                audio.SelectMusic(null);
                yield return new WaitForSecondsRealtime(.25f);
                Expect(audio.Track == original && audio.Music.Current.clip == restored && audio.PlayingMusic
                    && !audio.CustomMusic && audio.SavedTrack == second && Mathf.Approximately(audio.Music.Current.volume, .6f),
                    "cancel pending selection without restarting original or forgetting last choice");
            }
            finally
            {
                deck.Levels[1] = 1;
                if (paused) Pause();
                audio.SelectMusic(null);
                audio.EnableSound(enabledBefore);
            }
        }
    }
}
#endif
