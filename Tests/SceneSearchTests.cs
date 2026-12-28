// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System.Linq;
using LumaDeck;
using Newtonsoft.Json.Linq;
using static NativeFixture;

internal static class SceneSearchTests
{
    public static void Run(string source)
    {
        using var fixture = new NativeFixture();
        CheckFixture(fixture);
        if (!string.IsNullOrWhiteSpace(source)) CheckCatalog(Library.Open(source));
    }

    internal static void CheckFixture(NativeFixture f)
    {
        var card = f.Scene("home")["card"];
        card["names"] = JObject.Parse("{'zh':'双人','en':'Zulu','ja':'ふたり','ko':'두 명'}");
        card["aliases"] = new JArray("二人組");
        card["developer"] = "PairDev";
        card["school"] = 4;
        card["club"] = 9;
        f.Scene("scenario");
        f.Scene("scenario", "7100000091");
        var second = f.Scene("home", "102")["card"];
        second["names"]["en"] = "Alpha";
        second["school"] = 3;
        second["club"] = 9;
        var third = f.Scene("home", "103")["card"];
        third["names"]["en"] = "Beta";
        third["school"] = 4;
        third["club"] = 1;
        f.Publish();
        var library = Library.Open(f.Root);
        bool Favorite(SceneInfo scene) => scene.Key == "Home/103" || scene.Key == "Scenario/101";
        SceneInfo[] All(string query = "", int order = 0) => SceneSearch.Filter(library, SceneScope.All, query, "zh", order: order);
        SceneInfo[] Homes(int order) => SceneSearch.Filter(library, SceneScope.Home, "", "en", order: order);
        static string Keys(SceneInfo[] items) => string.Join(" ", items.Select(s => s.Key));

        Check(Keys(All("101")) == "Home/101 Scenario/101", "Same number across categories");
        foreach (string query in new[] { " 二人組 ", "pairdev", "双人", "ふたり", "두 명", "zULu" })
            Check(All(query).Single().Key == "Home/101", "Cross-language or alias query " + query);
        Check(All("00000091").Single().Key == "Scenario/7100000091", "Partial long ID");
        Check(Keys(SceneSearch.Filter(library, SceneScope.All, " ", "zh", Favorite, 4, 9, 5)) ==
            "Home/103 Scenario/101", "Favorites span categories despite stale home filters");
        Check(SceneSearch.Filter(library, SceneScope.Scenario, "101", "zh", Favorite, 4, 9, 6).Single().Key ==
            "Scenario/101", "Story search with favorites");
        Check(SceneSearch.Filter(library, SceneScope.Home, "", "zh", Favorite, 4, 9).Length == 0,
            "Favorite must also satisfy both filters");
        Check(SceneSearch.Filter(library, SceneScope.Home, "", "zh", school: 4, club: 9).Single().Key ==
            "Home/101", "Combined school and club");
        Check(Keys(Homes(1)) == "Home/102 Home/103 Home/101" && Keys(Homes(2)) == "Home/101 Home/103 Home/102",
            "Localized name order");
        Check(Keys(All(order: 3)) == "Home/101 Scenario/101 Home/102 Home/103 Scenario/7100000091" &&
            Keys(All(order: 4)) == "Scenario/7100000091 Home/103 Home/102 Home/101 Scenario/101", "Stable 64-bit ID order");
        Check(Keys(Homes(5)) == "Home/102 Home/101 Home/103" && Keys(Homes(6)) == "Home/103 Home/101 Home/102",
            "Stable school and club order");

        var anchor = All()[3];
        Check(anchor.Key == "Scenario/101", "Original catalog order");
        f.Scene("home", "100");
        f.Publish();
        library.RefreshScenes();
        var updated = All();
        Check(SceneSearch.Locate(updated, anchor.Key, 3) == 4 && updated[4] != anchor,
            "Rebind a moved story by full key after refresh");
        f.Documents.Remove("scenes/scenario/101/scene.json");
        f.Publish();
        library.RefreshScenes();
        updated = All();
        Check(SceneSearch.Locate(updated, anchor.Key, 2) == 2 && SceneSearch.Locate(updated, anchor.Key, 99) == 4 &&
            SceneSearch.Locate(updated, null, -2) == 0, "Missing anchor uses bounded index, not same-numbered home");
        Check(SceneSearch.Locate(All("missing"), anchor.Key) == -1, "No selection for empty results");
    }

    internal static void CheckCatalog(Library library)
    {
        var all = SceneSearch.Filter(library, SceneScope.All, "", "zh");
        Check(all.SequenceEqual(library.Scenes), "All scenes in catalog order");
        Check(SceneSearch.Filter(library, SceneScope.Home, "", "zh").SequenceEqual(all.Where(s => !s.Scenario)) &&
            SceneSearch.Filter(library, SceneScope.Scenario, "", "zh").SequenceEqual(all.Where(s => s.Scenario)),
            "Home and story filters preserve order");
        foreach (var scene in all)
        {
            Check(scene.Matches(scene.Id.ToString()) && scene.Matches(scene.Prefab), "ID and prefab search " + scene.Key);
            if (!scene.Scenario)
                Check(SceneSearch.Filter(library, SceneScope.Home, scene.Prefab, "ja",
                    school: scene.School, club: scene.Club).Contains(scene), "Combined filters " + scene.Key);
        }
    }
}
