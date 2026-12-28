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
        float? maskSample;
        float testOpacity;
        string testStatus;

        IEnumerator CheckLateCancel()
        {
            var visible = current;
            var audio = visible.Audio;
            var before = LoadedBundles();
            var other = library.Find("Home/10000");
            current.Actor.Skip();
            if (mute) ToggleSound();
            yield return new WaitForSeconds(.3f);
            Talk();
            double until = Time.timeAsDouble + 5;
            while ((!audio.Speaking || audio.Caption == null || !audio.PlayingMusic) && Time.timeAsDouble < until)
                yield return null;
            yield return new WaitForSeconds(.25f);
            Pause();
            yield return new WaitForSecondsRealtime(.12f);
            var caption = audio.Caption;
            int voice = audio.SpeechSample, music = audio.Music.Current.timeSamples;
            double at = visible.Actor.Elapsed;
            Expect(voice > 0 && music > 0 && caption != null, "active speech and music before cancel");
            yield return Capture("cancel-before");
            int acquired = 0;
            Request(other);
            if (pending != null) pending.BeforePrefabForCheck = () =>
            {
                acquired = LoadedBundles().Count;
                Request(visible.Info);
            };
            while (pending != null) yield return null;
            Expect(LoadingVisible && LoadingTakesArrows, "accept the next arrow during cancelled loading fade");
            yield return new WaitForSecondsRealtime(.2f);
            bool retained = current == visible && current.Audio == audio;
            Debug.Log($"PROBE_CANCEL scene={current.Info.Key} before={before.Count} acquired={acquired} after={LoadedBundles().Count} retained={retained} voice={voice}/{current.Audio.SpeechSample} music={music}/{current.Audio.Music?.Current.timeSamples} paused={paused}");
            Expect(acquired > before.Count && before.SetEquals(LoadedBundles()), "cancel after acquiring private bundles");
            Expect(retained && current.Actor.Elapsed == at && !current.Actor.Opening && audio.Caption == caption &&
                audio.SpeechSample == voice && audio.Music.Current.timeSamples == music && paused &&
                !LoadingVisible && problem == null, "cancel preserves scene, caption, audio and pause");
            yield return Capture("cancel-after");
            Pause();
            yield return new WaitForSeconds(.2f);
            Expect(retained && audio.SpeechSample > voice && audio.Music.Current.timeSamples > music, "resume after cancel");
            Step(1);
            Step(-1);
            while (pending != null) yield return null;
            Expect(current == visible && before.SetEquals(LoadedBundles()) && LoadingVisible && LoadingTakesArrows,
                "reverse keyboard step and keep reading arrows through the fade");
            Request(other);
            Request(visible.Info);
            Request(other);
            while (pending != null) yield return null;
            Expect(current.Info == other && problem == null, "latest selection wins after reversal");
            yield return new WaitForSecondsRealtime(.2f);
            Expect(!audio, "retired audio released");
            Debug.Log($"PROBE_REVERSE latest={current.Info.Key} released={!audio}");
        }

        IEnumerator CheckLoading()
        {
            var mask = deck.Art?.Transition;
            Expect(mask && mask.shader && mask.shader.isSupported && mask.HasProperty("_Progress") && mask.HasProperty("_UnscaledTime"),
                "built-in sky transition");
            if (!mask) yield break;
            Debug.Log($"PROBE_LOADING material={mask.name} shader={mask.shader.name} passes={mask.passCount}");
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.35f);
            Pause();
            var scene = current.Info;
            var other = library.Find(scene.Scenario ? "Home/10088" : "Scenario/5200001");
            var saved = deck.Strings.Locale;
            testStatus = scene.Scenario ? "CreateStory" : "CreateHome";
            for (int i = 0; i <= 4; i++)
            {
                maskSample = i / 4f;
                yield return Capture("mask-" + i, validate: false);
            }
            testOpacity = .5f;
            yield return Capture("loading-half", validate: false);
            testOpacity = 1;
            foreach (string code in new[] { "zh", "zh-TW", "ja", "en" })
            {
                Expect(deck.ChangeLanguage(library, code) &&
                    deck.Strings.Get("Loading", testStatus, null) != null,
                    "loading status locale " + code);
                yield return Capture("loading-" + code, validate: false);
            }
            maskSample = null;
            testOpacity = 0;
            deck.ChangeLanguage(library, saved);
            var before = LoadedBundles();
            var visible = current;
            double at = visible.Actor.Elapsed;
            Request(other);
            Expect(LoadingVisible, "overlay starts");
            yield return null;
            Request(scene);
            while (pending != null) yield return null;
            yield return new WaitForSecondsRealtime(.15f);
            Expect(!LoadingVisible && current == visible && current.Actor.Elapsed == at &&
                before.SetEquals(LoadedBundles()), "cancel and release overlay");
            visible = current;
            Request(other);
            if (pending != null)
                pending.BeforePrefabForCheck = () => throw new System.IO.InvalidDataException("overlay rollback fixture");
            while (pending != null) yield return null;
            Expect(problem == "overlay rollback fixture" && current == visible && !LoadingVisible
                && before.SetEquals(LoadedBundles()), "failure removes overlay and preserves scene");
            problem = null;

            Request(other);
            string previous = null;
            float progress = 0;
            while (pending != null)
            {
                Expect(LoadingVisible && pending.Progress >= progress, "monotonic pending progress");
                progress = pending.Progress;
                string status = pending.Status;
                if (status != previous)
                {
                    Expect(deck.Strings.Get("Loading", status, null) != null, status);
                    Debug.Log($"PROBE_LOADING status={status} progress={progress:F3}");
                    yield return Capture("step-" + status, validate: false);
                    previous = status;
                }
                yield return null;
            }
            Expect(current.Info == other && current.Progress == 1 && LoadingVisible && AudioListener.pause, "load during pause");
            yield return new WaitForSecondsRealtime(.2f);
            Expect(!LoadingVisible && paused, "real time release");
            deck.SetLoading(false);
            Request(scene);
            while (pending != null)
            {
                Expect(!LoadingVisible, "disabled overlay");
                yield return null;
            }
            Expect(current.Info == scene && problem == null && !LoadingVisible, "return without overlay");
            deck.SetLoading(true);
            Pause();
            Debug.Log($"PROBE_LOADING start={scene.Key} other={other.Key} restored={current.Info.Key} listener={AudioListener.volume}");
            if (scene.Key == "Home/10088") yield return CheckLateCancel();
        }
    }
}
#endif
