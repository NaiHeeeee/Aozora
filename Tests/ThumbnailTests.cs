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

internal static class ThumbnailTests
{
    const string Icons = "Assets/Icons/Icon_";
    const string Portraits = "Assets/Portraits/Student_";

    static void Fixture()
    {
        using var f = new NativeFixture();
        var card = f.Scene("home")["card"];
        card["school"] = 3;
        card["club"] = 9;
        card["cover"] = Icons + "Pair_02.png";
        card["portraits"] = new JArray(Portraits + "Pair_Collection.png");
        card["names"] = JObject.Parse("{'zh':'双人','zh-TW':'雙人','ja':'ふたり','en':'Pair','ko':'두 명'}");
        card["aliases"] = new JArray("二人組");
        var storyDoc = f.Scene("scenario");
        storyDoc["thumbnail"] = "story";
        string poster = f.Asset("story", "image", "poster");
        string cover = f.Asset("icon", "bundle", "icon");
        string portrait = f.Asset("face", "bundle", "portrait");
        f.Artwork["covers"] = new JArray("icon");
        f.Artwork["portraits"] = new JArray("face");
        f.Publish();
        var library = Library.Open(f.Root);
        var home = library.Find(false, 101);
        var story = library.Find(true, 101);
        Check(home.TexturePath == Icons + "Pair_02.png" && home.PortraitPaths[0] == Portraits + "Pair_Collection.png"
            && home.School == 3 && home.Club == 9, "Read portrait and school metadata");
        Check(home.NameFor("zh") == "双人" && home.NameFor("zh-TW") == "雙人"
            && home.NameFor("ja") == "ふたり" && home.NameFor("en") == "Pair", "Localized card labels");
        Check(new[] { "101", "双人", "雙人", "ふたり", " pair ", "두 명", "二人組" }.All(home.Matches)
            && !home.Matches("other"), "Search independently of label language");
        Check(story.NameFor("ja") == "Story" && story.TexturePath == null && story.PortraitPaths.Count == 0
            && library.ThumbnailFile(story) == poster && library.ThumbnailFile(home) == null,
            "Same-numbered cards keep separate artwork");
        Check(library.ThumbnailBundles(false).Single() == cover && library.ThumbnailBundles(true).Single() == portrait,
            "Cover and portrait artwork order");
        Check(library.ArtworkIdentity(cover).unityId == (string)f.Assets["icon"]["unityId"], "Artwork identity");
        Reject(() => library.ArtworkIdentity(Path.Combine(f.Root, Path.GetFileName(cover))), "substitute artwork path");
        File.WriteAllText(poster, "POSTER");
        Reject(() => library.ThumbnailFile(story), "same-size poster corruption");
        File.WriteAllText(poster, "poster");
        File.WriteAllText(cover, "x");
        Reject(() => library.ThumbnailBundles(false), "truncated icon bundle");
        File.WriteAllText(cover, "icon");
        int initial = library.Revision;
        Check(library.RefreshScenes() == 0 && library.Scenes.Contains(home) && library.Revision == initial,
            "Unchanged revision retains card identity");
        var added = f.Scene("scenario", "103");
        added["card"]["names"]["zh"] = "New";
        f.Publish();
        Check(library.RefreshScenes() == 1 && library.Find(true, 103)?.Name == "New", "Added one story");
        var saved = library.Scenes;
        f.Publish(i => ((JArray)i["scenes"]).Add(i["scenes"][0].DeepClone()));
        Reject(() => library.RefreshScenes(), "duplicate card");
        Check(library.Scenes == saved, "Duplicate replaced live cards");
        added["card"]["names"]["zh"] = "Updated";
        f.Publish();
        Check(library.RefreshScenes() == 1 && library.Find(true, 103)?.Name == "Updated", "Replaced one card");
        f.Documents.Remove("scenes/scenario/103/scene.json");
        f.Publish();
        Check(library.RefreshScenes() == 1 && library.Find(true, 103) == null && library.Find(true, 101) != null,
            "Removed one story and preserved a same-numbered pair");
        card["cover"] = Icons + "../Outer.png";
        f.Publish();
        Reject(() => library.RefreshScenes(), "unsafe cover name");
        card["cover"] = Icons + "Pair_02.png";
        card["portraits"][0] = "../Outer.png";
        f.Publish();
        Reject(() => library.RefreshScenes(), "unsafe portrait name");
        card["portraits"][0] = Portraits + "Pair_Collection.png";
        storyDoc["thumbnail"] = 123;
        f.Publish();
        Reject(() => library.RefreshScenes(), "numeric thumbnail silently skipped");
        storyDoc["thumbnail"] = "icon";
        f.Publish();
        Reject(() => library.RefreshScenes(), "wrong thumbnail asset type");
        f.Artwork["covers"] = new JArray("missing");
        storyDoc["thumbnail"] = "story";
        f.Publish();
        Reject(() => library.RefreshScenes(), "missing artwork object");
    }

    public static void Run(string source)
    {
        Fixture();
        if (string.IsNullOrWhiteSpace(source)) return;
        var library = Library.Open(source);
        foreach (bool portraits in new[] { false, true })
        {
            string group = portraits ? "portraits" : "covers";
            var ids = library.Current.Artwork[group].Values<string>().ToArray();
            var mounts = library.ThumbnailBundles(portraits);
            Check(mounts.Length == ids.Length && mounts.Select(p => library.ArtworkIdentity(p).unityId)
                .SequenceEqual(ids.Select(id => library.Current.Objects[id].UnityId)), "Complete artwork group " + group);
        }
        foreach (var scene in library.Scenes)
        {
            foreach (var locale in new[] { "zh", "zh-TW", "ja", "en" })
            {
                string label = (string)scene.Card["names"][locale];
                if (string.IsNullOrWhiteSpace(label)) label = (string)scene.Card["names"]["zh"];
                Check(label == scene.NameFor(locale) && scene.Matches(label), "Label and search " + scene.Key + " " + locale);
            }
            Check(scene.School == (int)scene.Card["school"] && scene.Club == (int)scene.Card["club"] &&
                scene.TexturePath == (string)scene.Card["cover"] && scene.PortraitPaths.SequenceEqual(scene.Card["portraits"].Values<string>()),
                "Artwork metadata " + scene.Key);
            var id = (string)library.SceneDocument(scene)["thumbnail"];
            string file = library.ThumbnailFile(scene);
            if (id == null) Check(file == null, "Unexpected image " + scene.Key);
            else Check(File.Exists(file) && Path.GetFileName(file) == library.Current.Asset(id, "image").Sha + ".png",
                "Standalone image " + scene.Key);
        }
        Console.WriteLine($"Thumbnail paths {library.Scenes.Count} scenes, {library.ThumbnailBundles(false).Length} icon and " +
            $"{library.ThumbnailBundles(true).Length} portrait bundles");
    }
}
