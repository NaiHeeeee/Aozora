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

internal static class RegionChecks
{
    internal static void Run(string library, string cache)
    {
        Directory.CreateDirectory(cache);
        void Write(string name, JObject data) => File.WriteAllBytes(Under(cache, name + ".json"), Store.Bytes(data));
        JObject Report() => NativeFiles.Json(Under(cache, "candidates.json"));
        JObject Row(int id, int student, string name) => new()
        {
            ["id"] = id, ["character_id"] = student, ["production_step"] = 3, ["prefab_name"] = "Lobby" + name
        };
        using var fresh = new NativeFixture();
        var empty = Store.Initialize(Under(fresh.Root, "empty"));
        Reject(() => Regions.Sync(empty.Root, cache), "empty directory has no local tables");
        Check(!File.Exists(Under(cache, "candidates.json")), "scan without inputs must not write a report");
        Write("jp-lobbies", new JObject { ["data_list"] = new JArray(Row(101, 101, "Sample")) });
        Check(Regions.Sync(empty.Root, cache) == 0 && !(bool)Report()["scenes"].Single()["installed"],
            "local input on an empty library");
        var reports = Under(fresh.Root, "reports");
        new Prepare(empty.Root, cache, reports, "-", "-").Run("-");
        Check(!File.Exists(Under(reports, "library.json")) &&
            Json(Under(reports, "preparation.json"))["Home/101"]?["missing"] != null &&
            Library.Open(empty.Root, true).Scenes.Count == 0, "no fabricated assets when local bundles are missing");
        var shared = Row(12, 12, "First");
        shared["bgm_id"] = 2301;
        var local = new JObject { ["data_list"] = new JArray(shared, Row(1201, 12, "First_multi")) };
        Write("jp-lobbies", local);
        Write("gl-lobbies", new JObject { ["data_list"] = new JArray(shared, Row(13, 13, "GlobalOnly")) });
        Write("regions", JObject.Parse("{'Regions':[{'Name':'Jp'},{'Name':'Global'},{'Name':'Cn'}]}"));
        Write("students-zh", JObject.Parse("{'55':{'Id':55,'DevName':'CN','IsReleased':[false,false,true],'MemoryLobby':[0,0,1]}}"));
        Check(Regions.Sync(library, cache) == 0, "read local tables");
        var original = Report();
        var list = original["scenes"];
        Check(list.Count() == 4 && list.Single(x => (int)x["id"] == 12)["regions"].Count() == 2 &&
            list.Any(t => (string)t["prefab"] == "LobbyFirst_multi") && list.Any(t => (string)t["prefab"] == "LobbyCN"), "region merge");
        Check((string)original["sources"]["jp-lobbies"]["sha256"] == Hash(Store.Bytes(local)), "local source digest");
        Write("jp-lobbies", new JObject());
        Reject(() => Regions.Sync(library, cache), "malformed local data");
        Check(JToken.DeepEquals(Report(), original) && File.ReadAllText(Under(cache, "jp-lobbies.json")).Trim() == "{}",
            "invalid data left untouched with prior report");
        Write("jp-lobbies", new JObject { ["data_list"] = new JArray(shared, Row(13,13,"Conflicting")) });
        Check(Regions.Sync(library, cache) == 0 && Report()["conflicts"].Count() == 1, "conflicting prefab");
        Write("jp-lobbies", local);
        Reject(() => Regions.Sync(library, Under(library, "local")), "scan outputs inside the library");
        using var silent = new NativeFixture();
        silent.Scene("home","12")["card"]["prefab"] = "LobbyFirst";
        silent.Publish();
        Check(Regions.Sync(silent.Root,cache) == 0 &&
            (int?)Report()["scenes"].Single(s => (int)s["id"] == 12)["missingMusic"] == 2301,
            "an installed lobby can have no track");
        string outDir = Under(cache,"music-test");
        new Prepare(silent.Root,cache,outDir,"-","-").Run("-");
        Check((int?)NativeFiles.Json(Under(outDir,"preparation.json"))["Home/12"]["missingMusic"] == 2301 &&
            !File.Exists(Under(outDir,"library.json")),"no substitute track or spurious update");
        using var faces = new NativeFixture();
        var variant = JObject.Parse("{'dev':'Model_01','prefab':'LobbyPair_multi','pathName':'pair_swimsuit'}");
        Check(Prepare.PortraitNames(variant).SequenceEqual(new[] { "Student_Portrait_Model_01_Collection",
            "Student_Portrait_Pair_Collection", "Student_Portrait_pair_swimsuit_Collection" }),
            "preserve outfit suffixes, shared prefabs and roster aliases");
        var firstCard = faces.Scene("home","12");
        firstCard["card"]["prefab"] = "LobbyFirst";
        firstCard["thumbnail"] = "cover-12";
        faces.Asset("cover-12","image","former lobby preview");
        var other = faces.Scene("home","1201");
        other["card"]["prefab"] = "LobbyFirst_multi";
        other["card"]["portraits"] = new JArray("Assets/Student_Portrait_First_Collection.png");
        faces.Publish();
        Regions.Sync(faces.Root,cache);
        Check(Report()["scenes"].Where(x => (bool?)x["missingPortrait"] == true).Values<int>("id").SequenceEqual(new[] { 12 }),
            "only the installed lobby preview needs a portrait");
        string avatars = Under(cache,"avatars");
        Directory.CreateDirectory(avatars);
        using var artwork = new NativeFixture();
        string Import(string folder, string image)
        {
            File.WriteAllBytes(Under(avatars,"12.webp"), Convert.FromBase64String(image));
            string dir = Under(artwork.Root,folder);
            new Prepare(faces.Root,cache,dir,"-",avatars).Run("-");
            return dir;
        }
        // Solid-colour WebP fixtures, with the actual dimensions of each source.
        var landscape = Import("landscape","UklGRigAAABXRUJQVlA4TBwAAAAvL8E7AAfQ/+x//wMK0jZg6t9+dyL6n9z/+y8o");
        var square = Import("square","UklGRiQAAABXRUJQVlA4TBgAAAAvv8AvAAfQ/+x//wNCgoT/701G9D/tf38=");
        Check(!File.Exists(Under(landscape,"library.json")) && !File.Exists(Under(square,"library.json")),
            "a landscape preview or square GIF frame cannot become a portrait");
        string portrait = Import("portrait","UklGRioAAABXRUJQVlA4TB4AAAAvk8FxAAfQ/+x//wMCkqT//8mI/mf85z//+c//twU=");
        var repaired = Library.Open(portrait);
        Check(repaired.Scenes.Single().Key == "Home/12" && repaired.ThumbnailFile(repaired.Find("Home/12")) != null,
            "portrait-only repair without new Windows performance files");
        Regions.Sync(portrait,cache);
        Check(!Report()["scenes"].Any(x => (bool?)x["missingPortrait"] == true),"portrait repair is idempotent");
        Console.WriteLine("PASS replace lobby preview, reject non-portraits, keep shared portrait and rescan.");
        Console.WriteLine("PASS installed lobby with missing track and no new Windows files.");
        CheckScripts(cache);
        Console.WriteLine("PASS regional merge, alternate performances, source hashes, conflicts and invalid tables.");
    }

    static void CheckScripts(string cache)
    {
        using var tables = new NativeFixture();
        var report = new JObject
        {
            ["scenes"] = new JArray(new JObject { ["installed"] = false,
                ["regions"] = new JArray("jp"), ["prefab"] = "LobbySample" })
        };
        string snapshot = Under(cache, "scripts");
        Directory.CreateDirectory(snapshot);
        Store.Create(snapshot, "candidates.json", Store.Bytes(report));
        Store.Create(tables.Root, "jp-ScenarioBGNameExcel.json", Store.Bytes(JObject.Parse(
            "{'data_list':[{'name':1,'bg_file_name':'SpineBG_LobbySample'}]}")));
        var script = JObject.Parse("{'data_list':[{'bg_name':1,'group_id':7,'script_kr':'#st;[1,1];serial;50;Example','text_jp':'Example','extra':'omit'},"
            + "{'bg_name':2,'group_id':7,'script_kr':'#clearST'}]}");
        string file = Store.Create(tables.Root, "jp-ScenarioScriptExcel_1.json", Store.Bytes(script));
        Check(ScenarioScripts.Sync(snapshot, tables.Root) == 0, "local scenario data");
        string saved = Under(snapshot, "jp-scripts.json");
        var original = NativeFiles.Json(saved);
        Check((string)original["revision"] == "local" && original["scripts"]["LobbySample"].Count() == 2 &&
            (string)original["files"]["ScenarioScriptExcel_1.json"] == Hash(Store.Bytes(script)), "local script provenance");
        var commands = (JArray)original["scripts"]["LobbySample"];
        Check(commands[0]["extra"] == null && (string)commands[0]["text_jp"] == "Example", "retain only layout fields");
        var captions = new Dictionary<string,JObject> { ["subtitles/ja.json"] = new() { ["lines"] = new JArray() } };
        var layout = DialogExport.Layout(new JObject { ["events"] = new JArray() }, captions, [commands, null, null]);
        var show = DialogData.Script(layout["subtitles/ja.json"]).First();
        Check(show.Background == 1 && show.GroupId == 7 && show.Text == "Example", "local table to native layout");
        File.WriteAllText(file, "{");
        Check(ScenarioScripts.Sync(snapshot, tables.Root) == 2 && JToken.DeepEquals(original, NativeFiles.Json(saved)),
            "malformed script must preserve the last valid output");
    }
}
