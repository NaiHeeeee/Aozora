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
using System.Threading.Tasks;

namespace LumaDeck
{
    public sealed partial class Library
    {
        public (string title, string author) MusicInfo(MusicTrack track) => (track.Title, track.Author);

        public MusicTrack MusicById(long id) =>
            catalog.Music.TryGetValue(id, out var track) && Available(track) ? track : null;

        public IReadOnlyList<MusicTrack> Playlist()
        {
            var files = new HashSet<string>(StringComparer.Ordinal);
            return catalog.Music.Values.OrderBy(track => track.Id)
                .Where(track => Available(track) && files.Add(track.Audio.Sha)).ToList().AsReadOnly();
        }

        // Only catalog music paths may reach this decoder. The caller keeps the same read lock
        // through verification and decoding, including while cancellation is still pending.
        public FileStream OpenAudio(string path, CancellationToken cancel, out Task<bool> verified)
        {
            cancel.ThrowIfCancellationRequested();
            var asset = catalog.Music.Values.FirstOrDefault(t => t.File == path)?.Audio;
            NativeFiles.Require(asset != null && asset.Resolve(NativeFiles.Local(Root)) == path, "未知的音频对象。");
            var file = File.OpenRead(path);
            try
            {
                NativeFiles.Require(file.Length == asset.Bytes && file.Length > 27 && file.ReadByte() == 'O'
                    && file.ReadByte() == 'g' && file.ReadByte() == 'g' && file.ReadByte() == 'S', "无效的音频文件。");
                file.Position = 0;
                verified = Task.Run(() => NativeFiles.Hash(file, cancel) == asset.Sha, cancel);
                return file;
            }
            catch
            {
                file.Dispose();
                throw;
            }
        }

        static bool Available(MusicTrack track)
        {
            var file = new FileInfo(track.File);
            return file.Exists && (file.Attributes & FileAttributes.ReparsePoint) == 0 && file.Length == track.Audio.Bytes;
        }
    }
}
