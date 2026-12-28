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

internal static class SceneVerificationTests
{
    static void Fixture(bool scenario)
    {
        using var f = new NativeFixture();
        string kind = scenario ? "scenario" : "home";
        string id = scenario ? "7100000091" : "101";
        string prefix = $"scenes/{kind}/{id}/";
        var data = f.Scene(kind, id);
        string shared = f.Asset("dep", "bundle", "shared");
        string contents = new string('x', 131073);
        string local = f.Asset("local", "bundle", contents);
        data["dependencies"] = new JArray("dep");
        data["additional"] = new JArray("local");
        string voice = f.Asset("a", "audio", "sample");
        f.Asset("b", "audio", "sample");
        var clips = JArray.Parse("[{'event':'one','cue':'v1','asset':'a'},{'event':'two','cue':'v2','asset':'b'}]");
        f.Documents[prefix + "voices/jp.json"] = new JObject { ["clips"] = clips };
        f.Documents[prefix + "dialogue.json"] = JObject.Parse(
            "{'events':[{'id':'one','group':1,'line':1},{'id':'two','group':1,'line':2}],'actions':[]}");
        f.Publish();
        var library = Library.Open(f.Root);
        var scene = library.Find(scenario, long.Parse(id));
        Check(library.Bundles(scene, out int deps).Take(2).SequenceEqual(new[] { shared, local }) && deps == 1,
            "Native package order and shared count");
        Check(library.Voices(scene).SequenceEqual(new[] { voice, voice }), "Two logical audio assets");
        int last = -1;
        string verified = library.VerifyScene(scene, default, (done, total) =>
            Check(total == 4 && done == ++last, "Incorrect verification progress"));
        Check(last == 4 && verified == library.Current.IndexHash + "/" + scene.Key, "Incomplete verification");
        using var abort = new CancellationTokenSource();
        try
        {
            library.VerifyScene(scene, abort.Token, (done, _) => { if (done == 1) abort.Cancel(); });
            throw new Exception("Cancellation ignored");
        }
        catch (OperationCanceledException ex) when (ex.CancellationToken == abort.Token) { }

        void Verify() => library.VerifyScene(scene, default);
        File.WriteAllText(shared, "SHARED");
        Reject(Verify, "same-size shared object corruption");
        Reject(() => library.VerifyAll(default), "same-size shared object at import");
        // Mounted bundles are hashed by Stage. Non-bundle objects must still be hashed here.
        library.VerifyForPlayback(scene, default, (_, count) => Check(count == 1, "Mounted object count"));
        File.WriteAllText(shared, "short");
        Reject(Verify, "wrong shared length");
        File.Move(shared, shared + ".offline");
        Reject(Verify, "missing shared object");
        File.WriteAllText(shared, "shared");
        File.WriteAllText(local, contents.Substring(1) + "y");
        Reject(Verify, "same-size private object corruption");
        File.WriteAllText(local, contents);
        File.WriteAllText(voice, "SAMPLE");
        Reject(() => library.VerifyForPlayback(scene, default), "same-size audio corruption");
        File.WriteAllText(voice, "sample");
        Verify();
        string manifest = f.CatalogFile(prefix + "scene.json");
        File.AppendAllText(manifest, " ");
        Reject(Verify, "different raw scene bytes");
        File.Move(manifest, manifest + ".offline");
        Reject(Verify, "missing scene document");

        void Invalid(string reason, Action<JObject> edit = null)
        {
            f.Publish(edit);
            Reject(() => Library.Open(f.Root).VerifyAll(default), reason);
        }
        string key = prefix + "scene.json";
        Invalid("duplicate card", i => ((JArray)i["scenes"]).Add(i["scenes"][0].DeepClone()));
        Invalid("missing scene declaration", i => ((JObject)i["files"]).Remove(key));
        Invalid("missing asset table", i => ((JObject)i["files"]).Remove("assets.json"));
        Invalid("index/scene mismatch", i => i["scenes"][0]["prefab"] = "Other");
        Invalid("out-of-scope path", i => i["files"][prefix + "../scene.json"] = i["files"][key]);
        Invalid("undeclared substitute", i => i["files"][prefix + "poster.png"] = i["files"][key]);
        Invalid("malformed digest", i => i["files"][key] = "disabled");
        data["additional"] = new JArray("local", "local");
        Invalid("duplicate bundle");
        data["additional"] = new JArray("../local");
        Invalid("reference traversal");
        data["additional"] = new JArray("a");
        Invalid("audio in bundle list");
        data["additional"] = new JArray("local");
        clips[0]["event"] = "unknown";
        Invalid("dangling voice event");
        clips[0]["event"] = "one";
        clips[0]["asset"] = "missing";
        Invalid("missing voice asset");
        clips[0]["asset"] = "a";
        f.Assets["local"]["unityId"] = f.Assets["dep"]["unityId"];
        Invalid("Unity ID conflict");
        f.Assets["local"]["unityId"] = "CAB-" + ((string)f.Assets["local"]["sha256"]).Substring(0, 32);
        f.Publish();
        Library.Open(f.Root).VerifyAll(default);
    }

    static void RevisionChanges()
    {
        using var f = new NativeFixture();
        f.Scene("home");
        const string dir = "scenes/home/101/";
        var lines = JObject.Parse("{'lines':[{'event':'a','text':'One','ms':20}],'script':[],'actions':[]}");
        f.Documents[dir + "dialogue.json"] = JObject.Parse(
            "{'events':[{'id':'a','group':1,'line':1,'ms':{'jp':21}}],'actions':[]}");
        f.Documents[dir + "subtitles/ja.json"] = lines;
        f.Publish();
        var library = Library.Open(f.Root);
        var snapshot = library.Snapshot();
        string Text(Library lib) => lib.Captions(lib.Find(false, 101), CaptionLanguage.Japanese)[(1, 1)].text;
        lines["lines"][0]["text"] = "Two";
        f.Publish();
        Check(library.RefreshScenes() == 1 && Text(library) == "Two" && Text(snapshot) == "One",
            "Subtitle-only revision and snapshot isolation");
        f.Documents[dir + "dialogue.json"]["events"][0]["ms"]["jp"] = 42;
        f.Publish();
        Check(library.RefreshScenes() == 1 && library.Captions(library.Find(false, 101),
            CaptionLanguage.Japanese)[(1, 1)].ms == 42, "Dialogue-only revision");
        f.Asset("voice", "audio", "test");
        f.Documents[dir + "voices/jp.json"] = JObject.Parse("{'clips':[{'event':'a','cue':'sample','asset':'voice'}]}");
        f.Publish();
        Check(library.RefreshScenes() == 1, "New voice document");
        f.Documents[dir + "voices/jp.json"]["clips"][0]["cue"] = "second";
        f.Publish();
        Check(library.RefreshScenes() == 1 && library.VoiceMap(library.Find(false, 101),
            VoiceSource.JpWindows).ContainsKey("second"), "Voice-only revision");
        string current = f.Revision;
        lines["lines"][0]["text"] = "In place";
        f.Publish(revision: current);
        Reject(() => library.RefreshScenes(), "changed index under a published revision ID");
    }

    public static void Run(string source)
    {
        Fixture(false);
        Fixture(true);
        RevisionChanges();
        if (string.IsNullOrWhiteSpace(source)) return;
        var library = Library.Open(source);
        var rows = library.Current.Document("assets.json").Properties().ToArray();
        int expected = rows.Select(p => ((string)p.Value["kind"], (string)p.Value["sha256"])).Distinct().Count();
        Check(library.Current.Objects.Count == rows.Length, "All native objects indexed");
        int previous = -1;
        library.VerifyAll(default, (done, total) =>
            Check(total == expected && done == ++previous, "Incorrect full-library SHA-256 progress"));
        Check(previous == expected && expected > 0, "Incomplete object verification");
        int references = 0;
        foreach (var scene in library.Scenes)
        {
            var doc = library.SceneDocument(scene);
            var ids = doc["dependencies"].Values<string>().Concat(doc["additional"].Values<string>())
                .Append((string)doc["main"]).ToList();
            if ((string)doc["thumbnail"] is string image) ids.Add(image);
            if ((long?)doc["music"] is long song) ids.Add(library.MusicById(song).Audio.Id);
            foreach (var set in Catalog.VoiceSets)
            {
                var clips = library.ReadSceneFile(scene, "voices/" + set + ".json")?["clips"];
                if (clips != null) ids.AddRange(clips.Values<string>("asset").Where(id => id != null));
            }
            Check(library.SceneAssets(scene).Select(a => a.Id).SequenceEqual(ids),
                "Ordered bundle, thumbnail, song and recording references " + scene.Key);
            references += ids.Count;
        }
        Console.WriteLine($"Scene verification {library.Scenes.Count} scenes, {references} references, {expected} unique objects");
    }
}
