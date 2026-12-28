// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LumaDeck;
using LumaDeck.Tools;
using static NativeFixture;

internal static class PublicationTests
{
    static SortedDictionary<string, byte[]> Files(NativeFixture f) =>
        new(f.Documents.ToDictionary(p => p.Key, p => Store.Bytes(p.Value)), StringComparer.Ordinal);

    static void Blocked(Action change)
    {
        try { change(); }
        catch (Exception e) when (e.GetBaseException() is IOException or UnauthorizedAccessException) { return; }
        throw new Exception("Publication ignored a file lock");
    }

    static void EmptyLibrary()
    {
        using var area = new NativeFixture();
        using var donor = new NativeFixture();
        var root = Path.Combine(area.Root, "new library");
        var library = Store.Initialize(root);
        Check(library.Scenes.Count == 0 && library.Current.Objects.Count == 0, "Initial native catalog must be empty");
        library.VerifyAll(default);
        var before = File.ReadAllBytes(Path.Combine(root, "library.json"));
        Reject(() => Store.Initialize(root), "initialize over an existing library");
        Reject(() => Store.Initialize(donor.Root), "initialize over a preexisting empty directory");
        Check(!Directory.EnumerateFileSystemEntries(donor.Root).Any() &&
            File.ReadAllBytes(Path.Combine(root, "library.json")).SequenceEqual(before), "Existing paths changed");
        Reject(() => Library.Open(root), "strict open accepted empty library");
        Check(Store.Reindex(root, library.RevisionId).Scenes.Count == 0, "Empty catalog reindex");
        var empty = Files(donor);
        Reject(() => Store.Publish(root, "empty", Files(donor), library.Current, allowEmpty: true),
            "empty publication on an existing catalog");
        donor.Scene("home");
        donor.Publish();
        new Maintenance(root).Import("first", donor.CatalogFile("scenes/home/101/scene.json"));
        var live = Library.Open(root);
        Check(live.Scenes.Single().Key == "Home/101", "First import");
        Reject(() => Store.Publish(root, "cleared", empty, live.Current, allowEmpty: true), "clear populated catalog");
        Reject(() => Store.Activate(root, library.RevisionId), "rollback to empty catalog");
        Check(Library.Open(root).RevisionId == "first", "Former selection changed");
        new Maintenance(root).Unused();
    }

    internal static void Run()
    {
        EmptyLibrary();
        using var f = new NativeFixture();
        string root = f.Root;
        var scene = f.Scene("home");
        f.Scene("scenario", "7100000091");
        Reject(() => Store.Activate(root, "one"), "rollback in an unrelated folder");
        Reject(() => Store.Reindex(root, "one"), "reindex in an unrelated folder");
        Check(!File.Exists(Path.Combine(root, ".publish.lock")), "Unexpected lock outside a library");
        Store.Publish(root, "one", Files(f), null);
        var live = Library.Open(root);
        var first = live.Current;
        byte[] original = File.ReadAllBytes(f.Entry);
        void Unchanged()
        {
            Check(File.ReadAllBytes(f.Entry).SequenceEqual(original), "Entry changed on failure");
            Library.Open(root).VerifyAll(default);
        }

        string index = Path.Combine(root, "catalogs", "one", "index.json");
        byte[] recorded = File.ReadAllBytes(index);
        File.Move(index, Path.Combine(root, "original-index.json"));
        Reject(() => Library.Open(root), "missing index");
        Store.Reindex(root, "one");
        Check(File.ReadAllBytes(index).SequenceEqual(recorded), "Recovered index differs");
        File.WriteAllText(index, "broken");
        Store.Reindex(root, "one");
        Store.Reindex(root, "one");
        Check(File.ReadAllText(Directory.GetFiles(root, "index-one-*.bak").Single()) == "broken", "Corrupt index not preserved");
        Unchanged();

        string truncated = Path.Combine(root, "truncated.ogg");
        var head = new byte[59];
        System.Text.Encoding.ASCII.GetBytes("OggS").CopyTo(head, 0);
        head[5] = 2;
        head[26] = 1;
        head[27] = 30;
        System.Text.Encoding.ASCII.GetBytes("\u0001vorbis").CopyTo(head, 28);
        head[39] = 1;
        File.WriteAllBytes(truncated, head);
        Reject(() => AudioCheck.Decode(truncated), "Vorbis header without audio");

        Store.CheckSpace(100, 100);
        Reject(() => Store.CheckSpace(101, 100), "insufficient space");
        Reject(() => SourceInventory.Separate(root, Path.Combine(root, "outputs")), "nested destination");
        Reject(() => SourceInventory.Separate(Path.Combine(root, "data"), root), "input nested in output");
        Reject(() => Store.Publish(root, "../outside", Files(f), first), "relative revision");
        Reject(() => Store.Publish(root, "one", Files(f), first), "overwriting an existing catalog");
        var incomplete = Files(f);
        incomplete.Remove("scenes/scenario/7100000091/scene.json");
        Reject(() => Store.Publish(root, "missing", incomplete, first), "lost scene");
        var duplicate = Files(f);
        duplicate.Add("scenes/home/102/scene.json", duplicate["scenes/home/101/scene.json"]);
        Reject(() => Store.Publish(root, "wrong", duplicate, first), "scene filed under another id");
        scene["main"] = "missing";
        Reject(() => Store.Publish(root, "dangling", Files(f), first), "missing object id");
        scene["main"] = "main";
        Check(!Directory.Exists(Path.Combine(root, "catalogs", "dangling")), "Failed candidate reserved its revision");
        Unchanged();

        using (File.Open(Path.Combine(root, ".publish.lock"), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Blocked(() => Store.Publish(root, "busy", Files(f), first));
        Check(!Directory.Exists(Path.Combine(root, "catalogs", "busy")), "Concurrent writer created a partial catalog");
        using (File.Open(live.Bundles(live.Scenes[0]).Single(), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Blocked(() => Store.Publish(root, "locked", Files(f), first));
        Unchanged();

        // Deny replacement after candidate verification and before the entry swap.
        scene["card"]["names"]["zh"] = "Second";
        if (OperatingSystem.IsWindows())
        {
            using (File.Open(f.Entry, FileMode.Open, FileAccess.Read, FileShare.Read))
                Blocked(() => Store.Publish(root, "stopped", Files(f), first));
            Check(File.Exists(Path.Combine(root, "receipts", "stopped.json")), "Interruption before verification");
            Unchanged();
        }

        using (var draft = new NativeFixture())
        {
            var maint = new Maintenance(root);
            string pathToDraft = Path.Combine(draft.Root, "draft");
            maint.Draft(pathToDraft);
            string table = Path.Combine(pathToDraft, "assets.json");
            var assets = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(table));
            assets["main"]["unityId"] = "CAB-" + new string('0', 32);
            File.WriteAllBytes(table, Store.Bytes(assets));
            Reject(() => maint.Publish(pathToDraft, "two"), "changed CAB of an existing hash");
            Unchanged();
        }

        Store.Publish(root, "two", Files(f), first);
        Check(Library.Open(root).Scenes[0].Name == "Second" && live.Scenes[0].Name == "Home", "Immutable reader snapshot");
        Reject(() => Store.Publish(root, "stale", Files(f), first), "stale base");
        var prepared = live.PrepareRefresh(false);
        Store.Activate(root, "one");
        Reject(() => live.ApplyRefresh(prepared), "stale background refresh");
        Unchanged();

        string path = Path.Combine(root, "catalogs", "two", "scenes", "home", "101", "scene.json");
        byte[] damaged = File.ReadAllBytes(path);
        damaged[damaged.Length / 2] ^= 1;
        File.WriteAllBytes(path, damaged);
        Reject(() => Store.Activate(root, "two"), "damaged rollback target");
        string nextIndex = Path.Combine(root, "catalogs", "two", "index.json");
        File.WriteAllText(nextIndex, "damaged");
        Reject(() => Store.Reindex(root, "two"), "rebuilding from changed manifests");
        Check(File.ReadAllText(nextIndex) == "damaged", "Repaired a changed revision");
        Unchanged();
        File.WriteAllText(f.Entry, "{");
        Reject(() => Library.Open(root), "truncated pointer");
        Store.Activate(root, "one");
        Unchanged();
        Console.WriteLine("Native publication checks passed: space guard, locks, interrupted switch, stale writer, rollback, reindex.");
    }
}
