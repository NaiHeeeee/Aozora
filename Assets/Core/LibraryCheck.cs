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
    public enum LibraryIssue { None, EntryOrIndex, Contents, Object, Access, Changed }
    public enum ReadPhase { Scenes, Files, Feed, Signature, Inventory, Catalog, Compare, LocalFiles, Cache, Transfer, Merge, Publish }

    public sealed class LibraryCheck
    {
        public sealed class Progress
        {
            public readonly ReadPhase Phase;
            public readonly string Current;
            public readonly int Done, Total;
            public readonly long TotalBytes;
            public long Bytes => Interlocked.Read(ref bytes);
            long bytes;
            public int Retry => retry;
            public bool Resuming => resuming;
            volatile int retry;
            volatile bool resuming;

            internal void NetworkState(int attempt, bool resume)
            {
                resuming = resume;
                retry = attempt;
            }

            internal Progress(string current, int done, int total, long start = 0, long length = 0, ReadPhase phase = ReadPhase.Scenes)
            {
                Phase = phase;
                Current = current;
                Done = done;
                Total = total;
                bytes = start;
                TotalBytes = length;
            }

            internal void Read(int count) => Interlocked.Add(ref bytes, count);
            internal void SetBytes(long count) => Interlocked.Exchange(ref bytes, count);
        }

        public LibraryIssue Issue { get; private set; }
        public bool Passed => Issue == LibraryIssue.None;
        public string Revision { get; private set; }
        public int SceneCount { get; private set; }
        public int ObjectCount { get; private set; }
        public string Detail { get; private set; }

        private LibraryCheck() { }

        // Open a fresh catalog on the worker. The player's snapshot may belong to an earlier revision.
        public static LibraryCheck Run(string root, CancellationToken cancel, Action<int, int> progress = null,
            Action<Progress> report = null)
        {
            cancel.ThrowIfCancellationRequested();
            var result = new LibraryCheck();
            var phase = LibraryIssue.EntryOrIndex;
            IEnumerable<ObjectRef> objects = null;
            try
            {
                Require(!string.IsNullOrWhiteSpace(root) && Path.IsPathFullyQualified(root), "请选择本地资源库的绝对路径。");
                var library = Library.Open(root);
                result.Revision = library.RevisionId;
                result.SceneCount = library.Scenes.Count;
                cancel.ThrowIfCancellationRequested();

                phase = LibraryIssue.Contents;
                objects = library.Current.Objects.Values;
                library.VerifyAll(cancel, (done, total) =>
                {
                    result.ObjectCount = total;
                    phase = LibraryIssue.None; // A callback failure is not a damaged library.
                    progress?.Invoke(done, total);
                    cancel.ThrowIfCancellationRequested();
                    phase = LibraryIssue.Object;
                }, report);

                phase = LibraryIssue.Changed;
                var entry = Json(Under(Local(library.Root), "library.json"));
                Require(JToken.DeepEquals(entry, new JObject
                {
                    ["format"] = Format, ["revision"] = result.Revision,
                    ["indexSha256"] = library.Current.IndexHash
                }), "校验期间 library.json 已更改，请重新校验。");
                cancel.ThrowIfCancellationRequested();
            }
            catch (Exception error) when (phase != LibraryIssue.None && error is InvalidDataException or IOException
                or UnauthorizedAccessException or ArgumentException or FormatException or OverflowException
                or InvalidCastException or InvalidOperationException or NotSupportedException)
            {
                cancel.ThrowIfCancellationRequested();
                var cause = error.GetBaseException();
                if (cause is UnauthorizedAccessException || cause is IOException and not (FileNotFoundException or DirectoryNotFoundException))
                    phase = LibraryIssue.Access;
                // Dialogue validation resolves voice files before the object pass begins.
                else if (phase == LibraryIssue.Contents && objects != null &&
                    objects.Any(obj => error.Message.EndsWith(obj.Relative, StringComparison.Ordinal)))
                    phase = LibraryIssue.Object;
                result.Issue = phase;
                result.Detail = error.Message;
            }
            return result;
        }
    }
}
