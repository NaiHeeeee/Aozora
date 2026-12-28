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
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Object = UnityEngine.Object;
#if AOZORA_SPINE_TESTS
using StageActor = LumaDeck.Performance;
using StagePointer = LumaDeck.Pointer;
#else
using StageActor = LumaDeck.ISceneActor;
using StagePointer = LumaDeck.IScenePointer;
#endif

namespace LumaDeck
{
    // Unity identifies a mounted file by its internal CAB, not its content-addressed path.
    // All mount and release operations run on the Unity thread.
    internal sealed class BundleMount
    {
        static readonly Dictionary<string, BundleMount> active = new(StringComparer.OrdinalIgnoreCase);
        readonly string id, digest;
        int readers = 1;
        AssetBundle bundle;
        public AssetBundleCreateRequest Pending { get; private set; }
        public bool Loaded => Pending == null && bundle;
        HashSet<Texture2D> textures;

        BundleMount(string id, string digest)
        {
            this.id = id;
            this.digest = digest;
        }

        // Open once and deny writes/deletes through the entire Unity mount, including cache hits.
        public static FileStream Verify(string path, (string unityId, string sha256) identity,
            byte[] buffer, CancellationToken token)
        {
            var file = File.OpenRead(path);
            try
            {
                var digest = ContentHash.Compute(file, buffer, token);
                if (file.Length == 0 || !string.Equals(BitConverter.ToString(digest).Replace("-", ""),
                    identity.sha256, StringComparison.OrdinalIgnoreCase))
                    throw new FileLoadException("资源包校验失败 " + identity.unityId, identity.unityId);
                return file;
            }
            catch
            {
                file.Dispose();
                throw;
            }
        }

        public static BundleMount Acquire(string path, (string unityId, string sha256) identity, bool asynchronous)
        {
            var (id, digest) = identity;
            if (active.TryGetValue(id, out var held))
            {
                if (held.digest != digest)
                    throw new InvalidDataException("已加载的资源包内容不同，请恢复文件或重启后再试 " + id);
                if (!asynchronous && held.Pending != null && !held.Pending.isDone)
                    throw new FileLoadException("正在加载资源包 " + id, id);
                held.readers++;
                return held;
            }
            foreach (var item in active.Values)
                if (item.digest == digest) throw new InvalidDataException("资源包标识冲突 " + id);

            var mount = new BundleMount(id, digest);
            if (asynchronous) mount.Pending = AssetBundle.LoadFromFileAsync(path);
            else mount.bundle = AssetBundle.LoadFromFile(path);
            if (mount.Pending == null && !mount.bundle)
                throw new FileLoadException("无法读取资源包 " + id, id);
            active.Add(id, mount);
            return mount;
        }

        public AssetBundle Bundle
        {
            get
            {
                if (Pending != null)
                {
                    bundle = Pending.assetBundle;
                    Pending = null;
                }
                if (!bundle) throw new FileLoadException("无法读取资源包 " + id, id);
                return bundle;
            }
        }

        public Texture2D LoadTexture(string name)
        {
            var texture = Bundle.LoadAsset<Texture2D>(name);
            if (texture) (textures ??= new()).Add(texture);
            return texture;
        }

        public void Release(bool artwork = false)
        {
            if (--readers != 0) return;
            active.Remove(id);
            if (Pending != null) bundle = Pending.assetBundle;
            if (bundle) bundle.Unload(!artwork);
            // Textures referenced by the current IMGUI pass must survive to frame end.
            if (artwork && textures != null)
                foreach (var texture in textures) if (texture) Object.Destroy(texture);
        }
    }

    internal sealed class Stage : IDisposable
    {
        readonly List<BundleMount> acquired = new();
        string[] paths;
        BundleFiles files;
        Dictionary<string, FileStream> lockedVoices;
        AsyncOperation loading;
        Library owner;
        bool retired;
        readonly GameObject root = new GameObject("Stage");
        public readonly SceneInfo Info;
        public StageActor Actor { get; private set; }
        public Transform Placement => root.transform;
        public StagePointer Pointer { get; private set; }
        internal SceneView View { get; private set; }
        public LocalAudio Audio { get; private set; }
        public float Progress { get; private set; }
        internal string Status { get; private set; } = "Prepare";
#if !LUMA_PORTABLE
        internal Action BeforePrefabForCheck;
#endif
        internal bool Unverified => string.IsNullOrEmpty(manifest);
        int revision;
        string manifest;
        internal bool Revalidated { get; private set; }
        internal bool NeedsCheck(Library library) => Unverified || owner != library || revision != library.Revision;
        internal int Checked { get; private set; }
        internal int Total { get; private set; }
        bool remember;
        public enum Option { Tap, Drag, Grading, Aberration }

        public bool Enabled(Option option) => option switch
        {
            Option.Tap => Pointer.TapsEnabled,
            Option.Drag => Pointer.DragsEnabled,
            Option.Grading => Actor.Grading && Actor.Grading.active,
            Option.Aberration => Actor.Aberration && Actor.Aberration.active,
            _ => throw new ArgumentOutOfRangeException(nameof(option))
        };

        public void Toggle(Option option)
        {
            bool active = !Enabled(option);
            switch (option)
            {
                case Option.Tap:
                    Pointer.TapsEnabled = active;
                    break;
                case Option.Drag:
                    Pointer.End(false);
                    Pointer.DragsEnabled = active;
                    break;
                case Option.Grading:
                    if (!Actor.Grading) return;
                    Actor.Grading.active = active;
                    break;
                case Option.Aberration:
                    if (!Actor.Aberration) return;
                    Actor.Aberration.active = active;
                    break;
            }
            if (remember) PlayerPrefs.SetInt(Info.Key + "/" + option, active ? 1 : 0);
        }

        public Stage(SceneInfo info)
        {
            Info = info;
            root.SetActive(false);
        }

        sealed class BundleFiles : IDisposable
        {
            readonly Dictionary<string, FileStream> handles = new(StringComparer.OrdinalIgnoreCase);
            readonly CancellationTokenSource stop = new();
            Task<string> task;
            public Dictionary<string, FileStream> Voices = new(StringComparer.Ordinal);
            public string[] Paths;
            public int SharedCount;
            public (string unityId, string sha256)[] Identities;

            public Task<string> Read(Library library, SceneInfo scene, Action<int, int> progress)
            {
                var token = stop.Token;
                return task = Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();
                    Paths = library.Bundles(scene, out SharedCount);
                    if (Paths.Length == 0) throw new InvalidDataException("缺少场景资源包 " + scene.Key);
                    Identities = new (string, string)[Paths.Length];
                    var buffer = new byte[128 * 1024];
                    for (int i = 0; i < Paths.Length; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        string path = Paths[i];
                        var identity = Identities[i] = library.BundleIdentity(scene, path);
                        if (!handles.ContainsKey(path))
                            handles.Add(path, BundleMount.Verify(path, identity, buffer, token));
                    }
                    // Pin each voice before the existing playback verification hashes it. A cue
                    // must not reopen unverified bytes or wait for a new hash on its firing frame.
                    try
                    {
                        foreach (VoiceSource language in Enum.GetValues(typeof(VoiceSource)))
                        foreach (string path in library.Voices(scene, language))
                        {
                            token.ThrowIfCancellationRequested();
                            if (Voices.ContainsKey(path)) continue;
                            var file = File.OpenRead(path);
                            Voices.Add(path, file);
                            if (file.Length > 27 && file.ReadByte() == 'O' && file.ReadByte() == 'g'
                                && file.ReadByte() == 'g' && file.ReadByte() == 'S') continue;
                            file.Dispose();
                            Voices.Remove(path);
                        }
                    }
                    catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
                    {
                        throw new InvalidDataException(scene.Key + " " + error.Message, error);
                    }
                    return library.VerifyForPlayback(scene, token, progress);
                }, token);
            }

            public void Dispose()
            {
                stop.Cancel();
                // Viewer may be destroyed while verification is on a worker. The worker
                // must finish using the streams before the last file lock is released.
                if (task != null && !task.IsCompleted)
                    task.ContinueWith(Close, TaskScheduler.Default);
                else Close(task);
            }

            void Close(Task finished)
            {
                _ = finished?.Exception;
                foreach (var file in handles.Values) file.Dispose();
                if (Voices != null) foreach (var file in Voices.Values) file.Dispose();
                stop.Dispose();
            }
        }

        public IEnumerator Prepare(Library library, Func<bool> cancelled, bool save, bool requireVerified, Stage previous)
        {
            if (retired || owner != null) throw new InvalidOperationException();
            owner = library;
            revision = library.Revision;
            bool Interrupted()
            {
                if (retired || cancelled()) return true;
                if (owner.Revision != revision) throw new InvalidDataException("资源库已刷新 " + Info.Key);
                return false;
            }

            bool ready = false;
            try
            {
                if (!ScenePlayback.Available) throw new InvalidOperationException("No scene player is installed.");
                var snapshot = library.Snapshot();
                if (Interrupted()) yield break;
                if (snapshot.Find(Info.Key) != Info) throw new InvalidDataException("场景已更新 " + Info.Key);
                Status = "Verify";
                int done = 0, count = 0;
                files = new BundleFiles();
                // Native scenes always require a complete revision, including on first use.
                var verify = files.Read(snapshot, Info, (n, total) =>
                {
                    Volatile.Write(ref count, total);
                    Volatile.Write(ref done, n);
                });
                while (!verify.IsCompleted)
                {
                    if (Interrupted()) yield break;
                    Checked = Volatile.Read(ref done);
                    Total = Volatile.Read(ref count);
                    if (Total > 0) Progress = .2f * Checked / Total;
                    yield return null;
                }
                if (Interrupted()) yield break;
                manifest = verify.GetAwaiter().GetResult();
                if (Unverified) throw new InvalidDataException("场景校验失败 " + Info.Key);
                Checked = done;
                Total = count;

                paths = files.Paths;
                string item = Info.Scenario ? "Story" : "Home";
                AssetBundle main = null;
                for (int i = 0; i < paths.Length; i++)
                {
                    var mount = BundleMount.Acquire(paths[i], files.Identities[i], asynchronous: true);
                    acquired.Add(mount);
                    if (mount.Pending != null)
                    {
                        string group = i == paths.Length - 1 ? "Scene" :
                            i < files.SharedCount ? "Shared" : "Assets";
                        Status = $"{item}{group}";
                        loading = mount.Pending;
                        yield return loading;
                        loading = null;
                    }
                    if (Interrupted()) yield break;
                    main = mount.Bundle;
                    Progress = .2f + .8f * (i + 1f) / (paths.Length + 1);
                }

                if (previous != null && previous.owner == owner && previous.Info == Info &&
                    previous.manifest == manifest && previous.OwnsBundles(paths) && previous.acquired.SequenceEqual(acquired))
                {
                    previous.revision = revision;
                    Revalidated = true;
                    yield break;
                }
#if !LUMA_PORTABLE
                BeforePrefabForCheck?.Invoke();
#endif
                if (Interrupted()) yield break;
                string asset = Array.Find(main.GetAllAssetNames(), path =>
                    string.Equals(Path.GetFileNameWithoutExtension(path), Info.Prefab, StringComparison.OrdinalIgnoreCase)
                    && path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase));
                if (asset == null) throw new InvalidDataException("找不到场景 " + Info.Prefab);
                Status = "Create" + item;
                var load = main.LoadAssetAsync<GameObject>(asset);
                loading = load;
                yield return load;
                loading = null;
                if (Interrupted()) yield break;
                if (!load.asset) throw new InvalidDataException("无法实例化 " + Info.Prefab);
                Audio = root.AddComponent<LocalAudio>();
                Audio.LockedVoices = lockedVoices = files.Voices;
                files.Voices = null;
                var music = Audio.PrepareMusic(library, Info, save);
                while (!Interrupted() && music.MoveNext()) yield return music.Current;
                if (Interrupted()) yield break;
                View = new SceneView(Info.Key, save, Placement);
                var instance = Object.Instantiate((GameObject)load.asset, Placement, false);
                instance.SetActive(true);
                Actor = (StageActor)ScenePlayback.Create(instance);
                root.SetActive(true);
                Actor.Start();
                Pointer = (StagePointer)Actor.CreatePointer();
                Audio.Bind(Actor, save);
                Pointer.DragStarted += () => Audio.ClearLine(keepPlaying: true);
                if (save)
                {
                    foreach (Option option in Enum.GetValues(typeof(Option)))
                    {
                        int value = PlayerPrefs.GetInt(Info.Key + "/" + option, -1);
                        if ((value == 0 || value == 1) && Enabled(option) != (value == 1)) Toggle(option);
                    }
                    remember = true;
                }
                Status = Info.Scenario ? "StoryReady" : "HomeReady";
                Progress = 1;
                ready = true;
            }
            finally
            {
                if (ready) CloseFiles();
                else Retire(null);
            }
        }

        void CloseFiles()
        {
            files?.Dispose();
            files = null;
        }

        public void Retire(Stage keep)
        {
            if (retired) return;
            retired = true;
            try
            {
                if (root)
                {
                    // A cancelled candidate may never have received OnEnable or OnDisable.
                    if (!root.activeSelf && Audio) Audio.DiscardMusic();
                    root.SetActive(false);
                    Object.Destroy(root);
                }
            }
            finally
            {
                if (lockedVoices != null) foreach (var file in lockedVoices.Values) file.Dispose();
                // A destroyed viewer may never resume the iterator. Neither Unity request
                // can be cancelled; retain the locks and dependencies until it completes.
                if (loading != null && !loading.isDone) loading.completed += _ => ReleaseBundles();
                else ReleaseBundles();
            }
        }

        void ReleaseBundles()
        {
            for (int i = acquired.Count - 1; i >= 0; i--) acquired[i].Release();
            acquired.Clear();
            CloseFiles();
        }

        internal bool OwnsBundles(string[] requested)
        {
            if (retired || paths == null || requested == null || requested.Length != acquired.Count || requested.Length != paths.Length)
                return false;
            for (int i = 0; i < paths.Length; i++)
                if (paths[i] != requested[i] || !acquired[i].Loaded) return false;
            return true;
        }

        public void Dispose() => Retire(null);
    }
}
