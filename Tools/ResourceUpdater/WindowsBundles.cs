// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using AssetsTools.NET;
using AssetsTools.NET.Extra;
using System.Text;
using System.Text.RegularExpressions;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools;

// Read only the bundle directory when indexing. Follow serialized-file references
// from the selected lobby prefab, without consulting any running game process.
internal sealed class WindowsBundles
{
    readonly Dictionary<string, string> paths = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> duplicates = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string[]> dependencies = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> prefabs = new(StringComparer.OrdinalIgnoreCase);
    static readonly Regex Prefab = new(@"UILobbyElement/(Lobby[A-Za-z0-9_-]+)\.prefab", RegexOptions.IgnoreCase);
    static readonly Regex Cab = new(@"\ACAB-[0-9a-f]{32}\z");

    internal WindowsBundles(string root, Library baseline = null)
    {
        root = Local(root);
        var roots = new List<string> { root };
        if (Directory.GetParent(root)?.Name == "GameData")
        {
            string preload = Under(Directory.GetParent(root).Parent.FullName, "Preload/Windows");
            if (Directory.Exists(preload)) roots.Add(preload);
        }
        var files = roots.SelectMany(dir => Directory.EnumerateFiles(dir, "*.bundle")).Order(StringComparer.Ordinal).ToArray();
        var ids = new string[files.Length];
        Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = 6 }, i =>
        {
            string file = files[i];
            var name = Path.GetFileName(file);
            var path = Under(Path.GetDirectoryName(file), name);
            try
            {
                using var reader = new AssetsFileReader(path);
                var bundle = new AssetBundleFile();
                bundle.Read(reader);
                string id = bundle.GetFileName(0);
                if (id != null && Cab.IsMatch(id)) ids[i] = id;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or InvalidDataException)
            { /* Unreadable bundles cannot satisfy a dependency. */ }
        });
        for (int i = 0; i < files.Length; i++)
        {
            string id = ids[i];
            if (id == null) continue;
            if (!paths.TryAdd(id, files[i])) duplicates.Add(id);
            if (Path.GetFileName(files[i]).Contains("uilobbyelement", StringComparison.OrdinalIgnoreCase))
                Inspect(id, true);
        }
        int supplied = paths.Count;
        if (baseline != null)
            foreach (var obj in baseline.Current.Objects.Values)
                if (obj.UnityId != null && !paths.ContainsKey(obj.UnityId))
                    paths.Add(obj.UnityId, Under(baseline.Root, obj.Relative));
        Console.WriteLine($"Windows: {supplied} bundles, {prefabs.Count} lobbies, {duplicates.Count} duplicate IDs, {ids.Count(x => x == null)} skipped.");
        Require(prefabs.Count > 0, "未找到 Windows 大厅预制体。");
    }

    string[] Inspect(string id, bool scan = false)
    {
        if (dependencies.TryGetValue(id, out var known)) return known;
        if (!paths.TryGetValue(id, out string path)) throw new InvalidDataException("缺少共享包 " + id);
        var manager = new AssetsManager();
        try
        {
            var bundle = manager.LoadBundleFile(path, true);
            var file = manager.LoadAssetsFileFromBundle(bundle, 0, false).file;
            if (scan)
            {
                file.Reader.Position = 0;
                var text = Encoding.Latin1.GetString(file.Reader.ReadBytes(checked((int)file.Reader.BaseStream.Length)));
                foreach (Match match in Prefab.Matches(text))
                {
                    string prefab = match.Groups[1].Value;
                    if (!prefabs.TryAdd(prefab, id) && prefabs[prefab] != id) prefabs[prefab] = "";
                }
            }
            return dependencies[id] = file.Metadata.Externals.Select(x => Path.GetFileName(x.PathName))
                .Where(x => Cab.IsMatch(x)).Distinct().Order(StringComparer.Ordinal).ToArray();
        }
        finally { manager.UnloadAll(); }
    }

    internal IEnumerable<string> Names => prefabs.Keys;
    internal string FileOf(string id) => paths[id];

    internal string[] Resolve(string name)
    {
        if (!prefabs.TryGetValue(name, out string main) || main.Length == 0)
            throw new InvalidDataException("缺少或无法唯一定位预制体 " + name);
        var seen = new HashSet<string>();
        var ordered = new List<string>();
        var missing = new List<string>();
        void Visit(string id)
        {
            if (!seen.Add(id)) return;
            if (!paths.ContainsKey(id)) return;
            Require(!duplicates.Contains(id), "重复资源标识 " + id);
            foreach (var dep in Inspect(id))
            {
                if (!paths.ContainsKey(dep) && !seen.Contains(dep))
                    missing.Add(Path.GetFileName(paths[id]) + " -> " + dep);
                Visit(dep);
            }
            ordered.Add(id);
        }
        Visit(main);
        Require(missing.Count == 0, "缺少共享包 " + string.Join(", ", missing));
        return ordered.ToArray();
    }
}
