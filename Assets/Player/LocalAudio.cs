// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;
#if AOZORA_SPINE_TESTS
using AudioEffects = LumaDeck.SceneEffects;
#else
using AudioEffects = LumaDeck.ISceneEffects;
#endif

namespace LumaDeck
{
    internal sealed class LocalAudio : MonoBehaviour
    {
        Dictionary<string, string> files;
        internal Dictionary<string, FileStream> LockedVoices;
        (string[] opening, string[] dialogue) order;
        int nextOpening, nextLine;
        VoiceSource[] voices;
        CaptionLanguage[] languages;
        Dictionary<(int, int), (string text, int ms)> captions, cueRows;
        Dictionary<(int, int), CaptionPage> pages;
        readonly Dictionary<string, (int group, int count)> dialogTracks = new();
        readonly Dictionary<int, CaptionPage.Sequence> sequences = new();
        int dialogueGroup;
        double dialogueStart;
        bool awaitVoice;
        Library library, playlist;
        SceneInfo scene;
        ISceneActor actor;
        string full;
        enum SongAction { Restore, Assign, Preview, Advance }
        MusicTrack original, requested;
        IReadOnlyList<MusicTrack> queue;
        int queueIndex, queueStep, remaining;
        internal bool MusicError { get; set; }
        System.Random shuffle;
        bool previewing, advance;
        int musicRevision;
        long? savedId;
        AudioRead loadingSong;
        SongAction requestedAction;
        int requestedRevision;
        FileStream playingFile, auditionFile;
        bool loadingAudition;
        int auditionRevision;
        internal AudioSource AuditionSource { get; private set; }
        internal MusicTrack AuditionTrack { get; private set; }
        internal bool AuditionPaused { get; private set; }
        readonly HashSet<AudioRead> cues = new();
        AudioClip prepared;
        bool started;
        double starts, expires, nextCaption;
        long budgetMs;
        CaptionPage script;
        int[] characters;
        int group, line, lastLine, visible, voiceLine;
        double voiceStarted;
        readonly SortedDictionary<int, double> voiceTimes = new();
        int voiceVersion, effectVersion;
        readonly List<AudioSource> speechChannels = new();
        int usedChannels;
        AudioSource speech, effect;
        SoundLevels levels;
        internal float VoiceLevel => speech.volume;
        bool enabledAudio, saveMusic, save;

        internal string FullCaption => full;
        public string Caption { get; private set; }
        public string Continuation { get; private set; }
        public CaptionPage Page { get; private set; }
        internal (int, int) CaptionKey => (group, line);
        public bool PlayingMusic => Music != null && Music.Current.isPlaying;
        public bool Speaking
        {
            get
            {
                foreach (var channel in speechChannels)
                    if (channel.isPlaying) return true;
                return false;
            }
        }
        internal int SpeechSample => speech.timeSamples;
        internal int SpeechSamples => speech.clip ? speech.clip.samples : 0;
        internal bool SpeechMuted => speech.mute;
        internal bool EffectMuted => effect && effect.mute;
        internal int SpeechCues { get; private set; }
        internal int SpeechStarts { get; private set; }
        internal int EffectStarts { get; private set; }
        public VoiceSource Voice { get; private set; }
        public CaptionLanguage Language { get; private set; }
        public bool Subtitles { get; private set; }
        public bool HasVoice => files.Count != 0;
        public bool HasText => captions.Count != 0;
        public AudioEffects Effects { get; private set; }
        public MusicLoop Music { get; private set; }
        public MusicTrack Track { get; private set; }
        public MusicTrack SavedTrack => savedId.HasValue ? playlist.MusicById(savedId.Value) : null;
        internal bool Shuffle { get; set; }
        internal bool Repeat { get; set; }
        internal bool ChoosingSong => loadingSong != null;
        internal bool HasMainClip => playingFile != null && musicRevision == playlist.Revision && Music != null && Music.Current.clip;
        internal bool SelectionOriginal => original != null && (AuditionTrack ?? Track)?.Id == original.Id;
        internal bool SelectionSaved => !ChoosingSong && UseCustomMusic && CustomMusic && HasMainClip && Track == SavedTrack &&
            (!AuditionSource || (!previewing && !Music.Finished && AuditionTrack == Track));
        internal bool CanAssign => !ChoosingSong && !SelectionOriginal && !SelectionSaved && (AudioListener.pause
            ? auditionFile != null && auditionRevision == playlist.Revision && AuditionSource && AuditionSource.clip
            : HasMainClip && !Music.Finished);
        internal bool Previewing => previewing;
        // A missing custom file falls back to the original without turning off the user's selection.
        internal bool UseCustomMusic { get; private set; }
        public bool CustomMusic { get; private set; }

        internal IEnumerator PrepareMusic(Library library, SceneInfo scene, bool save)
        {
            // Dialogue stays with the mounted scene. New music choices use the live catalog.
            this.library = library.Snapshot();
            playlist = library;
            this.scene = scene;
            saveMusic = save;
            musicRevision = library.Revision;
            original = this.library.Music(scene);
            if (saveMusic && long.TryParse(PlayerPrefs.GetString(scene.Key + "/music"), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out long id))
                savedId = id;
            UseCustomMusic = savedId.HasValue && PlayerPrefs.GetInt(scene.Key + "/customMusic", 0) == 1;
            var saved = UseCustomMusic ? SavedTrack : null;
            CustomMusic = saved != null;
            Track = saved ?? original;
            // Decode on the inactive stage. The first timeline cue must not run during GetContent.
            while (Track != null)
            {
                var read = OpenSong(Track);
                if (read != null)
                {
                    var load = ReadSong(read, clip => prepared = clip);
                    while (load.MoveNext()) yield return load.Current;
                    if (prepared) yield break;
                }
                Debug.LogWarning("本地音乐文件缺失或无法解码。");
                if (!CustomMusic) yield break;
                Track = original;
                CustomMusic = false;
            }
        }

        internal void DiscardMusic()
        {
            CancelAudition();
            CancelSong();
            playingFile?.Dispose();
            playingFile = null;
            if (prepared) Destroy(prepared);
            prepared = null;
        }

        public void Bind(ISceneActor actor, bool save)
        {
            this.actor = actor;
            this.save = save && !scene.Scenario;
            speech = AddSpeechChannel();
            if (Track != null) Music = new MusicLoop(gameObject, Track);
            Effects = (AudioEffects)actor.CreateEffects(gameObject);
            int Setting(string name, int fallback, int max)
            {
                if (!this.save) return fallback;
                int value = PlayerPrefs.GetInt(scene.Key + "/" + name, fallback);
                return value >= 0 && value <= max ? value : fallback;
            }
            (voices, languages) = library.DialogLanguages(scene);
            Voice = (VoiceSource)Setting("voice", 0, 2);
            Language = (CaptionLanguage)Setting("language", 0, 5);
            Subtitles = Setting("subtitles", 1, 1) != 0;
            files = library.VoiceMap(scene, Voice, out order);
            captions = library.Captions(scene, Language, Voice, out pages, out cueRows, dialogTracks, sequences);
            actor.TrackStarted += OnTrackStart;
            actor.Cue += OnCue;
            actor.TimelineReset += ResetTimeline;
        }

        static T SelectLanguage<T>(T[] choices, T requested, bool next = false)
        {
            if (choices.Length == 0) return requested;
            int index = Array.IndexOf(choices, requested);
            return index < 0 ? choices[0] : next ? choices[(index + 1) % choices.Length] : requested;
        }

        internal VoiceSource NextVoice => SelectLanguage(voices, Voice, true);
        internal CaptionLanguage NextLanguage => SelectLanguage(languages, Language, true);

        public void SetDialog(VoiceSource voice, CaptionLanguage language, bool subtitles)
        {
            voice = SelectLanguage(voices, voice);
            language = SelectLanguage(languages, language);
            if (voice == Voice && language == Language && subtitles == Subtitles) return;
            var nextOrder = order;
            var map = voice != Voice ? library.VoiceMap(scene, voice, out nextOrder) : files;
            var rows = voice != Voice || language != Language ? library.Captions(scene, language, voice, out pages, out cueRows, sequences: sequences) : captions;
            if (voice != Voice)
            {
                StopClips();
                awaitVoice = true;
            }
            Voice = voice;
            Language = language;
            Subtitles = subtitles;
            files = map;
            order = nextOrder;
            captions = rows;
            if (voiceLine > 0) RefreshCaption();
            else ClearText();
            ShowSequence();
            if (save)
            {
                PlayerPrefs.SetInt(scene.Key + "/voice", (int)Voice);
                PlayerPrefs.SetInt(scene.Key + "/language", (int)Language);
                PlayerPrefs.SetInt(scene.Key + "/subtitles", Subtitles ? 1 : 0);
            }
        }

        AudioSource AddSpeechChannel()
        {
            var channel = gameObject.AddComponent<AudioSource>();
            channel.playOnAwake = false;
            channel.mute = !enabledAudio;
            channel.volume = levels?.Voice ?? 1;
            speechChannels.Add(channel);
            return channel;
        }

        public void ApplyLevels(SoundLevels settings)
        {
            levels = settings;
            foreach (var channel in speechChannels) channel.volume = levels.Voice;
            if (effect) effect.volume = levels.Effects;
            Music?.SetLevel(levels.Music);
            if (AuditionSource) AuditionSource.volume = Mathf.Clamp01(AuditionTrack.Gain) * levels.Music;
            Effects.SetLevels(levels.Effects, levels.Ambient);
        }

        public void EnableSound(bool value)
        {
            enabledAudio = value;
            foreach (var channel in speechChannels) channel.mute = !value;
            if (effect) effect.mute = !value;
            Effects.Mute(!value);
            Music?.Mute(!value);
            if (AuditionSource) AuditionSource.mute = !value;
            // Muting changes gain only. A scene opened muted still needs its playback clock.
            if (prepared)
            {
                Music.Play(prepared, !value);
                prepared = null;
            }
            else if (started && musicRevision == playlist.Revision && Music != null && !ChoosingSong && !Music.Current.clip)
                LoadMusic(Track, CustomMusic, SongAction.Restore);
            started = true;
        }

        internal static bool MusicDataError(Exception error) => error is IOException or InvalidDataException
            or UnauthorizedAccessException or Newtonsoft.Json.JsonException or ArgumentException or FormatException
            or OverflowException or InvalidCastException;

        internal void MoveMusic(int direction)
        {
            var selected = requested ?? AuditionTrack ?? Track;
            CancelAudition();
            string file = selected == null ? null : (playlist.MusicById(selected.Id) ?? selected).File;
            try { queue = playlist.Playlist(); }
            catch (Exception error) when (MusicDataError(error)) { MusicError = true; return; }
            CancelSong();
            int i = 0;
            while (i < queue.Count && !string.Equals(queue[i].File, file, StringComparison.OrdinalIgnoreCase)) i++;
            int delta = direction;
            if (Shuffle && queue.Count > 1)
            {
                shuffle ??= new System.Random();
                delta = shuffle.Next(1, queue.Count);
            }
            queueIndex = i == queue.Count ? (direction < 0 ? queue.Count - 1 : 0) : i + delta;
            queueStep = direction;
            remaining = queue.Count;
            NextAvailable(AudioListener.pause);
        }

        // A missing file, invalid header or asynchronous decoder failure can skip at most one queue.
        void NextAvailable(bool audition)
        {
            while (remaining > 0)
            {
                remaining--;
                queueIndex = (queueIndex + queue.Count) % queue.Count;
                var track = queue[queueIndex];
                queueIndex += queueStep;
                if (StartSong(track, false, SongAction.Advance, audition)) return;
            }
            if (audition) MusicError = true;
            else MusicFailed(false, SongAction.Preview);
        }

        internal void TogglePlay()
        {
            if (ChoosingSong) return;
            if (AuditionSource)
            {
                if (AuditionPaused) AuditionSource.UnPause();
                else if (AuditionSource.isPlaying) AuditionSource.Pause();
                else { AuditionSource.Play(); return; }
                AuditionPaused = !AuditionPaused;
                return;
            }
            if (AudioListener.pause || Music == null || !Music.Current.clip || Music.Finished)
            {
                if (Track == null) MoveMusic(1);
                else Preview(playlist.MusicById(Track.Id));
            }
            else Music.SetPaused(!Music.Paused);
        }

        internal void Preview(MusicTrack track)
        {
            if (track != null && ChoosingSong && requestedAction == SongAction.Preview && requested == track &&
                requestedRevision == playlist.Revision && loadingAudition == AudioListener.pause) return;
            CancelAudition();
            if (track == null) { CancelSong(); MusicError = true; return; }
            if (!AudioListener.pause) { LoadMusic(track, false, SongAction.Preview); return; }
            CancelSong();
            if (!StartSong(track, false, SongAction.Preview, true)) MusicError = true;
        }

        // Only an explicit preview may play over a frozen scene. Leave its DSP schedule untouched.
        void PlayAudition(MusicTrack track, AudioClip clip)
        {
            AuditionTrack = track;
            auditionRevision = playlist.Revision;
            var source = AuditionSource = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.ignoreListenerPause = true;
            source.mute = !enabledAudio;
            source.volume = Mathf.Clamp01(track.Gain) * (levels?.Music ?? 1);
            source.clip = clip;
            source.Play();
        }

        internal void CancelAudition()
        {
            if (loadingAudition) CancelSong();
            if (AuditionSource)
            {
                AuditionSource.Stop();
                if (AuditionSource.clip) Destroy(AuditionSource.clip);
                Destroy(AuditionSource);
            }
            auditionFile?.Dispose();
            auditionFile = null;
            AuditionSource = null;
            AuditionTrack = null;
            AuditionPaused = false;
        }

        internal bool AssignCurrent()
        {
            if (!CanAssign) return false;
            var choice = AuditionTrack ?? Track;
            if (playlist.MusicById(choice.Id) != choice || playlist.Find(scene.Key) == null)
            {
                MusicError = true;
                return false;
            }
            if (AuditionSource)
            {
                // Transfer the verified clip and its lock, then arm the normal loop at sample zero.
                var clip = AuditionSource.clip;
                AuditionSource.Stop();
                AuditionSource.clip = null;
                playingFile?.Dispose();
                playingFile = auditionFile;
                auditionFile = null;
                CancelAudition();
                SetMusic(choice, true, clip, SongAction.Assign);
            }
            else Assign(choice);
            return true;
        }

        public void SelectMusic(MusicTrack track)
        {
            CancelAudition();
            CancelSong();
            var item = playlist.Find(scene.Key);
            if (item == null || (track != null && playlist.MusicById(track.Id) != track))
            {
                MusicError = true;
                Debug.LogWarning("所选音乐已不可用，保留当前曲目。");
                return;
            }
            try { LoadMusic(track ?? playlist.Music(item), track != null, SongAction.Assign); }
            catch (Exception error) when (MusicDataError(error)) { MusicError = true; }
        }

        void LoadMusic(MusicTrack track, bool custom, SongAction action)
        {
            CancelSong();
            if (track == null || (track == Track && HasMainClip && !previewing && action != SongAction.Preview))
                SetMusic(track, custom, null, action);
            else if (!StartSong(track, custom, action)) MusicFailed(custom, action);
        }

        AudioRead OpenSong(MusicTrack track) =>
            playlist.MusicById(track.Id) == track ? AudioRead.Open(playlist, track.File) : null;

        bool StartSong(MusicTrack track, bool custom, SongAction action, bool audition = false)
        {
            var read = OpenSong(track);
            if (read == null) return false;
            requested = track;
            requestedAction = action;
            requestedRevision = playlist.Revision;
            StartCoroutine(ReadSong(read, clip =>
            {
                if (clip && audition) PlayAudition(track, clip);
                else if (clip) SetMusic(track, custom, clip, action);
                else if (action == SongAction.Advance) NextAvailable(audition);
                else if (audition) MusicError = true;
                else MusicFailed(custom, action);
            }, audition));
            return true;
        }

        void CancelSong()
        {
            requested = null;
            loadingAudition = false;
            loadingSong?.Dispose();
            loadingSong = null;
        }

        IEnumerator ReadSong(AudioRead read, Action<AudioClip> done, bool audition = false)
        {
            int revision = playlist.Revision;
            loadingSong = read;
            loadingAudition = audition;
            AudioClip clip;
            try
            {
                var load = read.Decode();
                while (load.MoveNext())
                {
                    yield return load.Current;
                    if (read != loadingSong || (audition && !AudioListener.pause)) yield break;
                    // Never commit or advance an old request after a catalog swap.
                    if (revision != playlist.Revision) { MusicError = true; yield break; }
                }
                clip = read.TakeClip();
                if (clip && audition) auditionFile = read.KeepFile();
                else if (clip)
                {
                    playingFile?.Dispose();
                    playingFile = read.KeepFile();
                }
            }
            finally
            {
                if (read == loadingSong) CancelSong();
            }
            done(clip);
        }

        void MusicFailed(bool custom, SongAction action)
        {
            Debug.LogWarning("本地音乐文件缺失或无法解码。");
            if (action != SongAction.Restore)
            {
                MusicError = true;
                if (musicRevision == playlist.Revision && Music != null && !Music.Current.clip) LoadMusic(Track, CustomMusic, SongAction.Restore);
            }
            else if (custom) LoadMusic(original, false, SongAction.Restore);
            else SetMusic(original, false, null, SongAction.Restore);
        }

        void SetMusic(MusicTrack track, bool custom, AudioClip clip, SongAction action)
        {
            if (Track != track || (clip && Music.Current.clip))
            {
                Music?.Release();
                Music = track == null ? null : new MusicLoop(gameObject, track);
                if (levels != null) Music?.SetLevel(levels.Music);
            }
            previewing = advance = action is SongAction.Preview or SongAction.Advance;
            if (clip) Music.Play(clip, !enabledAudio, previewing);
            Track = track;
            musicRevision = playlist.Revision;
            if (track == null)
            {
                playingFile?.Dispose();
                playingFile = null;
            }
            if (action == SongAction.Assign) Assign(custom ? track : null);
            else if (action == SongAction.Restore) CustomMusic = custom;
        }

        void Assign(MusicTrack choice)
        {
            bool changed = UseCustomMusic != (choice != null) || (choice != null && savedId != choice.Id);
            UseCustomMusic = CustomMusic = choice != null;
            if (CustomMusic) savedId = choice.Id;
            if (!saveMusic || !changed) return;
            if (CustomMusic) PlayerPrefs.SetString(scene.Key + "/music", choice.Id.ToString(CultureInfo.InvariantCulture));
            PlayerPrefs.SetInt(scene.Key + "/customMusic", CustomMusic ? 1 : 0);
        }

        void ResetTimeline(bool skip)
        {
            nextOpening = nextLine = 0;
            ClearLine();
            Effects.Reset(skip);
            if (!skip)
            {
                CancelAudition();
                if (ChoosingSong && (requestedAction is SongAction.Preview or SongAction.Advance)) CancelSong();
                advance = previewing;
                Music?.Restart();
            }
        }

        public void ClearLine(bool keepPlaying = false)
        {
            dialogueGroup = 0;
            StopClips(keepPlaying);
        }

        void StopClips(bool keepPlaying = false)
        {
            voiceVersion++;
            effectVersion++;
            CancelCues();
            usedChannels = 0;
            for (int i = 0; i < speechChannels.Count; i++)
            {
                var channel = speechChannels[i];
                // A gesture cancels pending cues, but a longer localized line can outlive its motion.
                if (keepPlaying && channel.isPlaying)
                {
                    usedChannels = i + 1;
                    continue;
                }
                channel.Stop();
                if (channel.clip) Destroy(channel.clip);
                channel.clip = null;
            }
            if (effect) effect.Stop();
            voiceLine = line = lastLine = 0;
            voiceTimes.Clear();
            expires = 0;
            ClearText();
        }

        void ClearText()
        {
            full = Caption = Continuation = null;
            Page = script = null;
        }

        void OnTrackStart(string name)
        {
            if (!dialogTracks.TryGetValue(name, out var dialog) || dialog.group <= 0) return;
            awaitVoice = false;
            dialogueGroup = group = dialog.group;
            dialogueStart = Time.timeAsDouble;
            line = 1;
            ShowSequence();
        }

        void ShowSequence()
        {
            if (Subtitles && !awaitVoice && dialogueGroup > 0 && sequences.TryGetValue(dialogueGroup, out var sequence))
                (Page, Caption, Continuation) = sequence.At((long)((Time.timeAsDouble - dialogueStart) * 1000));
        }

        void OnCue(SceneMotion animation, string key, float cueTime)
        {
            if (string.IsNullOrEmpty(key)) return;
            if (!Library.TryVoiceKey(key, out int g, out int n))
            {
                string sound = Library.ResolveVoice(files, key);
                if (sound == null) return;
                if (!effect)
                {
                    effect = gameObject.AddComponent<AudioSource>();
                    effect.playOnAwake = false;
                    effect.mute = !enabledAudio;
                    effect.volume = levels?.Effects ?? 1;
                }
                StartCoroutine(Load(sound, effect, ++effectVersion));
                return;
            }
            // Advance once per cue, even when dialogue wraps before the animation list.
            // The original event key still drives captions.
            string name = animation.Name;
            string path = name == "Start_Idle_01" ? NextClip(order.opening, ref nextOpening)
                : name.StartsWith("Talk_", StringComparison.OrdinalIgnoreCase) && name.EndsWith("_M", StringComparison.OrdinalIgnoreCase)
                    ? NextClip(order.dialogue, ref nextLine) : Library.ResolveVoice(files, key);
            awaitVoice = false;
            SpeechCues++;
            group = g;
            voiceLine = n;
            voiceStarted = Time.timeAsDouble;
            voiceTimes.Clear();
            dialogTracks.TryGetValue(animation.Name, out var dialog);
            var ordered = new SortedSet<float>();
            bool prompt = false, reply = false, otherGroup = false;
            foreach (var (eventKey, time) in animation.Cues)
            {
                if (!Library.TryVoiceKey(eventKey, out int part, out int number)) continue;
                if (part == group) voiceTimes[number] = time;
                if (part == 0) prompt = true;
                else if (part == dialog.group) reply = true;
                else otherGroup = true;
                ordered.Add(time);
            }
            // Interleaved prompts have no group of their own. Require an exact track and row count.
            if (prompt && reply && !otherGroup && ordered.Count == dialog.count)
            {
                group = dialog.group;
                voiceTimes.Clear();
                int index = 0;
                foreach (float time in ordered)
                {
                    voiceTimes[++index] = time;
                    if (time == cueTime) voiceLine = index;
                }
            }
            // A standalone voice can reuse a line from another action without starting its script.
            if (group > 0 && dialog.group == 0 && voiceTimes.Count == 1 && HasFullSequence(animation))
                voiceLine = 0;
            RefreshCaption();
            ShowSequence();
            // Keep cue clocks running under global mute, including lines that start after M was pressed.
            if (!actor.MuteVoice && path != null)
            {
                // Reserve the channel before asynchronous decoding. Only a new action cancels prior cues.
                if (usedChannels == speechChannels.Count) AddSpeechChannel();
                speech = speechChannels[usedChannels++];
                StartCoroutine(Load(path, speech, voiceVersion));
            }
        }

        static string NextClip(string[] clips, ref int index)
        {
            if (clips.Length == 0) return null;
            string clip = clips[index % clips.Length];
            index = (index + 1) % clips.Length;
            return clip;
        }

        bool HasFullSequence(SceneMotion current)
        {
            foreach (var other in actor.Motions)
            {
                if (other.Name == current.Name || !dialogTracks.TryGetValue(other.Name, out var owner) || owner.group != group) continue;
                bool same = false, another = false;
                foreach (var (key, _) in other.Cues)
                {
                    if (!Library.TryVoiceKey(key, out int part, out int n) || part != group) continue;
                    if (n == voiceLine) same = true;
                    else another = true;
                    if (same && another) return true;
                }
            }
            return false;
        }

        void RefreshCaption()
        {
            ClearText();
            if (!Subtitles || voiceLine == 0 || captions.Count == 0) return;
            var range = Library.CaptionRange(cueRows, group, voiceLine, voiceTimes);
            double since = voiceStarted;
            if (range.first == 0)
            {
                // A single caption can outlast the first of several separate voice clips.
                if (!voiceTimes.TryGetValue(voiceLine, out double at)) return;
                foreach (var earlier in voiceTimes)
                {
                    if (earlier.Key >= voiceLine || earlier.Value >= at) continue;
                    var prior = Library.CaptionRange(cueRows, group, earlier.Key, voiceTimes);
                    if (prior.first == 0) continue;
                    range = prior;
                    since = voiceStarted - (at - earlier.Value);
                }
            }
            if (range.first == 0) return;
            nextCaption = double.PositiveInfinity;
            if (voiceTimes.TryGetValue(voiceLine, out double current))
            {
                foreach (var pair in voiceTimes)
                {
                    if (pair.Key <= voiceLine || pair.Value <= current) continue;
                    if (Library.CaptionRange(cueRows, group, pair.Key, voiceTimes).first == 0) continue;
                    nextCaption = voiceStarted + pair.Value - current;
                    break;
                }
            }
            lastLine = range.last;
            BeginCaption(range.first, since);
        }

        void BeginCaption(int n, double since)
        {
            ClearText();
            while (n <= lastLine && captions.TryGetValue((group, n), out var row))
            {
                line = n;
                starts = since;
                expires = starts + (row.ms > 0 ? row.ms / 1000d : 4);
                pages.TryGetValue((group, n), out var page);
                if (page?.Hold == true && n == lastLine && !double.IsInfinity(nextCaption))
                    expires = Math.Max(expires, nextCaption);
                if (Time.timeAsDouble < expires)
                {
                    full = row.text;
                    script = page;
                    budgetMs = Math.Max(1, (long)Math.Round((Math.Min(expires, nextCaption) - starts) * 1000));
                    if (script == null) characters = CaptionPage.CharacterOffsets(full);
                    visible = 0;
                    Reveal();
                    return;
                }
                n++;
                since = expires;
            }
        }

        void Reveal()
        {
            if (!Subtitles || sequences.ContainsKey(dialogueGroup)) return;
            long elapsed = (long)((Time.timeAsDouble - starts) * 1000);
            if (script != null)
            {
                long time = script.Clock(elapsed, budgetMs);
                Page = script.ScreenAt(time);
                (Caption, Continuation) = script.At(time);
                return;
            }
            double interval = Math.Min(50, (double)budgetMs / characters.Length);
            int count = Math.Min(characters.Length, 1 + (int)(elapsed / interval));
            if (count == visible) return;
            visible = count;
            Caption = count == characters.Length ? full : full.Substring(0, characters[count]);
        }

        void LateUpdate()
        {
            if (AuditionTrack != null && (!AudioListener.pause || auditionRevision != playlist.Revision))
                CancelAudition();
            if (AudioListener.pause) return;
            Music?.Tick();
            if (advance && !ChoosingSong && Music.Finished)
            {
                if (Repeat) Music.Play(Music.Current.clip, !enabledAudio, true);
                else
                {
                    advance = false;
                    MoveMusic(1);
                }
            }
            Effects.Tick();
            if (full != null)
            {
                if (Time.timeAsDouble >= expires) BeginCaption(line + 1, expires);
                else Reveal();
            }
            ShowSequence();
        }

        // Unity can abandon an iterator on stage destruction. Keep explicit ownership of
        // requests, not-yet-claimed clips and the file lock used by the verification worker.
        sealed class AudioRead : IDisposable
        {
            CancellationTokenSource stop;
            Task<bool> verified;
            FileStream file;
            Uri uri;
            UnityWebRequest request;
            AudioClip decoded;
            bool disposed;

            public static AudioRead Voice(FileStream file) =>
                Uri.TryCreate(file.Name, UriKind.Absolute, out var uri) && uri.IsFile && !uri.IsUnc
                    ? new AudioRead { uri = uri } : null;

            public static AudioRead Open(Library source, string path)
            {
                if (!Uri.TryCreate(path, UriKind.Absolute, out var uri) || !uri.IsFile || uri.IsUnc) return null;
                var read = new AudioRead { uri = uri };
                read.stop = new CancellationTokenSource();
                try
                {
                    read.file = source.OpenAudio(path, read.stop.Token, out read.verified);
                    if (!read.verified.IsCompleted || (read.verified.Status == TaskStatus.RanToCompletion && read.verified.Result))
                        return read;
                    read.Dispose();
                    return null;
                }
                catch (Exception error) when (MusicDataError(error))
                {
                    read.Dispose();
                    return null;
                }
            }

            public IEnumerator Decode()
            {
                if (verified != null)
                {
                    while (!disposed && !verified.IsCompleted) yield return null;
                    if (disposed || verified.Status != TaskStatus.RanToCompletion || !verified.Result) yield break;
                }
                request = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.OGGVORBIS);
                var operation = request.SendWebRequest();
                if (verified == null) yield return operation;
                else while (!disposed && !operation.isDone) yield return null;
                if (disposed || request.result != UnityWebRequest.Result.Success) yield break;
                decoded = DownloadHandlerAudioClip.GetContent(request);
                while (!disposed && decoded && decoded.loadState == AudioDataLoadState.Loading) yield return null;
            }

            public AudioClip TakeClip()
            {
                if (disposed || !decoded || decoded.loadState != AudioDataLoadState.Loaded ||
                    decoded.samples <= 0 || decoded.frequency <= 0) return null;
                var clip = decoded;
                decoded = null;
                return clip;
            }

            public FileStream KeepFile()
            {
                var retained = file;
                file = null;
                return retained;
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                if (request != null)
                {
                    if (!request.isDone) request.Abort();
                    request.Dispose();
                }
                if (decoded) Destroy(decoded);
                if (verified != null && !verified.IsCompleted)
                {
                    stop.Cancel();
                    verified.ContinueWith(Close, TaskScheduler.Default);
                }
                else Close(verified);
            }

            void Close(Task task)
            {
                _ = task?.Exception;
                file?.Dispose();
                stop?.Dispose();
            }
        }

        void CancelCues()
        {
            foreach (var read in cues) read.Dispose();
            cues.Clear();
        }

        IEnumerator Load(string path, AudioSource channel, int version)
        {
            if (!LockedVoices.TryGetValue(path, out var file) || !file.CanRead) yield break;
            using var read = AudioRead.Voice(file);
            if (read == null) yield break;
            cues.Add(read);
            try
            {
                var load = read.Decode();
                while (load.MoveNext())
                {
                    yield return load.Current;
                    if (version != (channel == effect ? effectVersion : voiceVersion)) yield break;
                }
                var clip = read.TakeClip();
                if (!clip) yield break;
                if (channel.clip) Destroy(channel.clip);
                channel.clip = clip;
                channel.Play();
                if (channel == effect) EffectStarts++;
                else SpeechStarts++;
            }
            finally { cues.Remove(read); }
        }

        void OnDisable()
        {
            if (actor != null)
            {
                actor.TimelineReset -= ResetTimeline;
                actor.TrackStarted -= OnTrackStart;
                actor.Cue -= OnCue;
            }
            Effects?.Reset(true);
            CancelCues();
            DiscardMusic();
            Music?.Release();
            Music = null;
            foreach (var channel in speechChannels)
                if (channel && channel.clip) Destroy(channel.clip);
            if (effect && effect.clip) Destroy(effect.clip);
        }
    }
}
