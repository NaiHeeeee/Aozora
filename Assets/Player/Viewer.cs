// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace LumaDeck
{
    public sealed partial class Viewer : MonoBehaviour
    {
        Vector3 mouseDown;
        bool withinTapDistance;
        Vector2 lastPoint;
        bool pan;
        int lastUserTalkFrame = -1;

        static string Arg(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            int pos = Array.IndexOf(args, flag);
            return pos >= 0 && pos + 1 < args.Length ? args[pos + 1] : null;
        }

        Library library;
        Stage current, pending;
        SceneInfo wanted;
        string problem, source;
        // Keep material motion continuous through skip notices, including the frame after cancel.
        sealed class SceneShaderTime : ScriptableRenderPass
        {
            public float Offset;

            public SceneShaderTime() => renderPassEvent = RenderPassEvent.BeforeRenderingOpaques;

            sealed class PassData { public float Clock; }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                using var pass = graph.AddRasterRenderPass<PassData>("Scene shader time", out var data);
                data.Clock = Time.time + Offset;
                pass.AllowGlobalStateModification(true);
                pass.SetRenderFunc(static (PassData values, RasterGraphContext context) =>
                {
                    float t = values.Clock;
                    context.cmd.SetGlobalVector("_Time", new Vector4(t / 20, t, 2 * t, 3 * t));
                    context.cmd.SetGlobalVector("_TimeParameters", new Vector4(t, Mathf.Sin(t), Mathf.Cos(t), 0));
                });
            }
        }

        readonly SceneShaderTime shaderTime = new();

        void ApplySceneTime(ScriptableRenderContext context, Camera camera)
        {
            if (camera == lens && shaderTime.Offset > 0)
                camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(shaderTime);
        }

        Camera lens;
        readonly DesktopHost desktop = new();
        Deck deck;
        ClickFeedback feedback;
        LocalCursor cursor;
        ButtonAudio buttons;
        bool paused, skipPrompt, pausedForAssets;
        bool HoldForAssets => deck.AssetOverlay && (current == null || !deck.Reporting);
        bool loadingOverlay;
        float loadingStarted, loadingFinished;
        bool LoadingVisible => loadingOverlay && (pending != null || Time.unscaledTime - loadingFinished < .1f);
        // A reversal can finish before the next arrow arrives, while the mask is still fading.
        bool LoadingTakesArrows => pending != null || (LoadingVisible && problem == null && !deck.Expanded);
        float promptStarted;
        bool HideControls => (editing || current?.Actor.Opening == true && !paused) &&
            !deck.Expanded && problem == null && pending == null;
        bool mute = true;
        string check;
        bool remember;
        double nextSave = 60;
#if !LUMA_PORTABLE
        string preferencePhase;
#endif

        void Start()
        {
#if LUMA_PORTABLE
            // Reject test invocations before touching the normal profile, login or desktop.
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--check") >= 0)
            {
                enabled = false;
                Application.Quit(2);
                return;
            }
            check = null;
            remember = true;
            const bool testProfile = false;
#else
            check = Arg("--check");
            if (check != null && Application.productName == AppIdentity.TestName)
                preferencePhase = Arg("--preference-test");
            guideTest = check == null ? null : Arg("--guide-test");
            bool testProfile = Application.productName == AppIdentity.TestName;
            remember = check == null || preferencePhase != null || (testProfile && guideTest != null);
            if (testProfile && guideTest == "interrupt")
            {
                PlayerPrefs.SetInt(GuideKey, 0);
                PlayerPrefs.SetString("Language", "zh");
            }
#endif
            deck = new Deck(remember);
#if LUMA_PORTABLE
            deck.InitManagement(remember, null, false, Arg("--update-feed"), null);
#else
            deck.InitManagement(remember, check, testProfile, Arg("--update-feed"), Arg("--management-url"));
#endif
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            if (Application.productName == AppIdentity.Name && !Array.Exists(Environment.GetCommandLineArgs(), arg => arg == "--check"))
            {
                string exe = Path.Combine(Path.GetDirectoryName(Application.dataPath), AppIdentity.FileName);
                deck.ApplyLogin = (before, after) => System.Threading.Tasks.Task.Run(() => LoginStart.Change(before, after, exe));
                Application.wantsToQuit += FinishLogin;
            }
#endif
            deck.Levels.Changed += ApplyLevels;
            deck.ButtonPressed = back => buttons?.Press(back);
            deck.ApplyFrameRate(remember);
#if LUMA_PORTABLE
            deck.LoadGraphics(true);
#else
            if (remember) deck.LoadGraphics(check == null || (preferencePhase == "graphics" && Arg("--graphics-test") != "write"));
#endif
            lens = GetComponent<Camera>();
            RenderPipelineManager.beginCameraRendering += ApplySceneTime;
            lens.orthographic = true;
            lens.nearClipPlane = -10;
            lens.farClipPlane = 10;
            lens.clearFlags = CameraClearFlags.SolidColor;
            lens.backgroundColor = new Color32(15, 24, 37, 255);
            lens.GetUniversalAdditionalCameraData().antialiasingQuality = AntialiasingQuality.High;
            gameObject.AddComponent<AudioListener>();
            if (check != null) AudioListener.volume = 0;
            if (remember) mute = PlayerPrefs.GetInt("Audio", 0) != 1;
            if (check == null && !testProfile) tray = new TrayHost(BuildTrayMenu);
            Open();
            var missingRoot = Path.Combine(check ?? Application.persistentDataPath, "AozoraLibrary");
            deck.InitResources(library, missingRoot, Arg("--resource-feed"), check == null && !testProfile);
#if !LUMA_PORTABLE
            if (check != null) StartCoroutine(Verify());
#endif
        }

        Library SavedLibrary()
        {
            string saved = remember ? PlayerPrefs.GetString("Source") : null;
            if (string.IsNullOrWhiteSpace(saved)) return null;
            try { return Library.Open(saved, allowEmpty: true); }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                Debug.LogWarning("上次使用的资源库不可用 " + e.Message);
                return null;
            }
        }

        void Open()
        {
            try
            {
                string program = InstallLayout.Resources(Path.GetDirectoryName(Application.dataPath));
                cursor = deck.Cursor = new LocalCursor(remember, program);
                feedback = new ClickFeedback();
                string language = Arg("--language") ?? (remember ? PlayerPrefs.GetString("Language", "zh") : "zh");
                deck.Strings = UiStrings.Load(language);
                buttons = new ButtonAudio(gameObject, program);
                buttons.Source.mute = mute;
                ApplyLevels();

                source = Arg("--source");
                var opened = source == null ? SavedLibrary() : null;
                if (source == null && opened == null)
                {
                    string hint = Path.Combine(program, "Library.txt");
                    source = File.Exists(hint) ? File.ReadAllText(hint).Trim() : "";
                    if (source.Length == 0) { ShowAssets(); return; }
                }
                library = opened ?? Library.Open(source, allowEmpty: true);
                source = library.Root;
                deck.ReleaseSelector();
                deck.SetLibrary(library, remember);
#if !LUMA_PORTABLE
                if (check != null && Arg("--startup-test") is string test)
                {
                    if (test != "restore") deck.CustomIntro = test is not ("flow" or "write");
                    mute = test == "silent";
                    if (test == "recovery") { ShowAssets(); return; }
                }
#endif
                problem = null;
                if (!BeginFirstGuide()) LoadInitialScene();
            }
            catch (Exception e)
            {
                if (library == null) ShowAssets(deck.LoadError(e));
                else Fail(e);
            }
        }

        const string GuideKey = "GuideComplete";
#if !LUMA_PORTABLE
        string guideTest;
#endif
        (Library library, SceneInfo scene)? guideSelection;

        bool BeginFirstGuide()
        {
            if (!ScenePlayback.Available) return false;
#if LUMA_PORTABLE
            if (!deck.GuideAvailable || PlayerPrefs.GetInt(GuideKey) == 1) return false;
#else
            bool first = remember && preferencePhase == null && PlayerPrefs.GetInt(GuideKey) != 1;
            if (!deck.GuideAvailable || (!first && guideTest != "flow")) return false;
#endif
            deck.BeginGuide();
            return true;
        }

        void LoadInitialScene()
        {
            try
            {
                if (!ScenePlayback.Available || library.Scenes.Count == 0)
                {
                    ShowAssets();
                    return;
                }
                string requested = Arg("--scene");
                if (requested != null)
                {
                    Request(library.Find(requested) ?? throw new InvalidDataException("找不到场景 " + requested));
                    return;
                }
                var preferred = library.Find(deck.DefaultScene);
                var startup = new Queue<SceneInfo>();
                var pick = deck.PickStartup(library, preferred);
                if (pick != null) startup.Enqueue(pick);
                if (preferred != null && preferred != pick) startup.Enqueue(preferred);
                var last = remember ? library.Find(PlayerPrefs.GetString("Last")) : null;
                if (last != null && !startup.Contains(last)) startup.Enqueue(last);
                Request(startup.Count > 0 ? startup.Dequeue() : library.Scenes[0], startup);
            }
            catch (Exception e)
            {
                ShowAssets(deck.LoadError(e));
            }
        }

        void Fail(Exception e)
        {
            problem = deck.LoadError(e);
            Debug.LogError($"LOAD_FAILED {e}");
        }

        void Request(SceneInfo next) => Request(next, null);

        void Request(SceneInfo next, Queue<SceneInfo> startup)
        {
            if (skipPrompt) ResolveSkip(false);
            CancelGesture();
            current?.Pointer.Reset();
            deck.ClosePanels();
            wanted = next;
            problem = null;
            if (pending == null) StartCoroutine(Load(startup));
        }

        IEnumerator Load(Queue<SceneInfo> startup, Library candidate = null, string folder = null, bool automatic = false)
        {
            if (!ScenePlayback.Available || current == null && candidate?.Scenes.Count == 0)
            {
                wanted = null;
                if (candidate != null)
                {
                    library = candidate;
                    source = library.Root;
                    deck.SetLibrary(library, remember);
                    if (remember) PlayerPrefs.SetString("Source", source);
                }
                ShowAssets();
                yield break;
            }
            if (current == null && BeginIntro(candidate ?? library) is IEnumerator opening) yield return opening;
            var previous = current;
            int session = wallpaperSession;
            bool Cancelled() => wanted != null || (automatic && session != wallpaperSession);
#if LUMA_PORTABLE
            loadingOverlay = !automatic && deck.ShowLoading;
#else
            loadingOverlay = !automatic && deck.ShowLoading && (check == null || Arg("--loading-test") is "yes" or "cancel");
#endif
            // The first scene has no image to fade from. Draw the loading surface on its first frame.
            loadingStarted = Time.unscaledTime - (previous == null ? .25f : 0f);
            while (wanted != null)
            {
                pending = new Stage(wanted);
                wanted = null;
                bool failed = false;
                bool retry = candidate == null && current?.Info.Key == pending.Info.Key && current.NeedsCheck(library);
                var job = pending.Prepare(candidate ?? library, Cancelled, remember, candidate != null || retry,
                    retry ? current : null);
                while (true)
                {
                    bool more;
                    try
                    {
                        more = job.MoveNext();
                        if (!more && !Cancelled() && !pending.Revalidated)
                            deck.ApplyDialogDefaults(pending);
                    }
                    catch (Exception e)
                    {
                        failed = true;
                        if (wanted != null) startup = null;
                        else if (automatic) Debug.LogWarning($"ROTATION_SKIPPED {pending.Info.Key} {e.Message}");
                        else if (startup?.Count > 0)
                        {
                            wanted = startup.Dequeue();
                            Debug.LogWarning($"STARTUP_UNAVAILABLE {pending.Info.Key} fallback={wanted.Key} {e.Message}");
                        }
                        else if (candidate != null)
                        {
                            deck.AssetMessage = deck.LoadError(e);
                            loadingOverlay = false;
                            Debug.LogWarning("FOLDER_REJECTED " + e.Message);
                        }
                        else if (current == null)
                        {
                            Debug.LogWarning("STARTUP_FAILED " + e.Message);
                            ShowAssets(deck.LoadError(e));
                        }
                        else Fail(e);
                        break;
                    }
                    if (!more) break;
                    yield return job.Current;
                }
                if (!failed) startup = null;
                if (wanted != null) candidate = null;
                if (Cancelled() || failed || pending.Revalidated)
                {
                    pending.Retire(current);
                    // Reversing a pending switch must not recreate the still-visible scene.
                    if (wanted?.Key == current?.Info.Key) wanted = null;
                }
                else
                {
                    if (candidate != null)
                    {
                        library = candidate;
                        source = folder ?? library.Root;
                        if (deck.Expanded) deck.ShowList(current?.Info);
                        deck.ClosePanels();
                        deck.CloseAssets();
                        deck.SetLibrary(library, remember);
                    }
                    if (current == null) pendingAutoWallpaper = deck.AutoWallpaper;
                    current?.Retire(pending);
                    current = pending;
                    shaderTime.Offset = 0;
                    ApplyPause();
                    lens.backgroundColor = Color.black;
                    deck.TrackScene(current.Info);
                    ApplySceneRendering(current.Actor.PostProcessing, deck.AntiAliasing);
                    ApplyLevels();
                    current.Audio.EnableSound(!mute);
                    if (deck.AutoSkip && current.Actor.Opening) current.Actor.Skip();
                    editing = false;
                    viewNotice = float.NegativeInfinity;
                    current.View.Apply(lens);
                    if (remember)
                    {
                        PlayerPrefs.SetString("Last", current.Info.Key);
                        PlayerPrefs.SetString("Source", library.Root);
                    }
                }
                pending = null;
                automatic = false;
            }
            loadingFinished = Time.unscaledTime;
            if (problem != null) loadingOverlay = false;
            if (current == previous) yield break;

            // Cap loading and first render time so distinct opening cues do not fire together.
            int activation = Time.frameCount;
            float priorLimit = Time.maximumDeltaTime;
            try
            {
                Time.maximumDeltaTime = Time.fixedDeltaTime;
                do yield return null; while (Time.frameCount - activation < 2);
            }
            finally { Time.maximumDeltaTime = priorLimit; }
        }

        Vector2Int renderSize;
        float initialRenderScale;

        void ApplySceneRendering(bool sceneEffects, SceneAA mode)
        {
            var camera = lens.GetUniversalAdditionalCameraData();
            bool antiAliasing = mode != SceneAA.Off;
            // SMAA needs the post-processing pass even when the scene disables its volumes.
            camera.volumeLayerMask = sceneEffects ? ~0 : 0;
            camera.renderPostProcessing = sceneEffects || antiAliasing;
            camera.antialiasing = antiAliasing ? AntialiasingMode.SubpixelMorphologicalAntiAliasing : AntialiasingMode.None;
            var pipeline = UniversalRenderPipeline.asset;
            if (initialRenderScale == 0) initialRenderScale = pipeline.renderScale;
            renderSize = new Vector2Int(lens.pixelWidth, lens.pixelHeight);
            // A doubled target must fit both the GPU texture limit and an 8K pixel budget.
            bool doubleSize = mode == SceneAA.Enhanced && Mathf.Max(renderSize.x, renderSize.y) <= SystemInfo.maxTextureSize / 2 &&
                (long)renderSize.x * renderSize.y <= 3840 * 2160;
            pipeline.renderScale = doubleSize ? 2 : initialRenderScale;
        }

        void Update()
        {
            if (quitAfterLogin && !deck.LoginPending) { quitAfterLogin = false; Application.Quit(); return; }
            if (pending == null) deck.PollRefresh(library);
            deck.PollResources(library);
            if (tray != null) HandleTray(tray.Poll());
            if (intro != null && check == null)
            {
                if (Input.GetKeyDown(KeyCode.Escape)) intro.Skip = true;
                if (Input.GetKeyDown(KeyCode.M)) ToggleSound();
            }
            if (check == null) UpdateDesktop();
            if (current != null && deck.AntiAliasing == SceneAA.Enhanced &&
                (renderSize.x != lens.pixelWidth || renderSize.y != lens.pixelHeight))
                ApplySceneRendering(current.Actor.PostProcessing, deck.AntiAliasing);
#if AOZORA_SPINE_TESTS
            if (check == null || coverageProbe) deck.PollCoverage(desktop, wallpaperMode || coverageProbe);
#else
            if (check == null) deck.PollCoverage(desktop, wallpaperMode);
#endif
            if (remember && Time.unscaledTimeAsDouble >= nextSave) FlushPreferences();
            if (check == null) cursor?.Tick(!desktop.Active && Application.isFocused);
            // A live scene keeps ticking under resource management, but the panel owns input.
            if (pausedForAssets != HoldForAssets) ApplyPause();
            if (current == null || deck.GuidePage != 0 || pausedForAssets) return;
            current.View.Apply(lens);
            bool control = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
            if (skipPrompt)
            {
                if (!paused) shaderTime.Offset += Time.unscaledDeltaTime;
                return;
            }
            if (!paused) current.Actor.Tick(current.Pointer.Dragging);
            if (check != null || deck.Popup || deck.AssetOverlay) return;
            if (wallpaperMode)
            {
                bool blank = desktop.ReadDesktopPoint(out var point, out bool pressed);
                WallpaperPointer(blank, point, pressed);
                TickRotation(Time.unscaledDeltaTime);
                return;
            }
            if (LoadingTakesArrows)
            {
                if (Input.GetKeyDown(KeyCode.LeftArrow)) Step(-1);
                if (Input.GetKeyDown(KeyCode.RightArrow)) Step(1);
                return;
            }
            if (problem != null)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Return)) problem = null;
                return;
            }
            if (LoadingVisible || deck.Expanded) return;
            if (control && ReadViewShortcut()) return;
            HandlePointer();
            if (skipPrompt) return;
            if (Input.GetKeyDown(KeyCode.Tab)) ToggleControls();
            if (Input.GetKeyDown(KeyCode.LeftArrow)) Step(-1);
            if (Input.GetKeyDown(KeyCode.RightArrow)) Step(1);
            if (!control && Input.GetKeyDown(KeyCode.M)) ToggleSound();
        }

        void ToggleControls() => deck.Visible = !deck.Visible;

        void ApplyLevels()
        {
            current?.Audio.ApplyLevels(deck.Levels);
            if (buttons != null) buttons.Source.volume = deck.Levels.Interface;
        }

        void ToggleSound()
        {
            mute = !mute;
            current?.Audio.EnableSound(!mute);
            if (intro != null) intro.Muted = mute;
            if (buttons != null) buttons.Source.mute = mute;
            if (remember) PlayerPrefs.SetInt("Audio", mute ? 0 : 1);
        }

        void Replay()
        {
            current.Pointer.Reset();
            deck.RestartDock();
            current.Actor.Replay();
        }

        void UserTalk()
        {
            if (lastUserTalkFrame == Time.frameCount || problem != null || pending != null || skipPrompt ||
                current == null || !current.Actor.CanTalk(paused)) return;
            lastUserTalkFrame = Time.frameCount;
            Talk();
        }

        void Talk()
        {
            if (pending != null || skipPrompt || current.Actor.InteractionBlocked) return;
            if (current.Actor.Opening)
            {
                pan = resizing = false;
                current.Pointer.Reset();
                skipPrompt = true;
                promptStarted = Time.unscaledTime;
                ApplyPause();
                return;
            }
            current.Audio.ClearLine();
            current.Pointer.End(false);
            current.Actor.Talk();
        }

        void ResolveSkip(bool confirmed)
        {
            if (!skipPrompt) return;
            skipPrompt = false;
            if (confirmed)
            {
                current.Actor.Skip();
            }
            ApplyPause();
        }

        bool editing, resizing;
        float viewNotice = float.NegativeInfinity;

        bool ReadViewShortcut()
        {
            if (Input.GetKeyDown(KeyCode.E)) return HandleViewKey(KeyCode.E);
            if (Input.GetKeyDown(KeyCode.R)) return HandleViewKey(KeyCode.R);
            return Input.GetKeyDown(KeyCode.M) && HandleViewKey(KeyCode.M);
        }

        // Mirroring keeps the current gesture, including a release on this frame.
        bool HandleViewKey(KeyCode key) => ViewShortcut(key) && key != KeyCode.M;

        bool ViewShortcut(KeyCode key)
        {
            if (current == null || skipPrompt || problem != null || desktop.Active || deck.Popup || deck.Expanded ||
                pending != null || LoadingVisible) return false;
            var view = current.View;
            if (key == KeyCode.E)
            {
                CancelGesture();
                current.Pointer.Reset();
                editing = !editing;
                if (!editing) deck.RestartDock();
                viewNotice = Time.unscaledTime;
            }
            else if (key == KeyCode.R)
            {
                CancelGesture();
                view.Reset();
            }
            else if (key == KeyCode.M && editing)
                view.Set(view.Position, view.Scale, view.Angle, !view.Flipped);
            else return false;
            view.Apply(lens);
            return true;
        }

        void EditView(Vector2 point, bool free, bool leftDown, bool rightDown, bool left, bool right,
            float wheel, bool fine)
        {
            if (free && !pan && !resizing && (leftDown || rightDown))
            {
                pan = leftDown;
                resizing = !pan;
                lastPoint = point;
            }
            Vector2 delta = point - lastPoint;
            lastPoint = point;
            if (!free) wheel = 0;
            if (wheel != 0 || (pan && delta != Vector2.zero) || (resizing && delta.y != 0))
            {
                var view = current.View;
                float speed = fine ? .2f : 1;
                var move = pan ? delta * (2 * SceneView.HalfHeight(lens) * speed / lens.pixelHeight) : Vector2.zero;
                float scale = view.Scale + (resizing ? delta.y * .01f * speed : 0);
                view.Set(view.Position + move, scale, view.Angle + wheel * 10 * speed, view.Flipped);
                view.Apply(lens);
            }
            pan &= left;
            resizing &= right;
        }

        bool PointerFree(Vector2 point) => problem == null && pending == null &&
            (editing ? !Deck.OverEditPanel(point) : HideControls || !deck.Blocks(point));

        void HandlePointer()
        {
            var point = Input.mousePosition;
            bool free = PointerFree(point);
            if (editing)
            {
                EditView(point, free, Input.GetMouseButtonDown(0), Input.GetMouseButtonDown(1),
                    Input.GetMouseButton(0), Input.GetMouseButton(1), Input.mouseScrollDelta.y,
                    Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift));
                return;
            }
            HandlePress(point, free, Input.GetMouseButtonDown(0), Input.GetMouseButtonUp(0));
        }

        bool HandlePress(Vector3 point, bool free, bool down, bool up)
        {
            if (paused && !current.Actor.Opening) return false;
            var world = lens.ScreenToWorldPoint(new Vector3(point.x, point.y, -lens.transform.position.z));
            var pointer = current.Pointer;
            if (free && down && (current.Info.Scenario || !current.Actor.DialogueActive))
            {
                mouseDown = point;
                withinTapDistance = true;
                pointer.Begin(world);
            }
            if (withinTapDistance && (point - mouseDown).sqrMagnitude >= 49) withinTapDistance = false;
            bool tap = up && pointer.Release(free && withinTapDistance && (!wallpaperMode || !deck.SuppressDialog));
            if (up) withinTapDistance = false;
            if (tap) UserTalk();
            pointer.Move(world);
            return tap;
        }

        void FlushPreferences()
        {
            if (!remember) return;
            deck.SnapshotTime();
            if (deck.Expanded) deck.SaveBrowser();
            PlayerPrefs.Save();
            nextSave = Time.unscaledTimeAsDouble + 60;
        }

        bool quitAfterLogin;

        bool FinishLogin()
        {
            if (quitAfterLogin) { quitAfterLogin = false; return true; }
            quitAfterLogin = deck.LoginPending;
            return !quitAfterLogin;
        }

        void OnApplicationQuit() => FlushPreferences();

        void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                deck?.StopGuideDrag();
                deck?.StopSelectorDrag();
                deck?.Music?.CancelDrag();
                deck?.StopSettingsInput();
                deck?.CoverPointer(desktop, default, valid: false, pressed: false);
                wallArmed = wallHeld = false;
                CancelGesture();
                cursor?.Tick(false);
                feedback?.Clear();
                FlushPreferences();
            }
        }

        void CancelGesture()
        {
            pan = resizing = false;
            current?.Pointer?.End(false);
        }

        void Step(int delta)
        {
            var all = library.Scenes;
            if (all.Count == 0) return;
            var from = wanted ?? pending?.Info ?? current.Info;
            int index = 0;
            while (index < all.Count && all[index].Key != from.Key) index++;
            if (index == all.Count && delta > 0) index = -1;
            var next = all[(index + delta + all.Count) % all.Count];
            if (pending != null || next.Key != current.Info.Key) Request(next);
        }

        void Pause()
        {
            current.Pointer.End(false);
            paused = !paused;
            if (!paused && current.Actor.Opening) deck.RestartDock();
            ApplyPause();
        }

        void ApplyPause()
        {
            // The notice holds the director while particles keep running. Manual pause holds both.
            pausedForAssets = HoldForAssets;
            bool freezeAll = paused || deck.GuidePage != 0 || (pausedForAssets && intro == null);
            if (!paused || skipPrompt || deck.GuidePage != 0 || deck.AssetOverlay)
                current?.Audio.CancelAudition();
            current?.Actor.SetPlaybackClocks(freezeAll, skipPrompt);
            bool stopped = freezeAll || skipPrompt;
            Time.timeScale = stopped ? 0 : 1;
            AudioListener.pause = stopped;
        }

        void OnGUI()
        {
            if (deck == null) return;
            if (intro != null) { intro.Draw(deck); return; }
            if (check == null && !desktop.Active && Application.isFocused) feedback?.ReadPointer(Event.current);
#if AOZORA_SPINE_TESTS
            if (maskSample.HasValue)
                deck.DrawLoading(testStatus, .62f, maskSample.Value, testOpacity, 1.25f);
            else if (feedbackBackdrop.HasValue)
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture, ScaleMode.StretchToFill,
                    false, 0, feedbackBackdrop.Value, 0, 0);
            else
#endif
#if !LUMA_PORTABLE
            if (testClick != null || testHover.HasValue) DrawPanelTest();
            else
#endif
            DrawInterface();
            if (!wallpaperMode || deck.WallpaperFx) feedback?.Draw();
        }

        void DrawInterface()
        {
            if (deck.GuidePage != 0)
            {
                if (deck.DrawGuide(guideSelection?.library ?? library))
                {
                    ApplyPause();
                    if (current == null)
                    {
                        if (remember)
                        {
                            PlayerPrefs.SetInt(GuideKey, 1);
                            PlayerPrefs.Save();
                        }
                        if (guideSelection is { } selected)
                        {
                            guideSelection = null;
                            LoadSelection(selected.library, selected.scene);
                        }
                        else LoadInitialScene();
                    }
                }
                return;
            }
            if (deck.ResourcesOpen && pending == null)
            {
                HandleAssets(deck.DrawResources());
                return;
            }
            if (deck.AssetOverlay && pending == null)
            {
                HandleAssets(deck.DrawAssets(library, current != null));
                return;
            }
            if (pending != null) deck.PreparePlayerText(pending.Info);
            if (!wallpaperMode && (deck.MenuVisible || deck.Expanded)) DrawBackdrop();
            if (LoadingVisible && !desktop.Active)
            {
                float now = Time.unscaledTime;
                float elapsed = (pending == null ? loadingFinished : now) - loadingStarted;
                float inCover = Mathf.SmoothStep(0, 1, elapsed / .15f);
                float outCover = pending != null ? 1 : Mathf.SmoothStep(1, 0, (now - loadingFinished) / .1f);
                var stage = pending ?? current;
                deck.DrawLoading(stage.Status, stage.Progress, inCover * outCover,
                    Mathf.SmoothStep(0, 1, elapsed / .25f) * outCover, now - loadingStarted, stage.Checked, stage.Total);
                return;
            }
            if (pending != null) return;
            if (current != null && !deck.Expanded && !deck.MenuVisible && !skipPrompt && !string.IsNullOrEmpty(current.Audio.Caption))
                deck.DrawCaption(current.Audio,editing,wallpaperMode || HideControls);
            if (wallpaperMode)
            {
                deck.DrawCoverInfo(desktop);
                return;
            }
            if (current?.Unverified == true && !deck.Expanded && !deck.Popup && !skipPrompt)
                deck.DrawAssetWarning();
            if (current != null && !deck.Expanded && !deck.Popup && problem == null && pending == null)
                deck.DrawViewOverlay(lens, current.Pointer, editing, Time.unscaledTime - viewNotice);
            if (skipPrompt)
            {
                if (current == null) return;
                var answer = deck.SkipNotice(Time.unscaledTime - promptStarted,paused);
                if (answer.HasValue) ResolveSkip(answer.Value);
                return;
            }
            if (HideControls)
            {
                if (editing && current != null)
                {
                    var viewKey = deck.DrawEditPanel(current.View);
                    if (viewKey != KeyCode.None) ViewShortcut(viewKey);
                }
                return;
            }
            var audio = current?.Audio;
            var antiAliasing = deck.AntiAliasing;
            var choice = deck.Draw(library, current, paused, mute, problem, Request);
            if (current != null && antiAliasing != deck.AntiAliasing)
                ApplySceneRendering(current.Actor.PostProcessing, deck.AntiAliasing);
            if (deck.AssetOverlay) { CancelGesture(); ApplyPause(); return; }
            switch (choice)
            {
                case Deck.Action.Next: Step(1); break;
                case Deck.Action.Back: Step(-1); break;
                case Deck.Action.Talk: UserTalk(); break;
                case Deck.Action.Replay: Replay(); break;
                case Deck.Action.Pause: Pause(); break;
                case Deck.Action.Mute: ToggleSound(); break;
                case Deck.Action.Voice:
                case Deck.Action.Language:
                case Deck.Action.Subtitles:
                    try
                    {
                        var voice = choice == Deck.Action.Voice ? audio.NextVoice : audio.Voice;
                        var language = choice == Deck.Action.Language ? audio.NextLanguage : audio.Language;
                        audio.SetDialog(voice, language, choice == Deck.Action.Subtitles ? !audio.Subtitles : audio.Subtitles);
                    }
                    catch (Exception ex) { Fail(ex); }
                    break;
                case Deck.Action.Reset: CancelGesture(); current.View.Reset(); current.View.Apply(lens); break;
                case Deck.Action.EditView: ViewShortcut(KeyCode.E); break;
                case Deck.Action.Maximize: desktop.ToggleMaximize(); break;
                case Deck.Action.Desktop: EnterWallpaper(DesktopHost.Displays()); break;
                case Deck.Action.Assets: ShowAssets(); break;
                case Deck.Action.Guide:
                    CancelGesture();
                    deck.BeginGuide();
                    ApplyPause();
                    break;
                case Deck.Action.CloseError: problem = null; break;
            }
        }

        void OnDestroy()
        {
            if (initialRenderScale > 0 && UniversalRenderPipeline.asset) UniversalRenderPipeline.asset.renderScale = initialRenderScale;
            RenderPipelineManager.beginCameraRendering -= ApplySceneTime;
            deck?.CancelRefresh();
            deck?.StopResources();
            deck?.CloseAssets();
            deck?.Music?.Close();
            deck?.CloseManagement();
            Application.wantsToQuit -= FinishLogin;
            intro?.Dispose();
            tray?.Dispose();
            if (vignette) Destroy(vignette);
            deck?.TrackScene(null);
            deck?.ReleaseSelector();
            deck?.Art?.Dispose();
            cursor?.Dispose();
            feedback?.Dispose();
            buttons?.Dispose();
            desktop.Dispose();
            pending?.Retire(current);
            current?.Dispose();
        }
    }
}
