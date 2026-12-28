// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;
using System.Linq;
using LumaDeck;
using Newtonsoft.Json.Linq;
using static NativeFixture;

internal static class PlaylistTests
{
    static void Fixture()
    {
        using var f = new NativeFixture();
        var home = f.Scene("home");
        f.Scene("scenario");
        f.Publish();
        var library = Library.Open(f.Root);
        Check(library.Playlist().Count == 0 && library.MusicById(9) == null, "Empty music table");

        string file = f.Asset("song3", "audio", "A");
        f.Asset("song9", "audio", "A");
        string second = f.Asset("songb", "audio", "B");
        home["music"] = "9";
        f.Music.Add(JObject.Parse("{'id':'7100000091','asset':'songb','title':'B','gain':1,'loopStart':0,'loopEnd':0}"));
        f.Music.Add(JObject.Parse("{'id':'9','asset':'song9','title':'Variant','gain':0.5,'loopStart':1,'loopEnd':7}"));
        f.Music.Add(JObject.Parse("{'id':'3','asset':'song3','title':'A','gain':1,'loopStart':0,'loopEnd':0}"));
        f.Publish();
        library.RefreshScenes();
        var list = library.Playlist();
        Check(list.Select(t => t.Id).SequenceEqual(new long[] { 3, 7100000091 }), "Physical deduplication and ID order");
        Check(library.Playlist().SequenceEqual(list) && library.MusicById(7100000091) == list[1], "Stable track references");
        Check(library.MusicInfo(list[0]) == ("A", "") && list[1].File == second, "Optional author and long ID");
        var original = library.Music(library.Find(false, 101));
        Check(original == library.MusicById(9) && original.File == list[0].File && original.File == file
            && original.Gain == .5f && original.LoopStart == 1 && original.LoopEnd == 7 && list[0].Gain == 1
            && list[0].LoopEnd == 0 && original.Audio.Id != list[0].Audio.Id, "Preserve scene-specific logical aliases");
        Check(library.Music(library.Find(true, 101)) == null, "Same-numbered scenario has no original");

        Check(original.TryLoop(44100, 352800, out int start, out int end) && start == 44100 && end == 308700,
            "Loop endpoints resolve to samples");
        Check(!original.TryLoop(44100, 10000, out _, out _) && !original.TryLoop(0, 0, out _, out _), "Outside clip");

        var snapshot = library.Snapshot();
        f.Music[0]["title"] = "Title";
        f.Music[0]["author"] = "Author";
        f.Publish();
        library.RefreshScenes();
        Check(library.MusicInfo(library.MusicById(7100000091)) == ("Title", "Author") &&
            snapshot.MusicInfo(list[1]) == ("B", "") && snapshot.Playlist().SequenceEqual(list),
            "Refreshing titles preserves the active snapshot");

        list = library.Playlist();
        f.Publish();
        File.WriteAllText(f.CatalogFile("music.json"), "{");
        Reject(() => library.RefreshScenes(), "broken music table");
        Check(library.Playlist().SequenceEqual(list), "Failed refresh discarded valid tracks");
        f.Publish();
        library.RefreshScenes();
        Check(library.Playlist().Count == 2, "Repair after failed refresh");

        void Invalid(string field, JToken value)
        {
            var previous = f.Music[0][field];
            f.Music[0][field] = value;
            f.Publish();
            Reject(() => library.RefreshScenes(), "invalid music field " + field);
            f.Music[0][field] = previous;
        }
        Invalid("id", "9");
        Invalid("asset", "../songb");
        Invalid("asset", "missing");
        Invalid("asset", "main");
        Invalid("gain", -1);
        Invalid("loopStart", "invalid");
        home["music"] = "99";
        f.Publish();
        Reject(() => library.RefreshScenes(), "unregistered scene music");
        home["music"] = "9";
        f.Publish();
        library.RefreshScenes();
        File.WriteAllText(second, "");
        Check(library.MusicById(7100000091) == null && library.Playlist().Single().Id == 3,
            "Truncated object after indexing");
        File.Move(second, second + ".offline");
        Check(library.MusicById(7100000091) == null && library.Playlist().Count == 1, "Missing object after indexing");
        File.WriteAllText(second, "B");
        Check(library.Playlist().Count == 2, "Available again without reindexing");
    }

    public static void Run(string source)
    {
        Fixture();
        if (string.IsNullOrWhiteSpace(source)) return;
        var library = Library.Open(source);
        var rows = (JArray)library.Current.Document("music.json")["tracks"];
        var assets = library.Current.Document("assets.json");
        string Hash(JToken row) => (string)assets[(string)row["asset"]]["sha256"];
        var expected = rows.GroupBy(Hash).Select(group => group.Min(row => (long)row["id"])).OrderBy(id => id);
        var list = library.Playlist();
        Check(list.Select(t => t.Id).SequenceEqual(expected), "All native tracks and file aliases");
        foreach (var row in rows)
        {
            var track = library.MusicById((long)row["id"]);
            Check(track != null && track.Audio.Id == (string)row["asset"] &&
                Path.GetFileName(track.File) == Hash(row) + ".ogg" && File.Exists(track.File), "Music file " + row["id"]);
            Check(library.MusicInfo(track) == ((string)row["title"], (string)row["author"] ?? "") &&
                track.Gain == (float)row["gain"] && track.LoopStart == (double)row["loopStart"] &&
                track.LoopEnd == (double)row["loopEnd"], "Music parameters " + row["id"]);
        }
        Console.WriteLine($"Playlist {list.Count} physical files, {rows.Count} track IDs");
    }
}
