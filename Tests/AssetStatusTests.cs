// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;
using System.Linq;
using System.Threading;
using LumaDeck;
using Newtonsoft.Json.Linq;
using static NativeFixture;

internal static class AssetStatusTests
{
    static void EntryPoints()
    {
        using var f = new NativeFixture();
        Reject(() => Library.Open(f.Root, true), "folder without library.json");
        if (OperatingSystem.IsWindows())
            foreach (string unc in new[] { @"\\local.invalid\asset", "//local.invalid/asset", @"\/local.invalid\asset", @"/\local.invalid/asset" })
                Reject(() => NativeFiles.Local(unc), "UNC path");
        foreach (string name in new[] { "../other", "objects/../a", @"objects\x", "x:stream", "aux.txt", "end." })
            Reject(() => NativeFiles.Under(f.Root, name), "illegal segment " + name);

        f.Scene("scenario", "7100000094");
        f.Scene("home");
        f.Publish();
        string scene = f.CatalogFile("scenes/scenario/7100000094/scene.json");
        foreach (var path in new[] { f.Root, f.Entry, scene, Path.GetDirectoryName(scene) })
        {
            var library = Library.OpenSelection(path, out var selected);
            bool story = path != f.Root && path != f.Entry;
            Check(library.Root == f.Root && selected == library.Find(story, story ? 7100000094 : 101),
                "Selected wrong scene for " + path);
        }
        foreach (var path in new[] { "library.json", f.CatalogFile("index.json"), f.CatalogFile("assets.json"),
            f.CatalogFile("scenes/home/101/unknown.json"), f.CatalogFile("scenes/home/102") })
            Reject(() => Library.OpenSelection(path, out _), "invalid entry " + path);
        f.Publish();
        Reject(() => Library.OpenSelection(scene, out _), "outdated scene revision");
        string valid = File.ReadAllText(f.Entry);
        void Invalid(string field, JToken value)
        {
            var entry = JObject.Parse(valid);
            entry[field] = value;
            File.WriteAllText(f.Entry, entry.ToString());
            Reject(() => Library.Open(f.Root), "invalid entry " + field + "=" + value);
        }
        Invalid("format", 2);
        Invalid("format", "1");
        Invalid("revision", "../r1");
        Invalid("revision", "con");
        Invalid("indexSha256", new string('0', 64));
        File.WriteAllText(f.Entry, "{\"format\":1," + valid.Substring(1));
        Reject(() => Library.Open(f.Root), "duplicate JSON property");
        File.WriteAllText(f.Entry, valid + "{}");
        Reject(() => Library.Open(f.Root), "trailing JSON");
        File.WriteAllText(f.Entry, valid);
        string index = f.CatalogFile("index.json");
        File.AppendAllText(index, " ");
        Reject(() => Library.Open(f.Root), "altered catalog index");
        File.Move(index, index + ".offline");
        Reject(() => Library.Open(f.Root), "missing catalog index");
    }

    static void Fixture()
    {
        using var f = new NativeFixture();
        f.Publish();
        Reject(() => Library.Open(f.Root), "empty library in strict mode");
        Reject(() => Library.OpenSelection(f.Root, out _), "opening a scene still requires playable content");
        var managed = Library.OpenSelection(f.Root, out var first, allowEmpty: true);
        Check(first == null && managed.Scenes.Count == 0, "library management accepts a valid empty catalog");
        var library = Library.Open(f.Root, allowEmpty: true);
        var empty = library.GetAssetStatus();
        Check(empty.Home == 0 && empty.Scenario == 0 && empty.CharacterInfo && !empty.BgmPlay && empty.BgmInfo
            && empty.ConfigCount == 2 && empty.BundleGroups == 0 && library.RefreshScenes(true) == 0,
            "Empty native catalog and required tables");

        f.Scene("home");
        f.Asset("cover1", "bundle", "one");
        f.Asset("cover2", "bundle", "two");
        f.Artwork["covers"] = new JArray("cover1", "cover2");
        f.Publish();
        var prepared = library.PrepareRefresh(false);
        Check(library.Scenes.Count == 0 && prepared.candidate.Scenes.Count == 1 && prepared.changes == 1,
            "Preparing a refresh should not replace the live catalog");
        f.Publish();
        Reject(() => library.ApplyRefresh(prepared), "superseded refresh candidate");
        using var abort = new CancellationTokenSource();
        abort.Cancel();
        try
        {
            library.PrepareRefresh(false, abort.Token);
            throw new Exception("Cancelled refresh completed");
        }
        catch (OperationCanceledException ex) when (ex.CancellationToken == abort.Token) { }
        Check(library.Scenes.Count == 0 && library.RefreshScenes() == 1, "First scene after empty open");
        var partial = library.GetAssetStatus();
        Check(partial.Home == 1 && partial.Scenario == 0 && partial.LobbyIllust == 2 && partial.BundleGroups == 1
            && partial.CharacterCollect == 0 && partial.SchoolIcon == 0, "Group counts independent of file counts");
        f.Scene("scenario", "7100000094");
        f.Publish();
        Check(library.RefreshScenes(true) == 1 && library.GetAssetStatus().Scenario == 1, "Added long-ID scenario");
        var saved = library.Scenes;
        var revision = library.Revision;
        File.Move(f.Entry, f.Entry + ".offline");
        Reject(() => library.RefreshScenes(true), "missing entry treated as empty library");
        File.Move(f.Entry + ".offline", f.Entry);
        Check(library.RefreshScenes(true) == 0 && library.Scenes == saved, "Recover from unavailable entry");
        f.Publish(i => i["scenes"][1]["id"] = "102");
        Reject(() => library.RefreshScenes(true), "mismatched scenario ID");
        f.Documents.Remove("scenes/home/101/scene.json");
        f.Documents.Remove("scenes/scenario/7100000094/scene.json");
        f.Assets.Remove("main");
        f.Publish();
        Reject(() => library.RefreshScenes(), "strict refresh of empty catalog");
        Check(library.Scenes == saved && library.Revision == revision, "Rejected refresh lost live scenes");
        Check(library.RefreshScenes(true) == 2 && library.Scenes.Count == 0, "Explicit empty refresh");
        var cleared = library.GetAssetStatus();
        Check(cleared.Home == 0 && cleared.Scenario == 0 && cleared.ConfigCount == 2 && cleared.BundleGroups == 1
            && library.RefreshScenes(true) == 0, "Empty refresh retains artwork and is idempotent");
    }

    public static void Run(string source)
    {
        EntryPoints();
        Fixture();
        if (string.IsNullOrWhiteSpace(source)) return;
        var library = Library.Open(source);
        var status = library.GetAssetStatus();
        Check(status.Home == library.Scenes.Count(s => !s.Scenario) &&
            status.Scenario == library.Scenes.Count(s => s.Scenario), "Installed scene counts");
        Check(status.CharacterInfo && status.BgmInfo &&
            status.BgmPlay == library.Current.Document("music.json")["tracks"].Any(), "Native tables");
        var groups = library.Current.Document("artwork.json");
        Check(status.CharacterCollect == groups["portraits"].Count() && status.LobbyIllust == groups["covers"].Count()
            && status.SchoolIcon == groups["schools"].Count(), "Artwork group counts");
        Console.WriteLine($"Asset status {status.Home} home, {status.Scenario} scenario, {status.ConfigCount} configs, {status.BundleGroups} bundle groups");
    }
}
