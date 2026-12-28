// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using LumaDeck;
using Newtonsoft.Json.Linq;
using static NativeFixture;

static void CheckInstallation(string path)
{
    var watch = Stopwatch.StartNew();
    var library = Library.Open(path);
    var scenes = library.Scenes;
    long indexMs = watch.ElapsedMilliseconds;
    var root = library.Root;
    var byEntry = Library.OpenSelection(Path.Combine(root, "library.json"), out var first);
    Check(byEntry.Root == root && first.Key == scenes[0].Key, "Library entry");
    var selectedScene = scenes[scenes.Count - 1];
    var selected = Path.Combine(library.Current.Directory, selectedScene.Prefix);
    foreach (var input in new[] { selected, Path.Combine(selected, "scene.json") })
    {
        var byScene = Library.OpenSelection(input, out var result);
        Check(byScene.Root == root && result.Key == selectedScene.Key, "Selected scene");
    }
    foreach (string invalid in new[] { "", "Scenario/9/1", "Other/101", "/101", "Home/9223372036854775808" })
        Check(library.Find(invalid) == null, "Invalid ID " + invalid);
    int loads = 0, bgms = 0;
    var voices = new[]
    {
        (VoiceSource.JpWindows, "jp"),
        (VoiceSource.GlWindows, "gl"),
        (VoiceSource.CnAndroid, "cn")
    };
    var totals = voices.ToDictionary(row => row.Item1, row => (scenes: 0, lines: 0));
    var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach (var item in scenes)
    {
        Check(library.Find(item.Scenario, item.Id) == item, "Scene index " + item.Id);
        var scene = library.SceneDocument(item);
        var ids = Library.References(scene, "dependencies").Concat(Library.References(scene, "additional"))
            .Append((string)scene["main"]).ToArray();
        var bundles = library.Bundles(item, out int shared);
        Check(shared == scene["dependencies"].Count(), "Shared bundle count " + item.Key);
        Check(bundles.Length == ids.Length && bundles.All(File.Exists), "Missing bundle " + item.Key);
        for (int i = 0; i < ids.Length; i++)
        {
            var obj = library.Current.Asset(ids[i], "bundle");
            Check(library.BundleIdentity(item, bundles[i]) == (obj.UnityId, obj.Sha), "Bundle order " + item.Key);
        }
        loads += bundles.Length;
        unique.UnionWith(bundles);

        foreach (var (source, folder) in voices)
        {
            var actual = library.Voices(item, source);
            var clips = (JArray)library.ReadSceneFile(item, "voices/" + folder + ".json")?["clips"];
            var order = (clips ?? new JArray()).Where(c => c["asset"]?.Type == JTokenType.String)
                .Select(c => library.Current.Asset((string)c["asset"], "audio").Sha);
            Check(actual.All(File.Exists) && actual.Select(Path.GetFileNameWithoutExtension).SequenceEqual(order),
                $"Voice mismatch {item.Id} {folder}");
            if (source == VoiceSource.JpWindows)
                Check(library.Voices(item).SequenceEqual(actual), "Default voice source " + item.Id);
            var (count, lines) = totals[source];
            totals[source] = (count + (actual.Length > 0 ? 1 : 0), lines + actual.Length);
        }
        string bgm = library.Bgm(item);
        var trackId = (long?)scene["music"];
        if (trackId.HasValue)
        {
            var song = library.Music(item);
            Check(song != null && song.Id == trackId && song.File == bgm && File.Exists(bgm),
                "BGM path and ID " + item.Key);
            bgms++;
        }
        else Check(bgm == null, "Unexpected BGM " + item.Key);
    }
    foreach (var (source, folder) in voices)
        Console.WriteLine($"{folder} voiced scenes {totals[source].scenes}, voice files {totals[source].lines}");
    Console.WriteLine($"Scenes {scenes.Count}, index {indexMs} ms, CAB references {loads}, unique files {unique.Count}, " +
        $"BGM references {bgms}, checks {watch.ElapsedMilliseconds} ms");
}

if (args.Length > 1) throw new ArgumentException("LumaDeck.Tests [library]");
string libraryPath = args.FirstOrDefault();
PublicationTests.Run();
StartupMediaTests.Run();
ButtonSoundTests.Run();
CursorImageTests.Run();
ReleaseFeedTests.Run();
PlaylistTests.Run(libraryPath);
ThumbnailTests.Run(libraryPath);
SceneSearchTests.Run(libraryPath);
LibraryCheckTests.Run();
AssetStatusTests.Run(libraryPath);
SceneVerificationTests.Run(libraryPath);
DialogTests.Run(libraryPath);
OpeningScriptTests.Run(libraryPath);
Console.WriteLine("Fixture checks passed.");
if (libraryPath != null) CheckInstallation(libraryPath);
