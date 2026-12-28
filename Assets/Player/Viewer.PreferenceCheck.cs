// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System.Collections;
using UnityEngine;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        IEnumerator CheckPreferences()
        {
            var home = library.Find("Home/10088");
            var story = library.Find("Scenario/9000200001");
            Expect(AudioListener.volume == 0, "silent preference check");
            Debug.Log($"PROBE_PREFS phase={preferencePhase} product={Application.productName} first={current.Info.Key} default={deck.DefaultScene} locale={deck.Strings.Locale} muted={mute} cursor={cursor?.Enabled}");
            if (preferencePhase == "broken" || preferencePhase == "reset")
            {
                Expect(current.Info.Key == "Home/10000" && deck.DefaultScene == home?.Key && problem == null, "unavailable default retries last once");
                var audio = current.Audio;
                double until = Time.realtimeSinceStartupAsDouble + 5;
                while (!audio.PlayingMusic && Time.realtimeSinceStartupAsDouble < until) yield return null;
                var clip = audio.Music.Current.clip;
                const string enabled = "Home/10000/customMusic";
                Expect(clip && audio.Track.Id == 38 && !audio.CustomMusic && PlayerPrefs.GetInt(enabled) == 1,
                    "temporary music fallback preserves preference");
                if (preferencePhase == "broken")
                {
                    audio.Preview(library.MusicById(1));
                    Expect(audio.Music.Current.clip == clip && !audio.CustomMusic && !audio.ChoosingSong,
                        "invalid direct preview retains active music");
                    audio.MoveMusic(1);
                    until = Time.realtimeSinceStartupAsDouble + 5;
                    while (audio.ChoosingSong && Time.realtimeSinceStartupAsDouble < until) yield return null;
                    Expect(audio.Track.Id == 2 && audio.Previewing && !audio.CustomMusic,
                        "next wraps past corrupt header and missing file");
                    audio.SelectMusic(library.MusicById(2));
                    until = Time.realtimeSinceStartupAsDouble + 5;
                    while (audio.ChoosingSong && Time.realtimeSinceStartupAsDouble < until) yield return null;
                    clip = audio.Music.Current.clip;
                    audio.SelectMusic(library.MusicById(1));
                    yield return new WaitForSecondsRealtime(.35f);
                    Expect(clip && audio.Music.Current.clip == clip && audio.CustomMusic && audio.Track.Id == 2 &&
                        PlayerPrefs.GetString("Home/10000/music") == "2", "bad header retains active custom song");
                    PlayerPrefs.SetString("Home/10000/music", "3");
                }
                else
                {
                    current.Actor.Skip();
                    yield return new WaitForSecondsRealtime(.5f);
                    Expect(deck.Art != null, "dock available for music reset");
                    yield return ClickPanel(Control(1));
                    yield return new WaitForSecondsRealtime(.35f);
                    Expect(deck.Music.Visible && deck.Music.Expanded, "open missing selection in music");
                    float width = Deck.UiWidth < 1024 ? 402 : Deck.UiWidth < 1360 ? 432 : 456;
                    float height = Mathf.Min(804,Deck.UiHeight - (Deck.UiHeight < 620 ? 28 : 44));
                    var panel = new Rect(Deck.UiWidth-width-24,(Deck.UiHeight-height)/2,width,height);
                    yield return ClickPanel(Pixel(new Vector2(panel.x+62,panel.yMax-35)));
                    yield return ClickPanel(Pixel(new Vector2(panel.xMax-34,panel.y+29)));
                    yield return new WaitForSecondsRealtime(.38f);
                    Expect(PlayerPrefs.GetInt(enabled) == 0 && audio.Music.Current.clip == clip && !deck.Popup,
                        "music clears unavailable selection without replacing the playing clip");
                    Debug.Log($"PROBE_BGM_RESET enabled={PlayerPrefs.GetInt(enabled)} popup={deck.Popup} retained={audio.Music.Current.clip == clip}");
                    deck.SetDefault(home);
                }
                yield break;
            }
            Expect(cursor != null && home != null && story != null, "complete local resources");
            if (home == null || story == null || cursor == null) yield break;
            if (preferencePhase == "write")
            {
                Expect(current.Info == home, "explicit initial scene");
                var other = library.Find("Home/10000");
                if (deck.IsFavorite(home)) deck.Favorite(home);
                if (deck.IsFavorite(other)) deck.Favorite(other);
                deck.Favorite(home);
                deck.Favorite(other);
                if (!deck.IsFavorite(story)) deck.Favorite(story);
                if (deck.DefaultScene != home.Key) deck.SetDefault(home);
                deck.SetRandomStartup(false, false);
                deck.SetAutoSkip(true);
                deck.SetDebugFrames(true);
                current.View.Set(new Vector2(.2f, -.1f), 1.25f, 15, true);
                deck.SetLoading(false);
                Expect(deck.ChangeLanguage(library, "ja") && deck.SetFrameRate(1, 75), "apply language and rate");
                cursor.SetEnabled(false);
                for (int i = 0; i < 6; i++) deck.Levels[i] = (i + 2) / 10f;
                if (mute) ToggleSound();
                if (current.Enabled(Stage.Option.Tap)) current.Toggle(Stage.Option.Tap);
                current.Audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.Japanese, false);
                deck.SetDialogDefault(current, true, 2);
                deck.SetDialogDefault(current, false, 3);
                Expect(current.Audio.Voice == VoiceSource.GlWindows && current.Audio.Language == CaptionLanguage.English && !current.Audio.Subtitles,
                    "apply both defaults to current home");
                var chosen = library.MusicById(2);
                Expect(chosen != null, "music choice");
                current.Audio.SelectMusic(chosen);
                double until = Time.realtimeSinceStartupAsDouble + 5;
                while ((!current.Audio.PlayingMusic || current.Audio.Track != chosen) && Time.realtimeSinceStartupAsDouble < until)
                    yield return null;
                Expect(current.Audio.CustomMusic && current.Audio.Track == chosen && current.Audio.PlayingMusic, "custom track loaded");
                double initial = deck.SceneSeconds(home), start = Time.timeAsDouble;
                // TrackScene counts playback time. The first two frames intentionally cap its advance.
                yield return new WaitForSeconds(.25f);
                OnApplicationFocus(false);
                float elapsed = PlayerPrefs.GetFloat(home.Key + "/seconds");
                double played = Time.timeAsDouble - start;
                Debug.Log($"PROBE_PREF_TIME initial={initial:F4} played={played:F4} saved={elapsed:F4}");
                Expect(elapsed >= initial + .2 && System.Math.Abs(elapsed - initial - played) < .01 &&
                    System.Math.Abs(deck.SceneSeconds(home) - elapsed) < .01,
                    "losing focus stores time without counting it twice");
                nextSave = 0;
                yield return null;
                Expect(nextSave > Time.unscaledTimeAsDouble, "periodic save");
                Request(library.Find("Home/10029"));
                while (pending != null) yield return null;
                Expect(current.Info.Key == "Home/10029", "load scene with inactive grading in source");
                if (current.Enabled(Stage.Option.Grading)) current.Toggle(Stage.Option.Grading);
                Request(story);
                while (pending != null) yield return null;
                Expect(current.Info == story && current.Enabled(Stage.Option.Grading) && current.Enabled(Stage.Option.Tap) && current.Audio.Voice == VoiceSource.JpWindows
                    && current.Audio.Language == CaptionLanguage.Japanese, "story independent from home");
                current.View.Set(new Vector2(-.3f, .4f), .9f, -12, false);
                deck.SetDialogDefault(current, true, 3);
                deck.SetDialogDefault(current, false, 6);
                Expect(PlayerPrefs.GetInt(home.Key + "/voice") == 1 && PlayerPrefs.GetInt(home.Key + "/language") == 2,
                    "changing defaults does not rewrite a background home");
            }
            else if (preferencePhase == "default")
            {
                Expect(current.Info == home && deck.DefaultScene == home.Key && !current.Actor.Opening, "default overrides last");
                Expect(deck.AutoSkip && !deck.ShowLoading && deck.Strings.Locale == "ja" && deck.FrameRateMode == 1
                    && Application.targetFrameRate == 75, "global settings after restart");
                Expect(deck.IsFavorite(home) && deck.IsFavorite(story) && deck.SceneSeconds(home) >= .2, "favorites and elapsed");
                var other = library.Find("Home/10000");
                Expect(deck.IsFavorite(other) && deck.FavoriteOrder(home) >= 0 && deck.FavoriteOrder(home) < deck.FavoriteOrder(other),
                    "tray favorite order survives restart");
                deck.Favorite(other);
                Expect(!cursor.Enabled, "system pointer restored");
                Expect(deck.DebugFrames && current.View.Flipped && current.View.Position == new Vector2(.2f, -.1f) &&
                    current.View.Scale == 1.25f && current.View.Angle == 15, "view and debug after restart");
                current.View.Reset();
                deck.SetDebugFrames(false);
                cursor.SetEnabled(true);
                Expect(cursor.Enabled, "bundled arrow re-enabled after restart");
                for (int i = 0; i < 6; i++)
                {
                    Debug.Log($"PROBE_PREF_VOLUME channel={i} saved={deck.Levels[i]:R}");
                    Expect(Mathf.Approximately(deck.Levels[i], (i + 2) / 10f), "channel " + i);
                }
                var audio = current.Audio;
                Expect(!mute && Mathf.Approximately(audio.VoiceLevel, .08f) && !current.Enabled(Stage.Option.Tap)
                    && deck.DefaultVoice == 3 && deck.DefaultCaption == 6 && audio.Voice == VoiceSource.CnAndroid
                    && audio.Language == CaptionLanguage.SimplifiedChinese && !audio.Subtitles,
                    "per-scene options after restart");
                deck.SetDialogDefault(current, true, 0);
                deck.SetDialogDefault(current, false, 0);
                Expect(audio.CustomMusic && audio.Track?.Id == 2, "selected music after restart");
                double until = Time.realtimeSinceStartupAsDouble + 5;
                while (!audio.PlayingMusic && Time.realtimeSinceStartupAsDouble < until) yield return null;
                var clip = audio.Music.Current.clip;
                // An entry retained across a rescan no longer belongs to the current catalog.
                audio.SelectMusic(Library.Open(source).MusicById(1));
                yield return new WaitForSecondsRealtime(.4f);
                Expect(clip && audio.Music.Current.clip == clip && audio.CustomMusic && audio.Track.Id == 2,
                    "rejected music choice keeps playing track");
                deck.SetDefault(home);
                deck.Favorite(story);
                foreach (var (id, voice, caption, expectedVoice, expectedCaption) in new[]
                {
                    // 10140 and 20057 gained English subtitles. Simplified Chinese is absent in both catalogs.
                    (10140, 1, 5, 0, 0), (10079, 1, 3, 0, 3), (20057, 1, 5, 1, 0),
                    (10137, 2, 5, 0, 0), (10122, 2, 5, 0, 5), (1000501, 1, 2, 1, 2)
                })
                {
                    string key = "Home/" + id;
                    PlayerPrefs.SetInt(key + "/voice", voice);
                    PlayerPrefs.SetInt(key + "/language", caption);
                    Request(library.Find(key));
                    while (pending != null) yield return null;
                    var selected = current.Audio;
                    Expect(current.Info.Key == key && (int)selected.Voice == expectedVoice && (int)selected.Language == expectedCaption
                        && PlayerPrefs.GetInt(key + "/voice", -1) == expectedVoice && PlayerPrefs.GetInt(key + "/language", -1) == expectedCaption,
                        "independent language fallback " + key);
                    if (id == 10079)
                    {
                        Expect(selected.NextVoice == VoiceSource.CnAndroid, "skip unavailable Korean voice");
                        selected.SetDialog(selected.NextVoice, selected.Language, true);
                        Expect(selected.HasVoice && selected.NextVoice == VoiceSource.JpWindows, "wrap to Japanese voice");
                    }
                    if (id == 10137) Expect(selected.NextLanguage == CaptionLanguage.Korean, "cycle supported subtitles");
                    Debug.Log($"PROBE_PREF_LANGUAGE scene={id} voice={selected.Voice} caption={selected.Language}");
                }
                Request(library.Find("Home/10029"));
                while (pending != null) yield return null;
                Expect(current.Info.Key == "Home/10029" && !current.Enabled(Stage.Option.Grading)
                    && current.Enabled(Stage.Option.Aberration), "saved grading off overrides default after restart");
                current.Toggle(Stage.Option.Grading);
                Request(story);
                while (pending != null) yield return null;
                Expect(current.Info == story, "last scene recorded");
                Expect(!current.View.Flipped && current.View.Position == new Vector2(-.3f, .4f) &&
                    Mathf.Approximately(current.View.Scale, .9f) && current.View.Angle == -12, "independent story view");
                current.View.Reset();
            }
            else if (preferencePhase == "last")
            {
                Expect(current.Info == story && deck.DefaultScene == null && deck.IsFavorite(home) && !deck.IsFavorite(story),
                    "clear default, remove favorite and recover 64-bit last scene");
                Request(library.Find("Home/10029"));
                while (pending != null) yield return null;
                Expect(current.Info.Key == "Home/10029" && current.Enabled(Stage.Option.Grading),
                    "grading re-enabled after restart");
                Request(home);
                while (pending != null) yield return null;
                Expect(current.Info == home && current.Audio.CustomMusic && current.Audio.Track?.Id == 2, "rejected choice did not overwrite preference");
                Expect(!deck.DebugFrames && !current.View.Flipped && current.View.Position == Vector2.zero &&
                    current.View.Angle == 0 && current.View.Scale == 1.24f, "view reset persisted");
                Expect(PlayerPrefs.GetInt("Home/10140/voice", -1) == 0 && PlayerPrefs.GetInt("Home/10140/language", -1) == 0 &&
                    PlayerPrefs.GetInt("Home/10122/voice", -1) == 0 && PlayerPrefs.GetInt("Home/10122/language", -1) == 5 &&
                    PlayerPrefs.GetInt("Home/10079/voice", -1) == 2, "corrected scene languages after restart");
                Expect(deck.DefaultVoice == 0 && deck.DefaultCaption == 0 && current.Audio.Voice == VoiceSource.CnAndroid
                    && current.Audio.Language == CaptionLanguage.SimplifiedChinese && !current.Audio.Subtitles, "independent languages persisted");
                deck.SetDefault(home);
                deck.SetRandomStartup(true, false);
                for (int i = 0; i < 32; i++)
                    Expect(!deck.PickStartup(library, home).Scenario && deck.PickStartup(library, story).Scenario, "all stays in category");
                var other = library.Find("Home/10000");
                if (!deck.IsFavorite(other)) deck.Favorite(other);
                deck.Favorite(home);
                deck.Favorite(story);
                deck.SetRandomStartup(true, true);
            }
            else if (preferencePhase == "random")
            {
                Expect(deck.RandomStartup && deck.StartupFavorites && current.Info.Key == "Home/10000"
                    && deck.DefaultScene == home.Key && deck.IsFavorite(story), "sole home favorite, ignore favorite story");
                deck.Favorite(current.Info);
            }
            else if (preferencePhase == "empty")
            {
                Expect(current.Info == home && deck.IsFavorite(story) && !deck.IsFavorite(home), "empty home favorites use default");
                deck.SetDefault(story);
            }
            else if (preferencePhase == "explicit")
            {
                Expect(current.Info == home && deck.DefaultScene == story.Key && deck.RandomStartup, "explicit scene beats random startup");
                deck.SetRandomStartup(false, false);
                PlayerPrefs.SetInt("Audio", 2);
                PlayerPrefs.SetFloat(story.Key + "/seconds", -120);
                PlayerPrefs.SetInt("CursorStyle", 9);
                PlayerPrefs.SetString("DefaultScene", "Home/0");
            }
            else if (preferencePhase == "invalid")
            {
                Expect(current.Info == home && deck.DefaultScene == null, "missing default falls back to last");
                Expect(mute && cursor.Enabled && deck.SceneSeconds(story) == 0,
                    "invalid audio, cursor and time fall back safely");
                PlayerPrefs.SetFloat(story.Key + "/seconds", 0);
                PlayerPrefs.SetInt("Audio", 1);
                PlayerPrefs.SetString("DefaultScene", home.Key);
                PlayerPrefs.SetString("Last", "Home/10000");
                PlayerPrefs.SetString("Home/10000/music", "1");
                PlayerPrefs.SetInt("Home/10000/customMusic", 1);
                cursor.SetEnabled(true);
            }
            else Expect(false, "unknown preference phase");
        }
    }
}
#endif
