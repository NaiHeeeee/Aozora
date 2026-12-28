// SPDX-License-Identifier: MPL-2.0
//
// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.
// Copyright (c) 2026 NaiHe

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using static LumaDeck.NativeFiles;

namespace LumaDeck.Tools
{
    internal static class AudioCheck
    {
        // A decoder can accept a truncated Ogg stream if earlier pages contained valid samples.
        static void CheckPages(Stream file)
        {
            using var reader = new BinaryReader(file, Encoding.ASCII, true);
            uint serial = 0;
            for (uint number = 0; ; number++)
            {
                byte[] head = reader.ReadBytes(27);
                Require(head.Length == 27 && Encoding.ASCII.GetString(head, 0, 4) == "OggS" && head[4] == 0,
                    "Ogg 页缺失或被截断。");
                if (number == 0) serial = BitConverter.ToUInt32(head, 14);
                Require(BitConverter.ToUInt32(head, 14) == serial && BitConverter.ToUInt32(head, 18) == number,
                    "Ogg 不是连续的单一音频流。");
                var sizes = reader.ReadBytes(head[26]);
                Require(sizes.Length == head[26], "Ogg 分段表被截断。");
                long end = file.Position + sizes.Sum(n => (int)n);
                Require(end <= file.Length, "Ogg 数据被截断。");
                if (number == 0)
                    Require(head[5] == 2 && sizes.Length == 1 && sizes[0] == 30 &&
                        Encoding.ASCII.GetString(reader.ReadBytes(7)) == "\u0001vorbis", "请选择 Ogg Vorbis 配音。");
                if ((head[5] & 4) != 0)
                {
                    Require(end == file.Length, "Ogg 结束页后存在额外内容。");
                    return;
                }
                file.Position = end;
            }
        }

        internal static void Decode(string path)
        {
            using var input = File.OpenRead(path);
            try { CheckPages(input); }
            catch (InvalidDataException e) { throw new InvalidDataException(path + " " + e.Message); }
            string program = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
            var exe = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                .Where(Path.IsPathFullyQualified).Select(dir => Path.Combine(dir, program)).FirstOrDefault(File.Exists);
            Require(exe != null, "新增音频需要 PATH 中的 FFmpeg 进行完整解码检查。");
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true };
            foreach (var arg in new[] { "-nostdin", "-v", "error", "-xerror", "-abort_on", "empty_output",
                "-err_detect", "explode", "-protocol_whitelist", "file", "-f", "ogg", "-i", path,
                "-map", "0:a:0", "-f", "null", "-" }) start.ArgumentList.Add(arg);
            using var decoder = Process.Start(start);
            string errors = decoder.StandardError.ReadToEnd();
            decoder.WaitForExit();
            Require(decoder.ExitCode == 0 && errors.Length == 0, "无效或无采样的 Ogg 音频 " + path + " " + errors.Trim());
        }
    }
}
