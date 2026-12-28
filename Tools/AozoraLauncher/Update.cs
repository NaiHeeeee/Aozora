// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

// Runs from a private staging directory so the current runtime can be replaced after exit.
// Compiled with the Windows .NET Framework compiler by Pack.ps1.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

internal static class Update
{
    const string Runtime = @"Resources\Runtime";
    const string Player = Runtime + @"\Aozora.exe";
    // Library.txt, external libraries, settings and any other top-level files remain in place.
    static readonly string[] Parts = { "Aozora.exe", Runtime, @"Resources\Docs", @"Resources\Notices",
        "LICENSE", "THIRD-PARTY-LICENSES.txt" };

    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    static void Normal(string path)
    {
        Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0, "Unexpected link: " + path);
    }

    static void Extract(string stage, string hash, string version, string edition)
    {
        string target = Path.Combine(stage, "new");
        Require(!Directory.Exists(target), "Staging directory already used.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long remaining = 1024L * 1024 * 1024;
        using (var input = File.OpenRead(Path.Combine(stage, "package.zip")))
        {
            using (var sha = SHA256.Create())
                Require(BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "").ToLowerInvariant() == hash, "SHA-256 mismatch.");
            input.Position = 0;
            using (var zip = new ZipArchive(input, ZipArchiveMode.Read))
            {
                Require(zip.Entries.Count <= 4096, "Too many files.");
                var buffer = new byte[65536];
                foreach (var entry in zip.Entries)
                {
                    string name = entry.FullName;
                    Require(seen.Add(name) && (name == "Aozora.exe" || name == "LICENSE" || name == "THIRD-PARTY-LICENSES.txt" ||
                        name == "Resources/Library.txt" || name.StartsWith("Resources/Runtime/", StringComparison.Ordinal) ||
                        name.StartsWith("Resources/Docs/", StringComparison.Ordinal) || name.StartsWith("Resources/Notices/", StringComparison.Ordinal)),
                        "Unexpected file: " + name);
                    foreach (var part in name.Split('/'))
                        Require(part.Length > 0 && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                            part.TrimEnd(' ', '.') == part && !Regex.IsMatch(part, @"^(CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(\.|$)", RegexOptions.IgnoreCase),
                            "Invalid package path.");
                    if (name == "Resources/Library.txt")
                    {
                        Require(entry.Length == 0, "Package contains a private library path.");
                        continue;
                    }
                    Require(entry.Length >= 0 && entry.Length <= remaining, "Package too large.");
                    remaining -= entry.Length;
                    string file = Path.GetFullPath(Path.Combine(target, name));
                    Require(file.StartsWith(target + @"\", StringComparison.OrdinalIgnoreCase), "Invalid destination.");
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    using (var source = entry.Open())
                    using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        long left = entry.Length;
                        int n;
                        while ((n = source.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            Require((left -= n) >= 0, "Unexpected file length.");
                            output.Write(buffer, 0, n);
                        }
                        Require(left == 0, "Truncated file.");
                    }
                }
            }
        }
        foreach (var part in Parts) Normal(Path.Combine(target, part));
        foreach (var file in new[] { "Aozora.exe", Player, Runtime + @"\UnityPlayer.dll", Runtime + @"\AozoraUpdate.exe",
            Runtime + @"\Aozora_Data\Managed\LumaDeck.Core.dll", Runtime + @"\Aozora_Data\Managed\Assembly-CSharp.dll",
            @"Resources\Docs\Aozora.md", @"Resources\Notices\THIRD-PARTY.md" })
            Require(new FileInfo(Path.Combine(target, file)).Length > 0, "Missing program file: " + file);
        Require(File.ReadAllText(Path.Combine(target, Runtime, "Aozora.version")) == "Aozora Windows-x64 " + edition + " " + version,
            "Unexpected program version.");
        Require(File.Exists(Path.Combine(target, Runtime, @"Aozora_Data\Managed\Aozora.SpineUnity.dll")) == (edition == "Spine"),
            "Wrong playback edition.");
        Require(File.ReadAllText(Path.Combine(target, Runtime, @"Aozora_Data\app.info")) == "Aozora Desktop\n晴窗 Aozora",
            "Not a portable Aozora player.");
    }

    static void Move(string from, string to)
    {
        if (Directory.Exists(from)) Directory.Move(from, to);
        else File.Move(from, to);
    }

    static void Start(string root, bool restored = false)
    {
        using (var player = Process.Start(new ProcessStartInfo(Path.Combine(root, Player), restored ? "--update-rollback" : "") {
            WorkingDirectory = root, UseShellExecute = false }))
            Require(player != null && (!player.WaitForExit(4000) || player.ExitCode == 0), "Player startup failed.");
    }

    static void Apply(string root, string stage)
    {
        string backup = Path.Combine(stage, "previous");
        Directory.CreateDirectory(Path.Combine(backup, "Resources"));
        var undo = new Stack<Action>();
        try
        {
            foreach (var part in Parts)
            {
                string live = Path.Combine(root, part), old = Path.Combine(backup, part);
                Move(live, old);
                undo.Push(delegate { Move(old, live); });
            }
            foreach (var part in Parts)
            {
                string fresh = Path.Combine(stage, "new", part), live = Path.Combine(root, part);
                Move(fresh, live);
                undo.Push(delegate { Move(live, fresh); });
            }
            Start(root);
        }
        catch
        {
            Exception failure = null;
            while (undo.Count != 0)
            {
                try { undo.Pop()(); }
                catch (Exception error) { failure = failure ?? error; }
            }
            if (failure != null) throw new IOException("Incomplete rollback: " + failure.Message, failure);
            File.WriteAllText(Path.Combine(stage, "rolled-back"), "");
            Start(root, true);
            throw;
        }
    }

    static int Main(string[] args)
    {
        string stage = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        if (args.Length != 4 || !Regex.IsMatch(Path.GetFileName(stage), @"\A\.aozora-update-[0-9a-f]{32}\z")) return 1;
        try
        {
            string root = Path.GetDirectoryName(stage);
            Normal(root);
            Normal(stage);
            Normal(Path.Combine(root, "Resources"));
            foreach (var part in Parts) Normal(Path.Combine(root, part));
            Require(args[3] == "Spine" || args[3] == "Base", "Unknown edition.");
            Require(File.ReadAllText(Path.Combine(root, Runtime, "Aozora.version"))
                .StartsWith("Aozora Windows-x64 " + args[3] + " ", StringComparison.Ordinal), "Edition mismatch.");
            using (var parent = Process.GetProcessById(int.Parse(args[0])))
            using (var gate = new FileStream(Path.Combine(root, "Resources", ".update.lock"), FileMode.CreateNew,
                FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose))
            {
                Require(string.Equals(parent.MainModule.FileName, Path.Combine(root, Player), StringComparison.OrdinalIgnoreCase),
                    "Not launched by this installation.");
                Extract(stage, args[1], args[2], args[3]);
                File.Delete(Path.Combine(stage, "package.zip"));
                File.WriteAllText(Path.Combine(stage, "ready"), "");
                for (int i = 0; i < 300 && !File.Exists(Path.Combine(stage, "commit")); i++)
                {
                    if (File.Exists(Path.Combine(stage, "cancel"))) return 2;
                    Thread.Sleep(50);
                }
                if (!File.Exists(Path.Combine(stage, "commit")) || !parent.WaitForExit(60000)) return 2;
                Apply(root, stage);
            }
            return 0;
        }
        catch (Exception ex)
        {
            try { File.WriteAllText(Path.Combine(stage, "error.txt"), ex.Message); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return 1;
        }
    }
}
