// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;
using System.Threading;
using LumaDeck;
using Newtonsoft.Json.Linq;
using static NativeFixture;

internal static class LibraryCheckTests
{
    public static void Run()
    {
        var meter = new ReadMeter();
        var counter = new LibraryCheck.Progress("a", 0, 2, 0, 3000, ReadPhase.Files);
        meter.Report(counter);
        meter.Sample(10);
        Check(!meter.Sampled && meter.RemainingSeconds == null, "Do not predict before reading");
        counter.Read(500);
        meter.Sample(10.5);
        Check(meter.PerSecond == 1000 && meter.RemainingSeconds == 3, "Byte rate and round remaining time up");
        meter.Report(new LibraryCheck.Progress("b", 1, 2, 1000, 3000, ReadPhase.Files));
        meter.Sample(11);
        Check(meter.PerSecond == 1000 && meter.RemainingSeconds == 2, "Maintain speed across files");
        meter.Sample(13.1);
        Check(meter.Sampled && meter.PerSecond == 0 && meter.RemainingSeconds == null, "Clear stale estimate after stall");
        meter.Report(new LibraryCheck.Progress("item", 0, 8, phase: ReadPhase.Compare));
        meter.Sample(14);
        Check(!meter.Sampled && meter.RemainingSeconds == null, "No stale time on new stage");
        meter.Report(new LibraryCheck.Progress("item", 2, 8, phase: ReadPhase.Compare));
        meter.Sample(15);
        Check(meter.PerSecond == 2 && meter.RemainingSeconds == 3, "Item rate for scene checks");
        meter.Report(new LibraryCheck.Progress("resources.json", 0, 0, phase: ReadPhase.Feed));
        meter.Sample(16);
        meter.Current.Read(2048);
        meter.Sample(16.5);
        Check(meter.PerSecond == 4096 && meter.RemainingSeconds == null, "Unknown length reports read rate only");
        meter.Report(new LibraryCheck.Progress("fast", 0, 1, 0, 2000, ReadPhase.LocalFiles));
        meter.Sample(17);
        meter.Current.Read(1000);
        meter.Sample(17.05);
        Check(meter.PerSecond > 0 && meter.RemainingSeconds == 1, "Short check has a live reading");
        meter.Current.Read(1000);
        meter.Sample(17.06);
        Check(meter.RemainingSeconds == null, "Complete reads clear the last estimate immediately");
        Console.WriteLine("PASS live byte and item rates, rounded ETA, stalls, phase resets and unknown lengths.");

        using var f = new NativeFixture();
        f.Scene("home")["dependencies"] = new JArray("shared");
        f.Scene("scenario")["additional"] = new JArray("shared");
        string shared = f.Asset("shared", "bundle", "shared");
        string voice = f.Asset("line", "audio", "voice");
        f.Asset("copy", "audio", "voice");
        string music = f.Asset("song", "audio", "music");
        f.Music.Add(JObject.Parse("{'id':'5','title':'Track','asset':'song','gain':1,'loopStart':0,'loopEnd':0}"));
        f.Documents["scenes/scenario/101/scene.json"]["music"] = "5";
        f.Documents["scenes/home/101/dialogue.json"] = JObject.Parse(
            "{'events':[{'id':'a','group':1,'line':1}],'actions':[]}");
        f.Documents["scenes/home/101/voices/gl.json"] = JObject.Parse(
            "{'clips':[{'event':'a','cue':'one','asset':'line'}]}");
        f.Publish();
        var previous = Library.Open(f.Root);
        string oldIndex = f.CatalogFile("index.json");
        f.Publish();
        File.AppendAllText(oldIndex, " ");
        string spare = Path.Combine(f.Root, "objects", "spare");
        File.WriteAllText(spare, "untouched");

        LibraryCheck Run() => LibraryCheck.Run(f.Root, default);
        void Failure(LibraryIssue issue, string detail)
        {
            var failure = Run();
            Check(!failure.Passed && failure.Issue == issue && failure.Detail.Contains(detail),
                $"Expected {issue} {detail}, received {failure.Issue} {failure.Detail}");
        }

        int last = -1, scenes = 0, files = 0;
        LibraryCheck.Progress reading = null;
        var result = LibraryCheck.Run(f.Root, default, (done, total) =>
            Check(total == 4 && ++last == done, "Shared references counted once"), status =>
        {
            Check(!string.IsNullOrEmpty(status.Current), "Current scene or file");
            if (status.TotalBytes == 0)
                Check(status.Done == scenes++ && status.Total == 2, "Scene verification progress");
            else
            {
                Check(status.Done == files++ && status.Total == 4 && status.Bytes == (reading?.Bytes ?? 0),
                    "File progress is continuous across distinct objects");
                reading = status;
            }
        });
        Check(scenes == 2 && files == 4 && reading.Bytes == reading.TotalBytes &&
            reading.TotalBytes == 4 + 6 + 5 + 5, "Read exactly the four unique files");
        Check(result.Passed && result.SceneCount == 2 && result.ObjectCount == 4 && last == 4 &&
            result.Revision == "r2" && previous.RevisionId == "r1", "Verify current revision without switching playback");

        foreach (int stop in new[] { 0, 1, 4 })
        {
            using var cancel = new CancellationTokenSource();
            try
            {
                LibraryCheck.Run(f.Root, cancel.Token, (done, _) => { if (done == stop) cancel.Cancel(); });
                throw new Exception("Cancellation was ignored");
            }
            catch (OperationCanceledException e) when (e.CancellationToken == cancel.Token) { }
        }

        File.WriteAllText(voice, "x");
        Failure(LibraryIssue.Object, "Home/101");
        File.WriteAllText(voice, "voice");
        File.WriteAllText(music, "MUSIC");
        Failure(LibraryIssue.Object, Path.GetFileName(music));
        File.WriteAllText(music, "music");
        File.WriteAllText(shared, "SHARED");
        Failure(LibraryIssue.Object, Path.GetFileName(shared));
        File.WriteAllText(shared, "shared");

        var changed = LibraryCheck.Run(f.Root, default, (done, total) => { if (done == total) f.Publish(); });
        Check(changed.Issue == LibraryIssue.Changed && changed.Revision == "r2" && Run().Revision == "r3",
            "Do not report success for a superseded revision");
        File.AppendAllText(f.CatalogFile("scenes/home/101/voices/gl.json"), " ");
        Failure(LibraryIssue.Contents, "gl.json");
        f.Publish(index => index["files"]["../outside.json"] = new string('0', 64));
        Failure(LibraryIssue.EntryOrIndex, "../outside.json");
        f.Publish();
        File.AppendAllText(f.CatalogFile("index.json"), " ");
        Failure(LibraryIssue.EntryOrIndex, "index.json");
        Check(LibraryCheck.Run(".", default).Issue == LibraryIssue.EntryOrIndex, "Relative root");
        Check(File.ReadAllText(spare) == "untouched" && File.ReadAllText(oldIndex).EndsWith(" "),
            "Old revisions and unreferenced files are untouched");
    }
}
