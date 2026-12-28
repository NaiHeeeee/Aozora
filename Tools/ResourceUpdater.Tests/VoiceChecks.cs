// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using LumaDeck;
using LumaDeck.Tools;
using Newtonsoft.Json.Linq;
using static LumaDeck.NativeFiles;
using static NativeFixture;

internal static class VoiceChecks
{
    // Exercise a missing recording set against a supplied local library, without copying it into the test project.
    internal static void Run(string library)
    {
        using var isolated = new NativeFixture();
        using var work = new NativeFixture();
        var source = Library.Open(library);
        bool HasPair(SceneInfo item)
        {
            if (item.Scenario) return false;
            JToken[] Clips(string set) => source.ReadSceneFile(item, "voices/" + set + ".json")?["clips"]?
                .ToArray() ?? [];
            var original = Clips("jp");
            var candidate = Clips("gl");
            if (original.Length < 2 || original.Length != candidate.Length ||
                original.Concat(candidate).Any(c => c["asset"]?.Type != JTokenType.String)) return false;
            var events = source.ReadSceneFile(item, "dialogue.json")?["events"]?.ToDictionary(e => (string)e["id"]);
            if (events == null || !original.All(c => events.TryGetValue((string)c["event"], out var e) &&
                e["ms"]?["gl"]?.Type == JTokenType.Integer)) return false;
            var oldFiles = original.Select(c => source.Current.Asset((string)c["asset"], "audio").Sha).ToHashSet();
            return candidate.Select(c => (string)c["cue"]).Distinct(StringComparer.OrdinalIgnoreCase).Count() == candidate.Length &&
                original.Zip(candidate).All(p => (string)p.First["event"] == (string)p.Second["event"] &&
                    string.Equals((string)p.First["cue"], (string)p.Second["cue"], StringComparison.OrdinalIgnoreCase) &&
                    !oldFiles.Contains(source.Current.Asset((string)p.Second["asset"], "audio").Sha));
        }
        var scene = source.Scenes.FirstOrDefault(HasPair);
        if (scene == null)
        {
            Console.WriteLine("SKIP local voice supplement: no matching, independent regional recordings.");
            return;
        }
        isolated.Scene("home", scene.Id.ToString());
        foreach (string file in new[] { "dialogue.json", "voices/jp.json" })
            isolated.Documents[scene.Prefix + file] = source.ReadSceneFile(scene,file);
        foreach (var clip in isolated.Documents[scene.Prefix + "voices/jp.json"]["clips"])
        {
            string id = (string)clip["asset"];
            var asset = source.Current.Asset(id,"audio");
            isolated.Assets[id] = source.Current.Document("assets.json")[id];
            Store.Object(isolated.Root,asset.Resolve(source.Root,true),asset.Relative,asset.Sha);
        }
        isolated.Publish();
        string directory = Under(work.Root,$"local/voices/{scene.Id}/gl");
        Directory.CreateDirectory(directory);
        Store.Create(work.Root,"candidates.json",Store.Bytes(new JObject {
            ["base"] = isolated.Revision, ["sources"] = new JObject(),
            ["scenes"] = new JArray(new JObject { ["id"]=scene.Id, ["installed"]=true,
                ["regions"]=new JArray("jp","gl"), ["prefab"]="Home" })
        }));
        var expected = source.ReadSceneFile(scene,"voices/gl.json")["clips"];
        void Import(string name) => new Prepare(isolated.Root,work.Root,Under(work.Root,name),"-","-").Run("-");
        foreach (var clip in expected)
        {
            if (clip == expected.Last)
            {
                Import("incomplete");
                Check(!File.Exists(Under(work.Root,"incomplete/library.json")),"incomplete voice set was published");
            }
            var asset = source.Current.Asset((string)clip["asset"],"audio");
            Store.Object(directory,asset.Resolve(source.Root,true),(string)clip["cue"]+".ogg",asset.Sha);
        }
        Import("complete");
        var prepared = Library.Open(Under(work.Root,"complete"));
        var updated = prepared.Find(scene.Key);
        Check(JToken.DeepEquals(prepared.ReadSceneFile(updated,"voices/jp.json"),source.ReadSceneFile(scene,"voices/jp.json")),
            "JP voice data was modified");
        var actual = prepared.ReadSceneFile(updated,"voices/gl.json")["clips"];
        Check(actual.Count()==expected.Count() && actual.Zip(expected).All(p =>
            (string)p.First["event"]==(string)p.Second["event"] &&
            prepared.Current.Asset((string)p.First["asset"],"audio").Sha == source.Current.Asset((string)p.Second["asset"],"audio").Sha),
            "regional voice cues do not match");
        using var signer = System.Security.Cryptography.RSA.Create(2048);
        var channel = Under(work.Root,"release");
        PackBuilder.Build(Library.Open(isolated.Root),channel,1,signer);
        PackBuilder.Build(prepared,channel,2,signer);
        var plan = ResourceUpdate.Read(isolated.Root,channel,"",Signing.Modulus(signer),default);
        long bytes = new FileInfo(Under(prepared.Current.Directory,scene.Prefix+"voices/gl.json")).Length;
        bytes += actual.Select(c => prepared.Current.Asset((string)c["asset"],"audio")).DistinctBy(a => a.Sha).Sum(a => a.Bytes);
        Check(plan.Items.Count==1 && plan.Bytes(plan.Items)==bytes, "only new voice assets and manifest transferred");
        var previousArtwork = Library.Open(isolated.Root).Current.Files["artwork.json"];
        Check(plan.Apply(plan.Items,default).Installed.Single()==scene.Key, "voice-only installation");
        var installed = Library.Open(isolated.Root);
        installed.VerifyAll(default);
        Check(ResourceItem.Describe(installed,installed.Find(scene.Key)).Digest==ResourceItem.Describe(prepared,updated).Digest &&
            installed.Current.Files["artwork.json"]==previousArtwork && plan.Recheck(default).Items.Count==0,
            "matching voice update, original global artwork, and no repeat download");
        Console.WriteLine($"PASS local voice supplement {scene.Key} clips={actual.Count()} bytes={bytes} with incomplete set withheld.");
    }
}
