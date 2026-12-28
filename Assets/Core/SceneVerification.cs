// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;

namespace LumaDeck
{
    public sealed partial class Library
    {
        internal IEnumerable<ObjectRef> SceneAssets(SceneInfo scene) => SceneAssets(scene, true);

        internal IEnumerable<ObjectRef> SceneAssets(SceneInfo scene, bool includeMusic)
        {
            var owner = scene.Owner;
            var data = SceneDocument(scene);
            foreach (string id in Packages(data)) yield return owner.Asset(id, "bundle");
            if (ThumbnailAsset(scene, data) is ObjectRef thumbnail) yield return thumbnail;
            if (includeMusic && data["music"] != null && data["music"].Type != JTokenType.Null)
            {
                long id = Number(data["music"], "music");
                if (!owner.Music.TryGetValue(id, out var track)) throw new InvalidDataException("未登记曲目 " + id);
                yield return track.Audio;
            }
            foreach (var set in Catalog.VoiceSets)
            {
                var voices = ReadSceneFile(scene, "voices/" + set + ".json");
                if (voices == null) continue;
                if (voices["clips"] is not JArray clips) throw new InvalidDataException("配音表无效 " + set);
                foreach (var clip in clips)
                    if (clip["asset"]?.Type != JTokenType.Null)
                        yield return owner.Asset(Text(clip["asset"], set), "audio");
            }
        }

        public string VerifyScene(SceneInfo scene, CancellationToken cancel, Action<int, int> progress = null, bool verifyShared = false)
            => VerifyFiles(scene, cancel, progress, false);

        // During playback Stage already holds all bundle streams and checks their digests.
        public string VerifyForPlayback(SceneInfo scene, CancellationToken cancel, Action<int, int> progress = null)
            => VerifyFiles(scene, cancel, progress, true);

        string VerifyFiles(SceneInfo scene, CancellationToken cancel, Action<int, int> progress, bool mounted)
        {
            if (scene == null) throw new ArgumentNullException(nameof(scene));
            cancel.ThrowIfCancellationRequested();
            Local(Root);
            try
            {
                var files = SceneAssets(scene).Where(a => !mounted || a.Kind != "bundle")
                    .GroupBy(a => a.Relative).Select(g => g.First()).ToArray();
                ValidateDialog(scene);
                progress?.Invoke(0, files.Length);
                for (int i = 0; i < files.Length; i++)
                {
                    files[i].Resolve(Root, true, cancel);
                    progress?.Invoke(i + 1, files.Length);
                }
                return scene.Owner.IndexHash + "/" + scene.Key;
            }
            catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                throw new InvalidDataException(scene.Key + " " + e.Message, e);
            }
        }

        public void VerifyAll(CancellationToken cancel, Action<int, int> progress = null,
            Action<LibraryCheck.Progress> report = null)
        {
            cancel.ThrowIfCancellationRequested();
            Local(Root);
            var owner = catalog;
            var uses = new Dictionary<string, string>(StringComparer.Ordinal);
            int scenes = 0;
            foreach (var scene in owner.Scenes)
            {
                cancel.ThrowIfCancellationRequested();
                report?.Invoke(new LibraryCheck.Progress(scene.Key, scenes++, owner.Scenes.Count));
                try
                {
                    foreach (var obj in SceneAssets(scene)) uses.TryAdd(obj.Relative, scene.Key);
                    ValidateDialog(scene);
                }
                catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    throw new InvalidDataException(scene.Key + " " + e.Message, e);
                }
            }
            foreach (var track in owner.Music.Values) uses.TryAdd(track.Audio.Relative, "music/" + track.Id);
            foreach (string group in new[] { "covers", "portraits", "schools" })
                foreach (var id in References(owner.Artwork, group))
                    uses.TryAdd(owner.Asset(id, "bundle").Relative, "artwork/" + group);
            var all = owner.Objects.Values.GroupBy(a => a.Relative).Select(g => g.First()).ToArray();
            long bytes = 0, totalBytes = report == null ? 0 : all.Sum(obj => obj.Bytes);
            progress?.Invoke(0, all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                var obj = all[i];
                Action<int> read = null;
                if (report != null)
                {
                    var status = new LibraryCheck.Progress(obj.Relative, i, all.Length, bytes, totalBytes, ReadPhase.Files);
                    report(status);
                    read = status.Read;
                }
                try { obj.Resolve(Root, true, cancel, read); }
                catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
                {
                    uses.TryGetValue(obj.Relative, out string origin);
                    throw new InvalidDataException((origin ?? obj.Id) + " " + e.Message, e);
                }
                bytes += obj.Bytes;
                progress?.Invoke(i + 1, all.Length);
            }
        }
    }
}
