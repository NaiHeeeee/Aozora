// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if AOZORA_SPINE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LumaDeck
{
    internal sealed partial class Deck
    {
        internal int CurrentResources => plan?.FullLibrary == true && rows.Length == 0 ? plan.CurrentCount : 0;
        internal ReadMeter ActiveRead => resourceJob?.Meter ?? checking?.Meter ?? refreshMeter;
        internal (int Files, long Bytes, double Seconds) LastScan => plan?.LocalCheck ?? default;

        internal void SimulateOnlineStartup(Library library)
        {
            if (!isolated || remember) throw new InvalidOperationException("Only available in an isolated player.");
            EnableNetwork(true);
            InitResources(library,resourceRoot,resourceFeed,true);
        }
    }

    public sealed partial class Viewer
    {
        IEnumerator CheckResourceAudio()
        {
            if (mute) ToggleSound();
            foreach (var key in Arg("--resource-scenes").Split(','))
            {
                var scene = library.Find(key);
                Expect(scene != null, "installed " + key);
                if (scene == null) continue;
                if (current.Info != scene) Request(scene);
                while (pending != null) yield return null;
                Expect(current.Info == scene, "load " + key);
                if (current.Info != scene) continue;
                current.Actor.Skip();
                yield return new WaitForSeconds(.25f);
                var audio = current.Audio;
                var languages = library.DialogLanguages(scene).captions;
                var language = languages.Contains(CaptionLanguage.TraditionalChinese)
                    ? CaptionLanguage.TraditionalChinese : CaptionLanguage.Japanese;
                var lines = library.Captions(scene, language, VoiceSource.JpWindows);
                audio.SetDialog(VoiceSource.JpWindows, language, true);
                Expect(audio.HasVoice && audio.HasText && current.Actor.LineCount > 0, "dialogue " + key);
                int verified = 0;
                for (int i = 0; i < current.Actor.LineCount; i++)
                {
                    int starts = audio.SpeechStarts;
                    Talk();
                    double deadline = Time.realtimeSinceStartupAsDouble + 12;
                    while (Time.realtimeSinceStartupAsDouble < deadline && (audio.SpeechStarts <= starts ||
                        !audio.Speaking || audio.SpeechSample <= 0 || string.IsNullOrEmpty(audio.FullCaption))) yield return null;
                    bool playing = audio.SpeechStarts > starts && audio.Speaking && audio.SpeechSample > 0;
                    bool caption = lines.TryGetValue(audio.CaptionKey, out var line) && !string.IsNullOrEmpty(line.text)
                        && audio.FullCaption == line.text;
                    Expect(playing && caption, $"speech and caption {key} action={i+1} playing={playing} caption={caption}");
                    if (playing && caption) verified++;
                    if (i != 0) continue;
                    Expect(audio.PlayingMusic == (audio.Track != null), "declared music playback " + key);
                    if (key is "Home/10148" or "Home/10149" or "Home/20061")
                    {
                        yield return new WaitForSeconds(.35f);
                        yield return Capture("dialogue-" + scene.Id);
                    }
                    foreach (var other in languages.Where(x => x != language))
                    {
                        var text = library.Captions(scene, other, VoiceSource.JpWindows);
                        audio.SetDialog(VoiceSource.JpWindows, other, true);
                        Expect(audio.Language == other && text.TryGetValue(audio.CaptionKey, out var expected) &&
                            audio.FullCaption == expected.text, "switch caption " + key + " " + other);
                    }
                    audio.SetDialog(VoiceSource.JpWindows, language, true);
                }
                Debug.Log($"PROBE_RESOURCE_AUDIO {key} actions={verified}/{current.Actor.LineCount} languages={languages.Length} caption={language} music={audio.PlayingMusic}");
            }
        }

        IEnumerator CheckResourcePlayback()
        {
            var stage = current;
            stage.Actor.Skip();
            yield return new WaitForSecondsRealtime(.5f);
            IEnumerator Observe(string label, bool hold = false, bool management = false)
            {
                yield return null;
                var track = stage.Actor.Lead.AnimationState.GetCurrent(0);
                float pose = track.TrackTime;
                var music = stage.Audio.Music;
                float position = music?.Position ?? 0;
                yield return new WaitForSecondsRealtime(.5f);
                Debug.Log($"PROBE_RESOURCE_PLAYBACK {label} scene={stage.Info.Key} pose={pose:F3}/{track.TrackTime:F3} music={position:F3}/{music?.Position:F3} paused={AudioListener.pause} scale={Time.timeScale}");
                bool visible = management ? deck.Reporting && !deck.ResourcesOpen : deck.ResourcesOpen && deck.Popup;
                Expect(current == stage && visible && paused == hold &&
                    AudioListener.pause == hold && Time.timeScale == (hold ? 0 : 1), label + " modal and playback state");
                Expect(hold ? track.TrackTime == pose : track.TrackTime > pose, label + " animation clock");
                Expect(music != null && (hold ? music.Position == position : music.Position > position), label + " music clock");
                yield return Capture(label);
            }

            yield return ClickPanel(LibraryControl);
            yield return new WaitForSecondsRealtime(.3f);
            yield return ClickPanel(Pixel(Deck.BrowserUpdates));
            yield return Observe("browser");
            stage.Actor.Replay();
            double limit = Time.realtimeSinceStartupAsDouble + stage.Actor.OpeningEnd + 10;
            while (stage.Actor.Opening && Time.realtimeSinceStartupAsDouble < limit) yield return null;
            Expect(!stage.Actor.Opening && deck.ResourcesOpen, "opening transitions to idle behind updates");
            yield return ClickPanel(Pixel(Deck.UpdateClose));
            yield return ClickPanel(Pixel(Deck.BrowserClose));
            yield return ClickPanel(WindowAction(0));
            yield return ClickPanel(Pixel(Deck.PreferencesTab(4)));
            yield return Observe("management", management: true);
            yield return ClickPanel(Pixel(Deck.AssetVerify));
            Expect(deck.CheckingLibrary || deck.LastLibraryCheck != null, "integrity check started");
            yield return Observe("verifying", management: true);
            if (deck.CheckingLibrary)
            {
                yield return ClickPanel(Pixel(Deck.AssetVerify));
                Expect(!deck.CheckingLibrary && deck.CheckProgress == null && deck.LastLibraryCheck == null, "cancel clears progress");
                yield return Observe("cancelled", management: true);
            }
            Expect(!deck.CheckingLibrary, "integrity check stopped");
            yield return ClickPanel(Pixel(Deck.RecoveryUpdates));
            yield return Observe("online");
            yield return ClickPanel(Pixel(Deck.UpdateTab(true)));
            deck.OfflinePath = Path.Combine(check, "missing", "resources.json");
            yield return ClickPanel(Pixel(Deck.UpdateRead));
            limit = Time.realtimeSinceStartupAsDouble + 10;
            while (deck.ResourceBusy && Time.realtimeSinceStartupAsDouble < limit) yield return null;
            Expect(!deck.ResourceBusy && deck.ResourceError != null, "failed catalog remains visible");
            yield return Observe("error");
            yield return PanelKey(KeyCode.Escape);
            yield return Observe("returned", management: true);
            Pause();
            yield return Observe("management-paused", hold: true, management: true);
            yield return ClickPanel(Pixel(Deck.RecoveryOffline));
            yield return Observe("manual-pause", true);
            yield return ClickPanel(Pixel(Deck.UpdateClose));
            yield return Observe("returned-paused", hold: true, management: true);
            yield return ClickPanel(Pixel(Deck.AssetDismiss));
            Expect(current == stage && paused && AudioListener.pause && !deck.AssetOverlay, "manual pause survives closing both panels");
            Pause();
        }

        IEnumerator CheckIntegrityProgress()
        {
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.5f);
            yield return ClickPanel(WindowAction(0));
            yield return ClickPanel(Pixel(Deck.PreferencesTab(4)));
            yield return ClickPanel(Pixel(Deck.AssetVerify));
            Expect(deck.Reporting && deck.CheckingLibrary, "start integrity check on the management page");
            double end = Time.realtimeSinceStartupAsDouble + 180;
            long bytes = 0;
            int done = 0, samples = 0, withinFile = 0;
            LibraryCheck.Progress previous = null;
            bool scenes = false, middle = false, measured = false;
            while (deck.CheckingLibrary && Time.realtimeSinceStartupAsDouble < end)
            {
                yield return null;
                var status = deck.CheckProgress;
                if (status == null) continue;
                if (status.TotalBytes == 0)
                {
                    if (!scenes) yield return Capture("checking-scenes");
                    scenes = true;
                    continue;
                }
                long next = status.Bytes;
                Expect(next >= bytes && next <= status.TotalBytes && status.Done >= done &&
                    status.Done < status.Total && !string.IsNullOrEmpty(status.Current), "monotonic byte and file counters");
                if (next > bytes) samples++;
                if (next > bytes && previous == status) withinFile++;
                previous = status;
                var meter = deck.ActiveRead;
                if (meter?.RemainingSeconds > 0 && meter.PerSecond > 0 && meter.Current == status)
                    measured = true;
                bytes = next;
                done = status.Done;
                if (!middle && next >= status.TotalBytes / 2)
                {
                    middle = true;
                    Debug.Log($"PROBE_INTEGRITY progress={done}/{status.Total} bytes={bytes}/{status.TotalBytes} file={status.Current} speed={meter.PerSecond:F1} eta={meter.RemainingSeconds}");
                    yield return Capture("checking-files");
                }
            }
            Expect(middle && measured && samples > 1 && withinFile > 0 && deck.LastLibraryCheck?.Passed == true &&
                !AudioListener.pause && deck.Reporting && !deck.CheckingLibrary, "live integrity progress and successful finish");
            Debug.Log($"PROBE_INTEGRITY samples={samples} withinFile={withinFile} passed={deck.LastLibraryCheck?.Passed} objects={deck.LastLibraryCheck?.ObjectCount}");
            yield return Capture("verified");
        }

        IEnumerator CheckResources(string phase)
        {
            if (phase == "audio") { yield return CheckResourceAudio(); yield break; }
            if (phase == "playback") { yield return CheckResourcePlayback(); yield break; }
            if (phase == "progress") { yield return CheckIntegrityProgress(); yield break; }
            IEnumerator Idle()
            {
                double until = Time.realtimeSinceStartupAsDouble + 180;
                var seen = new HashSet<ReadPhase>();
                bool measured = false, captured = false;
                string label = deck.ResourceChecks == 1 ? "card" : "library";
                long previous = 0;
                while ((deck.ResourceBusy || deck.Refreshing || pending != null || wanted != null) &&
                    Time.realtimeSinceStartupAsDouble < until)
                {
                    yield return null;
                    var meter = deck.ActiveRead;
                    var status = meter?.Current;
                    if (status == null) continue;
                    if (seen.Add(status.Phase))
                        Debug.Log($"PROBE_PHASE {label} stage={status.Phase} count={status.Total} bytes={status.TotalBytes}");
                    if (phase != "current" || status.Phase != ReadPhase.LocalFiles) continue;
                    long bytes = status.Bytes;
                    Expect(bytes >= previous && bytes <= status.TotalBytes, "monotonic scoped byte count");
                    previous = bytes;
                    if (meter.PerSecond > 0 && meter.RemainingSeconds > 0) measured = true;
                    if (!captured && (label == "card" ? measured || bytes >= status.TotalBytes * .70 : measured && bytes > status.TotalBytes / 3))
                    {
                        captured = true;
                        Debug.Log($"PROBE_SCOPED {label} files={status.Done}/{status.Total} bytes={bytes}/{status.TotalBytes} speed={meter.PerSecond:F1} eta={meter.RemainingSeconds}");
                        yield return Capture("checking-" + label);
                    }
                }
                if (phase == "current")
                {
                    var scan = deck.LastScan;
                    Expect(scan.Files > 0 && scan.Bytes > 0 && scan.Seconds > 0, "completed local check " + label);
                    Debug.Log($"PROBE_CHECKED {label} files={scan.Files} bytes={scan.Bytes} seconds={scan.Seconds:F4} average={scan.Bytes / scan.Seconds:F1}");
                    if (label == "library") Expect(captured && measured, "live speed and ETA for full update check");
                }
                yield return new WaitForEndOfFrame();
                Expect(!deck.ResourceBusy && !deck.Refreshing && pending == null, "resource worker finished");
                Expect(deck.ResourceError == null, "resource operation " + deck.ResourceError);
            }

            bool empty = phase == "empty";
            bool upgrade = phase == "upgrade";
            int initial = library?.Scenes.Count ?? 0;
            if (empty)
            {
                Expect(initial == 0 && deck.Reporting, "missing library reached recovery");
                yield return Capture("recovery");
                yield return ClickPanel(Pixel(deck.WelcomeVisible ? Deck.WelcomeImport : Deck.RecoveryOffline));
            }
            else
            {
                if (upgrade)
                {
                    deck.Favorite(current.Info);
                    deck.SetDefault(current.Info);
                }
                current.Actor.Skip();
                yield return new WaitForSecondsRealtime(.45f);
                yield return ClickPanel(LibraryControl);
                yield return new WaitForSecondsRealtime(.3f);
                Expect(deck.Expanded, "open library");
                yield return Capture("library");
                if (phase == "github")
                {
                    deck.SimulateOnlineStartup(library);
                    yield return ClickPanel(Pixel(Deck.BrowserUpdates));
                    yield return Idle();
                    Expect(deck.ResourceChecks == 1 && deck.HasTestFeed && deck.ResourceSelection == 0 &&
                        deck.ResourceNotices == 0, "one startup catalog, no demo installation");
                    yield return Capture("github");
                    yield return ClickPanel(Pixel(Deck.UpdateCheck));
                    yield return Idle();
                    Expect(deck.ResourceChecks == 2 && deck.HasTestFeed, "manual check");
                    yield return ClickPanel(Pixel(Deck.UpdateClose));
                    yield return ClickPanel(Pixel(Deck.BrowserClose));
                    yield break;
                }
                int active = Array.FindIndex(deck.Listed, item => item.Key == current.Info.Key);
                var tile = deck.BrowserTile(active, deck.BrowserScroll);
                tile.position += Deck.BrowserList.position;
                yield return ClickPanel(Pixel(Deck.TileUpdate(tile)));
                Expect(deck.ResourcesOpen && deck.ResourceChecks == 0 && !deck.NetworkEnabled, "card opens without network requests");
                yield return Capture("offline");
                if (phase == "current")
                {
                    var stage = current;
                    var revision = library.RevisionId;
                    yield return ClickPanel(Pixel(Deck.UpdateEnable));
                    yield return Idle();
                    Expect(deck.CurrentResources > 0 && deck.ResourceChecks == 1 && deck.ResourceSelection == 0 &&
                        deck.ResourceBytes == 0 && !deck.HasTestFeed, "installed scene up to date");
                    yield return Capture("current-card");
                    yield return ClickPanel(Pixel(Deck.UpdateClose));
                    yield return ClickPanel(Pixel(Deck.BrowserClose));
                    yield return ClickPanel(WindowAction(0));
                    yield return ClickPanel(Pixel(Deck.PreferencesTab(4)));
                    yield return ClickPanel(Pixel(Deck.RecoveryUpdates));
                    yield return Idle();
                    Expect(deck.ResourcesOpen && deck.ResourceChecks == 2 && deck.CurrentResources >= initial &&
                        deck.ResourceSelection == 0 && deck.ResourceBytes == 0 && deck.ResourceOutcome == null &&
                        current == stage && library.RevisionId == revision && !AudioListener.pause,
                        "signed full catalog matches existing library and preserves playback");
                    yield return Capture("current-library");
                    Debug.Log($"PROBE_RESOURCES current installed={deck.CurrentResources} selected={deck.ResourceSelection} bytes={deck.ResourceBytes} checks={deck.ResourceChecks}");
                    yield break;
                }
                yield return ClickPanel(Pixel(Deck.UpdateTab(true)));
                deck.OfflinePath = Arg("--offline-feed");
                yield return ClickPanel(Pixel(Deck.UpdateRead));
                yield return Idle();
                int cardCount = upgrade ? 1 : 0;
                Expect(deck.ResourceSelection == cardCount && deck.ResourceChecks == 1, "single card ignores unrelated scenes");
                if (upgrade) Expect(deck.ResourceBytes > 0 && deck.ResourceBytes < 1024 * 1024, "subtitle patch only");
                yield return Capture("card");
                yield return ClickPanel(Pixel(Deck.UpdateClose));
                yield return ClickPanel(Pixel(Deck.BrowserOffline));
            }
            Expect(deck.ResourcesOpen && !deck.NetworkEnabled, "offline entry");
            if (!deck.ResourcesOpen) yield break;
            deck.OfflinePath = Arg("--offline-feed");
            yield return ClickPanel(Pixel(Deck.UpdateRead));
            yield return Idle();
            int count = int.Parse(Arg("--expected-count"));
            long size = deck.ResourceBytes;
            Expect(deck.ResourceSelection == count && size > 0 && (library?.Scenes.Count ?? 0) == initial,"all changes selected before install");
            yield return Capture("updates");
            yield return ClickPanel(Pixel(deck.UpdateNone));
            Expect(deck.ResourceSelection == 0 && deck.ResourceBytes == 0, "deselect all");
            var row = deck.UpdateList;
            if (phase == "linked")
            {
                if (!library.Root.StartsWith(Path.GetFullPath(check).TrimEnd('\\')+"\\", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Install probes require an isolated destination.");
                yield return ClickPanel(Pixel(new Vector2(row.center.x, row.y+29)));
                Expect(deck.ResourceSelection == 2 && deck.ResourceBytes > 0 && deck.ResourceBytes < size,
                    "one new scene automatically selects its missing track");
                yield return Capture("linked");
                yield return ClickPanel(Pixel(Deck.UpdateSubmit));
                yield return Idle();
                var result = deck.ResourceOutcome;
                Expect(result?.Installed.Count == 2 && result.Installed.Contains("Home/10000") &&
                    result.Installed.Contains("Music/38") && result.Failed.Count == 0, "only the linked pair installed");
                Expect(library.Scenes.Count == initial + 1 && library.Find("Home/10000") != null &&
                    current.Info.Key == "Home/10021" && !AudioListener.pause, "updated library preserves playback");
                yield return Capture("linked-installed");
                Debug.Log($"PROBE_RESOURCES linked initial={initial} after={library.Scenes.Count} installed={string.Join(",", result.Installed)}");
                yield break;
            }
            yield return ClickPanel(Pixel(deck.UpdateAll));
            Expect(deck.ResourceSelection == count && deck.ResourceBytes == size, "select all restores transfer");
            yield return ClickPanel(Pixel(new Vector2(row.center.x,row.y+29)));
            Expect(deck.ResourceSelection == count-1 && deck.ResourceBytes < size,"toggle one row");
            yield return Capture("selection");
            yield return ClickPanel(Pixel(deck.UpdateAll));
            if (phase is "install" or "retry" || empty || upgrade)
            {
                if (!empty && !library.Root.StartsWith(Path.GetFullPath(check).TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Install probes require an isolated destination.");
                yield return ClickPanel(Pixel(Deck.UpdateSubmit));
                yield return Capture("applying");
                yield return Idle();
                if (phase == "retry")
                {
                    Expect(deck.ResourceOutcome?.Installed.Count == count-1 && deck.ResourceOutcome.Failed.Keys.Single() == "Home/10150"
                        && library.Find("Home/10150") == null && library.Find("Home/10151") != null,
                        "unrelated changes installed, missing item deferred");
                    var pack = Directory.GetFiles(check,"*.ldpack").Single();
                    Expect(deck.ResourceSelection == 1 && deck.ResourceBytes == new FileInfo(pack).Length,"retry only failed pack");
                    yield return Capture("retry");
                    File.Copy(pack, Path.Combine(check,"feed",Path.GetFileName(pack)));
                    yield return ClickPanel(Pixel(Deck.UpdateSubmit));
                    yield return Idle();
                    Expect(deck.ResourceOutcome?.Installed.Single() == "Home/10150","failed item installed");
                }
                else Expect(deck.ResourceOutcome?.Installed.Count == count,"all selected items installed");
                Expect(deck.ResourceBytes == 0,"compared after install");
                yield return Capture("installed");
                if (empty)
                {
                    yield return ClickPanel(Pixel(Deck.UpdateSubmit));
                    yield return Idle();
                    Expect(current != null && !deck.AssetOverlay, "open first installed scene");
                }
                Expect(library?.Scenes.Count == initial+(upgrade ? 14 : count),"new content searchable in active library");
                if (upgrade)
                {
                    Expect(deck.IsFavorite(current.Info) && deck.DefaultScene == current.Info.Key, "favorite and default preserved");
                    Expect(library.DialogLanguages(library.Find("Home/10148")).captions.Contains(CaptionLanguage.English),
                        "added languages visible in refreshed library");
                }
                if (library != null) Expect(library.Find("Home/10150") != null,"new key is available");
            }
            if (deck.ResourcesOpen) yield return ClickPanel(Pixel(Deck.UpdateClose));
            if (deck.Expanded) yield return ClickPanel(Pixel(Deck.BrowserClose));
            Debug.Log($"PROBE_RESOURCES {phase} initial={initial} offered={count} bytes={size} after={library?.Scenes.Count} checks={deck.ResourceChecks}");
        }
    }
}
#endif
