// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.IO;
using LumaDeck;
using Newtonsoft.Json.Linq;

internal static class StartupMediaTests
{
    public static void Run()
    {
        string root = Directory.CreateTempSubdirectory("Aozora-Startup-").FullName;
        try
        {
            string profile = Directory.CreateDirectory(Path.Combine(root, "profile")).FullName;
            string media = Directory.CreateDirectory(Path.Combine(root, "自定义 media")).FullName;
            string config = Path.Combine(profile, "startup.json");
            int checks = 0;
            void Expect(string video, string audio, string reason, string folder = null)
            {
                if (Library.PersonalMedia(folder ?? profile) != (video, audio)) throw new Exception("Startup media: " + reason);
                checks++;
            }
            string EmptyFile(string name)
            {
                string path = Path.Combine(media, name);
                using var file = File.Open(path, FileMode.CreateNew, FileAccess.Write);
                return path;
            }
            void Write(JToken video, JToken audio) => File.WriteAllText(config,
                new JObject { ["video"] = video, ["audio"] = audio }.ToString());

            Expect(null, null, "missing configuration");
            // User-selected local files may live outside the profile directory.
            string movie = EmptyFile("开场 1.MP4");
            string sound = EmptyFile("音轨 1.ogg");
            string entry = "\"video\":" + new JValue(movie).ToString(Newtonsoft.Json.Formatting.None);
            foreach (string invalid in new[] { "{", "[]", "{}", "{" + entry + "} {}", "{" + entry + "," + entry + "}" })
            {
                File.WriteAllText(config, invalid);
                Expect(null, null, "invalid or empty configuration");
            }
            Write(movie, sound);
            Expect(movie, sound, "absolute paths outside the profile");
            string legacy = Directory.CreateDirectory(Path.Combine(root, "OtherApp")).FullName;
            File.Copy(config, Path.Combine(legacy, "startup.json"));
            if (Library.StartupMediaIn(root) != (null, null)) throw new Exception("Unrelated intro inherited");
            string current = Directory.CreateDirectory(Path.Combine(root, Library.ProfileName)).FullName;
            string custom = Path.Combine(current, "startup.json");
            File.WriteAllText(custom, new JObject { ["audio"] = sound }.ToString());
            if (Library.StartupMediaIn(root) != (null, sound)) throw new Exception("Wrong profile");
            File.WriteAllText(custom, "{}");
            if (Library.StartupMediaIn(root) != (null, null)) throw new Exception("Disabled intro inherited");
            checks += 3;
            Expect(null, null, "no fallback to another profile", media);
            foreach (string ext in new[] { "mp4", "m4v", "mov", "wmv", "WEBM" })
            {
                string path = EmptyFile("intro." + ext);
                Write(path, sound);
                Expect(path, sound, ext);
            }
            foreach (string ext in new[] { "wav", "OGG", "mp3" })
            {
                string path = EmptyFile("intro." + ext);
                Write(movie, path);
                Expect(movie, path, ext);
            }

            string directory = Directory.CreateDirectory(Path.Combine(media, "folder.mp4")).FullName;
            foreach (string invalid in new[] { "", "intro.mp4", Path.GetRelativePath(profile, movie), @"..\intro.mp4",
                Path.Combine(media, "missing.mp4"), sound, directory, new Uri(movie).AbsoluteUri, movie + "\n",
                movie + ":stream.mp4", @"\\.\pipe\file.mp4", EmptyFile("intro.avi") })
            {
                Write(invalid, sound);
                Expect(null, sound, "invalid video " + invalid);
            }
            foreach (string invalid in new[] { movie, EmptyFile("intro.aac"), Path.GetRelativePath(profile, sound),
                Path.Combine(media, "missing.wav"), "https://invalid.example/intro.wav" })
            {
                Write(movie, invalid);
                Expect(movie, null, "invalid audio " + invalid);
            }
            Write(new JArray(), sound);
            Expect(null, sound, "non-string video");
            Write(movie, new JObject { ["File_Name"] = sound });
            Expect(movie, null, "unsupported audio specification");
            File.WriteAllText(config, new JObject { ["audio"] = sound }.ToString());
            Expect(null, sound, "absent video");
            File.WriteAllText(config, new JObject { ["video"] = movie }.ToString());
            Expect(movie, null, "absent audio");

            try
            {
                var link = File.CreateSymbolicLink(Path.Combine(profile, "linked.mp4"), movie);
                Write(link.FullName, sound);
                Expect(null, sound, "linked media file");
                var folder = Directory.CreateSymbolicLink(Path.Combine(profile, "media"), media);
                Write(movie, Path.Combine(folder.FullName, Path.GetFileName(sound)));
                Expect(movie, null, "linked media folder");
                Write(movie, sound);
                string other = Directory.CreateDirectory(Path.Combine(root, "other")).FullName;
                File.CreateSymbolicLink(Path.Combine(other, "startup.json"), config);
                Expect(null, null, "linked configuration", other);
            }
            catch (Exception ex) when (OperatingSystem.IsWindows() && (ex.HResult & 0xffff) == 1314)
            {
                Console.WriteLine("Startup media link checks skipped: no symbolic link privilege.");
            }
            Console.WriteLine($"Startup media verified, {checks} checks");
        }
        finally { Directory.Delete(root, true); }
    }
}
