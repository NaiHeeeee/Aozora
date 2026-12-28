// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

#if !LUMA_PORTABLE
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LumaDeck
{
    public sealed partial class Viewer
    {
        IEnumerator CheckButtonSounds()
        {
            bool muted = buttons.Source.mute;
            int touch = buttons.TouchCount, back = buttons.BackCount;
            buttons.Source.mute = true;
            buttons.Press(false);
            buttons.Press(true);
            Expect(buttons.TouchCount == touch && buttons.BackCount == back, "muted buttons stay silent");
            buttons.Source.mute = false;
            foreach (bool close in new[] { false, true })
            {
                buttons.Source.Stop();
                buttons.Press(close);
                Expect(buttons.Source.isPlaying && AudioListener.volume == 0, "button audio starts under silent listener");
                yield return null;
            }
            buttons.Source.mute = muted;
            Expect(buttons.TouchCount == touch + 1 && buttons.BackCount == back + 1, "distinct button sounds");
            Debug.Log($"PROBE_BUTTONS locale={deck.Strings.Locale} touch={buttons.TouchCount} back={buttons.BackCount}");
            Debug.Log($"PROBE_CUES press={buttons.PressLength} back={buttons.BackLength} local={buttons.LocalPress},{buttons.LocalBack}");
        }

        IEnumerator CheckWelcome(string root)
        {
            Expect(library == null && current == null && pending == null && deck.Reporting &&
                deck.Folder == null && AudioListener.pause && !startupChecked, "first launch without a usable library");
            yield return Capture("no-library");
            yield return PanelKey(KeyCode.Escape);
            Expect(deck.Reporting && deck.Folder == null && AudioListener.pause, "escape keeps startup recovery available");
            bool fresh = deck.WelcomeVisible;
            if (fresh && root == null)
            {
                Expect(deck.GuideAvailable && deck.CaptionFont && deck.CaptionFont.dynamic &&
                    deck.Art.Transition && deck.Art.Transition.shader.isSupported && buttons?.Source && buttons.Source.mute,
                    "standalone controls and mute state");
                foreach (int i in new[] { 1, 2, 3, 0 })
                {
                    string code = new[] { "zh", "zh-TW", "en", "ja" }[i];
                    yield return ClickPanel(Pixel(Deck.WelcomeLocale(i)));
                    Expect(deck.Strings.Locale == code && deck.GuideAvailable, "welcome language " + code);
                    yield return Capture("welcome-" + code);
                    yield return ClickPanel(Pixel(Deck.WelcomeInfo));
                    Expect(deck.ShowingLicense && !deck.WelcomeVisible, "open license " + code);
                    yield return Capture("license-" + code);
                    if (i % 2 == 0) yield return PanelKey(KeyCode.Escape);
                    else yield return ClickPanel(Pixel(Deck.WelcomeInfo));
                    Expect(deck.WelcomeVisible && !deck.ShowingLicense, "return from license " + code);
                }
                yield return ClickPanel(Pixel(Deck.WelcomeImport));
                Expect(deck.ResourcesOpen && !deck.NetworkEnabled && deck.ResourceChecks == 0, "offline import only");
                yield return ClickPanel(Pixel(Deck.UpdateClose));
            }
            yield return ClickPanel(Pixel(fresh ? Deck.WelcomeOpen : Deck.AssetOpen));
            Expect(deck.Folder == "", "open a library from empty startup");
            if (root == null)
            {
                yield return Capture("welcome-path");
                yield return PanelKey(KeyCode.Return);
                Expect(!string.IsNullOrEmpty(deck.AssetMessage) && library == null, "empty path stays in dialog");
                yield return PanelKey(KeyCode.Escape);
                Expect(deck.WelcomeVisible && !deck.ResourcesOpen && deck.ResourceChecks == 0, "cancel restores welcome");
                yield return CheckButtonSounds();
                yield return ClickPanel(Pixel(Deck.WelcomeOnline));
                Expect(deck.ResourcesOpen && !deck.NetworkEnabled && deck.ResourceChecks == 0, "online page waits for consent");
                yield return Capture("online-disabled");
                Debug.Log("PROBE_WELCOME languages=4 requests=0");
                if (Arg("--catalog-check") == "yes")
                {
                    yield return ClickPanel(Pixel(Deck.UpdateEnable));
                    double until = Time.realtimeSinceStartupAsDouble + 90;
                    while (deck.ResourceBusy && Time.realtimeSinceStartupAsDouble < until) yield return null;
                    Expect(!deck.ResourceBusy && deck.ResourceError == null && deck.NetworkEnabled && deck.ResourceChecks == 1 &&
                        !deck.HasTestFeed && deck.ResourceSelection > 0 && deck.ResourceBytes > 0 && deck.ResourceOutcome == null &&
                        library == null && current == null, "read signed release without installing " + deck.ResourceError);
                    Debug.Log($"PROBE_CATALOG offered={deck.ResourceSelection} bytes={deck.ResourceBytes} checks={deck.ResourceChecks}");
                    yield return Capture("online-catalog");
                    int selection = deck.ResourceSelection;
                    yield return ClickPanel(Pixel(Deck.UpdateTab(false)));
                    Expect(!deck.ResourceBusy && deck.ResourceChecks == 1 && deck.ResourceSelection == selection,
                        "active tab keeps the signed catalog");
                    yield return ClickPanel(Pixel(Deck.UpdateDisable));
                    Expect(!deck.NetworkEnabled && deck.ResourceChecks == 1 && deck.ResourceSelection == 0 &&
                        deck.ResourceNotices == 0 && deck.ResourceOutcome == null, "return to offline without installing");
                }
                yield return ClickPanel(Pixel(Deck.UpdateClose));
                Expect(deck.WelcomeVisible && !deck.ResourcesOpen, "return from online catalog");
            }
        }

#if !AOZORA_SPINE_TESTS
        IEnumerator CheckLibraryOnly()
        {
            Expect(library != null && library.Scenes.Count > 0 && current == null && pending == null &&
                deck.Reporting && !startupChecked && AudioListener.pause, "library opened without scene playback");
            if (library == null || library.Scenes.Count == 0) yield break;
            var first = library.Scenes[0];
            yield return Capture("library-only");
            yield return ClickPanel(Pixel(Deck.AssetFirst));
            Expect(deck.ShowingLicense && !startupChecked && wanted == null && pending == null, "library license without playback");
            yield return PanelKey(KeyCode.Escape);
            Expect(!deck.ShowingLicense && deck.Reporting, "return from license to library");
            deck.OpenFolderField();
            deck.Folder = library.Root;
            HandleAssets(Deck.Action.OpenFolder);
            yield return null;
            Expect(deck.Reporting && deck.Folder == null && library.Find(first.Key) != null &&
                current == null && pending == null && wanted == null && !startupChecked && AudioListener.pause &&
                LoadedBundles().Count == 0 && !desktop.Active && deck.ResourceChecks == 0,
                "selecting a library never mounts scenes, starts playback or attaches the desktop");
            Debug.Log($"PROBE_LIBRARY_ONLY scenes={library.Scenes.Count} bundles={LoadedBundles().Count} requests={deck.ResourceChecks}");
        }
#else
        IEnumerator CheckAssets(string phase)
        {
            bool libraryOnly = Arg("--library-only") == "yes";
            IEnumerator WaitForRefresh()
            {
                double end = Time.realtimeSinceStartupAsDouble + 30;
                while (deck.Refreshing && Time.realtimeSinceStartupAsDouble < end) yield return null;
                Expect(!deck.Refreshing, "refresh completed before continuing");
                yield return new WaitForEndOfFrame();
            }

            IEnumerator RefreshStatus()
            {
                var previous = library.RevisionId;
                yield return ClickPanel(Pixel(Deck.AssetRefresh));
                yield return WaitForRefresh();
                string success = deck.Strings.Locale switch
                {
                    "en" => "Refreshed", "ja" => "更新しました", "zh-TW" => "重新整理完成", _ => "刷新完成"
                };
                Expect(deck.Reporting && library.RevisionId == previous && deck.AssetMessage == success,
                    "localized refresh confirmation without a revision switch");
            }

            IEnumerator OpenResourceSettings(bool capture)
            {
                yield return ClickPanel(WindowAction(0));
                Expect(deck.MenuVisible && deck.SettingsVisible, "settings from the playing scene");
                if (capture)
                {
                    yield return ClickPanel(Pixel(Deck.PreferencesTab(6)));
                    yield return PanelEvent(EventType.ScrollWheel, Pixel(Deck.PreferencesArea), 6);
                    yield return Capture("about");
                }
                yield return ClickPanel(Pixel(Deck.PreferencesTab(4)));
                if (capture) yield return Capture("resources");
                yield return null;
                Expect(deck.Reporting && !deck.MenuVisible && !deck.SettingsVisible && AudioListener.pause == paused,
                    "resource management preserves the playback state");
            }

            IEnumerator Finish()
            {
                while (pending != null) yield return null;
                yield return null;
            }
            IEnumerator Refresh(bool cancel = false)
            {
                var previous = library.RevisionId;
                deck.RefreshIndex(library, false, false);
                Expect(deck.Refreshing, "background refresh started");
                if (cancel) deck.CancelRefresh();
                yield return WaitForRefresh();
                Expect(!deck.Refreshing && (!cancel || library.RevisionId == previous), "background refresh completed");
                Debug.Log($"PROBE_REFRESH previous={previous} current={library.RevisionId} cancelled={cancel}");
            }
            IEnumerator WaitForRevision(string step)
            {
                File.WriteAllText(Path.Combine(check, step + ".request"), current.Info.Key);
                double until = Time.realtimeSinceStartupAsDouble + 45;
                string done = Path.Combine(check, step + ".done");
                while (!File.Exists(done) && Time.realtimeSinceStartupAsDouble < until) yield return null;
                Expect(File.Exists(done), "fixture updated " + step);
            }
            string Home(string root, string id) =>
                Path.Combine(root, "catalogs", Library.Open(root).RevisionId, "scenes", "home", id);
            IEnumerator OpenSelection(string path, bool throughPanel = false)
            {
                deck.Folder = path;
                deck.AssetMessage = null;
                if (throughPanel && !libraryOnly) yield return ClickPanel(Pixel(Deck.FolderSubmit));
                else HandleAssets(Deck.Action.OpenFolder);
                yield return Finish();
            }
            IEnumerator DismissError()
            {
                if (libraryOnly) problem = null;
                else yield return ClickPanel(Pixel(Deck.ConfirmButton(false)));
            }
            Debug.Log($"PROBE_ASSETS phase={phase} size={Screen.width}x{Screen.height} locale={deck.Strings.Locale} scenes={library?.Scenes.Count ?? 0} product={Application.productName} libraryOnly={libraryOnly}");
            Expect(Application.productName == AppIdentity.TestName && !remember && AudioListener.volume == 0,
                "dedicated silent product without persistent preferences");
            string expectedFolder = deck.Strings.Locale switch
            {
                "en" => "Asset folder not found", "ja" => "素材フォルダーが見つかりません",
                "zh-TW" => "找不到資源目錄", _ => "找不到资源目录"
            };
            Expect(deck.Strings.Locale == Arg("--language") &&
                deck.LoadError(new DirectoryNotFoundException()).StartsWith(expectedFolder), "asset locale");

            if (phase == "NoLibrary")
            {
                Expect(!libraryOnly, "startup recovery requires a window");
                string root = Arg("--fixture");
                yield return CheckWelcome(root);
                if (root == null) yield break;
                string path = Path.Combine(Home(root, "10088"), "scene.json");
                yield return EnterText(Pixel(Deck.FolderEntry), path);
                Expect(deck.Folder == path, "local scene path typed into the recovery field");
                yield return PanelKey(KeyCode.Return);
                yield return Finish();
                Expect(library?.Root == root && current?.Info.Key == "Home/10088" && !current.Unverified &&
                    !deck.AssetOverlay && !AudioListener.pause && startupChecked, "first scene starts after choosing a valid library");
                Debug.Log($"PROBE_ASSET_RECOVERY scene={current?.Info.Key} paused={AudioListener.pause} overlay={deck.AssetOverlay}");
                if (current != null) yield return Capture("recovered", validate: false);
                yield break;
            }

            if (libraryOnly && phase == "Empty") yield return CheckButtonSounds();

            if (phase is "Empty" or "Broken" or "Recovery")
            {
                int count = phase == "Empty" ? 0 : phase == "Broken" ? 1 : 2;
                Expect(current == null && deck.Reporting && AudioListener.pause && deck.Counts.Home == count &&
                    deck.Counts.Scenario == 0 && deck.Counts.BundleGroups == 0 && deck.Counts.ConfigCount == (count == 0 ? 2 : 3), "startup report");
                if (libraryOnly)
                {
                    Expect(library.RefreshScenes(true) == 0, "refresh retains the current revision");
                    deck.OpenFolderField();
                }
                else
                {
                    yield return Capture("status");
                    yield return RefreshStatus();
                    Expect(deck.AssetMessage != null && deck.Counts.Home == count, "refresh actionable");
                    yield return ClickPanel(Pixel(Deck.AssetOpen));
                    Expect(deck.Folder != null, "folder input");
                }
                yield return OpenSelection("", true);
                Expect(deck.AssetMessage != null && deck.Folder != null, "reject empty input");
                yield return OpenSelection(Path.Combine(check, "absent-folder"), true);
                var message = deck.AssetMessage;
                Expect(message != null && message.StartsWith(expectedFolder) && !message.Contains("absent-folder") &&
                    deck.Folder != null && current == null && pending == null, "localized missing folder keeps the input open");
                if (libraryOnly)
                {
                    if (count == 0) yield break;
                    deck.CloseAssets();
                    ApplyPause();
                    var startup = new System.Collections.Generic.Queue<SceneInfo>(library.Scenes);
                    Request(startup.Dequeue(), startup);
                }
                else
                {
                    yield return Capture("absent-folder");
                    yield return ClickPanel(Pixel(Deck.FolderCancel));
                    Expect(deck.Folder == null && deck.Reporting, "cancel to diagnostics");
                    yield return ClickPanel(Pixel(Deck.AssetFirst));
                }
                yield return Finish();
                if (phase == "Recovery")
                {
                    Expect(current?.Info.Id == 10088 && !current.Unverified && !deck.AssetOverlay && !AudioListener.pause, "first working scene");
                    if (!libraryOnly) yield return Capture("recovered", validate: false);
                }
                else Expect(current == null && deck.Reporting && !string.IsNullOrEmpty(deck.AssetMessage), "unusable library stays actionable");
                yield break;
            }

            IEnumerator SelectCurrent()
            {
                if (libraryOnly)
                {
                    Expect(library.RefreshScenes() == 0 && library.Find(current.Info.Key) == current.Info &&
                        !current.NeedsCheck(library), "unchanged revision retains the current card");
                    yield break;
                }
                yield return ClickPanel(LibraryControl);
                yield return null;
                Expect(deck.Expanded && deck.SelectorLoaded, "scene browser for the active scene");
                yield return ClickPanel(Pixel(Deck.BrowserRefresh));
                yield return WaitForRefresh();
                int index = System.Array.IndexOf(deck.Listed, current.Info);
                Expect(index >= 0 && index < 3 && deck.Notice.EndsWith("0"), "unchanged card after refresh");
                yield return ClickPanel(TileControl(index));
                yield return Finish();
            }

            if (phase == "DamagedVoice")
            {
                var audio = current.Audio;
                audio.SetDialog(VoiceSource.JpWindows, CaptionLanguage.Japanese, true);
                current.Actor.Skip();
                yield return new WaitForSeconds(1.3f);
                int cues = audio.SpeechCues, starts = audio.SpeechStarts;
                UserTalk();
                yield return new WaitForSeconds(2.8f);
                Debug.Log($"PROBE_BAD_VOICE starts={audio.SpeechStarts - starts} playing={audio.Speaking} samples={audio.SpeechSamples}");
                Expect(audio.Voice == VoiceSource.JpWindows && audio.SpeechCues == cues + 1 && audio.SpeechStarts == starts &&
                    !audio.Speaking && audio.CaptionKey == (1, 1) && !string.IsNullOrEmpty(audio.Caption),
                    "bad recording keeps subtitles without starting playback");
                if (!libraryOnly) yield return Capture("invalid-voice");
                yield return new WaitForSeconds(6);
                int sample = audio.SpeechSample;
                yield return new WaitForSeconds(.25f);
                Debug.Log($"PROBE_NEXT_VOICE starts={audio.SpeechStarts - starts} samples={sample}/{audio.SpeechSample}");
                Expect(audio.SpeechCues == cues + 2 && audio.SpeechStarts == starts + 1 && audio.CaptionKey == (1, 2) &&
                    audio.Speaking && sample > 0 && audio.SpeechSample > sample, "next recording advances after decode failure");
                if (!libraryOnly) yield return Capture("next-voice");
                yield break;
            }

            if (phase == "MusicRecovery")
            {
                IEnumerator AwaitSong()
                {
                    double until = Time.realtimeSinceStartupAsDouble + 5;
                    while (current.Audio.ChoosingSong && Time.realtimeSinceStartupAsDouble < until) yield return null;
                    yield return new WaitForSecondsRealtime(.25f);
                }

                var active = current;
                var audio = active.Audio;
                Expect(active.Info.Key == "Home/10088" && mute && audio.Track == null && audio.Music == null,
                    "start muted without music data");
                active.Actor.Skip();
                yield return new WaitForSeconds(.25f);
                Talk();
                double deadline = Time.timeAsDouble + 5;
                while ((!audio.Speaking || audio.Caption == null) && Time.timeAsDouble < deadline) yield return null;
                yield return new WaitForSeconds(.25f);
                Pause();
                yield return new WaitForSecondsRealtime(.15f);
                string text = audio.Caption;
                int voice = audio.SpeechSample;
                yield return WaitForRevision("restore");
                yield return Refresh(true);
                yield return Refresh();
                yield return null;
                Expect(current == active && voice > 0 && text != null && audio.SpeechSample == voice &&
                    audio.Caption == text && paused && AudioListener.pause, "refresh preserves the paused voice and line");
                Expect(audio.Track == null && audio.Music == null && active.NeedsCheck(library) &&
                    library.Music(library.Find(active.Info.Key))?.Id == 10023, "new music belongs to the new revision");

                Request(library.Find(active.Info.Key));
                yield return Finish();
                Expect(current != active && current.Info.Key == "Home/10088" && paused && problem == null,
                    "explicitly reselecting the scene adopts the revision");
                active = current;
                audio = active.Audio;
                Pause();
                yield return AwaitSong();
                var source = audio.Music?.Current;
                Expect(source && source.clip && source.mute && audio.HasMainClip && !audio.CanAssign && audio.Track.Id == 10023 &&
                    Mathf.Approximately(audio.Track.Gain, .6f), "restored default track");
                int sample = source ? source.timeSamples : 0;
                yield return WaitForRevision("replace");
                yield return Refresh();
                yield return new WaitForSecondsRealtime(.2f);
                Expect(source && current == active && source == audio.Music.Current && sample > 0 &&
                    source.timeSamples > sample && Mathf.Approximately(audio.Track.Gain, .6f) &&
                    Mathf.Approximately(library.MusicById(10023).Gain, .4f) && !audio.HasMainClip && !audio.CanAssign && !audio.AssignCurrent(),
                    "changed gain keeps the old playback clock and disables stale assignment");
                Debug.Log($"PROBE_SONG_REFRESH retained={current == active} voice={voice} music={sample} stale={!audio.HasMainClip}");

                Pause();
                yield return WaitForRevision("rename");
                yield return Refresh();
                var renamed = library.Find(active.Info.Key);
                Expect(renamed != active.Info && renamed.Name == "Renamed", "new card for the same scene");
                int frozen = source ? source.timeSamples : 0;
                Step(1);
                Step(-1);
                yield return Finish();
                Expect(paused && current == active && source && source.timeSamples == frozen && problem == null,
                    "reverse a switch after a card rename without restarting playback");
                Debug.Log($"PROBE_RENAME retained={current == active} music={frozen}/{current.Audio.Music?.Current.timeSamples}");
                Pause();

                Request(library.Find("Home/10001"));
                yield return Finish();
                Expect(current.Info.Key == "Home/10001", "switch away while muted");
                Request(library.Find("Home/10088"));
                yield return Finish();
                yield return AwaitSong();
                source = current.Audio.Music?.Current;
                Expect(source && source.clip && source.mute && current.Audio.PlayingMusic &&
                    Mathf.Approximately(source.volume, .4f * deck.Levels.Music), "muted entry loads updated track");
                int silent = source ? source.timeSamples : 0;
                ToggleSound();
                yield return new WaitForSecondsRealtime(.2f);
                Expect(source && source == current.Audio.Music.Current && !source.mute && silent > 0 &&
                    source.timeSamples > silent && AudioListener.volume == 0, "unmute follows existing clock");
                Debug.Log($"PROBE_SONG_ENTRY mutedSample={silent} unmutedSample={current.Audio.Music?.Current.timeSamples}");
                string revision = library.RevisionId;
                active = current;
                sample = source ? source.timeSamples : 0;
                yield return WaitForRevision("damage");
                yield return Refresh();
                bool rejected = false;
                try { library.RefreshScenes(); }
                catch (InvalidDataException e) { rejected = e.Message.Contains("music-10023"); }
                yield return new WaitForSecondsRealtime(.2f);
                Expect(rejected && library.RevisionId == revision && !current.NeedsCheck(library) && current == active &&
                    source && current.Audio.Music.Current == source && source.timeSamples > sample,
                    "failed verification retains the last complete revision and its running music");
                yield break;
            }

            if (phase == "Retry")
            {
                var active = current;
                Expect(active?.Info.Key == "Home/10088" && !active.Unverified, "retry starts on a complete scene");
                active.Actor.Skip();
                yield return new WaitForSeconds(.4f);
                Pause();
                var originalBundles = LoadedBundles();
                double held = active.Actor.Elapsed;
                if (!libraryOnly) yield return Capture("retry-before");
                var broken = library.Find("Home/10001");
                Request(broken);
                yield return Finish();
                Expect(problem?.Contains("voice-10001-cn-eimi_memoriallobby_1_1") == true && current == active &&
                    active.Actor.Elapsed == held && paused && AudioListener.pause && originalBundles.SetEquals(LoadedBundles()),
                    "failed entry retains the active scene, pause and mounts");
                if (!libraryOnly) yield return Capture("retry-missing");
                yield return DismissError();
                Expect(problem == null && paused && current == active, "acknowledge missing voice without resuming");
                yield return WaitForRevision("repair");
                library.RefreshScenes();
                var replacement = library.Find("Home/10001");
                Expect(replacement != broken && current == active && active.NeedsCheck(library),
                    "publishing a repair does not replace the running revision");
                Request(replacement);
                yield return Finish();
                var repaired = current;
                Expect(repaired != active && repaired.Info == replacement && !repaired.Unverified && paused &&
                    problem == null && repaired.OwnsBundles(library.Bundles(replacement)), "adopt the repaired scene on retry");
                repaired.Audio.SetDialog(VoiceSource.CnAndroid, CaptionLanguage.SimplifiedChinese, true);
                Expect(repaired.Audio.Voice == VoiceSource.CnAndroid && repaired.Audio.Language == CaptionLanguage.SimplifiedChinese,
                    "repaired Chinese recording restores the voice option");
                Pause();
                current.Actor.Skip();
                yield return new WaitForSeconds(.4f);
                if (!libraryOnly) yield return Capture("retry-repaired");
                Pause();
                double elapsed = repaired.Actor.Elapsed;
                yield return SelectCurrent();
                Expect(current == repaired && paused && pending == null && repaired.Actor.Elapsed == elapsed &&
                    !repaired.NeedsCheck(library) && problem == null, "verified card closes without restarting");
                Debug.Log($"PROBE_RETRY scene={current.Info.Key} replaced={repaired != active} verified={!current.Unverified} paused={paused}");
                yield break;
            }

            if (phase is "NoManifest" or "Incomplete" or "EmptyVoice")
            {
                string missing = phase switch
                {
                    "NoManifest" => "scene.json",
                    "Incomplete" => "voice-10001-cn-eimi_memoriallobby_1_1",
                    _ => "voice-10000-jp-aru_memoriallobby_1_1"
                };
                Expect(current == null && pending == null && deck.Reporting && AudioListener.pause &&
                    deck.AssetMessage?.Contains(missing) == true, "incomplete native scene must not start " + missing);
                if (!libraryOnly)
                {
                    yield return Capture("rejected", validate: false);
                    var originalEntry = File.ReadAllText(Path.Combine(library.Root, "library.json"));
                    yield return ClickPanel(Pixel(Deck.AssetVerify));
                    double end = Time.realtimeSinceStartupAsDouble + 30;
                    while (deck.CheckingLibrary && Time.realtimeSinceStartupAsDouble < end) yield return null;
                    var result = deck.LastLibraryCheck;
                    var issue = phase == "NoManifest" ? LibraryIssue.Contents : LibraryIssue.Object;
                    Expect(!deck.CheckingLibrary && result?.Issue == issue && result.Detail.Contains(missing) &&
                        result.Revision == library.RevisionId && deck.Reporting && AudioListener.pause && current == null &&
                        File.ReadAllText(Path.Combine(library.Root, "library.json")) == originalEntry,
                        "read-only verification identifies the damaged file " + missing + " " + result?.Detail);
                    Debug.Log($"PROBE_BAD_LIBRARY phase={phase} issue={result?.Issue} file={missing}");
                    yield return Capture("integrity-error", validate: false);
                }
                deck.CloseAssets();
                ApplyPause();
                Request(library.Find("Home/10088"));
                yield return Finish();
                Expect(current?.Info.Id == 10088 && !current.Unverified && !deck.AssetOverlay && !AudioListener.pause,
                    "working scene starts after rejected native entry");
                if (!libraryOnly) yield return Capture("clean", validate: false);
                yield break;
            }

            if (current == null) { Expect(false, "missing starting scene"); yield break; }
            current.Actor.Skip();
            yield return new WaitForSecondsRealtime(.45f);
            var before = current;
            if (phase is "ColdMain" or "ColdDependency" or "ColdRestored")
            {
                Pause();
                var mounted = LoadedBundles();
                var sourceLibrary = library;
                var strings = deck.Strings;
                var audio = buttons;
                double elapsed = before.Actor.Elapsed;
                ShowAssets();
                deck.Folder = Home(Arg("--fixture"), "10001");
                HandleAssets(Deck.Action.OpenFolder);
                yield return Finish();
                if (phase == "ColdRestored")
                    Expect(current != before && current?.Info.Key == "Home/10001" && library != sourceLibrary &&
                        !current.Unverified && !deck.AssetOverlay && paused && AudioListener.pause, "import after restoring unseen CABs");
                else
                {
                    string cab = phase == "ColdMain" ? "CAB-e4397752f506483e99ce1924f058fb8b" : "CAB-2e61f2162d6eb09cf995ae686b5a91c2";
                    Expect(deck.AssetMessage == deck.UnreadableBundle(cab) &&
                        deck.Folder != null && current == before && library == sourceLibrary && mounted.SetEquals(LoadedBundles()) &&
                        before.Actor.Elapsed == elapsed && paused && AudioListener.pause && deck.Strings == strings && buttons == audio,
                        "reject unseen changed CAB and retain active library " + cab);
                }
                Debug.Log($"PROBE_COLD phase={phase} active={current?.Info.Key} paused={paused} retained={current == before}");
                yield break;
            }
            var original = library;
            int storyCount = library.Scenes.Count(s => s.Scenario);
            int homeCount = library.Scenes.Count - storyCount;
            var originalStrings = deck.Strings;
            var originalButtons = buttons;
            if (libraryOnly)
            {
                Pause();
                ShowAssets();
                deck.OpenFolderField();
            }
            else
            {
                yield return ClickPanel(LibraryControl);
                yield return null;
                yield return ClickPanel(Pixel(Deck.BrowserImport));
                Expect(deck.Folder != null && !deck.Reporting && deck.Expanded && AudioListener.pause, "folder from selector");
                yield return ClickPanel(Pixel(Deck.FolderCancel));
                Expect(!deck.AssetOverlay && deck.Expanded && current == before && !AudioListener.pause, "cancel back to list");
                yield return ClickPanel(Pixel(Deck.BrowserClose));
                Expect(!deck.Expanded && !deck.SelectorLoaded, "release selector after cancel");
                yield return OpenResourceSettings(true);
                yield return new WaitForEndOfFrame();
                Expect(!lens.targetTexture, "report releases settings backdrop by first rendered frame");
                if (!deck.Reporting) yield break;
                yield return Capture("installed");
                var track = before.Actor.Lead.AnimationState.GetCurrent(0);
                float position = track.TrackTime;
                deck.RefreshIndex(library,false,false);
                yield return WaitForRefresh();
                Expect(deck.Reporting && deck.AssetMessage != null && deck.Counts.Home == homeCount && deck.Counts.Scenario == storyCount,
                    "browser refresh updates the visible resource status");
                yield return RefreshStatus();
                Expect(!AudioListener.pause && Time.timeScale == 1 && track.TrackTime > position, "refresh preserves playback");
                yield return ClickPanel(Pixel(Deck.AssetDismiss));
                Expect(!deck.AssetOverlay && !AudioListener.pause && !deck.MenuVisible && !deck.SettingsVisible &&
                    current == before, "close diagnostics without interrupting the original scene");
                Pause();
                yield return OpenResourceSettings(false);
                yield return ClickPanel(Pixel(Deck.AssetOpen));
                Expect(deck.Folder == "" && deck.Reporting && paused && AudioListener.pause, "open a path while paused");
                yield return Capture("folder");
            }
            var data = deck.Counts;
            Expect(data.Home == homeCount && data.Scenario == storyCount && data.ConfigCount == 3 && data.BundleGroups == 3 &&
                data.LobbyIllust == 15 && data.CharacterCollect == 15 && data.SchoolIcon == 2, "all asset totals");
            var fixture = Arg("--fixture");
            if (libraryOnly && phase == "Full")
            {
                foreach (string rejectedPath in new[] { "EmptyFolder", "UnknownFormat" })
                {
                    yield return OpenSelection(Path.Combine(check, rejectedPath));
                    Expect(!string.IsNullOrWhiteSpace(deck.AssetMessage) && deck.Folder != null &&
                        library == original && current == before && pending == null && paused, "reject " + rejectedPath);
                    Debug.Log($"PROBE_REJECTED kind={rejectedPath} retained={current == before} error={deck.AssetMessage}");
                }
            }
            yield return OpenSelection("//local.invalid/asset", true);
            Expect(deck.Folder != null && deck.AssetMessage != null && current == before && pending == null, "only local folders");
            string unavailable = phase == "Update"
                ? Path.Combine(fixture, "catalogs", "incomplete", "scenes", "home", "10001")
                : Home(fixture, "10001");
            yield return OpenSelection(unavailable, true);
            Expect(current == before && library == original && deck.Folder != null && deck.AssetMessage != null &&
                paused && AudioListener.pause, "reject incomplete or obsolete selection without changing playback");
            Expect(deck.Strings == originalStrings && buttons == originalButtons && buttons != null && buttons.Source,
                "failed switch keeps interface resources");
            if (!libraryOnly) yield return Capture("rejected");
            yield return OpenSelection(Path.Combine(Home(fixture, "10088"), "scene.json"), true);
            Expect(library != original && current != before && current?.Info.Id == 10088 && !current.Unverified &&
                paused && AudioListener.pause && !deck.AssetOverlay && !deck.SettingsVisible, "scene document preserves pause");
            Expect(deck.Strings == originalStrings && buttons == originalButtons && buttons.Source,
                "switches retain the program's language and button audio");
            Expect(current != null && current.OwnsBundles(library.Bundles(current.Info)), "shared bundles follow the surviving stage");
            if (phase == "Update")
            {
                var single = current;
                Step(-1);
                yield return Finish();
                Step(1);
                yield return Finish();
                Expect(library.Scenes.Count == 1 && current == single && paused, "single scene arrows retain playback");
                Debug.Log($"PROBE_SINGLE retained={current == single} paused={paused}");
                yield return OpenSelection(fixture);
                Expect(current != single && library.Root == fixture && current.Info.Id == 10088 && paused,
                    "open the native root");
                single = current;
                yield return OpenSelection(Path.Combine(fixture, "library.json"));
                Expect(current != single && library.Root == fixture && current.Info.Id == 10088 && paused,
                    "open the native entry file");
                var active = current;
                var second = library;
                var mounted = LoadedBundles();
                double clock = active.Actor.Elapsed;
                yield return WaitForRevision("update");

                // The new bytes match their own digest but conflict with a CAB held by the old stage.
                yield return Refresh();
                var replacement = library.Find(active.Info.Key);
                Expect(replacement != active.Info && active.NeedsCheck(library), "refresh exposes the replacement");
                Request(replacement);
                yield return Finish();
                Expect(current == active && active.NeedsCheck(library) && problem?.Contains("CAB-00e8b911") == true &&
                    paused && active.Actor.Elapsed == clock && mounted.SetEquals(LoadedBundles()),
                    "same Unity identity with different content cannot replace an active package");
                yield return DismissError();
                Expect(problem == null && paused && active == current, "acknowledge conflict without replacing scene");
                yield return OpenSelection(Home(fixture, "10088"));
                Expect(library == second && active == current && deck.AssetMessage?.Contains("CAB-00e8b911") == true &&
                    paused && mounted.SetEquals(LoadedBundles()) && deck.Strings == originalStrings && buttons == originalButtons,
                    "reject a second attempt from the current scene directory");
                Expect(deck.ChangeLanguage(library, "ja"), "choose Japanese before returning to the original library");
                var chosenStrings = deck.Strings;
                yield return OpenSelection(Home(Arg("--source"), "10088"));
                Expect(current != active && library != second && !deck.AssetOverlay && deck.AssetMessage == null &&
                    !current.Unverified && current.OwnsBundles(library.Bundles(current.Info)) && paused &&
                    buttons == originalButtons && buttons.Source && buttons.Source.mute == mute &&
                    buttons.Source.volume == deck.Levels.Interface && deck.Strings == chosenStrings &&
                    deck.Strings.Locale == "ja", "original package is reusable, language and audio remain independent of the library");
                Debug.Log($"PROBE_UPDATE scene={current.Info.Key} paused={paused} locale={deck.Strings.Locale} buttons={buttons != null}");
            }
            Pause();
        }
#endif
    }
}
#endif
