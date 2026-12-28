// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LumaDeck
{
    internal sealed class Thumbnails : IDisposable
    {
        readonly Library library;
        Library snapshot;
        int revision;
        readonly HashSet<BundleMount> mounts = new();
        readonly HashSet<string> indexed = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, (BundleMount pack, string name)> assets = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<(SceneInfo, bool), Texture2D> cache = new();
        readonly List<Texture2D> pngs = new();
        bool icons, portraits, disposed;

        internal Thumbnails(Library library) => this.library = library;

        internal Texture2D Get(SceneInfo scene) => Read(scene, false);
        internal Texture2D GetIcon(SceneInfo scene) => Read(scene, true);

        Texture2D Read(SceneInfo scene, bool icon)
        {
            if (disposed || scene == null || (icon && scene.Scenario)) return null;
            var key = (scene, icon);
            Texture2D result = null;
            try
            {
                if (snapshot == null || revision != library.Revision)
                {
                    Reset();
                    revision = library.Revision;
                    snapshot = library.Snapshot();
                }
                if (cache.TryGetValue(key, out var cached)) return cached;
                if (snapshot.Find(scene.Key) != scene) return null;
                if (scene.Scenario || (icon ? scene.TexturePath == null : scene.PortraitPaths.Count == 0))
                    result = ReadPng(snapshot.ThumbnailFile(scene));
                else
                {
                    if (icon && !icons) { icons = true; Index(false); }
                    if (!icon && !portraits) { portraits = true; Index(true); }
                    if (icon) result = Find(scene.TexturePath);
                    else foreach (string candidate in scene.PortraitPaths)
                    {
                        result = Find(candidate);
                        if (result) break;
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or UnityException)
            {
                Debug.LogWarning("缩略图不可用 " + scene.Key);
            }
            cache[key] = result;
            return result;
        }

        void Index(bool portrait)
        {
            var buffer = new byte[128 * 1024];
            foreach (string path in snapshot.ThumbnailBundles(portrait))
            {
                if (!indexed.Add(path)) continue;
                try
                {
                    var identity = snapshot.ArtworkIdentity(path);
                    using var locked = BundleMount.Verify(path, identity, buffer, default);
                    var pack = BundleMount.Acquire(path, identity, asynchronous: false);
                    string[] names;
                    try { names = pack.Bundle.GetAllAssetNames(); }
                    catch { pack.Release(artwork: true); throw; }
                    if (!mounts.Add(pack))
                    {
                        pack.Release(artwork: true);
                        continue;
                    }
                    foreach (string name in names)
                        if (!assets.TryAdd(name, (pack, name))) assets[name] = default;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or UnityException)
                {
                    Debug.LogWarning("无法读取缩略图包 " + Path.GetFileName(path));
                }
            }
        }

        Texture2D Find(string path)
        {
            if (path == null || !assets.TryGetValue(path, out var entry) || entry.pack == null) return null;
            return entry.pack.LoadTexture(entry.name);
        }

        Texture2D ReadPng(string path)
        {
            if (path == null) return null;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            bool loaded = false;
            try
            {
                if (!texture.LoadImage(File.ReadAllBytes(path), true)) return null;
                texture.wrapMode = TextureWrapMode.Clamp;
                pngs.Add(texture);
                loaded = true;
                return texture;
            }
            finally { if (!loaded) Object.Destroy(texture); }
        }

        void Reset()
        {
            foreach (var pack in mounts) pack.Release(artwork: true);
            foreach (var texture in pngs) if (texture) Object.Destroy(texture);
            mounts.Clear();
            indexed.Clear();
            pngs.Clear();
            assets.Clear();
            cache.Clear();
            icons = portraits = false;
            snapshot = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Reset();
        }
    }
}
