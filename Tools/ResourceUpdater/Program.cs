// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using LumaDeck.Tools;
using LumaDeck;
using static LumaDeck.NativeFiles;

string Feed(string path) => path.Contains("://", StringComparison.Ordinal) ? path : Local(path);

try
{
    switch (args)
    {
        case ["check" or "install" or "verify-demo", var target, var feed, .. var keys]:
            bool demo = args[0] == "verify-demo";
            if (demo) SourceInventory.Fresh(Local(target));
            var plan = ResourceUpdate.Read(target, Feed(feed), "", ResourceUpdate.PublicKey, default,
                keys.Length == 1 ? keys[0] : null, demo);
            Require(!demo || plan.TestOnly, "传输测试仅接受测试目录。");
            var chosen = (keys.Length == 0 ? plan.Items : keys.SelectMany(plan.ChangesFor))
                .Where(i => i.Available).Distinct().ToArray();
            Console.WriteLine($"version={plan.Version} testOnly={plan.TestOnly} current={plan.CurrentCount} selected={chosen.Length} bytes={plan.Bytes(chosen)} space={plan.RequiredSpace(chosen)}");
            foreach (var row in plan.Items)
                Console.WriteLine($"{row.Key}\t{row.Name}\t{row.Problem ?? (row.IsNew ? "new" : "update")}");
            if (args[0] == "check") return 0;
            Require(!demo || chosen.Length > 0, "缺少测试条目。");
            Require(keys.All(k => plan.CatalogItems.Any(i => i.Key == k)), "场景不在本次发布中。");
            if (chosen.Length == 0) return plan.Items.Any(i => !i.Available) ? 2 : 0;
            var result = plan.Apply(chosen, default);
            Console.WriteLine($"installed={result.Installed.Count} failed={result.Failed.Count} revision={result.Revision}");
            foreach (var failure in result.Failed) Console.Error.WriteLine(failure.Key + "\t" + failure.Value);
            return result.Failed.Count == 0 && plan.Items.All(i => i.Available || keys.Length > 0 && !keys.Contains(i.Key)) ? 0 : 2;
        case ["export", var releasePath, var folder, .. var selected]:
            using (var key = Signing.Publisher(false)) PackBuilder.Export(releasePath, folder, selected, key);
            break;
        case ["init-key"]:
            using (var rsa = Signing.Publisher(true)) Console.WriteLine(Signing.Modulus(rsa));
            break;
        case ["demo", var destination, var demoOutput, var sampleVersion]:
            using (var key = Signing.Publisher(false))
            {
                PackBuilder.Demo(destination, long.Parse(sampleVersion));
                PackBuilder.Build(Library.Open(destination), demoOutput, long.Parse(sampleVersion), key, test: true);
            }
            break;
        case ["pack-scenes", var sceneLibrary, var feedPath, var version, .. var scenes]:
            using (var key = Signing.Publisher(false))
                PackBuilder.Build(Library.Open(sceneLibrary), feedPath, long.Parse(version), key, selected: scenes);
            break;
        case ["pack", var from, var release, var number, .. var options] when options.Length <= 2:
            using (var key = Signing.Publisher(false))
                PackBuilder.Build(Library.Open(from), release, long.Parse(number), key,
                    options.Length > 0 ? Library.Open(options[0]) : null, provenance: options.ElementAtOrDefault(1));
            break;
        case ["prepare", var original, var metadata, var path, var output, var projects, var previews]:
            new Prepare(original, metadata, output, projects, previews).Run(path);
            break;
        case ["sync", var library, var cache]:
            return Regions.Sync(library, cache);
        case ["scripts", var snapshot, var tables]:
            return ScenarioScripts.Sync(snapshot, tables);
        case ["inspect", var root, var source, .. var requested]:
            var baseline = Library.Open(source, allowEmpty: true);
            var windows = new WindowsBundles(root, baseline);
            var known = baseline.Scenes.Select(x => x.Prefab).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var names = requested.Length == 0 ? windows.Names.Where(x => !known.Contains(x)) :
                requested.Distinct(StringComparer.OrdinalIgnoreCase);
            bool incomplete = false;
            foreach (var name in names.Order())
            {
                try
                {
                    Require(windows.Names.Contains(name, StringComparer.OrdinalIgnoreCase), "缺少 Windows 大厅预制体");
                    var ids = windows.Resolve(name);
                    if (requested.Length != 0)
                        foreach (var dep in ids) Console.WriteLine($"{name}\t{dep}\t{Path.GetFileName(windows.FileOf(dep))}");
                    Console.WriteLine($"{name}\t{ids.Length}\t{ids.Sum(x => new FileInfo(windows.FileOf(x)).Length)}");
                }
                catch (InvalidDataException e) { Console.Error.WriteLine($"{name}: {e.Message}"); incomplete = true; }
            }
            return incomplete && requested.Length > 0 ? 2 : 0;
        default: throw new ArgumentException("ResourceUpdater sync LIBRARY CACHE | scripts CACHE TABLES | inspect WINDOWS LIBRARY [PREFAB...] | prepare LIBRARY CACHE WINDOWS OUT PROJECTS THUMBNAILS | init-key | pack LIBRARY RELEASE VERSION [BASELINE [SOURCES]] | pack-scenes LIBRARY RELEASE VERSION KEY... | export RELEASE OUT [KEY...] | check|install LIBRARY FEED [KEY...] | demo SAMPLE RELEASE VERSION | verify-demo NEW_FOLDER FEED");
    }
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
