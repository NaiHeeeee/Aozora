// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Tiny, private catalogs. Bad references are injected after writing the real fixture files.
internal sealed class NativeFixture : IDisposable
{
    internal readonly string Root = Directory.CreateTempSubdirectory("Aozora-Native-").FullName;
    internal readonly Dictionary<string, JObject> Documents = new()
    {
        ["assets.json"] = new JObject(),
        ["artwork.json"] = JObject.Parse("{'covers':[],'portraits':[],'schools':[]}"),
        ["music.json"] = JObject.Parse("{'tracks':[]}")
    };
    internal JObject Assets => Documents["assets.json"];
    internal JObject Artwork => Documents["artwork.json"];
    internal JArray Music => (JArray)Documents["music.json"]["tracks"];
    internal string Entry => Path.Combine(Root, "library.json");
    internal string Revision { get; private set; }
    internal string CatalogFile(string name) => Path.GetFullPath(Path.Combine(Root, "catalogs", Revision, name));
    int serial;

    internal static void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception(reason);
    }

    internal static void Reject(Action check, string reason)
    {
        try { check(); }
        catch (Exception e) when (e is InvalidDataException or FileNotFoundException or DirectoryNotFoundException) { return; }
        throw new Exception("Accepted " + reason);
    }

    static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    static string Write(string file, JObject data)
    {
        var bytes = Encoding.UTF8.GetBytes(data.ToString(Formatting.None));
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        File.WriteAllBytes(file, bytes);
        return Digest(bytes);
    }

    internal string Asset(string id, string kind, string contents)
    {
        var bytes = Encoding.UTF8.GetBytes(contents);
        string sha = Digest(bytes);
        var entry = new JObject { ["kind"] = kind, ["sha256"] = sha, ["bytes"] = bytes.Length };
        if (kind == "bundle") entry["unityId"] = "CAB-" + sha.Substring(0, 32);
        Assets.Add(id, entry);
        var (folder, ext) = kind switch
        {
            "bundle" => ("bundles", ".bundle"),
            "image" => ("images", ".png"),
            "audio" => ("audio", ".ogg"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        string path = Path.Combine(Root, "objects", folder, sha.Substring(0, 2), sha + ext);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        if (!File.Exists(path)) File.WriteAllBytes(path, bytes);
        return path;
    }

    internal JObject Scene(string kind, string id = "101")
    {
        if (Assets["main"] == null) Asset("main", "bundle", "main");
        string title = kind == "home" ? "Home" : "Story";
        var scene = new JObject
        {
            ["card"] = new JObject
            {
                ["kind"] = kind, ["id"] = id, ["prefab"] = title,
                ["names"] = new JObject { ["zh"] = title }, ["aliases"] = new JArray(),
                ["portraits"] = new JArray(), ["school"] = 0, ["club"] = 0
            },
            ["main"] = "main", ["dependencies"] = new JArray(), ["additional"] = new JArray()
        };
        Documents.Add($"scenes/{kind}/{id}/scene.json", scene);
        return scene;
    }

    internal void Publish(Action<JObject> editIndex = null, string revision = null)
    {
        Revision = revision ?? "r" + ++serial;
        var files = new JObject();
        var cards = new JArray();
        foreach (var (path, data) in Documents)
        {
            files.Add(path, Write(CatalogFile(path), data));
            if (path.EndsWith("/scene.json", StringComparison.Ordinal)) cards.Add(data["card"].DeepClone());
        }
        var index = new JObject { ["scenes"] = cards, ["files"] = files };
        editIndex?.Invoke(index);
        string hash = Write(CatalogFile("index.json"), index);
        Write(Entry, new JObject { ["format"] = 1, ["revision"] = Revision, ["indexSha256"] = hash });
    }

    public void Dispose() => Directory.Delete(Root, true);
}
